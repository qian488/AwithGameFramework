using System;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class DuelProfileGoals
    {
        public DuelProfileGoals(int completedMatches, bool welcomeMailClaimed, DateTimeOffset activityStart,
            DateTimeOffset activityEnd, bool activityOpen, int activityMatches, bool activityClaimed,
            DateTimeOffset? latestClaimedWeek = null)
        {
            CompletedMatches = completedMatches;
            WelcomeMailClaimed = welcomeMailClaimed;
            ActivityStart = activityStart;
            ActivityEnd = activityEnd;
            ActivityOpen = activityOpen;
            ActivityMatches = activityMatches;
            ActivityClaimed = activityClaimed;
            LatestClaimedWeek = latestClaimedWeek;
        }

        public int CompletedMatches { get; }
        public bool WelcomeMailClaimed { get; }
        public DateTimeOffset ActivityStart { get; }
        public DateTimeOffset ActivityEnd { get; }
        public bool ActivityOpen { get; }
        public int ActivityMatches { get; }
        public bool ActivityClaimed { get; }
        public DateTimeOffset? LatestClaimedWeek { get; }
    }
}
