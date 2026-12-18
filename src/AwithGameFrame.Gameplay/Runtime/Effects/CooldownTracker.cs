using System;
using System.Collections.Generic;

namespace AwithGameFrame.Gameplay.Effects
{
    /// <summary>Deterministic named cooldown tracker for skills, items, shops, and combat actions.</summary>
    public sealed class CooldownTracker
    {
        private sealed class Entry
        {
            internal string Key;
            internal double Duration;
            internal double Remaining;
        }

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly List<Entry> _ordered = new List<Entry>();

        /// <summary>Raised when a cooldown finishes and returns to ready.</summary>
        public event Action<string> Completed;

        /// <summary>Gets the number of active (non-ready) cooldowns.</summary>
        public int ActiveCount => _ordered.Count;

        /// <summary>Starts or restarts the cooldown for <paramref name="key"/>.</summary>
        public void Start(string key, double durationSeconds)
        {
            ValidateKey(key);
            if (double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));

            if (durationSeconds <= 0)
            {
                Reset(key);
                return;
            }

            if (_entries.TryGetValue(key, out var existing))
            {
                existing.Duration = durationSeconds;
                existing.Remaining = durationSeconds;
                return;
            }

            var entry = new Entry { Key = key, Duration = durationSeconds, Remaining = durationSeconds };
            _entries.Add(key, entry);
            _ordered.Add(entry);
        }

        /// <summary>Returns whether <paramref name="key"/> is currently ready (not on cooldown).</summary>
        public bool IsReady(string key)
        {
            ValidateKey(key);
            return !_entries.ContainsKey(key);
        }

        /// <summary>Gets the remaining cooldown time in seconds for <paramref name="key"/>, or 0 if ready.</summary>
        public double Remaining(string key)
        {
            ValidateKey(key);
            return _entries.TryGetValue(key, out var entry) ? entry.Remaining : 0;
        }

        /// <summary>Gets the normalized remaining cooldown ratio in [0, 1] (0 means ready, 1 means just started).</summary>
        public float NormalizedRemaining(string key)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out var entry) || entry.Duration <= 0) return 0f;
            return (float)Math.Max(0.0, Math.Min(1.0, entry.Remaining / entry.Duration));
        }

        /// <summary>Reduces the remaining time of <paramref name="key"/> by <paramref name="seconds"/>.</summary>
        public void Reduce(string key, double seconds)
        {
            ValidateKey(key);
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (seconds <= 0 || !_entries.TryGetValue(key, out var entry)) return;

            entry.Remaining -= seconds;
            if (entry.Remaining <= 0)
            {
                _entries.Remove(key);
                _ordered.Remove(entry);
                Completed?.Invoke(key);
            }
        }

        /// <summary>Immediately clears the cooldown for <paramref name="key"/>.</summary>
        public bool Reset(string key)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out var entry)) return false;
            _entries.Remove(key);
            _ordered.Remove(entry);
            Completed?.Invoke(key);
            return true;
        }

        /// <summary>Clears all active cooldowns without raising completion events.</summary>
        public void Clear()
        {
            _entries.Clear();
            _ordered.Clear();
        }

        /// <summary>Advances all active cooldowns by <paramref name="deltaSeconds"/>.</summary>
        public void Tick(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (deltaSeconds <= 0 || _ordered.Count == 0) return;

            List<Entry> finished = null;
            for (int i = 0; i < _ordered.Count; i++)
            {
                Entry entry = _ordered[i];
                entry.Remaining -= deltaSeconds;
                if (entry.Remaining <= 0)
                {
                    if (finished == null) finished = new List<Entry>();
                    finished.Add(entry);
                }
            }

            if (finished == null) return;
            for (int i = 0; i < finished.Count; i++)
            {
                Entry entry = finished[i];
                _entries.Remove(entry.Key);
                _ordered.Remove(entry);
                Completed?.Invoke(entry.Key);
            }
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("Cooldown key cannot be empty.", nameof(key));
        }
    }
}
