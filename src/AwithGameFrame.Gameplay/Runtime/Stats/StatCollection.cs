using System;
using System.Collections.Generic;

namespace AwithGameFrame.Gameplay.Stats
{
    /// <summary>Specifies how a <see cref="StatModifier"/> combines with a stat's base value.</summary>
    public enum StatModifierMode
    {
        /// <summary>Adds a flat offset directly to the base value.</summary>
        Flat = 0,
        /// <summary>Adds to an additive percentage multiplier (e.g. 0.25 means +25%).</summary>
        PercentAdd = 1,
        /// <summary>Multiplies the stat independently by (1 + value) (e.g. 0.20 means x1.20).</summary>
        PercentMultiply = 2,
        /// <summary>Overrides the final stat value; highest priority wins.</summary>
        Override = 3
    }

    /// <summary>Immutable modifier targeting a named stat in a <see cref="StatCollection"/>.</summary>
    public sealed class StatModifier
    {
        /// <summary>Initializes a new stat modifier.</summary>
        public StatModifier(string id, string statKey, StatModifierMode mode, float value, string source = null, int priority = 0)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Modifier ID cannot be empty.", nameof(id));
            if (string.IsNullOrWhiteSpace(statKey)) throw new ArgumentException("Stat key cannot be empty.", nameof(statKey));
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (!Enum.IsDefined(typeof(StatModifierMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));

            Id = id;
            StatKey = statKey;
            Mode = mode;
            Value = value;
            Source = source ?? string.Empty;
            Priority = priority;
        }

        /// <summary>Gets the unique identifier of this modifier.</summary>
        public string Id { get; }

        /// <summary>Gets the key of the stat affected by this modifier.</summary>
        public string StatKey { get; }

        /// <summary>Gets the combination mode.</summary>
        public StatModifierMode Mode { get; }

        /// <summary>Gets the modifier value.</summary>
        public float Value { get; }

        /// <summary>Gets the optional source group tag used for bulk removal (e.g. equipment or buff ID).</summary>
        public string Source { get; }

        /// <summary>Gets the override tie-break priority (higher wins for <see cref="StatModifierMode.Override"/>).</summary>
        public int Priority { get; }
    }

    /// <summary>
    /// Deterministic stat container supporting base values, optional min/max clamps, flat/percent/override
    /// modifiers, and bulk removal by source.
    /// </summary>
    public sealed class StatCollection
    {
        private sealed class StatEntry
        {
            internal float BaseValue;
            internal float? MinValue;
            internal float? MaxValue;
            internal float CachedValue;
            internal bool Dirty = true;
            internal readonly List<StatModifier> Modifiers = new List<StatModifier>();
        }

        private readonly Dictionary<string, StatEntry> _stats = new Dictionary<string, StatEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, StatModifier> _byId = new Dictionary<string, StatModifier>(StringComparer.Ordinal);

        /// <summary>Raised when a stat's effective value changes, passing (statKey, newValue).</summary>
        public event Action<string, float> Changed;

        /// <summary>Gets the number of registered stats.</summary>
        public int Count => _stats.Count;

        /// <summary>Gets the number of currently active modifiers across all stats.</summary>
        public int ModifierCount => _byId.Count;

        /// <summary>Defines or updates a stat's base value and optional clamp bounds.</summary>
        public void SetBase(string statKey, float baseValue, float? minValue = null, float? maxValue = null)
        {
            ValidateKey(statKey);
            ValidateFinite(baseValue, nameof(baseValue));
            if (minValue.HasValue) ValidateFinite(minValue.Value, nameof(minValue));
            if (maxValue.HasValue) ValidateFinite(maxValue.Value, nameof(maxValue));
            if (minValue.HasValue && maxValue.HasValue && minValue.Value > maxValue.Value)
                throw new ArgumentOutOfRangeException(nameof(maxValue), "Max clamp cannot be smaller than min clamp.");

            StatEntry entry = GetOrCreate(statKey);
            float previous = Evaluate(entry);
            bool existed = !entry.Dirty;
            entry.BaseValue = baseValue;
            entry.MinValue = minValue;
            entry.MaxValue = maxValue;
            entry.Dirty = true;
            float updated = Evaluate(entry);
            if (!existed || !previous.Equals(updated)) Changed?.Invoke(statKey, updated);
        }

        /// <summary>Returns whether a stat with <paramref name="statKey"/> is registered.</summary>
        public bool Contains(string statKey)
        {
            ValidateKey(statKey);
            return _stats.ContainsKey(statKey);
        }

        /// <summary>Gets the base value of <paramref name="statKey"/>, or <paramref name="defaultValue"/> if unregistered.</summary>
        public float GetBase(string statKey, float defaultValue = 0f)
        {
            ValidateKey(statKey);
            return _stats.TryGetValue(statKey, out var entry) ? entry.BaseValue : defaultValue;
        }

