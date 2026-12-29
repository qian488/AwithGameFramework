using System;
using System.Collections.Generic;
using System.Numerics;
using Test.Domain.Combat;

namespace Test.Application.Combat
{
    public enum Encounter { Practice, Courtyard, Gate, Cleared }
    public enum AdventurePracticeStage { None, Guard, Dodge, Complete }
    public enum RunStatus { Fighting, Proceed, Paused, Defeated, Victory }
    public enum PlayerWeapon { Sword, Bow }

    [Flags]
    public enum CombatButtons
    {
        None = 0, Attack = 1, Guard = 2, Dodge = 4, Lock = 8, Finish = 16,
        EquipSword = 32, EquipBow = 64, AttackPressed = 128, AttackReleased = 256
    }

    public interface ICombatSpace
    {
        void Reset(Encounter encounter, int actorCount);
        Vector3 Position(int actor);
        void Move(int actor, Vector3 displacement);
        void Sweep(int actor, Vector3 facing, Strike strike, List<int> contacts);
        bool TraceArrow(Vector3 from, Vector3 to, out int target);
    }

    public readonly struct FighterView
    {
        internal FighterView(Vitality vitality, int healthLimit, int postureLimit, Vector3 facing, AttackPhase phase,
            float phaseProgress, bool guarding, bool dodging, bool moving, int segment, bool broken, float attackArc,
            StrikeKind strikeKind = StrikeKind.Normal, int comboStep = 0, int comboLength = 0, bool isBoss = false)
        {
            Vitality = vitality;
            HealthLimit = healthLimit;
            PostureLimit = postureLimit;
            Facing = facing;
            Phase = phase;
            PhaseProgress = phaseProgress;
            Guarding = guarding;
            Dodging = dodging;
            Moving = moving;
            Segment = segment;
            Broken = broken;
            AttackArc = attackArc;
            StrikeKind = strikeKind;
            ComboStep = comboStep;
            ComboLength = comboLength;
            IsBoss = isBoss;
        }

        public Vitality Vitality { get; }
        public int HealthLimit { get; }
        public int PostureLimit { get; }
        public Vector3 Facing { get; }
        public AttackPhase Phase { get; }
        public float PhaseProgress { get; }
        public bool Guarding { get; }
        public bool Dodging { get; }
        public bool Moving { get; }
        public int Segment { get; }
        public bool Broken { get; }
        public float AttackArc { get; }
        public StrikeKind StrikeKind { get; }
        public int ComboStep { get; }
        public int ComboLength { get; }
        public bool IsBoss { get; }
    }

    public readonly struct CombatCue
    {
        public CombatCue(int attacker, int target, ContactResult result)
            : this(attacker, target, result, false)
        {
        }

        internal CombatCue(int attacker, int target, ContactResult result, bool isArrow)
        {
            Attacker = attacker;
            Target = target;
            Result = result;
            IsArrow = isArrow;
        }

        public int Attacker { get; }
        public int Target { get; }
        public ContactResult Result { get; }
        public bool IsArrow { get; }
    }

    public sealed class CombatRun
    {
        public const int StepsPerSecond = 60;
        public const int FinishHoldTicks = 21;
        public const int BowInterruptBonusPosture = 18;
        public const int DeflectMomentumThreshold = 3;
        public const int PerfectDodgeCounterTicks = 120;
        public const int GuardBufferTicks = 6;
        public const int RecoveryGuardCancelTicks = 6;
        private const int LateGuardWindowTicks = 6;
        private const int BufferTicks = 12;
        private const float FinishReach = 2.65f;
        private static readonly Strike[] PlayerMoves = { new Strike(11, 5, 18, 14, 15, 2.25f, 105) };
        private static readonly Strike[] BowMoves = { BowRules.Shot };
        private static readonly Strike[] Quick = { new Strike(32, 4, 27, 18, 18, 2.15f, 90) };
        private static readonly Strike[] PracticeCut = { new Strike(54, 6, 36, 10, 15, 2.7f, 120) };
        private Strike[] trialMoves;
        public TrialOpponent TrialOpponent { get; private set; }
        private static readonly Strike[] Heavy = { new Strike(56, 5, 38, 32, 27, 2.55f, 100, StrikeKind.Heavy) };
        private static readonly Strike[] Double =
        {
            new Strike(31, 4, 5, 20, 19, 2.35f, 95, StrikeKind.Combo),
            new Strike(14, 4, 32, 23, 20, 2.4f, 100, StrikeKind.Combo)
        };
        private readonly ICombatSpace space;
        private readonly Fighter[] fighters = new Fighter[4];
        private readonly List<int> contacts = new List<int>(8);
        private readonly List<ArrowFlight> arrows = new List<ArrowFlight>(2);
        private RunStatus beforePause;
        private CombatButtons pending;
        private int pendingTick;
        private int expires;
        private int guardBufferUntil;
        private int lastPlayerCleanHitTick = int.MinValue;
        private int nextAttack;
        private int eliteMove;
        private int nextEnemy = 1;
        private CombatButtons requested;
        private int finishHoldTarget;
        private int finishHoldStarted;

        public CombatRun(ICombatSpace space, CombatMap map = null) : this(space, map, teachDefense: false)
        {
        }

        public CombatRun(ICombatSpace space, CombatMap map, bool teachDefense)
        {
            this.space = space ?? throw new ArgumentNullException(nameof(space));
            if (teachDefense && map == null) throw new ArgumentNullException(nameof(map));
            Map = map;
            PracticeStage = teachDefense ? AdventurePracticeStage.Guard : AdventurePracticeStage.None;
            AirborneArrows = arrows.AsReadOnly();
            Reset(map == null || teachDefense ? Encounter.Practice : Encounter.Courtyard);
        }

