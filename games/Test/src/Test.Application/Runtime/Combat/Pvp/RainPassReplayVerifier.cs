using Test.Application.Protocol;

namespace Test.Application.Combat.Pvp
{
    public sealed class RainPassReplayVerifier
    {
        private const string RulesVersion = "rain-pass-pvp-1";
        private readonly RainPassPvpNetworkMatch match = new RainPassPvpNetworkMatch();
        private readonly string initialHash;

        public RainPassReplayVerifier() => initialHash = match.Snapshot.StateHash;

        public string RulesFingerprint => RulesVersion + ":" + initialHash;
        public PvpNetworkSnapshot Snapshot => match.Snapshot;

        public RainPassReplayDifference CheckNext(PvpSimulationFrame frame)
        {
            int nextTick = Snapshot.Tick + 1;
            if (frame == null || frame.Tick != nextTick)
                return Difference("NonContinuousTick", nextTick, frame, Snapshot);
            if (frame.Controls?.Length != 2 || frame.Controls[0] == null || frame.Controls[1] == null)
                return Difference("InvalidControls", nextTick, frame, Snapshot);

            var actual = match.Advance(PvpFrameSync.Decode(nextTick, 0, frame.Controls[0]),
                PvpFrameSync.Decode(nextTick, 1, frame.Controls[1])).Snapshot;
            if (actual.Tick != nextTick || actual.StateHash != frame.StateHash)
                return Difference("StateMismatch", nextTick, frame, actual);
            return null;
        }

        private static RainPassReplayDifference Difference(string reason, int tick, PvpSimulationFrame frame,
            PvpNetworkSnapshot actual) => new RainPassReplayDifference(reason, tick, frame?.Tick, actual.Tick,
                frame?.StateHash, actual.StateHash, frame?.Controls);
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
