using System;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;

namespace Test.Client.Combat
{
    internal sealed class PassAudio
    {
        private readonly AudioSource theme, percussion, ambient, foley, result;
        private readonly AudioSource[] spatialPool = new AudioSource[6];
        private int nextSpatial;
        private readonly AudioClip victory, defeat, deflectClangClip;
        private readonly AudioClip[][] clips;
        private readonly int[] variants;
        private readonly AttackPhase[] phases = new AttackPhase[4];
        private readonly int[] segments = new int[4];
        private readonly float musicVolume, ambientVolume;
        private readonly float effectsVolume;
        private float musicGain = 1, effectsGain = 1;
        private RunStatus lastStatus = RunStatus.Fighting;
        private int nextFootstep, previousArrows, deflectStreak;
        private float deflectStreakTimer;
        private bool dodged, loopsStarted;
        private float tension;

        internal PassAudio(PassWorld world, float volume, float musicLevel)
        {
            volume = Mathf.Clamp01(volume);
            musicVolume = volume * Mathf.Clamp01(musicLevel);
            ambientVolume = volume * .63f;
            effectsVolume = volume;
            var audio = PassWorld.Group("Procedural audio", world.Root.transform);
            theme = Source(audio, "Music theme", 0, true);
            percussion = Source(audio, "Combat percussion", 0, true);
            ambient = Source(audio, "Environment loop", 0, true);
            foley = Source(audio, "Combat sounds", volume, false);
            result = Source(audio, "Result cadence", musicVolume, false);
            for (int i = 0; i < spatialPool.Length; i++)
            {
                var emitter = Source(audio, "Spatial combat " + i, volume, false);
                emitter.spatialBlend = 0.85f;
                emitter.rolloffMode = AudioRolloffMode.Logarithmic;
                emitter.minDistance = 2.5f;
                emitter.maxDistance = 26f;
                spatialPool[i] = emitter;
            }
            if (volume == 0) return;
            deflectClangClip = Resources.Load<AudioClip>("Audio/Generated/deflect_clang");
            if (musicVolume > 0)
            {
                (theme.clip, percussion.clip) = PassScore.Render(world);
                victory = PassScore.Stinger(world, true);
                defeat = PassScore.Stinger(world, false);
            }
            ambient.clip = PassSound.Ambient(world);
            int soundCount = Enum.GetValues(typeof(PassSoundId)).Length;
            clips = new AudioClip[soundCount][];
            variants = new int[soundCount];
            for (int index = 0; index < soundCount; index++)
            {
                var sound = (PassSoundId)index;
                int count = sound == PassSoundId.Gate || sound == PassSoundId.Finish || sound == PassSoundId.PhaseShift ? 1 : 3;
                clips[index] = new AudioClip[count];
                for (int variant = 0; variant < count; variant++) clips[index][variant] = PassSound.Foley(world, sound, variant);
            }
        }

        internal (float Music, float Effects) Mix => (theme.volume, foley.volume);

        internal void SetMix(float music, float effects)
        {
            musicGain = music;
            effectsGain = effects;
            foley.volume = effectsVolume * effectsGain;
            for (int i = 0; i < spatialPool.Length; i++)
                if (spatialPool[i] != null) spatialPool[i].volume = effectsVolume * effectsGain;
            result.volume = musicVolume * musicGain;
        }

        private static AudioSource Source(Transform parent, string name, float volume, bool loop)
        {
            var source = PassWorld.Group(name, parent).gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.volume = volume;
            source.loop = loop;
            return source;
        }

        internal void Sleep()
        {
            theme.Stop();
            percussion.Stop();
            ambient.Stop();
            foley.Stop();
            StopSpatialPool();
            result.Stop();
            loopsStarted = false;
        }

        internal void Reset(CombatRun run)
        {
            Array.Clear(phases, 0, phases.Length);
            Array.Clear(segments, 0, segments.Length);
            nextFootstep = 0;
            deflectStreak = 0;
            deflectStreakTimer = 0;
            dodged = false;
            previousArrows = run.ArrowsRemaining;
            lastStatus = run.Status;
            tension = 0;
            foley.Stop();
            StopSpatialPool();
            result.Stop();
        }