        public event Action<CombatCue> Cue;
        internal event Action Stepped;
        public event Action Rebuilt;
        public CombatMap Map { get; }
        public Encounter Encounter { get; private set; }
        public AdventurePracticeStage PracticeStage { get; private set; }
        public RunStatus Status { get; private set; }
        public int Tick { get; private set; }
        public int Count { get; private set; }
        public int Locked { get; private set; }
        public int AttackOwner { get; private set; }
        public PlayerWeapon Weapon { get; private set; }
        public int ArrowsRemaining { get; private set; }
        public int QuiverCapacity { get; private set; } = BowRules.QuiverCapacity;
        public int RunDeflectCount { get; private set; }
        public int RunDeflectStreak { get; private set; }
        public int RunBestDeflectStreak { get; private set; }
        public bool HasDeflectMomentum => RunDeflectStreak >= DeflectMomentumThreshold;
        public int RunFinishCount { get; private set; }
        public int RunBowInterruptCount { get; private set; }
        public int RunPerfectDodgeCount { get; private set; }
        public bool HasPerfectDodgeCounter => perfectDodgeCounterUntil > Tick;
        public int PerfectDodgeCounterRemaining => Math.Max(0, perfectDodgeCounterUntil - Tick);
        public int RunDamageTaken { get; private set; }
        public int RunEarlyGuardCount { get; private set; }
        public int RunLateGuardHitCount { get; private set; }
        public int RunBufferedActionCount { get; private set; }
        public int RunRecoveryCancelGuardCount { get; private set; }
        public int RunHitsTakenDuringRecovery { get; private set; }
        public int RunHitsTakenNormal { get; private set; }
        public int RunHitsTakenHeavy { get; private set; }
        public int RunHitsTakenCombo { get; private set; }
        public bool LastContactWasBowInterrupt { get; private set; }
        public bool LastContactWasPerfectDodgeCounter { get; private set; }
        private int perfectDodgeCounterUntil;
        private int? expeditionArrows;
        private int expeditionPosture;
        private int expeditionPostureLimit = 100;
        private int expeditionRecoveryBonus;
        private AdventureCombatBalance? adventureBalance;
        private AdventureRegionId adventureRegion;

        internal void ConfigureAdventure(AdventureRegionId region, AdventureCombatBalance balance)
        {
            bool starting = !adventureBalance.HasValue && Tick == 0;
            adventureRegion = region;
            adventureBalance = balance;
            QuiverCapacity = balance.PlayerQuiverCapacity;
            ArrowsRemaining = starting ? QuiverCapacity : Math.Min(ArrowsRemaining, QuiverCapacity);
            fighters[0].ApplyLimits(balance.PlayerMaxHealth, balance.PlayerMaxPosture, starting);
            for (int actor = 1; actor < Count; actor++)
            {
                var fighter = fighters[actor];
                if (fighter.Enemy == null) continue;
                fighter.ApplyLimits(Scale(fighter.Enemy.Health, balance.EnemyHealthMultiplier),
                    Scale(fighter.Enemy.Posture, balance.EnemyPostureMultiplier), starting);
            }
        }

        public void ConfigureExpeditionKit(int arrows, int capacity, int posture, int postureLimit, int recoveryBonus)
        {
            if (arrows < 0 || arrows > capacity || posture < 0 || posture >= postureLimit || recoveryBonus < 0 || recoveryBonus >= 12)
                throw new ArgumentOutOfRangeException(nameof(arrows), "Invalid expedition supplies.");
            expeditionArrows = arrows;
            QuiverCapacity = capacity;
            expeditionPosture = posture;
            expeditionPostureLimit = postureLimit;
            expeditionRecoveryBonus = recoveryBonus;
            ArrowsRemaining = arrows;
            fighters[0] = new Fighter(100, postureLimit, Vector3.UnitZ) { Life = new Vitality(100, posture) };
        }

        public bool ApplyPlayerTonic(int healthRestore, int postureRelief)
        {
            if (Status != RunStatus.Fighting) return false;
            var player = fighters[0];
            if (!player.Life.Alive) return false;
            int restore = Math.Max(0, healthRestore);
            int relief = Math.Max(0, postureRelief);
            int nextHealth = Math.Min(player.MaxHealth, player.Life.Health + restore);
            int nextPosture = Math.Max(0, player.Life.Posture - relief);
            int nextBrokenUntil = relief > 0 && nextPosture < player.MaxPosture ? 0 : player.Life.BrokenUntil;
            player.Life = new Vitality(nextHealth, nextPosture, nextBrokenUntil);
            return true;
        }

        public bool ApplyPlayerTechniqueBurst(int healthDamage, int postureDamage, float reach = 3.8f)
        {
            if (Status != RunStatus.Fighting || PracticeStage != AdventurePracticeStage.None || reach <= 0f) return false;
            var player = fighters[0];
            if (!player.Life.Alive || player.Life.Broken(Tick)) return false;
            int target = Locked > 0 && Locked < Count && fighters[Locked].Life.Alive && Distance(Locked) <= reach
                ? Locked
                : Closest(reach);
            if (target <= 0) return false;
            var defender = fighters[target];
            var burst = new Strike(0, 1, 0, Math.Max(0, healthDamage), Math.Max(0, postureDamage), reach, 360f);
            var outcome = CombatRules.Resolve(player.Life, defender.Life, burst, Tick, int.MinValue,
                false, false, false, player.MaxPosture, defender.MaxPosture);
            player.Life = outcome.Attacker;
            defender.Life = outcome.Defender;
            player.LastContact = defender.LastContact = Tick;
            LastContactWasBowInterrupt = false;
            LastContactWasPerfectDodgeCounter = false;
            if (!defender.Life.Alive || defender.Life.Broken(Tick)) Cancel(target);
            if (Locked == target && !defender.Life.Alive) Locked = Closest(14);
            Cue?.Invoke(new CombatCue(0, target, outcome.Result, Weapon == PlayerWeapon.Bow));
            UpdateEncounterClearState();
            return true;
        }
        public IReadOnlyList<ArrowFlight> AirborneArrows { get; }
        public bool CanFinish => CanStartSwordAction(fighters[0]) && FindFinish() > 0;

