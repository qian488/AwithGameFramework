using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwithGameFrame.Unity.Audio
{
    /// <summary>
    /// Lightweight, zero-leak Unity UI and ambient sound player backed by Resources-loaded AudioClips.
    /// Lazily creates AudioSources only when audio is actually played and destroys them cleanly on <see cref="ReleaseSources"/> or <see cref="Dispose"/>.
    /// </summary>
    public sealed class UnityUiSoundPlayer : IDisposable
    {
        private readonly Transform _parent;
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _lastPlayedAt = new Dictionary<string, float>(StringComparer.Ordinal);
        private GameObject _host;
        private AudioSource _sfx;
        private AudioSource _ambient;
        private float _effectsGain = 1f;
        private float _ambientGain = 1f;
        private float _ambientBaseVolume = 0.25f;
        private bool _muted;
        private bool _disposed;

        /// <summary>Initializes a UI sound player optionally parented under <paramref name="parent"/>.</summary>
        public UnityUiSoundPlayer(Transform parent = null)
        {
            _parent = parent;
        }

        /// <summary>Gets a value indicating whether any underlying AudioSource is currently allocated.</summary>
        public bool HasActiveSources => _host != null;

        /// <summary>Gets or sets the master one-shot SFX gain multiplier in [0, 1].</summary>
        public float EffectsGain
        {
            get => _effectsGain;
            set => _effectsGain = Mathf.Clamp01(value);
        }

        /// <summary>Gets or sets the master ambient loop gain multiplier in [0, 1].</summary>
        public float AmbientGain
        {
            get => _ambientGain;
            set
            {
                _ambientGain = Mathf.Clamp01(value);
                ApplyAmbientMix();
            }
        }

        /// <summary>Gets or sets whether all output from this player is muted.</summary>
        public bool Muted
        {
            get => _muted;
            set
            {
                _muted = value;
                ApplyAmbientMix();
            }
        }

        /// <summary>Updates effects gain, ambient gain, and mute state atomically.</summary>
        public void SetMix(float effectsGain, float ambientGain, bool muted = false)
        {
            _effectsGain = Mathf.Clamp01(effectsGain);
            _ambientGain = Mathf.Clamp01(ambientGain);
            _muted = muted;
            ApplyAmbientMix();
        }

        /// <summary>Plays a 2D one-shot AudioClip loaded from Resources at <paramref name="resourceKey"/>.</summary>
        public bool PlayOneShot(string resourceKey, float volume = 0.72f)
        {
            return PlayOneShotThrottled(resourceKey, volume, minIntervalSeconds: 0f, pitch: 1f, throttleKey: null);
        }

        /// <summary>
        /// Plays a 2D one-shot AudioClip with optional per-key cooldown throttling and pitch variation
        /// to prevent polyphony clipping during dense combat or UI interactions.
        /// </summary>
        public bool PlayOneShotThrottled(
            string resourceKey,
            float volume = 0.72f,
            float minIntervalSeconds = 0.06f,
            float pitch = 1f,
            string throttleKey = null)
        {
            if (_disposed || _muted || string.IsNullOrWhiteSpace(resourceKey) || volume <= 0f || _effectsGain <= 0f) return false;
            string effectiveKey = string.IsNullOrWhiteSpace(throttleKey) ? resourceKey : throttleKey;
            float now = Time.unscaledTime;
            if (minIntervalSeconds > 0f &&
                _lastPlayedAt.TryGetValue(effectiveKey, out float previous) &&
                now - previous < minIntervalSeconds)
            {
                return false;
            }
            AudioClip clip = ResolveClip(resourceKey);
            if (clip == null) return false;
            EnsureSources();
            _sfx.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            _sfx.PlayOneShot(clip, Mathf.Clamp01(volume * _effectsGain));
            _lastPlayedAt[effectiveKey] = now;
            return true;
        }

        /// <summary>Starts or replaces a looping 2D ambient track loaded from Resources at <paramref name="resourceKey"/>.</summary>
        public bool PlayAmbient(string resourceKey, float volume = 0.25f)
        {
            if (_disposed || string.IsNullOrWhiteSpace(resourceKey) || volume <= 0f) return false;
            AudioClip clip = ResolveClip(resourceKey);
            if (clip == null) return false;
            _ambientBaseVolume = Mathf.Clamp01(volume);
            EnsureSources();
            if (_ambient.clip == clip && _ambient.isPlaying)
            {
                ApplyAmbientMix();
                return true;
            }
            _ambient.Stop();
            _ambient.clip = clip;
            ApplyAmbientMix();
            _ambient.loop = true;
            _ambient.Play();
            return true;
        }

        /// <summary>Stops and destroys all allocated AudioSources while keeping the player reusable.</summary>
        public void ReleaseSources()
        {
            if (_sfx != null) _sfx.Stop();
            if (_ambient != null)
            {
                _ambient.Stop();
                _ambient.clip = null;
            }
            if (_host != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_host);
                else UnityEngine.Object.DestroyImmediate(_host);
                _host = null;
                _sfx = null;
                _ambient = null;
            }
            _lastPlayedAt.Clear();
        }

        private void ApplyAmbientMix()
        {
            if (_ambient == null) return;
            _ambient.volume = _muted ? 0f : Mathf.Clamp01(_ambientBaseVolume * _ambientGain);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseSources();
            _clips.Clear();
        }

        private AudioClip ResolveClip(string resourceKey)
        {
            if (_clips.TryGetValue(resourceKey, out AudioClip cached))
                return cached;
            AudioClip loaded = Resources.Load<AudioClip>(resourceKey);
            _clips[resourceKey] = loaded;
            return loaded;
        }

        private void EnsureSources()
        {
            if (_host != null) return;
            _host = new GameObject("UI Sound Player");
            if (_parent != null) _host.transform.SetParent(_parent, false);

            _sfx = _host.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;
            _sfx.loop = false;
            _sfx.spatialBlend = 0f;

            _ambient = _host.AddComponent<AudioSource>();
            _ambient.playOnAwake = false;
            _ambient.loop = true;
            _ambient.spatialBlend = 0f;
        }
    }
}
