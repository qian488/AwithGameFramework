using System;
using System.Collections.Generic;
using BBads.Data;
using Spine.Unity;
using UnityEngine;

namespace BBads.Combat
{
    [DefaultExecutionOrder(-90)]
    public sealed class UnitView : MonoBehaviour
    {
        [SerializeField] SpriteRenderer fallbackRenderer;
        [SerializeField, Min(0.01f)] float spineScale = 0.5f;
        [SerializeField] SkeletonAnimation spineAnimation;
        [SerializeField, Min(0.01f)] float hitFlashDuration = 0.1f;
        [SerializeField, Min(0.01f)] float spawnDuration = 0.22f;
        [SerializeField, Min(0.05f)] float fallbackDeathDuration = 0.42f;
        string currentAnimation;
        string idleAnimation;
        string walkAnimation;
        string attackAnimation;
        string deathAnimation;
        Renderer spineRenderer;
        int sortingTieBreaker;
        int lastSortingOrder = int.MinValue;
        float lastSpineTimeScale = float.NaN;
        MaterialPropertyBlock materialPropertyBlock;
        Color fallbackBaseColor = Color.white;
        float configuredVisualScale = 1f;
        bool reverseFacing;
        bool configuredFlipX;
        float hitFlashRemaining;
        float spawnRemaining;
        float deathRemaining;
        float deathDuration;
        Vector2 deathVelocity;
        Vector2 hitRecoilOffset;
        Action deathCompleted;
        bool dying;
        BBadsBattleClock clock;
        SkeletonDataAsset initializedSkeletonAsset;

        const int SortingBandSize = 2048;
        const int SortingBaseOrder = 100000;
        static readonly int BlackProperty = Shader.PropertyToID("_Black");
        static readonly Dictionary<string, SkeletonDataAsset> SkeletonDataCache =
            new Dictionary<string, SkeletonDataAsset>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Sprite> IconSpriteCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        void Awake()
        {
            sortingTieBreaker = GetInstanceID() & (SortingBandSize - 1);
            materialPropertyBlock = new MaterialPropertyBlock();
        }

        void OnDisable()
        {
            deathCompleted = null;
            dying = false;
            hitFlashRemaining = 0f;
            spawnRemaining = 0f;
            hitRecoilOffset = Vector2.zero;
            ResetHitFlash();
            ApplyVisualPunch(1f, Vector2.zero);
        }

        internal void SetClock(BBadsBattleClock value) => clock = value;

        public void Configure(UnitDefinition definition)
        {
            if (definition == null)
                return;

            configuredVisualScale = Mathf.Max(0.01f, definition.visualScale);
            Sprite icon = LoadIconSprite(definition.pictureResourcePath);
            SetFallback(icon);
            fallbackBaseColor = definition.camp == UnitCamp.Enemy
                ? new Color(0.85f, 0.25f, 0.25f, 1f)
                : new Color(0.25f, 0.55f, 1f, 1f);
            fallbackRenderer.color = fallbackBaseColor;
            dying = false;
            deathCompleted = null;
            deathRemaining = 0f;
            deathVelocity = Vector2.zero;
            hitRecoilOffset = Vector2.zero;
            transform.localScale = Vector3.one * 0.72f;
            spawnRemaining = Mathf.Max(0.01f, spawnDuration);
            hitFlashRemaining = 0f;
            ResetHitFlash();
            ApplyVisualPunch(1f, Vector2.zero);
            configuredFlipX = definition.flipX;
            reverseFacing = configuredFlipX != (definition.camp == UnitCamp.Player);
            SetSpine(definition.spineResourcePath, configuredFlipX);
            SetVisualAlpha(0f);
        }

        public void SetFallback(Sprite sprite)
        {
            if (fallbackRenderer == null)
                fallbackRenderer = GetComponentInChildren<SpriteRenderer>();
            if (fallbackRenderer == null)
            {
                GameObject fallback = new GameObject("Fallback");
                fallback.transform.SetParent(transform, false);
                fallbackRenderer = fallback.AddComponent<SpriteRenderer>();
                fallbackRenderer.transform.localScale = Vector3.one * 0.65f;
                fallbackRenderer.sortingOrder = 5;
            }
            fallbackRenderer.transform.localScale = Vector3.one * (0.65f * configuredVisualScale);
            fallbackRenderer.sortingLayerName = "battleCharacter";
            fallbackRenderer.sprite = sprite != null ? sprite : Pixel;
            fallbackRenderer.gameObject.SetActive(true);
            lastSortingOrder = int.MinValue;
        }

