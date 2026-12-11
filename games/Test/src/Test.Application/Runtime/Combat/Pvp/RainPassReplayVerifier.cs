using AwithGameFrame.Core.Replay;
using Test.Application.Protocol;

namespace Test.Application.Combat.Pvp
{
    public sealed class RainPassReplayVerifier
    {
        private const string RulesVersion = "rain-pass-pvp-1";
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
    }

    public sealed class RainPassReplayDifference
    {
        internal RainPassReplayDifference(string reason, int tick, int? recordedTick, int simulatedTick,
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
}
