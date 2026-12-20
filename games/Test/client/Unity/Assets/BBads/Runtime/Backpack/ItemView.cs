using System;
using System.Collections.Generic;
using BBads.Data;
using BBads.Quality;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BBads.Backpack
{
    public enum ItemViewOrigin
    {
        None,
        Grid,
        Tray
    }

    [DisallowMultipleComponent]
    public sealed class ItemView : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        const string DefaultSlotCellSpriteResourcePath = "BBads/Items/Bag_Slot";
        const float DragLiftScale = 1.06f;
        const int MaxChargePips = 8;

        static readonly Dictionary<string, Sprite> SpriteCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        [SerializeField] RectTransform rectTransform;
        [SerializeField] Image frameImage;
        [SerializeField] Image progressFillImage;
        [SerializeField] Image iconImage;
        [SerializeField] RectTransform slotCellRoot;
        [SerializeField] Image[] slotCellImages = new Image[0];

        ItemDefinition definition;
        BackpackPresenter interactionOwner;
        ItemViewOrigin origin;
        int sourceId;
        Vector2 targetPosition;
        bool hasTarget;
        bool positionSettled;
        float lastCooldownFill = -1f;
        float lastActivationFill = -1f;
        float layoutScale = 1f;
        int? dragPointerId;
        bool presentationLocked;
        float displayedActivation;
        float targetActivation;
        bool activationWrapping;
        bool activationResetPending;
        float feedbackRemaining;
        float feedbackDuration;
        int feedbackPulseCount;
        float feedbackScale;
        Color feedbackColor = Color.white;
        bool feedbackShrinkFirst;
        int mergeSparkleCount;
        Color frameBaseColor = Color.white;
        Color iconBaseColor = Color.white;
        Color progressBaseColor = Color.white;
        bool isDragging;
        bool trayMergeHighlighted;
        bool unlinkedWarning;
        float unlinkedPulseClock;
        float invalidShakeRemaining;
        float invalidShakeDuration;
        float currentChargeValue;
        float requiredChargeValue;
        RectTransform chargePipRoot;
        readonly List<Image> chargePipFills = new List<Image>();
        readonly List<Image> chargePipBacks = new List<Image>();
        Image unlinkedBadge;
        static readonly Color InvalidDropColor = new Color32(0xFF, 0x5C, 0x57, 255);
        static readonly Color TrayMergeTintColor = new Color32(0xFF, 0xD4, 0x66, 255);
        static readonly Color PipFilledColor = new Color32(0xFF, 0xEB, 0x6B, 255);
        static readonly Color PipEmptyColor = new Color32(0x1E, 0x24, 0x30, 215);
        static readonly Color UnlinkedBadgeColor = new Color32(0xFF, 0xB8, 0x45, 235);

        public ItemDefinition Definition => definition;
        public ItemViewOrigin Origin => origin;
        public int SourceId => sourceId;
        public RectTransform RectTransform => rectTransform != null
            ? rectTransform
            : rectTransform = transform as RectTransform;

        public void Configure(ItemDefinition value, float cellSize, float cellGap)
        {
            definition = value;
            if (rectTransform == null)
                rectTransform = transform as RectTransform;

            Vector2 layoutSize = CalculateLayoutSize(value, cellSize, cellGap);
            rectTransform.sizeDelta = layoutSize;
            bool isSlot = value != null && value.type == ItemType.Slot;

            if (frameImage != null)
            {
                frameImage.gameObject.SetActive(!isSlot);
                frameImage.sprite = LoadSprite(value != null ? value.frameResourcePath : null);
                frameImage.enabled = frameImage.sprite != null;
                frameImage.color = Color.white;
                frameBaseColor = frameImage.color;
            }

            if (progressFillImage != null)
            {
                progressFillImage.sprite = frameImage != null ? frameImage.sprite : null;
                progressFillImage.type = Image.Type.Filled;
                progressFillImage.fillMethod = Image.FillMethod.Vertical;
                progressFillImage.fillOrigin = (int)Image.OriginVertical.Bottom;
                progressFillImage.color = TypeColor(value != null ? value.type : ItemType.None);
                progressBaseColor = progressFillImage.color;
                progressFillImage.fillAmount = 0f;
                progressFillImage.gameObject.SetActive(
                    value != null && (value.type == ItemType.Fish || value.type == ItemType.Cat));
            }

            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(!isSlot);
                iconImage.sprite = LoadSprite(value != null ? value.pictureResourcePath : null);
                iconImage.enabled = iconImage.sprite != null;
                iconImage.preserveAspect = true;
                iconImage.color = Color.white;
                iconBaseColor = iconImage.color;
            }

            ConfigureSlotCells(value, cellSize, cellGap, isSlot);
            ConfigureChargePips(value);
            SetUnlinkedWarning(false);
            SetTrayMergeHighlight(false);

            SetCooldown(0f, 0f);
            displayedActivation = 0f;
            targetActivation = 0f;
            lastCooldownFill = -1f;
            lastActivationFill = -1f;
            currentChargeValue = 0f;
            requiredChargeValue = value != null ? value.fishCost : 0f;
            activationWrapping = false;
            activationResetPending = false;
            SetActivation(0f, value != null ? value.fishCost : 0f);
            displayedActivation = targetActivation;
            RefreshChargePipVisuals();
            feedbackRemaining = 0f;
            invalidShakeRemaining = 0f;
            isDragging = false;
            presentationLocked = false;
            layoutScale = 1f;
            if (rectTransform != null)
                rectTransform.localScale = Vector3.one;
        }

        public void BindInteraction(
            BackpackPresenter owner,
            ItemViewOrigin valueOrigin,
            int valueSourceId)
        {
            interactionOwner = owner;
            origin = valueOrigin;
            sourceId = valueSourceId;
        }

        void ConfigureSlotCells(
            ItemDefinition value,
            float cellSize,
            float cellGap,
            bool isSlot)
        {
            if (slotCellRoot != null)
                slotCellRoot.gameObject.SetActive(isSlot);
            for (int i = 0; i < slotCellImages.Length; i++)
                if (slotCellImages[i] != null)
                {
                    slotCellImages[i].raycastTarget = false;
                    slotCellImages[i].gameObject.SetActive(false);
                }
            if (!isSlot || value == null)
                return;

            IReadOnlyList<Vector2Int> cells = value.EffectiveCells;
            GetBounds(cells, out int minX, out int minY, out int maxX, out int maxY);
            float centerX = (minX + maxX) * 0.5f;
            float centerY = (minY + maxY) * 0.5f;
            float pitch = cellSize + cellGap;
            Sprite cellSprite = LoadSprite(value.frameResourcePath);
            if (cellSprite == null)
                cellSprite = LoadSprite(DefaultSlotCellSpriteResourcePath);
            int visibleCount = Mathf.Min(cells.Count, slotCellImages.Length);
            for (int i = 0; i < visibleCount; i++)
            {
                Image image = slotCellImages[i];
                if (image == null)
                    continue;
                Vector2Int cell = cells[i];
                RectTransform cellRect = image.rectTransform;
                cellRect.sizeDelta = Vector2.one * cellSize;
                cellRect.anchoredPosition = new Vector2(
                    (cell.x - centerX) * pitch,
                    (cell.y - centerY) * pitch);
                image.sprite = cellSprite;
                image.color = Color.white;
                image.preserveAspect = true;
                image.enabled = cellSprite != null;
                image.raycastTarget = true;
                image.gameObject.SetActive(true);
            }
            if (cells.Count > slotCellImages.Length)
                Debug.LogError(
                    $"Slot shape '{value.shapeResourcePath}' needs {cells.Count} prebuilt cells, " +
                    $"but ItemView only has {slotCellImages.Length}.",
                    this);
        }

        public static Vector2 CalculateLayoutSize(
            ItemDefinition value,
            float cellSize,
            float cellGap)
        {
            GetBounds(value != null ? value.EffectiveCells : null,
                out int minX, out int minY, out int maxX, out int maxY);
            int width = maxX - minX + 1;
            int height = maxY - minY + 1;
            return new Vector2(
                width * cellSize + Mathf.Max(0, width - 1) * cellGap,
                height * cellSize + Mathf.Max(0, height - 1) * cellGap);
        }

        public void SetTargetPosition(Vector2 value, bool immediate = false)
        {
            if (immediate)
            {
                targetPosition = value;
                hasTarget = true;
                positionSettled = true;
                if (rectTransform != null)
                    rectTransform.anchoredPosition = value;
                return;
            }

            if (!hasTarget || (targetPosition - value).sqrMagnitude > 0.0004f)
            {
                targetPosition = value;
                hasTarget = true;
                positionSettled = false;
            }
        }

        internal void SetLayoutScale(float value)
        {
            if (Mathf.Approximately(layoutScale, value))
                return;

            layoutScale = value;
            if (feedbackRemaining <= 0f && rectTransform != null)
                rectTransform.localScale = Vector3.one * (layoutScale * (isDragging ? DragLiftScale : 1f));
        }

        public void SetTrayMergeHighlight(bool active)
        {
            if (trayMergeHighlighted == active)
                return;
            trayMergeHighlighted = active;
            if (feedbackRemaining <= 0f)
                ApplyRestingTint();
        }

        public void SetUnlinkedWarning(bool unlinked)
        {
            bool effective = unlinked && definition != null && definition.type == ItemType.Cat;
            if (unlinkedWarning == effective && (unlinkedBadge != null || !effective))
                return;
            unlinkedWarning = effective;
            if (effective)
                EnsureUnlinkedBadge();
            if (unlinkedBadge != null)
                unlinkedBadge.gameObject.SetActive(effective);
            if (feedbackRemaining <= 0f)
                ApplyRestingTint();
        }

        public void PlayInvalidDropFeedback()
        {
            invalidShakeDuration = 0.24f;
            invalidShakeRemaining = invalidShakeDuration;
            positionSettled = false;
            BeginFeedback(InvalidDropColor, 2, 0.24f, 0.06f, false);
        }

        public void TickVisual(float deltaTime)
        {
            if (rectTransform == null)
                return;
            float safeDelta = Mathf.Max(0f, deltaTime);
            if (!dragPointerId.HasValue && !presentationLocked && hasTarget && (!positionSettled || invalidShakeRemaining > 0f))
            {
                Vector2 currentPos = rectTransform.anchoredPosition;
                if (invalidShakeRemaining > 0f)
                {
                    float t = 1f - Mathf.Exp(-10f * safeDelta);
                    Vector2 settled = Vector2.Lerp(currentPos, targetPosition, t);
                    invalidShakeRemaining = Mathf.Max(0f, invalidShakeRemaining - safeDelta);
                    float norm = invalidShakeDuration > 0f ? invalidShakeRemaining / invalidShakeDuration : 0f;
                    float shakeX = Mathf.Sin((1f - norm) * Mathf.PI * 5f) * 9f * norm;
                    settled.x = targetPosition.x + shakeX;
                    if (invalidShakeRemaining <= 0f)
                    {
                        settled = targetPosition;
                        positionSettled = true;
                    }
                    rectTransform.anchoredPosition = settled;
                }
                else
                {
                    float sqrDist = (targetPosition - currentPos).sqrMagnitude;
                    if (sqrDist <= 0.0004f)
                    {
                        if (sqrDist > 0f)
                            rectTransform.anchoredPosition = targetPosition;
                        positionSettled = true;
                    }
                    else
                    {
                        float t = 1f - Mathf.Exp(-10f * safeDelta);
                        Vector2 settled = Vector2.Lerp(currentPos, targetPosition, t);
                        if ((targetPosition - settled).sqrMagnitude <= 0.0004f)
                        {
                            settled = targetPosition;
                            positionSettled = true;
                        }
                        rectTransform.anchoredPosition = settled;
                    }
                }
            }

            if (unlinkedWarning && unlinkedBadge != null)
            {
                unlinkedPulseClock += safeDelta;
                float pulse = 0.55f + 0.45f * Mathf.Sin(unlinkedPulseClock * 4.2f);
                Color badgeColor = UnlinkedBadgeColor;
                badgeColor.a = Mathf.Lerp(0.45f, 0.95f, pulse);
                unlinkedBadge.color = badgeColor;
                unlinkedBadge.rectTransform.localScale = Vector3.one * (0.92f + 0.14f * pulse);
            }

            if (definition != null && definition.type == ItemType.Cat && progressFillImage != null)
            {
                if (activationWrapping)
                {
                    displayedActivation = Mathf.MoveTowards(displayedActivation, 1f, safeDelta * 4f);
                    if (displayedActivation >= 0.999f)
                    {
                        displayedActivation = 1f;
                        activationWrapping = false;
                        activationResetPending = true;
                    }
                }
                else if (activationResetPending)
                {
                    displayedActivation = 0f;
                    activationResetPending = false;
                }
                else if (Mathf.Abs(displayedActivation - targetActivation) >= 0.001f)
                {
                    float t = 1f - Mathf.Exp(-8f * safeDelta);
                    displayedActivation = Mathf.Lerp(displayedActivation, targetActivation, t);
                    if (Mathf.Abs(displayedActivation - targetActivation) < 0.001f)
                        displayedActivation = targetActivation;
                }

                if (Mathf.Abs(lastActivationFill - displayedActivation) >= 0.0005f)
                {
                    lastActivationFill = displayedActivation;
                    progressFillImage.fillAmount = displayedActivation;
                }
            }

            TickFeedback(safeDelta);
        }

        public void SetPresentationLocked(bool value)
        {
            presentationLocked = value;
            if (value)
            {
                hasTarget = false;
                rectTransform?.SetAsLastSibling();
            }
        }

        public void SetPresentationWorldPosition(Vector3 worldPosition)
        {
            if (rectTransform != null)
                rectTransform.position = worldPosition;
        }

        public void PlayPlacementFeedback() =>
            BeginFeedback(new Color32(0x74, 0xF2, 0x87, 255), 1, 0.28f, 0.12f, false);

        public void PlayMergeFeedback(int mergeLevel)
        {
            int level = Mathf.Clamp(mergeLevel, 2, 4);
            ConfigureMergeSparkles(level);
            BeginFeedback(Color.white, level, 0.14f * level, 0.18f, true);
        }

        public void PlayFishCycleFeedback() =>
            BeginFeedback(new Color32(0x46, 0xCA, 0xFF, 255), 1, 0.24f, 0.10f, false);

        public void PlayCatChargeFeedback(bool summoned) =>
            BeginFeedback(new Color32(0xFF, 0xF2, 0x7C, 255), summoned ? 2 : 1, summoned ? 0.42f : 0.24f, summoned ? 0.18f : 0.10f, false);

        void BeginFeedback(Color color, int pulseCount, float duration, float scale, bool shrinkFirst)
        {
            feedbackColor = color;
            feedbackPulseCount = Mathf.Max(1, pulseCount);
            feedbackDuration = Mathf.Max(0.01f, duration);
            feedbackRemaining = feedbackDuration;
            feedbackScale = Mathf.Max(0f, scale);
            feedbackShrinkFirst = shrinkFirst;
        }

        void TickFeedback(float deltaTime)
        {
            if (feedbackRemaining <= 0f)
                return;

            feedbackRemaining = Mathf.Max(0f, feedbackRemaining - deltaTime);
            float normalized = 1f - feedbackRemaining / feedbackDuration;
            float pulse = Mathf.Sin(normalized * Mathf.PI * feedbackPulseCount);
            float visiblePulse = Mathf.Abs(pulse);
            float scaleOffset = visiblePulse * feedbackScale;
            if (feedbackShrinkFirst && normalized < 0.22f)
                scaleOffset = -Mathf.Sin(normalized / 0.22f * Mathf.PI) * 0.12f;
            rectTransform.localScale = Vector3.one * (layoutScale * (1f + scaleOffset));

            float tint = visiblePulse * 0.65f;
            if (frameImage != null)
                frameImage.color = Color.Lerp(frameBaseColor, feedbackColor, tint);
            if (iconImage != null)
                iconImage.color = Color.Lerp(iconBaseColor, feedbackColor, tint);
            if (progressFillImage != null)
                progressFillImage.color = Color.Lerp(progressBaseColor, Color.white, tint);
            TickMergeSparkles(normalized, visiblePulse);

            if (feedbackRemaining > 0f)
                return;
            rectTransform.localScale = Vector3.one * (layoutScale * (isDragging ? DragLiftScale : 1f));
            ApplyRestingTint();
            HideMergeSparkles();
        }

        void ApplyRestingTint()
        {
            Color targetFrame = frameBaseColor;
            Color targetIcon = iconBaseColor;
            if (trayMergeHighlighted)
            {
                targetFrame = Color.Lerp(frameBaseColor, TrayMergeTintColor, 0.58f);
                targetIcon = Color.Lerp(iconBaseColor, TrayMergeTintColor, 0.35f);
            }
            else if (unlinkedWarning)
            {
                targetFrame = frameBaseColor * new Color(0.86f, 0.84f, 0.80f, 1f);
                targetIcon = iconBaseColor * new Color(0.88f, 0.86f, 0.84f, 1f);
            }

            if (frameImage != null)
                frameImage.color = targetFrame;
            if (iconImage != null)
                iconImage.color = targetIcon;
            if (progressFillImage != null)
                progressFillImage.color = progressBaseColor;
        }

        void ConfigureChargePips(ItemDefinition value)
        {
            bool showPips = value != null && value.type == ItemType.Cat && value.fishCost >= 1f;
            if (!showPips)
            {
                if (chargePipRoot != null)
                    chargePipRoot.gameObject.SetActive(false);
                return;
            }

            EnsureChargePipRoot();
            int pipCount = Mathf.Clamp(Mathf.CeilToInt(value.fishCost), 1, MaxChargePips);
            while (chargePipFills.Count < pipCount)
                AddChargePipSegment();

            float totalWidth = Mathf.Max(28f, (rectTransform != null ? rectTransform.sizeDelta.x : 72f) - 16f);
            float gap = 3f;
            float pipWidth = Mathf.Clamp((totalWidth - gap * (pipCount - 1)) / pipCount, 6f, 20f);
            float usedWidth = pipWidth * pipCount + gap * (pipCount - 1);
            float startX = -usedWidth * 0.5f + pipWidth * 0.5f;

            for (int i = 0; i < chargePipBacks.Count; i++)
            {
                bool active = i < pipCount;
                chargePipBacks[i].gameObject.SetActive(active);
                if (!active)
                    continue;
                RectTransform backRect = chargePipBacks[i].rectTransform;
                backRect.sizeDelta = new Vector2(pipWidth, 7f);
                backRect.anchoredPosition = new Vector2(startX + i * (pipWidth + gap), 0f);
            }

            chargePipRoot.gameObject.SetActive(true);
            RefreshChargePipVisuals();
        }

        void EnsureChargePipRoot()
        {
            if (chargePipRoot != null)
                return;
            var rootObj = new GameObject("ChargePips", typeof(RectTransform));
            rootObj.layer = gameObject.layer;
            chargePipRoot = (RectTransform)rootObj.transform;
            chargePipRoot.SetParent(transform, false);
            chargePipRoot.anchorMin = new Vector2(0.5f, 0f);
            chargePipRoot.anchorMax = new Vector2(0.5f, 0f);
            chargePipRoot.pivot = new Vector2(0.5f, 0f);
            chargePipRoot.anchoredPosition = new Vector2(0f, 6f);
            chargePipRoot.sizeDelta = new Vector2(64f, 10f);
        }

        void AddChargePipSegment()
        {
            var backObj = new GameObject($"Pip_{chargePipBacks.Count}", typeof(RectTransform), typeof(Image));
            backObj.layer = gameObject.layer;
            Image back = backObj.GetComponent<Image>();
            back.rectTransform.SetParent(chargePipRoot, false);
            back.color = PipEmptyColor;
            back.raycastTarget = false;

            var fillObj = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObj.layer = gameObject.layer;
            Image fill = fillObj.GetComponent<Image>();
            fill.rectTransform.SetParent(back.rectTransform, false);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = new Vector2(1f, 1f);
            fill.rectTransform.offsetMax = new Vector2(-1f, -1f);
            fill.color = PipFilledColor;
            fill.raycastTarget = false;

            chargePipBacks.Add(back);
            chargePipFills.Add(fill);
        }

        void RefreshChargePipVisuals()
        {
            if (chargePipRoot == null || !chargePipRoot.gameObject.activeSelf || requiredChargeValue <= 0f)
                return;

            int pipCount = Mathf.Clamp(Mathf.CeilToInt(requiredChargeValue), 1, chargePipFills.Count);
            float chargeUnits = Mathf.Clamp(currentChargeValue, 0f, requiredChargeValue);
            float unitsPerPip = requiredChargeValue / pipCount;
            for (int i = 0; i < pipCount; i++)
            {
                float fillRatio = Mathf.Clamp01((chargeUnits - i * unitsPerPip) / Mathf.Max(0.001f, unitsPerPip));
                Image fill = chargePipFills[i];
                if (fill == null)
                    continue;
                bool shouldEnable = fillRatio > 0.02f;
                if (fill.enabled != shouldEnable)
                    fill.enabled = shouldEnable;
                Color c = PipFilledColor;
                c.a = Mathf.Lerp(0.45f, 1f, fillRatio);
                if (fill.color != c)
                    fill.color = c;
            }
        }

        void EnsureUnlinkedBadge()
        {
            if (unlinkedBadge != null)
                return;
            var obj = new GameObject("UnlinkedWarning", typeof(RectTransform), typeof(Image));
            obj.layer = gameObject.layer;
            unlinkedBadge = obj.GetComponent<Image>();
            RectTransform rect = unlinkedBadge.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(14f, 14f);
            rect.anchoredPosition = new Vector2(-6f, -6f);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            unlinkedBadge.color = UnlinkedBadgeColor;
            unlinkedBadge.raycastTarget = false;
            obj.SetActive(false);
        }

        void ConfigureMergeSparkles(int count)
        {
            mergeSparkleCount = Mathf.Min(count, slotCellImages.Length);
            if (slotCellRoot == null || mergeSparkleCount <= 0)
                return;
            slotCellRoot.gameObject.SetActive(true);
            float radiusX = Mathf.Max(24f, rectTransform != null ? rectTransform.rect.width * 0.42f : 32f);
            float radiusY = Mathf.Max(24f, rectTransform != null ? rectTransform.rect.height * 0.42f : 32f);
            for (int i = 0; i < slotCellImages.Length; i++)
            {
                Image image = slotCellImages[i];
                if (image == null)
                    continue;
                bool visible = i < mergeSparkleCount;
                image.gameObject.SetActive(visible);
                if (!visible)
                    continue;
                float angle = (Mathf.PI * 2f * i / mergeSparkleCount) + Mathf.PI * 0.25f;
                RectTransform sparkleRect = image.rectTransform;
                sparkleRect.sizeDelta = Vector2.one * 14f;
                sparkleRect.anchoredPosition = new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
                sparkleRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
                image.sprite = null;
                image.type = Image.Type.Simple;
                image.enabled = true;
                image.raycastTarget = false;
                image.color = Color.white;
            }
        }

        void TickMergeSparkles(float normalized, float pulse)
        {
            if (mergeSparkleCount <= 0)
                return;
            float alpha = Mathf.Sin(Mathf.Clamp01(normalized) * Mathf.PI);
            for (int i = 0; i < mergeSparkleCount; i++)
            {
                Image image = slotCellImages[i];
                if (image == null)
                    continue;
                image.color = new Color(1f, 1f, 1f, alpha);
                image.rectTransform.localScale = Vector3.one * (0.65f + pulse * 0.75f);
            }
        }

        void HideMergeSparkles()
        {
            if (mergeSparkleCount <= 0)
                return;
            for (int i = 0; i < slotCellImages.Length; i++)
                if (slotCellImages[i] != null)
                {
                    slotCellImages[i].rectTransform.localScale = Vector3.one;
                    slotCellImages[i].gameObject.SetActive(false);
                }
            mergeSparkleCount = 0;
            if (slotCellRoot != null && (definition == null || definition.type != ItemType.Slot))
                slotCellRoot.gameObject.SetActive(false);
        }

        public void SetCooldown(float remaining, float duration)
        {
            if (progressFillImage == null || definition == null || definition.type != ItemType.Fish)
                return;
            float fill = duration > 0f
                ? 1f - Mathf.Clamp01(remaining / duration)
                : 0f;
            if (Mathf.Abs(lastCooldownFill - fill) >= 0.0005f || fill <= 0f || fill >= 1f)
            {
                if (lastCooldownFill != fill)
                {
                    lastCooldownFill = fill;
                    progressFillImage.fillAmount = fill;
                }
            }
        }

        public void SetActivation(float current, float required)
        {
            if (progressFillImage == null || definition == null || definition.type != ItemType.Cat)
                return;
            float clampedCurrent = Mathf.Max(0f, current);
            float clampedRequired = Mathf.Max(0f, required);
            if (Mathf.Approximately(clampedCurrent, currentChargeValue) &&
                Mathf.Approximately(clampedRequired, requiredChargeValue))
                return;
            currentChargeValue = clampedCurrent;
            requiredChargeValue = clampedRequired;
            float nextActivation = clampedRequired > 0f ? Mathf.Clamp01(clampedCurrent / clampedRequired) : 0f;
            if (nextActivation < targetActivation - 0.001f && displayedActivation > 0.001f)
            {
                activationWrapping = true;
                activationResetPending = false;
            }
            targetActivation = nextActivation;
            RefreshChargePipVisuals();
        }

        public void ResetForPool(RectTransform poolRoot)
        {
            interactionOwner?.CancelItemDrag(this);
            interactionOwner?.HandleItemPointerExit(this);
            definition = null;
            interactionOwner = null;
            origin = ItemViewOrigin.None;
            sourceId = 0;
            dragPointerId = null;
            isDragging = false;
            trayMergeHighlighted = false;
            unlinkedWarning = false;
            unlinkedPulseClock = 0f;
            invalidShakeRemaining = 0f;
            presentationLocked = false;
            hasTarget = false;
            positionSettled = false;
            lastCooldownFill = -1f;
            lastActivationFill = -1f;
            displayedActivation = 0f;
            targetActivation = 0f;
            currentChargeValue = 0f;
            requiredChargeValue = 0f;
            activationWrapping = false;
            activationResetPending = false;
            feedbackRemaining = 0f;
            HideMergeSparkles();
            if (chargePipRoot != null)
                chargePipRoot.gameObject.SetActive(false);
            if (unlinkedBadge != null)
                unlinkedBadge.gameObject.SetActive(false);
            if (rectTransform == null)
                rectTransform = transform as RectTransform;
            if (rectTransform != null)
                rectTransform.localScale = Vector3.one;
            if (rectTransform != null && poolRoot != null)
                rectTransform.SetParent(poolRoot, false);
            gameObject.SetActive(false);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (dragPointerId.HasValue || interactionOwner == null || presentationLocked ||
                origin == ItemViewOrigin.None || !interactionOwner.BeginItemDrag(this))
                return;
            dragPointerId = eventData.pointerId;
            isDragging = true;
            invalidShakeRemaining = 0f;
            if (rectTransform != null)
            {
                rectTransform.SetAsLastSibling();
                rectTransform.localScale = Vector3.one * (layoutScale * DragLiftScale);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragPointerId != eventData.pointerId || rectTransform == null)
                return;
            RectTransform dragPlane = rectTransform.parent as RectTransform;
            if (dragPlane != null && RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    dragPlane,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector3 worldPoint))
                rectTransform.position = worldPoint;
            interactionOwner?.PreviewItemDrag(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragPointerId != eventData.pointerId)
                return;
            dragPointerId = null;
            isDragging = false;
            positionSettled = false;
            if (rectTransform != null && feedbackRemaining <= 0f)
                rectTransform.localScale = Vector3.one * layoutScale;
            interactionOwner?.EndItemDrag(this, eventData);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!dragPointerId.HasValue && !presentationLocked && origin != ItemViewOrigin.None)
                interactionOwner?.HandleItemPointerEnter(this, eventData);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            interactionOwner?.HandleItemPointerExit(this);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.dragging)
                return;
            if (!dragPointerId.HasValue && !presentationLocked && origin != ItemViewOrigin.None)
                interactionOwner?.HandleItemPointerClick(this);
        }

        internal void CancelDrag()
        {
            dragPointerId = null;
            isDragging = false;
            invalidShakeRemaining = 0f;
            if (rectTransform != null)
            {
                rectTransform.localScale = Vector3.one * layoutScale;
                if (hasTarget)
                {
                    rectTransform.anchoredPosition = targetPosition;
                    positionSettled = true;
                }
            }
        }

        void OnDisable()
        {
            interactionOwner?.CancelItemDrag(this);
            interactionOwner?.HandleItemPointerExit(this);
        }

        static void GetBounds(IReadOnlyList<Vector2Int> cells, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = minY = int.MaxValue;
            maxX = maxY = int.MinValue;
            if (cells != null)
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    minX = Mathf.Min(minX, cells[i].x);
                    minY = Mathf.Min(minY, cells[i].y);
                    maxX = Mathf.Max(maxX, cells[i].x);
                    maxY = Mathf.Max(maxY, cells[i].y);
                }
            }
            if (cells == null || cells.Count == 0)
                minX = minY = maxX = maxY = 0;
        }

        static Color TypeColor(ItemType type)
        {
            switch (type)
            {
                case ItemType.Fish: return new Color32(0x46, 0xCA, 0xFF, 255);
                case ItemType.Cat: return new Color32(0xFF, 0xF2, 0x7C, 255);
                default: return new Color32(255, 255, 255, 0);
            }
        }

        static Sprite LoadSprite(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;
            string key = BBadsResource.Key(resourcePath);
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;
            Sprite sprite = key == BBadsArtQuality.BagSlotKey || key == BBadsArtQuality.GangsterIconKey
                ? BBadsArtQuality.LoadSprite(key)
                : Resources.Load<Sprite>(key);
            if (sprite == null)
            {
                Sprite[] sprites = Resources.LoadAll<Sprite>(key);
                sprite = sprites != null && sprites.Length > 0 ? sprites[0] : null;
            }
            if (sprite != null)
                SpriteCache[key] = sprite;
            return sprite;
        }
    }
}
