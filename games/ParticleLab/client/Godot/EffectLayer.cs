using Godot;

namespace ParticleLab.Client
{
    [GlobalClass]
    public partial class EffectLayer : Resource
    {
        public enum EmitterShape { Point, Ring, Scatter, Cone, Spiral, Projectile }

        [Export] public EmitterShape Shape { get; set; }
        [Export] public Vector2 Offset { get; set; }
        [Export] public float Rotation { get; set; }
        [Export] public float Radius { get; set; } = 0.15f;
        [Export] public float Turns { get; set; } = 2;
        [Export] public float Angle { get; set; } = 58;
        [Export] public float Spread { get; set; } = 36;
        [Export] public float Delay { get; set; }
        [Export(PropertyHint.Range, "1,512,1")] public int Count { get; set; } = 32;
        [Export] public float Lifetime { get; set; } = 1.2f;
        [Export] public float Speed { get; set; } = 2;
        [Export] public float Diameter { get; set; } = 0.22f;
        [Export] public float Gravity { get; set; }
        [Export] public Color Color { get; set; } = Colors.White;
        [Export] public Color FadeColor { get; set; } = new(0.15f, 0.7f, 1f, 0f);
    }
}
