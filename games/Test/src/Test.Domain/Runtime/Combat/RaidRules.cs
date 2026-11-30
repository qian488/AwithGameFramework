using System;
using System.Collections.Generic;
using System.Numerics;

namespace Test.Domain.Combat
{
    public enum RaidOutcome { Fighting, Victory, Defeat }

    public readonly struct RaidInput
    {
        public RaidInput(Vector2 move, bool attack = false, bool guard = false, bool dodge = false, bool rescue = false)
        { Move = move; Attack = attack; Guard = guard; Dodge = dodge; Rescue = rescue; }

        public Vector2 Move { get; }
        public bool Attack { get; }
        public bool Guard { get; }
        public bool Dodge { get; }
        public bool Rescue { get; }
    }

    public sealed class RaidBalance
    {
        public RaidBalance(int health, int posture, int bossHealth, int bossPosture, float bossSpeed,
            int bossCooldown, int rescueWindow, int rescueHold, float rescueReach, int rescuedHealth,
            IReadOnlyList<Strike> opening, IReadOnlyList<Strike> followUp, IReadOnlyList<Strike> desperation)
        {
            if (health <= 0 || posture <= 0 || bossHealth <= 0 || bossPosture <= 0 || bossCooldown <= 0 ||
                !(bossSpeed > 0 && bossSpeed <= 6) || rescueHold <= 0 || rescueWindow <= rescueHold ||
                !(rescueReach > 0 && rescueReach < 4) || rescuedHealth <= 0 || rescuedHealth > health)
                throw new ArgumentException("Rain Pass raid has invalid combat or rescue parameters.");
            Health = health;
            Posture = posture;
            BossHealth = bossHealth;
            BossPosture = bossPosture;
            BossSpeed = bossSpeed;
            BossCooldown = bossCooldown;
            RescueWindow = rescueWindow;
            RescueHold = rescueHold;
            RescueReach = rescueReach;
            RescuedHealth = rescuedHealth;
            Opening = CopyMoves(opening);
            FollowUp = CopyMoves(followUp);
            Desperation = CopyMoves(desperation);
        }

        public int Health { get; }
        public int Posture { get; }
        public int BossHealth { get; }
        public int BossPosture { get; }
        internal float BossSpeed { get; }
        internal int BossCooldown { get; }
        public int RescueWindow { get; }
        public int RescueHold { get; }
        internal float RescueReach { get; }
        internal int RescuedHealth { get; }
        internal Strike[] Opening { get; }
        internal Strike[] FollowUp { get; }
        internal Strike[] Desperation { get; }

        private static Strike[] CopyMoves(IReadOnlyList<Strike> source)
        {
            if (source == null || source.Count == 0) throw new ArgumentException("The raid boss needs an attack chain.");
            var moves = new Strike[source.Count];
            for (int i = 0; i < moves.Length; i++) moves[i] = source[i];
            return moves;
        }
    }

    public struct RaidActor
    {
        internal RaidActor(int health, Vector2 position, Vector2 facing)
        {
            this = default;
            Vitality = new Vitality(health);
            Position = position;
            Facing = facing;
            GuardPressed = int.MinValue;
        }

        public Vitality Vitality { get; internal set; }
        public Vector2 Position { get; internal set; }
        public Vector2 Facing { get; internal set; }
        public Strike Move { get; internal set; }
        public int Elapsed { get; internal set; }
        public AttackPhase Phase => Move.At(Elapsed);
        public bool Guarding { get; internal set; }
        public bool Moving { get; internal set; }
        public int DodgeUntil { get; internal set; }
        public ContactResult Contact { get; internal set; }
        internal int GuardPressed;
        internal int DownTick;
    }

    public struct RaidState
    {
        public RaidActor Sword { get; internal set; }
        public RaidActor Bow { get; internal set; }
        public RaidActor Boss { get; internal set; }
        public RaidActor Player(int seat) => seat == 0 ? Sword : seat == 1 ? Bow : throw new ArgumentOutOfRangeException(nameof(seat));
        public int Tick { get; internal set; }
        public int Target { get; internal set; }
        public int RescueProgress { get; internal set; }
        public int RescueRemaining { get; internal set; }
        public bool RescueUsed { get; internal set; }
        public RaidOutcome Outcome { get; internal set; }
        public ArrowFlight? Arrow { get; internal set; }
        public int? ArrowsRemaining { get; internal set; }
        internal int Chain, ChainMove, NextAttack;
        internal int Pattern;
    }