        public void SetSpine(string resourcePath, bool flipX = false)
        {
            SkeletonDataAsset asset = LoadSkeletonData(resourcePath);
            if (asset == null)
            {
                if (spineAnimation != null)
                    spineAnimation.gameObject.SetActive(false);
                if (fallbackRenderer != null)
                    fallbackRenderer.gameObject.SetActive(true);
                return;
            }

            if (fallbackRenderer != null)
                fallbackRenderer.gameObject.SetActive(false);

            bool needsInit = false;
            if (spineAnimation == null)
            {
                GameObject spineObject = new GameObject("Spine");
                spineObject.transform.SetParent(transform, false);
                spineObject.transform.localScale = Vector3.one * spineScale;
                spineAnimation = SkeletonAnimation.AddToGameObject(spineObject, asset, true);
                needsInit = true;
            }
            else
            {
                spineAnimation.gameObject.SetActive(true);
                if (initializedSkeletonAsset != asset || spineAnimation.initialFlipX != flipX || !spineAnimation.valid)
                {
                    spineAnimation.skeletonDataAsset = asset;
                    needsInit = true;
                }
            }

            spineAnimation.transform.localScale = Vector3.one * (spineScale * configuredVisualScale);
            spineAnimation.transform.localPosition = Vector3.zero;
            spineAnimation.initialFlipX = flipX;
            spineAnimation.loop = true;
            if (needsInit)
            {
                spineAnimation.Initialize(true, true);
                initializedSkeletonAsset = asset;
            }
            else if (spineAnimation.Skeleton != null && spineAnimation.AnimationState != null)
            {
                spineAnimation.AnimationState.ClearTracks();
                spineAnimation.Skeleton.SetToSetupPose();
                spineAnimation.Skeleton.SetColor(Color.white);
            }
            spineRenderer = spineAnimation.GetComponent<Renderer>();
            if (spineRenderer != null)
            {
                spineRenderer.sortingLayerName = "battleCharacter";
                spineRenderer.sortingOrder = 10;
            }
            if (fallbackRenderer != null)
                fallbackRenderer.sortingLayerName = "battleCharacter";
            lastSortingOrder = int.MinValue;
            lastSpineTimeScale = float.NaN;
            currentAnimation = null;

            Spine.SkeletonData data = asset.GetSkeletonData(false);
            idleAnimation = FindAnimation(data, "Idle", "idle", "Stand", "stand", "Walk", "walk");
            walkAnimation = FindAnimation(data, "Walk", "walk", "Move", "move", idleAnimation);
            attackAnimation = FindAnimation(data, "Attack", "attack", "Atk", "atk", idleAnimation);
            deathAnimation = FindOptionalAnimation(data, "Dead", "Death", "Die", "dead", "death", "die");
            PlayIdle();
        }

        public void PlayAnimation(string name, bool loop, bool forceRestart = false)
        {
            if (spineAnimation == null || string.IsNullOrWhiteSpace(name) || (!forceRestart && currentAnimation == name))
                return;
            Spine.SkeletonData data = spineAnimation.SkeletonDataAsset != null
                ? spineAnimation.SkeletonDataAsset.GetSkeletonData(false)
                : null;
            Spine.Animation animation = data != null ? data.FindAnimation(name) : null;
            if (animation == null)
                return;
            currentAnimation = name;
            spineAnimation.AnimationState.SetAnimation(0, animation, loop);
        }

        public void PlayIdle() => PlayAnimation(idleAnimation, true);
        public void PlayWalk() => PlayAnimation(walkAnimation, true);
        public void PlayAttack(string preferredAnimation = null)
        {
            string selected = HasAnimation(preferredAnimation) ? preferredAnimation : attackAnimation;
            PlayAnimation(selected, false, true);
        }

        bool HasAnimation(string animationName)
        {
            if (spineAnimation == null || spineAnimation.SkeletonDataAsset == null ||
                string.IsNullOrWhiteSpace(animationName))
                return false;
            Spine.SkeletonData data = spineAnimation.SkeletonDataAsset.GetSkeletonData(false);
            return data != null && data.FindAnimation(animationName) != null;
        }

        public void FlashHit() => FlashHit(Vector2.zero);

        public void FlashHit(Vector2 impactDirection)
        {
            if (dying)
                return;
            hitFlashRemaining = Mathf.Max(0.08f, hitFlashDuration);
            Vector2 dir = impactDirection.sqrMagnitude > 0.0001f
                ? impactDirection.normalized
                : Vector2.up * 0.35f;
            hitRecoilOffset = dir * 0.065f;
            ApplyHitFlash(Color.white);
            ApplyVisualPunch(1.13f, hitRecoilOffset);
        }