        internal void Cue(CombatCue cue, CombatRun run, PassSpace space = null)
        {
            Vector3? position = space != null
                ? Vector3.Lerp(space.Fighter(cue.Attacker).Focus, space.Fighter(cue.Target).Focus, 0.65f)
                : (Vector3?)null;
            switch (cue.Result)
            {
                case ContactResult.Hit:
                    if (cue.Target == 0) deflectStreak = 0;
                    Play(cue.IsArrow ? PassSoundId.ArrowHit : PassSoundId.Hit, .73f, position);
                    break;
                case ContactResult.Guard:
                    Play(PassSoundId.Guard, .87f, position);
                    break;
                case ContactResult.Deflect:
                {
                    if (cue.Target == 0)
                    {
                        deflectStreak = Math.Min(deflectStreak + 1, 6);
                        deflectStreakTimer = 3.6f;
                    }
                    float pitch = Mathf.Clamp(1.0f + Math.Max(0, deflectStreak - 1) * 0.08f, 1.0f, 1.32f);
                    Play(PassSoundId.Deflect, .86f, position, pitch);
                    PlayClip(deflectClangClip, .62f, position, Mathf.Clamp(pitch * 1.03f, 1.0f, 1.36f));
                    if (run.View(cue.Attacker).Broken)
                    {
                        Play(PassSoundId.Break, .96f, position, .92f);
                        PlayClip(deflectClangClip, .76f, position, .74f);
                    }
                    break;
                }
                case ContactResult.Break:
                    if (cue.Target == 0) deflectStreak = 0;
                    Play(PassSoundId.Break, 1.0f, position, .90f);
                    PlayClip(deflectClangClip, .80f, position, .72f);
                    break;
                case ContactResult.Fall:
                    Play(PassSoundId.Fall, .86f, position);
                    break;
                case ContactResult.Finish:
                    Play(PassSoundId.Finish, 1.0f, position);
                    PlayClip(deflectClangClip, .68f, position, .85f);
                    break;
            }
        }

        internal void PlayPhaseShift(Vector3? worldPosition = null)
        {
            Play(PassSoundId.PhaseShift, .96f, worldPosition, .96f);
            PlayClip(deflectClangClip, .58f, worldPosition, .66f);
        }

        internal void PlayTechnique(bool bow, Vector3? worldPosition = null)
        {
            Play(bow ? PassSoundId.TechniqueBow : PassSoundId.TechniqueSword, .88f, worldPosition, 1.04f);
        }

        internal void PlayPerfectDodge(Vector3? worldPosition = null, bool cashedIn = false)
        {
            if (cashedIn)
            {
                Play(PassSoundId.TechniqueSword, .90f, worldPosition, 1.18f);
                PlayClip(deflectClangClip, .66f, worldPosition, 1.14f);
                return;
            }
            Play(PassSoundId.Dodge, .82f, worldPosition, 1.28f);
            PlayClip(deflectClangClip, .54f, worldPosition, 1.32f);
        }

        internal void Step(CombatRun run, PassSpace space = null)
        {
            if (clips == null) return;
            Vector3? playerPos = space != null ? space.Fighter(0).Focus : (Vector3?)null;
            if (run.ArrowsRemaining < previousArrows) Play(PassSoundId.Arrow, .79f, playerPos);
            previousArrows = run.ArrowsRemaining;
            for (int actor = 0; actor < run.Count; actor++)
            {
                var view = run.View(actor);
                if (view.Phase != phases[actor] || view.Segment != segments[actor])
                {
                    Vector3? actorPos = space != null ? space.Fighter(actor).Focus : (Vector3?)null;
                    if (actor == 0 && run.Weapon == PlayerWeapon.Bow)
                    {
                        if (view.Phase == AttackPhase.Windup) Play(PassSoundId.Draw, .77f, actorPos);
                    }
                    else if (actor > 0 && view.Phase == AttackPhase.Windup)
                    {
                        float pitch = view.StrikeKind == StrikeKind.Heavy ? .82f
                            : view.StrikeKind == StrikeKind.Combo ? 1.12f + view.Segment * .05f : 1.0f;
                        float gain = view.StrikeKind == StrikeKind.Heavy ? .68f : .56f;
                        Play(PassSoundId.WindupDraw, gain, actorPos, pitch);
                    }
                    else if (view.Phase == AttackPhase.Active) Play(Swing(run, actor), actor == 0 ? .53f : .65f, actorPos);
                }
                phases[actor] = view.Phase;
                segments[actor] = view.Segment;
            }
            var player = run.View(0);
            if (player.Dodging && !dodged) Play(PassSoundId.Dodge, .68f, playerPos);
            dodged = player.Dodging;
            if (player.Moving && !player.Dodging && run.Tick >= nextFootstep)
            {
                nextFootstep = run.Tick + 19;
                Play(PassSoundId.Footstep, .47f, playerPos);
            }
        }

