using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using TrunkDuel.Application.Journey;
using ChapterRow = TrunkDuel.Application.Configuration.JourneyChapter;

namespace TrunkDuel.Application.Tests.Journey
{
    public sealed class JourneyCatalogTests
    {
        [Test]
        public async Task TheEmbeddedJourneyHasThreeOrderedObjectivesAndTheirOwnRewards()
        {
            var catalog = await JourneyCatalog.LoadAsync();

            Assert.That(catalog.Chapters.Select(chapter =>
                (chapter.Id, chapter.Title, chapter.Source, chapter.Target, chapter.Gold, chapter.Shards)), Is.EqualTo(new[]
            {
                (1, "First Steps", JourneySource.CompetitiveMatches, 1, 4, 0),
                (2, "Hold the Line", JourneySource.CoopFirstClear, 1, 0, 2),
                (3, "Into the Realm", JourneySource.RealmStars, 3, 6, 1)
            }));
        }

        [TestCase(0, false, 0, 0, 0, 0)]
        [TestCase(0, true, 2, 0, 1, 2)]
        [TestCase(8, false, 11, 1, 0, 3)]
        [TestCase(-1, true, -9, 0, 1, 0)]
        public async Task EachChapterCountsOnlyItsOwnProgressSourceAndCapsAtTheTarget(int matches, bool coopClear,
            int stars, int first, int second, int third)
        {
            var catalog = await JourneyCatalog.LoadAsync();
            var facts = new JourneyFacts(matches, coopClear, stars);

            Assert.That(catalog.Chapters.Select(chapter => chapter.Progress(facts)), Is.EqualTo(new[] { first, second, third }));
        }

        [TestCase("Typo", 1, 4, 0, "unknown progress source")]
        [TestCase("CompetitiveMatches", 0, 4, 0, "invalid target")]
        [TestCase("CoopFirstClear", 2, 0, 2, "invalid target")]
        [TestCase("RealmStars", 3, 0, 0, "expected a positive gold or shard reward")]
        [TestCase("RealmStars", 3, -1, 3, "expected a positive gold or shard reward")]
        public async Task InvalidChapterRowsReportTheirId(string source, int target, int gold, int shards, string detail)
        {
            var chapter = new ChapterRow
            {
                Id = 4, Title = "Test", Objective = "Validate the row", Source = source,
                Target = target, Gold = gold, Shards = shards
            };
            byte[] data = await SerializeAsync(chapter);

            var error = Assert.ThrowsAsync<ConfigurationValidationException>(() => JourneyCatalog.LoadAsync(data));
            Assert.That(error.Message, Does.Contain("JourneyChapter ID 4").And.Contain(detail));
        }

        [Test]
        public async Task AChapterSequenceRequiresAscendingPositiveIds()
        {
            byte[] data = await SerializeAsync(CreateChapter(2), CreateChapter(1));

            var error = Assert.ThrowsAsync<ConfigurationValidationException>(() => JourneyCatalog.LoadAsync(data));
            Assert.That(error.Message, Does.Contain("JourneyChapter ID 1").And.Contain("ascending positive IDs"));
        }

        [TestCase(0)]
        [TestCase(65)]
        public async Task AChapterSequenceMustFitTheSupportedRange(int count)
        {
            byte[] data = await SerializeAsync(Enumerable.Range(1, count).Select(CreateChapter).ToArray());

            var error = Assert.ThrowsAsync<ConfigurationValidationException>(() => JourneyCatalog.LoadAsync(data));
            Assert.That(error.Message, Does.Contain("requires 1 to 64 chapters"));
        }

        private static ChapterRow CreateChapter(int id) => new ChapterRow
        {
            Id = id, Title = "Test", Objective = "Finish a match", Source = "CompetitiveMatches", Target = 1, Gold = 4
        };

        private static Task<byte[]> SerializeAsync(params ChapterRow[] chapters) => new JsonSerializer().SerializeAsync(
            new ConfigTableDocument<ChapterRow> { SchemaHash = ChapterRow.SchemaHash, Rows = chapters.ToList() });
    }
}
