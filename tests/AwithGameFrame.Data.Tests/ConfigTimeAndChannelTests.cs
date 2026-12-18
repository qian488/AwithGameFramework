using System;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class ConfigTimeAndChannelTests
    {
        private string tempRoot;

        [SetUp]
        public void SetUp()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "ConfigTimeAndChannelTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (tempRoot != null && Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }

        [Test]
        public void ConfigTimestamp_ParsesExplicitOffsetsAndNormalizesToUtc()
        {
            ConfigTimestamp utc = ConfigTimestamp.Parse("2026-12-18T12:00:00Z");
            ConfigTimestamp beijing = ConfigTimestamp.Parse("2026-12-18T20:00:00+08:00");
            ConfigTimestamp naiveWithOffset = ConfigTimestamp.Parse("2026-12-18 20:00:00", TimeSpan.FromHours(8));

            Assert.Multiple(() =>
            {
                Assert.That(utc, Is.EqualTo(beijing));
                Assert.That(utc, Is.EqualTo(naiveWithOffset));
                Assert.That(utc.Utc.Offset, Is.EqualTo(TimeSpan.Zero));
                Assert.That(utc.ToIso8601Utc(), Is.EqualTo("2026-12-18T12:00:00Z"));
                Assert.That(ConfigTimestamp.FromUnixTimeSeconds(utc.UnixTimeSeconds), Is.EqualTo(utc));
            });
        }

        [Test]
        public void ConfigTimestamp_RejectsNaiveStringsWithoutExplicitDefaultOffset()
        {
            Assert.That(ConfigTimestamp.TryParse("2026-12-18 20:00:00", out _), Is.False);
            Assert.Throws<FormatException>(() => ConfigTimestamp.Parse("2026-12-18 20:00:00"));
            Assert.Throws<ArgumentOutOfRangeException>(() => ConfigTimestamp.Parse("2026-12-18 20:00:00", TimeSpan.FromHours(15)));
        }

        [Test]
        public void ConfigTimestamp_EvaluatesHalfOpenWindowsDeterministically()
        {
            ConfigTimestamp start = ConfigTimestamp.Parse("2026-12-18T00:00:00Z");
            ConfigTimestamp end = ConfigTimestamp.Parse("2026-12-19T00:00:00Z");

            Assert.Multiple(() =>
            {
                Assert.That(ConfigTimestamp.IsWithinWindow(start, start, end), Is.True);
                Assert.That(ConfigTimestamp.IsWithinWindow(ConfigTimestamp.Parse("2026-12-18T23:59:59Z"), start, end), Is.True);
                Assert.That(ConfigTimestamp.IsWithinWindow(end, start, end), Is.False);
                Assert.Throws<ArgumentException>(() => ConfigTimestamp.IsWithinWindow(start, end, start));
            });
        }

        [Test]
        public async Task StorageChannelLayout_IsolatesHotAndColdStorageChannelsAndRejectsTraversal()
        {
            var layout = new StorageChannelLayout(tempRoot);
            DataPersistenceConfig hotConfig = layout.CreateConfig(StorageChannel.HotState, "player-1");
            DataPersistenceConfig coldConfig = layout.CreateConfig(StorageChannel.ColdSnapshot, "player-1");

            using var hotStorage = new JsonFileStorage();
            using var coldStorage = new JsonFileStorage();
            Assert.That(await hotStorage.InitializeAsync(hotConfig), Is.EqualTo(DataOperationResult.Success));
            Assert.That(await coldStorage.InitializeAsync(coldConfig), Is.EqualTo(DataOperationResult.Success));

            Assert.That(await hotStorage.SaveAsync("cursor", 42), Is.EqualTo(DataOperationResult.Success));
            Assert.That(await coldStorage.SaveAsync("cursor", 999), Is.EqualTo(DataOperationResult.Success));

            var (hotValue, hotStatus) = await hotStorage.LoadAsync<int>("cursor");
            var (coldValue, coldStatus) = await coldStorage.LoadAsync<int>("cursor");

            Assert.Multiple(() =>
            {
                Assert.That(hotStatus, Is.EqualTo(DataOperationResult.Success));
                Assert.That(coldStatus, Is.EqualTo(DataOperationResult.Success));
                Assert.That(hotValue, Is.EqualTo(42));
                Assert.That(coldValue, Is.EqualTo(999));
                Assert.That(layout.GetChannelDirectory(StorageChannel.ReplayArchive), Does.EndWith("replays"));
                Assert.That(layout.GetChannelDirectory(StorageChannel.Cache), Does.EndWith("cache"));
                Assert.Throws<ArgumentException>(() => layout.GetChannelDirectory(StorageChannel.HotState, "../escape"));
                Assert.Throws<ArgumentException>(() => layout.GetChannelDirectory(StorageChannel.HotState, "a/b"));
            });
        }
    }
}
