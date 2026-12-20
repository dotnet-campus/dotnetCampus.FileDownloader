using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using UnoFileDownloader.Business.Models;
using UnoFileDownloader.Utils;

namespace UnoFileDownloader.Business
{
    public class DownloadFileListManager
    {
        public ObservableCollection<DownloadFileInfo> DownloadFileInfoList { get; } = new ObservableCollection<DownloadFileInfo>();

        /// <summary>Loads any persisted tasks into the live list.</summary>
        public virtual async Task InitAsync()
        {
            var list = await ReadDownloadedFileListAsync();
            if (list != null)
            {
                DownloadFileInfoList.AddRange(list);
            }
        }

        private readonly SemaphoreSlim _saveLock = new(1, 1);

        /// <summary>Saves the current list without overlapping another write.</summary>
        public virtual async Task SaveAsync()
        {
            await _saveLock.WaitAsync();
            try
            {
                await WriteDownloadedFileListToFileAsync(DownloadFileInfoList.ToList());
            }
            finally
            {
                _saveLock.Release();
            }
        }

        internal async Task RemoveFinishedAsync(DownloadFileInfo? item = null)
        {
            var removed = false;
            foreach (var completed in DownloadFileInfoList.Where(download => download.IsFinished && (item is null || item == download)).ToArray())
            {
                removed |= DownloadFileInfoList.Remove(completed);
            }
            if (removed)
            {
                await SaveAsync();
            }
        }

        public async Task AddDownloadFileAsync(DownloadFileInfo downloadFileInfo)
        {
            DownloadFileInfoList.Add(downloadFileInfo);
            await SaveAsync();
        }

        /// <summary>
        /// 读取本地存储的下载列表
        /// </summary>
        /// <returns></returns>
        private async Task<List<DownloadFileInfo>?> ReadDownloadedFileListAsync()
        {
            var file = GetStorageFilePath();

            if (!File.Exists(file))
            {
                return null;
            }

            var text = await File.ReadAllTextAsync(file);

            var downloadFileInfoList = JsonSerializer.Deserialize<List<DownloadFileInfo>>(text);
            return downloadFileInfoList;
        }

        /// <summary>
        /// 写入下载列表
        /// </summary>
        /// <param name="downloadFileInfoList"></param>
        /// <returns></returns>
        private async Task WriteDownloadedFileListToFileAsync(List<DownloadFileInfo> downloadFileInfoList)
        {
            var file = GetStorageFilePath();

            var text = JsonSerializer.Serialize(downloadFileInfoList);

            await File.WriteAllTextAsync(file, text);
        }

        private string GetStorageFilePath()
        {
            string folder = AppContext.BaseDirectory;
            var file = Path.Join(folder, StorageFile);

            return file;
        }

        private const string StorageFile = "DownloadedFileList.json";
    }
}
