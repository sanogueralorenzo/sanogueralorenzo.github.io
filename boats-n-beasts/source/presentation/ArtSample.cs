using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

// Separate native art proof, never constructs or changes a gameplay Voyage.
public partial class ArtSample : Node3D
{
    NativeStage3D stage = null!;
    float clock;
    bool close;
    bool boatDetail;
    int weapon = 5;
    float detailSize = 6.2f;
    bool beachReference = true;
    bool whirlpool;
    const string SettingsPath = "user://art-preview.cfg";
    Label status = null!;
    Node3D rocky = null!;
    HarborLife home = null!;
    Node3D boat = null!, knell = null!;
    readonly Enemy sample = new() { Kind = EnemyKind.Knell, Health = 1, MaxHealth = 1 };
    int islandStyle;
    int islandSize = 1;
    uint variant;
    readonly LandmarkSizes landmarkSizes = new();
    // Fixed production seeds cover the eight coastline families.
    static readonly uint[] IslandStyles = [4, 6, 1, 2, 12, 32, 33, 34, 29, 5, 14, 15, 17, 197, 514, 95, 282];
    static readonly float[] IslandSizes = [95, 200, 330, OceanWorld.MaxIslandRadius];
    const int LighthouseStyle = 14;
    static readonly uint[] LighthouseSamples = [590, 710, 514, 748];
    public override void _Ready()
    {
        var settings = new ConfigFile();
        if (settings.Load(SettingsPath) == Error.Ok)
        {
            whirlpool = (bool)settings.GetValue("preview", "whirlpool", false);
            close = (bool)settings.GetValue("preview", "close", false);
            beachReference = (bool)settings.GetValue("preview", "reference", true);
            islandStyle = Math.Clamp((int)settings.GetValue("preview", "style", 0), 0, IslandStyles.Length - 1);
            islandSize = Math.Clamp((int)settings.GetValue("preview", "size", 1), 0, IslandSizes.Length - 1);
            variant = (uint)(long)settings.GetValue("preview", "variant", 0L);
            landmarkSizes.Load(settings);
        }
        stage = new(); AddChild(stage);
        home = (HarborLife)EnvironmentArt3D.Build(new Place("sample", PlaceKind.Harbor, default, 140, 147));
        AddChild(home); home.Position = new(-3.2f, 0, -1.4f);
        boat = ActorArt3D.Boat(weapon, 1);
        AddChild(boat); boat.Rotation = new(0, -.7f, 0);
        knell = SeaChoir.Build(sample.Kind); AddChild(knell); knell.Position = new(-2,0,1.6f); knell.Rotation = new(0,2.2f,0);
        var overlay = new CanvasLayer(); AddChild(overlay);
        status = new Label { Position = new(16, 12), MouseFilter = Control.MouseFilterEnum.Ignore };
        status.AddThemeColorOverride("font_color", new Color("fff0d6"));
        status.AddThemeColorOverride("font_shadow_color", new Color("123b48"));
        status.AddThemeConstantOverride("shadow_offset_x", 1);
        status.AddThemeConstantOverride("shadow_offset_y", 1);
        overlay.AddChild(status);
        if (OS.GetCmdlineUserArgs().Contains("--lighthouse")) SelectLighthouse(LighthouseSamples[0]);
        ShowIsland();
        GetWindow().Title = "Boats ’n’ Beasts · Native art sample";
    }
    public override void _Process(double delta)
    {
        clock += (float)delta;
        var center = close ? new Vector2(rocky.Position.X, rocky.Position.Z) * 100 : Vector2.Zero;
        if (boatDetail)
        {
            var deck = boat.ToGlobal(new Vector3(0, 0, .18f));
            center = new Vector2(deck.X, deck.Z - .4f) * 100;
        }
        stage.Follow(center, boatDetail ? 1.7f : close ? detailSize : 0); stage.Advance(clock);
        home.Animate(clock, false);
        sample.Time = clock;
        SeaChoir.Animate(knell, sample, clock);
        ActorArt3D.AnimateBoat(boat, clock, 0, 0);
    }
    void ShowIsland()
    {
        if (rocky != null) { RemoveChild(rocky); rocky.QueueFree(); }
        var place = whirlpool ? new Place("sample-whirlpool", PlaceKind.Whirlpool, default, 260, 23) : beachReference
            ? new Place("sample-rock", PlaceKind.Island, default, 355.70514f, 2273309013)
            : new Place("sample-rock", PlaceKind.Island, default, IslandSizes[islandSize], IslandStyles[islandStyle] + variant);
        detailSize = MathF.Max(6.2f, place.Radius * .02f);
        rocky = EnvironmentArt3D.Build(place, landmarkSizes, out var scenery);
        AddChild(rocky);
        bool giant = place.Radius > 360;
        // Keep the normal camera and boat scale; make room for the giant footprint.
        rocky.Position = giant ? new(1, 0, 0) : new(4, 0, .4f);
        stage.SetWhirlpools(rocky is Whirlpool3D vortex ? new[] { vortex } : System.Array.Empty<Whirlpool3D>());
        boat.Position = giant ? new(-6.3f, 0, 4.6f) : Vector3.Zero;
        home.Visible = knell.Visible = !giant;
        string sizeLabel = scenery.Scale > 0 ? $" · size {scenery.Scale:0.00}" : "";
        status.Text = $"{scenery.Name}{sizeLabel} · {place.Shape?.Profile.ToString() ?? "Open water"} · radius {place.Radius:0.#} · seed {place.Style} · {(close ? "detail" : "gameplay scale")}\n"
            + "Q islands · W prison · E tower · R cycle lighthouses · T tavern · Y market · U mill · O cave · P arch\nA reference · S whirlpool · F island size · G seed · H smaller · J larger · K crew · L equipment\nZ turn left · X turn right · C view · V refresh";
        GD.Print($"ISLAND SAMPLE scenery={scenery.Name} profile={place.Shape?.Profile.ToString() ?? "Open water"} radius={place.Radius} style={place.Style}");
    }
    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.K) { boatDetail = !boatDetail; return; }
        if (boatDetail && key.Keycode is Key.Z or Key.X)
        {
            boat.RotateY(key.Keycode == Key.Z ? -.45f : .45f); return;
        }
        if (boatDetail && key.Keycode == Key.L)
        {
            weapon = (weapon + 1) % 6;
            var replacement = ActorArt3D.Boat(weapon, 3);
            replacement.Transform = boat.Transform;
            RemoveChild(boat); boat.QueueFree(); boat = replacement; AddChild(boat); return;
        }
        boatDetail = false;
        bool previousWhirlpool = whirlpool;
        if (key.Keycode is not (Key.C or Key.V)) whirlpool = false;
        switch (key.Keycode)
        {
            case Key.S: whirlpool = true; beachReference = false; close = true; break;
            case Key.W: beachReference = false; islandStyle = 8; islandSize = 3; variant = 0; close = false; break;
            case Key.E: beachReference = false; islandStyle = 9; islandSize = 1; variant = 0; close = false; break;
            case Key.R:
                int current = beachReference || previousWhirlpool || islandStyle != LighthouseStyle || islandSize != 2
                    ? -1 : Array.IndexOf(LighthouseSamples, IslandStyles[LighthouseStyle] + variant);
                SelectLighthouse(LighthouseSamples[(current + 1) % LighthouseSamples.Length]);
                break;
            case Key.Y: SelectLandmark(15); break;
            case Key.U: SelectLandmark(16); break;
            case Key.T: SelectLandmark(10); break;
            case Key.O: SelectLandmark(12); break;
            case Key.P: SelectLandmark(13); break;
            case Key.J: ResizeLandmark(.20f); break;
            case Key.H: ResizeLandmark(-.20f); break;
            case Key.A: beachReference = !beachReference; break;
            case Key.C: close = !close; break;
            case Key.Q:
                beachReference = false;
                islandStyle = (islandStyle + 1) % IslandStyles.Length; variant = 0; break;
            case Key.G:
                beachReference = false;
                float radius = IslandSizes[islandSize];
                uint seed = IslandStyles[islandStyle] + variant;
                var profile = new IslandShape(radius, seed).Profile;
                bool lighthouse = EnvironmentArt3D.SelectLandmark(radius, seed) == LandmarkKind.Lighthouse;
                do { seed++; } while ((lighthouse && EnvironmentArt3D.SelectLandmark(radius, seed) != LandmarkKind.Lighthouse) ||
                    new IslandShape(radius, seed).Profile != profile);
                variant = seed - IslandStyles[islandStyle];
                break;
            case Key.F: beachReference = false; islandSize = (islandSize + 1) % IslandSizes.Length; break;
            case Key.V: SaveSettings(); GetTree().Quit(75); return;
            default: whirlpool = previousWhirlpool; return;
        }
        SaveSettings(); ShowIsland();
    }
    void SelectLandmark(int style)
    {
        beachReference = false; islandStyle = style; islandSize = 2; variant = 0; close = false;
    }
    void SelectLighthouse(uint seed)
    {
        whirlpool = false;
        SelectLandmark(LighthouseStyle);
        variant = seed - IslandStyles[LighthouseStyle];
    }
    void ResizeLandmark(float step)
    {
        if (beachReference) return;
        landmarkSizes.Adjust(EnvironmentArt3D.SelectLandmark(IslandSizes[islandSize], IslandStyles[islandStyle] + variant), step);
    }
    void SaveSettings()
    {
        var settings = new ConfigFile();
        settings.SetValue("preview", "close", close);
        settings.SetValue("preview", "whirlpool", whirlpool);
        settings.SetValue("preview", "reference", beachReference);
        settings.SetValue("preview", "style", islandStyle);
        settings.SetValue("preview", "size", islandSize);
        settings.SetValue("preview", "variant", (long)variant);
        landmarkSizes.Save(settings);
        settings.Save(SettingsPath);
    }

}