        public bool CanStartSwordCounter(int target)
        {
            if (Status != RunStatus.Fighting || target <= 0 || target >= Count || !CanStartSwordAction(fighters[0]))
                return false;

            Fighter opponent = fighters[target];
            if (Phase(opponent) != AttackPhase.Recovery || opponent.Segment + 1 != opponent.Moves.Length) return false;

            Strike sword = PlayerMoves[0];
            Strike opponentStrike = opponent.Moves[opponent.Segment];
            int recoveryTicksLeft = opponentStrike.Duration - (Tick - opponent.AttackStart);
            // The queued input starts on the next simulation tick.
            return recoveryTicksLeft > sword.Windup + 1 && Distance(target) <= sword.Reach;
        }

        public bool CanStartBowShotDuringEnemyWindup()
        {
            if (Status != RunStatus.Fighting || Weapon != PlayerWeapon.Bow || ArrowsRemaining <= 0 ||
                Locked == 0 || Locked != AttackOwner || !CanStartWeaponAction(fighters[0]))
                return false;

            Fighter opponent = fighters[Locked];
            if (Phase(opponent) != AttackPhase.Windup) return false;

            float distance = Distance(Locked);
            if (distance > BowRules.AimDistance) return false;
            int flightTicks = (int)Math.Ceiling(BowRules.EstimateFlightTime(distance) * StepsPerSecond);
            int windupTicksLeft = opponent.Moves[opponent.Segment].Windup - (Tick - opponent.AttackStart);
            return windupTicksLeft > BowRules.Shot.Windup + 1 + flightTicks;
        }

        public bool IsHoldingFinish => finishHoldTarget != 0;
        public float FinishHoldProgress => IsHoldingFinish ? (Tick - finishHoldStarted) / (float)FinishHoldTicks : 0;
        private int PlayerDeflectWindow => adventureBalance?.PlayerDeflectTicks ?? CombatRules.DeflectTicks;
        public int DeflectRemaining => Math.Max(0, PlayerDeflectWindow - (int)Math.Min(int.MaxValue, Tick - (long)fighters[0].GuardPressed));
        public BossPhase? ActiveBossPhase =>
            adventureBalance.HasValue && Encounter == Encounter.Gate && Count > 1 && fighters[1].Life.Alive
                ? RainPassAdventureRules.EvaluateBossPhase(adventureRegion, fighters[1].Life.Health, fighters[1].MaxHealth)
                : (BossPhase?)null;

        public bool CycleLockedTarget(int direction = 1)
        {
            if (Status != RunStatus.Fighting && Status != RunStatus.Proceed) return false;
            var candidates = new List<(int Actor, float Angle)>(Count);
            Vector3 playerPos = space.Position(0);
            Vector3 forward = Horizontal(fighters[0].Facing, Vector3.UnitZ);
            Vector3 right = Vector3.Cross(Vector3.UnitY, forward);
            for (int actor = 1; actor < Count; actor++)
            {
                if (!fighters[actor].Life.Alive) continue;
                Vector3 toEnemy = space.Position(actor) - playerPos;
                if (toEnemy.Length() > 14f) continue;
                Vector3 flat = Horizontal(toEnemy, forward);
                float angle = (float)Math.Atan2(Vector3.Dot(flat, right), Vector3.Dot(flat, forward));
                candidates.Add((actor, angle));
            }
            if (candidates.Count == 0) return false;
            candidates.Sort((a, b) =>
            {
                int cmp = a.Angle.CompareTo(b.Angle);
                return cmp != 0 ? cmp : a.Actor.CompareTo(b.Actor);
            });
            if (Locked == 0 || !fighters[Locked].Life.Alive)
            {
                Locked = Closest(14f);
                return Locked != 0;
            }
            if (candidates.Count == 1) return false;
            int currentIndex = candidates.FindIndex(item => item.Actor == Locked);
            if (currentIndex < 0)
            {
                Locked = candidates[0].Actor;
                return true;
            }
            int step = direction >= 0 ? 1 : -1;
            int nextIndex = (currentIndex + step + candidates.Count) % candidates.Count;
            Locked = candidates[nextIndex].Actor;
            return true;
        }

        public FighterView View(int actor)
        {
            var fighter = fighters[actor];
            var phase = Phase(fighter);
            float progress = 0;
            StrikeKind strikeKind = StrikeKind.Normal;
            int comboStep = 0;
            int comboLength = fighter.Moves?.Length ?? 0;
            if (phase != AttackPhase.Ready)
            {
                var strike = fighter.Moves[fighter.Segment];
                int elapsed = Tick - fighter.AttackStart;
                progress = phase == AttackPhase.Windup ? (float)elapsed / strike.Windup
                    : phase == AttackPhase.Active ? (float)(elapsed - strike.Windup) / strike.Active
                    : (float)(elapsed - strike.Windup - strike.Active) / strike.Recovery;
                strikeKind = strike.Kind;
                comboStep = fighter.Segment + 1;
            }
            else if (fighter.Moves != null)
            {
                strikeKind = fighter.Moves[fighter.Segment].Kind;
                comboStep = fighter.Segment + 1;
            }

            return new FighterView(fighter.Life, fighter.MaxHealth, fighter.MaxPosture, fighter.Facing, phase,
                progress, fighter.Guarding, fighter.DodgeUntil > Tick, fighter.Moving, fighter.Segment, fighter.Life.Broken(Tick),
                fighter.Moves == null ? 0 : fighter.Moves[fighter.Segment].Arc,
                strikeKind, comboStep, comboLength, actor > 0 && Encounter == Encounter.Gate);
        }

        public void Queue(CombatButtons buttons)
        {
            if (Status == RunStatus.Fighting || Status == RunStatus.Proceed) requested |= buttons;
        }

        public void TogglePause()
        {
            if (Status == RunStatus.Paused) Status = beforePause;
            else if (Status == RunStatus.Fighting || Status == RunStatus.Proceed)
            {
                beforePause = Status;
                Status = RunStatus.Paused;
                requested = pending = CombatButtons.None;
                finishHoldTarget = 0;
                fighters[0].GuardPressed = int.MinValue;
                fighters[0].Guarding = false;
            }
        }

        public void Retry()
        {
            ResetRunMetrics();
            Reset(Encounter == Encounter.Cleared ? Encounter.Gate : Encounter);
        }

        public bool EnterCourtyardAfterPractice()
        {
            if (PracticeStage == AdventurePracticeStage.None) return false;
            PracticeStage = AdventurePracticeStage.None;
            Reset(Encounter.Courtyard);
            return true;
        }

