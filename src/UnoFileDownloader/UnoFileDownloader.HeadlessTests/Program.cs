using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Windows.ApplicationModel.Resources;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;
using Uno.Extensions.Navigation;
using Uno.UI.Hosting;
using Uno.UI.Runtime.Headless;
using UnoFileDownloader.Presentation;
using LaunchActivatedEventArgs = Microsoft.UI.Xaml.LaunchActivatedEventArgs;

namespace UnoFileDownloader.HeadlessTests;

[TestClass]
[DoNotParallelize]
public class SnapshotTests
{
    /// <summary>Runs the real application and its registered routes on an in-process headless UI thread.</summary>
    [TestMethod]
    [Timeout(90000)]
    public async Task WhenRealAppNavigatesThenThreePagesAreCapturedAsync()
    {
        var results = Path.Combine(AppContext.BaseDirectory, "TestResults", "headless", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(results);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var thread = new Thread(() =>
        {
            try
            {
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
                using var host = (HeadlessHost)UnoPlatformHostBuilder.Create()
                    .App(() => new SnapshotApp(results, completion, timeout.Token))
                    .UseHeadless(options => options.WithSize(1280, 800).WithScale(1))
                    .Build();
                host.Run();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        }) { IsBackground = true, Name = "Uno headless UI" };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }
        thread.Start();
        try
        {
            await completion.Task.WaitAsync(TimeSpan.FromSeconds(75));
        }
        finally
        {
            await timeout.CancelAsync();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)), "Headless host did not stop.");
        }
        Console.WriteLine($"Screenshots and log: {results}");
    }
}

internal sealed class SnapshotApp(string results, TaskCompletionSource completion, CancellationToken token) : App
{
    private void Log(string message)
    {
        var line = $"{DateTimeOffset.UtcNow:O} {message}";
        Console.WriteLine(line);
        File.AppendAllText(Path.Combine(results, "run.log"), line + Environment.NewLine);
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var previousLanguage = Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride;
        var previousDefaultLanguage = ResourceLoader.DefaultLanguage;
        try
        {
            Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = "zh-CN";
            // testhost is the entry assembly; explicitly register the real application's embedded resw resources.
            ResourceLoader.AddLookupAssembly(typeof(App).Assembly);
            ResourceLoader.DefaultLanguage = "zh";
            await RunScenarioAsync(args);
            completion.TrySetResult();
        }
        catch (Exception exception)
        {
            Log($"FAIL: {exception}");
            completion.TrySetException(exception);
        }
        finally
        {
            Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = previousLanguage;
            ResourceLoader.DefaultLanguage = previousDefaultLanguage;
            // Headless handles Exit by stopping its dispatcher, not by terminating testhost.
            Exit();
        }
    }

    private async Task RunScenarioAsync(LaunchActivatedEventArgs args)
    {
        // The real manager persists beside the assembly; never touch an existing user task list.
        Assert.IsFalse(File.Exists(Path.Combine(AppContext.BaseDirectory, "DownloadedFileList.json")),
            "Use a clean test output directory without persisted downloads.");
        base.OnLaunched(args);
        await WaitAsync(() => Host is not null && MainWindow?.Content is FrameworkElement);
        var root = MainWindow?.Content as FrameworkElement
            ?? throw new InvalidOperationException("Application window has no content.");
        var main = await WaitForPageAsync<MainPage>(root);
        var resources = ResourceLoader.GetForCurrentView();
        var applicationName = resources.GetString("ApplicationName");
        Assert.IsFalse(string.IsNullOrWhiteSpace(applicationName), "ApplicationName resource is missing.");
        Assert.AreNotEqual("ApplicationName", applicationName);
        Assert.AreEqual(applicationName, Host!.Services.GetRequiredService<IStringLocalizer>()["ApplicationName"].Value);
        Log($"Resolved application name: {applicationName}");
        var emptyText = (TextBlock)main.FindName("TaskListNoItemsTextBlock");
        Assert.AreEqual(RequireResource(resources, "MainPage_TaskListNoItemsTextBlock/Text"), emptyText.Text);
        Assert.AreEqual(Visibility.Visible, emptyText.Visibility);
        await CaptureAsync(root, main, "01-home");
        var navigator = main.Navigator() ?? throw new InvalidOperationException("MainPage has no navigator.");
        await navigator.NavigateViewModelAsync<NewTaskModel>(this);
        var newTask = await WaitForPageAsync<NewTaskPage>(root);
        AssertButtonText(newTask, "DownloadButton", "NewTaskPage_DownloadButton/Content", resources);
        AssertButtonText(newTask, "CancelButton", "NewTaskPage_CancelButton/Content", resources);
        await CaptureAsync(root, newTask, "02-new-task");
        await navigator.NavigateViewModelAsync<AboutModel>(this);
        var about = await WaitForPageAsync<AboutPage>(root);
        AssertButtonText(about, "CloseButton", "AboutPage_CloseButton/Content", resources);
        Assert.IsTrue(Descendants(about).OfType<TextBlock>()
            .SelectMany(text => text.Inlines.OfType<Microsoft.UI.Xaml.Documents.Run>())
            .Any(run => run.Text.StartsWith(applicationName + " ", StringComparison.Ordinal)), "About text must contain the localized application name.");
        Log($"Application assembly version: {typeof(App).Assembly.GetName().Version}");
        await CaptureAsync(root, about, "03-about");
        Assert.IsFalse(File.Exists(Path.Combine(AppContext.BaseDirectory, "DownloadedFileList.json")));
        Log("PASS: three real pages captured; no download command invoked.");
    }

