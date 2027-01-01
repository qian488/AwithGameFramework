using Godot;
using Godot.Collections;

namespace ParticleLab.Client
{
    [GlobalClass]
    public partial class EffectPreset : Resource
    {
        public enum EffectKind { Burst, Rain, Snow, Flame, Sparkle, Lightning }

        [Export] public string Title { get; set; }
        [Export] public EffectKind Kind { get; set; }
        [Export] public int Seed { get; set; } = 817;
        [Export(PropertyHint.Range, "0.05,30,0.05")] public float Duration { get; set; } = 3;
        [Export] public Array<EffectLayer> Layers { get; set; } = new();
    }
}
