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
        private GameObject _host;
        private AudioSource _sfx;
        private AudioSource _ambient;
        private bool _disposed;

        /// <summary>Initializes a UI sound player optionally parented under <paramref name="parent"/>.</summary>
        public UnityUiSoundPlayer(Transform parent = null)
        {
            _parent = parent;
        }

        /// <summary>Gets a value indicating whether any underlying AudioSource is currently allocated.</summary>
        public bool HasActiveSources => _host != null;

        /// <summary>Plays a 2D one-shot AudioClip loaded from Resources at <paramref name="resourceKey"/>.</summary>
        public bool PlayOneShot(string resourceKey, float volume = 0.72f)
        {
            if (_disposed || string.IsNullOrWhiteSpace(resourceKey) || volume <= 0f) return false;
            AudioClip clip = ResolveClip(resourceKey);
            if (clip == null) return false;
            EnsureSources();
            _sfx.PlayOneShot(clip, Mathf.Clamp01(volume));
            return true;
        }

        /// <summary>Starts or replaces a looping 2D ambient track loaded from Resources at <paramref name="resourceKey"/>.</summary>
        public bool PlayAmbient(string resourceKey, float volume = 0.25f)
        {
            if (_disposed || string.IsNullOrWhiteSpace(resourceKey) || volume <= 0f) return false;
            AudioClip clip = ResolveClip(resourceKey);
            if (clip == null) return false;
            EnsureSources();
            if (_ambient.clip == clip && _ambient.isPlaying)
            {
                _ambient.volume = Mathf.Clamp01(volume);
                return true;
            }
            _ambient.Stop();
            _ambient.clip = clip;
            _ambient.volume = Mathf.Clamp01(volume);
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
                UnityEngine.Object.Destroy(_host);
                _host = null;
                _sfx = null;
                _ambient = null;
            }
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
