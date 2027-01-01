using System;
using System.Collections.Generic;
using AwithGameFrame.Core.Replay;
using Newtonsoft.Json;
using Test.Application.Protocol;

namespace Test.Application.Combat.Pvp
{
    public sealed class RainPassReplayVerifier
    {
        public const string RulesVersion = "rain-pass-pvp-1";
        private readonly RainPassPvpNetworkMatch match = new RainPassPvpNetworkMatch();
        private readonly DeterministicTickVerifier verifier;

        public RainPassReplayVerifier()
        {
            var initial = match.Snapshot;
            RulesFingerprint = DeterministicDigest.CombineFingerprint(RulesVersion, initial.StateHash);
            verifier = new DeterministicTickVerifier(initial.Tick, initial.StateHash);
        }

        public string RulesFingerprint { get; }
        public PvpNetworkSnapshot Snapshot => match.Snapshot;
        public ReplayDivergence FirstDivergence => verifier.FirstDivergence;

        public RainPassReplayDifference CheckNext(PvpSimulationFrame frame)
        {
            var divergence = verifier.VerifyNextTick(frame?.Tick, frame?.StateHash, nextTick =>
            {
                if (frame?.Controls?.Length != 2 || frame.Controls[0] == null || frame.Controls[1] == null)
                    return (false, null, "InvalidControls");
                var actual = match.Advance(PvpFrameSync.Decode(nextTick, 0, frame.Controls[0]),
                    PvpFrameSync.Decode(nextTick, 1, frame.Controls[1])).Snapshot;
                if (actual.Tick != nextTick) return (false, actual.StateHash, "StateMismatch");
                return (true, actual.StateHash, null);
            });
            return divergence == null ? null : new RainPassReplayDifference(
                divergence.Reason, divergence.ExpectedTick, divergence.RecordedTick, divergence.SimulatedTick,
                divergence.ExpectedHash, divergence.ActualHash, frame?.Controls);
        }

        public static RainPassReplayDifference VerifyTrace(RainPassClientTrace trace)
        {
            if (trace == null) throw new ArgumentNullException(nameof(trace));
            var replay = new RainPassReplayVerifier();
            if (!string.Equals(trace.RulesFingerprint, replay.RulesFingerprint, StringComparison.Ordinal))
            {
                return new RainPassReplayDifference(
                    "RulesFingerprintMismatch", 0, 0, 0,
                    trace.RulesFingerprint, replay.RulesFingerprint, null);
            }

            if (trace.Frames == null) return null;
            foreach (var frame in trace.Frames)
            {
                var diff = replay.CheckNext(frame);
                if (diff != null) return diff;
            }
            return null;
        }
    }

    public sealed class RainPassReplayDifference
    {
        [JsonConstructor]
        public RainPassReplayDifference(string reason, int tick, int? recordedTick, int simulatedTick,
            string expectedHash, string actualHash, PvpFrameControls[] controls)
        {
            Reason = reason;
            Tick = tick;
            RecordedTick = recordedTick;
            SimulatedTick = simulatedTick;
            ExpectedHash = expectedHash;
            ActualHash = actualHash;
            Controls = controls;
        }

        public string Reason { get; }
        public int Tick { get; }
        public int? RecordedTick { get; }
        public int SimulatedTick { get; }
        public string ExpectedHash { get; }
        public string ActualHash { get; }
        public PvpFrameControls[] Controls { get; }
    }

    public sealed class RainPassClientTrace
    {
        public int FormatVersion { get; set; } = 1;
        public string RulesFingerprint { get; set; }
        public string RoomId { get; set; }
        public string MatchId { get; set; }
        public string PlayerId { get; set; }
        public int PlayerSlot { get; set; } = -1;
        public int DroppedFrames { get; set; }
        public List<PvpSimulationFrame> Frames { get; set; } = new List<PvpSimulationFrame>();
        public RainPassReplayDifference FirstDivergence { get; set; }

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public static RainPassClientTrace FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("Trace JSON cannot be empty.", nameof(json));
            return JsonConvert.DeserializeObject<RainPassClientTrace>(json)
                ?? throw new InvalidOperationException("Failed to deserialize RainPassClientTrace.");
        }
    }
}
