using BBads.Application.Pvp;
using Godot;

public partial class PvpLaneView : Control
{
    private BBadsLaneState state;
    private float first;
    private float second;

    public void SetState(float one, float two, BBadsLaneState snapshot)
    {
        state = snapshot;
        first = one;
        second = two;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Color teal = new Color("64e4cf");
        Color rose = new Color("eda49b");
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("1b2b39"));
        DrawRect(new Rect2(20, 23, Mathf.Clamp(first / 40f, 0, 1) * 270, 8), teal);
        DrawRect(new Rect2(Size.X - 290, 23, Mathf.Clamp(second / 40f, 0, 1) * 270, 8), rose);
        DrawLine(new Vector2(30, 103), new Vector2(Size.X - 30, 103), new Color("4e6374"), 3);
        DrawRect(new Rect2(34, 82, 32, 44), teal);
        DrawRect(new Rect2(Size.X - 65, 82, 32, 44), rose);
        if (state == null) return;
        foreach (BBadsLaneUnit unit in state.Units)
        {
            Vector2 center = new Vector2(LaneX(unit.Position), unit.Side == 0 ? 85 : 119);
            Color tint = unit.Side == 0 ? teal : rose;
            DrawCircle(center, 11, unit.Attacking ? Colors.White : tint);
            float health = unit.MaxHealth > 0 ? (float)(unit.Health / unit.MaxHealth) : 0;
            DrawRect(new Rect2(center + new Vector2(-10, 14), new Vector2(health * 20, 4)), tint);
        }
        foreach (BBadsLaneProjectile shot in state.Projectiles)
            DrawCircle(new Vector2(LaneX(shot.Position), shot.Side == 0 ? 85 : 119), 4, new Color("f9c67c"));
    }

    private float LaneX(double point) => Size.X / 2 + (float)point * (Size.X - 90) / 7;
}
