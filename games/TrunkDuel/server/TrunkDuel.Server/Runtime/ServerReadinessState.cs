using System;

namespace TrunkDuel.Server
{
    internal sealed class ServerReadinessState
    {
        internal enum Phase { Starting, Ready, Draining, Failed, Stopped }

        private readonly string hostId;
        private volatile Phase state;

        internal ServerReadinessState(string hostId) => this.hostId = hostId;

        internal void SetPhase(Phase phase) => state = phase;

        internal ServerReadinessSnapshot Snapshot()
        {
            Phase current = state;
            return new ServerReadinessSnapshot(
                current.ToString().ToLowerInvariant(),
                current != Phase.Failed && current != Phase.Stopped,
                current == Phase.Ready,
                hostId,
                DateTimeOffset.UtcNow);
        }
    }

    internal sealed class ServerReadinessSnapshot
    {
        internal ServerReadinessSnapshot(string state, bool healthy, bool ready, string hostId, DateTimeOffset timestampUtc)
        {
            State = state;
            Healthy = healthy;
            Ready = ready;
            HostId = hostId;
            TimestampUtc = timestampUtc;
        }

        public string State { get; }
        public bool Healthy { get; }
        public bool Ready { get; }
        public string HostId { get; }
        public DateTimeOffset TimestampUtc { get; }
    }
}
