using System;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Test.Client.Combat
{
    internal sealed class PassEffects
    {
        private const int MaxFighters = 4;
        private const int TrailSamples = 10;
        private const int ShockwavePoolSize = 3;
        private const int ShockwaveSegments = 24;
        private const int TechniqueBoltCount = 5;

        private readonly Transform effectsRoot;
        private readonly Material ink;
        private readonly Mesh lines;
        private readonly Vector3[] vertices;
        private readonly Color32[] colors;
        private readonly Vector3[] rain;
        private readonly ParticleSystem sparks;
        private readonly Light pop;

        private readonly Mesh[] ribbonMeshes = new Mesh[MaxFighters];
        private readonly MeshRenderer[] ribbonRenderers = new MeshRenderer[MaxFighters];
        private readonly Vector3[][] ribbonVerts = new Vector3[MaxFighters][];
        private readonly Color32[][] ribbonColors = new Color32[MaxFighters][];
        private readonly Vector3[,] tipHistory = new Vector3[MaxFighters, TrailSamples];
        private readonly Vector3[,] heelHistory = new Vector3[MaxFighters, TrailSamples];
        private readonly int[] trailCount = new int[MaxFighters];
        private readonly float[] trailLife = new float[MaxFighters];
        private readonly bool[] wasActive = new bool[MaxFighters];
        private readonly StrikeKind[] lastTrailKind = new StrikeKind[MaxFighters];
        private readonly bool[] glintFired = new bool[MaxFighters];
        private readonly int[] glintSegment = new int[MaxFighters];

        private readonly LineRenderer[] shockwaveRings = new LineRenderer[ShockwavePoolSize];
        private readonly ShockwaveState[] shockwaves = new ShockwaveState[ShockwavePoolSize];
        private int nextShockwave;

        private readonly LineRenderer[] techniqueBolts = new LineRenderer[TechniqueBoltCount];
        private readonly Vector3[] boltStarts = new Vector3[TechniqueBoltCount];
        private readonly Vector3[] boltEnds = new Vector3[TechniqueBoltCount];
        private float boltLife;
        private float boltDuration;

        private float pulse;
        private Color pulseColor = new Color(1f, .59f, .19f);

        private struct ShockwaveState
        {
            public bool Active;
            public Vector3 Center;
            public Vector3 Forward;
            public Color Color;
            public float Elapsed;
            public float Duration;
            public float StartRadius;
            public float EndRadius;
            public float ArcRadians;
        }

        internal PassEffects(PassWorld world, Shader shader, int raindrops)
        {
            effectsRoot = PassWorld.Group("Generated rain and combat feedback", world.Root.transform);
            ink = new Material(shader) { name = "Transient effects" };
            world.Own(ink);
            lines = new Mesh { name = "Rain streak overlay" };
            lines.MarkDynamic();
            raindrops = Mathf.Clamp(raindrops, 0, 1200);
            rain = new Vector3[raindrops];
            vertices = new Vector3[raindrops * 2];
            colors = new Color32[vertices.Length];
            var indices = new int[vertices.Length];
            for (int index = 0; index < rain.Length; index++)
            {
                rain[index] = new Vector3(world.Range(-12, 12), world.Range(0, 12), world.Range(-9, 18));
                colors[index * 2] = new Color32(142, 184, 209, 22);
                colors[index * 2 + 1] = new Color32(149, 190, 215, 103);
            }
            for (int index = 0; index < indices.Length; index++) indices[index] = index;
            lines.vertices = vertices;
            lines.colors32 = colors;
            lines.SetIndices(indices, MeshTopology.Lines, 0, false);
            lines.bounds = new Bounds(Vector3.zero, Vector3.one * 420);
            var rainObject = PassWorld.Group("Rain field", effectsRoot);
            rainObject.gameObject.AddComponent<MeshFilter>().sharedMesh = lines;
            var rainRenderer = rainObject.gameObject.AddComponent<MeshRenderer>();
            rainRenderer.sharedMaterial = ink;
            rainRenderer.shadowCastingMode = ShadowCastingMode.Off;
            rainRenderer.receiveShadows = false;
            world.Own(lines);

            var burst = PassWorld.Group("Contact sparks", effectsRoot);
            sparks = burst.gameObject.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.13f, .40f);
            main.startSize = new ParticleSystem.MinMaxCurve(.028f, .105f);
            main.gravityModifier = 1.75f;
            main.maxParticles = 320;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var particleRenderer = burst.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = ink;
            particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            particleRenderer.lengthScale = 2.4f;

            var lighting = PassWorld.Group("Contact light", effectsRoot);
            pop = lighting.gameObject.AddComponent<Light>();
            pop.color = pulseColor;
            pop.range = 6.5f;
            pop.intensity = 0;

            int[] ribbonTris = new int[(TrailSamples - 1) * 6];
            for (int seg = 0; seg < TrailSamples - 1; seg++)
            {
                int v = seg * 2;
                int t = seg * 6;
                ribbonTris[t] = v;
                ribbonTris[t + 1] = v + 1;
                ribbonTris[t + 2] = v + 2;
                ribbonTris[t + 3] = v + 2;
                ribbonTris[t + 4] = v + 1;
                ribbonTris[t + 5] = v + 3;
            }
            for (int index = 0; index < MaxFighters; index++)
            {
                var mesh = new Mesh { name = "Sword crescent ribbon " + index };
                mesh.MarkDynamic();
                var verts = new Vector3[TrailSamples * 2];
                var cols = new Color32[TrailSamples * 2];
                mesh.vertices = verts;
                mesh.colors32 = cols;
                mesh.triangles = ribbonTris;
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
                world.Own(mesh);

                var ribbonNode = PassWorld.Group("Sword trace", effectsRoot);
                ribbonNode.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = ribbonNode.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = ink;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;

                ribbonMeshes[index] = mesh;
                ribbonRenderers[index] = renderer;
                ribbonVerts[index] = verts;
                ribbonColors[index] = cols;
                glintSegment[index] = -1;
            }

            for (int i = 0; i < ShockwavePoolSize; i++)
            {
                var ring = PassWorld.Group("Shockwave ring " + i, effectsRoot).gameObject.AddComponent<LineRenderer>();
                ring.sharedMaterial = ink;
                ring.useWorldSpace = true;
                ring.enabled = false;
                ring.positionCount = ShockwaveSegments + 1;
                ring.widthMultiplier = .16f;
                ring.numCapVertices = 2;
                ring.shadowCastingMode = ShadowCastingMode.Off;
                ring.receiveShadows = false;
                shockwaveRings[i] = ring;
            }

            for (int i = 0; i < TechniqueBoltCount; i++)
            {
                var bolt = PassWorld.Group("Technique bolt " + i, effectsRoot).gameObject.AddComponent<LineRenderer>();
                bolt.sharedMaterial = ink;
                bolt.useWorldSpace = true;
                bolt.enabled = false;
                bolt.positionCount = 2;
                bolt.widthMultiplier = .065f;
                bolt.numCapVertices = 2;
                bolt.shadowCastingMode = ShadowCastingMode.Off;
                bolt.receiveShadows = false;
                techniqueBolts[i] = bolt;
            }
        }

        internal void Pause(bool paused)
        {
            if (paused) sparks.Pause();
            else sparks.Play();
        }

        internal void Reset()
        {
            sparks.Clear();
            pulse = 0;
            pop.intensity = 0;
            boltLife = 0;
            Array.Clear(trailCount, 0, trailCount.Length);
            Array.Clear(trailLife, 0, trailLife.Length);
            Array.Clear(wasActive, 0, wasActive.Length);
            Array.Clear(glintFired, 0, glintFired.Length);
            for (int i = 0; i < glintSegment.Length; i++) glintSegment[i] = -1;
            Array.Clear(tipHistory, 0, tipHistory.Length);
            Array.Clear(heelHistory, 0, heelHistory.Length);
            for (int i = 0; i < ribbonRenderers.Length; i++)
                if (ribbonRenderers[i] != null) ribbonRenderers[i].enabled = false;
            for (int i = 0; i < shockwaves.Length; i++)
            {
                shockwaves[i].Active = false;
                if (shockwaveRings[i] != null) shockwaveRings[i].enabled = false;
            }
            for (int i = 0; i < techniqueBolts.Length; i++)
                if (techniqueBolts[i] != null) techniqueBolts[i].enabled = false;
        }

        internal void Cue(CombatCue cue, PassSpace space)
        {
            if (cue.Result == ContactResult.Dodge || cue.Result == ContactResult.Miss) return;
            Vector3 center = Vector3.Lerp(space.Fighter(cue.Attacker).Focus, space.Fighter(cue.Target).Focus, .65f);
            bool isBreak = cue.Result == ContactResult.Break;
            bool isFinish = cue.Result == ContactResult.Finish;
            bool isDeflect = cue.Result == ContactResult.Deflect;
            int sparkCount = isBreak ? 44 : isFinish ? 40 : isDeflect ? 28 : cue.Result == ContactResult.Guard ? 14 : 12;
            float maxSpeed = isBreak ? 11.5f : isFinish ? 10.5f : isDeflect ? 9.2f : 5.6f;

            if (!sparks.isPlaying) sparks.Play();
            for (int index = 0; index < sparkCount; index++)
            {
                var direction = UnityEngine.Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) + .22f;
                Color32 color = isBreak
                    ? (index % 2 == 0 ? new Color32(255, 244, 175, 250) : new Color32(255, 130, 52, 240))
                    : isDeflect || isFinish
                        ? new Color32(255, 218, 118, 240)
                        : cue.Result == ContactResult.Guard
                            ? new Color32(165, 224, 248, 210)
                            : new Color32(255, 118, 66, 200);
                var emit = new ParticleSystem.EmitParams
                {
                    position = center,
                    velocity = direction * UnityEngine.Random.Range(2.2f, maxSpeed),
                    startColor = color,
                    startSize = isBreak ? UnityEngine.Random.Range(.048f, .13f) : UnityEngine.Random.Range(.03f, .095f)
                };
                sparks.Emit(emit, 1);
            }

            pop.transform.position = center;
            if (isBreak)
            {
                pulse = 1.45f;
                pulseColor = new Color(1f, .78f, .32f);
                TriggerShockwave(center, new Color(1f, .86f, .38f, .95f), 0.35f, 3.4f, 0.34f);
            }
            else if (isFinish)
            {
                pulse = 1.35f;
                pulseColor = new Color(1f, .65f, .24f);
                TriggerShockwave(center, new Color(1f, .55f, .22f, .92f), 0.30f, 3.0f, 0.32f);
            }
            else if (isDeflect)
            {
                pulse = 1.05f;
                pulseColor = new Color(1f, .82f, .42f);
                TriggerShockwave(center, new Color(1f, .90f, .52f, .80f), 0.20f, 1.85f, 0.22f);
            }
            else
            {
                pulse = Mathf.Max(pulse, .42f);
                pulseColor = new Color(1f, .52f, .22f);
            }
            pop.color = pulseColor;
        }

        internal void TriggerShockwave(Vector3 center, Color color, float startRadius, float endRadius, float duration,
            Vector3? forward = null, float arcRadians = Mathf.PI * 2f)
        {
            int slot = nextShockwave;
            nextShockwave = (nextShockwave + 1) % ShockwavePoolSize;
            shockwaves[slot] = new ShockwaveState
            {
                Active = true,
                Center = center,
                Forward = forward.HasValue && forward.Value.sqrMagnitude > .001f ? forward.Value.normalized : Vector3.forward,
                Color = color,
                Elapsed = 0f,
                Duration = Mathf.Max(.08f, duration),
                StartRadius = startRadius,
                EndRadius = endRadius,
                ArcRadians = arcRadians
            };
        }

        internal void TriggerGlint(Vector3 tipPosition, Color color)
        {
            if (!sparks.isPlaying) sparks.Play();
            Color32 col32 = color;
            for (int i = 0; i < 14; i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                var emit = new ParticleSystem.EmitParams
                {
                    position = tipPosition,
                    velocity = dir * UnityEngine.Random.Range(1.4f, 4.4f),
                    startColor = col32,
                    startLifetime = UnityEngine.Random.Range(.09f, .18f),
                    startSize = UnityEngine.Random.Range(.032f, .078f)
                };
                sparks.Emit(emit, 1);
            }
            pop.transform.position = tipPosition;
            pulse = Mathf.Max(pulse, .65f);
            pulseColor = color;
            pop.color = pulseColor;
        }

        internal void TriggerTechniqueVfx(Vector3 origin, Vector3 forward, bool isBow)
        {
            Vector3 flatForward = forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < .001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 center = origin + Vector3.up * 1.15f;
            if (!sparks.isPlaying) sparks.Play();
            if (isBow)
            {
                Vector3 right = Vector3.Cross(Vector3.up, flatForward);
                boltDuration = 0.26f;
                boltLife = boltDuration;
                for (int i = 0; i < TechniqueBoltCount; i++)
                {
                    float spread = (i - (TechniqueBoltCount - 1) * 0.5f) * 9.5f;
                    Vector3 dir = Quaternion.AngleAxis(spread, Vector3.up) * flatForward;
                    boltStarts[i] = center + flatForward * 0.45f + right * (spread * 0.015f);
                    boltEnds[i] = boltStarts[i] + dir * 11.5f;
                    techniqueBolts[i].SetPosition(0, boltStarts[i]);
                    techniqueBolts[i].SetPosition(1, boltEnds[i]);
                    techniqueBolts[i].enabled = true;
                }
                for (int i = 0; i < 22; i++)
                {
                    Vector3 dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-22f, 22f), Vector3.up) * flatForward;
                    dir.y += UnityEngine.Random.Range(-.15f, .25f);
                    sparks.Emit(new ParticleSystem.EmitParams
                    {
                        position = center + flatForward * 0.5f,
                        velocity = dir.normalized * UnityEngine.Random.Range(6f, 13f),
                        startColor = new Color32(255, 228, 128, 245),
                        startLifetime = UnityEngine.Random.Range(.14f, .28f),
                        startSize = UnityEngine.Random.Range(.038f, .095f)
                    }, 1);
                }
                pop.transform.position = center + flatForward * 0.6f;
                pulse = 1.1f;
                pulseColor = new Color(1f, .84f, .38f);
                pop.color = pulseColor;
            }
            else
            {
                TriggerShockwave(center, new Color(.52f, .96f, 1f, .95f), 0.7f, 4.1f, 0.28f, flatForward, Mathf.PI * 1.15f);
                TriggerShockwave(center + Vector3.up * .12f, new Color(1f, .86f, .44f, .85f), 0.5f, 3.6f, 0.24f, flatForward, Mathf.PI * 0.95f);
                for (int i = 0; i < 32; i++)
                {
                    float angle = UnityEngine.Random.Range(-72f, 72f);
                    Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * flatForward;
                    dir.y += UnityEngine.Random.Range(-.1f, .32f);
                    sparks.Emit(new ParticleSystem.EmitParams
                    {
                        position = center + dir * 0.9f,
                        velocity = dir.normalized * UnityEngine.Random.Range(4.5f, 10.5f),
                        startColor = i % 2 == 0 ? new Color32(138, 242, 255, 245) : new Color32(255, 224, 120, 240),
                        startLifetime = UnityEngine.Random.Range(.16f, .32f),
                        startSize = UnityEngine.Random.Range(.04f, .10f)
                    }, 1);
                }
                pop.transform.position = center + flatForward * 1.2f;
                pulse = 1.25f;
                pulseColor = new Color(.55f, .95f, 1f);
                pop.color = pulseColor;
            }
        }

        internal void Advance(CombatRun run, PassSpace space, float delta)
        {
            var center = space.Fighter(0).Root.localPosition;
            for (int index = 0; index < rain.Length; index++)
            {
                rain[index].y -= (9f + index % 6) * delta;
                if (rain[index].y < .02f) rain[index].y += 12;
                var drop = rain[index] + new Vector3(center.x * .2f, 0, center.z);
                drop.x -= (12 - drop.y) * .135f;
                vertices[index * 2] = drop + new Vector3(.095f, .64f, -.07f);
                vertices[index * 2 + 1] = drop;
            }
            lines.vertices = vertices;
            lines.bounds = new Bounds(Vector3.zero, Vector3.one * 420);

            pulse = Mathf.MoveTowards(pulse, 0, delta * 4.8f);
            pop.intensity = pulse * 5.2f;

            AdvanceShockwaves(delta);
            AdvanceTechniqueBolts(delta);
            AdvanceRibbons(run, space, delta);
        }

        private void AdvanceShockwaves(float delta)
        {
            for (int i = 0; i < ShockwavePoolSize; i++)
            {
                ref ShockwaveState wave = ref shockwaves[i];
                LineRenderer ring = shockwaveRings[i];
                if (!wave.Active)
                {
                    if (ring.enabled) ring.enabled = false;
                    continue;
                }
                wave.Elapsed += delta;
                if (wave.Elapsed >= wave.Duration)
                {
                    wave.Active = false;
                    ring.enabled = false;
                    continue;
                }
                float t = Mathf.Clamp01(wave.Elapsed / wave.Duration);
                float eased = 1f - (1f - t) * (1f - t);
                float radius = Mathf.Lerp(wave.StartRadius, wave.EndRadius, eased);
                float halfArc = wave.ArcRadians * 0.5f;
                Vector3 right = Vector3.Cross(Vector3.up, wave.Forward);
                if (right.sqrMagnitude < .001f) right = Vector3.right;
                right.Normalize();
                for (int s = 0; s <= ShockwaveSegments; s++)
                {
                    float frac = (float)s / ShockwaveSegments;
                    float angle = Mathf.Lerp(-halfArc, halfArc, frac);
                    Vector3 radial = wave.Forward * Mathf.Cos(angle) + right * Mathf.Sin(angle);
                    ring.SetPosition(s, wave.Center + radial * radius);
                }
                Color c = wave.Color;
                c.a *= 1f - t;
                ring.startColor = c;
                ring.endColor = c;
                ring.widthMultiplier = Mathf.Lerp(.24f, .03f, t);
                ring.enabled = true;
            }
        }

        private void AdvanceTechniqueBolts(float delta)
        {
            if (boltLife <= 0f) return;
            boltLife -= delta;
            if (boltLife <= 0f)
            {
                for (int i = 0; i < TechniqueBoltCount; i++) techniqueBolts[i].enabled = false;
                return;
            }
            float t = Mathf.Clamp01(boltLife / Mathf.Max(.01f, boltDuration));
            Color head = new Color(1f, .92f, .52f, t);
            Color tail = new Color(.45f, .92f, 1f, t * .25f);
            for (int i = 0; i < TechniqueBoltCount; i++)
            {
                LineRenderer bolt = techniqueBolts[i];
                float lead = 1f - t;
                bolt.SetPosition(0, Vector3.Lerp(boltStarts[i], boltEnds[i], lead * .65f));
                bolt.SetPosition(1, boltEnds[i]);
                bolt.startColor = tail;
                bolt.endColor = head;
                bolt.widthMultiplier = Mathf.Lerp(.02f, .085f, t);
            }
        }

        private void AdvanceRibbons(CombatRun run, PassSpace space, float delta)
        {
            for (int index = 0; index < MaxFighters; index++)
            {
                if (index >= run.Count)
                {
                    trailCount[index] = 0;
                    trailLife[index] = 0f;
                    wasActive[index] = false;
                    ribbonRenderers[index].enabled = false;
                    continue;
                }

                FighterView view = run.View(index);
                PassFighter fighter = space.Fighter(index);

                // Trigger blade-tip glint burst when enemy enters deflect sweet-spot (~75% windup)
                if (index > 0 && view.Vitality.Alive && view.Phase == AttackPhase.Windup)
                {
                    if (glintSegment[index] != view.Segment)
                    {
                        glintSegment[index] = view.Segment;
                        glintFired[index] = false;
                    }
                    if (!glintFired[index] && view.PhaseProgress >= 0.75f)
                    {
                        glintFired[index] = true;
                        Color glintColor = view.StrikeKind == StrikeKind.Heavy
                            ? new Color(1f, .32f, .18f)
                            : view.StrikeKind == StrikeKind.Combo
                                ? new Color(1f, .72f, .22f)
                                : new Color(1f, .92f, .54f);
                        TriggerGlint(fighter.SwordTip, glintColor);
                    }
                }
                else if (view.Phase != AttackPhase.Windup)
                {
                    glintFired[index] = false;
                    glintSegment[index] = -1;
                }

                bool bow = index == 0 && run.Weapon == PlayerWeapon.Bow;
                bool activeSwing = !bow && view.Vitality.Alive && (view.Phase == AttackPhase.Active || (index == 0 && fighter.IsTechniqueAnimating));
                if (bow || !view.Vitality.Alive)
                {
                    trailLife[index] = 0f;
                    trailCount[index] = 0;
                    wasActive[index] = false;
                    ribbonRenderers[index].enabled = false;
                    continue;
                }

                Vector3 tipLocal = effectsRoot.InverseTransformPoint(fighter.SwordTip);
                Vector3 heelLocal = effectsRoot.InverseTransformPoint(fighter.SwordHeel);

                if (activeSwing)
                {
                    if (!wasActive[index])
                    {
                        trailCount[index] = 0;
                    }
                    PushTrailSample(index, tipLocal, heelLocal);
                    trailLife[index] = .16f;
                    lastTrailKind[index] = index == 0 ? StrikeKind.Normal : view.StrikeKind;
                }
                else
                {
                    trailLife[index] -= delta;
                }
                wasActive[index] = activeSwing;

                if (trailLife[index] <= 0f || trailCount[index] < 2)
                {
                    ribbonRenderers[index].enabled = false;
                    if (trailLife[index] <= 0f) trailCount[index] = 0;
                    continue;
                }

                BuildRibbonMesh(index, Mathf.Clamp01(trailLife[index] / .16f));
                ribbonRenderers[index].enabled = true;
            }
        }

        private void PushTrailSample(int actor, Vector3 tip, Vector3 heel)
        {
            int count = trailCount[actor];
            if (count == 0)
            {
                tipHistory[actor, 0] = tip;
                heelHistory[actor, 0] = heel;
                trailCount[actor] = 1;
                return;
            }
            // Shift history right by 1 so index 0 is newest sample
            int nextCount = Mathf.Min(count + 1, TrailSamples);
            for (int s = nextCount - 1; s > 0; s--)
            {
                tipHistory[actor, s] = tipHistory[actor, s - 1];
                heelHistory[actor, s] = heelHistory[actor, s - 1];
            }
            tipHistory[actor, 0] = tip;
            heelHistory[actor, 0] = heel;
            trailCount[actor] = nextCount;
        }

        private void BuildRibbonMesh(int actor, float lifeAlpha)
        {
            int count = trailCount[actor];
            Vector3[] verts = ribbonVerts[actor];
            Color32[] cols = ribbonColors[actor];
            Color baseColor = actor == 0
                ? new Color(.52f, .94f, 1f)
                : lastTrailKind[actor] == StrikeKind.Heavy
                    ? new Color(1f, .28f, .16f)
                    : lastTrailKind[actor] == StrikeKind.Combo
                        ? new Color(1f, .70f, .20f)
                        : new Color(1f, .64f, .38f);

            for (int s = 0; s < TrailSamples; s++)
            {
                int src = Mathf.Min(s, count - 1);
                float t = count > 1 ? (float)src / (count - 1) : 1f;
                Vector3 tip = tipHistory[actor, src];
                Vector3 heel = heelHistory[actor, src];
                // Smooth taper toward the tail tip for a clean crescent shape
                Vector3 taperedHeel = Vector3.Lerp(heel, tip, t * 0.78f);
                verts[s * 2] = tip;
                verts[s * 2 + 1] = taperedHeel;

                float fade = (1f - t) * (1f - t) * lifeAlpha;
                byte tipAlpha = (byte)Mathf.Clamp(Mathf.RoundToInt(fade * 225f), 0, 255);
                byte heelAlpha = (byte)Mathf.Clamp(Mathf.RoundToInt(fade * 95f), 0, 255);
                Color32 tipCol = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(baseColor.r, 1f, (1f - t) * 0.45f) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(baseColor.g, 1f, (1f - t) * 0.45f) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(baseColor.b, 1f, (1f - t) * 0.45f) * 255f), 0, 255),
                    tipAlpha);
                Color32 heelCol = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseColor.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseColor.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseColor.b * 255f), 0, 255),
                    heelAlpha);
                cols[s * 2] = tipCol;
                cols[s * 2 + 1] = heelCol;
            }

            Mesh mesh = ribbonMeshes[actor];
            mesh.vertices = verts;
            mesh.colors32 = cols;
            mesh.RecalculateBounds();
        }
    }
}
