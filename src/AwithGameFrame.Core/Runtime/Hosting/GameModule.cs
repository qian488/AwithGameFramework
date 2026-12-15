using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Events;
using AwithGameFrame.Core.Timing;

namespace AwithGameFrame.Core.Hosting
{
    /// <summary>Lifecycle states of a <see cref="GameHost"/> session.</summary>
    public enum GameHostState
    {
        /// <summary>Host has been constructed and not yet started.</summary>
        Created,
        /// <summary>Host is starting registered modules.</summary>
        Starting,
        /// <summary>Host is actively running simulation ticks.</summary>
        Running,
        /// <summary>Host is pausing pausable modules.</summary>
        Pausing,
        /// <summary>Host is paused and running only optional maintenance.</summary>
        Paused,
        /// <summary>Host is resuming paused modules.</summary>
        Resuming,
        /// <summary>Host is stopping modules and cleaning up session services.</summary>
        Stopping,
        /// <summary>Host has completed shutdown.</summary>
        Stopped,
        /// <summary>Host terminated abnormally due to a startup or rollback failure.</summary>
        Faulted
    }

    /// <summary>Execution context exposing host services, dispatcher, clock, timers, events, and session lifetime token.</summary>
    public sealed class GameContext
    {
        internal GameContext(GameServices services, MainThreadDispatcher dispatcher,
            GameClock clock, TimerScheduler timers, EventBus events, CancellationToken lifetimeToken)
        {
            Services = services;
            Dispatcher = dispatcher;
            LifetimeToken = lifetimeToken;
            Clock = clock;
            Timers = timers;
            Events = events;
        }

        /// <summary>Service container scoped to the host session.</summary>
        public GameServices Services { get; }
        /// <summary>Dispatcher used to run callbacks on the host thread.</summary>
        public MainThreadDispatcher Dispatcher { get; }
        /// <summary>Cancellation token signaled when the host session begins stopping.</summary>
        public CancellationToken LifetimeToken { get; }
        /// <summary>Session clock tracking scaled and unscaled time.</summary>
        public GameClock Clock { get; }
        /// <summary>Timer scheduler bound to the session clock.</summary>
        public TimerScheduler Timers { get; }
        /// <summary>Instance-local event bus for the host session.</summary>
        public EventBus Events { get; }
    }

    /// <summary>Contract for a lifecycle-managed module hosted by <see cref="GameHost"/>.</summary>
    public interface IGameModule
    {
        /// <summary>Unique identifier of the module within its host.</summary>
        string Id { get; }
        /// <summary>Identifiers of modules that must start before this module.</summary>
        IReadOnlyCollection<string> Dependencies { get; }
        /// <summary>Starts the module asynchronously during host startup.</summary>
        Task StartAsync(GameContext context, CancellationToken cancellationToken);
        /// <summary>Stops the module asynchronously during host shutdown or rollback.</summary>
        Task StopAsync(GameContext context, CancellationToken cancellationToken);
    }

    /// <summary>Optional per-frame tick contract for modules running under <see cref="GameHost"/>.</summary>
    public interface IGameTickModule
    {
        /// <summary>Receives scaled game seconds; use context.Clock.UnscaledDeltaTime for unscaled work.</summary>
        void Tick(GameContext context, double deltaSeconds);
    }

    /// <summary>Optional pause and resume contract for modules hosted by <see cref="GameHost"/>.</summary>
    public interface IGamePauseModule
    {
        /// <summary>Pauses the module asynchronously when the host enters the paused state.</summary>
        Task PauseAsync(GameContext context, CancellationToken cancellationToken);
        /// <summary>Resumes the module asynchronously when the host leaves the paused state.</summary>
        Task ResumeAsync(GameContext context, CancellationToken cancellationToken);
    }

    /// <summary>Optional cleanup polling while Paused. This must not advance game simulation or time.</summary>
    public interface IGameMaintenanceModule
    {
        /// <summary>Performs non-simulation maintenance work while the host is paused.</summary>
        void Maintain(GameContext context);
    }

    /// <summary>Convenience base; use instance fields, not the legacy static managers.</summary>
    public abstract class GameModule : IGameModule, IGameTickModule, IGamePauseModule
    {
        /// <summary>Unique identifier of the module, defaulting to the runtime type's full name.</summary>
        public virtual string Id => GetType().FullName;
        /// <summary>Identifiers of modules that must start before this module.</summary>
        public virtual IReadOnlyCollection<string> Dependencies => Array.Empty<string>();
        /// <summary>Starts the module asynchronously.</summary>
        public virtual Task StartAsync(GameContext context, CancellationToken cancellationToken) => Task.CompletedTask;
        /// <summary>Stops the module asynchronously.</summary>
        public virtual Task StopAsync(GameContext context, CancellationToken cancellationToken) => Task.CompletedTask;
        /// <summary>Pauses the module asynchronously.</summary>
        public virtual Task PauseAsync(GameContext context, CancellationToken cancellationToken) => Task.CompletedTask;
        /// <summary>Resumes the module asynchronously.</summary>
        public virtual Task ResumeAsync(GameContext context, CancellationToken cancellationToken) => Task.CompletedTask;
        /// <summary>Advances the module by one scaled frame step.</summary>
        public virtual void Tick(GameContext context, double deltaSeconds) { }
    }
}