        public bool EnterGateViaShortcut()
        {
            if (TrialOpponent != null || PracticeStage != AdventurePracticeStage.None) return false;
            if (Status != RunStatus.Fighting && Status != RunStatus.Proceed) return false;
            if (Encounter != Encounter.Courtyard && Encounter != Encounter.Practice) return false;
            Reset(Encounter.Gate);
            return true;
        }

        public void Restart()
        {
            expeditionArrows = null;
            expeditionPosture = expeditionRecoveryBonus = 0;
            adventureBalance = null;
            QuiverCapacity = BowRules.QuiverCapacity;
            PracticeStage = AdventurePracticeStage.None;
            TrialOpponent = null;
            trialMoves = null;
            ResetRunMetrics();
            Reset(Map == null ? Encounter.Practice : Encounter.Courtyard);
        }

        public void StartTrial(TrialOpponent opponent)
        {
            if (Map != null) throw new InvalidOperationException("Trials require the original Rain Pass route.");
            TrialOpponent = opponent ?? throw new ArgumentNullException(nameof(opponent));
            trialMoves = new[] { opponent.Strike };
            ResetRunMetrics();
            Reset(Encounter.Practice);
        }

        private void ResetRunMetrics()
        {
            RunDeflectCount = 0;
            RunDeflectStreak = 0;
            RunBestDeflectStreak = 0;
            RunFinishCount = 0;
            RunBowInterruptCount = 0;
            RunPerfectDodgeCount = 0;
            RunDamageTaken = 0;
            RunEarlyGuardCount = 0;
            RunLateGuardHitCount = 0;
            RunBufferedActionCount = 0;
            RunRecoveryCancelGuardCount = 0;
            RunHitsTakenDuringRecovery = 0;
            RunHitsTakenNormal = 0;
            RunHitsTakenHeavy = 0;
            RunHitsTakenCombo = 0;
            perfectDodgeCounterUntil = 0;
            guardBufferUntil = 0;
            lastPlayerCleanHitTick = int.MinValue;
            LastContactWasBowInterrupt = false;
            LastContactWasPerfectDodgeCounter = false;
        }

        public void Step(Vector3 move, Vector3 look, bool guard, Vector3? arrowAim = null)
        {
            if ((Status != RunStatus.Fighting && Status != RunStatus.Proceed) || PracticeStage == AdventurePracticeStage.Complete) return;
            StepCombat(move, look, guard, arrowAim);
            Stepped?.Invoke();
        }

        private void StepCombat(Vector3 move, Vector3 look, bool guard, Vector3? arrowAim)
        {
            Tick++;
            var pressed = requested;
            requested = CombatButtons.None;
            if (PracticeStage != AdventurePracticeStage.None)
                pressed &= CombatButtons.Guard | CombatButtons.Dodge | CombatButtons.Lock;
            var player = fighters[0];
            if ((pressed & CombatButtons.Lock) != 0) Locked = Locked == 0 ? Closest(14) : 0;
            if (Locked != 0 && !fighters[Locked].Life.Alive) Locked = Closest(14);
            if (player.Moves == null && Tick >= player.DodgeUntil && Tick >= player.ActionUntil && !player.Life.Broken(Tick))
            {
                if ((pressed & CombatButtons.EquipSword) != 0) Weapon = PlayerWeapon.Sword;
                else if ((pressed & CombatButtons.EquipBow) != 0)
                {
                    Weapon = PlayerWeapon.Bow;
                    player.GuardPressed = int.MinValue;
                }
            }
            bool guardPressed = (pressed & CombatButtons.Guard) != 0;
            if (guardPressed && lastPlayerCleanHitTick != int.MinValue && Tick - lastPlayerCleanHitTick <= LateGuardWindowTicks)
            {
                RunLateGuardHitCount++;
                lastPlayerCleanHitTick = int.MinValue;
            }

            // Sekiro-style late-recovery guard cancel: allow cancelling the final ticks of sword Recovery into Guard.
            if (guardPressed && Weapon == PlayerWeapon.Sword && player.Moves != null && !player.Life.Broken(Tick) &&
                Tick >= player.DodgeUntil && Phase(player) == AttackPhase.Recovery)
            {
                Strike currentStrike = player.Moves[player.Segment];
                int recoveryLeft = currentStrike.Duration - (Tick - player.AttackStart);
                if (recoveryLeft <= RecoveryGuardCancelTicks)
                {
                    Cancel(0);
                    RunRecoveryCancelGuardCount++;
                }
            }

            bool canGuard = Weapon == PlayerWeapon.Sword && player.Moves == null && !player.Life.Broken(Tick) && Tick >= player.DodgeUntil;
            if (guardPressed)
            {
                if (canGuard)
                {
                    player.GuardPressed = Tick;
                    guardBufferUntil = 0;
                }
                else if (Weapon == PlayerWeapon.Sword && !player.Life.Broken(Tick))
                {
                    guardBufferUntil = Tick + GuardBufferTicks;
                }
            }
            else if (canGuard && guardBufferUntil >= Tick)
            {
                player.GuardPressed = Tick;
                guardBufferUntil = 0;
                RunBufferedActionCount++;
            }
            player.Guarding = (guard || player.GuardPressed == Tick) && canGuard;
            if (Tick >= expires) pending = CombatButtons.None;
            for (int actor = 0; actor < Count; actor++) Advance(actor);
            pressed = ResolveAttackGesture(pressed, player);
            if ((pressed & (CombatButtons.Attack | CombatButtons.Dodge | CombatButtons.Finish)) != 0)
            {
                pending = pressed & (CombatButtons.Attack | CombatButtons.Dodge | CombatButtons.Finish);
                pendingTick = Tick;
                expires = Tick + BufferTicks;
            }
            UpdatePlayer(move, look, player);
            for (int actor = 1; actor < Count; actor++) UpdateEnemy(actor);
            if (Weapon == PlayerWeapon.Sword) Contact(0);
            else if (Phase(player) == AttackPhase.Active) LooseArrow(player, arrowAim);
            AdvanceArrows();
            for (int actor = 1; actor < Count; actor++) Contact(actor);
            if (!player.Life.Alive)
            {
                Status = RunStatus.Defeated;
                finishHoldTarget = 0;
                perfectDodgeCounterUntil = 0;
                ReleaseAttacks();
                arrows.Clear();
                return;
            }
            UpdateEncounterClearState();
            float advanceDepth = Map != null ? Map.GateDepth + 1.5f : Encounter == Encounter.Practice ? 13.5f : 35.5f;
            if (Status == RunStatus.Proceed && space.Position(0).Z >= advanceDepth)
                Reset(Encounter + 1, carryExpeditionKit: true);
        }

