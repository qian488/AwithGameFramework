using System;
using System.Numerics;
using AwithGameFrame.Gameplay.Diagnostics;
using Test.Application.Protocol;
using Test.Domain.Combat;
using Test.Domain.Combat.Pvp;

namespace Test.Application.Combat.Pvp
{
    /// <summary>Deterministic fair PvP bot controller operating strictly on public <see cref="PvpNetworkSnapshot"/> state.</summary>
    public interface IPvpBotController
    {
        /// <summary>Gets the slot (0 or 1) controlled by this bot.</summary>
        int Slot { get; }

        /// <summary>Gets the bot difficulty tier.</summary>
        PvpBotDifficulty Difficulty { get; }

        /// <summary>Gets the total meaningful decisions executed so far.</summary>
        int DecisionsCount { get; }

        /// <summary>Computes the next tick's wire-compatible controls for <see cref="Slot"/>.</summary>
        PvpFrameControls NextControls(PvpNetworkSnapshot snapshot, int tick);
    }

    /// <summary>Helpers for parsing bot difficulty strings and constructing mode-appropriate PvP bots.</summary>
    public static class PvpBotFactory
    {
        /// <summary>Parses a difficulty token ("easy", "normal", "hard") case-insensitively.</summary>
        public static bool TryParseDifficulty(string value, out PvpBotDifficulty difficulty)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                difficulty = PvpBotDifficulty.Normal;
                return false;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "easy":
                case "novice":
                    difficulty = PvpBotDifficulty.Easy;
                    return true;
                case "normal":
                case "standard":
                    difficulty = PvpBotDifficulty.Normal;
                    return true;
                case "hard":
                case "optimal":
                    difficulty = PvpBotDifficulty.Hard;
                    return true;
                default:
                    difficulty = PvpBotDifficulty.Normal;
                    return false;
            }
        }

        /// <summary>Creates a deterministic PvP bot controller for the specified mode ("rain-pass" or "bbads").</summary>
        public static IPvpBotController Create(string mode, int slot, PvpBotDifficulty difficulty, int seed)
        {
            if (string.Equals(mode, PvpTournamentRules.BBads, StringComparison.OrdinalIgnoreCase))
                return new BBadsPvpBot(slot, difficulty, seed);
            return new RainPassPvpBot(slot, difficulty, seed);
        }
    }

    /// <summary>
    /// Fair 3-tier Rain Pass PvP bot using human-like defensive timing on opponent windups and identical combat rules.
    /// </summary>
    public sealed class RainPassPvpBot : IPvpBotController
    {
        private readonly Random rng;
        private readonly int deflectObserveTick;
        private readonly int guardObserveTick;
        private readonly double deflectChance;
        private readonly double guardChance;
        private readonly double attackChance;
        private readonly double recoveryPunishChance;
        private readonly double finishChance;
        private readonly bool dodgeWhenHighPosture;
        private readonly int attackCooldownTicks;

        private bool trackingWindup;
        private int windupObservedTicks;
        private int plannedDefense; // 0 = none (eat hit), 1 = deflect (late guard), 2 = guard (early block), 3 = dodge
        private int nextAttackAllowedTick;
        private int finishHoldTicksRemaining;
        private int guardHoldTicksRemaining;

        public RainPassPvpBot(int slot, PvpBotDifficulty difficulty, int seed)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
            Slot = slot;
            Difficulty = difficulty;
            rng = new Random(unchecked((seed * 73856093) ^ ((slot + 1) * 19349663) ^ ((int)difficulty * 83492791)));

            // SwordStrike.Windup = 11, CombatRules.DeflectTicks = 8.
            // Pressing Guard on observed windup tick 1 (elapsed 2) falls outside the 8-tick deflect window (pure block).
            // Pressing Guard on observed windup tick 6..8 falls inside the 8-tick deflect window (perfect deflect).
            guardObserveTick = 1;
            switch (difficulty)
            {
                case PvpBotDifficulty.Easy:
                    deflectObserveTick = 8;
                    deflectChance = 0.08;
                    guardChance = 0.22;
                    attackChance = 0.14;
                    recoveryPunishChance = 0.08;
                    finishChance = 0.25;
                    dodgeWhenHighPosture = false;
                    attackCooldownTicks = 28;
                    break;
                case PvpBotDifficulty.Normal:
                    deflectObserveTick = 7;
                    deflectChance = 0.36;
                    guardChance = 0.34;
                    attackChance = 0.22;
                    recoveryPunishChance = 0.38;
                    finishChance = 0.80;
                    dodgeWhenHighPosture = false;
                    attackCooldownTicks = 16;
                    break;
                default: // Hard
                    deflectObserveTick = 6;
                    deflectChance = 0.74;
                    guardChance = 0.18;
                    attackChance = 0.26;
                    recoveryPunishChance = 0.92;
                    finishChance = 0.98;
                    dodgeWhenHighPosture = true;
                    attackCooldownTicks = 12;
                    break;
            }
        }

        public int Slot { get; }
        public PvpBotDifficulty Difficulty { get; }
        public int DecisionsCount { get; private set; }

        public PvpFrameControls NextControls(PvpNetworkSnapshot snapshot, int tick)
        {
            if (snapshot == null || snapshot.Result != null)
                return new PvpFrameControls();

            PvpNetworkPlayerState self = Slot == 0 ? snapshot.PlayerOne : snapshot.PlayerTwo;
            PvpNetworkPlayerState enemy = Slot == 0 ? snapshot.PlayerTwo : snapshot.PlayerOne;
            if (self == null || enemy == null || !self.Alive || !enemy.Alive)
                return new PvpFrameControls();

            Vector3 delta = enemy.Position - self.Position;
            delta.Y = 0f;
            float distance = delta.Length();
            Vector3 dir = distance > 0.001f ? delta / distance : (Slot == 0 ? Vector3.UnitX : -Vector3.UnitX);

            int aimX = ClampAxis(dir.X);
            int aimY = ClampAxis(dir.Z);
            int moveX = 0;
            int moveY = 0;
            PvpButtons buttons = PvpButtons.None;

            // Keep sword equipped for melee duel consistency.
            if (self.Weapon != (int)PvpWeapon.Sword)
            {
                buttons |= PvpButtons.EquipSword;
                DecisionsCount++;
            }

            if (self.LockedTarget < 0)
            {
                buttons |= PvpButtons.Lock;
            }

            // Continue holding Finish on a broken opponent when committed.
            if (finishHoldTicksRemaining > 0 && enemy.Broken && distance <= PvpCombatConfig.FinishReach && !self.Broken)
            {
                finishHoldTicksRemaining--;
                buttons |= PvpButtons.Finish;
                return new PvpFrameControls { Buttons = (int)buttons, MoveX = 0, MoveY = 0, AimX = aimX, AimY = aimY };
            }
            finishHoldTicksRemaining = 0;

            bool enemyWindingUp = enemy.ActionState == (int)AttackPhase.Windup;
            bool enemyActive = enemy.ActionState == (int)AttackPhase.Active;

            if (enemyWindingUp && distance <= PvpCombatConfig.SwordStrike.Reach + 0.55f)
            {
                if (!trackingWindup)
                {
                    trackingWindup = true;
                    windupObservedTicks = 0;
                    double roll = rng.NextDouble();
                    if (dodgeWhenHighPosture && self.Posture >= 70 && roll < deflectChance)
                        plannedDefense = 3;
                    else if (roll < deflectChance)
                        plannedDefense = 1;
                    else if (roll < deflectChance + guardChance)
                        plannedDefense = 2;
                    else
                        plannedDefense = 0;
                }
                else
                {
                    windupObservedTicks++;
                }

                if (plannedDefense == 1 && windupObservedTicks == deflectObserveTick && !self.Guarding)
                {
                    // Tap Guard inside the deflect window and hold briefly across active impact.
                    buttons |= PvpButtons.Guard;
                    guardHoldTicksRemaining = 5;
                    DecisionsCount++;
                }
                else if (plannedDefense == 2 && windupObservedTicks >= guardObserveTick)
                {
                    // Raise Guard early (outside the 8-tick deflect window) for a normal posture-absorbing block.
                    buttons |= PvpButtons.Guard;
                    if (windupObservedTicks == guardObserveTick)
                    {
                        guardHoldTicksRemaining = 11;
                        DecisionsCount++;
                    }
                }
                else if (plannedDefense == 3 && windupObservedTicks == 5 && !self.Dodging)
                {
                    buttons |= PvpButtons.Dodge;
                    moveX = ClampAxis(-dir.Z);
                    moveY = ClampAxis(dir.X);
                    DecisionsCount++;
                }
            }
            else
            {
                trackingWindup = false;
                windupObservedTicks = 0;
                plannedDefense = 0;
            }

            if (guardHoldTicksRemaining > 0)
            {
                guardHoldTicksRemaining--;
                buttons |= PvpButtons.Guard;
            }

            // Maintain healthy sword-fighting spacing: step in when outside reach, step back when nose-to-nose
            // so attack active lunges (+0.325m) never overshoot past the opponent's facing cone.
            float desiredDistance = Difficulty == PvpBotDifficulty.Easy ? 1.85f : 1.65f;
            const float minDistance = 1.05f;
            if ((buttons & PvpButtons.Dodge) == 0)
            {
                if (distance > desiredDistance)
                {
                    moveX = ClampAxis(dir.X);
                    moveY = ClampAxis(dir.Z);
                }
                else if (distance < minDistance)
                {
                    moveX = ClampAxis(-dir.X);
                    moveY = ClampAxis(-dir.Z);
                }
            }

            // Punish broken opponent with Finish once our own previous strike has returned to Ready.
            bool attemptedFinish = false;
            if (enemy.Broken && distance <= PvpCombatConfig.FinishReach &&
                self.ActionState == (int)AttackPhase.Ready && !self.Broken && !self.Dodging &&
                (buttons & (PvpButtons.Guard | PvpButtons.Dodge)) == 0)
            {
                if (rng.NextDouble() < finishChance)
                {
                    buttons |= PvpButtons.Finish;
                    finishHoldTicksRemaining = PvpCombatConfig.FinishHoldTicks + 2;
                    DecisionsCount++;
                    attemptedFinish = true;
                }
            }

            // Initiate attack when ready and safe (punishing opponent recovery/broken state scales with difficulty).
            bool canPunish = enemy.ActionState == (int)AttackPhase.Recovery || enemy.Broken;
            if (!attemptedFinish &&
                distance <= PvpCombatConfig.SwordStrike.Reach &&
                self.ActionState == (int)AttackPhase.Ready &&
                !self.Broken &&
                !enemyWindingUp &&
                !enemyActive &&
                (canPunish || tick >= nextAttackAllowedTick) &&
                (buttons & (PvpButtons.Guard | PvpButtons.Dodge)) == 0)
            {
                double effectiveAttackChance = canPunish ? recoveryPunishChance : attackChance;
                if (rng.NextDouble() < effectiveAttackChance)
                {
                    buttons |= PvpButtons.Attack | PvpButtons.AttackPressed;
                    nextAttackAllowedTick = tick + attackCooldownTicks + rng.Next(0, 6);
                    DecisionsCount++;
                }
            }

            return new PvpFrameControls
            {
                Buttons = (int)buttons,
                MoveX = moveX,
                MoveY = moveY,
                AimX = aimX,
                AimY = aimY
            };
        }

        private static int ClampAxis(float value) => Math.Clamp((int)MathF.Round(value * 1000f), -1000, 1000);
    }

    /// <summary>
    /// Fair 3-tier BBads PvP bot operating via exact <see cref="BBadsPvpNetworkMatch"/> wire inputs
    /// (Cat/Fish/ReserveFish placement + Ready). Difficulty scales probability of linking the optimal
    /// dual-fish sandwich layout versus single-fish layouts.
    /// </summary>
    public sealed class BBadsPvpBot : IPvpBotController
    {
        private readonly bool placeSecondAdjacentFish;
        private readonly int prepStartDelayTicks;
        private int stepIndex;

        public BBadsPvpBot(int slot, PvpBotDifficulty difficulty, int seed)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
            Slot = slot;
            Difficulty = difficulty;

            var rng = new Random(unchecked((seed * 2654435761u.GetHashCode()) ^ ((slot + 1) * 40503) ^ ((int)difficulty * 12289)));
            double dualFishChance = difficulty switch
            {
                PvpBotDifficulty.Easy => 0.15,
                PvpBotDifficulty.Normal => 0.55,
                _ => 1.0
            };
            placeSecondAdjacentFish = rng.NextDouble() < dualFishChance;
            prepStartDelayTicks = difficulty switch
            {
                PvpBotDifficulty.Easy => 12,
                PvpBotDifficulty.Normal => 6,
                _ => 2
            };
        }

        public int Slot { get; }
        public PvpBotDifficulty Difficulty { get; }
        public int DecisionsCount { get; private set; }

        public PvpFrameControls NextControls(PvpNetworkSnapshot snapshot, int tick)
        {
            if (snapshot == null || snapshot.Phase != BBadsPvpPhase.Preparing)
                return new PvpFrameControls();

            PvpNetworkPlayerState self = Slot == 0 ? snapshot.PlayerOne : snapshot.PlayerTwo;
            if (self?.Backpack == null || self.Backpack.Ready)
                return new PvpFrameControls();

            if (tick < prepStartDelayTicks)
                return new PvpFrameControls();

            // Deterministic sequence of legal wire inputs:
            // Step 0: Select Cat & place at (1,0) -> occupies (1,0),(2,0),(2,1)
            // Step 1: Select Fish & place at (0,0) -> occupies (0,0),(0,1), adjacent to Cat
            // Step 2 (if dual-fish): Select ReserveFish & place at (3,0) -> occupies (3,0),(3,1), adjacent to Cat
            // Final step: Ready (Finish)
            switch (stepIndex++)
            {
                case 0:
                    DecisionsCount++;
                    return new PvpFrameControls
                    {
                        Buttons = (int)(PvpButtons.EquipSword | PvpButtons.AttackPressed),
                        MoveX = 1000,
                        MoveY = 0
                    };
                case 1:
                    DecisionsCount++;
                    return new PvpFrameControls
                    {
                        Buttons = (int)(PvpButtons.EquipBow | PvpButtons.AttackPressed),
                        MoveX = 0,
                        MoveY = 0
                    };
                case 2 when placeSecondAdjacentFish:
                    DecisionsCount++;
                    return new PvpFrameControls
                    {
                        Buttons = (int)(PvpButtons.EquipReserveFish | PvpButtons.AttackPressed),
                        MoveX = 3000,
                        MoveY = 0
                    };
                default:
                    DecisionsCount++;
                    return new PvpFrameControls
                    {
                        Buttons = (int)PvpButtons.Finish
                    };
            }
        }
    }
}
