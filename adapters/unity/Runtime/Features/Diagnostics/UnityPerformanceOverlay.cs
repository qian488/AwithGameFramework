using System;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Diagnostics;
using AwithGameFrame.Unity.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace AwithGameFrame.Unity.Diagnostics
{
    /// <summary>
    /// Lightweight uGUI runtime diagnostics HUD displaying rolling FPS, frame-time P95/P99,
    /// managed heap delta, and active audio source count for long-run stability checks.
    /// </summary>
    public sealed class UnityPerformanceOverlay : IDisposable
    {
        private readonly FrameBudgetMonitor _monitor;
        private readonly GameObject _root;
        private readonly Text _readout;
        private readonly Func<string> _extraMetrics;
        private long _lastMemory;
        private float _refreshTimer;
        private bool _visible;
        private bool _disposed;

        /// <summary>Creates a toggleable runtime performance overlay.</summary>
        public UnityPerformanceOverlay(
            Transform parent = null,
            double budgetMs = 16.67,
            int windowSize = 120,
            bool startVisible = false,
            Func<string> extraMetrics = null,
            UiThemeTokens theme = null,
            Font font = null)
        {
            UiThemeTokens activeTheme = theme ?? UiThemeTokens.CreateDefault();
            Font activeFont = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _monitor = new FrameBudgetMonitor(windowSize, budgetMs);
            _extraMetrics = extraMetrics;
            _lastMemory = GC.GetTotalMemory(false);
            _visible = startVisible;

            _root = new GameObject("Performance Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            if (parent != null) _root.transform.SetParent(parent, false);

            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600;

            var scaler = _root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(_root.transform, false);
            var panelRect = (RectTransform)panel.transform;
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(12f, -12f);
            panelRect.sizeDelta = new Vector2(360f, 96f);
            var bg = panel.GetComponent<Image>();
            bg.color = activeTheme.ScrimOverlay.ToColor32();
            bg.raycastTarget = false;

            var label = new GameObject("Readout", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(panel.transform, false);
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10f, 6f);
            labelRect.offsetMax = new Vector2(-10f, -6f);
            _readout = label.GetComponent<Text>();
            _readout.font = activeFont;
            _readout.fontSize = 14;
            _readout.alignment = TextAnchor.UpperLeft;
            _readout.color = activeTheme.TextPrimary.ToColor32();
            _readout.raycastTarget = false;
            _readout.text = "Perf: warming up...";

            _root.SetActive(_visible);
        }

        /// <summary>Gets or sets whether the overlay is visible.</summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                if (_disposed) return;
                _visible = value;
                if (_root != null) _root.SetActive(_visible);
            }
        }

        /// <summary>Gets the latest rolling performance snapshot.</summary>
        public FrameBudgetSnapshot CurrentSnapshot => _monitor.GetSnapshot();

        /// <summary>Gets the currently rendered readout text.</summary>
        public string ReadoutText => _disposed || _readout == null ? string.Empty : _readout.text;

        /// <summary>Records one frame sample and updates the visible text at a throttled cadence.</summary>
        public void Sample(float unscaledDelta)
        {
            if (_disposed || unscaledDelta <= 0f) return;
            long currentMemory = GC.GetTotalMemory(false);
            long deltaBytes = currentMemory - _lastMemory;
            _lastMemory = currentMemory;
            _monitor.Record(unscaledDelta, deltaBytes);

            _refreshTimer += unscaledDelta;
            if (!_visible || _refreshTimer < 0.2f || _readout == null) return;
            _refreshTimer = 0f;
            RefreshText();
        }

        /// <summary>Forces an immediate readout text refresh from the latest snapshot.</summary>
        public void RefreshText()
        {
            if (_disposed || _readout == null) return;
            FrameBudgetSnapshot snap = _monitor.GetSnapshot();
            int audioSources = UnityEngine.Object.FindObjectsOfType<AudioSource>().Length;
            long heapMb = GC.GetTotalMemory(false) / (1024L * 1024L);
            string extra = _extraMetrics?.Invoke();
            _readout.text =
                $"FPS {snap.AverageFps:0.0}  |  Avg {snap.AverageMs:0.0}ms  P95 {snap.P95Ms:0.0}ms  P99 {snap.P99Ms:0.0}ms\n" +
                $"Heap {heapMb}MB  |  OverBudget {snap.OverBudgetFrames}/{snap.SampleCount}  |  Audio {audioSources}" +
                (string.IsNullOrEmpty(extra) ? string.Empty : "\n" + extra);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }
    }
}
