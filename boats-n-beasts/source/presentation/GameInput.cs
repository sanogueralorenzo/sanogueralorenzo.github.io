using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    static bool Down(Key key) => Input.IsPhysicalKeyPressed(key);
    bool Button(JoyButton key) => Pad && Input.IsJoyButtonPressed(device, key);
    V2 Stick => !Pad ? default : new(Input.GetJoyAxis(device, JoyAxis.LeftX), Input.GetJoyAxis(device, JoyAxis.LeftY));
    SailInput ReadSail()
    {
        var move = new V2((Down(Key.D) || Down(Key.Right) || Button(JoyButton.DpadRight) ? 1 : 0)
            - (Down(Key.A) || Down(Key.Left) || Button(JoyButton.DpadLeft) ? 1 : 0),
            (Down(Key.S) || Down(Key.Down) || Button(JoyButton.DpadDown) ? 1 : 0)
            - (Down(Key.W) || Down(Key.Up) || Button(JoyButton.DpadUp) ? 1 : 0));
        if (move == default && Stick.LengthSquared() > .055f) move = Stick;
        if (move != default || run.Beach != null) destination = null;
        if (destination is V2 point)
        {
            if (V2.Distance(point, run.Position) < 44) destination = null;
            else move = (V2.Distance(point,run.Dock)<160 ? run.Channel : point) - run.Position;
        }
        bool fire = Down(Key.F) || Button(JoyButton.X) || run.Beach != null && Input.IsMouseButtonPressed(MouseButton.Left);
        if (!fire) confirmHeld = false;
        bool back = Button(JoyButton.B);
        if (!back) backHeld = false;
        bool boost = dashTapped || Down(Key.Space) || Down(Key.Shift) || back && !backHeld || Input.IsMouseButtonPressed(MouseButton.Right);
        var input = new SailInput(move, boost, !confirmHeld && (attackTapped || fire && log.Hold), interact);
        interact = attackTapped = dashTapped = false;
        return input;
    }
    void BrowseStick()
    {
        if (!Pad || stickDelay > 0) return;
        if (stickHeld && Stick.LengthSquared() > .23f) return;
        stickHeld = false;
        float axis = page == Page.Blessing ? Stick.X : Stick.Y;
        if (Math.Abs(axis) > .64f)
        {
            Step(Math.Sign(axis));
            stickDelay = .21f;
        }
    }
    void Step(int direction)
    {
        if (buttons.Count == 0) return;
        focus = (focus + direction + buttons.Count) % buttons.Count;
        sound.Cue("click");
    }
    void Horizontal(int direction)
    {
        if (page == Page.Blessing) Step(direction);
        else Choose(focus,direction);
    }
    void Back()
    {
        switch (page)
        {
            case Page.Play: Pause(); break;
            case Page.Pause: Resume(); break;
            case Page.Settings or Page.Help: ShowPage(returnPage); break;
            case Page.Leave: ShowPage(Page.Pause); break;
            case Page.Post: ShowPage(Page.Journal); break;
            case Page.Result: Home(); break;
            case Page.Gear or Page.Journal or Page.Keepsakes: ShowPage(Page.Harbor); break;
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventJoypadMotion axis && Math.Abs(axis.AxisValue) > .48f && axis.Axis is JoyAxis.LeftX or JoyAxis.LeftY)
            device = axis.Device;
        if (ev is InputEventMouseMotion motion)
        {
            if (!Playing && motion.Relative.LengthSquared() > 1)
            {
                device = -1;
                int hover = buttons.FindIndex(b => b.Rect.HasPoint(motion.Position-Position));
                if (hover >= 0) focus = hover;
            }
            return;
        }
        if (ev is InputEventMouseButton mouse)
        {
            device = -1;
            if (Playing)
            {
                if (!mouse.Pressed) return;
                if (mouse.ButtonIndex == MouseButton.Left)
                {
                    if (run.Beach == null) destination = ocean.WorldPoint(mouse.Position);
                    else attackTapped = true;
                }
                if (mouse.ButtonIndex == MouseButton.Right) dashTapped = true;
            }
            else if (mouse.ButtonIndex == MouseButton.Left)
            {
                int hover = buttons.FindIndex(b => b.Rect.HasPoint(mouse.Position-Position));
                if (mouse.Pressed) pressed = hover;
                else
                {
                    if (hover >= 0 && hover == pressed)
                    {
                        var row = buttons[hover];
                        float center = row.Rect.Position.X + row.Rect.Size.X*.75f;
                        Choose(hover,row.Adjust != null && mouse.Position.X-Position.X < center ? -1 : 0);
                    }
                    pressed = -1;
                }
            }
            return;
        }
        if (!ev.IsPressed() || ev.IsEcho()) return;
        Key k = Key.None;
        JoyButton joy = JoyButton.Invalid;
        if (ev is InputEventKey key) { k = key.PhysicalKeycode; device = -1; }
        else if (ev is InputEventJoypadButton pad) { device = pad.Device; joy = pad.ButtonIndex; }
        else return;
        if (k == Key.Escape || joy == JoyButton.Start)
        {
            Back();
            return;
        }
        if (Playing)
        {
            if (k is Key.E or Key.Enter || joy == JoyButton.A) interact = true;
            if (k == Key.F || joy == JoyButton.X) attackTapped = true;
            if (k == Key.Space || joy == JoyButton.B) dashTapped = true;
            return;
        }
        if (joy == JoyButton.B) Back();
        else if (k is Key.Up or Key.W || joy == JoyButton.DpadUp) Step(-1);
        else if (k is Key.Down or Key.S || joy == JoyButton.DpadDown) Step(1);
        else if (k is Key.Left or Key.A || joy == JoyButton.DpadLeft) Horizontal(-1);
        else if (k is Key.Right or Key.D || joy == JoyButton.DpadRight) Horizontal(1);
        else if (k is Key.Enter or Key.KpEnter || joy == JoyButton.A) Choose(focus);
    }
}
