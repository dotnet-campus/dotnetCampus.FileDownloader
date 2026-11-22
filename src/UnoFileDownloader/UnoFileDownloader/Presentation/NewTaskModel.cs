using dotnetCampus.FileDownloader;
using UnoFileDownloader.Business;
using UnoFileDownloader.Business.Models;
using UnoFileDownloader.Utils;

namespace UnoFileDownloader.Presentation;

internal sealed class NewTaskModel(
    DownloadFileListManager downloads,
    ILogger<SegmentFileDownloader> logger)
{
    private readonly HashSet<string> _activePaths = new(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly ISharedArrayPool _sharedArrayPool = new FileDownloaderSharedArrayPool();

    internal static string DefaultFolder
    {
        get
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                const uint dontVerify = 0x4000;
                var result = SHGetKnownFolderPath(in id, dontVerify, IntPtr.Zero, out var path);
                try
                {
                    if (result == 0 && System.Runtime.InteropServices.Marshal.PtrToStringUni(path) is { Length: > 0 } downloads)
                    {
                        return downloads;
                    }
                }
                finally
                {
                    System.Runtime.InteropServices.Marshal.FreeCoTaskMem(path);
                }
            }
            else if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("XDG_DOWNLOAD_DIR") is { } directory
                     && Path.IsPathFullyQualified(directory))
            {
                return directory;
            }
            return Path.Combine(profile, "Downloads");
        }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);

    internal static bool TryGetHttpUri(string source, out Uri uri)
    {
        if (Uri.TryCreate(source.Trim(), UriKind.Absolute, out var result)
            && result.Scheme is "http" or "https" && !string.IsNullOrEmpty(result.Host))
        {
            uri = result;
            return true;
        }
        uri = null!;
        return false;
    }

    internal async Task<string?> StartDownloadAsync(string source, string saveFolder)
    {
        if (!TryGetHttpUri(source, out var uri))
        {
            return "NewTaskPage_InvalidAddress";
        }

        var fileName = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName.EndsWith('.') || fileName.EndsWith(' ')
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fileName.Contains('/') || fileName.Contains('\\'))
        {
            return "NewTaskPage_InvalidAddress";
        }

        saveFolder = saveFolder.Trim();
        if (!Path.IsPathFullyQualified(saveFolder))
        {
            return "NewTaskPage_InvalidFolder";
        }

        string filePath;
        try
        {
            filePath = Path.GetFullPath(Path.Combine(saveFolder, fileName));
            Directory.CreateDirectory(saveFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(exception, "Could not use download folder {Folder}", saveFolder);
            return "NewTaskPage_InvalidFolder";
        }

        var existing = downloads.DownloadFileInfoList.FirstOrDefault(item => _activePaths.Comparer.Equals(item.FilePath, filePath));
        if (_activePaths.Contains(filePath) || (existing is not null && (existing.IsFinished || existing.DownloadUrl != uri.AbsoluteUri))
            || ((File.Exists(filePath) || File.Exists(filePath + ".dat")) && existing is null))
        {
            return "NewTaskPage_ExistingFile";
        }

        _activePaths.Add(filePath);
        var item = existing ?? new DownloadFileInfo
        {
            AddedTime = DateTime.Now.ToString(format: null),
            DownloadUrl = uri.AbsoluteUri,
            FileName = fileName,
            FilePath = filePath,
        };
        try
        {
            if (existing is null)
            {
                await downloads.AddDownloadFileAsync(item);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _activePaths.Remove(filePath);
            downloads.DownloadFileInfoList.Remove(item);
            logger.LogWarning(exception, "Could not save download task for {FilePath}", filePath);
            return "NewTaskPage_SaveFailed";
        }

        _ = DownloadAsync(item);
        return null;
    }

    private async Task DownloadAsync(DownloadFileInfo item)
    {
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        using var progress = new FileDownloadSpeedProgress();
        var receivedProgress = false;
        progress.ProgressChanged += (_, update) =>
        {
            receivedProgress = true;
            var total = update.DownloadProgress.FileLength;
            var percent = total > 0 ? 100d * update.DownloadProgress.DownloadedLength / total : 0;
            dispatcher.TryEnqueue(() =>
            {
                if (!_activePaths.Contains(item.FilePath))
                {
                    return;
                }
                item.DownloadSpeed = update.DownloadSpeed;
                item.FileSize = update.FileSize;
                item.DownloadProcess = update.DownloadProcess;
                item.ProgressPercent = percent;
            });
        };

        var resources = Windows.ApplicationModel.Resources.ResourceLoader.GetForCurrentView();
        try
        {
            await Task.Run(async () =>
            {
                using var client = new HttpClient();
                var downloader = new SegmentFileDownloaderByHttpClient(item.DownloadUrl,
                    new FileInfo(item.FilePath), client, logger, progress,
                    sharedArrayPool: _sharedArrayPool, bufferLength: FileDownloaderSharedArrayPool.BufferLength,
                    breakpointResumptionTransmissionRecordFile: new FileInfo(item.FilePath + ".dat"));
                await downloader.DownloadFileAsync();
            });
            // The downloader can return without reporting progress when the server does not provide a usable length.
            item.IsFinished = receivedProgress && File.Exists(item.FilePath);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException
                                          or OperationCanceledException or ArgumentException or InvalidOperationException or AggregateException)
        {
            logger.LogWarning(exception, "Download failed for {FilePath}", item.FilePath);
        }
        finally
        {
            progress.Stop();
            _activePaths.Remove(item.FilePath);
            item.DownloadSpeed = string.Empty;
            item.DownloadProcess = resources.GetString(item.IsFinished ? "MainPage_DownloadComplete" : "MainPage_DownloadFailed") ?? string.Empty;
            try
            {
                await downloads.SaveAsync();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Could not save download status for {FilePath}", item.FilePath);
            }
        }
    }
}
