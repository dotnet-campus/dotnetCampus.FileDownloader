using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using UnoFileDownloader.Business;
using UnoFileDownloader.Business.Models;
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
    internal const int Width = 394;
    internal const int Height = 476;

    /// <summary>Runs the real compact UI on an in-process headless UI thread.</summary>
    [TestMethod]
    [Timeout(90000)]
    public async Task WhenRealAppOpensNewTaskThenListRemainsUnderEditorAsync()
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
                    .UseHeadless(options => options.WithSize(Width, Height).WithScale(1))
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

internal sealed class SnapshotDownloads : DownloadFileListManager
{
    public override Task InitAsync()
    {
        DownloadFileInfoList.Add(new() { FileName = "project-source.zip", ProgressPercent = 72 });
        DownloadFileInfoList.Add(new() { FileName = "desktop-wallpaper.png", IsFinished = true });
        DownloadFileInfoList.Add(new() { FileName = "config-backup.json", ProgressPercent = 38 });
        DownloadFileInfoList.Add(new() { FileName = "Downloader-Setup-x64.exe", ProgressPercent = 57 });
        DownloadFileInfoList.Add(new() { FileName = "Getting-started-and-reference-guide.pdf", ProgressPercent = 22 });
        return Task.CompletedTask;
    }

    public override Task SaveAsync() => throw new InvalidOperationException("Snapshot tasks must not be persisted.");
}

internal sealed class SnapshotApp(string results, TaskCompletionSource completion, CancellationToken token) : App
{
    protected override void ConfigureDownloadList(IServiceCollection services) =>
        services.AddSingleton<DownloadFileListManager, SnapshotDownloads>();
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
        Assert.AreEqual(Visibility.Collapsed, emptyText.Visibility);
        var list = (ListView)main.FindName("TaskList");
        Assert.AreEqual(5, list.Items.Count);
        await WaitAsync(() => ProgressTracks(list).Count(track => track.ActualWidth > 0) == 5);
        var tracks = ProgressTracks(list).ToArray();
        var expectedProgress = new[] { 72d, 100d, 38d, 57d, 22d };
        for (var i = 0; i < tracks.Length; i++)
        {
            Assert.IsTrue(HasProgressWidth(tracks[i], expectedProgress[i]), $"Task {i + 1} progress width is incorrect.");
        }
        var firstTask = Host.Services.GetRequiredService<DownloadFileListManager>().DownloadFileInfoList[0];
        firstTask.ProgressPercent = 0;
        await WaitAsync(() => HasProgressWidth(tracks[0], 0));
        firstTask.ProgressPercent = 79;
        await WaitAsync(() => HasProgressWidth(tracks[0], 79));

        var speed = Descendants(list).OfType<TextBlock>().Single(text => text.Name == "TaskSpeed" && ReferenceEquals(text.DataContext, firstTask));
        var status = Descendants(list).OfType<TextBlock>().Single(text => text.Name == "TaskStatus" && ReferenceEquals(text.DataContext, firstTask));
        firstTask.DownloadSpeed = "4.44MB/s";
        firstTask.DownloadProcess = "98.03MB/227.95MB";
        await WaitAsync(() => speed.Text == "4.44MB/s" && status.Text == "98.03MB/227.95MB");
        Assert.IsTrue(CenterIn(tracks[0], root).X < CenterIn(speed, root).X && CenterIn(speed, root).X < CenterIn(status, root).X);

        var longName = Descendants(list).OfType<TextBlock>().Last(text => text.Name == "TaskFileName");
        Assert.AreEqual(TextWrapping.NoWrap, longName.TextWrapping);
        Assert.AreEqual(1, longName.MaxLines);
        Assert.AreEqual(TextTrimming.CharacterEllipsis, longName.TextTrimming);
        Assert.AreEqual("Getting-started-and-reference-guide.pdf", ToolTipService.GetToolTip(longName));
        AssertTaskActions(list, firstTask, finished: false, resources);
        AssertTaskActions(list, (DownloadFileInfo)list.Items[1], finished: true, resources);

