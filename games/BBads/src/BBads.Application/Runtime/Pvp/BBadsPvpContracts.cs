using System;
using System.Numerics;

namespace BBads.Application.Pvp
{
    [Flags]
    public enum PvpButtons
    {
        None = 0,
        Finish = 16,
        EquipSword = 32,
        EquipBow = 64,
        AttackPressed = 128,
        EquipReserveFish = 512
    }

    public enum PvpContactResult { Hit = 1, Finish = 7 }

    public readonly struct PvpInputFrame
    {
        public PvpInputFrame(int tick, int playerId, PvpButtons buttons, Vector3 move, Vector3 aim)
        {
            if (tick < 1) throw new ArgumentOutOfRangeException(nameof(tick));
            if (playerId < 0 || playerId > 1) throw new ArgumentOutOfRangeException(nameof(playerId));
            Tick = tick;
            PlayerId = playerId;
            Buttons = buttons;
            Move = move;
            Aim = aim;
        }

        public int Tick { get; }
        public int PlayerId { get; }
        public PvpButtons Buttons { get; }
        public Vector3 Move { get; }
        public Vector3 Aim { get; }

        public static PvpInputFrame Neutral(int tick, int playerId) =>
            new PvpInputFrame(tick, playerId, PvpButtons.None, Vector3.Zero, Vector3.Zero);
    }

    public sealed class PvpFrameControls
    {
        public int Buttons { get; set; }
        public int MoveX { get; set; }
        public int MoveY { get; set; }
    }
}
