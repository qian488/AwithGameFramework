using System;
using AwithGameFrame.Unity.Presentation;
using BBads.Audio;
using BBads.Data;
using Test.Domain.BBads;
using UnityEngine;

namespace BBads.Combat
{
    public sealed class PlayerBase : MonoBehaviour, ICombatTarget
    {
        [SerializeField, Min(1f)] float maxHealth = 1000f;
        [SerializeField] BoxCollider2D hitBox;
        [SerializeField] Vector2 attackPointOffset = new Vector2(0.25f, 0f);
        [SerializeField] BaseHealthBarView healthBar;
        [SerializeField] bool alwaysShowHealthBar = true;
        float baseMaxHealth;
        float currentHealth;

        readonly UnityFeedbackRig feedbackRig = new UnityFeedbackRig();
        CombatPresentationPool presentationPool;
        SpriteRenderer[] baseRenderers;
        Color[] baseRendererColors;
        Camera shakenCamera;
        Vector3 appliedCameraOffset;
        float hitFlashRemaining;
        const float HitFlashDuration = 0.16f;

        public event Action<float, float> HealthChanged;
        public event Action Destroyed;

        public UnitCamp Camp => UnitCamp.Player;
        public Vector2 Position => transform.TransformPoint(attackPointOffset);
        public bool IsAlive => currentHealth > 0f;
        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;
        public float HealthRatio => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;

        internal void SetPresentationPool(CombatPresentationPool pool) => presentationPool = pool;

        void Awake()
        {
            baseMaxHealth = Mathf.Max(1f, maxHealth);
            hitBox ??= GetComponent<BoxCollider2D>();
            healthBar ??= GetComponentInChildren<BaseHealthBarView>(true);
            baseRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            baseRendererColors = new Color[baseRenderers.Length];
            for (int i = 0; i < baseRenderers.Length; i++)
                baseRendererColors[i] = baseRenderers[i] != null ? baseRenderers[i].color : Color.white;
            if (hitBox == null)
                Debug.LogError("PlayerBase requires a BoxCollider2D hit box.", this);
            if (healthBar == null)
                Debug.LogError("PlayerBase requires a BaseHealthBarView child.", this);
            ResetHealth();
        }

        void Update()
        {
            if (hitFlashRemaining > 0f)
            {
                hitFlashRemaining = Mathf.Max(0f, hitFlashRemaining - Time.unscaledDeltaTime);
                float t = hitFlashRemaining / HitFlashDuration;
                ApplyBaseFlash(t);
            }

            if (feedbackRig.Shake > 0.0001f || appliedCameraOffset.sqrMagnitude > 0f)
            {
                feedbackRig.Step(Time.unscaledDeltaTime, shakeDecay: 3.4f);
                UpdateCameraShake();
            }
        }

        void OnDisable()
        {
            ResetCameraShake();
            hitFlashRemaining = 0f;
            ApplyBaseFlash(0f);
            feedbackRig.Reset();
        }

        void OnDestroy()
        {
            ResetCameraShake();
        }

        public void ResetHealth()
        {
            currentHealth = maxHealth;
            hitFlashRemaining = 0f;
            ApplyBaseFlash(0f);
            ResetCameraShake();
            feedbackRig.Reset();
            HealthChanged?.Invoke(currentHealth, maxHealth);
            healthBar?.SetValue(currentHealth, maxHealth);
            healthBar?.SetVisible(alwaysShowHealthBar);
        }

        public void ApplyCampaignHullBonus(float effectiveHullMax, float baselineHull = 100f, bool refillHealth = true)
        {
            if (baseMaxHealth <= 0f)
                baseMaxHealth = Mathf.Max(1f, maxHealth);

            float safeBaseline = baselineHull > 0f && !float.IsNaN(baselineHull) && !float.IsInfinity(baselineHull) ? baselineHull : 100f;
            float safeEffective = effectiveHullMax > 0f && !float.IsNaN(effectiveHullMax) && !float.IsInfinity(effectiveHullMax) ? effectiveHullMax : safeBaseline;
            float scale = Mathf.Max(0.1f, safeEffective / safeBaseline);
            float previousMax = Mathf.Max(1f, maxHealth);
            maxHealth = Mathf.Max(1f, Mathf.Round(baseMaxHealth * scale));

            if (refillHealth)
            {
                currentHealth = maxHealth;
            }
            else if (currentHealth > 0f)
            {
                float ratio = Mathf.Clamp01(currentHealth / previousMax);
                currentHealth = Mathf.Clamp(maxHealth * ratio, 1f, maxHealth);
            }

            HealthChanged?.Invoke(currentHealth, maxHealth);
            healthBar?.SetValue(currentHealth, maxHealth);
            healthBar?.SetVisible(alwaysShowHealthBar || currentHealth < maxHealth);
        }

