using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Application.Configuration;

namespace TrunkDuel.Application.Activities
{
    public sealed class DuelActivityCatalog
    {
        private const string ResourceName = "TrunkDuel.TrunkDuel.Activities.json";
        private const string DateFormat = "yyyy-MM-dd";
        private const int MaxActivityKeyLength = 32;
        private static readonly Regex ActivityKey = new Regex(@"\A[a-z][a-z0-9]*(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant);
        private readonly IReadOnlyList<(DuelActivity Row, DateTimeOffset FirstStart)> definitions;

        private DuelActivityCatalog(IReadOnlyList<(DuelActivity Row, DateTimeOffset FirstStart)> definitions) =>
            this.definitions = definitions;

        public static async Task<DuelActivityCatalog> LoadAsync(CancellationToken token = default)
        {
            using var stream = typeof(DuelActivityCatalog).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Missing embedded configuration '{ResourceName}'.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            return await LoadAsync(bytes.ToArray(), token).ConfigureAwait(false);
        }

        public static async Task<DuelActivityCatalog> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken token = default)
        {
            var table = await ConfigTable<DuelActivity>.LoadAsync(data.ToArray(), new JsonSerializer(),
                DuelActivity.SchemaHash, row => row.Id, token).ConfigureAwait(false);
            if (table.Rows.Count == 0) throw new ConfigurationValidationException("DuelActivity requires at least one activity.");

            var keys = new HashSet<string>(StringComparer.Ordinal);
            var definitions = new List<(DuelActivity, DateTimeOffset)>(table.Rows.Count);
            foreach (var row in table.Rows.OrderBy(row => row.Id))
            {
                if (row.Id <= 0 || string.IsNullOrEmpty(row.Key) || row.Key.Length > MaxActivityKeyLength ||
                    !ActivityKey.IsMatch(row.Key) || !keys.Add(row.Key) || string.IsNullOrWhiteSpace(row.Title) ||
                    string.IsNullOrWhiteSpace(row.Description))
                    throw InvalidRow(row, "invalid or duplicate activity identity");

                if (!DateTimeOffset.TryParseExact(row.FirstStartUtc, DateFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var firstStart))
                    throw InvalidRow(row, "FirstStartUtc must be a UTC date in yyyy-MM-dd form");
                long windowDays = (long)row.OpenDays + row.ClaimDays;
                if (row.OpenDays <= 0 || row.ClaimDays < 0 || row.RepeatDays < 0 ||
                    (row.RepeatDays > 0 && row.RepeatDays < windowDays) ||
                    windowDays > (DateTimeOffset.MaxValue - firstStart).Days)
                    throw InvalidRow(row, "invalid activity window or repeat interval");

                if (row.Target <= 0 || row.ProgressSource is not ("CompetitiveMatch" or "CoopFirstClear") ||
                    (row.ProgressSource == "CoopFirstClear" && (row.Target != 1 || row.RepeatDays != 0)))
                    throw InvalidRow(row, "invalid progress source or target");
                if (row.RewardGold < 0 || row.RewardShards < 0 || (row.RewardGold == 0 && row.RewardShards == 0))
                    throw InvalidRow(row, "reward must include positive gold or shards");

                definitions.Add((row, firstStart));
            }
            return new DuelActivityCatalog(definitions);
        }

        public DuelActivityOverview BuildView(DateTimeOffset now, IReadOnlyCollection<DateTimeOffset> competitiveMatches,
            DateTimeOffset? coopFirstClear, IReadOnlyCollection<string> claimed, int gold, int shards)
        {
            if (competitiveMatches == null) throw new ArgumentNullException(nameof(competitiveMatches));
            if (claimed == null) throw new ArgumentNullException(nameof(claimed));

            now = now.ToUniversalTime();
            var items = new List<DuelActivityItem>(definitions.Count);
            foreach (var (row, firstStart) in definitions)
            {
                DateTimeOffset start = firstStart;
                if (row.RepeatDays > 0 && now >= firstStart)
                {
                    int periods = (now - firstStart).Days / row.RepeatDays;
                    start = firstStart.AddDays(periods * row.RepeatDays);
                }
                DateTimeOffset end = AddDaysWithinClock(start, row.OpenDays);
                DateTimeOffset claimUntil = AddDaysWithinClock(end, row.ClaimDays);
                var phase = now < start ? DuelActivityPhase.Upcoming : now < end ? DuelActivityPhase.Open :
                    now < claimUntil ? DuelActivityPhase.ClaimOnly : DuelActivityPhase.Closed;
                string periodKey = row.Key + ":" + start.ToString(DateFormat, CultureInfo.InvariantCulture);
                bool IsInProgressWindow(DateTimeOffset timestamp) => timestamp >= start && timestamp < end && timestamp <= now;
                int progress = row.ProgressSource == "CompetitiveMatch"
                    ? competitiveMatches.Where(IsInProgressWindow).Take(row.Target).Count()
                    : coopFirstClear is { } clear && IsInProgressWindow(clear) ? 1 : 0;
                items.Add(new DuelActivityItem(row.Key, row.Title, row.Description, periodKey, phase, start, end,
                    claimUntil, progress, row.Target, row.RewardGold, row.RewardShards,
                    claimed.Contains(periodKey, StringComparer.Ordinal)));
            }
            return new DuelActivityOverview(now, gold, shards, items);
        }

        private static DateTimeOffset AddDaysWithinClock(DateTimeOffset start, int days) =>
            days > (DateTimeOffset.MaxValue - start).Days ? DateTimeOffset.MaxValue : start.AddDays(days);

        private static ConfigurationValidationException InvalidRow(DuelActivity row, string detail) =>
            new ConfigurationValidationException($"DuelActivity ID {row.Id}: {detail}.");
    }
}
