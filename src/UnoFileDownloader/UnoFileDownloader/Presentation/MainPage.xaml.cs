using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using Microsoft.UI.Xaml.Input;
using Uno.Logging;
using UnoFileDownloader.Business;
using UnoFileDownloader.Business.Models;
using Windows.ApplicationModel.Resources;

namespace UnoFileDownloader.Presentation;

public sealed partial class MainPage : Page
{
    private ObservableCollection<DownloadFileInfo>? _downloads;
    private readonly ObservableCollection<DownloadFileInfo> _matches = new();

    public MainPage()
    {
        InitializeComponent();
        DataContextChanged += (_, args) => AttachDownloads((args.NewValue as MainViewModel)?.DownloadFileInfoViewList);
        Loaded += (_, _) => AttachDownloads((DataContext as MainViewModel)?.DownloadFileInfoViewList);
        Unloaded += (_, _) => AttachDownloads(null);
        EditorLayer.SizeChanged += (_, args) =>
        {
            NewTaskEditor.Width = Math.Min(340, Math.Max(0, args.NewSize.Width - 24));
            NewTaskEditor.MaxHeight = Math.Max(0, args.NewSize.Height - 8);
        };
        NewTaskEditor.Closed += (_, _) => SetEditorOpen(false);
    }

    private void AttachDownloads(ObservableCollection<DownloadFileInfo>? downloads)
    {
        if (_downloads is not null)
        {
            _downloads.CollectionChanged -= DownloadsChanged;
        }
        _downloads = downloads;
        if (_downloads is not null)
        {
            _downloads.CollectionChanged += DownloadsChanged;
        }
        UpdateSearch();
    }

    private void DownloadsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateSearch();

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        if (SearchBox.Visibility == Visibility.Visible)
        {
            SearchBox.Text = string.Empty;
            SearchBox.Visibility = Visibility.Collapsed;
            SearchButton.Focus(FocusState.Programmatic);
        }
        else
        {
            SearchBox.Visibility = Visibility.Visible;
            SearchBox.Focus(FocusState.Programmatic);
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateSearch();

    private void UpdateSearch()
    {
        var query = SearchBox.Text?.Trim();
        if (_downloads is null || string.IsNullOrEmpty(query))
        {
            TaskList.ItemsSource = _downloads;
            TaskListNoItemsTextBlock.Visibility = _downloads?.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            TaskListNoItemsTextBlock.Text = ResourceLoader.GetForCurrentView().GetString("MainPage_TaskListNoItemsTextBlock/Text");
            return;
        }

        _matches.Clear();
        foreach (var download in _downloads.Where(download => download.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)))
        {
            _matches.Add(download);
        }
        TaskList.ItemsSource = _matches;
        TaskListNoItemsTextBlock.Visibility = _matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TaskListNoItemsTextBlock.Text = ResourceLoader.GetForCurrentView().GetString("MainPage_NoSearchResults");
    }

    private void NewTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (EditorLayer.Visibility == Visibility.Visible)
        {
            SetEditorOpen(false);
            return;
        }
        if (Application.Current is App { Services: { } services })
        {
            NewTaskEditor.Open(services.GetRequiredService<NewTaskModel>());
            SetEditorOpen(true);
            NewTaskEditor.FocusAddress();
        }
    }

    private void SetEditorOpen(bool open)
    {
        if (!open && NewTaskEditor.IsBusy)
        {
            return;
        }
        EditorLayer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        WindowSurface.Background = (Microsoft.UI.Xaml.Media.Brush)Resources[open ? "EditorSurface" : "DownloadsSurface"];
        if (!open)
        {
            NewTaskButton.Focus(FocusState.Programmatic);
        }
    }

    private void EditorBackdrop_Tapped(object sender, TappedRoutedEventArgs e) => SetEditorOpen(false);

    private void AboutButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model)
        {
            model.GoToAbout.Execute(null);
        }
    }

    private async void ClearListButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App { Services: { } services })
        {
            await services.GetRequiredService<DownloadFileListManager>().RemoveFinishedAsync();
        }
    }

    private void OpenFileButton_Click(object sender, RoutedEventArgs e) => OpenTaskItem(sender, folder: false);

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e) => OpenTaskItem(sender, folder: true);

    private void OpenTaskItem(object sender, bool folder)
    {
        if (sender is Button { DataContext: DownloadFileInfo { IsFinished: true } item })
        {
            OpenItem(item.FilePath, folder);
        }
    }

    private void TaskMoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DownloadFileInfo item } button)
        {
            return;
        }

        var resources = ResourceLoader.GetForCurrentView();
        var menu = new MenuFlyout();
        var status = string.Join(" · ", new[] { item.DownloadProcess, item.DownloadSpeed, item.FileSize, item.AddedTime }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        if (!string.IsNullOrEmpty(status))
        {
            menu.Items.Add(new MenuFlyoutItem { Text = status, IsEnabled = false });
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        var openFile = new MenuFlyoutItem { Text = resources.GetString("MainPage_OpenFile"), IsEnabled = item.IsFinished };
        openFile.Click += (_, _) => OpenItem(item.FilePath, folder: false);
        var openFolder = new MenuFlyoutItem { Text = resources.GetString("MainPage_OpenFolder"), IsEnabled = item.IsFinished };
        openFolder.Click += (_, _) => OpenItem(item.FilePath, folder: true);
        menu.Items.Add(openFile);
        menu.Items.Add(openFolder);
        if (item.IsFinished && Application.Current is App { Services: { } services })
        {
            var remove = new MenuFlyoutItem { Text = resources.GetString("MainPage_RemoveFromList") };
            remove.Click += async (_, _) => await services.GetRequiredService<DownloadFileListManager>().RemoveFinishedAsync(item);
            menu.Items.Add(remove);
        }
        menu.ShowAt(button);
    }

    private void OpenItem(string filePath, bool folder)
    {
        try
        {
            if (folder && OperatingSystem.IsWindows() && File.Exists(filePath))
            {
                Process.Start("explorer.exe", $"/select,\"{filePath}\"");
            }
            else if (folder && Path.GetDirectoryName(filePath) is { } directory && Directory.Exists(directory))
            {
                Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
            }
            else if (!folder && File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            this.Log().LogWarning(exception, "Could not open download: {FilePath}", filePath);
        }
    }
}