    public static class RaidRules
    {
        public const int StepsPerSecond = 60;
        public const float HalfWidth = 3.75f;
        public const float HalfDepth = 5.3f;
        private static readonly Strike SwordStrike = new Strike(11, 5, 18, 14, 15, 2.25f, 105);

        public static RaidState Start(RaidBalance rules) => new RaidState
        {
            Sword = new RaidActor(rules.Health, new Vector2(-1.25f, -2.8f), Vector2.UnitY),
            Bow = new RaidActor(rules.Health, new Vector2(1.35f, -3.5f), Vector2.UnitY),
            Boss = new RaidActor(rules.BossHealth, new Vector2(0, 2.4f), -Vector2.UnitY),
            Target = -1,
            NextAttack = 35
        };

        public static RaidState Start(RaidBalance rules, Vitality sword, Vitality bow, int arrows)
        {
            if (arrows < 0) throw new ArgumentOutOfRangeException(nameof(arrows));
            var state = Start(rules);
            var first = state.Sword;
            var second = state.Bow;
            first.Vitality = Carry(sword);
            second.Vitality = Carry(bow);
            state.Sword = first;
            state.Bow = second;
            state.ArrowsRemaining = arrows;
            return state;

            Vitality Carry(Vitality actor) => new Vitality(
                actor.Alive ? Math.Min(actor.Health, rules.Health) : rules.RescuedHealth,
                Math.Clamp(actor.Posture, 0, rules.Posture - 1));
        }

        public static RaidState Step(RaidBalance rules, RaidState state, RaidInput swordInput, RaidInput bowInput)
        {
            if (state.Outcome != RaidOutcome.Fighting) return state;
            state.Tick++;
            var sword = state.Sword;
            var bow = state.Bow;
            var boss = state.Boss;
            sword.Contact = bow.Contact = boss.Contact = ContactResult.Miss;
            UpdatePlayer(ref sword, swordInput, boss.Position, SwordStrike, state.Tick, rules.Posture);
            if (state.ArrowsRemaining == 0 && bowInput.Attack)
                bowInput = new RaidInput(bowInput.Move, guard: bowInput.Guard, dodge: bowInput.Dodge, rescue: bowInput.Rescue);
            UpdatePlayer(ref bow, bowInput, boss.Position, BowRules.Shot, state.Tick, rules.Posture);
            UpdateBoss(rules, ref state, ref boss, sword, bow);

            if (sword.Vitality.Alive && sword.Phase == AttackPhase.Active && sword.Elapsed == sword.Move.Windup &&
                InArc(sword, boss, sword.Move))
                Hit(ref sword, ref boss, sword.Move, state.Tick, rules.Posture, rules.BossPosture, false);
            AdvanceArrow(rules, ref state, ref bow, ref boss);
            if (boss.Vitality.Alive && !boss.Vitality.Broken(state.Tick) && boss.Phase == AttackPhase.Active &&
                boss.Elapsed == boss.Move.Windup)
            {
                if (InArc(boss, sword, boss.Move))
                    Hit(ref boss, ref sword, boss.Move, state.Tick, rules.BossPosture, rules.Posture, true);
                if (!boss.Vitality.Broken(state.Tick) && InArc(boss, bow, boss.Move))
                    Hit(ref boss, ref bow, boss.Move, state.Tick, rules.BossPosture, rules.Posture, false);
            }

            if (boss.Vitality.Alive)
                ResolveRescue(rules, ref state, ref sword, ref bow, swordInput.Rescue, bowInput.Rescue);
            else
                state.Outcome = RaidOutcome.Victory;
            state.Sword = sword;
            state.Bow = bow;
            state.Boss = boss;
            return state;
        }

        public static int ChooseTarget(Vector2 boss, Vector2 sword, bool swordAlive, Vector2 bow, bool bowAlive)
        {
            if (!swordAlive) return bowAlive ? 1 : -1;
            return !bowAlive || Vector2.DistanceSquared(boss, sword) <= Vector2.DistanceSquared(boss, bow) ? 0 : 1;
        }

