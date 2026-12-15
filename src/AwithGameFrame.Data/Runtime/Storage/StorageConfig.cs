using System;

namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>
    /// 存储配置
    /// 支持各种存储方式的配置
    /// </summary>
    [Serializable]
    public class StorageConfig
    {
        /// <summary>基础存储路径。</summary>
        public string storagePath = "";
        /// <summary>存储键前缀。</summary>
        public string keyPrefix = "";
        /// <summary>是否启用压缩。</summary>
        public bool enableCompression = true;
        /// <summary>是否启用加密。</summary>
        public bool enableEncryption = false;
        /// <summary>加密密钥。</summary>
        public string encryptionKey = "";

        /// <summary>SQLite 等本地数据库文件路径。</summary>
        public string databasePath = "game_data.db";
        /// <summary>远程数据库主机地址。</summary>
        public string databaseHost = "localhost";
        /// <summary>数据库名称。</summary>
        public string databaseName = "game_data";
        /// <summary>数据库登录用户名。</summary>
        public string databaseUser = "root";
        /// <summary>数据库登录密码。</summary>
        public string databasePassword = "";
        /// <summary>数据库服务端口。</summary>
        public int databasePort = 3306;
        /// <summary>数据库连接超时时间（秒）。</summary>
        public int connectionTimeout = 30;
        /// <summary>数据库命令执行超时时间（秒）。</summary>
        public int commandTimeout = 30;

        /// <summary>文件存储使用的文件扩展名。</summary>
        public string fileExtension = ".dat";
        /// <summary>写入时是否创建备份。</summary>
        public bool createBackup = true;
        /// <summary>保留的最大备份数量。</summary>
        public int maxBackupCount = 5;

        /// <summary>最大缓存条目数。</summary>
        public int maxCacheSize = 1000;
        /// <summary>是否启用异步操作。</summary>
        public bool enableAsyncOperations = true;
        /// <summary>批处理单次操作的条目数。</summary>
        public int batchSize = 100;

        /// <summary>
        /// 获取默认配置
        /// </summary>
        public static StorageConfig Default => new StorageConfig();

        internal StorageConfig CreateSnapshot() => (StorageConfig)MemberwiseClone();
    }
}
