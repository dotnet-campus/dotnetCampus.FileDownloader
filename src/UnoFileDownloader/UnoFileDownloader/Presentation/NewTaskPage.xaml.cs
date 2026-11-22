using Microsoft.UI.Xaml.Input;
using Uno.Logging;
using Windows.ApplicationModel.Resources;
using Windows.Storage.Pickers;
using Windows.System;

namespace UnoFileDownloader.Presentation;

public sealed partial class NewTaskPage : UserControl
{
    private NewTaskModel? _model;
    private bool _pickingFolder;

    public NewTaskPage()
    {
        InitializeComponent();
        KeyDown += Editor_KeyDown;
    }

    internal event EventHandler? Closed;
    internal bool IsBusy { get; private set; }

    internal void Open(NewTaskModel model)
    {
        _model = model;
        DownloadSourceTextBox.Text = string.Empty;
        SaveFolderTextBox.Text = NewTaskModel.DefaultFolder;
        HideError();
        UpdateButtons();
    }

    internal void FocusAddress() => DownloadSourceTextBox.Focus(FocusState.Programmatic);

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        HideError();
        UpdateButtons();
    }

    private void HideError()
    {
        if (ErrorText is not null)
        {
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateButtons()
    {
        if (DownloadButton is null)
        {
            return;
        }
        DownloadButton.IsEnabled = _model is not null && !IsBusy && !_pickingFolder
            && NewTaskModel.TryGetHttpUri(DownloadSourceTextBox.Text, out _)
            && !string.IsNullOrWhiteSpace(SaveFolderTextBox.Text);
        BrowseButton.IsEnabled = !IsBusy && !_pickingFolder;
        CancelButton.IsEnabled = !IsBusy && !_pickingFolder;
        DownloadSourceTextBox.IsEnabled = !IsBusy;
        SaveFolderTextBox.IsEnabled = !IsBusy;
    }

    private void ShowError(string resourceKey)
    {
        ErrorText.Text = ResourceLoader.GetForCurrentView().GetString(resourceKey);
        ErrorText.Visibility = Visibility.Visible;
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        _pickingFolder = true;
        UpdateButtons();
        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
            picker.FileTypeFilter.Add("*");
#if WINDOWS
            if (Application.Current is App { MainWindowHandle: var handle } && handle != IntPtr.Zero)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
            }
#endif
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                SaveFolderTextBox.Text = folder.Path;
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or UnauthorizedAccessException
                                          or System.Runtime.InteropServices.COMException or IOException or NotImplementedException)
        {
            this.Log().LogWarning(exception, "Could not pick a download folder");
            ShowError("NewTaskPage_PickerUnavailable");
        }
        finally
        {
            _pickingFolder = false;
            UpdateButtons();
        }
    }

    private async void DownloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_model is null || !DownloadButton.IsEnabled)
        {
            return;
        }
        IsBusy = true;
        UpdateButtons();
        string? error;
        try
        {
            error = await _model.StartDownloadAsync(DownloadSourceTextBox.Text, SaveFolderTextBox.Text);
        }
        finally
        {
            IsBusy = false;
            UpdateButtons();
        }
        if (error is null)
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            ShowError(error);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Cancel();

    private void Editor_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            Cancel();
        }
    }

    private void Cancel()
    {
        if (!IsBusy && !_pickingFolder)
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }
}
