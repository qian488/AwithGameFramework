using System;

namespace AwithGameFrame.Core.Hosting
{
    /// <summary>Lifecycle phase reported in a <see cref="HostEvent"/>.</summary>
    public enum HostPhase
    {
        /// <summary>Host or module startup phase.</summary>
        Start,
        /// <summary>Host or module pause phase.</summary>
        Pause,
        /// <summary>Host or module resume phase.</summary>
        Resume,
        /// <summary>Host or module shutdown phase.</summary>
        Stop
    }

    /// <summary>Completion status of a lifecycle phase in a <see cref="HostEvent"/>.</summary>
    public enum HostEventStatus
    {
        /// <summary>The lifecycle operation has begun.</summary>
        Started,
        /// <summary>The lifecycle operation completed successfully.</summary>
        Completed,
        /// <summary>The lifecycle operation failed with an error.</summary>
        Failed
    }

    /// <summary>Instance lifecycle diagnostics. ModuleId is null for a host operation.</summary>
    public sealed class HostEvent
    {
        internal HostEvent(string hostId, HostPhase phase, HostEventStatus status, string moduleId,
            double elapsedSeconds, GameHostState state, Exception error, bool isRollback)
        {
            HostId = hostId;
            Phase = phase;
            Status = status;
            ModuleId = moduleId;
            ElapsedSeconds = elapsedSeconds;
            State = state;
            Error = error;
            IsRollback = isRollback;
            TimestampUtc = DateTimeOffset.UtcNow;
        }

        /// <summary>Identifier of the host that emitted the event.</summary>
        public string HostId { get; }
        /// <summary>Lifecycle phase associated with the event.</summary>
        public HostPhase Phase { get; }
        /// <summary>Status of the lifecycle operation.</summary>
        public HostEventStatus Status { get; }
        /// <summary>Identifier of the affected module, or <c>null</c> for host-level events.</summary>
        public string ModuleId { get; }
        /// <summary>Elapsed duration of the operation in seconds.</summary>
        public double ElapsedSeconds { get; }
        /// <summary>UTC timestamp when the event was created.</summary>
        public DateTimeOffset TimestampUtc { get; }
        /// <summary>Host state at the time the event was emitted.</summary>
        public GameHostState State { get; }
        /// <summary>Exception associated with a failed operation, or <c>null</c> otherwise.</summary>
        public Exception Error { get; }
        /// <summary>Whether the operation occurred as part of an error rollback.</summary>
        public bool IsRollback { get; }
    }
}
