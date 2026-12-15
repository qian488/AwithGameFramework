using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Foundation.DataPersistence;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace AwithGameFrame.Data.Tests
{
    [TestFixture]
    public class DataStorageCoverageTests
    {
        private string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "AwithGameFrame.DataCoverage", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            DatabaseFactory.Clear();
            SerializerFactory.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            DatabaseFactory.Clear();
            SerializerFactory.Clear();
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
            {
                try { Directory.Delete(root, recursive: true); }
                catch (IOException) { }
            }
        }

        [Test]
        public async Task DatabaseStorageProvider_FullCrudLifecycleAndReopenWithSqlite()
        {
            DatabaseFactory.Initialize();
            DatabaseFactory.RegisterProvider(DatabaseType.SQLite, () => new AdoDatabaseProvider(
                DatabaseType.SQLite,
                connectionString => new SqliteConnection(connectionString.Replace(";Version=3;", string.Empty, StringComparison.OrdinalIgnoreCase))));

            Assert.That(DatabaseFactory.IsDatabaseTypeSupported(DatabaseType.SQLite), Is.True);
            Assert.That(DatabaseFactory.GetSupportedDatabaseTypes(), Contains.Item(DatabaseType.SQLite));

            var config = new DataPersistenceConfig
            {
                DataRootPath = root,
                DatabaseName = "provider-test.db"
            };

            await using (var storage = new DatabaseStorageProvider(DatabaseType.SQLite, "kv_store"))
            {
                Assert.That(storage.StorageType, Is.EqualTo(StorageType.Database));
                Assert.That(storage.DatabaseType, Is.EqualTo(DatabaseType.SQLite));
                Assert.That(storage.Name, Is.EqualTo("Database_SQLite"));

                // Uninitialized operations report safe defaults / NotInitialized.
                Assert.That(await storage.SaveAsync("k1", new byte[] { 1 }), Is.EqualTo(DataOperationResult.NotInitialized));
                Assert.That((await storage.LoadAsync("k1")).result, Is.EqualTo(DataOperationResult.NotInitialized));
                Assert.That(await storage.DeleteAsync("k1"), Is.EqualTo(DataOperationResult.NotInitialized));
                Assert.That(await storage.ExistsAsync("k1"), Is.False);
                Assert.That(await storage.GetAllKeysAsync(), Is.Empty);
                Assert.That(await storage.ClearAsync(), Is.EqualTo(DataOperationResult.NotInitialized));
                Assert.That((await storage.GetStatisticsAsync()).ItemCount, Is.Zero);

                Assert.That(await storage.InitializeAsync((object)config), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.InitializeAsync((object)config), Is.EqualTo(DataOperationResult.Success));
                Assert.That(storage.IsInitialized, Is.True);

                byte[] raw = { 1, 2, 3, 250, 255 };
                Assert.That(await storage.SaveAsync("raw-key", raw), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.ExistsAsync("raw-key"), Is.True);
                Assert.That(await storage.ExistsAsync("missing-key"), Is.False);

                var loadedRaw = await storage.LoadAsync("raw-key");
                Assert.That(loadedRaw.result, Is.EqualTo(DataOperationResult.Success));
                Assert.That(loadedRaw.data, Is.EqualTo(raw));
                Assert.That((await storage.LoadAsync("missing-key")).result, Is.EqualTo(DataOperationResult.NotFound));

                var model = new SampleRecord { Id = 42, Label = "hero" };
                Assert.That(await storage.SaveAsync("typed-key", model), Is.EqualTo(DataOperationResult.Success));
                var loadedModel = await storage.LoadAsync<SampleRecord>("typed-key");
                Assert.That(loadedModel.result, Is.EqualTo(DataOperationResult.Success));
                Assert.That(loadedModel.data.Id, Is.EqualTo(42));
                Assert.That(loadedModel.data.Label, Is.EqualTo("hero"));
                Assert.That((await storage.LoadAsync<SampleRecord>("missing-key")).result, Is.EqualTo(DataOperationResult.NotFound));

                var keys = await storage.GetAllKeysAsync();
                Assert.That(keys, Is.EquivalentTo(new[] { "raw-key", "typed-key" }));

                var stats = await storage.GetStatisticsAsync();
                Assert.That(stats.StorageType, Is.EqualTo(StorageType.Database));
                Assert.That(stats.ItemCount, Is.EqualTo(2));
                Assert.That(stats.TotalSize, Is.GreaterThan(0));

                Assert.That(await storage.DeleteAsync("raw-key"), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.ExistsAsync("raw-key"), Is.False);
            }

            // Reopen the same SQLite file via explicit StorageConfig and clear it.
            var explicitConfig = StorageConfig.Default;
            explicitConfig.databasePath = Path.Combine(root, "provider-test.db");
            var snapshot = explicitConfig.CreateSnapshot();
            Assert.That(snapshot.databasePath, Is.EqualTo(explicitConfig.databasePath));

            var reopened = new DatabaseStorageProvider(DatabaseType.SQLite, "kv_store");
            try
            {
                Assert.That(await reopened.InitializeAsync(explicitConfig), Is.EqualTo(DataOperationResult.Success));
                var restored = await reopened.LoadAsync<SampleRecord>("typed-key");
                Assert.That(restored.result, Is.EqualTo(DataOperationResult.Success));
                Assert.That(restored.data.Label, Is.EqualTo("hero"));

                Assert.That(await reopened.ClearAsync(), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await reopened.GetAllKeysAsync(), Is.Empty);
            }
            finally
            {
                await reopened.DisposeAsync();
            }

            // Re-initializing after DisposeAsync works cleanly.
            Assert.That(await reopened.InitializeAsync(explicitConfig), Is.EqualTo(DataOperationResult.Success));
            reopened.Dispose();
            await reopened.DisposeAsync();
        }

        [Test]
        public void DatabaseFactory_ValidatesTypeAndFactoryRegistration()
        {
            Assert.Throws<ArgumentNullException>(() => DatabaseFactory.RegisterProvider(DatabaseType.SQLite, (Type)null));
            Assert.Throws<ArgumentNullException>(() => DatabaseFactory.RegisterProvider(DatabaseType.SQLite, (Func<IDatabaseProvider>)null));
            Assert.Throws<ArgumentException>(() => DatabaseFactory.RegisterProvider(DatabaseType.SQLite, typeof(string)));

            DatabaseFactory.RegisterProvider(DatabaseType.MySQL, typeof(StubDatabaseProvider));
            var created = DatabaseFactory.CreateProvider(DatabaseType.MySQL);
            Assert.That(created, Is.TypeOf<StubDatabaseProvider>());
            Assert.That(DatabaseFactory.IsDatabaseTypeSupported(DatabaseType.MySQL), Is.True);
        }

        [TestCase(StorageType.JsonFile)]
        [TestCase(StorageType.BinaryFile)]
        public async Task FileStorage_FullCrudEncryptionCompressionAndErrorPaths(StorageType type)
        {
            IStorageProvider Create() => type == StorageType.JsonFile ? (IStorageProvider)new JsonFileStorage() : new BinaryFileStorage();

            using (var uninitialized = Create())
            {
                Assert.That(uninitialized.StorageType, Is.EqualTo(type));
                Assert.That(await uninitialized.SaveAsync("a", new byte[] { 1 }), Is.EqualTo(DataOperationResult.Failed));
                Assert.That((await uninitialized.LoadAsync("a")).result, Is.EqualTo(DataOperationResult.Failed));
                Assert.That(await uninitialized.SaveAsync("a", new SampleRecord()), Is.EqualTo(DataOperationResult.Failed));
                Assert.That((await uninitialized.LoadAsync<SampleRecord>("a")).result, Is.EqualTo(DataOperationResult.Failed));
                Assert.That(await uninitialized.DeleteAsync("a"), Is.EqualTo(DataOperationResult.Failed));
                Assert.That(await uninitialized.ExistsAsync("a"), Is.False);
                Assert.That(await uninitialized.GetAllKeysAsync(), Is.Empty);
                Assert.That(await uninitialized.ClearAsync(), Is.EqualTo(DataOperationResult.Failed));
                Assert.That((await uninitialized.GetStatisticsAsync()).IsHealthy, Is.False);
            }

            var config = new DataPersistenceConfig
            {
                DataRootPath = root,
                EnableCompression = true,
                CompressionAlgorithm = CompressionAlgorithm.GZip,
                EnableEncryption = true,
                EncryptionAlgorithm = EncryptionAlgorithm.XOR,
                EncryptionKey = "unit-test-xor-key"
            };

            using (var storage = Create())
            {
                Assert.That(await storage.InitializeAsync(config), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.InitializeAsync(config), Is.EqualTo(DataOperationResult.Success));

                byte[] payload = Encoding.UTF8.GetBytes("{\"raw\":true}");
                Assert.That(await storage.SaveAsync("bytes-key", payload), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.ExistsAsync("bytes-key"), Is.True);
                var loadedBytes = await storage.LoadAsync("bytes-key");
                Assert.That(loadedBytes.result, Is.EqualTo(DataOperationResult.Success));
                Assert.That(loadedBytes.data, Is.EqualTo(payload));
                Assert.That((await storage.LoadAsync("missing")).result, Is.EqualTo(DataOperationResult.NotFound));

                var record = new SampleRecord { Id = 9, Label = "encrypted" };
                Assert.That(await storage.SaveAsync("typed-key", record), Is.EqualTo(DataOperationResult.Success));
                var loadedRecord = await storage.LoadAsync<SampleRecord>("typed-key");
                Assert.That(loadedRecord.result, Is.EqualTo(DataOperationResult.Success));
                Assert.That(loadedRecord.data.Id, Is.EqualTo(9));
                Assert.That(loadedRecord.data.Label, Is.EqualTo("encrypted"));

                var keys = await storage.GetAllKeysAsync();
                Assert.That(keys, Is.EquivalentTo(new[] { "bytes-key", "typed-key" }));

                var stats = await storage.GetStatisticsAsync();
                Assert.That(stats.IsHealthy, Is.True);
                Assert.That(stats.ItemCount, Is.EqualTo(2));
                Assert.That(stats.TotalSize, Is.GreaterThan(0));

                Assert.That(await storage.DeleteAsync("bytes-key"), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.DeleteAsync("bytes-key"), Is.EqualTo(DataOperationResult.NotFound));
                Assert.That(await storage.ExistsAsync("bytes-key"), Is.False);

                // Path traversal keys are rejected cleanly.
                Assert.That(await storage.SaveAsync("../escape", payload), Is.EqualTo(DataOperationResult.Failed));

                Assert.That(await storage.ClearAsync(), Is.EqualTo(DataOperationResult.Success));
                Assert.That(await storage.GetAllKeysAsync(), Is.Empty);
            }
        }

        [Test]
        public async Task SerializerFactoryAndCodecs_CoverStringSizeAndCustomRegistration()
        {
            Assert.That(SerializerFactory.GetSupportedFormats(), Is.EquivalentTo(new[] { SerializationFormat.Json, SerializationFormat.Binary }));
            Assert.Throws<ArgumentNullException>(() => SerializerFactory.RegisterSerializer(SerializationFormat.MessagePack, null));

            var json = SerializerFactory.CreateSerializer(SerializationFormat.Json, new SerializationConfig { PrettyPrint = true, IgnoreNullValues = true });
            var binary = SerializerFactory.CreateSerializer(SerializationFormat.Binary, new SerializationConfig { EnableCompression = true });
            Assert.That(json.Format, Is.EqualTo(SerializationFormat.Json));
            Assert.That(json.SupportsCompression, Is.False);
            Assert.That(binary.Format, Is.EqualTo(SerializationFormat.Binary));
            Assert.That(binary.SupportsCompression, Is.True);

            var record = new SampleRecord { Id = 7, Label = "codec" };
            string jsonText = await json.SerializeToStringAsync(record);
            Assert.That(jsonText, Does.Contain("codec"));
            Assert.That((await json.DeserializeFromStringAsync<SampleRecord>(jsonText)).Id, Is.EqualTo(7));
            Assert.That(await json.GetSerializedSizeAsync(record), Is.GreaterThan(0));
            Assert.That(await json.SerializeAsync<SampleRecord>(null), Is.EqualTo(Encoding.UTF8.GetBytes("null")));

            string binaryText = await binary.SerializeToStringAsync(record);
            Assert.That((await binary.DeserializeFromStringAsync<SampleRecord>(binaryText)).Id, Is.EqualTo(7));
            Assert.That(await binary.GetSerializedSizeAsync(record), Is.GreaterThan(0));
            Assert.That(await binary.SerializeAsync<SampleRecord>(null), Is.Empty);
            Assert.That(await binary.DeserializeAsync<SampleRecord>(Array.Empty<byte>()), Is.Null);

            SerializerFactory.RegisterSerializer(SerializationFormat.MessagePack, _ => new JsonSerializer());
            Assert.Throws<InvalidOperationException>(() => SerializerFactory.CreateSerializer(SerializationFormat.MessagePack));

            SerializerFactory.RegisterSerializer(SerializationFormat.MessagePack, _ => new StubSerializer(SerializationFormat.MessagePack));
            Assert.That(SerializerFactory.IsFormatSupported(SerializationFormat.MessagePack), Is.True);
            Assert.That(SerializerFactory.CreateSerializer(SerializationFormat.MessagePack).Format, Is.EqualTo(SerializationFormat.MessagePack));
        }

        public sealed class SampleRecord
        {
            public int Id { get; set; }
            public string Label { get; set; }
        }

        private sealed class StubDatabaseProvider : IDatabaseProvider
        {
            public DatabaseType DatabaseType => DatabaseType.MySQL;
            public bool IsConnected => false;
            public string ConnectionString => string.Empty;
            public Task<DataOperationResult> InitializeAsync(string connectionString) => Task.FromResult(DataOperationResult.Success);
            public Task<DataOperationResult> CloseAsync() => Task.FromResult(DataOperationResult.Success);
            public Task<DataOperationResult> ExecuteAsync(string sql, Dictionary<string, object> parameters = null) => Task.FromResult(DataOperationResult.Success);
            public Task<(T data, DataOperationResult result)> QuerySingleAsync<T>(string sql, Dictionary<string, object> parameters = null) => Task.FromResult((default(T), DataOperationResult.NotFound));
            public Task<(List<T> data, DataOperationResult result)> QueryAsync<T>(string sql, Dictionary<string, object> parameters = null) => Task.FromResult((new List<T>(), DataOperationResult.Success));
            public Task<IDatabaseTransaction> BeginTransactionAsync() => Task.FromResult<IDatabaseTransaction>(null);
            public Task<bool> TableExistsAsync(string tableName) => Task.FromResult(false);
            public Task<DataOperationResult> CreateTableAsync(string tableName, Dictionary<string, string> columns) => Task.FromResult(DataOperationResult.Success);
            public Task<DataOperationResult> DropTableAsync(string tableName) => Task.FromResult(DataOperationResult.Success);
        }

        private sealed class StubSerializer : ISerializer
        {
            public StubSerializer(SerializationFormat format) => Format = format;
            public SerializationFormat Format { get; }
            public bool SupportsCompression => false;
            public Task<byte[]> SerializeAsync<T>(T obj) => Task.FromResult(Array.Empty<byte>());
            public Task<T> DeserializeAsync<T>(byte[] data) => Task.FromResult(default(T));
            public Task<string> SerializeToStringAsync<T>(T obj) => Task.FromResult(string.Empty);
            public Task<T> DeserializeFromStringAsync<T>(string data) => Task.FromResult(default(T));
            public bool IsValidData(byte[] data) => true;
            public Task<int> GetSerializedSizeAsync<T>(T obj) => Task.FromResult(0);
        }
    }
}
