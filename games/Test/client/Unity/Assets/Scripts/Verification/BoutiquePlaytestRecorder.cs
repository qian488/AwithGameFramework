using System;
using System.IO;
using Test.Application.Showcase;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Test.Client.Showcase
{
    internal sealed class BoutiquePlaytestRecorder : MonoBehaviour
    {
        private readonly BoutiquePlaytestClock clock = new BoutiquePlaytestClock();
        private ShowcaseHub hub;
        private string reportPath;
        private bool paused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRecording()
        {
            if (UnityEngine.Application.isEditor || UnityEngine.Application.isBatchMode) return;
            string path = RainPassCamp.Argument("-boutique-playtest");
            if (string.IsNullOrWhiteSpace(path)) return;

            var hub = FindObjectOfType<ShowcaseHub>();
            if (hub == null) return;

            try
            {
                string fullPath = Path.GetFullPath(path);
                using (var writer = new StreamWriter(new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read)))
                {
                    writer.WriteLine(JsonUtility.ToJson(new Header
                    {
                        startedUtc = DateTime.UtcNow.ToString("O"),
                        unityVersion = UnityEngine.Application.unityVersion,
                        buildGuid = UnityEngine.Application.buildGUID
                    }));
                }
                var recorder = hub.gameObject.AddComponent<BoutiquePlaytestRecorder>();
                recorder.hub = hub;
                recorder.reportPath = fullPath;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Debug.LogWarning($"Could not start the Demo playtest recording: {error.Message}");
            }
        }

        private void Update()
        {
            if (Keyboard.current?.f8Key.wasPressedThisFrame == true) paused = !paused;
            Observe(UnityEngine.Application.isFocused);
        }

        private void OnApplicationFocus(bool focused) => Observe(focused);

        private void Observe(bool focused)
        {
            if (reportPath == null) return;
            ShowcaseRoute? route = hub != null && hub.IsReady ? hub.ActivePlaytestRoute : null;
            Write(clock.Observe(route, focused && !paused, Time.realtimeSinceStartupAsDouble));
        }

        private void OnDestroy()
        {
            if (reportPath == null) return;
            Write(clock.Observe(null, false, Time.realtimeSinceStartupAsDouble));
            reportPath = null;
        }

        private void OnGUI()
        {
            if (reportPath != null && paused) GUI.Box(new Rect(12, 12, 214, 26), "Playtest timer paused   [F8]");
        }

        private void Write(BoutiquePlaytestClock.Visit visit)
        {
            if (visit == null) return;
            try { File.AppendAllText(reportPath, JsonUtility.ToJson(visit) + Environment.NewLine); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not write the Demo playtest recording: {error.Message}");
                reportPath = null;
            }
        }

        [Serializable]
        private sealed class Header
        {
            public int schemaVersion = 1;
            public string startedUtc;
            public string unityVersion;
            public string buildGuid;
        }
    }

    internal sealed class BoutiquePlaytestClock
    {
        private ShowcaseRoute? current;
        private double start;
        private double last;
        private double foreground;
        private bool counting;

        internal Visit Observe(ShowcaseRoute? route, bool countForeground, double now)
        {
            if (counting) foreground += now - last;
            Visit complete = null;
            if (route != current)
            {
                if (current.HasValue)
                    complete = new Visit { route = current.Value.ToString(), elapsedSeconds = now - start, foregroundSeconds = foreground };
                current = route;
                start = now;
                foreground = 0;
            }
            last = now;
            counting = route.HasValue && countForeground;
            return complete;
        }

        [Serializable]
        internal sealed class Visit
        {
            public string route;
            public double elapsedSeconds;
            public double foregroundSeconds;
        }
    }
}
