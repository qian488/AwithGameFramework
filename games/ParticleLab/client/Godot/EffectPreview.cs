using System;
using System.Collections.Generic;
using Godot;
using ParticleLab.Domain.Mathematics;
using NumericsVector = System.Numerics.Vector3;

namespace ParticleLab.Client
{
    [GlobalClass]
    public partial class EffectPreview : Control
    {
        private readonly List<(EffectLayer Layer, Vector2 Position, Vector2 Velocity)> particles = new();
        private EffectPreset preset;

        public double Time { get; private set; }
        public double Duration => preset?.Duration ?? 3;
        public bool Paused { get; set; }
        [Export] public EffectPreset StartingPreset { get; set; }
        [Export] public bool Loop { get; set; }
        public int ReplayCount { get; private set; }
        public int ParticleCount => particles.Count;
        public bool IsContinuous => preset?.Kind is EffectPreset.EffectKind.Rain or EffectPreset.EffectKind.Snow
            or EffectPreset.EffectKind.Flame or EffectPreset.EffectKind.Sparkle;

        public override void _Ready()
        {
            if (StartingPreset != null) Select(StartingPreset);
        }

        public void Select(EffectPreset selection)
        {
            preset = selection;
            particles.Clear();
            var random = new Random(preset.Seed);
            foreach (EffectLayer layer in preset.Layers)
            {
                ILaunchFormula2D formula = layer.Shape switch
                {
                    EffectLayer.EmitterShape.Spiral => new SpiralFormula2D(layer.Radius, layer.Turns),
                    EffectLayer.EmitterShape.Projectile => new ProjectileFormula2D(layer.Angle, layer.Spread),
                    _ => null
                };
                for (var index = 0; index < layer.Count; index++)
                {
                    float fraction = layer.Count == 1 ? 0.5f : index / (float)(layer.Count - 1);
                    particles.Add(CreateParticle(layer, formula, fraction, random));
                }
            }
            Replay();
        }

        public void Replay()
        {
            ReplayCount++;
            Seek(0);
        }

