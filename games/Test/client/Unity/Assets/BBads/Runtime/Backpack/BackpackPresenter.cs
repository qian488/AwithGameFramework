using System;
using System.Collections.Generic;
using AwithGameFrame.Gameplay.Input;
using BBads.Audio;
using BBads.Data;
using BBads.Quality;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BBads.Backpack
{
    [DisallowMultipleComponent]
    public sealed class BackpackPresenter : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] BackpackController controller;
        [SerializeField] RectTransform gridRoot;
        [SerializeField] RectTransform gridItemRoot;
        [SerializeField] RectTransform trayRoot;
        [SerializeField] RectTransform itemPoolRoot;
        [SerializeField] CardDragInfoView dragInfoView;
        [SerializeField] Image[] gridCells = new Image[0];
        [SerializeField] Sprite gridCellSprite;
        [SerializeField] ItemView[] itemPool = new ItemView[0];

        [Header("Designer Layout")]
        [SerializeField, Min(16f)] float cellSize = 82f;
        [SerializeField, Min(0f)] float cellGap = 6f;
        [SerializeField, Min(0f)] float traySpacing = 12f;
        [SerializeField, Min(0.1f)] float autoFlightDuration = 0.45f;
        [SerializeField] Color validTargetColor = new Color32(0x63, 0xE6, 0x78, 255);

        readonly Dictionary<int, ItemView> gridItemViews = new Dictionary<int, ItemView>();
        readonly Dictionary<int, ItemView> trayItemViews = new Dictionary<int, ItemView>();
        readonly List<int> removeIds = new List<int>();
        readonly List<ItemView> dynamicPool = new List<ItemView>();
        readonly HashSet<Vector2Int> highlightedCells = new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> dropCells = new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> chargeCells = new HashSet<Vector2Int>();
        readonly List<(Vector2 From, Vector2 To)> previewLinkSegments = new List<(Vector2, Vector2)>();
        readonly Dictionary<Vector2Int, Image> dropMarkers = new Dictionary<Vector2Int, Image>();
        readonly Dictionary<Vector2Int, Image> slotUnlockHints = new Dictionary<Vector2Int, Image>();
        readonly List<ChargeLinkVisual> chargeLinkPool = new List<ChargeLinkVisual>();
        readonly List<ChargePulseOrb> chargePulseOrbs = new List<ChargePulseOrb>();
        const string DefaultGridCellSpriteResourcePath = "BBads/Items/Bag_Slot";
        static readonly Color BlockedDropColor = new Color32(0xFF, 0x78, 0x71, 255);
        static readonly Color MergeDropColor = new Color32(0xFF, 0xCE, 0x67, 255);
        static readonly Color ChargeLinkColor = new Color32(0x53, 0xDE, 0xFF, 255);
        static readonly Color SlotUnlockOutlineColor = new Color32(0x7C, 0xF5, 0xA2, 165);
        static readonly Color PulseOrbColor = new Color32(0x7C, 0xF3, 0xFF, 255);
        static readonly Color SummonOrbColor = new Color32(0xFF, 0xEA, 0x6A, 255);
        static readonly Dictionary<string, Sprite> GhostSpriteCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static Sprite cachedOutlineSprite;
        static Sprite cachedOrbSprite;

        Color[] gridCellBaseColors;
        ItemView itemPoolTemplate;
        RectTransform slotUnlockOutlineLayer;
        RectTransform dropPreviewLayer;
        RectTransform dropGhostLayer;
        RectTransform chargeLinkLayer;
        RectTransform dropGhostRoot;
        Image dropGhostFrame;
        Image dropGhostIcon;
        AutoPlacementAnimation autoPlacement;
        UnitCatalog unitCatalog;
        ItemView draggedView;
        ItemView hoveredView;
        ItemView inspectedView;
        PointerEventData lastEndedDragEvent;
        ItemView highlightedTrayTarget;
        Vector2? dragPosition;
        Camera dragCamera;
        float displayedChargeRate;
        string displayedHazardName = string.Empty;
        float slotOutlinePulseClock;
        BackpackDragInput dragInput;
        bool applicationFocused = true;
        bool bound;
        bool gridStructureDirty = true;
        bool trayDirty = true;
        float lastTrayWidth = float.NaN;

        sealed class ChargeLinkVisual
        {
            public Image Line;
            public Image Node;
        }

        sealed class ChargePulseOrb
        {
            public Image Image;
            public Vector2 From;
            public Vector2 To;
            public float Elapsed;
            public float Duration;
            public bool Summoned;
            public bool Active;
        }

        internal InputService DragInputService => dragInput?.Service;

        readonly struct GridDrop
        {
            public GridDrop(ItemDefinition definition, Vector2Int anchor, BackpackPlacementKind? kind, int targetId = 0)
            {
                Definition = definition;
                Anchor = anchor;
                Kind = kind;
                TargetId = targetId;
            }

            public ItemDefinition Definition { get; }
            public Vector2Int Anchor { get; }
            public BackpackPlacementKind? Kind { get; }
            public int TargetId { get; }
        }

        sealed class AutoPlacementAnimation
        {
            public BackpackPlacementRequest Request;
            public ItemView View;
            public Vector3 StartWorld;
            public Vector3 TargetWorld;
            public float Elapsed;
        }

        public void Configure(BackpackController value)
        {
            CancelActiveDrag();
            Unbind();
            controller = value;
            ResetPoolForRuntime();
            Bind();
            SyncAll();
        }

        public void SetUnitCatalog(UnitCatalog value)
        {
            unitCatalog = value;
            ResolveDragInfoView();
            dragInfoView?.Configure(unitCatalog, controller?.ItemCatalog);
        }

        void Awake()
        {
            ResolveDragInfoView();
            if (validTargetColor.a <= 0f)
                validTargetColor = new Color32(0x63, 0xE6, 0x78, 255);
            for (int i = 0; i < itemPool.Length; i++)
            {
                if (itemPool[i] != null)
                {
                    itemPoolTemplate = itemPool[i];
                    break;
                }
            }
            ResolveGridCellSprite();
            ApplyGridCellSprites();
            CacheGridCellColors();
            ResetPoolForRuntime();
        }

        void OnEnable()
        {
            Bind();
            SyncAll();
        }

        void OnDisable()
        {
            CancelActiveDrag();
            ClearInspection();
            ClearChargePulseOrbs();
            if (autoPlacement != null && controller != null && autoPlacement.Request != null)
                controller.CancelAutoPlacement(autoPlacement.Request.TrayId);
            if (autoPlacement != null && autoPlacement.View != null)
                autoPlacement.View.SetPresentationLocked(false);
            autoPlacement = null;
            highlightedCells.Clear();
            Unbind();
        }

        void OnDestroy()
        {
            for (int i = 0; i < dynamicPool.Count; i++)
                if (dynamicPool[i] != null)
                    Destroy(dynamicPool[i].gameObject);
            dynamicPool.Clear();
        }

        void OnApplicationFocus(bool focused)
        {
            applicationFocused = focused;
            if (!focused)
                CancelActiveDrag();
        }

        void OnValidate()
        {
            ResolveGridCellSprite();
            ApplyGridCellSprites();
            ApplyLayoutPreview();
        }

        void Update()
        {
            lastEndedDragEvent = null;
            if (controller == null)
                return;
            CheckActiveDrag();
            ItemView activeInfoView = draggedView != null ? draggedView : (inspectedView != null ? inspectedView : hoveredView);
            if (activeInfoView != null &&
                (displayedChargeRate != controller.ChargeRate ||
                 !string.Equals(displayedHazardName, controller.ActiveChargeHazardName, StringComparison.Ordinal)))
            {
                displayedChargeRate = controller.ChargeRate;
                displayedHazardName = controller.ActiveChargeHazardName ?? string.Empty;
                dragInfoView?.RefreshFishCycle(activeInfoView.Definition, displayedChargeRate, displayedHazardName);
            }
            if (draggedView != null && draggedView.Definition != null && draggedView.Definition.type == ItemType.Slot)
                TickSlotUnlockHintPulse(Time.unscaledDeltaTime);

            if (gridStructureDirty || controller.Model.ItemsMap.Count != gridItemViews.Count)
                SyncGridItems();

            if (trayDirty || (trayRoot != null && !Mathf.Approximately(trayRoot.rect.width, lastTrayWidth)))
                SyncTray();

            float delta = controller.Clock != null ? controller.Clock.Delta : Time.deltaTime;
            if (delta <= 0f)
                return;

            SyncGridItemProgress();
            foreach (ItemView view in gridItemViews.Values)
                if (view != null)
                    view.TickVisual(delta);
            foreach (ItemView view in trayItemViews.Values)
                if (view != null)
                    view.TickVisual(delta);
            TickChargePulseOrbs(delta);
            TickAutoPlacement(delta);
        }

        public void ApplyLayoutPreview()
        {
            float pitch = cellSize + cellGap;
            if (gridRoot != null)
                gridRoot.sizeDelta = new Vector2(7f * cellSize + 6f * cellGap, 6f * cellSize + 5f * cellGap);
            for (int i = 0; i < gridCells.Length; i++)
            {
                Image image = gridCells[i];
                if (image == null)
                    continue;
                ApplyGridCellSprite(image);
                RectTransform rect = image.rectTransform;
                rect.sizeDelta = Vector2.one * cellSize;
                int x = i % 7;
                int y = i / 7;
                rect.anchoredPosition = new Vector2((x - 3f) * pitch, (y - 2.5f) * pitch);
            }
        }

        void Bind()
        {
            if (bound || !isActiveAndEnabled || controller == null)
                return;
            dragInput = new BackpackDragInput();
            controller.GridChanged += HandleGridChanged;
            controller.GridLayoutChanged += HandleGridLayoutChanged;
            controller.TrayChanged += HandleTrayChanged;
            controller.RuntimeReset += HandleRuntimeReset;
            controller.AutoPlacementRequested += HandleAutoPlacementRequested;
            controller.PlacementCompleted += HandlePlacementCompleted;
            controller.FishCycleCompleted += HandleFishCycleCompleted;
            controller.CatChargeChanged += HandleCatChargeChanged;
            controller.FishChargedCat += HandleFishChargedCat;
            if (controller.Clock != null)
                controller.Clock.PlaybackChanged += HandlePlaybackChanged;
            bound = true;
        }

        void Unbind()
        {
            if (!bound)
                return;
            bound = false;
            dragInput.Dispose();
            dragInput = null;
            if (controller == null)
                return;
            controller.GridChanged -= HandleGridChanged;
            controller.GridLayoutChanged -= HandleGridLayoutChanged;
            controller.TrayChanged -= HandleTrayChanged;
            controller.RuntimeReset -= HandleRuntimeReset;
            controller.AutoPlacementRequested -= HandleAutoPlacementRequested;
            controller.PlacementCompleted -= HandlePlacementCompleted;
            controller.FishCycleCompleted -= HandleFishCycleCompleted;
            controller.CatChargeChanged -= HandleCatChargeChanged;
            controller.FishChargedCat -= HandleFishChargedCat;
            if (controller.Clock != null)
                controller.Clock.PlaybackChanged -= HandlePlaybackChanged;
        }

        void HandlePlaybackChanged(bool paused)
        {
            if (paused)
            {
                CheckActiveDrag();
                ClearInspection();
            }
        }

        void CheckActiveDrag()
        {
            if (draggedView != null && !AllowsDragInput())
                CancelActiveDrag();
        }

        void HandleGridChanged(BackpackItemInstance _)
        {
            gridStructureDirty = true;
            SyncGridItems();
            RefreshDropPreview();
        }

        void HandleGridLayoutChanged()
        {
            gridStructureDirty = true;
            SyncGridCells();
            RefreshDropPreview();
        }
        void HandleTrayChanged()
        {
            trayDirty = true;
            SyncTray();
        }

        void HandleRuntimeReset()
        {
            CancelActiveDrag();
            ClearInspection();
            ResetPoolForRuntime();
        }

        void HandleAutoPlacementRequested(BackpackPlacementRequest request)
        {
            if (request == null)
                return;
            if (controller == null || gridRoot == null)
            {
                controller?.CancelAutoPlacement(request.TrayId);
                return;
            }
            if (autoPlacement != null)
            {
                controller.CancelAutoPlacement(request.TrayId);
                return;
            }

            SyncTray();
            if (!trayItemViews.TryGetValue(request.TrayId, out ItemView view) || view == null)
            {
                controller.CancelAutoPlacement(request.TrayId);
                Debug.LogWarning($"No pooled ItemView is available for auto placement '{request.Definition?.id}'.", this);
                return;
            }

            view.SetPresentationLocked(true);
            Vector2 targetLocal = DefinitionToLocal(request.Definition, request.TargetAnchor, controller.Model);
            autoPlacement = new AutoPlacementAnimation
            {
                Request = request,
                View = view,
                StartWorld = view.RectTransform.position,
                TargetWorld = gridRoot.TransformPoint(targetLocal),
                Elapsed = 0f
            };
            SetTargetHighlight(request.Definition, request.TargetAnchor);
        }

        void HandlePlacementCompleted(BackpackPlacementResult result)
        {
            if (result == null)
                return;

            BBadsBattleAudio audio = BBadsBattleAudio.FindForScene(gameObject.scene);
            if (result.Kind == BackpackPlacementKind.Merge || result.Kind == BackpackPlacementKind.TrayMerge)
                audio?.PlayMerge();
            else
                audio?.PlaySnap();

            if (result.TrayItem != null)
            {
                SyncTray();
                if (!trayItemViews.TryGetValue(result.TrayItem.TrayId, out ItemView trayView) || trayView == null)
                    return;
                if (result.Kind == BackpackPlacementKind.TrayMerge)
                    trayView.PlayMergeFeedback(result.TrayItem.Definition != null
                        ? result.TrayItem.Definition.mergeLevel
                        : 2);
                else
                    trayView.PlayPlacementFeedback();
                return;
            }

            if (result.Item == null)
                return;
            SyncGridItems();
            if (!gridItemViews.TryGetValue(result.Item.InstanceId, out ItemView view) || view == null)
                return;
            if (result.Kind == BackpackPlacementKind.Merge)
                view.PlayMergeFeedback(result.Item.Definition != null ? result.Item.Definition.mergeLevel : 2);
            else
                view.PlayPlacementFeedback();
        }

        void HandleFishCycleCompleted(BackpackItemInstance item)
        {
            if (item != null && gridItemViews.TryGetValue(item.InstanceId, out ItemView view) && view != null)
                view.PlayFishCycleFeedback();
        }

        void HandleCatChargeChanged(BackpackItemInstance item, bool summoned)
        {
            if (item != null && gridItemViews.TryGetValue(item.InstanceId, out ItemView view) && view != null)
                view.PlayCatChargeFeedback(summoned);
        }

        void HandleFishChargedCat(BackpackItemInstance fish, BackpackItemInstance cat, float amount, bool summoned)
        {
            if (fish == null || cat == null || controller == null)
                return;

            BBadsBattleAudio audio = BBadsBattleAudio.FindForScene(gameObject.scene);
            audio?.PlayFishCharge();
            if (summoned)
                audio?.PlaySummon();

            BackpackGridModel model = controller.Model;
            Vector2 fromLocal = ItemToLocal(fish, model);
            Vector2 toLocal = ItemToLocal(cat, model);
            SpawnChargePulseOrb(fromLocal, toLocal, summoned);
        }

        void SyncAll()
        {
            if (controller == null)
                return;
            gridStructureDirty = true;
            trayDirty = true;
            SyncGridCells();
            SyncGridItems();
            SyncTray();
        }

        void SyncGridCells()
        {
            if (controller == null)
                return;
            BackpackGridModel model = controller.Model;
            for (int i = 0; i < gridCells.Length; i++)
            {
                Image image = gridCells[i];
                if (image == null)
                    continue;
                ApplyGridCellSprite(image);
                Vector2Int cell = new Vector2Int(i % model.Columns, i / model.Columns);
                image.gameObject.SetActive(model.IsCellUnlocked(cell));
                image.color = highlightedCells.Contains(cell)
                    ? validTargetColor
                    : GetGridCellBaseColor(i, image);
            }
        }

        Sprite ResolveGridCellSprite()
        {
            if (gridCellSprite != null)
                return gridCellSprite;
            gridCellSprite = Resources.Load<Sprite>(DefaultGridCellSpriteResourcePath);
            if (gridCellSprite != null)
                return gridCellSprite;
            Sprite[] sprites = Resources.LoadAll<Sprite>(DefaultGridCellSpriteResourcePath);
            gridCellSprite = sprites != null && sprites.Length > 0 ? sprites[0] : null;
            return gridCellSprite;
        }

        void ApplyGridCellSprites()
        {
            for (int i = 0; i < gridCells.Length; i++)
                ApplyGridCellSprite(gridCells[i]);
        }

        void ApplyGridCellSprite(Image image)
        {
            if (image == null)
                return;
            Sprite sprite = ResolveGridCellSprite();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.enabled = sprite != null;
        }

        void SyncGridItems()
        {
            if (controller == null || gridItemRoot == null)
                return;
            BackpackGridModel model = controller.Model;
            Dictionary<int, BackpackItemInstance> itemsMap = model.ItemsMap;
            bool structureChanged = gridStructureDirty;
            removeIds.Clear();
            foreach (int id in gridItemViews.Keys)
                if (!itemsMap.ContainsKey(id))
                    removeIds.Add(id);
            if (removeIds.Count > 0)
            {
                structureChanged = true;
                for (int i = 0; i < removeIds.Count; i++)
                    Release(gridItemViews, removeIds[i]);
            }

            foreach (KeyValuePair<int, BackpackItemInstance> pair in itemsMap)
            {
                BackpackItemInstance item = pair.Value;
                if (!gridItemViews.TryGetValue(pair.Key, out ItemView view) || view == null)
                {
                    view = Acquire(item.Definition, gridItemRoot);
                    if (view == null)
                        continue;
                    view.SetTargetPosition(Vector2.zero, true);
                    gridItemViews[pair.Key] = view;
                    structureChanged = true;
                }
                view.BindInteraction(this, ItemViewOrigin.Grid, pair.Key);
                view.SetTargetPosition(ItemToLocal(item, model));
                view.SetCooldown(item.CooldownRemaining, item.Definition != null ? item.Definition.cooldown : 0f);
                view.SetActivation(item.ActivationProgress, item.Definition != null ? item.Definition.fishCost : 0f);
            }

            if (structureChanged)
            {
                foreach (KeyValuePair<int, BackpackItemInstance> pair in itemsMap)
                {
                    if (!gridItemViews.TryGetValue(pair.Key, out ItemView view) || view == null)
                        continue;
                    BackpackItemInstance item = pair.Value;
                    bool unlinkedCat = item.Definition != null && item.Definition.type == ItemType.Cat &&
                                       !controller.HasAdjacentActiveFish(item);
                    view.SetUnlinkedWarning(unlinkedCat);
                }
                EnsureOverlayLayerOrder();
                gridStructureDirty = false;
            }
        }

        void SyncGridItemProgress()
        {
            if (controller == null || gridItemViews.Count == 0)
                return;
            Dictionary<int, BackpackItemInstance> itemsMap = controller.Model.ItemsMap;
            foreach (KeyValuePair<int, BackpackItemInstance> pair in itemsMap)
            {
                if (!gridItemViews.TryGetValue(pair.Key, out ItemView view) || view == null)
                    continue;
                BackpackItemInstance item = pair.Value;
                ItemDefinition def = item.Definition;
                if (def == null)
                    continue;
                if (def.type == ItemType.Fish)
                    view.SetCooldown(item.CooldownRemaining, def.cooldown);
                else if (def.type == ItemType.Cat)
                    view.SetActivation(item.ActivationProgress, def.fishCost);
            }
        }

        void SyncTray()
        {
            if (controller == null || trayRoot == null)
                return;
            trayDirty = false;
            float trayWidth = trayRoot.rect.width;
            lastTrayWidth = trayWidth;
            IReadOnlyList<BackpackTrayItem> items = controller.TrayItems;
            if (items.Count == 0 && trayItemViews.Count == 0)
                return;
            removeIds.Clear();
            foreach (int id in trayItemViews.Keys)
            {
                bool found = false;
                for (int i = 0; i < items.Count; i++)
                    found |= items[i] != null && items[i].TrayId == id;
                if (!found)
                    removeIds.Add(id);
            }
            for (int i = 0; i < removeIds.Count; i++)
                Release(trayItemViews, removeIds[i]);

            int validCount = 0;
            float totalWidth = 0f;
            for (int i = 0; i < items.Count; i++)
            {
                BackpackTrayItem item = items[i];
                if (item == null || item.Definition == null)
                    continue;
                totalWidth += ItemView.CalculateLayoutSize(
                    item.Definition,
                    cellSize,
                    cellGap).x;
                validCount++;
            }
            totalWidth += Mathf.Max(0, validCount - 1) * traySpacing;
            float fitScale = trayWidth > 0f && totalWidth > trayWidth ? trayWidth / totalWidth : 1f;
            float cursorX = -totalWidth * fitScale * 0.5f;
            for (int i = 0; i < items.Count; i++)
            {
                BackpackTrayItem item = items[i];
                if (item == null || item.Definition == null)
                    continue;
                float itemWidth = ItemView.CalculateLayoutSize(
                    item.Definition,
                    cellSize,
                    cellGap).x * fitScale;
                if (!trayItemViews.TryGetValue(item.TrayId, out ItemView view) || view == null)
                {
                    view = Acquire(item.Definition, trayRoot);
                    if (view == null)
                        continue;
                    view.SetTargetPosition(new Vector2(0f, -80f), true);
                    trayItemViews[item.TrayId] = view;
                }
                else if (view.Definition != item.Definition)
                {
                    view.Configure(item.Definition, cellSize, cellGap);
                }
                view.BindInteraction(this, ItemViewOrigin.Tray, item.TrayId);
                view.SetLayoutScale(fitScale);
                float cooldown = item.HasRuntimeState
                    ? item.CooldownRemaining
                    : Mathf.Max(0f, item.Definition.cooldown);
                float activation = item.HasRuntimeState ? item.ActivationProgress : 0f;
                view.SetCooldown(cooldown, item.Definition.cooldown);
                view.SetActivation(activation, item.Definition.fishCost);
                if (!item.IsAutoPlacing)
                    view.SetTargetPosition(new Vector2(cursorX + itemWidth * 0.5f, 0f));
                cursorX += itemWidth + traySpacing * fitScale;
            }
        }

        ItemView Acquire(ItemDefinition definition, RectTransform parent)
        {
            for (int i = 0; i < itemPool.Length; i++)
            {
                ItemView view = itemPool[i];
                if (view == null || view.gameObject.activeSelf)
                    continue;
                RectTransform rect = view.transform as RectTransform;
                rect.SetParent(parent, false);
                view.gameObject.SetActive(true);
                view.Configure(definition, cellSize, cellGap);
                return view;
            }
            for (int i = 0; i < dynamicPool.Count; i++)
            {
                ItemView view = dynamicPool[i];
                if (view == null || view.gameObject.activeSelf)
                    continue;
                RectTransform rect = view.transform as RectTransform;
                rect.SetParent(parent, false);
                view.gameObject.SetActive(true);
                view.Configure(definition, cellSize, cellGap);
                return view;
            }

            if (itemPoolTemplate != null)
            {
                ItemView created = Instantiate(itemPoolTemplate, itemPoolRoot != null ? itemPoolRoot : parent);
                created.name = $"ItemView_Dynamic_{dynamicPool.Count:00}";
                created.ResetForPool(itemPoolRoot);
                dynamicPool.Add(created);
                RectTransform rect = created.transform as RectTransform;
                rect.SetParent(parent, false);
                created.gameObject.SetActive(true);
                created.Configure(definition, cellSize, cellGap);
                return created;
            }

            Debug.LogWarning("Backpack ItemPool exhausted and no template is available to grow it.", this);
            return null;
        }

        public bool BeginItemDrag(ItemView view)
        {
            if (DragBlocked || autoPlacement != null || draggedView != null || view == null || view.Definition == null)
                return false;
            if (!AllowsDragInput())
            {
                dragInput.Release();
                return false;
            }

            ClearInspection();
            draggedView = view;
            ResolveDragInfoView();
            dragInfoView?.Configure(unitCatalog, controller.ItemCatalog);
            displayedChargeRate = controller.ChargeRate;
            displayedHazardName = controller.ActiveChargeHazardName ?? string.Empty;
            dragInfoView?.Show(view.Definition, displayedChargeRate, displayedHazardName);
            dragInfoView?.SetDropHint("Drag over the backpack", Color.white);
            if (view.Definition.type == ItemType.Slot)
                ShowSlotUnlockOutlines();
            BBadsBattleAudio.FindForScene(gameObject.scene)?.PlayPickup();
            return true;
        }

        internal void HandleItemPointerEnter(ItemView view, PointerEventData eventData = null)
        {
            if (eventData != null && ReferenceEquals(eventData, lastEndedDragEvent))
            {
                lastEndedDragEvent = null;
                return;
            }
            if (view == null || view.Definition == null || draggedView != null || DragBlocked)
                return;
            if (controller.Clock != null && controller.Clock.IsPaused)
                return;
            hoveredView = view;
            if (inspectedView == null)
                ShowInspection(view, pinned: false);
        }

        internal void HandleItemPointerExit(ItemView view)
        {
            if (hoveredView == view)
                hoveredView = null;
            if (draggedView != null)
                return;
            if (inspectedView != null)
            {
                if (inspectedView == view && !view.gameObject.activeInHierarchy)
                    ClearInspection();
                return;
            }
            HideInspectionVisuals();
        }

        internal void HandleItemPointerClick(ItemView view)
        {
            if (view == null || view.Definition == null || draggedView != null || DragBlocked)
                return;
            if (controller.Clock != null && controller.Clock.IsPaused)
                return;
            if (inspectedView == view)
            {
                ClearInspection();
                return;
            }
            inspectedView = view;
            ShowInspection(view, pinned: true);
        }

        void ShowInspection(ItemView view, bool pinned)
        {
            if (view == null || view.Definition == null || controller == null)
                return;
            ResolveDragInfoView();
            dragInfoView?.Configure(unitCatalog, controller.ItemCatalog);
            displayedChargeRate = controller.ChargeRate;
            displayedHazardName = controller.ActiveChargeHazardName ?? string.Empty;
            dragInfoView?.Show(view.Definition, displayedChargeRate, displayedHazardName);
            string hint = BuildInspectionHint(view, pinned);
            dragInfoView?.SetDropHint(hint, ChargeLinkColor);
            DrawInspectionChargeLinks(view);
        }

        string BuildInspectionHint(ItemView view, bool pinned)
        {
            string suffix = pinned ? " · click again to dismiss" : " · drag to place or merge";
            if (view.Origin == ItemViewOrigin.Tray)
                return "In tray" + suffix;
            if (controller.Model.TryGetItem(view.SourceId, out BackpackItemInstance instance) && instance != null)
            {
                if (instance.Definition.type == ItemType.Fish)
                {
                    int cats = CountLinkedNeighbors(instance, isFish: true);
                    return cats > 0
                        ? $"Charging {cats} {(cats == 1 ? "cat" : "cats")}" + suffix
                        : "No adjacent cats" + suffix;
                }
                if (instance.Definition.type == ItemType.Cat)
                {
                    int fish = CountLinkedNeighbors(instance, isFish: false);
                    return fish > 0
                        ? $"Charged by {fish} {(fish == 1 ? "fish" : "fish items")}" + suffix
                        : "Needs an adjacent fish" + suffix;
                }
            }
            return "Placed in backpack" + suffix;
        }

        int CountLinkedNeighbors(BackpackItemInstance instance, bool isFish)
        {
            int count = 0;
            foreach (BackpackItemInstance neighbor in controller.Model.GetAdjacentItems(instance))
            {
                ItemDefinition def = neighbor?.Definition;
                if (def == null)
                    continue;
                bool matches = isFish
                    ? def.type == ItemType.Cat
                    : def.type == ItemType.Fish && def.activationAmount > 0f && def.cooldown > 0f;
                if (matches)
                    count++;
            }
            return count;
        }

        void ClearInspection()
        {
            hoveredView = null;
            inspectedView = null;
            if (draggedView == null)
                HideInspectionVisuals();
        }

        void HideInspectionVisuals()
        {
            HideChargeLinkVisuals();
            dragInfoView?.Hide();
        }

        internal void PreviewItemDrag(ItemView view, PointerEventData eventData)
        {
            if (view != draggedView)
                return;

            dragPosition = eventData.position;
            dragCamera = eventData.pressEventCamera;
            RefreshDropPreview();
        }

        bool DragBlocked => !isActiveAndEnabled || !applicationFocused || controller == null || dragInput == null;

        bool AllowsDragInput()
        {
            dragInput.SetPaused(controller.Clock != null && controller.Clock.IsPaused);
            return dragInput.AllowsDrag();
        }

        internal void CancelItemDrag(ItemView view)
        {
            if (draggedView == view)
                CancelActiveDrag();
        }

        void CancelActiveDrag()
        {
            if (draggedView == null)
                return;
            ItemView view = draggedView;
            draggedView = null;
            hoveredView = null;
            inspectedView = null;
            dragInput?.Release();
            view.CancelDrag();
            ClearDropPreview();
        }

        public void EndItemDrag(ItemView view, PointerEventData eventData)
        {
            if (view == null || draggedView != view)
                return;
            if (DragBlocked || eventData == null || !AllowsDragInput())
            {
                CancelActiveDrag();
                return;
            }

            draggedView = null;
            hoveredView = null;
            inspectedView = null;
            lastEndedDragEvent = eventData;
            dragInput.Release();
            ClearDropPreview();

            bool success = false;
            bool attemptedInvalidGridDrop = false;
            if (IsScreenPointInTray(eventData.position, eventData.pressEventCamera))
            {
                TryGetTrayTarget(view, eventData.position, eventData.pressEventCamera, out int targetTrayId);
                if (view.Origin == ItemViewOrigin.Grid)
                {
                    if (targetTrayId != 0)
                        success = controller.TryMergeGridIntoTray(view.SourceId, targetTrayId, out _);
                    if (!success)
                        success = controller.TryReturnToTray(view.SourceId, out _);
                }
                else if (view.Origin == ItemViewOrigin.Tray && targetTrayId != 0)
                {
                    success = controller.TryMergeTray(view.SourceId, targetTrayId, out _);
                }
            }
            else if (TryResolveGridDrop(view, eventData.position, eventData.pressEventCamera, out GridDrop drop))
            {
                success = drop.Kind switch
                {
                    BackpackPlacementKind.Merge => view.Origin == ItemViewOrigin.Grid
                        ? controller.TryMerge(view.SourceId, drop.TargetId, out _)
                        : controller.TryMergeFromTray(view.SourceId, drop.TargetId, out _),
                    BackpackPlacementKind.Place when view.Origin == ItemViewOrigin.Grid =>
                        controller.TryMove(view.SourceId, drop.Anchor),
                    BackpackPlacementKind.Place or BackpackPlacementKind.UnlockSlot =>
                        controller.TryPlaceFromTray(view.SourceId, drop.Anchor),
                    _ => false
                };
                attemptedInvalidGridDrop = !success;
            }

            if (!success)
            {
                SyncAll();
                if (attemptedInvalidGridDrop)
                {
                    view.PlayInvalidDropFeedback();
                    BBadsBattleAudio.FindForScene(gameObject.scene)?.PlayInvalidDrop();
                }
            }
        }

        bool TryResolveGridDrop(ItemView view, Vector2 position, Camera camera, out GridDrop drop)
        {
            drop = default;
            ItemDefinition definition = view.Definition;
            if (!TryScreenToGrid(position, camera, definition, out Vector2Int pointerCell, out Vector2Int anchor))
                return false;

            BackpackGridModel model = controller.Model;
            if (model.TryGetItemAt(pointerCell, out BackpackItemInstance target) &&
                controller.CanMergeOnGrid(view.Origin, view.SourceId, target.InstanceId, out ItemDefinition upgraded))
            {
                drop = new GridDrop(upgraded, target.Anchor, BackpackPlacementKind.Merge, target.InstanceId);
            }
            else if (view.Origin == ItemViewOrigin.Tray && definition.type == ItemType.Slot)
            {
                drop = new GridDrop(definition, anchor,
                    model.CanUnlockSlotAt(definition, anchor) ? BackpackPlacementKind.UnlockSlot : null);
            }
            else
            {
                int sourceId = view.Origin == ItemViewOrigin.Grid ? view.SourceId : 0;
                drop = new GridDrop(definition, anchor,
                    model.CanPlace(definition, anchor, sourceId) ? BackpackPlacementKind.Place : null);
            }
            return true;
        }

        void RefreshDropPreview()
        {
            if (draggedView == null || !dragPosition.HasValue)
                return;

            dropCells.Clear();
            chargeCells.Clear();
            previewLinkSegments.Clear();
            SetHighlightedTrayTarget(null);
            Vector2 position = dragPosition.Value;
            Color dropColor = validTargetColor;
            bool showGhost = false;
            GridDrop resolvedDrop = default;

            if (IsScreenPointInTray(position, dragCamera))
            {
                if (TryGetTrayTarget(draggedView, position, dragCamera, out int targetTrayId) &&
                    controller.CanMergeInTray(draggedView.Origin, draggedView.SourceId, targetTrayId, out ItemDefinition nextTray))
                {
                    if (trayItemViews.TryGetValue(targetTrayId, out ItemView targetTrayView))
                        SetHighlightedTrayTarget(targetTrayView);
                    dragInfoView?.SetMergePreview(draggedView.Definition, nextTray);
                    dragInfoView?.SetDropHint($"Merge in tray into {nextTray.displayName}", MergeDropColor);
                }
                else
                {
                    dragInfoView?.ClearMergePreview();
                    string trayHint = draggedView.Origin == ItemViewOrigin.Grid ? "Return to tray" : "Item tray";
                    dragInfoView?.SetDropHint(trayHint, Color.white);
                }
            }
            else if (TryResolveGridDrop(draggedView, position, dragCamera, out GridDrop drop))
            {
                resolvedDrop = drop;
                showGhost = true;
                foreach (Vector2Int offset in drop.Definition.EffectiveCells)
                    dropCells.Add(drop.Anchor + offset);

                dropColor = drop.Kind switch
                {
                    null => BlockedDropColor,
                    BackpackPlacementKind.Merge => MergeDropColor,
                    _ => validTargetColor
                };
                string hint = drop.Kind switch
                {
                    BackpackPlacementKind.Merge => $"Merge into {drop.Definition.displayName}",
                    BackpackPlacementKind.UnlockSlot => "Unlock these slots",
                    BackpackPlacementKind.Place => "Place here",
                    _ when drop.Definition.type == ItemType.Slot => "Fit beside unlocked slots",
                    _ => "Item does not fit here"
                };
                if (drop.Kind == BackpackPlacementKind.Merge)
                    dragInfoView?.SetMergePreview(draggedView.Definition, drop.Definition);
                else
                    dragInfoView?.ClearMergePreview();
                if (drop.Kind.HasValue)
                    hint += DescribeChargeLinks(drop);
                dragInfoView?.SetDropHint(hint, dropColor);
            }
            else
            {
                dragInfoView?.ClearMergePreview();
                dragInfoView?.SetDropHint("Drag over the backpack", Color.white);
            }

            DrawDropMarkers(dropColor);
            if (showGhost)
                DrawDropGhost(resolvedDrop, dropColor);
            else
                HideDropGhost();
            DrawChargeLinkVisuals(previewLinkSegments);
            if (draggedView != null)
                draggedView.RectTransform.SetAsLastSibling();
        }

        string DescribeChargeLinks(GridDrop drop)
        {
            bool isFish = drop.Definition.type == ItemType.Fish && drop.Definition.activationAmount > 0f &&
                drop.Definition.cooldown > 0f;
            bool isCat = drop.Definition.type == ItemType.Cat;
            if (!isFish && !isCat)
                return string.Empty;

            BackpackGridModel model = controller.Model;
            Vector2 dropLocal = DefinitionToLocal(drop.Definition, drop.Anchor, model);
            int sourceId = draggedView.Origin == ItemViewOrigin.Grid ? draggedView.SourceId : 0;
            int links = 0;
            foreach (BackpackItemInstance neighbor in model.GetAdjacentItems(
                     drop.Definition, drop.Anchor, sourceId, drop.TargetId))
            {
                ItemDefinition definition = neighbor.Definition;
                bool linksCharge = isFish ? definition.type == ItemType.Cat :
                    definition.type == ItemType.Fish && definition.activationAmount > 0f && definition.cooldown > 0f;
                if (!linksCharge)
                    continue;

                links++;
                foreach (Vector2Int offset in definition.EffectiveCells)
                    chargeCells.Add(neighbor.Anchor + offset);
                Vector2 neighborLocal = ItemToLocal(neighbor, model);
                if (isFish)
                    previewLinkSegments.Add((dropLocal, neighborLocal));
                else
                    previewLinkSegments.Add((neighborLocal, dropLocal));
            }

            if (links == 0)
                return isFish ? " · no adjacent cats" : " · needs an adjacent fish";
            return isFish ? $" · charges {links} {(links == 1 ? "cat" : "cats")}" :
                $" · charged by {links} {(links == 1 ? "fish" : "fish items")}";
        }

        void ClearDropPreview()
        {
            dragPosition = null;
            dragCamera = null;
            dropCells.Clear();
            chargeCells.Clear();
            previewLinkSegments.Clear();
            SetHighlightedTrayTarget(null);
            foreach (Image marker in dropMarkers.Values)
                marker.gameObject.SetActive(false);
            HideDropGhost();
            HideSlotUnlockOutlines();
            HideChargeLinkVisuals();
            dragInfoView?.ClearMergePreview();
            dragInfoView?.Hide();
        }

        void DrawDropMarkers(Color dropColor)
        {
            EnsureOverlayLayers();
            foreach (var pair in dropMarkers)
                if (!dropCells.Contains(pair.Key) && !chargeCells.Contains(pair.Key))
                    pair.Value.gameObject.SetActive(false);

            foreach (Vector2Int cell in chargeCells)
                DrawDropMarker(cell, ChargeLinkColor);
            foreach (Vector2Int cell in dropCells)
                DrawDropMarker(cell, dropColor);
            EnsureOverlayLayerOrder();
        }

        void DrawDropMarker(Vector2Int cell, Color color)
        {
            BackpackGridModel model = controller.Model;
            if (dropPreviewLayer == null || cell.x < 0 || cell.x >= model.Columns || cell.y < 0 || cell.y >= model.Rows)
                return;

            if (!dropMarkers.TryGetValue(cell, out Image marker))
            {
                marker = new GameObject($"DropPreview_{cell.x}_{cell.y}", typeof(RectTransform), typeof(Image))
                    .GetComponent<Image>();
                marker.gameObject.layer = dropPreviewLayer.gameObject.layer;
                marker.rectTransform.SetParent(dropPreviewLayer, false);
                marker.raycastTarget = false;
                dropMarkers.Add(cell, marker);
            }

            float pitch = cellSize + cellGap;
            marker.rectTransform.anchoredPosition = new Vector2(
                (cell.x - (model.Columns - 1) * 0.5f) * pitch,
                (cell.y - (model.Rows - 1) * 0.5f) * pitch);
            marker.rectTransform.sizeDelta = Vector2.one * cellSize;
            color.a = 0.42f;
            marker.color = color;
            marker.gameObject.SetActive(true);
        }

        void EnsureOverlayLayers()
        {
            if (gridItemRoot == null)
                return;
            if (slotUnlockOutlineLayer == null)
                slotUnlockOutlineLayer = CreateOverlayLayer("SlotUnlockOutlineLayer");
            if (dropPreviewLayer == null)
                dropPreviewLayer = CreateOverlayLayer("DropPreviewLayer");
            if (dropGhostLayer == null)
                dropGhostLayer = CreateOverlayLayer("DropGhostLayer");
            if (chargeLinkLayer == null)
                chargeLinkLayer = CreateOverlayLayer("ChargeLinkLayer");
        }

        void EnsureOverlayLayerOrder()
        {
            if (gridItemRoot == null)
                return;
            int sibling = 0;
            if (slotUnlockOutlineLayer != null)
            {
                if (slotUnlockOutlineLayer.GetSiblingIndex() != sibling)
                    slotUnlockOutlineLayer.SetSiblingIndex(sibling);
                sibling++;
            }
            if (dropPreviewLayer != null)
            {
                if (dropPreviewLayer.GetSiblingIndex() != sibling)
                    dropPreviewLayer.SetSiblingIndex(sibling);
                sibling++;
            }
            if (dropGhostLayer != null)
            {
                if (dropGhostLayer.GetSiblingIndex() != sibling)
                    dropGhostLayer.SetSiblingIndex(sibling);
            }
            int lastIndex = gridItemRoot.childCount - 1;
            if (chargeLinkLayer != null && chargeLinkLayer.GetSiblingIndex() != lastIndex)
                chargeLinkLayer.SetAsLastSibling();
            if (draggedView != null && draggedView.RectTransform.parent == gridItemRoot &&
                draggedView.RectTransform.GetSiblingIndex() != gridItemRoot.childCount - 1)
                draggedView.RectTransform.SetAsLastSibling();
        }

        RectTransform CreateOverlayLayer(string layerName)
        {
            var obj = new GameObject(layerName, typeof(RectTransform));
            obj.layer = gridItemRoot.gameObject.layer;
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(gridItemRoot, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        void DrawDropGhost(GridDrop drop, Color dropColor)
        {
            if (drop.Definition == null || drop.Definition.type == ItemType.Slot || controller == null)
            {
                HideDropGhost();
                return;
            }

            EnsureOverlayLayers();
            if (dropGhostLayer == null)
                return;

            if (dropGhostRoot == null)
            {
                var rootObj = new GameObject("DropGhost", typeof(RectTransform));
                rootObj.layer = dropGhostLayer.gameObject.layer;
                dropGhostRoot = (RectTransform)rootObj.transform;
                dropGhostRoot.SetParent(dropGhostLayer, false);

                var frameObj = new GameObject("Frame", typeof(RectTransform), typeof(Image));
                frameObj.layer = rootObj.layer;
                dropGhostFrame = frameObj.GetComponent<Image>();
                dropGhostFrame.rectTransform.SetParent(dropGhostRoot, false);
                dropGhostFrame.rectTransform.anchorMin = Vector2.zero;
                dropGhostFrame.rectTransform.anchorMax = Vector2.one;
                dropGhostFrame.rectTransform.offsetMin = Vector2.zero;
                dropGhostFrame.rectTransform.offsetMax = Vector2.zero;
                dropGhostFrame.raycastTarget = false;

                var iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconObj.layer = rootObj.layer;
                dropGhostIcon = iconObj.GetComponent<Image>();
                dropGhostIcon.rectTransform.SetParent(dropGhostRoot, false);
                dropGhostIcon.rectTransform.anchorMin = Vector2.zero;
                dropGhostIcon.rectTransform.anchorMax = Vector2.one;
                dropGhostIcon.rectTransform.offsetMin = new Vector2(6f, 6f);
                dropGhostIcon.rectTransform.offsetMax = new Vector2(-6f, -6f);
                dropGhostIcon.preserveAspect = true;
                dropGhostIcon.raycastTarget = false;
            }

            dropGhostRoot.sizeDelta = ItemView.CalculateLayoutSize(drop.Definition, cellSize, cellGap);
            dropGhostRoot.anchoredPosition = DefinitionToLocal(drop.Definition, drop.Anchor, controller.Model);

            float alpha = drop.Kind switch
            {
                BackpackPlacementKind.Merge => 0.56f,
                null => 0.28f,
                _ => 0.46f
            };
            Color tint = Color.Lerp(Color.white, dropColor, 0.42f);
            tint.a = alpha;

            Sprite frameSprite = LoadGhostSprite(drop.Definition.frameResourcePath);
            dropGhostFrame.sprite = frameSprite;
            dropGhostFrame.enabled = frameSprite != null;
            dropGhostFrame.color = tint;

            Sprite iconSprite = LoadGhostSprite(drop.Definition.pictureResourcePath);
            dropGhostIcon.sprite = iconSprite;
            dropGhostIcon.enabled = iconSprite != null;
            dropGhostIcon.color = tint;

            dropGhostRoot.gameObject.SetActive(true);
            EnsureOverlayLayerOrder();
        }

        void HideDropGhost()
        {
            if (dropGhostRoot != null)
                dropGhostRoot.gameObject.SetActive(false);
        }

        void ShowSlotUnlockOutlines()
        {
            if (controller == null)
                return;
            EnsureOverlayLayers();
            if (slotUnlockOutlineLayer == null)
                return;

            BackpackGridModel model = controller.Model;
            float pitch = cellSize + cellGap;
            Sprite outlineSprite = ResolveOutlineSprite();
            slotOutlinePulseClock = 0f;

            foreach (Image hint in slotUnlockHints.Values)
                hint.gameObject.SetActive(false);

            for (int y = 0; y < model.Rows; y++)
            {
                for (int x = 0; x < model.Columns; x++)
                {
                    Vector2Int cell = new Vector2Int(x, y);
                    if (model.IsCellUnlocked(cell))
                        continue;
                    bool adjacentToUnlocked =
                        (x > 0 && model.IsCellUnlocked(new Vector2Int(x - 1, y))) ||
                        (x + 1 < model.Columns && model.IsCellUnlocked(new Vector2Int(x + 1, y))) ||
                        (y > 0 && model.IsCellUnlocked(new Vector2Int(x, y - 1))) ||
                        (y + 1 < model.Rows && model.IsCellUnlocked(new Vector2Int(x, y + 1)));
                    if (!adjacentToUnlocked)
                        continue;

                    if (!slotUnlockHints.TryGetValue(cell, out Image hint))
                    {
                        var go = new GameObject($"SlotUnlockHint_{x}_{y}", typeof(RectTransform), typeof(Image));
                        go.layer = slotUnlockOutlineLayer.gameObject.layer;
                        hint = go.GetComponent<Image>();
                        hint.rectTransform.SetParent(slotUnlockOutlineLayer, false);
                        hint.raycastTarget = false;
                        slotUnlockHints[cell] = hint;
                    }

                    hint.sprite = outlineSprite;
                    hint.type = Image.Type.Simple;
                    hint.rectTransform.sizeDelta = Vector2.one * cellSize;
                    hint.rectTransform.anchoredPosition = new Vector2(
                        (x - (model.Columns - 1) * 0.5f) * pitch,
                        (y - (model.Rows - 1) * 0.5f) * pitch);
                    hint.color = SlotUnlockOutlineColor;
                    hint.gameObject.SetActive(true);
                }
            }
            EnsureOverlayLayerOrder();
        }

        void TickSlotUnlockHintPulse(float unscaledDelta)
        {
            if (slotUnlockHints.Count == 0)
                return;
            slotOutlinePulseClock += unscaledDelta;
            float alpha = Mathf.Lerp(0.35f, 0.78f, 0.5f + 0.5f * Mathf.Sin(slotOutlinePulseClock * 4.5f));
            foreach (Image hint in slotUnlockHints.Values)
            {
                if (hint == null || !hint.gameObject.activeSelf)
                    continue;
                Color c = SlotUnlockOutlineColor;
                c.a = alpha;
                hint.color = c;
            }
        }

        void HideSlotUnlockOutlines()
        {
            foreach (Image hint in slotUnlockHints.Values)
                if (hint != null)
                    hint.gameObject.SetActive(false);
        }

        void SetHighlightedTrayTarget(ItemView target)
        {
            if (highlightedTrayTarget == target)
                return;
            if (highlightedTrayTarget != null)
                highlightedTrayTarget.SetTrayMergeHighlight(false);
            highlightedTrayTarget = target;
            if (highlightedTrayTarget != null)
                highlightedTrayTarget.SetTrayMergeHighlight(true);
        }

        void DrawInspectionChargeLinks(ItemView view)
        {
            previewLinkSegments.Clear();
            if (view == null || view.Origin != ItemViewOrigin.Grid || controller == null)
            {
                HideChargeLinkVisuals();
                return;
            }
            BackpackGridModel model = controller.Model;
            if (!model.TryGetItem(view.SourceId, out BackpackItemInstance instance) || instance?.Definition == null)
            {
                HideChargeLinkVisuals();
                return;
            }

            bool isFish = instance.Definition.type == ItemType.Fish &&
                          instance.Definition.activationAmount > 0f &&
                          instance.Definition.cooldown > 0f;
            bool isCat = instance.Definition.type == ItemType.Cat;
            if (!isFish && !isCat)
            {
                HideChargeLinkVisuals();
                return;
            }

            Vector2 originLocal = ItemToLocal(instance, model);
            foreach (BackpackItemInstance neighbor in model.GetAdjacentItems(instance))
            {
                ItemDefinition def = neighbor?.Definition;
                if (def == null)
                    continue;
                bool links = isFish
                    ? def.type == ItemType.Cat
                    : def.type == ItemType.Fish && def.activationAmount > 0f && def.cooldown > 0f;
                if (!links)
                    continue;
                Vector2 neighborLocal = ItemToLocal(neighbor, model);
                if (isFish)
                    previewLinkSegments.Add((originLocal, neighborLocal));
                else
                    previewLinkSegments.Add((neighborLocal, originLocal));
            }
            DrawChargeLinkVisuals(previewLinkSegments);
        }

        void DrawChargeLinkVisuals(List<(Vector2 From, Vector2 To)> segments)
        {
            if (segments == null || segments.Count == 0)
            {
                HideChargeLinkVisuals();
                return;
            }

            EnsureOverlayLayers();
            if (chargeLinkLayer == null)
                return;

            while (chargeLinkPool.Count < segments.Count)
                chargeLinkPool.Add(CreateChargeLinkVisual());

            for (int i = 0; i < chargeLinkPool.Count; i++)
            {
                ChargeLinkVisual visual = chargeLinkPool[i];
                bool active = i < segments.Count;
                visual.Line.gameObject.SetActive(active);
                visual.Node.gameObject.SetActive(active);
                if (!active)
                    continue;

                Vector2 from = segments[i].From;
                Vector2 to = segments[i].To;
                Vector2 delta = to - from;
                float length = delta.magnitude;
                float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                RectTransform lineRect = visual.Line.rectTransform;
                lineRect.anchoredPosition = (from + to) * 0.5f;
                lineRect.sizeDelta = new Vector2(Mathf.Max(6f, length), 6f);
                lineRect.localRotation = Quaternion.Euler(0f, 0f, angle);
                visual.Line.color = new Color(ChargeLinkColor.r, ChargeLinkColor.g, ChargeLinkColor.b, 0.85f);

                RectTransform nodeRect = visual.Node.rectTransform;
                nodeRect.anchoredPosition = Vector2.Lerp(from, to, 0.65f);
                nodeRect.sizeDelta = new Vector2(14f, 14f);
                nodeRect.localRotation = Quaternion.Euler(0f, 0f, angle + 45f);
                visual.Node.color = new Color(1f, 0.94f, 0.55f, 0.96f);
            }
            EnsureOverlayLayerOrder();
        }

        void HideChargeLinkVisuals()
        {
            for (int i = 0; i < chargeLinkPool.Count; i++)
            {
                if (chargeLinkPool[i].Line != null)
                    chargeLinkPool[i].Line.gameObject.SetActive(false);
                if (chargeLinkPool[i].Node != null)
                    chargeLinkPool[i].Node.gameObject.SetActive(false);
            }
        }

        ChargeLinkVisual CreateChargeLinkVisual()
        {
            var lineObj = new GameObject($"ChargeLinkLine_{chargeLinkPool.Count:00}", typeof(RectTransform), typeof(Image));
            lineObj.layer = chargeLinkLayer.gameObject.layer;
            Image line = lineObj.GetComponent<Image>();
            line.rectTransform.SetParent(chargeLinkLayer, false);
            line.raycastTarget = false;
            lineObj.SetActive(false);

            var nodeObj = new GameObject($"ChargeLinkStar_{chargeLinkPool.Count:00}", typeof(RectTransform), typeof(Image));
            nodeObj.layer = chargeLinkLayer.gameObject.layer;
            Image node = nodeObj.GetComponent<Image>();
            node.rectTransform.SetParent(chargeLinkLayer, false);
            node.raycastTarget = false;
            nodeObj.SetActive(false);

            return new ChargeLinkVisual { Line = line, Node = node };
        }

        void SpawnChargePulseOrb(Vector2 fromLocal, Vector2 toLocal, bool summoned)
        {
            EnsureOverlayLayers();
            if (chargeLinkLayer == null)
                return;

            ChargePulseOrb orb = null;
            for (int i = 0; i < chargePulseOrbs.Count; i++)
            {
                if (!chargePulseOrbs[i].Active)
                {
                    orb = chargePulseOrbs[i];
                    break;
                }
            }
            if (orb == null)
            {
                if (chargePulseOrbs.Count >= 18)
                    orb = chargePulseOrbs[0];
                else
                {
                    var obj = new GameObject($"ChargePulseOrb_{chargePulseOrbs.Count:00}", typeof(RectTransform), typeof(Image));
                    obj.layer = chargeLinkLayer.gameObject.layer;
                    Image img = obj.GetComponent<Image>();
                    img.rectTransform.SetParent(chargeLinkLayer, false);
                    img.sprite = ResolveOrbSprite();
                    img.raycastTarget = false;
                    orb = new ChargePulseOrb { Image = img };
                    chargePulseOrbs.Add(orb);
                }
            }

            orb.From = fromLocal;
            orb.To = toLocal;
            orb.Elapsed = 0f;
            orb.Duration = summoned ? 0.30f : 0.24f;
            orb.Summoned = summoned;
            orb.Active = true;
            orb.Image.color = summoned ? SummonOrbColor : PulseOrbColor;
            orb.Image.rectTransform.sizeDelta = Vector2.one * (summoned ? 26f : 20f);
            orb.Image.rectTransform.anchoredPosition = fromLocal;
            orb.Image.rectTransform.localScale = Vector3.one * 0.85f;
            orb.Image.gameObject.SetActive(true);
            EnsureOverlayLayerOrder();
        }

        void TickChargePulseOrbs(float delta)
        {
            for (int i = 0; i < chargePulseOrbs.Count; i++)
            {
                ChargePulseOrb orb = chargePulseOrbs[i];
                if (!orb.Active || orb.Image == null)
                    continue;
                orb.Elapsed += delta;
                float t = Mathf.Clamp01(orb.Elapsed / Mathf.Max(0.05f, orb.Duration));
                float eased = 1f - Mathf.Pow(1f - t, 2.2f);
                Vector2 pos = Vector2.Lerp(orb.From, orb.To, eased);
                pos.y += Mathf.Sin(t * Mathf.PI) * 16f;
                orb.Image.rectTransform.anchoredPosition = pos;
                float scale = t < 0.75f
                    ? Mathf.Lerp(0.8f, 1.15f, t / 0.75f)
                    : Mathf.Lerp(1.15f, 1.55f, (t - 0.75f) / 0.25f);
                orb.Image.rectTransform.localScale = Vector3.one * scale;
                Color c = orb.Summoned ? SummonOrbColor : PulseOrbColor;
                c.a = t < 0.75f ? 0.96f : Mathf.Lerp(0.96f, 0f, (t - 0.75f) / 0.25f);
                orb.Image.color = c;
                if (t >= 1f)
                {
                    orb.Active = false;
                    orb.Image.gameObject.SetActive(false);
                }
            }
        }

        void ClearChargePulseOrbs()
        {
            for (int i = 0; i < chargePulseOrbs.Count; i++)
            {
                chargePulseOrbs[i].Active = false;
                if (chargePulseOrbs[i].Image != null)
                    chargePulseOrbs[i].Image.gameObject.SetActive(false);
            }
        }

        static Sprite LoadGhostSprite(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;
            string key = BBadsResource.Key(resourcePath);
            if (GhostSpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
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
                GhostSpriteCache[key] = sprite;
            return sprite;
        }

        static Sprite ResolveOutlineSprite()
        {
            if (cachedOutlineSprite != null)
                return cachedOutlineSprite;

            const int size = 48;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BBadsDashedOutline",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < 3 || x >= size - 3 || y < 3 || y >= size - 3;
                    bool dash = ((x + y) / 6) % 2 == 0;
                    float alpha = border ? (dash ? 0.95f : 0.22f) : 0.10f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            cachedOutlineSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return cachedOutlineSprite;
        }

        static Sprite ResolveOrbSprite()
        {
            if (cachedOrbSprite != null)
                return cachedOrbSprite;

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BBadsChargeOrb",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (size - 1) * 0.5f;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Clamp01(1f - r / 0.55f);
                    float halo = Mathf.Clamp01(1f - r);
                    float alpha = Mathf.Clamp01(core + halo * halo * 0.65f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            cachedOrbSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return cachedOrbSprite;
        }

        void ResolveDragInfoView()
        {
            var scene = gameObject.scene;
            if (dragInfoView != null && dragInfoView.gameObject.scene == scene)
                return;

            dragInfoView = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                dragInfoView = root.GetComponentInChildren<CardDragInfoView>(true);
                if (dragInfoView != null)
                    return;
            }
        }

        bool IsScreenPointInTray(Vector2 screenPosition, Camera eventCamera) =>
            trayRoot != null &&
            RectTransformUtility.RectangleContainsScreenPoint(trayRoot, screenPosition, eventCamera);

        bool TryGetTrayTarget(
            ItemView source,
            Vector2 screenPosition,
            Camera eventCamera,
            out int trayId)
        {
            trayId = 0;
            float bestDistance = float.MaxValue;
            foreach (KeyValuePair<int, ItemView> pair in trayItemViews)
            {
                ItemView candidate = pair.Value;
                if (candidate == null || !candidate.gameObject.activeInHierarchy ||
                    (source.Origin == ItemViewOrigin.Tray && pair.Key == source.SourceId) ||
                    !RectTransformUtility.RectangleContainsScreenPoint(
                        candidate.RectTransform,
                        screenPosition,
                        eventCamera))
                    continue;

                Vector2 candidateScreen = RectTransformUtility.WorldToScreenPoint(
                    eventCamera,
                    candidate.RectTransform.position);
                float distance = (candidateScreen - screenPosition).sqrMagnitude;
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                trayId = pair.Key;
            }
            return trayId != 0;
        }

        bool TryScreenToGrid(
            Vector2 screenPosition,
            Camera eventCamera,
            ItemDefinition definition,
            out Vector2Int pointerCell,
            out Vector2Int anchor)
        {
            pointerCell = default;
            anchor = default;
            if (controller == null || gridRoot == null || definition == null ||
                !RectTransformUtility.RectangleContainsScreenPoint(gridRoot, screenPosition, eventCamera) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    gridRoot,
                    screenPosition,
                    eventCamera,
                    out Vector2 localPoint))
                return false;

            BackpackGridModel model = controller.Model;
            float pitch = cellSize + cellGap;
            Vector2 gridPoint = new Vector2(
                localPoint.x / pitch + (model.Columns - 1) * 0.5f,
                localPoint.y / pitch + (model.Rows - 1) * 0.5f);
            pointerCell = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(gridPoint.x), 0, model.Columns - 1),
                Mathf.Clamp(Mathf.RoundToInt(gridPoint.y), 0, model.Rows - 1));

            GetShapeBounds(definition.EffectiveCells, out int minX, out int maxX, out int minY, out int maxY);
            Vector2 shapeCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector2 anchorPoint = gridPoint - shapeCenter;
            int minAnchorX = -minX;
            int maxAnchorX = Mathf.Max(minAnchorX, model.Columns - 1 - maxX);
            int minAnchorY = -minY;
            int maxAnchorY = Mathf.Max(minAnchorY, model.Rows - 1 - maxY);
            anchor = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(anchorPoint.x), minAnchorX, maxAnchorX),
                Mathf.Clamp(Mathf.RoundToInt(anchorPoint.y), minAnchorY, maxAnchorY));

            return true;
        }

        void Release(Dictionary<int, ItemView> views, int id)
        {
            if (views.TryGetValue(id, out ItemView view) && view != null)
                view.ResetForPool(itemPoolRoot);
            views.Remove(id);
        }

        void ResetPoolForRuntime()
        {
            if (autoPlacement != null && controller != null && autoPlacement.Request != null)
                controller.CancelAutoPlacement(autoPlacement.Request.TrayId);
            autoPlacement = null;
            hoveredView = null;
            inspectedView = null;
            SetHighlightedTrayTarget(null);
            highlightedCells.Clear();
            gridItemViews.Clear();
            trayItemViews.Clear();
            gridStructureDirty = true;
            trayDirty = true;
            ClearChargePulseOrbs();
            HideChargeLinkVisuals();
            HideDropGhost();
            HideSlotUnlockOutlines();
            for (int i = 0; i < itemPool.Length; i++)
                if (itemPool[i] != null)
                    itemPool[i].ResetForPool(itemPoolRoot);
            for (int i = 0; i < dynamicPool.Count; i++)
                if (dynamicPool[i] != null)
                    dynamicPool[i].ResetForPool(itemPoolRoot);
        }

        Vector2 ItemToLocal(BackpackItemInstance item, BackpackGridModel model)
        {
            return DefinitionToLocal(item.Definition, item.Anchor, model);
        }

        Vector2 DefinitionToLocal(ItemDefinition definition, Vector2Int anchor, BackpackGridModel model)
        {
            Vector2 center = (Vector2)anchor + GetShapeBoundsCenter(definition.EffectiveCells);
            float pitch = cellSize + cellGap;
            return new Vector2((center.x - (model.Columns - 1) * 0.5f) * pitch,
                (center.y - (model.Rows - 1) * 0.5f) * pitch);
        }

        static Vector2 GetShapeBoundsCenter(IReadOnlyList<Vector2Int> cells)
        {
            GetShapeBounds(cells, out int minX, out int maxX, out int minY, out int maxY);
            return new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        }

        static void GetShapeBounds(IReadOnlyList<Vector2Int> cells, out int minX, out int maxX, out int minY, out int maxY)
        {
            if (cells == null || cells.Count == 0)
            {
                minX = maxX = minY = maxY = 0;
                return;
            }

            minX = maxX = cells[0].x;
            minY = maxY = cells[0].y;
            for (int i = 1; i < cells.Count; i++)
            {
                Vector2Int cell = cells[i];
                minX = Mathf.Min(minX, cell.x);
                maxX = Mathf.Max(maxX, cell.x);
                minY = Mathf.Min(minY, cell.y);
                maxY = Mathf.Max(maxY, cell.y);
            }
        }

        void TickAutoPlacement(float deltaTime)
        {
            if (autoPlacement == null)
                return;

            AutoPlacementAnimation animation = autoPlacement;
            if (animation.View == null || animation.Request == null || controller == null)
            {
                CancelAutoPlacementAnimation();
                return;
            }

            animation.Elapsed += Mathf.Max(0f, deltaTime);
            float normalized = Mathf.Clamp01(animation.Elapsed / Mathf.Max(0.1f, autoFlightDuration));
            float eased = normalized * normalized * (3f - 2f * normalized);
            animation.View.SetPresentationWorldPosition(Vector3.Lerp(
                animation.StartWorld,
                animation.TargetWorld,
                eased));
            if (normalized < 1f)
                return;

            int trayId = animation.Request.TrayId;
            autoPlacement = null;
            ClearTargetHighlight();
            if (!controller.TryCommitAutoPlacement(trayId, out _))
            {
                animation.View.SetPresentationLocked(false);
                SyncAll();
            }
        }

        void CancelAutoPlacementAnimation()
        {
            if (autoPlacement != null && controller != null && autoPlacement.Request != null)
                controller.CancelAutoPlacement(autoPlacement.Request.TrayId);
            if (autoPlacement != null && autoPlacement.View != null)
                autoPlacement.View.SetPresentationLocked(false);
            autoPlacement = null;
            ClearTargetHighlight();
            SyncAll();
        }

        void SetTargetHighlight(ItemDefinition definition, Vector2Int anchor)
        {
            highlightedCells.Clear();
            if (definition != null)
                foreach (Vector2Int offset in definition.EffectiveCells)
                    highlightedCells.Add(anchor + offset);
            RefreshGridCellVisuals();
        }

        void ClearTargetHighlight()
        {
            highlightedCells.Clear();
            RefreshGridCellVisuals();
        }

        void CacheGridCellColors()
        {
            gridCellBaseColors = new Color[gridCells != null ? gridCells.Length : 0];
            for (int i = 0; i < gridCellBaseColors.Length; i++)
                gridCellBaseColors[i] = gridCells[i] != null ? gridCells[i].color : Color.white;
        }

        Color GetGridCellBaseColor(int index, Image image)
        {
            if (gridCellBaseColors == null || gridCellBaseColors.Length != gridCells.Length)
                CacheGridCellColors();
            return index >= 0 && index < gridCellBaseColors.Length
                ? gridCellBaseColors[index]
                : image.color;
        }

        void RefreshGridCellVisuals()
        {
            if (controller == null)
                return;
            BackpackGridModel model = controller.Model;
            for (int i = 0; i < gridCells.Length; i++)
            {
                Image image = gridCells[i];
                if (image == null)
                    continue;
                Vector2Int cell = new Vector2Int(i % model.Columns, i / model.Columns);
                bool highlighted = highlightedCells.Contains(cell);
                image.gameObject.SetActive(highlighted || model.IsCellUnlocked(cell));
                image.color = highlighted ? validTargetColor : GetGridCellBaseColor(i, image);
            }
        }
    }
}