        private void UpdateEncounterClearState()
        {
            if (Status == RunStatus.Fighting && Closest(float.PositiveInfinity) == 0)
            {
                if (TrialOpponent != null) Status = RunStatus.Victory;
                else if (Encounter == Encounter.Gate)
                {
                    Status = RunStatus.Victory;
                    Encounter = Encounter.Cleared;
                }
                else Status = RunStatus.Proceed;
                if (Status == RunStatus.Victory) arrows.Clear();
            }
        }

        private void Reset(Encounter encounter, bool carryExpeditionKit = false)
        {
            Encounter = encounter;
            Status = RunStatus.Fighting;
            Tick = Locked = AttackOwner = expires = guardBufferUntil = pendingTick = eliteMove = nextAttack = 0;
            lastPlayerCleanHitTick = int.MinValue;
            nextEnemy = 1;
            pending = requested = CombatButtons.None;
            finishHoldTarget = 0;
            perfectDodgeCounterUntil = 0;
            LastContactWasBowInterrupt = false;
            LastContactWasPerfectDodgeCounter = false;
            Weapon = PlayerWeapon.Sword;
            if (expeditionArrows.HasValue && !carryExpeditionKit)
                ArrowsRemaining = expeditionArrows.Value;
            else if (!expeditionArrows.HasValue && !(adventureBalance.HasValue && carryExpeditionKit))
                ArrowsRemaining = QuiverCapacity;
            arrows.Clear();
            Count = encounter == Encounter.Courtyard ? (Map?.Guards ?? 3) + 1 : 2;
            int startPosture = expeditionArrows.HasValue
                ? carryExpeditionKit ? Math.Min(fighters[0].Life.Posture, expeditionPostureLimit - 1) : expeditionPosture
                : 0;
            int maxHealth = adventureBalance?.PlayerMaxHealth ?? 100;
            int maxPosture = adventureBalance?.PlayerMaxPosture ?? (expeditionArrows.HasValue ? expeditionPostureLimit : 100);
            fighters[0] = new Fighter(maxHealth, maxPosture, Vector3.UnitZ);
            fighters[0].Life = new Vitality(maxHealth, startPosture);
            for (int actor = 1; actor < Count; actor++)
            {
                var enemy = Map == null ? null : encounter == Encounter.Gate ? Map.Boss : Map.Patrol;
                int health = TrialOpponent?.Health ?? enemy?.Health ?? (encounter == Encounter.Gate ? 140 : encounter == Encounter.Practice ? 65 : 54);
                int posture = TrialOpponent?.Posture ?? enemy?.Posture ?? (encounter == Encounter.Gate ? 128 : encounter == Encounter.Practice ? 66 : 72);
                if (adventureBalance.HasValue)
                {
                    health = Scale(health, adventureBalance.Value.EnemyHealthMultiplier);
                    posture = Scale(posture, adventureBalance.Value.EnemyPostureMultiplier);
                }
                fighters[actor] = new Fighter(health, posture, -Vector3.UnitZ) { NextAttack = 28 + actor * 12, Enemy = enemy };
            }
            space.Reset(encounter, Count);
            Rebuilt?.Invoke();
        }

        private CombatButtons ResolveAttackGesture(CombatButtons pressed, Fighter player)
        {
            if ((pressed & CombatButtons.AttackPressed) != 0)
            {
                finishHoldTarget = CanStartSwordAction(player) ? FindFinish() : 0;
                if (finishHoldTarget == 0) return pressed | CombatButtons.Attack;
                finishHoldStarted = Tick;
                pending &= ~CombatButtons.Attack;
            }

            if (finishHoldTarget == 0) return pressed;
            if (!CanStartSwordAction(player) || !IsFinishTarget(finishHoldTarget) ||
                ((pressed | pending) & (CombatButtons.Dodge | CombatButtons.Attack | CombatButtons.Finish)) != 0)
            {
                finishHoldTarget = 0;
                return pressed;
            }
            if ((pressed & CombatButtons.AttackReleased) != 0)
            {
                finishHoldTarget = 0;
                return pressed | CombatButtons.Attack;
            }
            if (Tick - finishHoldStarted >= FinishHoldTicks)
            {
                Finish(player, finishHoldTarget);
                finishHoldTarget = 0;
            }
            return pressed;
        }

        private bool CanStartSwordAction(Fighter player) => Weapon == PlayerWeapon.Sword && CanStartWeaponAction(player);

        private bool CanStartWeaponAction(Fighter player) => player.Moves == null &&
            player.Life.Alive && !player.Life.Broken(Tick) && Tick >= player.DodgeUntil && Tick >= player.ActionUntil;

        private void Finish(Fighter player, int target)
        {
            fighters[target].Life = CombatRules.Finish(fighters[target].Life, Tick, Distance(target), FinishReach);
            Cancel(target);
            player.ActionUntil = Tick + 20;
            RunFinishCount++;
            LastContactWasBowInterrupt = false;
            LastContactWasPerfectDodgeCounter = false;
            Cue?.Invoke(new CombatCue(0, target, ContactResult.Finish));
        }