        public void PlayDeath(Vector2 impactDirection, Action completed)
        {
            if (dying)
                return;
            dying = true;
            deathCompleted = completed;
            hitFlashRemaining = 0f;
            ResetHitFlash();
            deathVelocity = impactDirection.sqrMagnitude > 0.0001f
                ? impactDirection.normalized * 0.55f
                : Vector2.left * 0.35f;

            Spine.SkeletonData data = spineAnimation != null && spineAnimation.SkeletonDataAsset != null
                ? spineAnimation.SkeletonDataAsset.GetSkeletonData(false)
                : null;
            Spine.Animation animation = data != null && !string.IsNullOrEmpty(deathAnimation)
                ? data.FindAnimation(deathAnimation)
                : null;
            if (animation != null)
            {
                currentAnimation = deathAnimation;
                spineAnimation.AnimationState.SetAnimation(0, animation, false);
                deathDuration = Mathf.Max(0.2f, animation.Duration);
                deathVelocity = Vector2.zero;
            }
            else
            {
                deathDuration = Mathf.Max(0.05f, fallbackDeathDuration);
            }
            deathRemaining = deathDuration;
        }

        void Update()
        {
            if (spineAnimation != null && clock != null)
            {
                if (!spineAnimation.UnscaledTime)
                    spineAnimation.UnscaledTime = true;
                float effectiveSpeed = clock.EffectivePlaybackSpeed;
                if (lastSpineTimeScale != effectiveSpeed)
                {
                    lastSpineTimeScale = effectiveSpeed;
                    spineAnimation.timeScale = effectiveSpeed;
                }
            }
            float deltaTime = clock != null ? clock.Delta : Time.deltaTime;
            if (hitFlashRemaining > 0f)
            {
                hitFlashRemaining = Mathf.Max(0f, hitFlashRemaining - deltaTime);
                float total = Mathf.Max(0.08f, hitFlashDuration);
                float ratio = hitFlashRemaining / total;
                if (hitFlashRemaining <= 0f)
                {
                    hitRecoilOffset = Vector2.zero;
                    ResetHitFlash();
                    ApplyVisualPunch(1f, Vector2.zero);
                }
                else
                {
                    ApplyVisualPunch(1f + 0.13f * ratio, hitRecoilOffset * ratio);
                }
            }

            if (dying)
            {
                deathRemaining -= deltaTime;
                if (deathVelocity.sqrMagnitude > 0f)
                    transform.position += (Vector3)(deathVelocity * deltaTime);
                float fadeWindow = Mathf.Min(0.2f, deathDuration);
                float alpha = fadeWindow > 0f
                    ? Mathf.Clamp01(deathRemaining / fadeWindow)
                    : 0f;
                SetVisualAlpha(alpha);
                if (deathRemaining <= 0f)
                {
                    Action callback = deathCompleted;
                    deathCompleted = null;
                    callback?.Invoke();
                }
                return;
            }

            if (spawnRemaining > 0f)
            {
                spawnRemaining = Mathf.Max(0f, spawnRemaining - deltaTime);
                float normalized = 1f - spawnRemaining / Mathf.Max(0.01f, spawnDuration);
                float eased = 1f - Mathf.Pow(1f - normalized, 3f);
                transform.localScale = Vector3.one * Mathf.Lerp(0.72f, 1f, eased);
                SetVisualAlpha(eased);
                if (spawnRemaining <= 0f)
                {
                    transform.localScale = Vector3.one;
                    SetVisualAlpha(1f);
                }
            }
        }

        void ApplyHitFlash(Color color)
        {
            if (spineRenderer != null)
            {
                materialPropertyBlock ??= new MaterialPropertyBlock();
                spineRenderer.GetPropertyBlock(materialPropertyBlock);
                materialPropertyBlock.SetColor(BlackProperty, color);
                spineRenderer.SetPropertyBlock(materialPropertyBlock);
            }
            if (spineAnimation != null && spineAnimation.Skeleton != null)
            {
                spineAnimation.Skeleton.R = 1f;
                spineAnimation.Skeleton.G = 0.72f;
                spineAnimation.Skeleton.B = 0.72f;
            }
            if (fallbackRenderer != null && fallbackRenderer.gameObject.activeSelf)
                fallbackRenderer.color = Color.white;
        }

        void ResetHitFlash()
        {
            if (spineRenderer != null)
            {
                materialPropertyBlock ??= new MaterialPropertyBlock();
                spineRenderer.GetPropertyBlock(materialPropertyBlock);
                materialPropertyBlock.SetColor(BlackProperty, Color.black);
                spineRenderer.SetPropertyBlock(materialPropertyBlock);
            }
            if (spineAnimation != null && spineAnimation.Skeleton != null)
            {
                spineAnimation.Skeleton.R = 1f;
                spineAnimation.Skeleton.G = 1f;
                spineAnimation.Skeleton.B = 1f;
            }
            if (fallbackRenderer != null)
                fallbackRenderer.color = fallbackBaseColor;
        }

