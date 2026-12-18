using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.FeatureTemplate.Domain;

namespace AwithGameFrame.FeatureTemplate.Application
{
    /// <summary>Identifies which execution backend drives a feature session behind the unified presentation contract.</summary>
    public enum FeatureDriverMode
    {
        /// <summary>Authoritative remote server drives state transitions over a transport.</summary>
        Online,
        /// <summary>Local in-process simulation for offline development and verification (stripped in clean release builds).</summary>
        LocalSimulation,
        /// <summary>Deterministic playback over a recorded command log.</summary>
        Replay
    }

    /// <summary>Explicit input command consumed uniformly by online, local-simulation, and replay drivers.</summary>
    public readonly struct FeatureCommand
    {
        public FeatureCommand(int sequence, bool setEnabled)
        {
            if (sequence < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(sequence), "Command sequence must be positive.");
            }

            Sequence = sequence;
            SetEnabled = setEnabled;
        }

        public int Sequence { get; }
        public bool SetEnabled { get; }
    }

    /// <summary>
    /// Unified presentation-facing session contract implemented by online, local-simulation, and replay drivers.
    /// Views and adapters consume this interface without branching on transport details.
    /// </summary>
    public interface IFeatureSessionDriver
    {
        FeatureDriverMode Mode { get; }
        FeatureState CurrentState { get; }
        event Action<FeatureState> StatePublished;
        Task SubmitCommandAsync(FeatureCommand command, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Online driver that forwards commands to a remote transport and publishes authoritative server snapshots.
    /// </summary>
    public sealed class OnlineFeatureSessionDriver : IFeatureSessionDriver
    {
        private readonly Func<FeatureCommand, CancellationToken, Task> sendCommandAsync;
        private FeatureState state;

        public OnlineFeatureSessionDriver(
            FeatureState initialState,
            Func<FeatureCommand, CancellationToken, Task> sendCommandAsync)
        {
            this.sendCommandAsync = sendCommandAsync ?? throw new ArgumentNullException(nameof(sendCommandAsync));
            state = FeatureRules.Copy(initialState);
        }

        public FeatureDriverMode Mode => FeatureDriverMode.Online;
        public FeatureState CurrentState => FeatureRules.Copy(state);
        public event Action<FeatureState> StatePublished;

        public Task SubmitCommandAsync(FeatureCommand command, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return sendCommandAsync(command, cancellationToken);
        }

        /// <summary>Applies an authoritative state snapshot received from the server and notifies presentation listeners.</summary>
        public void ApplyAuthoritativeSnapshot(FeatureState snapshot)
        {
            state = FeatureRules.Copy(snapshot);
            StatePublished?.Invoke(FeatureRules.Copy(state));
        }
    }

    /// <summary>
    /// Deterministic replay driver that steps through a recorded command log using pure <see cref="FeatureRules"/>.
    /// Live input submission is rejected to preserve replay integrity.
    /// </summary>
    public sealed class ReplayFeatureSessionDriver : IFeatureSessionDriver
    {
        private readonly List<FeatureCommand> recording;
        private FeatureState state;
        private int cursor;

        public ReplayFeatureSessionDriver(FeatureState initialState, IEnumerable<FeatureCommand> recordedCommands)
        {
            if (recordedCommands == null)
            {
                throw new ArgumentNullException(nameof(recordedCommands));
            }

            state = FeatureRules.Copy(initialState);
            recording = new List<FeatureCommand>(recordedCommands);
        }

        public FeatureDriverMode Mode => FeatureDriverMode.Replay;
        public FeatureState CurrentState => FeatureRules.Copy(state);
        public int Cursor => cursor;
        public int TotalCommands => recording.Count;
        public event Action<FeatureState> StatePublished;

        public Task SubmitCommandAsync(FeatureCommand command, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Live commands cannot be submitted while driving a replay session.");
        }

        /// <summary>Advances the replay by one recorded command and publishes the updated state.</summary>
        public bool StepNext()
        {
            if (cursor >= recording.Count)
            {
                return false;
            }

            FeatureCommand command = recording[cursor++];
            state = FeatureRules.SetEnabled(state, command.SetEnabled);
            StatePublished?.Invoke(FeatureRules.Copy(state));
            return true;
        }
    }

#if !AWITH_STRIP_VERIFICATION
    /// <summary>
    /// Local single-process simulation driver for offline development and automated tests.
    /// Stripped automatically when <c>AWITH_STRIP_VERIFICATION</c> is defined for clean release builds.
    /// </summary>
    public sealed class LocalSimulationFeatureSessionDriver : IFeatureSessionDriver
    {
        private readonly FeatureService service;
        private readonly List<FeatureCommand> recorded = new List<FeatureCommand>();

        public LocalSimulationFeatureSessionDriver(FeatureState initialState)
        {
            var bridge = new PublishingSink(this);
            service = new FeatureService(initialState, bridge);
        }

        public FeatureDriverMode Mode => FeatureDriverMode.LocalSimulation;
        public FeatureState CurrentState => service.Snapshot;
        public IReadOnlyList<FeatureCommand> RecordedCommands => recorded.AsReadOnly();
        public event Action<FeatureState> StatePublished;

        public Task SubmitCommandAsync(FeatureCommand command, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            recorded.Add(command);
            service.SetEnabled(command.SetEnabled);
            return Task.CompletedTask;
        }

        private sealed class PublishingSink : IFeatureStateSink
        {
            private readonly LocalSimulationFeatureSessionDriver owner;

            public PublishingSink(LocalSimulationFeatureSessionDriver owner)
            {
                this.owner = owner;
            }

            public void OnStateChanged(FeatureState previous, FeatureState current)
            {
                owner.StatePublished?.Invoke(FeatureRules.Copy(current));
            }
        }
    }
#endif

    /// <summary>
    /// Selects a concrete <see cref="IFeatureSessionDriver"/> while enforcing compile-time stripping of
    /// local simulation backends in <c>AWITH_STRIP_VERIFICATION</c> release builds.
    /// </summary>
    public static class FeatureDriverFactory
    {
        public static IFeatureSessionDriver Create(
            FeatureDriverMode mode,
            FeatureState initialState,
            Func<FeatureCommand, CancellationToken, Task> onlineSender = null,
            IEnumerable<FeatureCommand> replayCommands = null)
        {
            switch (mode)
            {
                case FeatureDriverMode.Online:
                    return new OnlineFeatureSessionDriver(initialState, onlineSender);
                case FeatureDriverMode.Replay:
                    return new ReplayFeatureSessionDriver(initialState, replayCommands);
                case FeatureDriverMode.LocalSimulation:
#if !AWITH_STRIP_VERIFICATION
                    return new LocalSimulationFeatureSessionDriver(initialState);
#else
                    throw new NotSupportedException("LocalSimulation driver is stripped in clean release builds (AWITH_STRIP_VERIFICATION).");
#endif
                default:
                    throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported driver mode.");
            }
        }
    }
}
