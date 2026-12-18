using AwithGameFrame.Extensions.Presentation;
using UnityEngine;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>
    /// Automatically fits a <see cref="RectTransform"/> to <see cref="Screen.safeArea"/>
    /// using <see cref="SafeAreaRules"/> whenever resolution or safe area changes.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class UnitySafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rect;
        private Rect _lastSafeArea;
        private int _lastWidth;
        private int _lastHeight;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            Apply(Screen.width, Screen.height, Screen.safeArea);
        }

        private void Update()
        {
            Rect safe = Screen.safeArea;
            if (Screen.width != _lastWidth || Screen.height != _lastHeight || safe != _lastSafeArea)
                Apply(Screen.width, Screen.height, safe);
        }

        /// <summary>Applies the normalized bounds for an explicit screen size and safe-area rectangle.</summary>
        public void Apply(int screenWidth, int screenHeight, Rect safeArea)
        {
            if (_rect == null) _rect = (RectTransform)transform;
            _lastWidth = screenWidth;
            _lastHeight = screenHeight;
            _lastSafeArea = safeArea;

            SafeAreaBounds bounds = SafeAreaRules.ComputeNormalizedBounds(
                screenWidth, screenHeight, safeArea.x, safeArea.y, safeArea.width, safeArea.height);
            _rect.anchorMin = new Vector2(bounds.MinX, bounds.MinY);
            _rect.anchorMax = new Vector2(bounds.MaxX, bounds.MaxY);
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