        void ApplyVisualPunch(float scaleMultiplier, Vector2 localOffset)
        {
            float punchX = Mathf.Lerp(1f, scaleMultiplier, 1f);
            float punchY = Mathf.Lerp(1f, 2f - scaleMultiplier, 0.55f);
            if (spineAnimation != null && spineAnimation.gameObject.activeSelf)
            {
                float baseScale = spineScale * configuredVisualScale;
                spineAnimation.transform.localScale = new Vector3(baseScale * punchX, baseScale * punchY, baseScale);
                spineAnimation.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);
            }
            if (fallbackRenderer != null && fallbackRenderer.gameObject.activeSelf)
            {
                float baseScale = 0.65f * configuredVisualScale;
                fallbackRenderer.transform.localScale = new Vector3(baseScale * punchX, baseScale * punchY, baseScale);
                fallbackRenderer.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);
            }
        }

        void SetVisualAlpha(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            if (spineAnimation != null && spineAnimation.Skeleton != null)
                spineAnimation.Skeleton.A = alpha;
            if (fallbackRenderer != null)
            {
                Color color = fallbackBaseColor;
                color.a = alpha;
                fallbackRenderer.color = color;
            }
        }

        public void SetFacingByDirection(Vector2 direction)
        {
            if (spineAnimation == null || spineAnimation.Skeleton == null || Mathf.Abs(direction.x) < 0.01f)
                return;

            float magnitude = Mathf.Max(0.01f, Mathf.Abs(spineAnimation.Skeleton.ScaleX));
            bool flipX = direction.x > 0f;
            if (reverseFacing)
                flipX = !flipX;
            spineAnimation.Skeleton.ScaleX = flipX ? -magnitude : magnitude;
        }

        public void RefreshSortingOrder(float worldY)
        {
            int yBand = Mathf.RoundToInt(-worldY * 50f);
            int order = SortingBaseOrder + yBand * SortingBandSize + sortingTieBreaker;
            if (order == lastSortingOrder)
                return;
            lastSortingOrder = order;
            if (spineRenderer != null)
                spineRenderer.sortingOrder = order;
            if (fallbackRenderer != null)
                fallbackRenderer.sortingOrder = order;
        }

        internal static void PrewarmAssets(UnitCatalog catalog)
        {
            if (catalog == null)
                return;
            IReadOnlyList<UnitDefinition> entries = catalog.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                UnitDefinition unit = entries[i];
                if (unit == null)
                    continue;
                if (!string.IsNullOrWhiteSpace(unit.spineResourcePath))
                    LoadSkeletonData(unit.spineResourcePath);
                if (!string.IsNullOrWhiteSpace(unit.pictureResourcePath))
                    LoadIconSprite(unit.pictureResourcePath);
            }
        }

        static SkeletonDataAsset LoadSkeletonData(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;
            string key = BBadsResource.Key(resourcePath.Trim());
            if (SkeletonDataCache.TryGetValue(key, out SkeletonDataAsset cached) && cached != null)
                return cached;
            SkeletonDataAsset[] assets = Resources.LoadAll<SkeletonDataAsset>(key);
            SkeletonDataAsset resolved = assets != null && assets.Length > 0 ? assets[0] : null;
            if (resolved != null)
                SkeletonDataCache[key] = resolved;
            return resolved;
        }

        static Sprite LoadIconSprite(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;
            string key = BBadsResource.Key(resourcePath.Trim());
            if (IconSpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;
            Sprite resolved = Resources.Load<Sprite>(key);
            if (resolved != null)
                IconSpriteCache[key] = resolved;
            return resolved;
        }

        static string FindAnimation(Spine.SkeletonData data, params string[] preferredNames)
        {
            if (data == null)
                return null;
            foreach (string name in preferredNames)
                if (data.FindAnimation(name) != null)
                    return name;
            return data.Animations.Count > 0 ? data.Animations.Items[0].Name : null;
        }

        static string FindOptionalAnimation(Spine.SkeletonData data, params string[] preferredNames)
        {
            if (data == null)
                return null;
            foreach (string name in preferredNames)
                if (!string.IsNullOrEmpty(name) && data.FindAnimation(name) != null)
                    return name;
            return null;
        }

        static Sprite pixel;

        static Sprite Pixel
        {
            get
            {
                if (pixel == null)
                    pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
                return pixel;
            }
        }
    }
}