        private static void UpdatePlayer(ref RaidActor actor, RaidInput input, Vector2 boss, Strike attack, int tick, int posture)
        {
            actor.Moving = false;
            if (!actor.Vitality.Alive) return;
            AdvanceMove(ref actor);
            if (actor.Vitality.Broken(tick))
            {
                actor.Guarding = false;
                actor.Move = default;
                return;
            }
            actor.Vitality = CombatRules.Recover(actor.Vitality, tick, actor.Phase == AttackPhase.Ready, posture);
            actor.Facing = Direction(boss - actor.Position, actor.Facing);
            bool ready = actor.Phase == AttackPhase.Ready;
            bool guard = ready && tick >= actor.DodgeUntil && input.Guard;
            if (guard && !actor.Guarding) actor.GuardPressed = tick;
            actor.Guarding = guard;
            bool rescuing = input.Rescue;
            if (ready && !guard && !rescuing && tick >= actor.DodgeUntil)
            {
                if (input.Dodge) actor.DodgeUntil = tick + CombatRules.DodgeTicks;
                else if (input.Attack) Begin(ref actor, attack, actor.Facing);
            }
            Vector2 travel = input.Move;
            if (tick < actor.DodgeUntil && travel.LengthSquared() < .01f) travel = -actor.Facing;
            if (travel.LengthSquared() > 1) travel = Vector2.Normalize(travel);
            float speed = tick < actor.DodgeUntil ? 6.4f : rescuing ? 0 : guard ? 1.45f : ready ? 3.75f : 1.45f;
            Move(ref actor, travel * (speed / StepsPerSecond));
        }

        private static void UpdateBoss(RaidBalance rules, ref RaidState state, ref RaidActor boss, RaidActor sword, RaidActor bow)
        {
            boss.Moving = false;
            if (boss.Vitality.Broken(state.Tick))
            {
                boss.Move = default;
                state.Target = -1;
                state.NextAttack = state.Tick + rules.BossCooldown;
                return;
            }
            boss.Vitality = CombatRules.Recover(boss.Vitality, state.Tick, boss.Phase == AttackPhase.Ready, rules.BossPosture);
            bool wasAttacking = boss.Phase != AttackPhase.Ready;
            AdvanceMove(ref boss);
            if (boss.Phase != AttackPhase.Ready) return;
            if (wasAttacking)
            {
                var chain = Pattern(rules, state.Pattern);
                if (++state.ChainMove < chain.Length && StartBossMove(ref state, ref boss, sword, bow, chain[state.ChainMove]))
                    return;
                state.Target = -1;
                state.NextAttack = state.Tick + rules.BossCooldown;
            }
            int target = ChooseTarget(boss.Position, sword.Position, sword.Vitality.Alive, bow.Position, bow.Vitality.Alive);
            if (target < 0) return;
            Vector2 offset = (target == 0 ? sword.Position : bow.Position) - boss.Position;
            boss.Facing = Direction(offset, boss.Facing);
            if (offset.LengthSquared() > 1.68f * 1.68f)
            {
                Move(ref boss, boss.Facing * (rules.BossSpeed / StepsPerSecond));
                return;
            }
            if (state.Tick < state.NextAttack) return;
            state.Pattern = boss.Vitality.Health * 2 <= rules.BossHealth ? 2 : state.Chain++ % 2;
            state.ChainMove = 0;
            StartBossMove(ref state, ref boss, sword, bow, Pattern(rules, state.Pattern)[0]);
        }

        private static Strike[] Pattern(RaidBalance rules, int pattern) =>
            pattern == 2 ? rules.Desperation : pattern == 1 ? rules.FollowUp : rules.Opening;

        private static bool StartBossMove(ref RaidState state, ref RaidActor boss, RaidActor sword, RaidActor bow, Strike move)
        {
            state.Target = ChooseTarget(boss.Position, sword.Position, sword.Vitality.Alive, bow.Position, bow.Vitality.Alive);
            if (state.Target < 0) return false;
            Vector2 target = state.Target == 0 ? sword.Position : bow.Position;
            Begin(ref boss, move, Direction(target - boss.Position, boss.Facing));
            return true;
        }

        private static void AdvanceArrow(RaidBalance rules, ref RaidState state, ref RaidActor bow, ref RaidActor boss)
        {
            if (bow.Vitality.Alive && bow.Phase == AttackPhase.Active && bow.Elapsed == bow.Move.Windup && state.Arrow == null)
            {
                state.Arrow = BowRules.Launch(Point(bow.Position, 1.16f), Point(boss.Position, 1.1f),
                    Point(Direction(boss.Position - bow.Position, bow.Facing), 0));
                if (state.ArrowsRemaining.HasValue) state.ArrowsRemaining--;
            }
            if (state.Arrow is not ArrowFlight flight) return;
            var next = BowRules.Advance(flight, 1f / StepsPerSecond);
            Vector3 segment = next.Position - flight.Position;
            Vector3 center = Point(boss.Position, 1.1f);
            float fraction = Math.Clamp(Vector3.Dot(center - flight.Position, segment) / Math.Max(.0001f, segment.LengthSquared()), 0, 1);
            if (Vector3.DistanceSquared(flight.Position + segment * fraction, center) <= .62f * .62f)
            {
                var shot = BowRules.Shot;
                if (boss.Phase == AttackPhase.Recovery)
                    shot = new Strike(shot.Windup, shot.Active, shot.Recovery, shot.Damage, 24, shot.Reach, shot.Arc);
                Hit(ref bow, ref boss, shot, state.Tick, rules.Posture, rules.BossPosture, false);
                state.Arrow = null;
            }
            else state.Arrow = next.Age >= BowRules.FlightLifetime || next.Position.Y < 0 ? null : next;
        }

