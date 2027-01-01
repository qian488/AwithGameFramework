using System;
using System.Collections.Generic;
using AwithGameFrame.Gameplay.Diagnostics;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    /// <summary>
    /// Fair 3-tier M001 TrunkDuel PvP bot that operates strictly through <see cref="DuelSession.Apply(int, DuelCommand)"/>
    /// under identical food, summon, merge, sell, and blessing rules.
    /// </summary>
    public static class DuelPvpBot
    {
        /// <summary>
        /// Executes all preparation commands for <paramref name="seat"/> on the current preparing round
        /// and returns the exact sequence of accepted <see cref="DuelCommand"/>s (for replay recording and telemetry).
        /// </summary>
        public static IReadOnlyList<DuelCommand> PrepareSeat(
            DuelSession session,
            int seat,
            PvpBotDifficulty difficulty,
            int seed)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if ((uint)seat >= 2) throw new ArgumentOutOfRangeException(nameof(seat));

            var applied = new List<DuelCommand>();
            if (session.Phase != DuelPhase.Preparing || session.IsReady(seat))
                return applied;

            var rng = new Random(unchecked((seed * 73856093) ^ ((seat + 1) * 19349663) ^ (session.Round * 83492791) ^ ((int)difficulty * 40503)));

            switch (difficulty)
            {
                case PvpBotDifficulty.Easy:
                    RunEasy(session, seat, rng, applied);
                    break;
                case PvpBotDifficulty.Normal:
                    RunNormal(session, seat, applied);
                    break;
                default:
                    RunHard(session, seat, applied);
                    break;
            }

            TryApply(session, seat, new DuelCommand(DuelCommandKind.Ready), applied);
            return applied;
        }

        private static void RunEasy(DuelSession session, int seat, Random rng, List<DuelCommand> applied)
        {
            IReadOnlyList<DuelBlessing> offers = session.Capture().Seats[seat].BlessingOffers;
            if (offers.Count > 0 && rng.NextDouble() < 0.85)
            {
                DuelBlessing pick = offers[rng.Next(offers.Count)];
                TryApply(session, seat, new DuelCommand(DuelCommandKind.ChooseBlessing, pick.Id), applied);
            }

            // Easy bot spends its food to fill open cells, then performs up to two unoptimized random merges
            // with refill, ignoring neighbor-spread geometry and late-round overflow chaining.
            while (TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied))
            {
            }

            for (int m = 0; m < 2; m++)
            {
                if (!TryRandomValidMerge(session, seat, rng, applied))
                    break;
                TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied);
            }
        }

        private static void RunNormal(DuelSession session, int seat, List<DuelCommand> applied)
        {
            IReadOnlyList<DuelBlessing> offers = session.Capture().Seats[seat].BlessingOffers;
            if (offers.Count > 0)
            {
                TryApply(session, seat, new DuelCommand(DuelCommandKind.ChooseBlessing, offers[0].Id), applied);
            }

            // Normal bot fills open cells, executes up to two spread-aware merge+refill cycles,
            // and leaves late-round overflow food / full-board recycling unoptimized.
            while (TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied))
            {
            }

            for (int cycle = 0; cycle < 2; cycle++)
            {
                if (!TryBestSpreadMerge(session, seat, minSpread: 1, applied))
                    break;
                TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied);
            }
        }

        private static void RunHard(DuelSession session, int seat, List<DuelCommand> applied)
        {
            DuelBoard board = session.Board(seat);
            IReadOnlyList<DuelBlessing> offers = session.Capture().Seats[seat].BlessingOffers;
            if (offers.Count > 0)
            {
                DuelBlessing bestOffer = offers[0];
                double bestScore = ScoreBlessing(bestOffer);
                for (int i = 1; i < offers.Count; i++)
                {
                    double score = ScoreBlessing(offers[i]);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestOffer = offers[i];
                    }
                }
                TryApply(session, seat, new DuelCommand(DuelCommandKind.ChooseBlessing, bestOffer.Id), applied);
            }

            // Hard bot maximizes board economy and neighbor-spread scaling:
            // 1. Always spend food to fill empty cells first.
            // 2. While food can immediately refill the freed cell, chain highest-spread/star merges + refills.
            // 3. When out of food, only merge if neighbor spread >= 3 (strictly net-positive total board stats).
            // 4. When board is full with unspent food (>= SummonCost) and no merge exists, recycle weakest 1-star
            //    to convert idle food into fresh summon rolls and new merge pairs.
            int guard = 0;
            while (guard++ < 32)
            {
                bool didWork = false;
                while (TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied))
                    didWork = true;

                bool canRefill = board.Food >= session.Rules.SummonCost;
                int minSpread = canRefill ? 0 : 3;
                if (TryBestValueMerge(session, seat, minSpread, applied))
                {
                    didWork = true;
                    continue;
                }

                if (canRefill && IsBoardFull(board) && TryRecycleWeakestOneStar(session, seat, applied))
                {
                    didWork = true;
                }

                if (!didWork)
                    break;
            }
        }

        private static double ScoreBlessing(DuelBlessing blessing)
        {
            if (blessing == null) return 0.0;
            // Flat damage scales proportionally higher than flat health across full 12-unit boards.
            return (blessing.BonusDamage * 3.0) + (blessing.BonusHealth * 0.25);
        }

        private static bool TryRandomValidMerge(DuelSession session, int seat, Random rng, List<DuelCommand> applied)
        {
            DuelBoard board = session.Board(seat);
            int chosenSource = -1;
            int chosenTarget = -1;
            int seen = 0;
            for (int source = 0; source < board.Cells.Count; source++)
            {
                for (int target = 0; target < board.Cells.Count; target++)
                {
                    if (!board.CanMerge(source, target)) continue;
                    seen++;
                    if (rng.Next(seen) == 0)
                    {
                        chosenSource = source;
                        chosenTarget = target;
                    }
                }
            }
            return chosenSource >= 0 && TryApply(session, seat, new DuelCommand(DuelCommandKind.Merge, chosenSource, chosenTarget), applied);
        }

        private static bool TryBestSpreadMerge(DuelSession session, int seat, int minSpread, List<DuelCommand> applied)
        {
            DuelBoard board = session.Board(seat);
            int bestSource = -1;
            int bestTarget = -1;
            int bestSpread = minSpread - 1;
            for (int source = 0; source < board.Cells.Count; source++)
            {
                for (int target = 0; target < board.Cells.Count; target++)
                {
                    if (!board.CanMerge(source, target)) continue;
                    int spread = board.PreviewMerge(source, target).Count;
                    if (spread > bestSpread)
                    {
                        bestSpread = spread;
                        bestSource = source;
                        bestTarget = target;
                    }
                }
            }
            return bestSource >= 0 && TryApply(session, seat, new DuelCommand(DuelCommandKind.Merge, bestSource, bestTarget), applied);
        }

        private static bool TryBestValueMerge(DuelSession session, int seat, int minSpread, List<DuelCommand> applied)
        {
            DuelBoard board = session.Board(seat);
            int bestSource = -1;
            int bestTarget = -1;
            int bestScore = int.MinValue;
            for (int source = 0; source < board.Cells.Count; source++)
            {
                DuelPiece piece = board.Cells[source];
                if (piece == null) continue;
                for (int target = 0; target < board.Cells.Count; target++)
                {
                    if (!board.CanMerge(source, target)) continue;
                    int spread = board.PreviewMerge(source, target).Count;
                    if (spread < minSpread) continue;
                    // Neighbor spread adds +1 level to each adjacent ally, out-scaling raw star promotion.
                    int score = (spread * 24) + (piece.Stars * 6) + (piece.Level * 2);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSource = source;
                        bestTarget = target;
                    }
                }
            }
            return bestSource >= 0 && TryApply(session, seat, new DuelCommand(DuelCommandKind.Merge, bestSource, bestTarget), applied);
        }

        private static bool TryRecycleWeakestOneStar(DuelSession session, int seat, List<DuelCommand> applied)
        {
            DuelBoard board = session.Board(seat);
            int weakest = -1;
            for (int slot = 0; slot < board.Cells.Count; slot++)
            {
                DuelPiece piece = board.Cells[slot];
                if (piece == null) return false;
                if (piece.Stars == 1 && (weakest < 0 || piece.Level < board.Cells[weakest].Level))
                    weakest = slot;
            }
            if (weakest < 0 || (long)board.Food + DuelBoard.SellFood(board.Cells[weakest]) < session.Rules.SummonCost)
                return false;
            if (!TryApply(session, seat, new DuelCommand(DuelCommandKind.Sell, weakest), applied))
                return false;
            TryApply(session, seat, new DuelCommand(DuelCommandKind.Summon), applied);
            return true;
        }

        private static bool IsBoardFull(DuelBoard board)
        {
            for (int i = 0; i < board.Cells.Count; i++)
            {
                if (board.Cells[i] == null) return false;
            }
            return true;
        }

        private static bool TryApply(DuelSession session, int seat, DuelCommand command, List<DuelCommand> applied)
        {
            if (!session.Apply(seat, command)) return false;
            applied.Add(command);
            return true;
        }
    }
}