        public void ReceiveDamage(float amount)
        {
            if (!IsAlive || amount <= 0f)
                return;
            var damage = BBadsCombatRules.ApplyDamage(currentHealth, amount);
            currentHealth = damage.RemainingHealth;
            TriggerBaseHitFeedback(amount, damage.Defeated);
            HealthChanged?.Invoke(currentHealth, maxHealth);
            healthBar?.SetValue(currentHealth, maxHealth);
            if (currentHealth > 0f)
                healthBar?.SetVisible(true);
            if (damage.Defeated)
                Destroyed?.Invoke();
        }

        void TriggerBaseHitFeedback(float amount, bool defeated)
        {
            hitFlashRemaining = HitFlashDuration;
            ApplyBaseFlash(1f);
            healthBar?.PlayHitPunch();
            feedbackRig.TriggerShake(defeated ? 0.85f : 0.48f);
            UpdateCameraShake();

            if (presentationPool == null)
                presentationPool = FindPresentationPool();
            presentationPool?.SpawnDamageNumber(
                Position + Vector2.up * 0.45f,
                amount,
                isPlayerDamaged: true,
                isCrit: defeated,
                isBaseHit: true);
            BBadsBattleAudio.FindForScene(gameObject.scene)?.PlayBaseAlarm();
        }

        void ApplyBaseFlash(float intensity)
        {
            if (baseRenderers == null)
                return;
            Color flash = new Color(1f, 0.35f, 0.32f, 1f);
            for (int i = 0; i < baseRenderers.Length; i++)
            {
                if (baseRenderers[i] != null)
                    baseRenderers[i].color = Color.Lerp(baseRendererColors[i], flash, Mathf.Clamp01(intensity) * 0.72f);
            }
        }

        void UpdateCameraShake()
        {
            Camera cam = ResolveSceneCamera();
            if (cam == null)
                return;
            if (shakenCamera != null && shakenCamera != cam)
                ResetCameraShake();

            shakenCamera = cam;
            Vector3 nextOffset = feedbackRig.EvaluateCameraOffset(cam.transform.rotation, amplitude: 0.14f);
            cam.transform.localPosition += nextOffset - appliedCameraOffset;
            appliedCameraOffset = nextOffset;
            if (feedbackRig.Shake <= 0.0001f)
                ResetCameraShake();
        }

        void ResetCameraShake()
        {
            if (shakenCamera != null && appliedCameraOffset.sqrMagnitude > 0f)
                shakenCamera.transform.localPosition -= appliedCameraOffset;
            appliedCameraOffset = Vector3.zero;
            shakenCamera = null;
        }

        Camera ResolveSceneCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.gameObject.scene == gameObject.scene)
                return main;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                Camera found = root.GetComponentInChildren<Camera>();
                if (found != null)
                    return found;
            }
            return null;
        }

        CombatPresentationPool FindPresentationPool()
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                CombatPresentationPool pool = root.GetComponentInChildren<CombatPresentationPool>(true);
                if (pool != null)
                    return pool;
            }
            return null;
        }

        public Vector2 ClosestPoint(Vector2 worldPosition)
        {
            return hitBox != null ? hitBox.ClosestPoint(worldPosition) : Position;
        }

        public float DistanceFrom(Vector2 worldPosition)
        {
            return Vector2.Distance(worldPosition, ClosestPoint(worldPosition));
        }

        void OnValidate()
        {
            maxHealth = Mathf.Max(1f, maxHealth);
            hitBox ??= GetComponent<BoxCollider2D>();
            healthBar ??= GetComponentInChildren<BaseHealthBarView>(true);
        }

        void OnDrawGizmosSelected()
        {
            Vector3 attackPoint = transform.TransformPoint(attackPointOffset);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(attackPoint, 0.08f);
        }
    }
}