        private static void ResolveRescue(RaidBalance rules, ref RaidState state, ref RaidActor sword, ref RaidActor bow,
            bool swordRescues, bool bowRescues)
        {
            if (sword.Vitality.Alive && bow.Vitality.Alive) return;
            if (state.RescueUsed || !sword.Vitality.Alive && !bow.Vitality.Alive)
            {
                state.Outcome = RaidOutcome.Defeat;
                return;
            }

            ref RaidActor down = ref (!sword.Vitality.Alive ? ref sword : ref bow);
            RaidActor helper = sword.Vitality.Alive ? sword : bow;
            bool holding = sword.Vitality.Alive ? swordRescues : bowRescues;
            if (down.DownTick == 0) down.DownTick = state.Tick;
            state.RescueRemaining = Math.Max(0, rules.RescueWindow - (state.Tick - down.DownTick));
            if (state.RescueRemaining == 0)
            {
                state.Outcome = RaidOutcome.Defeat;
                return;
            }
            bool interrupted = helper.Contact is ContactResult.Hit or ContactResult.Break;
            bool canHelp = holding && !interrupted && !helper.Vitality.Broken(state.Tick) &&
                state.Tick >= helper.DodgeUntil && helper.Phase == AttackPhase.Ready &&
                Vector2.DistanceSquared(helper.Position, down.Position) <= rules.RescueReach * rules.RescueReach;
            state.RescueProgress = canHelp ? state.RescueProgress + 1 : 0;
            if (state.RescueProgress < rules.RescueHold) return;
            down = new RaidActor(rules.RescuedHealth, down.Position, down.Facing);
            state.RescueProgress = state.RescueRemaining = 0;
            state.RescueUsed = true;
        }

        private static void Hit(ref RaidActor source, ref RaidActor target, Strike attack, int tick,
            int sourcePosture, int targetPosture, bool canDeflect)
        {
            Vector2 toward = Direction(source.Position - target.Position, target.Facing);
            var result = CombatRules.Resolve(source.Vitality, target.Vitality, attack, tick,
                canDeflect ? target.GuardPressed : int.MinValue, target.Guarding,
                Vector2.Dot(target.Facing, toward) > .35f, tick < target.DodgeUntil, sourcePosture, targetPosture);
            source.Vitality = result.Attacker;
            target.Vitality = result.Defender;
            target.Contact = result.Result;
        }

        private static bool InArc(RaidActor source, RaidActor target, Strike attack)
        {
            var offset = target.Position - source.Position;
            return target.Vitality.Alive && offset.LengthSquared() <= attack.Reach * attack.Reach &&
                Vector2.Dot(Direction(offset, source.Facing), source.Facing) >= Math.Cos(attack.Arc * Math.PI / 360);
        }

        private static void AdvanceMove(ref RaidActor actor)
        {
            if (actor.Phase != AttackPhase.Ready && ++actor.Elapsed >= actor.Move.Duration) actor.Move = default;
        }

        private static void Begin(ref RaidActor actor, Strike move, Vector2 facing)
        {
            actor.Move = move;
            actor.Elapsed = 0;
            actor.Facing = facing;
        }

        private static void Move(ref RaidActor actor, Vector2 displacement)
        {
            var next = Vector2.Clamp(actor.Position + displacement, new Vector2(-HalfWidth, -HalfDepth), new Vector2(HalfWidth, HalfDepth));
            actor.Moving = Vector2.DistanceSquared(next, actor.Position) > .000001f;
            actor.Position = next;
        }

        private static Vector2 Direction(Vector2 offset, Vector2 fallback) =>
            offset.LengthSquared() > .000001f ? Vector2.Normalize(offset) : fallback;

        private static Vector3 Point(Vector2 planar, float height) => new Vector3(planar.X, height, planar.Y);
    }
}