        private static PassSoundId Swing(CombatRun run, int actor)
        {
            if (actor == 0) return PassSoundId.Blade;
            if (run.Map == null) return run.Encounter == Encounter.Gate ? PassSoundId.HeavySwing : PassSoundId.Blade;
            var enemy = run.Encounter == Encounter.Courtyard ? run.Map.Patrol : run.Map.Boss;
            return enemy.Weapon switch
            {
                EnemyWeapon.Spear or EnemyWeapon.Poleaxe => PassSoundId.Pole,
                EnemyWeapon.ShieldMace or EnemyWeapon.Maul => PassSoundId.HeavySwing,
                _ => PassSoundId.Blade
            };
        }

        internal void Advance(CombatRun run, bool menu, float delta)
        {
            if (clips == null) return;
            if (!loopsStarted)
            {
                loopsStarted = true;
                ambient.Play();
                if (theme.clip != null)
                {
                    double start = AudioSettings.dspTime + .12;
                    theme.PlayScheduled(start);
                    percussion.PlayScheduled(start);
                }
            }
            if (deflectStreakTimer > 0f)
            {
                deflectStreakTimer -= delta;
                if (deflectStreakTimer <= 0f) deflectStreak = 0;
            }
            var status = run.Status;
            if (!menu && status != lastStatus)
            {
                if (status == RunStatus.Proceed) Play(PassSoundId.Gate, .82f);
                if (status == RunStatus.Victory && victory != null) result.PlayOneShot(victory);
                if (status == RunStatus.Defeated && defeat != null) result.PlayOneShot(defeat);
                if (status == RunStatus.Paused)
                {
                    foley.Stop();
                    StopSpatialPool();
                }
            }
            lastStatus = status;
            bool fighting = !menu && status == RunStatus.Fighting;
            bool boss = fighting && run.Encounter == Encounter.Gate;
            float target = fighting && run.AttackOwner != 0 ? (boss ? 1f : .68f) : boss ? .38f : 0;
            tension = Mathf.MoveTowards(tension, target, delta * (target > tension ? 1.6f : .35f));
            float music = musicVolume * musicGain * (status == RunStatus.Victory || status == RunStatus.Defeated ? .23f : menu || status == RunStatus.Paused ? .55f : 1);
            float blend = 1 - Mathf.Exp(-delta * 3.5f);
            theme.volume = Mathf.Lerp(theme.volume, music, blend);
            percussion.volume = Mathf.Lerp(percussion.volume, musicVolume * musicGain * tension, blend);
            ambient.volume = Mathf.Lerp(ambient.volume, ambientVolume * effectsGain * (menu || status == RunStatus.Paused ? .48f : 1), blend);
        }

        private void StopSpatialPool()
        {
            for (int i = 0; i < spatialPool.Length; i++)
                if (spatialPool[i] != null) spatialPool[i].Stop();
        }

        private void Play(PassSoundId sound, float gain, Vector3? worldPosition = null, float pitch = 1f)
        {
            if (clips == null) return;
            int index = (int)sound;
            var options = clips[index];
            var clip = options[variants[index]];
            variants[index] = (variants[index] + 1) % options.Length;
            PlayClip(clip, gain, worldPosition, pitch);
        }

        private void PlayClip(AudioClip clip, float gain, Vector3? worldPosition = null, float pitch = 1f)
        {
            if (clip == null) return;
            if (worldPosition.HasValue)
            {
                var emitter = spatialPool[nextSpatial];
                nextSpatial = (nextSpatial + 1) % spatialPool.Length;
                emitter.transform.position = worldPosition.Value;
                emitter.pitch = pitch;
                emitter.PlayOneShot(clip, gain);
                return;
            }
            foley.pitch = pitch;
            foley.PlayOneShot(clip, gain);
        }
    }
}
