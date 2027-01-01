using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using ChapterRow = TrunkDuel.Application.Configuration.JourneyChapter;

namespace TrunkDuel.Application.Journey
{
    public enum JourneySource
    {
        CompetitiveMatches,
        CoopFirstClear,
        RealmStars
    }

    public sealed class JourneyChapter
    {
        internal JourneyChapter(ChapterRow row, JourneySource source)
        {
            Id = row.Id;
            Title = row.Title;
            Objective = row.Objective;
            Source = source;
            Target = row.Target;
            Gold = row.Gold;
            Shards = row.Shards;
        }

        public int Id { get; }
        public string Title { get; }
        public string Objective { get; }
        public JourneySource Source { get; }
        public int Target { get; }
        public int Gold { get; }
        public int Shards { get; }

        public int Progress(JourneyFacts facts)
        {
            int available = Source switch
            {
                JourneySource.CompetitiveMatches => facts.CompetitiveMatches,
                JourneySource.CoopFirstClear => facts.CoopFirstClear ? 1 : 0,
                JourneySource.RealmStars => facts.RealmStars,
                _ => throw new InvalidOperationException($"Journey chapter {Id} has an unknown progress source.")
            };
            return Math.Clamp(available, 0, Target);
        }
    }

    public sealed class JourneyCatalog
    {
        private const string ResourceName = "TrunkDuel.TrunkDuel.Journey.json";
        private const int MaxChapters = 64;

        private JourneyCatalog(JourneyChapter[] chapters) => Chapters = Array.AsReadOnly(chapters);

        public IReadOnlyList<JourneyChapter> Chapters { get; }

        public static async Task<JourneyCatalog> LoadAsync(CancellationToken token = default)
        {
            using var stream = typeof(JourneyCatalog).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Missing embedded configuration '{ResourceName}'.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            return await LoadAsync(bytes.ToArray(), token).ConfigureAwait(false);
        }

        public static async Task<JourneyCatalog> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken token = default)
        {
            var table = await ConfigTable<ChapterRow>.LoadAsync(data.ToArray(), new JsonSerializer(),
                ChapterRow.SchemaHash, row => row.Id, token).ConfigureAwait(false);
            if (table.Rows.Count is < 1 or > MaxChapters)
                throw new ConfigurationValidationException($"JourneyChapter requires 1 to {MaxChapters} chapters.");

            var chapters = new JourneyChapter[table.Rows.Count];
            int previousId = 0;
            for (int index = 0; index < chapters.Length; index++)
            {
                var row = table.Rows[index];
                if (row.Id <= previousId || string.IsNullOrWhiteSpace(row.Title) || string.IsNullOrWhiteSpace(row.Objective))
                    throw InvalidRow(row, "expected ascending positive IDs, a title, and an objective");

                var source = row.Source switch
                {
                    nameof(JourneySource.CompetitiveMatches) => JourneySource.CompetitiveMatches,
                    nameof(JourneySource.CoopFirstClear) => JourneySource.CoopFirstClear,
                    nameof(JourneySource.RealmStars) => JourneySource.RealmStars,
                    _ => throw InvalidRow(row, "unknown progress source")
                };
                if (row.Target <= 0 || (source == JourneySource.CoopFirstClear && row.Target != 1))
                    throw InvalidRow(row, "invalid target for the progress source");
                if (row.Gold < 0 || row.Shards < 0 || (row.Gold == 0 && row.Shards == 0))
                    throw InvalidRow(row, "expected a positive gold or shard reward");

                chapters[index] = new JourneyChapter(row, source);
                previousId = row.Id;
            }

            return new JourneyCatalog(chapters);
        }

        private static ConfigurationValidationException InvalidRow(ChapterRow row, string detail) =>
            new ConfigurationValidationException($"JourneyChapter ID {row.Id}: {detail}.");
    }
}
