using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    public Voyage Run = null!;
    OceanView3D ocean = null!;
    SeaSound sound = null!;
    readonly SailingRoute route = new();
    Vector2 uiPointer = new(-1000, -1000);
    bool closing;
    int gameSpeed = 1;
    Hud hud = null!;
    CanvasLayer layer = null!;
    Control menuRoot = null!;
    Font titleFont = null!, bodyFont = null!;
    bool title = true, choosingBoat, controls, activate;
    BoatKind selectedBoat;
    VoyageMode shownMode;
    uint selectedSeed = NewSeed();
    int creditedSilver, bounty;
    float toastTime, lootNoticeTime;
    string toast = "", lootNotice = "";
    V2 lootNoticePosition;
    static uint NewSeed() => (uint)Random.Shared.NextInt64(1, 1L << 32);

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        bodyFont = ThemeDB.FallbackFont;
        titleFont = new SystemFont { FontNames = ["Georgia", "Palatino", "DejaVu Serif"], FontWeight = 650 };
        LoadProgress();
        Run = new(selectedSeed, selectedBoat);
        ocean = new() { Voyage = Run, Menu = true };
        AddChild(ocean);
        sound = new();
        AddChild(sound);
        layer = new();
        AddChild(layer);
        hud = new() { Game = this, TitleFont = titleFont, BodyFont = bodyFont };
        layer.AddChild(hud);
        GetWindow().Title = "Boats ’n’ Beasts II";
        BuildMenu();
    }

    public override void _Process(double delta)
    {
        if (closing) return;
        float dt = (float)Math.Min(delta, .05);
        if (Run.IsActive && !title)
        {
            toastTime = Math.Max(0, toastTime - dt);
            lootNoticeTime = Math.Max(0, lootNoticeTime - dt);
            for (int step = 0; step < gameSpeed && Run.IsActive; step++)
            {
                V2 move = new((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
                    (Down(Key.S) || Down(Key.Down) ? 1 : 0) - (Down(Key.W) || Down(Key.Up) ? 1 : 0));
                if (move != V2.Zero) route.Clear();
                else move = route.Steer(Run.Position, dt);
                Run.Tick(dt, new(move, Down(Key.Space) || Down(Key.Shift), activate));
                activate = false;
                foreach (var ev in Run.Events) Present(ev);
                Run.Events.Clear();
            }
            int reward = captain.CompleteContract(Run);
            if (reward > 0)
            {
                bounty += reward;
                Toast($"Contract complete  ·  +{reward} silver");
                sound.Play("treasure");
            }
            if (Run.SilverEarned > creditedSilver || reward > 0)
            {
                captain.Silver += Run.SilverEarned - creditedSilver;
                creditedSilver = Run.SilverEarned;
                SaveProgress();
            }
        }
        ocean.Destination = route.Destination;
        ocean.Advance(dt * (Run.IsActive && !title ? gameSpeed : 1));
        sound.Mix(dt, Run, title, muted);
        hud.QueueRedraw();
        if (!title && !controls && shownMode != Run.Mode) BuildMenu();
    }

    void Present(GameEvent ev)
    {
        ocean.Effect(ev);
        sound.Play(ev.Kind);
        switch (ev.Kind)
        {
            case "notice": Toast(ev.Message); break;
            case "boss": Toast("The Crownclaw rises  ·  stay clear of the red circles"); break;
            case "warp": route.Clear(); break;
            case "treasure": case "heal": case "landfall": case "silver":
                lootNotice = $"+{ev.Value:0} {(ev.Kind == "heal" ? "hull" : ev.Kind == "silver" ? "silver" : "XP")}";
                lootNoticePosition = ev.Position;
                lootNoticeTime = 1.35f;
                break;
        }
    }
    public override void _Input(InputEvent input)
    {
        if (input is InputEventMouseMotion motion) uiPointer = motion.Position;
        if (input is InputEventMouseButton mouse)
        {
            uiPointer = mouse.Position;
            if (!title && Run.IsActive && mouse.Pressed && hud.EquipmentAt(mouse.Position) >= 0)
            { GetViewport().SetInputAsHandled(); return; }
        }
        if (!title && input is InputEventKey key && key.PhysicalKeycode == Key.Space && !Run.IsActive)
            GetViewport().SetInputAsHandled();
    }
    public override void _UnhandledInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } click || title || !Run.IsActive) return;
        if (click.ButtonIndex == MouseButton.Left)
        {
            var offset = click.Position - new Vector2(GetViewportRect().Size.X - 100, 140);
            var target = offset.Length() <= 80 ? Run.Position + new V2(offset.X, offset.Y) * Run.ChartScale : ocean.WorldPoint(click.Position);
            route.Plot(Run.World, Run.Position, target);
            if (route.Destination == null) Toast("No clear passage  ·  try a nearer point");
        }
        else if (click.ButtonIndex == MouseButton.Right) activate = true;
        GetViewport().SetInputAsHandled();
    }
    static bool Down(Key key) => Input.IsPhysicalKeyPressed(key);
    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (key.Keycode == Key.Escape)
        {
            if (controls) controls = false;
            else if (port != PortPage.None) port = port == PortPage.Harbor ? PortPage.None : PortPage.Harbor;
            else if (title) choosingBoat = false;
            else if (Run.Mode == VoyageMode.Paused) Run.Mode = VoyageMode.Sailing;
            else if (Run.IsActive) Pause();
            BuildMenu();
        }
        else if (key.Keycode == Key.M) ToggleAudio();
        else if (!title && Run.IsActive)
        {
            if (key.PhysicalKeycode == Key.E) activate = true;
            if (key.PhysicalKeycode == Key.H && Run.AtDock) { BackToTitle(PortPage.Harbor); }
            if (key.Keycode == Key.F8 && OS.IsDebugBuild())
            {
                gameSpeed = gameSpeed switch { 1 => 10, 10 => 20, _ => 1 };
                Toast($"Developer speed  ×{gameSpeed}");
            }
        }
    }
    void ToggleAudio()
    {
        muted = !muted;
        SaveProgress();
        if (!title && Run.IsActive) Toast(muted ? "Sound off" : "Sound on");
        else BuildMenu();
    }
    void Pause()
    {
        route.Clear();
        activate = false;
        Run.Mode = VoyageMode.Paused;
    }
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && !closing)
        {
            closing = true;
            Record();
            sound.StopAll();
            GetTree().Paused = true;
            GetTree().CreateTimer(.12, true, false, true).Timeout += () => GetTree().Quit();
        }
        if (!closing && what == NotificationApplicationFocusOut && Run != null && !title && Run.IsActive)
        {
            Pause();
            Callable.From(BuildMenu).CallDeferred();
        }
    }
    void SelectBoat(BoatKind boat)
    {
        selectedBoat = boat;
        Run = new(selectedSeed, boat);
        ocean.Voyage = Run;
    }
    void Start()
    {
        lootNoticeTime = toastTime = 0;
        creditedSilver = bounty = 0;
        gameSpeed = 1;
        route.Clear();
        if (!title) { selectedSeed = NewSeed(); ocean.Reset(); }
        Run = new(selectedSeed, selectedBoat, captain.Stores, captain.Rerolls);
        ocean.Voyage = Run;
        captain.Depart();
        SaveProgress();
        title = choosingBoat = controls = activate = false;
        port = PortPage.None;
        ocean.BeginSailing();
        sound.Play("bell");
        BuildMenu();
    }
    static void ReleaseMenuInput(Node node)
    {
        if (node is Control control) { control.MouseFilter = Control.MouseFilterEnum.Ignore; control.FocusMode = Control.FocusModeEnum.None; }
        foreach (var child in node.GetChildren()) ReleaseMenuInput(child);
    }
    void BackToTitle(PortPage page = PortPage.None)
    {
        Record();
        title = true;
        choosingBoat = controls = false;
        route.Clear();
        ocean.Menu = true;
        selectedSeed = NewSeed();
        SelectBoat(selectedBoat);
        ocean.Reset();
        Open(page);
    }
    void Record()
    {
        if (title) return;
        captain.Log(Run);
        SaveProgress();
    }
    void Toast(string text) { toast = text; toastTime = 4; }
}
