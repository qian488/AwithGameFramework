using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using Newtonsoft.Json;
using TrunkDuel.Domain.TrunkDuel;
using JsonSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Application.TrunkDuel
{
    public enum DuelTutorialStep
    {
        FirstSummon, FirstMerge, FirstReady, FirstBattle,
        SecondSell, SecondSummon, SecondBlessing, SecondReady, SecondBattle, RetrySecond, Completed
    }

    public sealed class DuelTutorialSession
    {
        private const int Slot = 0;
        private const int ContentVersion = 1;
        private const uint Seed = 2;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> SaveGates = new ConcurrentDictionary<string, SemaphoreSlim>(
            Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private readonly IDuelTutorialProgressStore saves;
        private readonly SemaphoreSlim saveGate;
        private int checkpoint;
        private bool savedCompletion;
        private int savedCheckpoint;

        private DuelTutorialSession(DuelRules source, IDuelTutorialProgressStore saves, SemaphoreSlim gate, DuelTutorialProgress progress)
        {
            if (source.Columns < 2 || source.Rows < 2 || source.Blessings.Count < 2)
                throw new ArgumentException("M098 requires a board at least two cells wide and high and two blessings.", nameof(source));

            var heroes = new[] { 1, 2, 3 }.Select(id => source.Heroes.Single(hero => hero.Id == id)).ToArray();
            Rules = new DuelRules(source.Columns, source.Rows, 2, 2, Math.Max(source.FoodPerRound, checked(2 * source.SummonCost)),
                source.SummonCost, source.PrepareTicks, source.BattleTicks, heroes, 2, source.Blessings);
            this.saves = saves;
            saveGate = gate;
            checkpoint = savedCheckpoint = progress.CheckpointRound;
            savedCompletion = progress.Completed;
            StartRound(checkpoint);
            if (savedCompletion) Step = DuelTutorialStep.Completed;
        }

        public DuelRules Rules { get; }
        public DuelSession Match { get; private set; }
        public DuelTutorialStep Step { get; private set; }
        public bool CanSave => checkpoint > savedCheckpoint || (Step == DuelTutorialStep.Completed && !savedCompletion);
        public int SummonsRemaining { get; private set; }

        public static Task<DuelTutorialSession> LoadAsync(DuelRules rules, string saveDirectory,
            CancellationToken token = default)
        {
            var saves = new VersionedSaveService<DuelTutorialProgress>(saveDirectory, new JsonSerializer(), 1, maxSlots: 1);
            var gate = SaveGates.GetOrAdd(saves.GetFilePath(Slot), _ => new SemaphoreSlim(1, 1));
            return LoadAsync(rules, new FileProgressStore(saves), gate, token);
        }

        public static Task<DuelTutorialSession> LoadAsync(DuelRules rules, IDuelTutorialProgressStore saves,
            CancellationToken token = default) =>
            LoadAsync(rules, saves, new SemaphoreSlim(1, 1), token);

        private static async Task<DuelTutorialSession> LoadAsync(DuelRules rules, IDuelTutorialProgressStore saves,
            SemaphoreSlim gate, CancellationToken token)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (saves == null) throw new ArgumentNullException(nameof(saves));
            var progress = await ReadProgressAsync(saves, token).ConfigureAwait(false);
            return new DuelTutorialSession(rules, saves, gate, progress);
        }

        public bool CanApply(DuelCommandKind kind) => Step switch
        {
            DuelTutorialStep.FirstSummon or DuelTutorialStep.SecondSummon => kind == DuelCommandKind.Summon,
            DuelTutorialStep.FirstMerge => kind == DuelCommandKind.Merge,
            DuelTutorialStep.FirstReady or DuelTutorialStep.SecondReady => kind == DuelCommandKind.Ready,
            DuelTutorialStep.SecondSell => kind == DuelCommandKind.Sell,
            DuelTutorialStep.SecondBlessing => kind == DuelCommandKind.ChooseBlessing,
            _ => false
        };

        public bool Apply(DuelCommand command)
        {
            if (!CanApply(command.Kind) || !Match.Apply(0, command)) return false;
            switch (Step)
            {
                case DuelTutorialStep.FirstSummon:
                    if (--SummonsRemaining == 0) Step = DuelTutorialStep.FirstMerge;
                    break;
                case DuelTutorialStep.FirstMerge:
                    Step = DuelTutorialStep.FirstReady;
                    break;
                case DuelTutorialStep.FirstReady:
                    Step = DuelTutorialStep.FirstBattle;
                    break;
                case DuelTutorialStep.SecondSell:
                    Step = DuelTutorialStep.SecondSummon;
                    SummonsRemaining = 1;
                    break;
                case DuelTutorialStep.SecondSummon:
                    Step = DuelTutorialStep.SecondBlessing;
                    SummonsRemaining = 0;
                    break;
                case DuelTutorialStep.SecondBlessing:
                    Step = DuelTutorialStep.SecondReady;
                    break;
                case DuelTutorialStep.SecondReady:
                    Step = DuelTutorialStep.SecondBattle;
                    break;
            }
            UpdateBattleStep();
            return true;
        }

        public void Tick()
        {
            if (Step is not (DuelTutorialStep.FirstBattle or DuelTutorialStep.SecondBattle)) return;
            Match.Step();
            UpdateBattleStep();
        }

        public void RestartRound() => StartRound(Match.Round);

        public void Replay() => StartRound(1);

        public async Task SaveAsync(CancellationToken token = default)
        {
            if (!CanSave) return;
            int nextCheckpoint = checkpoint;
            bool nextCompletion = Step == DuelTutorialStep.Completed;
            await saveGate.WaitAsync(token);
            try
            {
                var progress = await ReadProgressAsync(saves, token);
                if (progress.CheckpointRound < nextCheckpoint || (!progress.Completed && nextCompletion))
                {
                    progress.CheckpointRound = Math.Max(progress.CheckpointRound, nextCheckpoint);
                    progress.Completed |= nextCompletion;
                    await saves.WriteAsync(progress, token);
                }
                savedCheckpoint = progress.CheckpointRound;
                savedCompletion = progress.Completed;
            }
            finally { saveGate.Release(); }
        }

        private static async Task<DuelTutorialProgress> ReadProgressAsync(IDuelTutorialProgressStore saves,
            CancellationToken token)
        {
            var progress = await saves.ReadAsync(token).ConfigureAwait(false);
            if (progress == null || progress.Version < ContentVersion)
                return new DuelTutorialProgress { Version = ContentVersion, CheckpointRound = 1 };

            if (progress.Version != ContentVersion || progress.CheckpointRound is < 1 or > 2 ||
                (progress.Completed && progress.CheckpointRound != 2))
                throw new InvalidDataException("Invalid M098 tutorial progress.");
            return progress;
        }

        private void UpdateBattleStep()
        {
            if (Step == DuelTutorialStep.FirstBattle)
            {
                if (Match.Phase == DuelPhase.RoundResult) checkpoint = 2;
                if (Match.Round == 2) StartRound(2);
            }
            else if (Step == DuelTutorialStep.SecondBattle && Match.Phase == DuelPhase.Finished)
                Step = Match.Winner == 0 ? DuelTutorialStep.Completed : DuelTutorialStep.RetrySecond;
        }

        private void StartRound(int round)
        {
            var match = new DuelSession(Rules, Seed, versusHuman: true);
            match.Start();
            if (round == 2)
            {
                // Advance the regular round schedule using an empty draw before placing the checkpoint board.
                match.Ready(0);
                match.Ready(1);
                while (match.Phase == DuelPhase.RoundResult) match.Step();
                Place(match.Player, 0, 1);
                Place(match.Player, 1, 1);
                Place(match.Player, Rules.Columns, 2);
                Place(match.Opponent, 0, 3);
                Step = DuelTutorialStep.SecondSell;
                SummonsRemaining = 0;
            }
            else
            {
                Place(match.Player, Rules.Columns, 2);
                Place(match.Player, Rules.Columns + 1, 3);
                Place(match.Opponent, 0, 3);
                Step = DuelTutorialStep.FirstSummon;
                SummonsRemaining = 2;
            }
            match.Ready(1);
            Match = match;
        }

        private static void Place(DuelBoard board, int slot, int hero)
        {
            if (!board.TryPlaceStartingHero(slot, hero))
                throw new InvalidOperationException("The M098 starting lineup could not be placed.");
        }

        private sealed class FileProgressStore : IDuelTutorialProgressStore
        {
            private readonly VersionedSaveService<DuelTutorialProgress> saves;

            public FileProgressStore(VersionedSaveService<DuelTutorialProgress> saves) => this.saves = saves;

            public async Task<DuelTutorialProgress> ReadAsync(CancellationToken token) =>
                (await saves.LoadAsync(Slot, token).ConfigureAwait(false)).Data;

            public Task WriteAsync(DuelTutorialProgress progress, CancellationToken token) =>
                saves.SaveAsync(Slot, progress, "M098 tutorial progress", token);
        }
    }

    public interface IDuelTutorialProgressStore
    {
        Task<DuelTutorialProgress> ReadAsync(CancellationToken token);
        Task WriteAsync(DuelTutorialProgress progress, CancellationToken token);
    }

    public sealed class DuelTutorialProgress
    {
        [JsonProperty(Required = Required.Always)] public int Version { get; set; }
        [JsonProperty(Required = Required.Always)] public int CheckpointRound { get; set; }
        [JsonProperty(Required = Required.Always)] public bool Completed { get; set; }
    }
}
