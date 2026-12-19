using System;
using System.Collections.Generic;
using AwithGameFrame.Unity.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BBads.Audio
{
    /// <summary>
    /// Scene-scoped, cooldown-throttled audio coordinator for BBads combat and backpack interactions.
    /// Wraps <see cref="UnityUiSoundPlayer"/> and guarantees zero AudioSource leaks on disable/destroy/teardown.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BBadsBattleAudio : MonoBehaviour
    {
        public const string PickupClipKey = "Audio/Generated/ui_confirm";
        public const string SnapClipKey = "Audio/Generated/shop_buy";
        public const string MergeClipKey = "Audio/Generated/synergy_unlock";
        public const string InvalidDropClipKey = "Audio/Generated/ui_cancel";
        public const string FishChargeClipKey = "Audio/Generated/shop_reroll";
        public const string SummonClipKey = "Audio/Generated/ui_confirm";
        public const string HitClipKey = "Audio/Generated/deflect_clang";
        public const string BaseAlarmClipKey = "Audio/Generated/ui_cancel";
        public const string VictoryClipKey = "Audio/Generated/victory_fanfare";
        public const string DefeatClipKey = "Audio/Generated/ui_cancel";

        static readonly Dictionary<int, BBadsBattleAudio> SceneInstances = new Dictionary<int, BBadsBattleAudio>();

        readonly Dictionary<string, float> lastPlayedByEvent = new Dictionary<string, float>(StringComparer.Ordinal);
        UnityUiSoundPlayer soundPlayer;
        bool isDestroyed;

        public bool HasActiveSources => soundPlayer != null && soundPlayer.HasActiveSources;

        public static BBadsBattleAudio FindForScene(Scene scene)
        {
            if (!scene.IsValid())
                return null;
            if (SceneInstances.TryGetValue(scene.handle, out BBadsBattleAudio cached) && cached != null)
                return cached;
            return null;
        }

        void Awake()
        {
            RegisterSceneInstance();
        }

        void OnEnable()
        {
            RegisterSceneInstance();
        }

        void OnDisable()
        {
            ReleaseSources();
        }

        void OnDestroy()
        {
            isDestroyed = true;
            UnregisterSceneInstance();
            DisposePlayer();
        }

        public bool PlayPickup() => PlayThrottled("pickup", PickupClipKey, 0.38f, 0.06f);
        public bool PlaySnap() => PlayThrottled("snap", SnapClipKey, 0.52f, 0.06f);
        public bool PlayMerge() => PlayThrottled("merge", MergeClipKey, 0.72f, 0.08f);
        public bool PlayInvalidDrop() => PlayThrottled("invalid_drop", InvalidDropClipKey, 0.54f, 0.08f);
        public bool PlayFishCharge() => PlayThrottled("fish_charge", FishChargeClipKey, 0.24f, 0.09f);
        public bool PlaySummon() => PlayThrottled("summon", SummonClipKey, 0.48f, 0.08f);
        public bool PlayHit() => PlayThrottled("hit", HitClipKey, 0.22f, 0.085f);
        public bool PlayBaseAlarm() => PlayThrottled("base_alarm", BaseAlarmClipKey, 0.68f, 0.22f);
        public bool PlayVictory() => PlayThrottled("victory", VictoryClipKey, 0.78f, 0.20f);
        public bool PlayDefeat() => PlayThrottled("defeat", DefeatClipKey, 0.72f, 0.20f);

        public bool PlayThrottled(string eventKey, string resourceKey, float volume = 0.65f, float cooldownSeconds = 0.075f)
        {
            if (isDestroyed || !isActiveAndEnabled || string.IsNullOrWhiteSpace(eventKey) || string.IsNullOrWhiteSpace(resourceKey))
                return false;

            float now = Time.unscaledTime;
            float safeCooldown = Mathf.Clamp(cooldownSeconds, 0f, 5f);
            if (safeCooldown > 0f &&
                lastPlayedByEvent.TryGetValue(eventKey, out float lastTime) &&
                now - lastTime < safeCooldown)
            {
                return false;
            }

            if (soundPlayer == null)
                soundPlayer = new UnityUiSoundPlayer(transform);

            if (!soundPlayer.PlayOneShot(resourceKey, volume))
                return false;

            lastPlayedByEvent[eventKey] = now;
            return true;
        }

        public void ReleaseSources()
        {
            soundPlayer?.ReleaseSources();
            lastPlayedByEvent.Clear();
        }

        void DisposePlayer()
        {
            if (soundPlayer != null)
            {
                soundPlayer.Dispose();
                soundPlayer = null;
            }
            lastPlayedByEvent.Clear();
        }

        void RegisterSceneInstance()
        {
            Scene scene = gameObject.scene;
            if (scene.IsValid())
                SceneInstances[scene.handle] = this;
        }

        void UnregisterSceneInstance()
        {
            Scene scene = gameObject.scene;
            if (scene.IsValid() &&
                SceneInstances.TryGetValue(scene.handle, out BBadsBattleAudio current) &&
                ReferenceEquals(current, this))
            {
                SceneInstances.Remove(scene.handle);
            }
        }
    }
}