        private void UpdatePlayer(Vector3 move, Vector3 look, Fighter player)
        {
            player.Moving = false;
            if (player.Life.Broken(Tick)) return;
            var direction = Locked == 0 ? (Weapon == PlayerWeapon.Sword && move.LengthSquared() > .01f ? move : look) : space.Position(Locked) - space.Position(0);
            if ((player.Moves == null || Weapon == PlayerWeapon.Bow && Phase(player) == AttackPhase.Windup) && Tick >= player.DodgeUntil)
                player.Facing = Horizontal(direction, player.Facing);
            if (player.Moves == null && Tick >= player.DodgeUntil)
            {
                if ((pending & CombatButtons.Finish) != 0)
                {
                    int target = CanStartSwordAction(player) ? FindFinish() : 0;
                    if (target != 0)
                    {
                        if (pendingTick < Tick) RunBufferedActionCount++;
                        Finish(player, target);
                    }
                    pending &= ~CombatButtons.Finish;
                }
                if (Tick < player.ActionUntil) return;
                if ((pending & CombatButtons.Dodge) != 0)
                {
                    if (pendingTick < Tick) RunBufferedActionCount++;
                    player.DodgeUntil = Tick + CombatRules.DodgeTicks;
                    player.DodgeDirection = Horizontal(move, -player.Facing);
                    player.GuardPressed = int.MinValue;
                    pending = CombatButtons.None;
                }
                else if ((pending & CombatButtons.Attack) != 0)
                {
                    if (Weapon == PlayerWeapon.Sword)
                    {
                        if (pendingTick < Tick) RunBufferedActionCount++;
                        Start(player, PlayerMoves);
                    }
                    else if (ArrowsRemaining > 0)
                    {
                        if (pendingTick < Tick) RunBufferedActionCount++;
                        Start(player, BowMoves);
                    }
                    pending = CombatButtons.None;
                }
            }
            if (Tick < player.DodgeUntil)
            {
                player.Guarding = false;
                space.Move(0, player.DodgeDirection * (.115f));
            }
            else if (player.Moves == null)
            {
                player.Moving = move.LengthSquared() > .01f;
                space.Move(0, move * ((player.Guarding ? 2.5f : 4.4f) / StepsPerSecond));
            }
            else if (Weapon == PlayerWeapon.Sword && Phase(player) == AttackPhase.Active) space.Move(0, player.Facing * .065f);
        }

        private void UpdateEnemy(int actor)
        {
            var fighter = fighters[actor];
            fighter.Moving = false;
            if (!fighter.Life.Alive || fighter.Life.Broken(Tick)) return;
            var toward = space.Position(0) - space.Position(actor);
            float distance = toward.Length();
            if (fighter.Moves != null)
            {
                var strike = fighter.Moves[fighter.Segment];
                int elapsed = Tick - fighter.AttackStart;
                if (elapsed < strike.Windup - 9) fighter.Facing = Horizontal(toward, fighter.Facing);
                if (elapsed == strike.Windup) space.Move(actor, fighter.Facing * (fighter.Enemy?.Lunge ?? .3f));
                return;
            }
            fighter.Facing = Horizontal(toward, fighter.Facing);
            fighter.Guarding = fighter.Enemy?.Guards == true && Tick >= fighter.RecoverGuardAt;
            if (distance > 9f) return;
            if (distance <= EnemyReach(fighter) && AttackOwner == 0 && Tick >= fighter.NextAttack && CanTakeTurn(actor))
            {
                AttackOwner = actor;
                nextEnemy = actor == Count - 1 ? 1 : actor + 1;
                var moves = EnemyMoves(fighter);
                fighter.AttacksTaken++;
                if (adventureBalance.HasValue && moves != null && PracticeStage == AdventurePracticeStage.None)
                    moves = ScaleAdventureAttack(fighter, moves);
                Start(fighter, trialMoves ?? moves ?? (Encounter == Encounter.Gate ? (eliteMove++ % 2 == 0 ? Heavy : Double) : Quick));
                return;
            }
            float spacing = AttackOwner == 0 ? 1.85f : 2.9f;
            if (distance > spacing || (AttackOwner != 0 && distance < 2.25f))
            {
                fighter.Moving = true;
                space.Move(actor, fighter.Facing * ((distance > spacing ? fighter.Enemy?.Speed ?? 2.5f : -1.35f) / StepsPerSecond));
            }
            else if (AttackOwner != 0)
            {
                fighter.Moving = true;
                var lateral = Vector3.Cross(Vector3.UnitY, fighter.Facing);
                space.Move(actor, lateral * ((actor % 2 == 0 ? 1f : -1f) / StepsPerSecond));
            }
        }

        private bool CanTakeTurn(int actor)
        {
            for (int offset = 0; offset < Count - 1; offset++)
            {
                int candidate = 1 + (nextEnemy - 1 + offset) % (Count - 1);
                var fighter = fighters[candidate];
                if (fighter.Life.Alive && !fighter.Life.Broken(Tick) && Tick >= fighter.NextAttack && Distance(candidate) <= EnemyReach(fighter))
                    return candidate == actor;
            }
            return false;
        }

        private float EnemyReach(Fighter fighter) => fighter.Enemy == null ? 2.55f
            : EnemyMoves(fighter)[0].Reach + fighter.Enemy.Lunge * .5f;

        private Strike[] EnemyMoves(Fighter fighter)
        {
            if (PracticeStage != AdventurePracticeStage.None) return PracticeCut;
            BossPhase? bossPhase = adventureBalance.HasValue && Encounter == Encounter.Gate
                ? RainPassAdventureRules.EvaluateBossPhase(adventureRegion, fighter.Life.Health, fighter.MaxHealth)
                : (BossPhase?)null;
            return fighter.Enemy?.Moves(fighter.AttacksTaken, fighter.Life.Health, fighter.MaxHealth, bossPhase);
        }

        private Strike[] ScaleAdventureAttack(Fighter fighter, Strike[] moves)
        {
            float damage = adventureBalance.Value.EnemyDamageMultiplier;
            float pressure = damage;
            float speed = 1.0f;
            if (Encounter == Encounter.Gate)
            {
                BossPhase phase = RainPassAdventureRules.EvaluateBossPhase(adventureRegion, fighter.Life.Health, fighter.MaxHealth);
                BossPhaseModifiers modifiers = RainPassAdventureRules.GetBossPhaseModifiers(phase);
                damage *= modifiers.DamageMultiplier;
                pressure *= modifiers.PosturePressureMultiplier;
                speed = modifiers.AttackSpeedMultiplier;
            }
            var strikes = new Strike[moves.Length];
            for (int index = 0; index < strikes.Length; index++)
            {
                Strike strike = moves[index];
                strikes[index] = new Strike(Scale(strike.Windup, 1f / speed), strike.Active, strike.Recovery,
                    Scale(strike.Damage, damage), Scale(strike.Pressure, pressure), strike.Reach, strike.Arc, strike.Kind);
            }
            return strikes;
        }

