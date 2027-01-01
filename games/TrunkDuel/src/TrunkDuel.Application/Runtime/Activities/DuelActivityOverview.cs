using System;
using System.Collections.Generic;
using System.Linq;

namespace TrunkDuel.Application.Activities
{
    public enum DuelActivityPhase { Upcoming, Open, ClaimOnly, Closed }

    public sealed class DuelActivityOverview
    {
        public DuelActivityOverview(DateTimeOffset serverTime, int gold, int shards, IReadOnlyList<DuelActivityItem> activities)
        {
            ServerTime = serverTime;
            Gold = gold;
            Shards = shards;
            Activities = Array.AsReadOnly(activities.ToArray());
        }

        public DateTimeOffset ServerTime { get; }
        public int Gold { get; }
        public int Shards { get; }
        public IReadOnlyList<DuelActivityItem> Activities { get; }
    }

    public sealed class DuelActivityItem
    {
        public DuelActivityItem(string id, string title, string description, string periodKey,
            DuelActivityPhase phase, DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset claimUntil,
            int progress, int target, int rewardGold, int rewardShards, bool claimed)
        {
            Id = id;
            Title = title;
            Description = description;
            PeriodKey = periodKey;
            Phase = phase;
            StartsAt = startsAt;
            EndsAt = endsAt;
            ClaimUntil = claimUntil;
            Progress = progress;
            Target = target;
            RewardGold = rewardGold;
            RewardShards = rewardShards;
            Claimed = claimed;
        }

        public string Id { get; }
        public string Title { get; }
        public string Description { get; }
        public string PeriodKey { get; }
        public DuelActivityPhase Phase { get; }
        public DateTimeOffset StartsAt { get; }
        public DateTimeOffset EndsAt { get; }
        public DateTimeOffset ClaimUntil { get; }
        public int Progress { get; }
        public int Target { get; }
        public int RewardGold { get; }
        public int RewardShards { get; }
        public bool Claimed { get; }
        public bool CanClaim => !Claimed && Progress >= Target && Phase is DuelActivityPhase.Open or DuelActivityPhase.ClaimOnly;
    }
}
