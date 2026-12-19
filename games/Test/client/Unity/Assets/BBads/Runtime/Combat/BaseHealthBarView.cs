using UnityEngine;
using UnityEngine.UI;

namespace BBads.Combat
{
    public sealed class BaseHealthBarView : MonoBehaviour
    {
        [SerializeField] Image fillImage;

        Vector3 baseScale = Vector3.one;
        Color fillBaseColor = Color.white;
        float punchRemaining;
        const float PunchDuration = 0.24f;

        public void SetValue(float current, float maximum)
        {
            if (fillImage == null)
                return;
            fillImage.fillAmount = maximum <= 0f ? 0f : Mathf.Clamp01(current / maximum);
        }

        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
        }

        public void PlayHitPunch()
        {
            punchRemaining = PunchDuration;
            if (fillImage != null)
                fillImage.color = Color.Lerp(fillBaseColor, new Color(1f, 0.36f, 0.32f, 1f), 0.72f);
            transform.localScale = baseScale * 1.09f;
        }

        void Awake()
        {
            baseScale = transform.localScale;
            if (fillImage != null)
                fillBaseColor = fillImage.color;
            ConfigureFill();
        }

        void Update()
        {
            if (punchRemaining <= 0f)
                return;
            punchRemaining = Mathf.Max(0f, punchRemaining - Time.unscaledDeltaTime);
            float t = punchRemaining / PunchDuration;
            transform.localScale = baseScale * (1f + 0.09f * t);
            if (fillImage != null)
                fillImage.color = Color.Lerp(fillBaseColor, new Color(1f, 0.36f, 0.32f, 1f), 0.72f * t);
        }

        void OnDisable()
        {
            punchRemaining = 0f;
            transform.localScale = baseScale;
            if (fillImage != null)
                fillImage.color = fillBaseColor;
        }

        void OnValidate()
        {
            if (fillImage == null)
            {
                Transform fill = transform.Find("Fill");
                if (fill != null)
                    fillImage = fill.GetComponent<Image>();
            }
            ConfigureFill();
        }

        void ConfigureFill()
        {
            if (fillImage == null)
                return;
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImage.fillClockwise = true;
        }
    }
}
