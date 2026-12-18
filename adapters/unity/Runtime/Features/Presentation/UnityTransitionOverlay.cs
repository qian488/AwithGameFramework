using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>
    /// High-priority uGUI screen fade and progress overlay implementing <see cref="ISceneTransitionOverlay"/>.
    /// Blocks pointer raycasts while visible and always cleans up cleanly on disposal.
    /// </summary>
    public sealed class UnityTransitionOverlay : ISceneTransitionOverlay, IDisposable
    {
        private readonly GameObject _root;
        private readonly CanvasGroup _group;
        private readonly Text _status;
        private readonly RectTransform _progressFill;
        private readonly GameObject _progressTrack;
        private bool _disposed;

        /// <summary>Gets the current overlay opacity in [0, 1].</summary>
        public float Alpha => _disposed || _group == null ? 0f : _group.alpha;

        /// <summary>Gets the current status label displayed on the overlay.</summary>
        public string StatusText => _disposed || _status == null ? string.Empty : _status.text;

        /// <summary>Creates a screen-space overlay canvas for coordinated transitions.</summary>
        public UnityTransitionOverlay(Transform parent = null, UiThemeTokens theme = null, int sortingOrder = 500, Font font = null)
        {
            UiThemeTokens activeTheme = theme ?? UiThemeTokens.CreateDefault();
            Font activeFont = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _root = new GameObject("Transition Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster), typeof(CanvasGroup));
            if (parent != null) _root.transform.SetParent(parent, false);

            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = _root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            _group = _root.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;

            var backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(_root.transform, false);
            var backdropRect = (RectTransform)backdrop.transform;
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = activeTheme.CanvasBackground.WithAlpha(246).ToColor32();

            var labelObject = new GameObject("Status", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(_root.transform, false);
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.anchorMin = new Vector2(0.5f, 0.5f);
            labelRect.anchorMax = new Vector2(0.5f, 0.5f);
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.sizeDelta = new Vector2(680f, 44f);
            labelRect.anchoredPosition = new Vector2(0f, 16f);
            _status = labelObject.GetComponent<Text>();
            _status.font = activeFont;
            _status.fontSize = activeTheme.BodyFontSize + 3;
            _status.fontStyle = FontStyle.Bold;
            _status.alignment = TextAnchor.MiddleCenter;
            _status.color = activeTheme.TextPrimary.ToColor32();
            _status.raycastTarget = false;
            _status.text = string.Empty;

            _progressTrack = new GameObject("Progress Track", typeof(RectTransform), typeof(Image));
            _progressTrack.transform.SetParent(_root.transform, false);
            var trackRect = (RectTransform)_progressTrack.transform;
            trackRect.anchorMin = new Vector2(0.5f, 0.5f);
            trackRect.anchorMax = new Vector2(0.5f, 0.5f);
            trackRect.pivot = new Vector2(0.5f, 0.5f);
            trackRect.sizeDelta = new Vector2(360f, 6f);
            trackRect.anchoredPosition = new Vector2(0f, -20f);
            var trackImage = _progressTrack.GetComponent<Image>();
            trackImage.color = activeTheme.PanelSurface.ToColor32();
            trackImage.raycastTarget = false;

            var fillObject = new GameObject("Progress Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(_progressTrack.transform, false);
            _progressFill = (RectTransform)fillObject.transform;
            _progressFill.anchorMin = Vector2.zero;
            _progressFill.anchorMax = new Vector2(0f, 1f);
            _progressFill.offsetMin = Vector2.zero;
            _progressFill.offsetMax = Vector2.zero;
            var fillImage = fillObject.GetComponent<Image>();
            fillImage.color = activeTheme.Accent.ToColor32();
            fillImage.raycastTarget = false;

            _root.SetActive(false);
        }

        /// <inheritdoc />
        public async Task FadeOutAsync(string label, float durationSeconds, CancellationToken cancellationToken)
        {
            if (_disposed || _root == null) return;
            _root.SetActive(true);
            _group.blocksRaycasts = true;
            SetStatus(label, 0f);
            await FadeAsync(1f, durationSeconds, cancellationToken);
        }

        /// <inheritdoc />
        public void SetStatus(string label, float progress)
        {
            if (_disposed || _status == null) return;
            _status.text = label ?? string.Empty;
            float clamped = Mathf.Clamp01(progress);
            _progressTrack.SetActive(!string.IsNullOrEmpty(_status.text) || clamped > 0f);
            _progressFill.anchorMax = new Vector2(clamped, 1f);
        }

        /// <inheritdoc />
        public async Task FadeInAsync(float durationSeconds, CancellationToken cancellationToken)
        {
            if (_disposed || _root == null) return;
            await FadeAsync(0f, durationSeconds, cancellationToken);
            if (_disposed || _root == null) return;
            _group.blocksRaycasts = false;
            _root.SetActive(false);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }

        private async Task FadeAsync(float targetAlpha, float durationSeconds, CancellationToken cancellationToken)
        {
            if (_disposed || _group == null) return;
            if (durationSeconds <= 0.001f || !UnityEngine.Application.isPlaying)
            {
                _group.alpha = targetAlpha;
                return;
            }

            float startAlpha = _group.alpha;
            float elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                if (_disposed || _group == null) return;
                elapsed += Mathf.Max(Time.unscaledDeltaTime, 1f / 120f);
                float t = Mathf.Clamp01(elapsed / durationSeconds);
                float smooth = t * t * (3f - 2f * t);
                _group.alpha = Mathf.Lerp(startAlpha, targetAlpha, smooth);
            }

            if (!_disposed && _group != null) _group.alpha = targetAlpha;
        }
    }
}
