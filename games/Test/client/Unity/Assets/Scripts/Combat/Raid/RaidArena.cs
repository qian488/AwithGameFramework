using System;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;
using Numerics = System.Numerics;

namespace Test.Client.Combat
{
    internal sealed class RaidArena : IDisposable
    {
        private static readonly Color Teal = new Color32(67, 154, 145, 255);
        private static readonly Color Amber = new Color32(209, 155, 76, 255);
        private readonly PassWorld world;
        private readonly PassFighter[] fighters;
        private readonly Transform arrow, warning, rescueMarker;
        private readonly AudioSource ambience, sound;
        private readonly AudioClip hit, deflect, bowShot;
        private readonly Vector3 center;

        internal Camera Camera { get; }

        internal RaidArena(Transform parent, RaidContent content, Shader shader, Shader effectsShader, Material banner = null)
        {
            var map = content.Map;
            center = Vector3.forward * (map.GateDepth + 8.4f);
            world = new PassWorld(parent, shader, 27041, 65, false, map);
            try
            {
                var root = world.Root.transform;
                var steel = world.Material("Raid steel", new Color(.62f, .74f, .84f), 0, .7f);
                var lacquer = world.Material("Raid lacquer", new Color(.19f, .22f, .28f), 4, .6f);
                var brass = world.Material("Raid brass", new Color(.82f, .59f, .26f), 5, .5f);
                var glow = world.Material("Raid warning", new Color(1f, .37f, .15f), 0, .2f, new Color(1.6f, .31f, .08f));
                var rescueColor = world.Material("Rescue marker", Amber, 0, .4f, new Color(.7f, .38f, .08f));
                fighters = new[]
                {
                    Fighter("P1 Sword", 0, 1.08f, Teal, null),
                    Fighter("P2 Bow", 0, 1.08f, Amber, null),
                    Fighter(map.Boss.Name, 2, 1.23f, new Color(.55f, .24f, .23f), map.Boss)
                };
                arrow = world.Shape("Co-op arrow", PrimitiveType.Capsule, default, new Vector3(.065f, .5f, .065f), brass, root);
                warning = PassWorld.Group("Locked strike direction", root);
                world.Shape("Strike direction", PrimitiveType.Cube, new Vector3(0, .032f, .5f), new Vector3(.12f, .04f, 1), glow, warning);
                world.Shape("Strike tip left", PrimitiveType.Cube, new Vector3(-.12f, .035f, .87f), new Vector3(.08f, .048f, .32f), glow, warning)
                    .localRotation = Quaternion.Euler(0, 32, 0);
                world.Shape("Strike tip right", PrimitiveType.Cube, new Vector3(.12f, .035f, .87f), new Vector3(.08f, .048f, .32f), glow, warning)
                    .localRotation = Quaternion.Euler(0, -32, 0);
                rescueMarker = PassWorld.Group("Downed player marker", root);
                for (int side = 0; side < 8; side++)
                {
                    float angle = side * Mathf.PI / 4;
                    var bar = world.Shape("Rescue ring segment", PrimitiveType.Cube,
                        new Vector3(Mathf.Sin(angle) * .77f, .062f, Mathf.Cos(angle) * .77f),
                        new Vector3(.51f, .028f, .058f), rescueColor, rescueMarker);
                    bar.localRotation = Quaternion.Euler(0, side * 45, 0);
                }
                AddBoundary(lacquer, brass);
                if (banner != null)
                    world.Shape("Contract route banner", PrimitiveType.Cube, center + new Vector3(0, 1.25f, RaidRules.HalfDepth),
                        new Vector3(1.55f, 1.2f, .08f), banner, root);
                var cameraNode = PassWorld.Group("Shared raid camera", root);
                Camera = cameraNode.gameObject.AddComponent<Camera>();
                Camera.clearFlags = CameraClearFlags.SolidColor;
                Camera.backgroundColor = new Color(.08f, .12f, .17f);
                Camera.orthographic = true;
                Camera.orthographicSize = 8.05f;
                Camera.transform.position = center + new Vector3(0, 14, -11);
                Camera.transform.LookAt(center + Vector3.up * .3f);
                cameraNode.gameObject.AddComponent<AudioListener>();
                var key = PassWorld.Group("Courtyard light", root).gameObject.AddComponent<Light>();
                key.type = LightType.Directional;
                key.color = new Color(.77f, .86f, 1);
                key.intensity = 1.35f;
                key.transform.rotation = Quaternion.Euler(51, -28, 0);
                var fill = PassWorld.Group("Courtyard fill", root).gameObject.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.color = new Color(1f, .82f, .66f);
                fill.intensity = .45f;
                fill.transform.rotation = Quaternion.Euler(35, 142, 0);
                if (effectsShader != null) _ = new PassEffects(world, effectsShader, 165);
                ambience = root.gameObject.AddComponent<AudioSource>();
                ambience.clip = PassSound.Ambient(world);
                ambience.loop = true;
                ambience.volume = .24f;
                ambience.Play();
                sound = root.gameObject.AddComponent<AudioSource>();
                sound.volume = .42f;
                hit = PassSound.Foley(world, PassSoundId.Hit, 0);
                deflect = PassSound.Foley(world, PassSoundId.Deflect, 0);
                bowShot = PassSound.Foley(world, PassSoundId.Arrow, 0);

                PassFighter Fighter(string name, int role, float scale, Color color, MapEnemy enemy)
                {
                    var cloth = world.Material(name + " cloth", color, 5, .3f);
                    var fighter = new PassFighter(world, root, role, scale, cloth, lacquer, steel, brass, glow, enemy);
                    fighter.Root.name = name;
                    fighter.Controller.enabled = false;
                    return fighter;
                }
            }
            catch
            {
                world.Dispose();
                throw;
            }
        }