        private static int Scale(int value, float multiplier) => Math.Max(1, (int)Math.Round(value * multiplier));

        private void Start(Fighter fighter, Strike[] moves)
        {
            fighter.Moves = moves;
            fighter.AttackId = ++nextAttack;
            fighter.AttackStart = Tick;
            fighter.Segment = 0;
            fighter.ContactMask = 0;
            fighter.Guarding = false;
            fighter.GuardPressed = int.MinValue;
        }

        private void Advance(int actor)
        {
            var fighter = fighters[actor];
            bool resting = Tick - fighter.LastContact > 120;
            int interval = actor == 0 ? 12 - (adventureBalance?.PlayerPostureRecoveryBonus ?? expeditionRecoveryBonus) : 12;
            fighter.Life = CombatRules.Recover(fighter.Life, Tick, resting, fighter.MaxPosture, interval);
            if (fighter.Moves == null || Phase(fighter) != AttackPhase.Ready) return;
            if (fighter.Segment + 1 == fighter.Moves.Length) Cancel(actor);
            else
            {
                fighter.Segment++;
                fighter.AttackStart = Tick;
                fighter.ContactMask = 0;
            }
        }

        private void Contact(int actor)
        {
            var attacker = fighters[actor];
            if (Phase(attacker) != AttackPhase.Active) return;
            int attackId = attacker.AttackId;
            var strike = attacker.Moves[attacker.Segment];
            contacts.Clear();
            space.Sweep(actor, attacker.Facing, strike, contacts);
            foreach (int target in contacts)
            {
                if (attacker.AttackId != attackId || attacker.Moves == null) break;
                if (target < 0 || target >= Count || (target == 0) == (actor == 0)) continue;
                var defender = fighters[target];
                if (!defender.Life.Alive || (attacker.ContactMask & (1 << target)) != 0) continue;
                attacker.ContactMask |= 1 << target;
                ApplyContact(actor, target, strike, space.Position(actor) - space.Position(target));
            }
        }

        private void LooseArrow(Fighter player, Vector3? aim)
        {
            var height = Vector3.UnitY * 1.34f;
            var origin = space.Position(0) + height + player.Facing * .32f;
            var target = Locked > 0 ? space.Position(Locked) + height : aim ?? origin + player.Facing * BowRules.AimDistance;
            arrows.Add(BowRules.Launch(origin, target, player.Facing));
            ArrowsRemaining--;
        }

        private void AdvanceArrows()
        {
            for (int index = 0; index < arrows.Count;)
            {
                var arrow = arrows[index];
                var next = BowRules.Advance(arrow, 1f / StepsPerSecond);
                if (space.TraceArrow(arrow.Position, next.Position, out int target))
                {
                    if (target > 0 && target < Count) ApplyContact(0, target, BowRules.Shot, -arrow.Velocity, true);
                    arrows.RemoveAt(index);
                }
                else if (next.Age >= BowRules.FlightLifetime) arrows.RemoveAt(index);
                else arrows[index++] = next;
            }
        }

