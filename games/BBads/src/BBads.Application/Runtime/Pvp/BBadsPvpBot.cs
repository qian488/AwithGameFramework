using System;
using AwithGameFrame.Gameplay.Diagnostics;

namespace BBads.Application.Pvp
{
    /// <summary>
    /// Fair 3-tier BBads PvP bot operating via exact <see cref="BBadsPvpNetworkMatch"/> wire inputs
    /// (Cat/Fish/ReserveFish placement + Ready). Difficulty scales probability of linking the optimal
    /// dual-fish sandwich layout versus single-fish layouts.
    /// </summary>
    public sealed class BBadsPvpBot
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
