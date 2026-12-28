using System;
using System.Globalization;
using System.Text;
using BBads.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BBads.Backpack
{
    [DisallowMultipleComponent]
    public sealed class CardDragInfoView : MonoBehaviour
    {
        [Serializable]
        sealed class StatSlot
        {
            public GameObject root;
            public Image icon;
            public TMP_Text valueText;
        }

        [Header("Scene References")]
        [SerializeField] TMP_Text titleText;
        [SerializeField] StatSlot[] statSlots = new StatSlot[0];
        [SerializeField] Sprite attackIcon;
        [SerializeField] Sprite fishIcon;
        [SerializeField] Sprite healthIcon;
        [SerializeField] Sprite cooldownIcon;

        [Header("Designer Layout")]
        [SerializeField, Min(1f)] float panelHeight = 130f;
        [SerializeField, Min(1f)] float titleWidth = 290f;
        [SerializeField, Min(1f)] float statWidth = 150f;
        [SerializeField, Min(0f)] float horizontalPadding = 20f;

        UnitCatalog unitCatalog;
        ItemCatalog itemCatalog;
        TextMeshProUGUI dropHintText;
        TextMeshProUGUI detailText;
        ItemDefinition shownItem;
        ItemDefinition mergeTargetItem;
        float shownChargeRate = 1f;
        string shownHazardLabel = string.Empty;

        internal string DropHint => dropHintText != null && gameObject.activeInHierarchy
            ? dropHintText.text
            : string.Empty;

        internal string DetailSummary => detailText != null && gameObject.activeInHierarchy
            ? detailText.text
            : string.Empty;

        public void Configure(UnitCatalog value)
        {
            unitCatalog = value;
        }

        internal void Configure(UnitCatalog valueUnits, ItemCatalog valueItems)
        {
            unitCatalog = valueUnits;
            itemCatalog = valueItems;
        }

        public void Show(ItemDefinition item) => Show(item, 1f, null);

        internal void Show(ItemDefinition item, float chargeRate, string hazardLabel = null)
        {
            if (item == null || item.type == ItemType.None)
            {
                Hide();
                return;
            }

            shownItem = item;
            mergeTargetItem = null;
            shownChargeRate = chargeRate > 0f ? chargeRate : 1f;
            shownHazardLabel = hazardLabel ?? string.Empty;

            ResetSlots();
            UnitDefinition unit = ResolveUnit(item);
            int statCount = 0;
            switch (item.type)
            {
                case ItemType.Cat:
                    SetStat(statCount++, fishIcon, $"x{FormatNumber(item.fishCost)}");
                    SetStat(statCount++, attackIcon, FormatUnitValue(unit, true));
                    SetStat(statCount++, healthIcon, FormatUnitValue(unit, false));
                    break;
                case ItemType.Fish:
                    SetStat(statCount++, cooldownIcon, FormatFishCycle(item, shownChargeRate));
                    if (statSlots != null && statSlots.Length > 1)
                        SetStat(statCount++, fishIcon, $"+{FormatNumber(item.activationAmount)}");
                    break;
                case ItemType.Weapon:
                    SetStat(statCount++, attackIcon, FormatUnitValue(unit, true));
                    SetStat(statCount++, cooldownIcon, $"{item.cooldown.ToString("0.0", CultureInfo.InvariantCulture)}s");
                    SetStat(statCount++, healthIcon, FormatUnitValue(unit, false));
                    break;
                case ItemType.Character:
                    SetStat(statCount++, healthIcon, FormatUnitValue(unit, false));
                    break;
            }

            if (statCount == 0 && item.type != ItemType.Slot)
            {
                Hide();
                return;
            }

            if (titleText != null)
            {
                titleText.richText = true;
                titleText.text = item.type == ItemType.Slot ? "EXPAND BACKPACK" : BuildTitle(item);
            }

            string detail = BuildDetailLine(item, null, shownChargeRate, shownHazardLabel);
            bool hasDetail = !string.IsNullOrEmpty(detail);
            ApplyLayout(statCount, hasDetail);
            SetDetailText(detail);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        internal void RefreshFishCycle(ItemDefinition item, float chargeRate, string hazardLabel = null)
        {
            if (item == null)
                return;
            shownChargeRate = chargeRate > 0f ? chargeRate : 1f;
            if (hazardLabel != null)
                shownHazardLabel = hazardLabel;
            if (item.type == ItemType.Fish)
                SetStat(0, cooldownIcon, FormatFishCycle(item, shownChargeRate));
            SetDetailText(BuildDetailLine(item, mergeTargetItem, shownChargeRate, shownHazardLabel));
        }

        internal void SetMergePreview(ItemDefinition currentItem, ItemDefinition upgradedItem)
        {
            if (!gameObject.activeSelf)
                return;
            if (currentItem == null)
                currentItem = shownItem;
            mergeTargetItem = upgradedItem;
            string detail = BuildDetailLine(currentItem, mergeTargetItem, shownChargeRate, shownHazardLabel);
            SetDetailText(detail);
        }

        internal void ClearMergePreview()
        {
            if (mergeTargetItem == null)
                return;
            mergeTargetItem = null;
            if (gameObject.activeSelf && shownItem != null)
                SetDetailText(BuildDetailLine(shownItem, null, shownChargeRate, shownHazardLabel));
        }

        internal void SetDropHint(string hint, Color color)
        {
            if (!gameObject.activeSelf || titleText == null)
                return;

            if (dropHintText == null)
            {
                dropHintText = new GameObject("DropHint", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                dropHintText.rectTransform.SetParent(transform, false);
                dropHintText.rectTransform.anchorMin = Vector2.zero;
                dropHintText.rectTransform.anchorMax = Vector2.right;
                dropHintText.rectTransform.offsetMin = new Vector2(horizontalPadding, 10f);
                dropHintText.rectTransform.offsetMax = new Vector2(-horizontalPadding, 36f);
                dropHintText.font = titleText.font;
                dropHintText.alignment = TextAlignmentOptions.Center;
                dropHintText.enableAutoSizing = true;
                dropHintText.fontSizeMin = 15f;
                dropHintText.fontSizeMax = 21f;
                dropHintText.enableWordWrapping = false;
                dropHintText.raycastTarget = false;
            }

            dropHintText.text = hint;
            dropHintText.color = color;
        }

        public void Hide()
        {
            shownItem = null;
            mergeTargetItem = null;
            gameObject.SetActive(false);
        }

        void SetDetailText(string value)
        {
            if (titleText == null)
                return;
            if (string.IsNullOrEmpty(value))
            {
                if (detailText != null)
                    detailText.gameObject.SetActive(false);
                return;
            }

            if (detailText == null)
            {
                detailText = new GameObject("DetailSummary", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                detailText.rectTransform.SetParent(transform, false);
                detailText.rectTransform.anchorMin = Vector2.zero;
                detailText.rectTransform.anchorMax = Vector2.right;
                detailText.rectTransform.offsetMin = new Vector2(horizontalPadding, 38f);
                detailText.rectTransform.offsetMax = new Vector2(-horizontalPadding, 64f);
                detailText.font = titleText.font;
                detailText.alignment = TextAlignmentOptions.Center;
                detailText.enableAutoSizing = true;
                detailText.fontSizeMin = 13f;
                detailText.fontSizeMax = 18f;
                detailText.richText = true;
                detailText.enableWordWrapping = false;
                detailText.raycastTarget = false;
            }

            detailText.text = value;
            detailText.color = new Color32(0xD8, 0xE6, 0xF8, 255);
            detailText.gameObject.SetActive(true);
        }

        string BuildDetailLine(ItemDefinition item, ItemDefinition upgradedOverride, float chargeRate, string hazardLabel)
        {
            if (item == null)
                return string.Empty;

            ItemDefinition nextItem = upgradedOverride;
            if (nextItem == null && itemCatalog != null && !string.IsNullOrWhiteSpace(item.nextItemId))
                itemCatalog.TryGet(item.nextItemId, out nextItem);

            if (upgradedOverride != null)
                return BuildMergeDeltaLine(item, upgradedOverride, chargeRate);

            switch (item.type)
            {
                case ItemType.Cat:
                {
                    UnitDefinition unit = ResolveUnit(item);
                    if (unit == null)
                        return string.Empty;
                    float dps = unit.attack / Mathf.Max(0.01f, unit.attackInterval);
                    string rangeTag = unit.isMelee
                        ? "Melee"
                        : FormattableString.Invariant($"Range {unit.attackRange:0.0}");
                    string aoeTag = unit.aoeRange > 0f
                        ? FormattableString.Invariant($" · AoE {unit.aoeRange:0.1}")
                        : string.Empty;
                    string nextTag = nextItem != null
                        ? $" · <color=#FFD966>Next Lv.{nextItem.mergeLevel}</color>"
                        : " · <color=#FFD966>MAX</color>";
                    return FormattableString.Invariant($"DPS {dps:0.1} · {rangeTag}{aoeTag}{nextTag}");
                }
                case ItemType.Fish:
                {
                    float safeRate = chargeRate > 0f ? chargeRate : 1f;
                    float baseCycle = Mathf.Max(0f, item.cooldown);
                    float effCycle = baseCycle / safeRate;
                    string chargeTag = FormattableString.Invariant($"+{FormatNumber(item.activationAmount)} charge/cycle");
                    if (!Mathf.Approximately(safeRate, 1f) && baseCycle > 0f)
                    {
                        float pctDelta = safeRate - 1f;
                        string colorHex = pctDelta < 0f ? "#66D9FF" : "#7DFF8A";
                        string reason = !string.IsNullOrWhiteSpace(hazardLabel)
                            ? " " + hazardLabel
                            : (pctDelta < 0f ? " Slowed" : " Boosted");
                        return FormattableString.Invariant(
                            $"{chargeTag} · <color={colorHex}>{baseCycle:0.00}s -> {effCycle:0.00}s ({pctDelta:+0%;-0%}{reason})</color>");
                    }
                    if (nextItem != null)
                    {
                        return FormattableString.Invariant(
                            $"{chargeTag} · <color=#FFD966>Next: +{FormatNumber(nextItem.activationAmount)} / {nextItem.cooldown:0.00}s</color>");
                    }
                    return chargeTag;
                }
                case ItemType.Slot:
                    return "Unlock adjacent locked backpack cells";
                default:
                    return string.Empty;
            }
        }

        string BuildMergeDeltaLine(ItemDefinition current, ItemDefinition upgraded, float chargeRate)
        {
            if (current == null || upgraded == null)
                return string.Empty;

            if (current.type == ItemType.Cat)
            {
                UnitDefinition curUnit = ResolveUnit(current);
                UnitDefinition nextUnit = ResolveUnit(upgraded);
                if (curUnit != null && nextUnit != null)
                {
                    float atkDelta = nextUnit.attack - curUnit.attack;
                    float hpDelta = nextUnit.maxHealth - curUnit.maxHealth;
                    float curDps = curUnit.attack / Mathf.Max(0.01f, curUnit.attackInterval);
                    float nextDps = nextUnit.attack / Mathf.Max(0.01f, nextUnit.attackInterval);
                    return FormattableString.Invariant(
                        $"<color=#FFD966>LV.{current.mergeLevel}->{upgraded.mergeLevel}</color> · ATK {FormatNumber(curUnit.attack)}-><color=#7DFF8A>{FormatNumber(nextUnit.attack)} (+{FormatNumber(atkDelta)})</color> · HP +{FormatNumber(hpDelta)} · DPS {curDps:0.1}->{nextDps:0.1}");
                }
            }
            else if (current.type == ItemType.Fish)
            {
                float safeRate = chargeRate > 0f ? chargeRate : 1f;
                float curCycle = current.cooldown / safeRate;
                float nextCycle = upgraded.cooldown / safeRate;
                return FormattableString.Invariant(
                    $"<color=#FFD966>LV.{current.mergeLevel}->{upgraded.mergeLevel}</color> · Charge +{FormatNumber(current.activationAmount)}-><color=#7DFF8A>+{FormatNumber(upgraded.activationAmount)}</color> · Cycle {curCycle:0.00}s->{nextCycle:0.00}s");
            }

            return FormattableString.Invariant(
                $"<color=#FFD966>Evolve Lv.{current.mergeLevel} -> Lv.{upgraded.mergeLevel}</color>");
        }

        UnitDefinition ResolveUnit(ItemDefinition item)
        {
            if (item == null || unitCatalog == null || string.IsNullOrWhiteSpace(item.summonUnitId))
                return null;
            return unitCatalog.TryGet(item.summonUnitId, out UnitDefinition unit) ? unit : null;
        }

        void ResetSlots()
        {
            if (statSlots == null)
                return;
            foreach (StatSlot slot in statSlots)
                if (slot?.root != null)
                    slot.root.SetActive(false);
        }

        void SetStat(int index, Sprite icon, string value)
        {
            if (statSlots == null || index < 0 || index >= statSlots.Length || statSlots[index] == null)
                return;
            StatSlot slot = statSlots[index];
            if (slot.root != null)
                slot.root.SetActive(true);
            if (slot.icon != null)
            {
                slot.icon.sprite = icon;
                slot.icon.enabled = icon != null;
                slot.icon.preserveAspect = true;
            }
            if (slot.valueText != null)
                slot.valueText.text = value;
        }

        void ApplyLayout(int statCount, bool hasDetail)
        {
            RectTransform panel = transform as RectTransform;
            if (panel == null)
                return;
            float effectiveHeight = hasDetail ? panelHeight + 28f : panelHeight;
            float width = horizontalPadding * 2f + Mathf.Max(460f, titleWidth + statWidth * statCount);
            panel.sizeDelta = new Vector2(width, effectiveHeight);
            float topOffset = hasDetail ? 26f : 13f;

            if (titleText != null)
            {
                RectTransform titleRect = titleText.rectTransform;
                titleRect.sizeDelta = new Vector2(statCount == 0 ? width - horizontalPadding * 2f : titleWidth,
                    panelHeight - 46f);
                titleRect.anchoredPosition = new Vector2(
                    statCount == 0 ? 0f : -width * 0.5f + horizontalPadding + titleWidth * 0.5f,
                    topOffset);
            }

            for (int i = 0; i < statCount && i < statSlots.Length; i++)
            {
                if (statSlots[i]?.root == null)
                    continue;
                RectTransform slotRect = statSlots[i].root.transform as RectTransform;
                if (slotRect == null)
                    continue;
                slotRect.sizeDelta = new Vector2(statWidth, panelHeight - 46f);
                slotRect.anchoredPosition = new Vector2(
                    -width * 0.5f + horizontalPadding + titleWidth + statWidth * (i + 0.5f),
                    topOffset);
            }
        }

        static string BuildTitle(ItemDefinition item)
        {
            string source = !string.IsNullOrWhiteSpace(item.mergeGroup)
                ? SplitPascalCase(item.mergeGroup)
                : StripLevelSuffix(item.displayName);
            if (string.IsNullOrWhiteSpace(source))
                source = item.id;
            string suffix = item.type == ItemType.Fish
                ? $"x{Mathf.Max(1, item.mergeLevel)}"
                : $"LV.{Mathf.Max(1, item.mergeLevel)}";
            return $"{source.ToUpperInvariant()} <color=#25FF20>{suffix}</color>";
        }

        static string SplitPascalCase(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            StringBuilder result = new StringBuilder(value.Length + 4);
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                if (i > 0 && char.IsUpper(current) && !char.IsWhiteSpace(value[i - 1]))
                    result.Append(' ');
                result.Append(current);
            }
            return result.ToString();
        }

        static string StripLevelSuffix(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            int levelIndex = value.LastIndexOf(" Lv.", StringComparison.OrdinalIgnoreCase);
            return levelIndex >= 0 ? value.Substring(0, levelIndex) : value;
        }

        static string FormatUnitValue(UnitDefinition unit, bool attack)
        {
            if (unit == null)
                return "--";
            return FormatNumber(attack ? unit.attack : unit.maxHealth);
        }

        static string FormatFishCycle(ItemDefinition item, float chargeRate) =>
            (item.cooldown / Mathf.Max(0.01f, chargeRate)).ToString("0.00", CultureInfo.InvariantCulture) + "s";

        static string FormatNumber(float value)
        {
            if (Mathf.Approximately(value, Mathf.Round(value)))
                return Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
