using System;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Extensions.Presentation
{
    /// <summary>Represents the current stage of a coordinated scene or screen transition.</summary>
    public enum TransitionPhase
    {
        /// <summary>No transition is currently running.</summary>
        Idle,
        /// <summary>The overlay is fading out the previous view.</summary>
        FadingOut,
        /// <summary>The overlay is opaque while asynchronous loading work runs.</summary>
        Loading,
        /// <summary>The overlay is fading back in to reveal the new view.</summary>
        FadingIn
    }

    /// <summary>Immutable snapshot describing the current state of a transition.</summary>
    public sealed class TransitionState
    {
        /// <summary>Gets the idle transition state.</summary>
        public static TransitionState Idle { get; } = new TransitionState(TransitionPhase.Idle, 0f, string.Empty);

        /// <summary>Initializes a new transition state snapshot.</summary>
        public TransitionState(TransitionPhase phase, float progress, string label)
        {
            if (float.IsNaN(progress) || float.IsInfinity(progress))
                throw new ArgumentOutOfRangeException(nameof(progress), "Progress must be a finite number.");
            Phase = phase;
            Progress = Math.Max(0f, Math.Min(1f, progress));
            Label = label ?? string.Empty;
        }

        /// <summary>Gets the active transition phase.</summary>
        public TransitionPhase Phase { get; }

        /// <summary>Gets the normalized loading progress in the range [0, 1].</summary>
        public float Progress { get; }

        /// <summary>Gets the player-facing transition status label.</summary>
        public string Label { get; }

        /// <summary>Gets a value indicating whether a transition is currently active.</summary>
        public bool IsActive => Phase != TransitionPhase.Idle;
    }

    /// <summary>Backend-managed visual overlay used during coordinated transitions.</summary>
    public interface ISceneTransitionOverlay
    {
        /// <summary>Fades the overlay in to cover the screen before loading begins.</summary>
        Task FadeOutAsync(string label, float durationSeconds, CancellationToken cancellationToken);

        /// <summary>Updates the overlay status label and normalized progress while covered.</summary>
        void SetStatus(string label, float progress);

        /// <summary>Fades the overlay back out to reveal the target scene or view.</summary>
        Task FadeInAsync(float durationSeconds, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Coordinates serialized fade-out, asynchronous work, progress reporting, and guaranteed fade-in
    /// so failed or cancelled transitions never leave the screen obscured.
    /// </summary>
    public sealed class SceneTransitionCoordinator
    {
        private readonly ISceneTransitionOverlay _overlay;
        private readonly object _sync = new object();
        private bool _running;
        private TransitionState _current = TransitionState.Idle;

        /// <summary>Initializes a transition coordinator backed by an optional visual overlay.</summary>
        public SceneTransitionCoordinator(ISceneTransitionOverlay overlay = null)
        {
            _overlay = overlay;
        }

        /// <summary>Gets the latest transition state snapshot.</summary>
        public TransitionState Current
        {
            get { lock (_sync) return _current; }
        }

        /// <summary>Gets a value indicating whether a transition is currently running.</summary>
        public bool IsTransitioning
        {
            get { lock (_sync) return _running; }
        }

        /// <summary>Raised whenever the transition phase, label, or progress changes.</summary>
        public event Action<TransitionState> Changed;

        /// <summary>
        /// Runs a serialized transition around <paramref name="work"/>, guaranteeing the overlay fades back in
        /// even when the work throws or is cancelled.
        /// </summary>
        public async Task RunAsync(
            string label,
            Func<IProgress<float>, CancellationToken, Task> work,
            float fadeOutSeconds = 0.16f,
            float fadeInSeconds = 0.2f,
            CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            if (float.IsNaN(fadeOutSeconds) || fadeOutSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(fadeOutSeconds));
            if (float.IsNaN(fadeInSeconds) || fadeInSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(fadeInSeconds));

            string text = label ?? string.Empty;
            lock (_sync)
            {
                if (_running)
                    throw new InvalidOperationException("A scene transition is already in progress.");
                _running = true;
            }

            bool covered = false;
            try
            {
                Publish(new TransitionState(TransitionPhase.FadingOut, 0f, text));
                if (_overlay != null)
                {
                    await _overlay.FadeOutAsync(text, fadeOutSeconds, cancellationToken);
                    covered = true;
                }

                cancellationToken.ThrowIfCancellationRequested();
                Publish(new TransitionState(TransitionPhase.Loading, 0f, text));
                _overlay?.SetStatus(text, 0f);

                var progress = new InlineProgress(value =>
                {
                    float clamped = float.IsNaN(value) || float.IsInfinity(value)
                        ? 0f
                        : Math.Max(0f, Math.Min(1f, value));
                    Publish(new TransitionState(TransitionPhase.Loading, clamped, text));
                    _overlay?.SetStatus(text, clamped);
                });

                await work(progress, cancellationToken);

                Publish(new TransitionState(TransitionPhase.Loading, 1f, text));
                _overlay?.SetStatus(text, 1f);
            }
            finally
            {
                try
                {
                    if (_overlay != null && (covered || Current.Phase != TransitionPhase.Idle))
                    {
                        Publish(new TransitionState(TransitionPhase.FadingIn, 1f, text));
                        await _overlay.FadeInAsync(fadeInSeconds, CancellationToken.None);
                    }
                }
                finally
                {
                    lock (_sync)
                    {
                        _running = false;
                    }
                    Publish(TransitionState.Idle);
                }
            }
        }

        private void Publish(TransitionState state)
        {
            lock (_sync)
            {
                _current = state;
            }
            Changed?.Invoke(state);
        }

        private sealed class InlineProgress : IProgress<float>
        {
            private readonly Action<float> _report;
            internal InlineProgress(Action<float> report) { _report = report; }
            public void Report(float value) => _report(value);
        }
    }
}
