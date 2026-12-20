using System.Text;
using BBads.Data;
using BBads.Timeline;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BBads.UI
{
    [DisallowMultipleComponent]
    public sealed class TimeWavePresenter : MonoBehaviour
    {
        static readonly Color NormalLabelColor = new Color(0.95f, 0.98f, 1f, 1f);
        static readonly Color NormalBackgroundColor = new Color(0.08f, 0.14f, 0.22f, 0.82f);
        static readonly Color BossLabelColor = new Color(1f, 0.86f, 0.34f, 1f);
        static readonly Color BossBackgroundColor = new Color(0.48f, 0.07f, 0.10f, 0.90f);

        [SerializeField, Min(1)] int waveCount = 16;
        [SerializeField] TMP_Text waveText;
        [SerializeField] Image waveFill;

        ScenarioRunner scenarioRunner;
        ScenarioDefinition lastScenario;
        int displayedWave = -1;
        int displayedWaveCount = -1;
        float displayedProgress = -1f;
        Vector3 waveTextBaseScale = Vector3.one;
        Color waveTextBaseColor = Color.white;
        float wavePunchRemaining;
        const float WavePunchDuration = 0.45f;

        GameObject calloutBanner;
        CanvasGroup calloutGroup;
        Image calloutBackground;
        TextMeshProUGUI calloutLabel;
        float calloutElapsed;
        float calloutDuration;
        bool calloutBossMode;

        internal void SetScenarioRunner(ScenarioRunner value) => scenarioRunner = value;

        void Awake()
        {
            waveText ??= GetComponent<TMP_Text>();
            if (waveText != null)
            {
                waveTextBaseScale = waveText.transform.localScale;
                waveTextBaseColor = waveText.color;
            }
            if (waveFill == null)
            {
                Transform root = transform.parent;
                if (root != null)
                {
                    Transform fill = root.Find("WaveFill");
                    if (fill != null)
                        waveFill = fill.GetComponent<Image>();
                }
            }
            ApplyWave(1, waveCount, 0f, allowCallout: false);
            EnsureCalloutBanner();
        }

        void OnDisable()
        {
            wavePunchRemaining = 0f;
            if (waveText != null)
            {
                waveText.transform.localScale = waveTextBaseScale;
                waveText.color = waveTextBaseColor;
            }
            if (calloutBanner != null)
                calloutBanner.SetActive(false);
            calloutDuration = 0f;
        }

        void Update()
        {
            TickCallout(Time.unscaledDeltaTime);

            if (scenarioRunner == null || scenarioRunner.Scenario == null)
                return;

            ScenarioDefinition scenario = scenarioRunner.Scenario;
            bool scenarioChanged = scenario != lastScenario;
            if (scenarioChanged)
                lastScenario = scenario;

            float duration = Mathf.Max(0.001f, scenario.CampaignWaveCount > 0
                ? scenario.CampaignWaveDuration
                : scenario.Duration);
            float overallProgress = Mathf.Clamp01(scenarioRunner.Elapsed / duration);
            int campaignWaves = scenario.CampaignWaveCount;
            int totalWaves = campaignWaves > 0 ? campaignWaves : waveCount;
            float scaledProgress = overallProgress * totalWaves;
            int wave = overallProgress >= 1f
                ? totalWaves
                : Mathf.FloorToInt(scaledProgress) + 1;
            float waveProgress = overallProgress >= 1f
                ? 1f
                : scaledProgress - Mathf.Floor(scaledProgress);

            bool shouldCallout = scenarioRunner.IsPlaying &&
                ((displayedWave > 0 && wave != displayedWave) || (scenarioChanged && campaignWaves > 0));
            ApplyWave(wave, totalWaves, waveProgress, shouldCallout, scenario);
        }

        void ApplyWave(int wave, int totalWaves, float progress, bool allowCallout, ScenarioDefinition scenario = null)
        {
            progress = Mathf.Clamp01(progress);
            bool waveChanged = displayedWave != wave || displayedWaveCount != totalWaves;
            bool isFinalWave = wave >= totalWaves;
            if (waveChanged && waveText != null)
            {
                waveText.text = $"WAVE {wave}/{totalWaves}";
                waveText.color = isFinalWave ? BossLabelColor : waveTextBaseColor;
                displayedWave = wave;
                displayedWaveCount = totalWaves;
            }
            if (waveFill != null &&
                (Mathf.Abs(displayedProgress - progress) >= 0.002f ||
                 ((progress <= 0f || progress >= 1f) && !Mathf.Approximately(displayedProgress, progress))))
            {
                waveFill.fillAmount = progress;
                displayedProgress = progress;
            }

            if (allowCallout && (waveChanged || (scenario != null && scenario.CampaignWaveCount > 0 && wave == 1)))
            {
                bool isBossStage = scenario != null && scenario.IsBossStage;
                TriggerWaveCallout(wave, totalWaves, isFinalWave, isBossStage, scenario?.BossUnitId);
            }
        }

        void TriggerWaveCallout(int wave, int totalWaves, bool isFinalWave, bool isBossStage, string bossUnitId)
        {
            wavePunchRemaining = WavePunchDuration;
            if (calloutBanner == null || calloutLabel == null || calloutBackground == null)
                return;

            bool isBossEmphasis = isFinalWave && isBossStage;
            calloutBossMode = isBossEmphasis;
            calloutElapsed = 0f;
            calloutDuration = isBossEmphasis ? 2.25f : 1.35f;
            if (isBossEmphasis)
            {
                string bossName = isBossStage ? FormatBossName(bossUnitId) : string.Empty;
                calloutLabel.text = string.IsNullOrEmpty(bossName)
                    ? "BOSS WAVE — DEFEAT THE BOSS!"
                    : $"BOSS WAVE · {bossName.ToUpperInvariant()}";
                calloutLabel.color = BossLabelColor;
                calloutBackground.color = BossBackgroundColor;
            }
            else
            {
                calloutLabel.text = $"WAVE {wave} / {totalWaves}";
                calloutLabel.color = NormalLabelColor;
                calloutBackground.color = NormalBackgroundColor;
            }
            calloutBanner.SetActive(true);
            calloutGroup.alpha = 0f;
        }

        void TickCallout(float delta)
        {
            if (wavePunchRemaining > 0f && waveText != null)
            {
                wavePunchRemaining = Mathf.Max(0f, wavePunchRemaining - delta);
                float t = wavePunchRemaining / WavePunchDuration;
                float amp = calloutBossMode ? 0.28f : 0.18f;
                waveText.transform.localScale = waveTextBaseScale * (1f + amp * Mathf.Sin(t * Mathf.PI));
                if (wavePunchRemaining <= 0f)
                    waveText.transform.localScale = waveTextBaseScale;
            }

            if (calloutBanner == null || !calloutBanner.activeSelf || calloutDuration <= 0f)
                return;

            calloutElapsed += delta;
            float normalized = Mathf.Clamp01(calloutElapsed / calloutDuration);
            float alpha;
            if (normalized < 0.16f)
                alpha = normalized / 0.16f;
            else if (normalized > 0.72f)
                alpha = 1f - (normalized - 0.72f) / 0.28f;
            else
                alpha = 1f;

            calloutGroup.alpha = Mathf.Clamp01(alpha);
            float scale = normalized < 0.2f
                ? Mathf.Lerp(0.86f, calloutBossMode ? 1.08f : 1.02f, normalized / 0.2f)
                : Mathf.Lerp(calloutBossMode ? 1.08f : 1.02f, 1f, (normalized - 0.2f) / 0.8f);
            calloutBanner.transform.localScale = Vector3.one * scale;

            if (normalized >= 1f)
            {
                calloutBanner.SetActive(false);
                calloutDuration = 0f;
            }
        }

        void EnsureCalloutBanner()
        {
            if (calloutBanner != null || waveText == null)
                return;
            RectTransform parent = waveText.transform.parent as RectTransform;
            if (parent == null)
                return;

            calloutBanner = new GameObject("WaveCalloutBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            calloutBanner.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)calloutBanner.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(480f, 54f);
            rect.anchoredPosition = new Vector2(0f, -96f);

            calloutGroup = calloutBanner.GetComponent<CanvasGroup>();
            calloutGroup.blocksRaycasts = false;
            calloutGroup.interactable = false;

            calloutBackground = calloutBanner.GetComponent<Image>();
            calloutBackground.raycastTarget = false;

            GameObject textObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObj.layer = calloutBanner.layer;
            calloutLabel = textObj.GetComponent<TextMeshProUGUI>();
            RectTransform textRect = calloutLabel.rectTransform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 4f);
            textRect.offsetMax = new Vector2(-12f, -4f);
            calloutLabel.font = waveText.font;
            calloutLabel.fontSharedMaterial = waveText.fontSharedMaterial;
            calloutLabel.alignment = TextAlignmentOptions.Center;
            calloutLabel.enableAutoSizing = true;
            calloutLabel.fontSizeMin = 16f;
            calloutLabel.fontSizeMax = 30f;
            calloutLabel.fontStyle = FontStyles.Bold;
            calloutLabel.raycastTarget = false;
            calloutBanner.SetActive(false);
        }

        static string FormatBossName(string bossUnitId)
        {
            if (string.IsNullOrWhiteSpace(bossUnitId))
                return string.Empty;
            string cleaned = bossUnitId.StartsWith("Enemy", System.StringComparison.OrdinalIgnoreCase)
                ? bossUnitId.Substring(5)
                : bossUnitId;
            StringBuilder sb = new StringBuilder(cleaned.Length + 6);
            for (int i = 0; i < cleaned.Length; i++)
            {
                char c = cleaned[i];
                if (i > 0 && char.IsUpper(c) && !char.IsWhiteSpace(cleaned[i - 1]))
                    sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }
}
