namespace TrunkDuel.Application.Journey
{
    public readonly struct JourneyFacts
    {
        public JourneyFacts(int competitiveMatches, bool coopFirstClear, int realmStars) =>
            (CompetitiveMatches, CoopFirstClear, RealmStars) = (competitiveMatches, coopFirstClear, realmStars);

        public int CompetitiveMatches { get; }
        public bool CoopFirstClear { get; }
        public int RealmStars { get; }
    }

    public sealed class JourneyOverview
    {
        public JourneyChapterProgress[] Chapters { get; set; }
        public JourneyMail[] Mail { get; set; }
        public int Gold { get; set; }
        public int Shards { get; set; }
        public int UnreadCount { get; set; }
    }

    public sealed class JourneyChapterProgress
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Objective { get; set; }
        public int Progress { get; set; }
        public int Target { get; set; }
        public int Gold { get; set; }
        public int Shards { get; set; }
        public bool Unlocked { get; set; }
        public bool Delivered { get; set; }
    }

    public sealed class JourneyMail
    {
        public int ChapterId { get; set; }
        public string Title { get; set; }
        public int Gold { get; set; }
        public int Shards { get; set; }
        public bool Read { get; set; }
        public bool Claimed { get; set; }
    }
}
