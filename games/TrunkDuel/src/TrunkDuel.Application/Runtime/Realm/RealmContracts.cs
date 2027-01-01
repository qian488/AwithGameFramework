using System;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Realm
{
    public sealed class RealmOverview
    {
        public int[] Formation { get; set; }
        public RealmStageProgress[] Stages { get; set; }
        public RealmRewardProgress[] Rewards { get; set; }
        public int TotalStars { get; set; }
        public int Gold { get; set; }
        public int Shards { get; set; }
    }

    public sealed class RealmStageProgress
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string ThemeKey { get; set; }
        public int BestStars { get; set; }
        public bool Unlocked { get; set; }
    }

    public sealed class RealmRewardProgress
    {
        public int Stars { get; set; }
        public int Gold { get; set; }
        public int Shards { get; set; }
        public bool Claimed { get; set; }
    }

    public sealed class RealmAttempt
    {
        public Guid Id { get; set; }
        public int StageId { get; set; }
        public int[] Formation { get; set; }
        public string Fingerprint { get; set; }
    }

    public sealed class RealmSettlement
    {
        public int Round { get; set; }
        public int Stars { get; set; }
        public RealmOverview Overview { get; set; }
    }

    public sealed class RealmCommand
    {
        public RealmCommand(int tick, DuelCommandKind kind, int source, int target)
        {
            Tick = tick;
            Kind = kind;
            Source = source;
            Target = target;
        }

        public int Tick { get; }
        public DuelCommandKind Kind { get; }
        public int Source { get; }
        public int Target { get; }
    }
}