        public void Seek(double time)
        {
            Time = Math.Clamp(time, 0, Duration);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (preset == null || Paused) return;
            var next = Time + delta;
            next = Loop || IsContinuous ? next % Duration : Math.Min(next, Duration);
            if (next != Time) Seek(next);
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color("0a1421"));
            var gridColor = new Color(0.36f, 0.51f, 0.65f, 0.11f);
            for (var x = 0f; x < Size.X; x += 28) DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), gridColor);
            for (var y = 0f; y < Size.Y; y += 28) DrawLine(new Vector2(0, y), new Vector2(Size.X, y), gridColor);
            if (preset == null) return;

            var origin = Size / 2;
            float scale = Mathf.Min(Size.X, Size.Y) / 9;
            var time = (float)Time;
            switch (preset.Kind)
            {
                case EffectPreset.EffectKind.Burst: DrawBurst(origin, scale, time); break;
                case EffectPreset.EffectKind.Lightning: DrawLightning(origin, scale, time); break;
                default: DrawContinuous(origin, scale, time); break;
            }
        }

        private static (EffectLayer Layer, Vector2 Position, Vector2 Velocity) CreateParticle(
            EffectLayer layer, ILaunchFormula2D formula, float fraction, Random random)
        {
            var rotation = Mathf.DegToRad(-layer.Rotation);
            var radial = Vector2.Right.Rotated(fraction * Mathf.Tau);
            var position = Vector2.Zero;
            var velocity = Vector2.Zero;
            if (formula != null)
            {
                var launch = formula.Sample(fraction, layer.Speed);
                position = new Vector2(launch.Position.X, -launch.Position.Y);
                velocity = new Vector2(launch.Velocity.X, -launch.Velocity.Y);
            }
            else if (layer.Shape == EffectLayer.EmitterShape.Cone)
            {
                velocity = Vector2.Up.Rotated((fraction - 0.5f) * Mathf.DegToRad(layer.Spread * 2)) * layer.Speed;
            }
            else if (layer.Shape is EffectLayer.EmitterShape.Ring or EffectLayer.EmitterShape.Scatter)
            {
                position = radial * layer.Radius * (layer.Shape == EffectLayer.EmitterShape.Ring ? 1f : (float)random.NextDouble());
                velocity = radial * layer.Speed;
            }
            var offset = new Vector2(layer.Offset.X, -layer.Offset.Y);
            return (layer, position.Rotated(rotation) + offset, velocity.Rotated(rotation));
        }

        private void DrawBurst(Vector2 origin, float scale, float time)
        {
            foreach (var particle in particles)
            {
                EffectLayer layer = particle.Layer;
                float age = time - layer.Delay;
                if (age < 0 || age >= layer.Lifetime) continue;
                float progress = age / layer.Lifetime;
                var position = origin + scale * (particle.Position + particle.Velocity * age +
                    new Vector2(0, 4.905f * layer.Gravity * age * age));
                float radius = scale * layer.Diameter * Mathf.Lerp(0.5f, 0.075f, progress);
                Color color = layer.Color.Lerp(layer.FadeColor, progress);
                DrawCircle(position, radius * 1.8f, WithAlpha(color, color.A * 0.22f), antialiased: true);
                DrawCircle(position, radius, color, antialiased: true);
            }
        }

        private void DrawLightning(Vector2 origin, float scale, float time)
        {
            const float duration = 0.65f;
            if (time >= duration) return;
            float phase = time * 14;
            int flash = (int)phase;
            float intensity = Mathf.Lerp(1f, 0.28f, phase - flash) * Mathf.Lerp(1, 0.4f, time / duration);
            var anchors = new[] { new NumericsVector(-2.35f, 0.55f, 0), new NumericsVector(-0.3f, -0.8f, 0), new NumericsVector(2.1f, 0.1f, 0) };
            for (var index = 0; index < anchors.Length - 1; index++)
            {
                NumericsVector[] path = LightningPath.Build(anchors[index], anchors[index + 1], 7, 0.23f, 917 + 103 * flash + index);
                for (var point = 1; point < path.Length; point++)
                {
                    var from = origin + scale * new Vector2(path[point - 1].X, path[point - 1].Y);
                    var to = origin + scale * new Vector2(path[point].X, path[point].Y);
                    DrawLine(from, to, new Color(0.18f, 0.53f, 1f, intensity * 0.34f), 9, true);
                    DrawLine(from, to, new Color(0.7f, 0.9f, 1f, intensity), 2.5f, true);
                }
            }
        }

        private void DrawContinuous(Vector2 origin, float scale, float time)
        {
            var random = new Random(preset.Seed);
            bool rain = preset.Kind == EffectPreset.EffectKind.Rain;
            bool weather = rain || preset.Kind == EffectPreset.EffectKind.Snow;
            int count = rain ? 150 : 92;
            for (var index = 0; index < count; index++)
            {
                float x = (float)random.NextDouble();
                float y = (float)random.NextDouble();
                float drift = (float)random.NextDouble();
                float age = (time / (rain ? 0.85f : 3f) + y) % 1f;
                if (weather)
                {
                    var position = new Vector2((((x + age * (rain ? 0.17f : 0.05f)) % 1f) * Size.X), age * Size.Y);
                    if (rain) DrawLine(position, position - new Vector2(5 + drift * 5, 15 + drift * 10), new Color(0.45f, 0.72f, 0.96f, 0.55f), 1.4f, true);
                    else DrawCircle(position, 1.1f + drift * 2.1f, new Color(0.8f, 0.91f, 1f, 0.55f + drift * 0.45f), antialiased: true);
                    continue;
                }

                bool flame = preset.Kind == EffectPreset.EffectKind.Flame;
                var center = origin + new Vector2((x - 0.5f) * scale * (flame ? 2.7f * (1 - age / 2) : 10f),
                    flame ? (1.7f - age * 4.1f) * scale : (y - 0.5f) * scale * 6f);
                Color color = flame ? new Color("ffe18c").Lerp(new Color("f35629"), age) : new Color("c1edff");
                float alpha = flame ? 1 - age : Mathf.Sin(Mathf.Pi * age);
                float radius = flame ? scale * Mathf.Lerp(0.19f, 0.035f, age) : 1 + drift * 2.5f;
                DrawCircle(center, radius * 2.2f, WithAlpha(color, alpha * 0.19f), antialiased: true);
                DrawCircle(center, radius, WithAlpha(color, alpha), antialiased: true);
            }
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.R, color.G, color.B, alpha);
    }
}