        var search = (TextBox)main.FindName("SearchBox");
        InvokeButton(main, "SearchButton");
        await WaitAsync(() => search.Visibility == Visibility.Visible);
        search.Text = "CONFIG";
        await WaitAsync(() => list.Items.Count == 1);
        Assert.AreEqual("config-backup.json", ((DownloadFileInfo)list.Items[0]).FileName);
        search.Text = "not-in-fixture";
        await WaitAsync(() => list.Items.Count == 0);
        Assert.AreEqual(RequireResource(resources, "MainPage_NoSearchResults"), emptyText.Text);
        InvokeButton(main, "SearchButton");
        await WaitAsync(() => search.Visibility == Visibility.Collapsed && list.Items.Count == 5);
        await CaptureAsync(root, main, "01-home", image => AssertProgressPixels(root, list, image));

        var more = Descendants(list).OfType<Button>().Single(button => button.Name == "TaskMoreButton" && ReferenceEquals(button.DataContext, firstTask));
        ((IInvokeProvider)new ButtonAutomationPeer(more)).Invoke();
        await WaitAsync(() => VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot)
            .Any(popup => popup.Child is MenuFlyoutPresenter));
        var popup = VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot).Single(popup => popup.Child is MenuFlyoutPresenter);
        var presenter = (MenuFlyoutPresenter)popup.Child;
        var openFolder = presenter.Items.OfType<MenuFlyoutItem>().Single();
        Assert.AreEqual(RequireResource(resources, "MainPage_OpenFolder"), openFolder.Text);
        Assert.IsTrue(((SolidColorBrush)openFolder.Foreground).Color.R > 220);
        Assert.IsTrue(((SolidColorBrush)presenter.Background).Color.R < 60);
        popup.IsOpen = false;

        var activeTrack = ProgressTracks(list).Single(track => ReferenceEquals(track.DataContext, firstTask));
        firstTask.ProgressPercent = 100;
        await WaitAsync(() => HasProgressWidth(activeTrack, 100));
        AssertTaskActions(list, firstTask, finished: false, resources);
        firstTask.IsFinished = true;
        AssertTaskActions(list, firstTask, finished: true, resources);
        AssertTaskActions(list, (DownloadFileInfo)list.Items[2], finished: false, resources);
        await CaptureAsync(root, main, "04-completed-task", image => AssertProgressPixels(root, list, image));
        Log("Verified task actions switch on completion, not at 100% progress.");
        firstTask.ProgressPercent = 79;
        firstTask.IsFinished = false;

        var layer = (FrameworkElement)main.FindName("EditorLayer");
        var newTask = (NewTaskPage)main.FindName("NewTaskEditor");
        Assert.AreEqual(Visibility.Collapsed, layer.Visibility);
        InvokeButton(main, "NewTaskButton");
        await WaitAsync(() => layer.Visibility == Visibility.Visible && newTask.ActualWidth > 0);
        Assert.AreEqual(5, list.Items.Count);
        Assert.AreEqual(Visibility.Visible, list.Visibility);
        var pointer = (FrameworkElement)newTask.FindName("EditorPointer");
        var add = (FrameworkElement)main.FindName("NewTaskButton");
        await WaitAsync(() => pointer.ActualWidth > 0);
        Assert.AreEqual(layer.ActualWidth - newTask.Margin.Left - newTask.Margin.Right, newTask.ActualWidth, 0.5,
            "The editor should fill the available width between its margins.");
        Assert.AreEqual(CenterIn(add, root).X, CenterIn(pointer, root).X, 0.5, "The pointer should align with the add button.");
        AssertText(newTask, "EditorTitle", "NewTaskPage_GridTitleTextBlock/Text", resources);
        AssertText(newTask, "DownloadSourceTitle", "NewTaskPage_DownloadSourceTitle/Text", resources);
        AssertText(newTask, "SaveFolderTitle", "NewTaskPage_SaveFolderTitle/Text", resources);
        AssertButtonText(newTask, "DownloadButton", "NewTaskPage_DownloadButton/Content", resources);
        AssertButtonText(newTask, "CancelButton", "NewTaskPage_CancelButton/Content", resources);
        var create = (Button)newTask.FindName("DownloadButton");
        var address = (TextBox)newTask.FindName("DownloadSourceTextBox");
        var savePath = (TextBox)newTask.FindName("SavePathTextBox");
        var defaultFolder = savePath.Text;
        Assert.IsTrue(Path.IsPathFullyQualified(defaultFolder));
        Assert.IsTrue(((Button)newTask.FindName("BrowseButton")).IsEnabled);
        Assert.IsFalse(create.IsEnabled);
        address.Text = "ftp://example.invalid/not-supported.zip";
        Assert.IsFalse(create.IsEnabled);
        address.Text = "https://example.invalid/download%2Funsafe.zip";
        Assert.AreEqual(defaultFolder, savePath.Text);
        Assert.IsFalse(create.IsEnabled);
        address.Text = "https://example.invalid/build/download%20file.zip?token=123#fragment";
        await WaitAsync(() => create.IsEnabled);
        Assert.AreEqual(Path.Combine(defaultFolder, "download file.zip"), savePath.Text);
        address.Text = "https://example.invalid/replacement.zip";
        await WaitAsync(() => savePath.Text == Path.Combine(defaultFolder, "replacement.zip"));
        savePath.Text = string.Empty;
        await WaitAsync(() => !create.IsEnabled);
        var customPath = Path.Combine(defaultFolder, "custom.zip");
        savePath.Text = customPath;
        await WaitAsync(() => create.IsEnabled);
        address.Text = "https://example.invalid/another.zip";
        Assert.AreEqual(customPath, savePath.Text);
        await CaptureAsync(root, newTask, "02-new-task");
        InvokeButton(newTask, "CancelButton");
        await WaitAsync(() => layer.Visibility == Visibility.Collapsed);
        Assert.AreEqual(5, list.Items.Count);

        var navigator = main.Navigator() ?? throw new InvalidOperationException("MainPage has no navigator.");
        await navigator.NavigateViewModelAsync<AboutModel>(this);
        var about = await WaitForPageAsync<AboutPage>(root);
        AssertButtonText(about, "CloseButton", "AboutPage_CloseButton/Content", resources);
        Assert.IsTrue(Descendants(about).OfType<TextBlock>()
            .SelectMany(text => text.Inlines.OfType<Microsoft.UI.Xaml.Documents.Run>())
            .Any(run => run.Text.StartsWith(applicationName + " ", StringComparison.Ordinal)), "About text must contain the localized application name.");
        Log($"Application assembly version: {typeof(App).Assembly.GetName().Version}");
        await CaptureAsync(root, about, "03-about");
        Assert.IsFalse(File.Exists(Path.Combine(AppContext.BaseDirectory, "DownloadedFileList.json")));
        Log("PASS: real task list, overlay and About captured; no download command invoked.");
    }

    private static void AssertTaskActions(ListView list, DownloadFileInfo task, bool finished, ResourceLoader resources)
    {
        var buttons = Descendants(list).OfType<Button>().Where(button => ReferenceEquals(button.DataContext, task)).ToArray();
        Button FindButton(string name) => buttons.Single(button => button.Name == name);

        var originalVisibility = finished ? Visibility.Collapsed : Visibility.Visible;
        Assert.AreEqual(originalVisibility, FindButton("PauseButton").Visibility, task.FileName);
        Assert.AreEqual(originalVisibility, FindButton("RemoveButton").Visibility, task.FileName);
        Assert.IsFalse(FindButton("PauseButton").IsEnabled, task.FileName);
        Assert.IsFalse(FindButton("RemoveButton").IsEnabled, task.FileName);
        Assert.AreEqual(Visibility.Visible, FindButton("TaskMoreButton").Visibility, task.FileName);
        Assert.IsTrue(FindButton("TaskMoreButton").IsEnabled, task.FileName);

        AssertOpenButton("OpenFileButton", 1, "MainPage_OpenFile");
        AssertOpenButton("OpenFolderButton", 2, "MainPage_OpenFolder");

        void AssertOpenButton(string name, int column, string resourceKey)
        {
            var button = FindButton(name);
            Assert.AreEqual(column, Grid.GetColumn(button), name);
            Assert.AreEqual(finished ? Visibility.Visible : Visibility.Collapsed, button.Visibility, name);
            Assert.AreEqual(finished, button.IsEnabled, name);
            var label = RequireResource(resources, resourceKey);
            Assert.AreEqual(label, AutomationProperties.GetName(button), name);
            Assert.AreEqual(label, ToolTipService.GetToolTip(button) as string, name);
        }
    }

    private static void InvokeButton(FrameworkElement page, string name)
    {
        var button = (Button)page.FindName(name);
        ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
    }

    private static void AssertText(FrameworkElement page, string name, string key, ResourceLoader resources) =>
        Assert.AreEqual(RequireResource(resources, key), ((TextBlock)page.FindName(name)).Text);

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
            page = Descendants(root).OfType<T>().FirstOrDefault(p => p.IsLoaded && p.DataContext is not null && p.ActualWidth > 0 && p.ActualHeight > 0);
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

    private static IEnumerable<Grid> ProgressTracks(ListView list) =>
        Descendants(list).OfType<Grid>().Where(grid => grid.Name == "TaskProgress");

    private static bool HasProgressWidth(Grid track, double percent) => track.ActualWidth > 0 &&
        Math.Abs(((Border)track.Children[0]).ActualWidth - track.ActualWidth * percent / 100) <= 1;

    private static Windows.Foundation.Point CenterIn(FrameworkElement element, FrameworkElement root) =>
        element.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(element.ActualWidth / 2, element.ActualHeight / 2));

    private static void AssertProgressPixels(FrameworkElement root, ListView list, SKBitmap image)
    {
        var tracks = ProgressTracks(list).ToArray();
        Assert.AreEqual(5, tracks.Length);
        foreach (var track in tracks)
        {
            var fill = (Border)track.Children[0];
            var fillPoint = CenterIn(fill, root);
            var pixel = image.GetPixel((int)fillPoint.X, (int)fillPoint.Y);
            Assert.IsTrue(pixel.Red >= 220 && pixel.Green >= 130 && pixel.Red - pixel.Green >= 45,
                $"Expected bright pink progress in {track.DataContext}: {pixel}.");
            if (track.ActualWidth - fill.ActualWidth > 8)
            {
                var remainingPoint = track.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(
                    (track.ActualWidth + fill.ActualWidth) / 2, track.ActualHeight / 2));
                var remaining = image.GetPixel((int)remainingPoint.X, (int)remainingPoint.Y);
                Assert.IsTrue(remaining.Red < 160 && Math.Abs(remaining.Red - remaining.Green) < 30,
                    $"Expected a muted track after the pink fill: {remaining}.");
            }
        }
    }

    private async Task CaptureAsync(FrameworkElement root, FrameworkElement page, string name, Action<SKBitmap>? verify = null)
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
        Assert.AreEqual(SnapshotTests.Width, bitmap.PixelWidth);
        Assert.AreEqual(SnapshotTests.Height, bitmap.PixelHeight);
        Assert.AreEqual(SnapshotTests.Width * SnapshotTests.Height * 4, pixels.Length);
        Assert.IsTrue(pixels.Where((_, index) => index % 4 == 3).Any(alpha => alpha != 0), "Transparent snapshot.");
        using var image = new SKBitmap(new SKImageInfo(bitmap.PixelWidth, bitmap.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, image.GetPixels(), pixels.Length);
        verify?.Invoke(image);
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
