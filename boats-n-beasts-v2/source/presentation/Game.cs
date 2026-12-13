using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    Voyage Run = null!;
    OceanView3D ocean = null!;
    SeaSound sound = null!;
    readonly SailingRoute route = new();
    readonly List<(Rect2 Rect, Action Act)> buttons = new();
    readonly List<(GameEvent Event, float Time)> notices = new();
    bool title = true, paused, help, muted, closing, dash;
    float clock, entered, freeze;
    Vector2 pointer = new(-1, -1), pressed;
    int focus, down = -1;
    bool keyboard, dragged;
    bool Playing => !title && !paused && !help && Run.Mode == VoyageMode.Sailing;
    static uint Seed() => (uint)Random.Shared.NextInt64(1, 1L << 32);
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        LoadProgress();
        Run = new(Seed(), selected);
        ocean = new() { Voyage = Run, Menu = true, Log = captain };
        AddChild(ocean);
        sound = new();
        AddChild(sound);
        sound.Mix(0, Run, true, muted);
        GetWindow().Title = "Boats ’n’ Beasts II";
        ZIndex = 5;
    }
    void Change(bool keepCourse = false)
    {
        entered = clock;
        buttons.Clear();
        down = -1;
        focus = 0;
        dash = false;
        if (route.Drawing || !keepCourse) route.Clear();
        QueueRedraw();
    }
    void Launch(bool home, bool replay = false)
    {
        title = home;
        paused = help = false;
        Run = new(replay ? Run.World.Seed : Seed(), selected);
        notices.Clear();
        ocean.Menu = title;
        ocean.Voyage = Run;
        ocean.Reset();
        freeze = 0;
        if (!home) sound.Play("bell");
        Change();
    }
    void ToggleSound()
    {
        muted = !muted;
        SaveProgress();
    }
    void Escape()
    {
        if (help) help = false;
        else if (title) return;
        else if (Run.Mode == VoyageMode.Sailing) paused = !paused;
        else if (Run.Mode is VoyageMode.Returned or VoyageMode.Sunk) Launch(true);
        else return;
        Change(true);
    }
    static bool Down(Key key) => Input.IsPhysicalKeyPressed(key);
    public override void _Process(double delta)
    {
        if (closing) return;
        var dt = (float)Math.Min(delta, .06);
        clock += dt;
        float elapsed = paused || help ? 0 : dt;
        if (Playing)
        {
            V2 move = new((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
                (Down(Key.S) || Down(Key.Down) ? 1 : 0) - (Down(Key.W) || Down(Key.Up) ? 1 : 0));
            if (move != default) route.Clear();
            if (route.Drawing) elapsed *= .15f;
            if (freeze > 0) { freeze -= dt; elapsed *= .12f; }
            for (float left = elapsed; left > 0 && Playing;)
            {
                float step = Math.Min(left, 1f / 60);
                left -= step;
                var steer = move != default || route.Drawing ? move : route.Steer(Run.Position, step);
                Run.Tick(step, steer, dash);
                dash = false;
                foreach (var ev in Run.Events) Present(ev);
                Run.Events.Clear();
                if (!Playing)
                {
                    if (Run.Mode is VoyageMode.Returned or VoyageMode.Sunk) Finish();
                    Change();
                }
            }
        }
        ocean.Drawing = route.Drawing;
        ocean.Advance(elapsed);
        sound.Mix(dt, Run, !Playing, muted);
        notices.RemoveAll(n => clock - n.Time > 1.5f);
        QueueRedraw();
    }
    void Present(GameEvent ev)
    {
        if (ev.Kind != "victory" || Run.Tide < 3) sound.Play(ev.Kind, Run.Multiplier);
        ocean.Effect(ev);
        if (ev.Kind == "boss") freeze = .16f;
        if (ev.Kind is "haul" or "finish")
        {
            freeze = .084f;
            if (!route.Drawing && route.Closed) route.Clear();
        }
        if (ev.Kind is "haul" or "finish" or "treasure" or "hurt" or "block" or "steal" or "boss" or "lantern" || ev.Kind == "net" && ev.Value == 0)
            notices.Add((ev, clock));
    }
    public override void _Input(InputEvent ev)
    {
        if (closing || Run == null) return;
        if (ev is InputEventMouseMotion motion)
        {
            pointer = motion.Position;
            keyboard = false;
            if (pointer.DistanceTo(pressed) > 9) dragged = true;
            if (route.Drawing && !route.Closed)
            {
                route.Draw(Run, ocean.WorldPoint(pointer));
                if (route.Closed) sound.Play("tie");
            }
        }
        if (ev is InputEventMouseButton mouse)
        {
            pointer = mouse.Position;
            keyboard = false;
            if (mouse.ButtonIndex == MouseButton.Right && mouse.Pressed && Playing) dash = true;
            if (mouse.ButtonIndex != MouseButton.Left) return;
            int hit = buttons.FindIndex(b => b.Rect.HasPoint(pointer));
            if (mouse.Pressed)
            {
                pressed = pointer;
                dragged = false;
                down = hit;
                if (hit < 0 && Playing && Run.Sailing) route.Begin(Run, ocean.WorldPoint(pointer));
            }
            else if (route.Drawing)
            {
                if (!dragged && !route.Closed) route.Plot(Run.World, Run.Position, ocean.WorldPoint(pointer));
                else route.Release();
            }
            else if (hit >= 0 && hit == down) Activate(hit);
        }
        if (ev is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.M) ToggleSound();
        else if (key.Keycode == Key.Escape) Escape();
        else if (Playing)
        {
            if (key.Keycode is Key.Space or Key.Shift) dash = true;
        }
        else if (buttons.Count != 0)
        {
            keyboard = true;
            if (key.Keycode is Key.Right or Key.Down or Key.Tab) focus = (focus + 1) % buttons.Count;
            if (key.Keycode is Key.Left or Key.Up) focus = (focus + buttons.Count - 1) % buttons.Count;
            if (key.Keycode is Key.Enter or Key.Space) Activate(focus);
            if (Run.Mode == VoyageMode.Draft && key.Keycode is >= Key.Key1 and <= Key.Key3)
                Activate((int)key.Keycode - (int)Key.Key1);
        }
    }
    void Activate(int index)
    {
        if (index < 0 || index >= buttons.Count || clock - entered < .16f) return;
        sound.Play("select");
        down = -1;
        buttons[index].Act();
    }
    public override void _Notification(int what)
    {
        if (Run == null) return;
        if (what == NotificationWMWindowFocusOut && Playing) Escape();
        if (what == NotificationWMCloseRequest && !closing)
        {
            closing = true;
            sound.StopAll();
            GetTree().CreateTimer(.12, true, false, true).Timeout += () => GetTree().Quit();
        }
    }
}
