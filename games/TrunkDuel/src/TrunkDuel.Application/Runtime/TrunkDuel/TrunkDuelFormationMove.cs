namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class TrunkDuelRosterSwap
    {
        internal TrunkDuelRosterSwap(int outgoingHeroId, int incomingHeroId,
            TrunkDuelFormationProjection before, TrunkDuelFormationProjection after)
        {
            OutgoingHeroId = outgoingHeroId;
            IncomingHeroId = incomingHeroId;
            Before = before;
            After = after;
        }

        public int OutgoingHeroId { get; }
        public int IncomingHeroId { get; }
        public TrunkDuelFormationProjection Before { get; }
        public TrunkDuelFormationProjection After { get; }

        public bool IsBetterThan(TrunkDuelRosterSwap other) =>
            After.IsBetterThan(other == null ? Before : other.After);
    }

    public readonly struct TrunkDuelFormationProjection
    {
        internal TrunkDuelFormationProjection(bool victory, int allyHealthPercent, int enemiesAlive, long enemyHealth)
        {
            Victory = victory;
            AllyHealthPercent = allyHealthPercent;
            EnemiesAlive = enemiesAlive;
            EnemyHealth = enemyHealth;
        }

        public bool Victory { get; }
        public int AllyHealthPercent { get; }
        public int EnemiesAlive { get; }
        public long EnemyHealth { get; }

        internal bool IsBetterThan(TrunkDuelFormationProjection other)
        {
            if (Victory != other.Victory) return Victory;
            if (AllyHealthPercent != other.AllyHealthPercent) return AllyHealthPercent > other.AllyHealthPercent;
            if (EnemiesAlive != other.EnemiesAlive) return EnemiesAlive < other.EnemiesAlive;
            return EnemyHealth < other.EnemyHealth;
        }
    }

    public sealed class TrunkDuelFormationMove
    {
        internal TrunkDuelFormationMove(int source, int target, TrunkDuelFormationProjection before, TrunkDuelFormationProjection after)
        {
            Source = source;
            Target = target;
            Before = before;
            After = after;
        }

        public int Source { get; }
        public int Target { get; }
        public TrunkDuelFormationProjection Before { get; }
        public TrunkDuelFormationProjection After { get; }

        public bool IsBetterThan(TrunkDuelFormationMove other) =>
            After.IsBetterThan(other == null ? Before : other.After);
    }
}
