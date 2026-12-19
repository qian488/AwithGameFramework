using System;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Unity.Hosting;
using UnityEngine;

namespace BBads.Combat
{
    [DefaultExecutionOrder(-100)]
    public sealed class BBadsBattleClock : GameHostBehaviour
    {
        bool reportedPause;
        double scaledElapsed;

        public readonly struct BattlePlaybackChanged
        {
            public BattlePlaybackChanged(bool paused) => IsPaused = paused;
            public bool IsPaused { get; }
        }

        public event Action<bool> PlaybackChanged;
        public float TimeScale { get; private set; } = 1f;
        public bool IsPaused => Host?.State != GameHostState.Running || Host.Clock.TimeScale == 0;
        public float PlaybackSpeed => IsPaused ? 0f : (float)Host.Clock.TimeScale;
        internal float EffectivePlaybackSpeed => IsPaused ? 0f : (float)Host.Clock.TimeScale * TimeScale;
        public float Delta => IsPaused ? 0f : (float)Host.Clock.ScaledDeltaTime * TimeScale;
        public float UnscaledDelta => IsPaused ? 0f : (float)Host.Clock.UnscaledDeltaTime;
        public double Elapsed => Host != null ? scaledElapsed : 0d;

        public void SetTimeScale(float scale)
        {
            TimeScale = !float.IsNaN(scale) && !float.IsInfinity(scale) ? Mathf.Clamp(scale, 1f, 2f) : 1f;
        }

        public void SetPlaybackSpeed(float speed)
        {
            Host.Clock.TimeScale = speed;
            ReportPauseChange();
        }

        protected override void Update()
        {
            base.Update();
            if (!IsPaused)
                scaledElapsed += Host.Clock.ScaledDeltaTime * TimeScale;
            ReportPauseChange();
        }

        void ReportPauseChange()
        {
            if (Host == null || Host.Events.IsDisposed || reportedPause == IsPaused)
                return;
            reportedPause = IsPaused;
            var publication = Host.Events.Publish(new BattlePlaybackChanged(reportedPause));
            foreach (var error in publication.Errors)
                Debug.LogException(error, this);
            PlaybackChanged?.Invoke(reportedPause);
        }
    }
}