        private void ApplyContact(int actor, int target, Strike strike, Vector3 incoming, bool isArrow = false)
        {
            var attacker = fighters[actor];
            var defender = fighters[target];
            if (!attacker.Life.Alive || !defender.Life.Alive) return;
            if (actor == 0 && adventureBalance.HasValue)
            {
                AdventureCombatBalance balance = adventureBalance.Value;
                int damage = isArrow ? balance.PlayerBowDamage : balance.PlayerSwordDamage;
                int pressure = isArrow ? Scale(strike.Pressure, balance.PlayerPosturePressure / 15f) : balance.PlayerPosturePressure;
                strike = new Strike(strike.Windup, strike.Active, strike.Recovery, damage, pressure, strike.Reach, strike.Arc, strike.Kind);
            }
            if (actor == 0 && !isArrow && HasDeflectMomentum && PracticeStage == AdventurePracticeStage.None)
            {
                strike = new Strike(strike.Windup, strike.Active, strike.Recovery, strike.Damage,
                    strike.Pressure + Math.Max(1, strike.Pressure / 5), strike.Reach, strike.Arc, strike.Kind);
            }
            bool perfectDodgeCounter = actor == 0 && !isArrow && HasPerfectDodgeCounter && PracticeStage == AdventurePracticeStage.None;
            if (perfectDodgeCounter)
            {
                int bonusDamage = Math.Max(1, (int)Math.Round(strike.Damage * 0.20));
                int bonusPosture = Math.Max(1, (int)Math.Round(strike.Pressure * 0.25));
                strike = new Strike(strike.Windup, strike.Active, strike.Recovery,
                    strike.Damage + bonusDamage, strike.Pressure + bonusPosture, strike.Reach, strike.Arc, strike.Kind);
            }
            bool bowInterrupt = isArrow && actor == 0 && target > 0 && PracticeStage == AdventurePracticeStage.None &&
                Phase(defender) == AttackPhase.Windup;
            if (bowInterrupt)
            {
                strike = new Strike(strike.Windup, strike.Active, strike.Recovery, strike.Damage,
                    strike.Pressure + BowInterruptBonusPosture, strike.Reach, strike.Arc, strike.Kind);
            }
            var relative = Horizontal(incoming, defender.Facing);
            var outcome = CombatRules.Resolve(attacker.Life, defender.Life, strike, Tick, defender.GuardPressed,
                defender.Guarding, Vector3.Dot(relative, defender.Facing) >= .25f, defender.DodgeUntil > Tick,
                attacker.MaxPosture, defender.MaxPosture, target == 0 ? PlayerDeflectWindow : CombatRules.DeflectTicks);
            if (PracticeStage != AdventurePracticeStage.None)
            {
                LastContactWasBowInterrupt = false;
                LastContactWasPerfectDodgeCounter = false;
                ObservePracticeContact(actor, target, outcome.Result);
                return;
            }
            bool effectiveBowInterrupt = bowInterrupt &&
                (outcome.Result == ContactResult.Hit || outcome.Result == ContactResult.Break || outcome.Result == ContactResult.Fall);
            LastContactWasBowInterrupt = effectiveBowInterrupt;
            if (effectiveBowInterrupt) RunBowInterruptCount++;
            bool effectivePerfectDodgeCounter = perfectDodgeCounter &&
                (outcome.Result == ContactResult.Hit || outcome.Result == ContactResult.Break || outcome.Result == ContactResult.Fall);
            LastContactWasPerfectDodgeCounter = effectivePerfectDodgeCounter;
            if (effectivePerfectDodgeCounter) perfectDodgeCounterUntil = 0;
            if (target == 0)
            {
                if (outcome.Result == ContactResult.Deflect)
                {
                    RunDeflectCount++;
                    RunDeflectStreak++;
                    if (RunDeflectStreak > RunBestDeflectStreak) RunBestDeflectStreak = RunDeflectStreak;
                }
                else if (outcome.Result == ContactResult.Guard)
                {
                    RunEarlyGuardCount++;
                }
                else if (outcome.Result == ContactResult.Dodge)
                {
                    RunPerfectDodgeCount++;
                    perfectDodgeCounterUntil = Tick + PerfectDodgeCounterTicks;
                }
                else if (outcome.Result == ContactResult.Hit || outcome.Result == ContactResult.Break || outcome.Result == ContactResult.Fall)
                {
                    RunDeflectStreak = 0;
                    lastPlayerCleanHitTick = Tick;
                    if (Phase(defender) == AttackPhase.Recovery)
                        RunHitsTakenDuringRecovery++;
                    if (strike.Kind == StrikeKind.Heavy) RunHitsTakenHeavy++;
                    else if (strike.Kind == StrikeKind.Combo) RunHitsTakenCombo++;
                    else RunHitsTakenNormal++;
                }
                int damageTaken = Math.Max(0, defender.Life.Health - outcome.Defender.Health);
                if (damageTaken > 0) RunDamageTaken += damageTaken;
            }
            attacker.Life = outcome.Attacker;
            defender.Life = outcome.Defender;
            attacker.LastContact = defender.LastContact = Tick;
            if (attacker.Life.Broken(Tick) || outcome.Result == ContactResult.Deflect && attacker.Moves?.Length == 1) Cancel(actor);
            if (!defender.Life.Alive || defender.Life.Broken(Tick)) Cancel(target);
            Cue?.Invoke(new CombatCue(actor, target, outcome.Result, isArrow));
        }

        private void ObservePracticeContact(int actor, int target, ContactResult result)
        {
            if (target != 0) return;
            if (PracticeStage == AdventurePracticeStage.Guard && result is ContactResult.Guard or ContactResult.Deflect)
                PracticeStage = AdventurePracticeStage.Dodge;
            else if (PracticeStage == AdventurePracticeStage.Dodge && result == ContactResult.Dodge)
                PracticeStage = AdventurePracticeStage.Complete;

            if (result == ContactResult.Deflect) Cancel(actor);
            Cue?.Invoke(new CombatCue(actor, target, result));
        }

        private void Cancel(int actor)
        {
            var fighter = fighters[actor];
            fighter.Moves = null;
            if (AttackOwner == actor)
            {
                AttackOwner = 0;
                fighter.NextAttack = Tick + (TrialOpponent?.AttackIntervalTicks ?? fighter.Enemy?.Cooldown ?? 66);
                fighter.RecoverGuardAt = Tick + 22;
            }
        }

        private void ReleaseAttacks()
        {
            for (int actor = 0; actor < Count; actor++) Cancel(actor);
            requested = pending = CombatButtons.None;
        }

        private AttackPhase Phase(Fighter fighter) => fighter.Moves == null ? AttackPhase.Ready : fighter.Moves[fighter.Segment].At(Tick - fighter.AttackStart);
        private float Distance(int actor) => Vector3.Distance(space.Position(0), space.Position(actor));

        private int Closest(float range)
        {
            int closest = 0;
            for (int actor = 1; actor < Count; actor++)
            {
                if (!fighters[actor].Life.Alive) continue;
                float distance = Distance(actor);
                if (distance <= range) { range = distance; closest = actor; }
            }
            return closest;
        }

        private int FindFinish()
        {
            if (Locked > 0 && IsFinishTarget(Locked)) return Locked;
            for (int actor = 1; actor < Count; actor++)
                if (IsFinishTarget(actor)) return actor;
            return 0;
        }

        private bool IsFinishTarget(int actor) => fighters[actor].Life.Broken(Tick) && Distance(actor) <= FinishReach;

        private static Vector3 Horizontal(Vector3 vector, Vector3 fallback)
        {
            vector.Y = 0;
            return vector.LengthSquared() > .0001f ? Vector3.Normalize(vector) : fallback;
        }

        private sealed class Fighter
        {
            public Fighter(int health, int posture, Vector3 facing)
            {
                Life = new Vitality(health);
                MaxHealth = health;
                MaxPosture = posture;
                Facing = facing;
            }

            public int MaxHealth { get; private set; }
            public int MaxPosture { get; private set; }

            public void ApplyLimits(int health, int posture, bool refill)
            {
                Life = refill ? new Vitality(health)
                    : new Vitality(Math.Min(Life.Health, health), Math.Min(Life.Posture, posture), Life.BrokenUntil);
                MaxHealth = health;
                MaxPosture = posture;
            }
            public Vitality Life;
            public Vector3 Facing, DodgeDirection;
            public bool Guarding, Moving;
            public int DodgeUntil, ActionUntil, AttackId, AttackStart, Segment, ContactMask, NextAttack, LastContact;
            public int AttacksTaken, RecoverGuardAt;
            public MapEnemy Enemy;
            public int GuardPressed = int.MinValue;
            public Strike[] Moves;
        }
    }
}
