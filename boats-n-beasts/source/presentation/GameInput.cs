using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    readonly List<(Rect2 Bounds,Vector2 Arrow,V2 Target)> seaMarkers = new(2);
    static bool Down(Key key) => Input.IsPhysicalKeyPressed(key);
    bool Button(JoyButton key) => Pad && Input.IsJoyButtonPressed(device, key);
    const float MoveThresholdSquared = .055f;
    static V2 LeftStick(int id) => new(Input.GetJoyAxis(id, JoyAxis.LeftX), Input.GetJoyAxis(id, JoyAxis.LeftY));
    V2 Stick => Pad ? LeftStick(device) : default;
    V2 heldSteering;
    V2 PadMove()
    {
        if (!Pad) return default;
        var arrows = new V2((Button(JoyButton.DpadRight) ? 1 : 0) - (Button(JoyButton.DpadLeft) ? 1 : 0),
            (Button(JoyButton.DpadDown) ? 1 : 0) - (Button(JoyButton.DpadUp) ? 1 : 0));
        if (arrows != default) return arrows;
        var stick = Stick;
        return stick.LengthSquared() > MoveThresholdSquared ? stick : default;
    }
    V2 Steering()
    {
        var move = new V2((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
            (Down(Key.S) || Down(Key.Down) ? 1 : 0) - (Down(Key.W) || Down(Key.Up) ? 1 : 0));
        return move == default ? PadMove() : move;
    }
    SailInput ReadSail()
    {
        var move = run.Beach != null && dashInput is V2 direction && direction != default ? direction : Steering();
        if (heldSteering != default)
        {
            if (move != default && V2.Dot(V2.Normalize(move),V2.Normalize(heldSteering)) > .9f) move = default;
            else heldSteering = default;
        }
        if (move != default || run.Beach != null) destination = null;
        if (destination is V2 point)
        {
            bool dock = point == run.Dock;
            float reach = run.Ambush && point == run.Skiff ? Voyage.EscortRadius * .75f : 44;
            if (dock && run.CanDock || V2.Distance(point,run.Position) < reach) destination = null;
            else move = (dock ? run.Channel : point) - run.Position;
        }
        bool fire = Down(Key.F) || Button(JoyButton.X) || run.Beach != null && Input.IsMouseButtonPressed(MouseButton.Left);
        if (!fire) confirmHeld = false;
        bool back = Button(JoyButton.B);
        if (!back) backHeld = false;
        bool boost = dashInput.HasValue || run.Beach == null &&
            (Down(Key.Space) || Down(Key.Shift) || back && !backHeld || Input.IsMouseButtonPressed(MouseButton.Right));
        var input = new SailInput(move, boost, !confirmHeld && (attackTapped || run.Beach!=null && fire && log.Hold), interact, destination);
        interact = attackTapped = false;
        dashInput = null;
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
        pressed = -1;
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
        if (history.TryPop(out var previous)) ShowPage(previous.Page,previous.Focus);
        else if (page==Page.Play) Pause();
        else if (page==Page.Pause) Resume();
        else if (page==Page.Result && screenAge >= .12f) Home();
    }

    public override void _Input(InputEvent ev)
    {
        if (backgrounded) return;
        if (ev is InputEventJoypadMotion axis && axis.Axis is JoyAxis.LeftX or JoyAxis.LeftY)
        {
            if (Playing ? LeftStick(axis.Device).LengthSquared() > MoveThresholdSquared : Math.Abs(axis.AxisValue) > .48f)
                device = axis.Device;
            return;
        }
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
            if (mouse.Pressed && (!Playing || PadMove() == default || run.Beach == null && mouse.ButtonIndex == MouseButton.Left))
                device = -1;
            if (Playing)
            {
                if (!mouse.Pressed) return;
                if (mouse.ButtonIndex == MouseButton.Left)
                {
                    if (run.Beach is { Fishing:true } or { Searching:true, Secret:Secret.Chimes }) interact = true;
                    else if (run.Beach != null) attackTapped = true;
                    else
                    {
                        var point = ocean.WorldPoint(mouse.Position);
                        var cursor = mouse.Position-Position;
                        foreach (var marker in seaMarkers)
                            if (marker.Bounds.HasPoint(cursor) || marker.Arrow.DistanceSquaredTo(cursor) <= 26*26)
                                point = marker.Target;
                        destination = V2.Distance(point,run.Dock)<160 ? run.Dock : point;
                    }
                }
                if (mouse.ButtonIndex == MouseButton.Right) dashInput = Steering();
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
                        float x = (mouse.Position.X-Position.X-row.Rect.Position.X)/row.Rect.Size.X;
                        bool previous = x < .75f && (page != Page.Post || x > .53f);
                        Choose(hover,row.Adjust != null && previous ? -1 : 0);
                    }
                    pressed = -1;
                }
            }
            return;
        }
        if (!ev.IsPressed() || ev.IsEcho()) return;
        Key k = Key.None;
        JoyButton joy = JoyButton.Invalid;
        if (ev is InputEventKey key)
        {
            k = key.PhysicalKeycode;
            if (!Playing || k == Key.Escape || PadMove() == default) device = -1;
        }
        else if (ev is InputEventJoypadButton pad) { device = pad.Device; joy = pad.ButtonIndex; }
        else return;
        pressed = -1;
        if (page == Page.Reunion)
        {
            if (screenAge >= .35f && (k is Key.Enter or Key.KpEnter or Key.Escape || joy is JoyButton.A or JoyButton.B or JoyButton.Start))
                ShowPage(Page.Result);
            return;
        }
        if (k == Key.Escape || joy == JoyButton.Start)
        {
            Back();
            return;
        }
        if (Playing)
        {
            if (k is Key.E or Key.Enter || joy == JoyButton.A) interact = true;
            if (k == Key.F || joy == JoyButton.X) attackTapped = true;
            if (k is Key.Space or Key.Shift || joy == JoyButton.B) dashInput = Steering();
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
