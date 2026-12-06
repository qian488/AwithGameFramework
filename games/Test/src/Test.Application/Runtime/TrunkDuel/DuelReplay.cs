using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Test.Domain.TrunkDuel;

namespace Test.Application.TrunkDuel
{
    public sealed class DuelReplayFrame
    {
        public DuelReplayFrame(int tick, DuelSnapshot match, int seat = -1,
            DuelCommandKind kind = 0, int source = -1, int target = -1)
        {
            Tick = tick;
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Seat = seat;
            Kind = kind;
            Source = source;
            Target = target;
        }

        public int Tick { get; }
        public DuelSnapshot Match { get; }
        public int Seat { get; }
        public DuelCommandKind Kind { get; }
        public int Source { get; }
        public int Target { get; }
    }

    public sealed class DuelReplay
    {
        public const int CurrentVersion = 1;

        public DuelReplay(Guid matchId, uint seed, string rulesFingerprint, IReadOnlyList<IReadOnlyList<DuelHero>> rosters,
            IReadOnlyList<DuelReplayFrame> frames, int version)
        {
            MatchId = matchId;
            Seed = seed;
            RulesFingerprint = rulesFingerprint;
            Rosters = Array.AsReadOnly((rosters ?? throw new ArgumentNullException(nameof(rosters)))
                .Select(roster => (IReadOnlyList<DuelHero>)Array.AsReadOnly(roster.ToArray())).ToArray());
            Frames = Array.AsReadOnly((frames ?? throw new ArgumentNullException(nameof(frames))).ToArray());
            Version = version;
        }

        public Guid MatchId { get; }
        public uint Seed { get; }
        public string RulesFingerprint { get; }
        public IReadOnlyList<IReadOnlyList<DuelHero>> Rosters { get; }
        public IReadOnlyList<DuelReplayFrame> Frames { get; }
        public int Version { get; }

        public static string Fingerprint(DuelRules rules)
        {
            string json = JsonConvert.SerializeObject(rules);
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(json)));
        }

        public void Verify(DuelRules rules)
        {
            if (Version != CurrentVersion || RulesFingerprint != Fingerprint(rules))
                throw new InvalidOperationException("The M001 replay requires a different format or rules version.");
            if (Rosters.Count != 2 || Frames.Count < 2)
                throw new InvalidOperationException("The M001 replay is incomplete.");
            var session = new DuelSession(rules, Seed, versusHuman: true);
            session.TrySetRoster(0, Rosters[0]);
            session.TrySetRoster(1, Rosters[1]);
            session.Start();
            int tick = 0;
            int limit = (int)Math.Min(int.MaxValue, (long)rules.MaxRounds * ((long)rules.PrepareTicks + rules.BattleTicks + 15));
            for (int index = 0; index < Frames.Count; index++)
            {
                var frame = Frames[index];
                if (frame.Tick < tick || frame.Tick > limit)
                    throw new InvalidOperationException($"Invalid M001 replay tick at frame {index}.");
                while (tick < frame.Tick)
                {
                    session.Step();
                    tick++;
                }
                if (frame.Kind != 0 && !session.Apply(frame.Seat, new DuelCommand(frame.Kind, frame.Source, frame.Target)))
                    throw new InvalidOperationException($"M001 replay command rejected at frame {index}, tick {tick}.");
                if (JsonConvert.SerializeObject(session.Capture()) != JsonConvert.SerializeObject(frame.Match))
                    throw new InvalidOperationException($"M001 replay diverged at frame {index}, tick {tick}.");
            }
            if (session.Phase != DuelPhase.Finished || session.ForfeitedSeat >= 0)
                throw new InvalidOperationException("The M001 replay has no completed competitive result.");
        }
    }

    public sealed class DuelReplayPage
    {
        public DuelReplayPage(int index, int count, int seat, DuelReplayFrame frame, DuelCompetitiveMatchResult competitive,
            IReadOnlyList<int> roundStarts)
        {
            Index = index;
            Count = count;
            Seat = seat;
            Frame = frame;
            Competitive = competitive;
            RoundStarts = roundStarts ?? Array.Empty<int>();
        }

        public int Index { get; }
        public int Count { get; }
        public int Seat { get; }
        public DuelReplayFrame Frame { get; }
        public DuelCompetitiveMatchResult Competitive { get; }
        public IReadOnlyList<int> RoundStarts { get; }
    }
}