        /// <summary>Gets the effective evaluated value of <paramref name="statKey"/>, or <paramref name="defaultValue"/> if unregistered.</summary>
        public float GetValue(string statKey, float defaultValue = 0f)
        {
            ValidateKey(statKey);
            return _stats.TryGetValue(statKey, out var entry) ? Evaluate(entry) : defaultValue;
        }

        /// <summary>Adds or replaces a modifier by its unique <see cref="StatModifier.Id"/>.</summary>
        public void AddOrReplaceModifier(StatModifier modifier)
        {
            if (modifier == null) throw new ArgumentNullException(nameof(modifier));
            if (_byId.TryGetValue(modifier.Id, out var existing))
                RemoveModifier(existing.Id);

            StatEntry entry = GetOrCreate(modifier.StatKey);
            float previous = Evaluate(entry);
            entry.Modifiers.Add(modifier);
            _byId.Add(modifier.Id, modifier);
            entry.Dirty = true;
            float updated = Evaluate(entry);
            if (!previous.Equals(updated)) Changed?.Invoke(modifier.StatKey, updated);
        }

        /// <summary>Removes a modifier by its unique identifier.</summary>
        public bool RemoveModifier(string modifierId)
        {
            if (string.IsNullOrWhiteSpace(modifierId)) throw new ArgumentException("Modifier ID cannot be empty.", nameof(modifierId));
            if (!_byId.TryGetValue(modifierId, out var modifier)) return false;

            _byId.Remove(modifierId);
            if (_stats.TryGetValue(modifier.StatKey, out var entry))
            {
                float previous = Evaluate(entry);
                entry.Modifiers.Remove(modifier);
                entry.Dirty = true;
                float updated = Evaluate(entry);
                if (!previous.Equals(updated)) Changed?.Invoke(modifier.StatKey, updated);
            }
            return true;
        }

        /// <summary>Removes all modifiers tagged with <paramref name="source"/> and returns the number removed.</summary>
        public int RemoveModifiersBySource(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("Source cannot be empty.", nameof(source));
            var toRemove = new List<string>();
            foreach (var pair in _byId)
            {
                if (string.Equals(pair.Value.Source, source, StringComparison.Ordinal))
                    toRemove.Add(pair.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
                RemoveModifier(toRemove[i]);
            return toRemove.Count;
        }

        /// <summary>Removes all active modifiers while preserving base stat values and clamp bounds.</summary>
        public void ClearModifiers()
        {
            if (_byId.Count == 0) return;
            var ids = new List<string>(_byId.Keys);
            for (int i = 0; i < ids.Count; i++)
                RemoveModifier(ids[i]);
        }

        private StatEntry GetOrCreate(string statKey)
        {
            if (!_stats.TryGetValue(statKey, out var entry))
            {
                entry = new StatEntry();
                _stats.Add(statKey, entry);
            }
            return entry;
        }

        private static float Evaluate(StatEntry entry)
        {
            if (!entry.Dirty) return entry.CachedValue;

            bool hasOverride = false;
            int overridePriority = int.MinValue;
            float overrideValue = 0f;
            double flat = 0.0;
            double percentAdd = 0.0;
            double percentMult = 1.0;

            for (int i = 0; i < entry.Modifiers.Count; i++)
            {
                StatModifier mod = entry.Modifiers[i];
                switch (mod.Mode)
                {
                    case StatModifierMode.Flat:
                        flat += mod.Value;
                        break;
                    case StatModifierMode.PercentAdd:
                        percentAdd += mod.Value;
                        break;
                    case StatModifierMode.PercentMultiply:
                        percentMult *= (1.0 + mod.Value);
                        break;
                    case StatModifierMode.Override:
                        if (!hasOverride || mod.Priority >= overridePriority)
                        {
                            hasOverride = true;
                            overridePriority = mod.Priority;
                            overrideValue = mod.Value;
                        }
                        break;
                }
            }

            double result = hasOverride
                ? overrideValue
                : (entry.BaseValue + flat) * (1.0 + percentAdd) * percentMult;

            float value = (float)result;
            if (entry.MinValue.HasValue && value < entry.MinValue.Value) value = entry.MinValue.Value;
            if (entry.MaxValue.HasValue && value > entry.MaxValue.Value) value = entry.MaxValue.Value;

            entry.CachedValue = value;
            entry.Dirty = false;
            return value;
        }

        private static void ValidateKey(string statKey)
        {
            if (string.IsNullOrWhiteSpace(statKey))
                throw new ArgumentException("Stat key cannot be empty.", nameof(statKey));
        }

        private static void ValidateFinite(float value, string parameter)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