        internal void Present(RaidSession session)
        {
            var state = session.State;
            Apply(0, state.Sword);
            Apply(1, state.Bow);
            Apply(2, state.Boss);
            rescueMarker.gameObject.SetActive(state.RescueRemaining > 0);
            if (state.RescueRemaining > 0)
                rescueMarker.localPosition = At(state.Sword.Vitality.Alive ? state.Bow.Position : state.Sword.Position, 0);
            bool telegraph = state.Boss.Phase is AttackPhase.Windup or AttackPhase.Active && state.Target >= 0;
            warning.gameObject.SetActive(telegraph);
            if (telegraph)
            {
                warning.localPosition = At(state.Boss.Position, 0);
                var facing = At(state.Boss.Facing, 0) - center;
                warning.localRotation = Quaternion.LookRotation(facing);
                warning.localScale = new Vector3(1, 1, state.Boss.Move.Reach);
            }
            arrow.gameObject.SetActive(state.Arrow.HasValue);
            if (state.Arrow is ArrowFlight flight)
            {
                arrow.localPosition = center + new Vector3(flight.Position.X, flight.Position.Y, flight.Position.Z);
                arrow.up = new Vector3(flight.Velocity.X, flight.Velocity.Y, flight.Velocity.Z);
            }

            void Apply(int index, RaidActor actor)
            {
                fighters[index].Root.localPosition = At(actor.Position, actor.Vitality.Alive ? .035f : .38f);
                fighters[index].Pose(session.View(index), state.Tick / 60f, 1, index == 1);
            }
        }

        internal Vector3 At(Numerics.Vector2 position, float height) => center + new Vector3(position.X, height, position.Y);

        internal void PresentReplay(ReplayFrame frame)
        {
            warning.gameObject.SetActive(false);
            rescueMarker.gameObject.SetActive(frame.RescueRemaining > 0);
            for (int index = 0; index < fighters.Length; index++)
            {
                var actor = frame.Actors[index];
                fighters[index].Root.localPosition = At(new Numerics.Vector2(actor.Position.X, actor.Position.Z),
                    actor.Health > 0 ? .035f : .38f);
                fighters[index].Pose(actor.ToView(), frame.PoseTick / 60f, 1, index == 1);
                if (index < 2 && actor.Health == 0)
                    rescueMarker.localPosition = At(new Numerics.Vector2(actor.Position.X, actor.Position.Z), 0);
            }
            arrow.gameObject.SetActive(frame.Arrows.Length > 0);
            if (frame.Arrows.Length == 0) return;
            var flight = frame.Arrows[0];
            arrow.localPosition = center + new Vector3(flight.Position.X, flight.Position.Y, flight.Position.Z);
            arrow.up = new Vector3(flight.Velocity.X, flight.Velocity.Y, flight.Velocity.Z);
        }

        internal void PlayCues(RaidState state)
        {
            if (state.Sword.Contact == ContactResult.Deflect) sound.PlayOneShot(deflect);
            else if (state.Boss.Contact is ContactResult.Hit or ContactResult.Break or ContactResult.Fall ||
                state.Sword.Contact is ContactResult.Hit or ContactResult.Break or ContactResult.Fall ||
                state.Bow.Contact is ContactResult.Hit or ContactResult.Break or ContactResult.Fall) sound.PlayOneShot(hit);
            if (state.Bow.Phase == AttackPhase.Active && state.Bow.Elapsed == state.Bow.Move.Windup) sound.PlayOneShot(bowShot);
        }

        private void AddBoundary(Material rail, Material accent)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                world.Shape("Raid side boundary", PrimitiveType.Cube, center + new Vector3(sign * RaidRules.HalfWidth, .13f, 0),
                    new Vector3(.1f, .23f, RaidRules.HalfDepth * 2), rail, world.Root.transform);
                world.Shape("Raid end boundary", PrimitiveType.Cube, center + new Vector3(0, .13f, sign * RaidRules.HalfDepth),
                    new Vector3(RaidRules.HalfWidth * 2, .23f, .1f), rail, world.Root.transform);
                foreach (float side in new[] { -1f, 1f })
                    world.Shape("Raid boundary marker", PrimitiveType.Cube,
                        center + new Vector3(side * RaidRules.HalfWidth, .44f, sign * RaidRules.HalfDepth),
                        new Vector3(.22f, .88f, .22f), accent, world.Root.transform);
            }
        }

        public void Dispose()
        {
            ambience.Stop();
            sound.Stop();
            world.Dispose();
        }
    }
}
