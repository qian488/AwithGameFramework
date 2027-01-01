using System;
using System.Collections.Generic;
using System.Linq;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Realm
{
    public sealed class RealmResultData
    {
        internal RealmResultData(int round, int stars) => (Round, Stars) = (round, stars);

        public int Round { get; }
        public int Stars { get; }
    }

    public sealed class RealmRun
    {
        public const int MaxCommands = 128;
        private readonly List<RealmCommand> commands = new List<RealmCommand>();
        private readonly int tickLimit;
        private int tick;

        public RealmRun(RealmCatalog catalog, int stageId, IReadOnlyList<int> formation)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (!catalog.TryGet(stageId, out var stage)) throw new ArgumentOutOfRangeException(nameof(stageId));
            if (formation == null || formation.Count != catalog.Rules.Heroes.Count || formation.Distinct().Count() != formation.Count)
                throw new ArgumentException("An Alien Realm formation requires one distinct hero per slot.", nameof(formation));

            var definitions = catalog.Rules.HeroDefinitions.ToDictionary(hero => hero.Id);
            var roster = formation.Select(id => definitions.TryGetValue(id, out var hero) ? hero :
                throw new ArgumentException($"Unknown Alien Realm hero {id}.", nameof(formation))).ToArray();
            Match = new DuelSession(catalog.Rules, stage.Trial.Seed, false, stage.Trial, roster);
            Commands = commands.AsReadOnly();
            tickLimit = checked(RealmCatalog.MaxRounds *
                (catalog.Rules.PrepareTicks + catalog.Rules.BattleTicks + DuelSession.RoundResultTicks));
        }

        public DuelSession Match { get; }
        public IReadOnlyList<RealmCommand> Commands { get; }
        public int Stars => Match.Phase == DuelPhase.Finished && Match.Winner == 0 ? 4 - Match.Round : 0;

        public bool Apply(DuelCommand command)
        {
            if (commands.Count >= MaxCommands || !Match.Apply(0, command)) return false;
            commands.Add(new RealmCommand(tick, command.Kind, command.Source, command.Target));
            return true;
        }

        public void Step()
        {
            if (Match.Phase == DuelPhase.Finished) return;
            Match.Step();
            ++tick;
        }

        public static RealmResultData Verify(RealmCatalog catalog, int stageId, IReadOnlyList<int> formation,
            IReadOnlyList<RealmCommand> commands)
        {
            if (commands == null || commands.Count > MaxCommands)
                throw new ArgumentException("Invalid Alien Realm command count.", nameof(commands));
            var run = new RealmRun(catalog, stageId, formation);
            foreach (var command in commands)
            {
                if (command == null || command.Tick < run.tick || command.Tick >= run.tickLimit)
                    throw new ArgumentException("Invalid Alien Realm command tick.", nameof(commands));
                while (run.tick < command.Tick && run.Match.Phase != DuelPhase.Finished) run.Step();
                if (!run.Apply(new DuelCommand(command.Kind, command.Source, command.Target)))
                    throw new ArgumentException($"Invalid Alien Realm command at tick {command.Tick}.", nameof(commands));
            }

            while (run.tick < run.tickLimit && run.Match.Phase != DuelPhase.Finished) run.Step();
            if (run.Match.Phase != DuelPhase.Finished)
                throw new InvalidOperationException("Alien Realm did not reach its result within three rounds.");
            return new RealmResultData(run.Match.Round, run.Stars);
        }
    }
}