    private static string RequireResource(ResourceLoader resources, string key)
    {
        var value = resources.GetString(key);
        Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"Missing resource: {key}");
        return value;
    }

    private void AssertButtonText(FrameworkElement page, string name, string key, ResourceLoader resources)
    {
        var expected = RequireResource(resources, key);
        var button = (Button)page.FindName(name);
        Assert.AreEqual(expected, button.Content as string, $"Localized content missing on {name}.");
        Log($"{name}.Content: {button.Content}");
    }

    private async Task WaitAsync(Func<bool> predicate)
    {
        while (!predicate())
        {
            await Task.Delay(50, token);
        }
        token.ThrowIfCancellationRequested();
    }

    private async Task<T> WaitForPageAsync<T>(FrameworkElement root) where T : FrameworkElement
    {
        T? page = null;
        await WaitAsync(() =>
        {
            root.UpdateLayout();
            page = Descendants(root).OfType<T>().FirstOrDefault(p => p.IsLoaded && p.ActualWidth > 0 && p.ActualHeight > 0);
            return page is not null;
        });
        var loaded = page ?? throw new InvalidOperationException($"{typeof(T).Name} was not loaded.");
        Log($"Loaded {typeof(T).Name}: {loaded.ActualWidth}x{loaded.ActualHeight}, DataContext={loaded.DataContext?.GetType().FullName}");
        Assert.IsNotNull(loaded.DataContext);
        return loaded;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i)))
            {
                yield return child;
            }
        }
    }

    private async Task CaptureAsync(FrameworkElement root, FrameworkElement page, string name)
    {
        await Task.Delay(700, token);
        var previous = (Width: 0d, Height: 0d);
        var stable = 0;
        await WaitAsync(() =>
        {
            root.UpdateLayout();
            var current = (page.ActualWidth, page.ActualHeight);
            stable = current == previous ? stable + 1 : 0;
            previous = current;
            return stable >= 3 && page.IsLoaded;
        });
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(root);
        token.ThrowIfCancellationRequested();
        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        Assert.AreEqual(1280, bitmap.PixelWidth);
        Assert.AreEqual(800, bitmap.PixelHeight);
        Assert.AreEqual(1280 * 800 * 4, pixels.Length);
        Assert.IsTrue(pixels.Where((_, index) => index % 4 == 3).Any(alpha => alpha != 0), "Transparent snapshot.");
        using var image = new SKBitmap(new SKImageInfo(bitmap.PixelWidth, bitmap.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, image.GetPixels(), pixels.Length);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(results, name + ".png");
        using (var stream = File.Create(path))
        {
            encoded.SaveTo(stream);
        }
        Assert.IsTrue(new FileInfo(path).Length >= 1000, "PNG is unexpectedly small.");
        Log($"Captured {path}: {bitmap.PixelWidth}x{bitmap.PixelHeight}, {new FileInfo(path).Length} bytes.");
    }
}
