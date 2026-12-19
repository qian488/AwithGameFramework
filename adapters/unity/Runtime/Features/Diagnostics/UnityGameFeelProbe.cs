using AwithGameFrame.Gameplay.Diagnostics;
using UnityEngine;

namespace AwithGameFrame.Unity.Diagnostics
{
    /// <summary>
    /// Lightweight Unity runtime probe that feeds camera occlusion, angular smoothness, frame-time,
    /// and AudioSource voice counts into <see cref="GameFeelTelemetryMonitor"/> without allocating per frame.
    /// </summary>
    public sealed class UnityGameFeelProbe
    {
        private readonly GameFeelTelemetryMonitor _monitor;
        private bool _hasLastRotation;
        private Quaternion _lastRotation;

        /// <summary>Initializes a Unity game-feel probe.</summary>
        public UnityGameFeelProbe(int frameWindowSize = 240, double frameBudgetMs = 16.67)
        {
            _monitor = new GameFeelTelemetryMonitor(frameWindowSize, frameBudgetMs);
        }

        /// <summary>Gets the underlying portable telemetry monitor.</summary>
        public GameFeelTelemetryMonitor Monitor => _monitor;

        /// <summary>Samples the camera's line-of-sight occlusion toward <paramref name="subjectPosition"/> and frame angular delta.</summary>
        public void SampleCamera(Camera camera, Vector3 subjectPosition, int occlusionLayerMask = Physics.DefaultRaycastLayers, bool isCut = false)
        {
            if (camera == null) return;
            Transform t = camera.transform;
            Quaternion current = t.rotation;
            float angleDelta = _hasLastRotation ? Quaternion.Angle(_lastRotation, current) : 0f;
            _lastRotation = current;
            _hasLastRotation = true;

            bool occluded = Physics.Linecast(t.position, subjectPosition, occlusionLayerMask, QueryTriggerInteraction.Ignore);
            _monitor.RecordCameraSample(occluded, angleDelta, isCut);
        }

        /// <summary>Samples frame duration in seconds and active AudioSource voice count.</summary>
        public void SampleFrame(float unscaledDeltaSeconds, int activeAudioVoices = -1)
        {
            int voices = activeAudioVoices >= 0 ? activeAudioVoices : CountPlayingAudioSources();
            _monitor.RecordFrame(Mathf.Max(0f, unscaledDeltaSeconds), voices);
        }

        /// <summary>Resets all collected samples and camera history.</summary>
        public void Reset()
        {
            _hasLastRotation = false;
            _monitor.Reset();
        }

        /// <summary>Evaluates collected telemetry against <paramref name="thresholds"/>.</summary>
        public GameFeelReport Evaluate(GameFeelThresholds thresholds = null) => _monitor.Evaluate(thresholds);

        private static int CountPlayingAudioSources()
        {
            AudioSource[] sources = Object.FindObjectsOfType<AudioSource>();
            int playing = 0;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null && sources[i].isPlaying)
                    playing++;
            }
            return playing;
        }
    }
}
