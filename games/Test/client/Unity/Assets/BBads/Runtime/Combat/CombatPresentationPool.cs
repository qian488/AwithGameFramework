using System;
using System.Collections.Generic;
using System.Globalization;
using BBads.Data;
using Spine;
using Spine.Unity;
using TMPro;
using UnityEngine;

namespace BBads.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatPresentationPool : MonoBehaviour
    {
        [SerializeField] Transform projectileRoot;
        [SerializeField] Transform hitEffectRoot;
        [SerializeField, Min(0)] int projectilePrewarmCount = 12;
        [SerializeField, Min(0)] int hitEffectPrewarmCount = 12;
        [SerializeField, Min(0)] int damagePopupPrewarmCount = 6;
        [SerializeField, Min(0)] int summonBurstPrewarmCount = 4;
        readonly List<CombatProjectile> projectiles = new List<CombatProjectile>();
        readonly List<CombatHitEffectView> hitEffects = new List<CombatHitEffectView>();
        readonly List<FloatingDamagePopup> damagePopups = new List<FloatingDamagePopup>();
        readonly List<SummonBurstView> summonBursts = new List<SummonBurstView>();
        readonly Dictionary<string, Sprite> spriteCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, SkeletonDataAsset> hitEffectCache =
            new Dictionary<string, SkeletonDataAsset>(StringComparer.OrdinalIgnoreCase);
        Transform popupRoot;
        Transform burstRoot;
        BBadsBattleClock clock;
        int projectileRents;
        int projectileReturns;
        int peakProjectiles;
        static Sprite ringSprite;

        internal float Delta => clock != null ? clock.Delta : Time.deltaTime;
        internal BBadsBattleClock Clock => clock;
        public (int Created, int Rents, int Returns, int Active, int Idle, int Peak) ProjectileCounts
        {
            get
            {
                int active = projectileRents - projectileReturns;
                return (projectiles.Count, projectileRents, projectileReturns, active, projectiles.Count - active, peakProjectiles);
            }
        }

        internal void SetClock(BBadsBattleClock value) => clock = value;

        internal void PrewarmCatalogAssets(UnitCatalog units, AttackProfileCatalog attackProfiles)
        {
            if (units != null)
            {
                IReadOnlyList<UnitDefinition> entries = units.Entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    UnitDefinition unit = entries[i];
                    if (unit == null)
                        continue;
                    if (!string.IsNullOrWhiteSpace(unit.hitEffectResourcePath))
                        LoadHitEffect(unit.hitEffectResourcePath);
                    if (!string.IsNullOrWhiteSpace(unit.deathEffectResourcePath))
                        LoadHitEffect(unit.deathEffectResourcePath);
                }
            }

            if (attackProfiles != null)
            {
                IReadOnlyList<AttackProfileDefinition> profiles = attackProfiles.Entries;
                for (int i = 0; i < profiles.Count; i++)
                {
                    AttackProfileDefinition profile = profiles[i];
                    if (profile == null)
                        continue;
                    if (!string.IsNullOrWhiteSpace(profile.projectileResourcePath))
                        LoadProjectileSprite(profile.projectileResourcePath);
                    if (!string.IsNullOrWhiteSpace(profile.castEffectResourcePath))
                        LoadHitEffect(profile.castEffectResourcePath);
                    if (!string.IsNullOrWhiteSpace(profile.hitEffectResourcePath))
                        LoadHitEffect(profile.hitEffectResourcePath);
                }
            }
        }

        void Awake()
        {
            if (projectileRoot == null)
                projectileRoot = transform;
            if (hitEffectRoot == null)
                hitEffectRoot = transform;
            for (int i = 0; i < projectilePrewarmCount; i++)
                CreateProjectile();
            for (int i = 0; i < hitEffectPrewarmCount; i++)
                CreateHitEffect();
            for (int i = 0; i < damagePopupPrewarmCount; i++)
                CreateDamagePopup();
            if (summonBurstPrewarmCount > 0)
            {
                ResolveRingSprite();
                for (int i = 0; i < summonBurstPrewarmCount; i++)
                    CreateSummonBurst();
            }
        }

        public bool LaunchProjectile(
            UnitDefinition definition,
            AttackProfileDefinition attackProfile,
            CombatWorld world,
            ICombatTarget target,
            Vector2 startPosition)
        {
            if (definition == null || attackProfile == null || world == null || target == null ||
                string.IsNullOrWhiteSpace(attackProfile.projectileResourcePath))
                return false;

            Sprite sprite = LoadProjectileSprite(attackProfile.projectileResourcePath);
            if (sprite == null)
            {
                Debug.LogWarning(
                    $"Projectile sprite not found at Resources/{attackProfile.projectileResourcePath}.",
                    this);
                return false;
            }

            CombatProjectile projectile = AcquireProjectile();
            projectile.Launch(
                this,
                sprite,
                world,
                target,
                definition.camp,
                Mathf.Max(0f, definition.attack),
                Mathf.Max(0f, definition.aoeRange),
                attackProfile,
                startPosition,
                attackProfile.projectileSpeed);
            projectileRents++;
            peakProjectiles = Mathf.Max(peakProjectiles, projectileRents - projectileReturns);
            return true;
        }

        public void SpawnCastEffect(AttackProfileDefinition attackProfile, Vector2 position)
        {
            if (attackProfile == null)
                return;
            SpawnSpineEffect(
                attackProfile.castEffectResourcePath,
                position,
                attackProfile.castEffectScale,
                false,
                "Cast effect");
        }

        public void SpawnHitEffect(
            string resourcePath,
            Vector2 position,
            float scale = 1f,
            bool randomizeRotation = true)
        {
            SpawnSpineEffect(resourcePath, position, scale, randomizeRotation, "Hit effect");
        }

        public void SpawnDeathEffect(UnitDefinition definition, Vector2 position)
        {
            if (definition == null)
                return;
            SpawnSpineEffect(
                definition.deathEffectResourcePath,
                position,
                Mathf.Max(0.1f, definition.deathEffectScale),
                false,
                "Death effect");
        }

        public void SpawnDamageNumber(Vector2 position, float amount, bool isPlayerDamaged, bool isCrit = false, bool isBaseHit = false)
        {
            if (amount <= 0.05f)
                return;
            FloatingDamagePopup popup = AcquireDamagePopup();
            if (popup == null)
                return;
            popup.Show(this, position, amount, isPlayerDamaged, isCrit, isBaseHit);
        }

        public void SpawnSummonBurst(Vector2 position, UnitCamp camp)
        {
            SummonBurstView burst = AcquireSummonBurst();
            if (burst == null)
                return;
            Color color = camp == UnitCamp.Player
                ? new Color(0.38f, 0.90f, 1.0f, 0.92f)
                : new Color(1.0f, 0.42f, 0.36f, 0.85f);
            burst.Play(this, ResolveRingSprite(), position, color);
        }

        void SpawnSpineEffect(
            string resourcePath,
            Vector2 position,
            float scale,
            bool randomizeRotation,
            string effectLabel)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return;
            SkeletonDataAsset asset = LoadHitEffect(resourcePath);
            if (asset == null)
            {
                Debug.LogWarning($"{effectLabel} not found at Resources/{resourcePath}.", this);
                return;
            }

            CombatHitEffectView view = AcquireHitEffect();
            if (!view.Play(this, asset, position, Mathf.Max(0.1f, scale), randomizeRotation))
                ReleaseHitEffect(view);
        }

        internal void ReleaseProjectile(CombatProjectile projectile)
        {
            if (projectile == null || !projectile.gameObject.activeSelf)
                return;
            projectileReturns++;
            projectile.gameObject.SetActive(false);
            projectile.transform.SetParent(projectileRoot, false);
        }

        internal void ReleaseHitEffect(CombatHitEffectView effect)
        {
            if (effect == null)
                return;
            effect.gameObject.SetActive(false);
            effect.transform.SetParent(hitEffectRoot, false);
        }

        internal void ReleaseDamagePopup(FloatingDamagePopup popup)
        {
            if (popup == null)
                return;
            popup.gameObject.SetActive(false);
            if (popupRoot != null)
                popup.transform.SetParent(popupRoot, false);
        }

        internal void ReleaseSummonBurst(SummonBurstView burst)
        {
            if (burst == null)
                return;
            burst.gameObject.SetActive(false);
            if (burstRoot != null)
                burst.transform.SetParent(burstRoot, false);
        }

        internal void ResetBattle()
        {
            foreach (CombatProjectile projectile in projectiles)
                ReleaseProjectile(projectile);
            foreach (CombatHitEffectView hitEffect in hitEffects)
                ReleaseHitEffect(hitEffect);
            foreach (FloatingDamagePopup popup in damagePopups)
                ReleaseDamagePopup(popup);
            foreach (SummonBurstView burst in summonBursts)
                ReleaseSummonBurst(burst);
        }

        CombatProjectile AcquireProjectile()
        {
            for (int i = 0; i < projectiles.Count; i++)
                if (projectiles[i] != null && !projectiles[i].gameObject.activeSelf)
                    return projectiles[i];
            return CreateProjectile();
        }

        CombatHitEffectView AcquireHitEffect()
        {
            for (int i = 0; i < hitEffects.Count; i++)
                if (hitEffects[i] != null && !hitEffects[i].gameObject.activeSelf)
                    return hitEffects[i];
            return CreateHitEffect();
        }

        FloatingDamagePopup AcquireDamagePopup()
        {
            for (int i = 0; i < damagePopups.Count; i++)
                if (damagePopups[i] != null && !damagePopups[i].gameObject.activeSelf)
                    return damagePopups[i];
            if (damagePopups.Count >= 32)
                return damagePopups[0];
            return CreateDamagePopup();
        }

        SummonBurstView AcquireSummonBurst()
        {
            for (int i = 0; i < summonBursts.Count; i++)
                if (summonBursts[i] != null && !summonBursts[i].gameObject.activeSelf)
                    return summonBursts[i];
            if (summonBursts.Count >= 16)
                return summonBursts[0];
            return CreateSummonBurst();
        }

        CombatProjectile CreateProjectile()
        {
            var go = new GameObject($"Projectile_{projectiles.Count:00}");
            go.transform.SetParent(projectileRoot, false);
            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = "battleCharacter";
            renderer.sortingOrder = 250000;
            CombatProjectile projectile = go.AddComponent<CombatProjectile>();
            projectile.SetRenderer(renderer);
            projectiles.Add(projectile);
            go.SetActive(false);
            return projectile;
        }

        CombatHitEffectView CreateHitEffect()
        {
            var go = new GameObject($"HitEffect_{hitEffects.Count:00}");
            go.transform.SetParent(hitEffectRoot, false);
            CombatHitEffectView effect = go.AddComponent<CombatHitEffectView>();
            hitEffects.Add(effect);
            go.SetActive(false);
            return effect;
        }

        FloatingDamagePopup CreateDamagePopup()
        {
            if (popupRoot == null)
            {
                popupRoot = new GameObject("DamagePopups").transform;
                popupRoot.SetParent(transform, false);
            }
            var go = new GameObject($"DamagePopup_{damagePopups.Count:00}");
            go.transform.SetParent(popupRoot, false);
            FloatingDamagePopup popup = go.AddComponent<FloatingDamagePopup>();
            popup.PrewarmLabel();
            damagePopups.Add(popup);
            go.SetActive(false);
            return popup;
        }

        SummonBurstView CreateSummonBurst()
        {
            if (burstRoot == null)
            {
                burstRoot = new GameObject("SummonBursts").transform;
                burstRoot.SetParent(transform, false);
            }
            var go = new GameObject($"SummonBurst_{summonBursts.Count:00}");
            go.transform.SetParent(burstRoot, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = "battleCharacter";
            sr.sortingOrder = 95000;
            SummonBurstView burst = go.AddComponent<SummonBurstView>();
            burst.SetRenderer(sr);
            summonBursts.Add(burst);
            go.SetActive(false);
            return burst;
        }

        static Sprite ResolveRingSprite()
        {
            if (ringSprite != null)
                return ringSprite;

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BBadsSummonRing",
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
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.16f);
                    float glow = Mathf.Clamp01(1f - r) * 0.22f;
                    float alpha = Mathf.Clamp01(ring * ring + glow);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            ringSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return ringSprite;
        }

        Sprite LoadProjectileSprite(string path)
        {
            string key = path.Trim();
            if (spriteCache.TryGetValue(key, out Sprite cached))
                return cached;
            Sprite sprite = Resources.Load<Sprite>(BBadsResource.Key(key));
            if (sprite == null)
            {
                Sprite[] sprites = Resources.LoadAll<Sprite>(BBadsResource.Key(key));
                if (sprites != null && sprites.Length > 0)
                    sprite = sprites[0];
            }
            spriteCache[key] = sprite;
            return sprite;
        }

        SkeletonDataAsset LoadHitEffect(string path)
        {
            string key = path.Trim();
            if (hitEffectCache.TryGetValue(key, out SkeletonDataAsset cached))
                return cached;
            SkeletonDataAsset[] assets = Resources.LoadAll<SkeletonDataAsset>(BBadsResource.Key(key));
            SkeletonDataAsset asset = assets != null && assets.Length > 0 ? assets[0] : null;
            hitEffectCache[key] = asset;
            return asset;
        }

        void OnDestroy()
        {
            foreach (var projectile in projectiles)
                if (projectile != null) Destroy(projectile.gameObject);
            foreach (var hitEffect in hitEffects)
                if (hitEffect != null) Destroy(hitEffect.gameObject);
            foreach (var popup in damagePopups)
                if (popup != null) Destroy(popup.gameObject);
            foreach (var burst in summonBursts)
                if (burst != null) Destroy(burst.gameObject);
            if (popupRoot != null) Destroy(popupRoot.gameObject);
            if (burstRoot != null) Destroy(burstRoot.gameObject);
            projectiles.Clear();
            hitEffects.Clear();
            damagePopups.Clear();
            summonBursts.Clear();
            spriteCache.Clear();
            hitEffectCache.Clear();
            projectileReturns = projectileRents;
        }
    }

    public sealed class CombatProjectile : MonoBehaviour
    {
        readonly List<CombatActor> areaTargets = new List<CombatActor>();
        CombatPresentationPool owner;
        CombatWorld world;
        ICombatTarget target;
        CombatActor targetActor;
        uint targetSpawnVersion;
        UnitCamp sourceCamp;
        SpriteRenderer spriteRenderer;
        string hitEffectResourcePath;
        Vector2 hitEffectOffset;
        ProjectileTrajectory trajectory;
        Vector2 launchPosition;
        Vector2 lastTargetPosition;
        Vector2 travelDirection;
        float damage;
        float aoeRange;
        float speed;
        float visualScale;
        float arcHeight;
        float rotationOffset;
        float hitEffectScale;
        bool randomHitRotation;
        float flightDuration;
        float flightElapsed;

        public void SetRenderer(SpriteRenderer value) => spriteRenderer = value;

        public void Launch(
            CombatPresentationPool valueOwner,
            Sprite sprite,
            CombatWorld valueWorld,
            ICombatTarget valueTarget,
            UnitCamp valueSourceCamp,
            float valueDamage,
            float valueAoeRange,
            AttackProfileDefinition attackProfile,
            Vector2 startPosition,
            float valueSpeed)
        {
            owner = valueOwner;
            world = valueWorld;
            target = valueTarget;
            targetActor = valueTarget as CombatActor;
            targetSpawnVersion = targetActor != null ? targetActor.SpawnVersion : 0;
            sourceCamp = valueSourceCamp;
            damage = valueDamage;
            aoeRange = valueAoeRange;
            hitEffectResourcePath = attackProfile?.hitEffectResourcePath;
            hitEffectOffset = attackProfile?.hitEffectOffset ?? Vector2.zero;
            hitEffectScale = Mathf.Max(0.01f, attackProfile?.hitEffectScale ?? 1f);
            randomHitRotation = attackProfile?.randomHitRotation ?? true;
            trajectory = attackProfile?.projectileTrajectory ?? ProjectileTrajectory.Homing;
            speed = Mathf.Max(0.1f, valueSpeed);
            visualScale = Mathf.Max(0.01f, attackProfile?.projectileScale ?? 1f);
            arcHeight = Mathf.Max(0f, attackProfile?.projectileArcHeight ?? 0f);
            rotationOffset = attackProfile?.projectileRotationOffset ?? 0f;
            launchPosition = startPosition;
            lastTargetPosition = target.Position;
            travelDirection = (lastTargetPosition - startPosition).normalized;
            flightDuration = Mathf.Max(0.01f, Vector2.Distance(startPosition, lastTargetPosition) / speed);
            flightElapsed = 0f;
            transform.position = new Vector3(startPosition.x, startPosition.y, 0f);
            transform.localScale = Vector3.one * (0.55f * visualScale);
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
            spriteRenderer.sprite = sprite;
            spriteRenderer.color = Color.white;
            gameObject.SetActive(true);
            RefreshRotation();
        }

        void Update()
        {
            if (owner == null || world == null)
            {
                owner?.ReleaseProjectile(this);
                return;
            }
            float deltaTime = owner.Delta;
            if (deltaTime <= 0f)
                return;

            if (trajectory == ProjectileTrajectory.Homing &&
                HasLiveTarget())
                lastTargetPosition = target.Position;

            if (trajectory == ProjectileTrajectory.Arc)
            {
                UpdateArcFlight(deltaTime);
                return;
            }

            Vector2 current = transform.position;
            Vector2 delta = lastTargetPosition - current;
            float step = speed * deltaTime;
            if (delta.sqrMagnitude <= step * step || delta.sqrMagnitude <= 0.0001f)
            {
                Impact(lastTargetPosition);
                return;
            }

            travelDirection = delta.normalized;
            Vector2 next = current + travelDirection * step;
            transform.position = new Vector3(next.x, next.y, transform.position.z);
            RefreshRotation();
        }

        void UpdateArcFlight(float deltaTime)
        {
            flightElapsed += deltaTime;
            float normalized = Mathf.Clamp01(flightElapsed / flightDuration);
            Vector2 previous = transform.position;
            Vector2 next = Vector2.Lerp(launchPosition, lastTargetPosition, normalized);
            next.y += 4f * arcHeight * normalized * (1f - normalized);
            travelDirection = next - previous;
            if (travelDirection.sqrMagnitude > 0.0001f)
                travelDirection.Normalize();
            transform.position = new Vector3(next.x, next.y, transform.position.z);
            RefreshRotation();
            if (normalized >= 1f)
                Impact(lastTargetPosition);
        }

        void Impact(Vector2 point)
        {
            bool baseTarget = target is PlayerBase && HasLiveTarget();
            if (baseTarget)
                ApplyDamage(target, damage, travelDirection);

            if (aoeRange > 0f)
            {
                world.CollectOpponentsInRange(sourceCamp, point, aoeRange, areaTargets);
                for (int i = 0; i < areaTargets.Count; i++)
                    ApplyDamage(areaTargets[i], damage, travelDirection);
                areaTargets.Clear();
            }
            else if (!baseTarget && HasLiveTarget())
            {
                ApplyDamage(target, damage, travelDirection);
            }

            float effectScale = (aoeRange > 0f ? Mathf.Max(0.75f, aoeRange) : 0.65f) * hitEffectScale;
            Vector2 orientedOffset = hitEffectOffset;
            if (travelDirection.x < -0.01f)
                orientedOffset.x = -orientedOffset.x;
            owner.SpawnHitEffect(
                hitEffectResourcePath,
                point + orientedOffset,
                effectScale,
                randomHitRotation);
            owner.ReleaseProjectile(this);
        }

        bool HasLiveTarget()
        {
            if (target is UnityEngine.Object nativeTarget && nativeTarget == null)
                return false;
            return target != null && target.IsAlive && target.Camp != sourceCamp &&
                (targetActor == null || targetActor.SpawnVersion == targetSpawnVersion);
        }

        void RefreshRotation()
        {
            if (travelDirection.sqrMagnitude <= 0.0001f)
                return;
            float angle = Mathf.Atan2(travelDirection.y, travelDirection.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle + rotationOffset);
        }

        static void ApplyDamage(ICombatTarget value, float amount, Vector2 direction)
        {
            if (value is CombatActor actor)
                actor.ReceiveDamage(amount, direction);
            else
                value?.ReceiveDamage(amount);
        }

        void OnDisable()
        {
            target = null;
            targetActor = null;
            world = null;
            owner = null;
            areaTargets.Clear();
            if (spriteRenderer != null)
                spriteRenderer.sprite = null;
        }
    }

    [DefaultExecutionOrder(-90)]
    public sealed class CombatHitEffectView : MonoBehaviour
    {
        CombatPresentationPool owner;
        SkeletonAnimation skeletonAnimation;
        Renderer cachedRenderer;
        SkeletonDataAsset initializedAsset;
        float remaining;

        public bool Play(
            CombatPresentationPool valueOwner,
            SkeletonDataAsset asset,
            Vector2 position,
            float scale,
            bool randomizeRotation)
        {
            if (valueOwner == null || asset == null)
                return false;
            owner = valueOwner;
            bool needsInit = false;
            if (skeletonAnimation == null)
            {
                skeletonAnimation = SkeletonAnimation.AddToGameObject(gameObject, asset, true);
                needsInit = true;
            }
            else if (initializedAsset != asset || !skeletonAnimation.valid)
            {
                skeletonAnimation.skeletonDataAsset = asset;
                needsInit = true;
            }

            transform.position = new Vector3(position.x, position.y, 0f);
            transform.rotation = randomizeRotation
                ? Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f))
                : Quaternion.identity;
            transform.localScale = Vector3.one * scale;
            gameObject.SetActive(true);
            if (needsInit)
            {
                skeletonAnimation.Initialize(true, true);
                initializedAsset = asset;
            }
            else if (skeletonAnimation.Skeleton != null && skeletonAnimation.AnimationState != null)
            {
                skeletonAnimation.AnimationState.ClearTracks();
                skeletonAnimation.Skeleton.SetToSetupPose();
            }

            if (cachedRenderer == null)
                cachedRenderer = skeletonAnimation.GetComponent<Renderer>();
            if (cachedRenderer != null)
            {
                cachedRenderer.sortingLayerName = "battleCharacter";
                cachedRenderer.sortingOrder = 300000;
            }

            SkeletonData data = asset.GetSkeletonData(false);
            Spine.Animation animation = data != null ? data.FindAnimation("Start") : null;
            if (animation == null && data != null && data.Animations.Count > 0)
                animation = data.Animations.Items[0];
            if (animation == null)
                return false;
            skeletonAnimation.AnimationState.SetAnimation(0, animation, false);
            remaining = Mathf.Max(0.12f, animation.Duration);
            return true;
        }

        void Update()
        {
            if (owner == null)
                return;
            var clock = owner.Clock;
            if (skeletonAnimation != null && clock != null)
            {
                skeletonAnimation.UnscaledTime = true;
                skeletonAnimation.timeScale = clock.EffectivePlaybackSpeed;
            }
            remaining -= owner.Delta;
            if (remaining <= 0f)
                owner.ReleaseHitEffect(this);
        }
    }

    public sealed class FloatingDamagePopup : MonoBehaviour
    {
        static Font cachedPopupFont;

        CombatPresentationPool owner;
        TextMesh labelText;
        Color baseColor = Color.white;
        Vector3 startPos;
        Vector2 drift;
        float elapsed;
        float duration = 0.58f;
        float baseScale = 1f;

        internal void PrewarmLabel() => EnsureLabel();

        void EnsureLabel()
        {
            if (labelText != null)
                return;

            labelText = gameObject.AddComponent<TextMesh>();
            if (cachedPopupFont == null)
                cachedPopupFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (cachedPopupFont != null)
                labelText.font = cachedPopupFont;
            labelText.anchor = TextAnchor.MiddleCenter;
            labelText.alignment = TextAlignment.Center;
            labelText.fontStyle = FontStyle.Bold;
            labelText.characterSize = 0.08f;
            labelText.fontSize = 36;
            MeshRenderer renderer = labelText.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (cachedPopupFont != null && cachedPopupFont.material != null)
                    renderer.sharedMaterial = cachedPopupFont.material;
                renderer.sortingLayerName = "ui";
                renderer.sortingOrder = 260000;
            }
        }

        public void Show(
            CombatPresentationPool valueOwner,
            Vector2 position,
            float amount,
            bool isPlayerDamaged,
            bool isCrit,
            bool isBaseHit)
        {
            owner = valueOwner;
            EnsureLabel();
            int rounded = Mathf.Max(1, Mathf.RoundToInt(amount));
            string formatted = isBaseHit
                ? $"-{rounded.ToString(CultureInfo.InvariantCulture)}"
                : (isCrit
                    ? $"{rounded.ToString(CultureInfo.InvariantCulture)}!"
                    : rounded.ToString(CultureInfo.InvariantCulture));

            if (isBaseHit)
                baseColor = new Color(1.0f, 0.28f, 0.28f, 1f);
            else if (isPlayerDamaged)
                baseColor = new Color(1.0f, 0.48f, 0.42f, 1f);
            else if (isCrit)
                baseColor = new Color(1.0f, 0.78f, 0.20f, 1f);
            else
                baseColor = new Color(1.0f, 0.97f, 0.85f, 1f);

            baseScale = isBaseHit ? 1.25f : (isCrit ? 1.18f : 0.92f);
            duration = isBaseHit ? 0.72f : (isCrit ? 0.65f : 0.54f);
            elapsed = 0f;
            float jitterX = UnityEngine.Random.Range(-0.14f, 0.14f);
            startPos = new Vector3(position.x + jitterX, position.y, -0.05f);
            drift = new Vector2(jitterX * 0.45f, isBaseHit ? 0.72f : 0.56f);
            transform.position = startPos;
            transform.localScale = Vector3.one * (baseScale * 0.75f);

            if (labelText != null)
            {
                labelText.text = formatted;
                labelText.color = baseColor;
            }

            gameObject.SetActive(true);
        }

        void Update()
        {
            if (owner == null)
                return;
            float delta = owner.Delta;
            if (delta <= 0f)
                return;
            elapsed += delta;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            float rise = 1f - Mathf.Pow(1f - t, 2.2f);
            transform.position = startPos + new Vector3(drift.x * t, drift.y * rise, 0f);
            float pop = t < 0.22f
                ? Mathf.Lerp(0.75f, 1.22f, t / 0.22f)
                : Mathf.Lerp(1.22f, 0.95f, (t - 0.22f) / 0.78f);
            transform.localScale = Vector3.one * (baseScale * pop);

            Color c = baseColor;
            c.a = t < 0.55f ? 1f : Mathf.Clamp01(1f - (t - 0.55f) / 0.45f);
            if (labelText != null)
                labelText.color = c;

            if (t >= 1f)
                owner.ReleaseDamagePopup(this);
        }
    }

    public sealed class SummonBurstView : MonoBehaviour
    {
        CombatPresentationPool owner;
        SpriteRenderer spriteRenderer;
        Color baseColor = Color.cyan;
        float elapsed;
        float duration = 0.34f;

        public void SetRenderer(SpriteRenderer value) => spriteRenderer = value;

        public void Play(CombatPresentationPool valueOwner, Sprite ring, Vector2 position, Color color)
        {
            owner = valueOwner;
            baseColor = color;
            elapsed = 0f;
            duration = 0.34f;
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
            spriteRenderer.sprite = ring;
            spriteRenderer.color = color;
            transform.position = new Vector3(position.x, position.y, 0f);
            transform.localScale = Vector3.one * 0.22f;
            gameObject.SetActive(true);
        }

        void Update()
        {
            if (owner == null)
                return;
            float delta = owner.Delta;
            if (delta <= 0f)
                return;
            elapsed += delta;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.22f, 1.05f, eased);
            if (spriteRenderer != null)
            {
                Color c = baseColor;
                c.a = baseColor.a * (1f - t);
                spriteRenderer.color = c;
            }
            if (t >= 1f)
                owner.ReleaseSummonBurst(this);
        }
    }
}
