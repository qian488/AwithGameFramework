using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Core.Logging;
using Newtonsoft.Json;

namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>
    /// JSON文件存储提供者
    /// </summary>
    public class JsonFileStorage : IStorageProvider
    {
        private DataPersistenceConfig _config;
        private bool _isInitialized = false;
        private string _dataPath;

        /// <summary>获取存储类型（JsonFile）。</summary>
        public StorageType StorageType => StorageType.JsonFile;
        /// <summary>获取存储提供者是否已完成初始化。</summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>使用默认配置初始化 JSON 文件存储目录。</summary>
        public Task<DataOperationResult> InitializeAsync()
        {
            return InitializeAsync((DataPersistenceConfig)null);
        }

        /// <summary>使用指定的 DataPersistenceConfig 配置初始化 JSON 文件存储目录。</summary>
        public Task<DataOperationResult> InitializeAsync(object config)
        {
            _isInitialized = false;
            try
            {
                if (config != null && !(config is DataPersistenceConfig)) throw new ArgumentException("Expected DataPersistenceConfig.", nameof(config));
                _config = (config as DataPersistenceConfig ?? new DataPersistenceConfig()).CreateFileStorageSnapshot();
                _dataPath = Path.GetFullPath(_config.DataRootPath);

                if (!Directory.Exists(_dataPath))
                {
                    Directory.CreateDirectory(_dataPath);
                }

                _isInitialized = true;

                FrameworkLogger.Info($"JsonFileStorage initialized at: {_dataPath}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Success);
            }
            catch (NotSupportedException ex)
            {
                FrameworkLogger.Error($"Unsupported JsonFileStorage configuration: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.NotImplemented);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to initialize JsonFileStorage: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }
        }

        /// <summary>将原始字节数组写入指定键对应的文件。</summary>
        public Task<DataOperationResult> SaveAsync(string key, byte[] data)
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }

            try
            {
                var filePath = GetFilePath(key);
                FileStorageIO.WriteAllBytes(filePath, data);
                FrameworkLogger.Debug($"Saved binary data to: {filePath}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Success);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to save binary data: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }
        }

        /// <summary>将对象序列化为 JSON 并写入文件，按配置执行加密与压缩。</summary>
        public Task<DataOperationResult> SaveAsync<T>(string key, T data)
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }

            try
            {
                var filePath = GetFilePath(key);
                var json = JsonConvert.SerializeObject(data, PortableJson.CreateSettings(_config.SerializationConfig));

                if (_config.EnableEncryption)
                {
                    json = EncryptString(json);
                }

                if (_config.EnableCompression)
                {
                    var compressed = CompressString(json);
                    FileStorageIO.WriteAllBytes(filePath, compressed);
                }
                else
                {
                    FileStorageIO.WriteAllText(filePath, json);
                }

                FrameworkLogger.Debug($"Data saved to JSON file: {key}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Success);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to save data to JSON file: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }
        }

        /// <summary>读取指定键对应文件的原始字节数组。</summary>
        public Task<(byte[] data, DataOperationResult result)> LoadAsync(string key)
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult<(byte[], DataOperationResult)>((null, DataOperationResult.Failed));
            }

            try
            {
                var filePath = GetFilePath(key);

                if (!FileStorageIO.TryReadAllBytes(filePath, out var data))
                {
                    FrameworkLogger.Warn($"File not found: {filePath}", LogCategory.Core);
                    return Task.FromResult<(byte[], DataOperationResult)>((null, DataOperationResult.NotFound));
                }

                FrameworkLogger.Debug($"Loaded binary data from: {filePath}", LogCategory.Core);
                return Task.FromResult<(byte[], DataOperationResult)>((data, DataOperationResult.Success));
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to load binary data: {ex.Message}", LogCategory.Core);
                return Task.FromResult<(byte[], DataOperationResult)>((null, DataOperationResult.Failed));
            }
        }

        /// <summary>读取并按配置解压、解密后反序列化指定键对应的 JSON 对象。</summary>
        public Task<(T data, DataOperationResult result)> LoadAsync<T>(string key)
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult<(T, DataOperationResult)>((default(T), DataOperationResult.Failed));
            }

            try
            {
                var filePath = GetFilePath(key);

                string json;

                if (_config.EnableCompression)
                {
                    if (!FileStorageIO.TryReadAllBytes(filePath, out var compressed))
                    {
                        FrameworkLogger.Debug($"Data file not found: {key}", LogCategory.Core);
                        return Task.FromResult<(T, DataOperationResult)>((default(T), DataOperationResult.NotFound));
                    }

                    json = DecompressString(compressed);
                }
                else
                {
                    if (!FileStorageIO.TryReadAllText(filePath, out json))
                    {
                        FrameworkLogger.Debug($"Data file not found: {key}", LogCategory.Core);
                        return Task.FromResult<(T, DataOperationResult)>((default(T), DataOperationResult.NotFound));
                    }
                }

                if (_config.EnableEncryption)
                {
                    json = DecryptString(json);
                }

                var data = FileStorageIO.DeserializeJson<T>(json, _config.SerializationConfig);

                FrameworkLogger.Debug($"Data loaded from JSON file: {key}", LogCategory.Core);
                return Task.FromResult((data, DataOperationResult.Success));
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to load data from JSON file: {ex.Message}", LogCategory.Core);
                return Task.FromResult((default(T), FileStorageIO.IsCorruptData(ex) ? DataOperationResult.Corrupted : DataOperationResult.Failed));
            }
        }

        /// <summary>删除指定键对应的 JSON 数据文件。</summary>
        public Task<DataOperationResult> DeleteAsync(string key)
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }

            try
            {
                var filePath = GetFilePath(key);

                if (!FileStorageIO.Delete(filePath))
                {
                    FrameworkLogger.Debug($"Data file not found: {key}", LogCategory.Core);
                    return Task.FromResult(DataOperationResult.NotFound);
                }

                FrameworkLogger.Debug($"Data file deleted: {key}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Success);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to delete data file: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }
        }

        /// <summary>检查指定键对应的 JSON 数据文件是否存在。</summary>
        public Task<bool> ExistsAsync(string key)
        {
            if (!_isInitialized)
            {
                return Task.FromResult(false);
            }

            try
            {
                var filePath = GetFilePath(key);
                return Task.FromResult(FileStorageIO.Exists(filePath));
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to check file existence: {ex.Message}", LogCategory.Core);
                return Task.FromResult(false);
            }
        }

        /// <summary>获取存储目录下所有匹配扩展名的键名数组。</summary>
        public Task<string[]> GetAllKeysAsync()
        {
            if (!_isInitialized)
            {
                return Task.FromResult(Array.Empty<string>());
            }

            try
            {
                var files = Directory.GetFiles(_dataPath, "*" + _config.FileExtension);
                // FileExtension can contain multiple dots or omit the leading dot.
                return Task.FromResult(files.Select(file =>
                {
                    var name = Path.GetFileName(file);
                    return name.Substring(0, name.Length - _config.FileExtension.Length);
                }).ToArray());
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to get all keys: {ex.Message}", LogCategory.Core);
                return Task.FromResult(Array.Empty<string>());
            }
        }

        /// <summary>删除存储目录下所有匹配扩展名的 JSON 数据文件。</summary>
        public Task<DataOperationResult> ClearAsync()
        {
            if (!_isInitialized)
            {
                FrameworkLogger.Warn("JsonFileStorage not initialized", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }

            try
            {
                var files = Directory.GetFiles(_dataPath, "*" + _config.FileExtension);
                foreach (var file in files)
                {
                    File.Delete(file);
                }

                FrameworkLogger.Info("All JSON files cleared", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Success);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to clear JSON files: {ex.Message}", LogCategory.Core);
                return Task.FromResult(DataOperationResult.Failed);
            }
        }

        /// <summary>统计 JSON 文件存储目录中的文件数量、总大小与可用空间。</summary>
        public Task<StorageStatistics> GetStatisticsAsync()
        {
            if (!_isInitialized)
            {
                return Task.FromResult(new StorageStatistics
                {
                    StorageType = StorageType.JsonFile,
                    IsHealthy = false
                });
            }

            try
            {
                var files = Directory.GetFiles(_dataPath, "*" + _config.FileExtension);
                var totalSize = files.Sum(f => new FileInfo(f).Length);
                var lastModified = files.Length > 0 ? files.Max(f => File.GetLastWriteTime(f)) : DateTime.MinValue;

                return Task.FromResult(new StorageStatistics
                {
                    StorageType = StorageType.JsonFile,
                    ItemCount = files.Length,
                    TotalSize = totalSize,
                    AvailableSpace = GetAvailableSpace(),
                    LastAccessTime = DateTime.Now,
                    LastModifiedTime = lastModified,
                    IsHealthy = true
                });
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Failed to get statistics: {ex.Message}", LogCategory.Core);
                return Task.FromResult(new StorageStatistics
                {
                    StorageType = StorageType.JsonFile,
                    IsHealthy = false
                });
            }
        }

        /// <summary>释放 JSON 文件存储提供者并重置初始化状态。</summary>
        public void Dispose()
        {
            _isInitialized = false;
            FrameworkLogger.Debug("JsonFileStorage disposed", LogCategory.Core);
            GC.SuppressFinalize(this);
        }

        private string GetFilePath(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key == "." || key == ".." || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || key.IndexOfAny(new[] { '/', '\\' }) >= 0)
                throw new ArgumentException("Storage keys must be file names without directory separators.", nameof(key));
            if (string.IsNullOrEmpty(_config.FileExtension) || _config.FileExtension.IndexOfAny(new[] { '/', '\\' }) >= 0)
                throw new ArgumentException("FileExtension must not contain a directory path.");
            return Path.Combine(_dataPath, key + _config.FileExtension);
        }

        private string EncryptString(string plainText)
        {
            // 简单的XOR加密实现
            if (string.IsNullOrEmpty(plainText))
                return plainText;

            var key = _config.EncryptionKey ?? "DefaultKey";
            var result = new char[plainText.Length];

            for (int i = 0; i < plainText.Length; i++)
            {
                result[i] = (char)(plainText[i] ^ key[i % key.Length]);
            }

            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new string(result)));
        }

        private string DecryptString(string encryptedText)
        {
            // 简单的XOR解密实现
            if (string.IsNullOrEmpty(encryptedText))
                return encryptedText;

            var bytes = Convert.FromBase64String(encryptedText);
            var encrypted = FileStorageIO.DecodeJson(bytes);
            var key = _config.EncryptionKey ?? "DefaultKey";
            var result = new char[encrypted.Length];
            for (int i = 0; i < encrypted.Length; i++)
            {
                result[i] = (char)(encrypted[i] ^ key[i % key.Length]);
            }
            return new string(result);
        }

        private static byte[] CompressString(string text)
        {
            return FileStorageIO.Compress(System.Text.Encoding.UTF8.GetBytes(text));
        }

        private static string DecompressString(byte[] compressed)
        {
            return FileStorageIO.DecodeJson(FileStorageIO.Decompress(compressed));
        }

        private long GetAvailableSpace()
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(_dataPath));
                return drive.AvailableFreeSpace;
            }
            catch
            {
                return long.MaxValue; // 如果无法获取，返回最大值
            }
        }
    }
}
