using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class OceanView3D : Node3D
{
    public Voyage Voyage = null!;
    public bool Menu, ReducedMotion, Rescued, PickleHome;
    public float HomeBell;
    public float Clock { get; private set; }
    public float Impact { get; private set; }
    public float TrailView { get; private set; }
    public float LandZoom { get; private set; }
    public Vector2 Camera { get; private set; }
    static bool Scenic(Place p) => p.Kind!=PlaceKind.Causeway && (OceanWorld.IsSolid(p) || p.Kind==PlaceKind.Whirlpool);
    static readonly Place[] coast = StartingArea.Places.Where(Scenic).ToArray();
    Place[] landmarks = [];
    IReadOnlyList<Place>? loaded;
    readonly Dictionary<string, Node3D> scenery = new();
    readonly Dictionary<Enemy, Node3D> creatures = new();
    readonly NativeStage3D stage = new();
    readonly Effects3D effects = new();
    readonly Beacons beacons = new();
    readonly ShoreEffects shoreEffects = new();
    Node3D? deckhand, drowned;
    MeshInstance3D? trawl, catchFish;
    Node3D boat = null!, hero = null!, skipper = null!, mastLight = null!;
    static readonly StringName MendParameter = "mend_start";
    static readonly StringName WindParameter = "canvas_wind";
    MeshInstance3D mainsail = null!, pipsBell = null!;
    Vector2 canvasWind;
    float vistaStart;
    public bool Spyglass;
    public int? PreviewFitting;
    (int Weapon,int Rank,int Rigging,Stop Hand,bool Flag,bool Veil,int Trawl)? fitting;
    public float Finale { get; private set; }
    V2 diveTravel;
    float diveEnd, pitch, arrival, night = .64f, squall, panorama, soaring, portView;
    public V2? Destination { set => effects.Destination = value; }

    static readonly StringName FocusParameter = "focus";
    readonly ShaderMaterial silhouette = GD.Load<ShaderMaterial>("res://source/presentation/silhouette.tres");
    ShaderMaterial shoal = null!;
    static readonly NodePath FlamePath = "Flame";
    Node3D? highlighted;
    void Highlight(Node3D root)
    {
        if (highlighted==root) return;
        if (IsInstanceValid(highlighted)) Overlay(highlighted!,null);
        Overlay(root,silhouette);
        highlighted = root;
    }

    static void Overlay(Node3D root,ShaderMaterial? material)
    {
        foreach (var part in root.FindChildren("*","MeshInstance3D",true,false).OfType<MeshInstance3D>())
            part.MaterialOverlay = material;
    }

    public override void _Ready()
    {
        shoal = new ShaderMaterial { Shader = silhouette.Shader, RenderPriority = 1 };
        shoal.SetShaderParameter("hostile",true);
        AddChild(stage);
        AddChild(effects);
        AddChild(shoreEffects);
        AddChild(beacons);
        hero = CaptainArt.Build();
        AddChild(hero);
        Reset();
    }
    public Vector2 Screen(V2 p, float height = 0) => stage.Screen(p,height) - (GetViewport().GetVisibleRect().Size-new Vector2(1440,900))*.5f;
    HarborLife? Harbor => scenery.GetValueOrDefault("home:harbor") as HarborLife;
    public V2? NoteTarget(Vector2 screen) => shoreEffects.NoteTarget(stage.Lens,screen,Voyage.Dock);
    public bool OverNell(Vector2 screen) => Harbor is { Visible:true } port && port.OverNell(stage.Lens,screen);
    public bool OverDrownedCrew(Vector2 screen,float radius)
    {
        if (drowned is not { Visible:true }) return false;
        for (int i=0;i<drowned.GetChildCount();i++)
        {
            var sailor = drowned.GetChild<Node3D>(i);
            if (stage.Lens.UnprojectPosition(sailor.GlobalPosition).DistanceSquaredTo(screen)<=radius*radius) return true;
        }
        return false;
    }
    public V2 WorldPoint(Vector2 screen)
    {
        if (effects.SupplyAt(stage.Lens,screen,Voyage.Health < Voyage.MaxHealth) is V2 supply) return supply;
        return stage.WorldPoint(screen);
    }
    public void Reset()
    {
        foreach (var root in scenery.Values) root.QueueFree();
        scenery.Clear();
        foreach (var root in creatures.Values) root.QueueFree();
        creatures.Clear();
        effects.Reset();
        shoreEffects.Reset();
        diveEnd = pitch = Finale = Impact = LandZoom = arrival = squall = panorama = soaring = portView = 0;
        night = .64f;
        Camera = Home;
        stage.Follow(Camera, 9.38f);
    }
    static Vector2 Home => new(-412, -382);
    public void Effect(GameEvent ev)
    {
        if (ev.Kind == "vista")
        {
            vistaStart = Clock;
            Spyglass = false;
        }
        if (ev.Kind == "pulse") beacons.Pulse(Clock);
        if (ev.Kind == "mend") mainsail.SetInstanceShaderParameter(MendParameter,Clock);
        if (ev.Kind == "hurt") Impact = 1;
        if (ev.Kind == "calm")
        {
            diveEnd = Clock + .9f;
            var delta = Voyage.Dock - ev.Position;
            diveTravel = ReducedMotion ? V2.Zero : delta * (200 / Math.Max(200,delta.Length()));
            ev = ev with { End = ev.Position + diveTravel };
        }
        if (Voyage.Beach == null && ev is { Kind:"kill", Value:1 })
        {
            var offset = ev.Position-Voyage.Position;
            if (Math.Abs(offset.Y)<145 && Math.Abs(offset.X)<255)
                offset.X = MathF.CopySign(102,offset.X)+offset.X*.6f;
            shoreEffects.Play(ev with { Kind="voice", Position=Voyage.Position+offset });
        }
        if (Voyage.Beach != null || ev.Kind is "haul" or "chord" or "swipe" or "note" or "slam" or "tidalWave" or "lightning") shoreEffects.Play(ev);
        else effects.Effect(ev);
    }

    public void Advance(float dt)
    {
        Clock += dt;
        Impact = Mathf.MoveToward(Impact, 0, dt * 3.2f);
        if (!Menu) arrival = Math.Min(1, arrival + dt * .85f);
        var shore = Voyage.Beach;
        float crossing = Voyage.Mode switch
        {
            VoyageMode.Landing or VoyageMode.Returning => Mathf.SmoothStep(.30f, 1, Voyage.PierProgress),
            _ => shore == null ? 0 : 1
        };
        LandZoom = crossing;
        panorama = Mathf.MoveToward(panorama,shore is { Surveying:true } ? 1 : 0,ReducedMotion ? 1 : dt*1.4f);
        var focus = NauticalPalette.G(ReducedMotion ? Voyage.Position : Voyage.Position + Voyage.Velocity * .19f);
        var view = GetViewport().GetVisibleRect().Size;
        const float height = 900, seaSize = height / 74;
        float size = ReducedMotion && !Menu ? seaSize : Mathf.Lerp(9.38f, seaSize, Mathf.SmoothStep(0, 1, arrival));
        bool entering = !Menu && !ReducedMotion && Voyage.SeaClear && Voyage.Mode is VoyageMode.Sailing or VoyageMode.Landing;
        if (entering)
        {
            if (Voyage.Mode==VoyageMode.Landing)
                focus = NauticalPalette.G(V2.Lerp(Voyage.Approach,Voyage.Island.Position+Headlands.Jetty,Mathf.SmoothStep(0,.64f,Voyage.PierProgress)));
            float pier = Mathf.Clamp((1140-V2.Distance(Voyage.Position,Voyage.Dock))/915,0,1);
            portView = Mathf.MoveToward(portView,pier,dt*.86f);
            float reveal = Mathf.SmoothStep(0,1,portView);
            focus.Y -= 532*reveal;
            size += 7.4f*reveal;
        }
        else portView = 0;
        if (shore != null)
        {
            var center = NauticalPalette.G(Voyage.Island.Position);
            var player = NauticalPalette.G(shore.Position);
            Vector2 track;
            if (ReducedMotion)
                track = player - player.LimitLength(535) * (1 - Mathf.SmoothStep(535,1600,player.Length()));
            else
            {
                float explore = Mathf.SmoothStep(430,730,player.Length());
                track = player.Lerp(player * new Vector2(.13f,.17f),1-explore);
                track += NauticalPalette.G(shore.Velocity) * (.22f*explore);
                float port = Mathf.SmoothStep(2180,3100,player.Y)*(1-Mathf.SmoothStep(240,850,Mathf.Abs(player.X)));
                track.Y -= 638*port;
                size = Mathf.Lerp(size,Mathf.Lerp(10.65f,8.5f,explore)+port*12.6f,crossing);
                if (Voyage.Stage==0 && !shore.Flying && shore.Exploring)
                {
                    var bend = V2.Lerp(shore.Map.Areas[1].Center,shore.Map.Areas[3].Center,.5f);
                    float falls = 1-Mathf.SmoothStep(180,805,V2.Distance(shore.Position,bend));
                    float tea = 1-Mathf.SmoothStep(170,595,V2.Distance(shore.Position,shore.Site(Stop.Tea)));
                    track.Y -= 695*falls + 162*tea;
                    size += 16.5f*falls;
                    float west = Mathf.SmoothStep(1570,2330,-player.X)*Mathf.SmoothStep(180,860,player.Y);
                    float quay = 1-Mathf.SmoothStep(135,865,V2.Distance(shore.Position,shore.Map.Areas[16].Center));
                    track += new Vector2(-296,-375)*quay;
                    size += 5.7f*west+9.14f*quay;
                }
                if (shore.Map.Cable is { } cable && shore.Exploring)
                {
                    float liftView = 1-Mathf.SmoothStep(105,630,V2.Distance(shore.Position,cable.Nearest(shore.Position)));
                    track = track.Lerp(new Vector2(1880,shore.Elevation-2010),liftView);
                    size = Mathf.Lerp(size,25,liftView);
                }
                if (shore.Secret==Secret.Salvage)
                {
                    float nest = 1-Mathf.SmoothStep(310,1380,V2.Distance(shore.Position,shore.Map.Areas[11].Center));
                    track += new Vector2(-542,-89)*nest;
                    size += 9.6f*nest;
                }
            }
            focus = focus.Lerp(center + track + new Vector2(0,-51-shore.Elevation), crossing);
        }
        TrailView = shore is { Exploring:true, Flying:false, LookingBack:false } ? crossing * Mathf.SmoothStep(11,25,size) : 0;
        soaring = Mathf.MoveToward(soaring,shore is { Flying:true } ? 1 : 0,dt*.95f);
        if (ReducedMotion && shore is { Flying:true })
        {
            V2 Project(V2 p) => p - V2.UnitY * shore.Map.Height(p);
            var from = Project(shore.Launch);
            var to = Project(shore.Destination);
            float headroom = shore.Chorus ? 720 : 240;
            var middle = (from + to - V2.UnitY * headroom) * .5f;
            float width = Math.Abs(from.X-to.X);
            if (shore.FromLoft)
            {
                width = Shore.LoftFlight(shore.Launch,.5f).X-to.X;
                middle.X = to.X+width*.5f;
            }
            focus = NauticalPalette.G(Voyage.Island.Position + middle);
            size = Math.Max(19, Math.Max((Math.Abs(from.Y-to.Y)+headroom+600)*.0092f,
                (width+580)*.01f*height/view.X));
        }
        else if (!ReducedMotion && soaring>0)
        {
            float ease = Mathf.SmoothStep(0,1,soaring);
            focus += (shore?.UsedLine==true ? new Vector2(-320,0) : shore?.ToPort==true ? new Vector2(0,610) : shore?.Chorus==true ? new Vector2(-430,720) : new Vector2(430,875))*ease;
            size = Mathf.Lerp(size,shore?.UsedLine==true ? 19 : 32,ease);
        }
        if (panorama > 0)
        {
            float fade = Mathf.SmoothStep(0,1,panorama);
            var areas = Voyage.Beach!.Map.Areas;
            float north = areas.Min(a=>a.Center.Y-a.Height-a.Radius);
            float south = Itinerary.Pier.Y+160;
            var center = new V2(Voyage.Beach.Map.MidpointX,(north+south)*.5f+175);
            focus = focus.Lerp(NauticalPalette.G(Voyage.Island.Position + center),fade);
            size = Mathf.Lerp(size,(south-north)*.0102f,fade);
        }
        bool victory = Voyage.Mode == VoyageMode.Victory;
        if (victory)
        {
            Finale += dt;
            float reveal = ReducedMotion ? 1 : Mathf.SmoothStep(0, 2.3f, Finale);
            focus = focus.Lerp(NauticalPalette.G(Voyage.Island.Position + Shore.Beacon + new V2(0, 18-shore!.Map.Peak)), reveal);
            size = Mathf.Lerp(size, 3.04f, reveal);
        }
        if (PreviewFitting.HasValue)
        {
            size = height / 241;
            focus = NauticalPalette.G(Voyage.Position) - new Vector2(147,75);
        }
        else if (Menu)
        {
            focus = Home;
            if (!ReducedMotion) focus += new Vector2(11 * Mathf.Sin(Clock * .22f), 7 * Mathf.Cos(Clock * .18f));
        }
        Camera = Menu || ReducedMotion ? focus : Camera.Lerp(focus, 1 - Mathf.Exp(-dt * (panorama>0 ? 12 : 7)));
        var shake = ReducedMotion ? Vector2.Zero : new Vector2(Mathf.Sin(Clock * 98), Mathf.Cos(Clock * 112)) * Impact * 6;
        float lift = Menu || shore!=null ? 0 : SeaPitch();
        if (!ReducedMotion && Voyage is { Mode:VoyageMode.Returning, Stage:1, Risky:true })
            lift = Mathf.SmoothStep(.3f,.72f,Voyage.Transition);
        pitch = ReducedMotion ? lift : Mathf.Lerp(pitch,lift,1-Mathf.Exp(-dt*(lift>pitch ? 6 : 2)));
        if (shore is not { LookingBack:true }) stage.Follow(Camera + shake, size * (view.Y / height), pitch);
        float shade = victory ? .34f : Menu ? .64f : Voyage.Stage switch { 0 => .04f, 1 => .60f, _ => 1 };
        night = Mathf.MoveToward(night, shade, dt * .17f);
        squall = Mathf.MoveToward(squall, !Menu && Voyage.Stage == 2 && !Voyage.Ended ? 1 : 0, dt * .26f);
        stage.Advance(Clock, night, squall);
        SyncScenery(view * (size / (2 * height * NativeStage3D.Unit)));
        beacons.Sync(Voyage, Clock, Finale, ReducedMotion, Clock-vistaStart, Spyglass);
        SyncBoat(dt);
        shoreEffects.Visible = shore is not { LookingBack:true };
        if (!shoreEffects.Visible) stage.Overlook(hero.Position,boat.Position,Spyglass,Voyage.Stage);

        var subject = hero.Visible ? hero : boat;
        Highlight(subject);
        silhouette.SetShaderParameter(FocusParameter,new Vector4(subject.Position.X,subject.Position.Y,subject.Position.Z,hero.Visible ? .78f : Mathf.Lerp(1.36f,ActorArt3D.BoatHudHeight,pitch)));
        SyncEnemies();
        if (!Menu) effects.Sync(Voyage, dt, ReducedMotion);
        shoreEffects.Sync(Voyage, Clock, Finale, ReducedMotion, TrailView);
    }

    float SeaPitch()
    {
        if (ReducedMotion) return Voyage.Stage==1 || Voyage.Risky ? 1 : 0;
        float lift = 0;
        foreach (var island in Itinerary.Islands)
        foreach (var area in Itinerary.Terrain[island.Style].Areas)
        {
            var offset = island.Position + area.Center - Voyage.Position;
            if (area.Height<300 || offset.Y < -area.Radius) continue;
            float across = 1-Mathf.SmoothStep(area.Radius+90,area.Radius+520,Mathf.Abs(offset.X));
            float rise = 1-Mathf.SmoothStep(120,area.Height+770,offset.Y-area.Radius);
            lift = Mathf.Max(lift,across*rise*Mathf.SmoothStep(-area.Radius,0,offset.Y));
        }
        return lift;
    }

    void SyncScenery(Vector2 halfView)
    {
        var places = Voyage.World.Places;
        if (loaded != places)
        {
            loaded = places;
            landmarks = coast.UnionBy(places.Where(Scenic),p => p.Id).ToArray();
            foreach (var id in scenery.Keys.Where(id => !landmarks.Any(p => p.Id == id)).ToArray())
            {
                scenery[id].QueueFree();
                scenery.Remove(id);
            }
        }
        effects.Visible = !Menu && panorama < .1f && Voyage.Beach is not { LookingBack:true };
        Place? incoming = null;
        float nearest = float.MaxValue;
        float width = Math.Max(1550,halfView.X+190);
        float depth = Math.Max(1480,halfView.Y/NativeStage3D.Foreshortening+310);
        var portIsland = Voyage.Beach==null ? null : Voyage.Island;
        bool overview = panorama>0 || soaring>0 || Voyage.Beach is { LookingBack:true };
        foreach (var place in landmarks)
        {
            var delta = place.Position - new V2(Camera.X,Camera.Y);
            float extent = place.Radius + (place.Kind is PlaceKind.Terrace or PlaceKind.Landing ? 1250 : 0);
            bool local = portIsland!=null && (place==portIsland ||
                place.Kind==PlaceKind.Terrace && place.Style/Itinerary.TerraceStride==portIsland.Style);
            float outside = Math.Max(Math.Abs(delta.X)-width,Math.Abs(delta.Y)-depth)-extent;
            bool visible = overview ? local : outside<0;
            if (!local && outside>OceanWorld.ChunkSize)
            {
                if (scenery.Remove(place.Id,out var distant)) distant.QueueFree();
            }
            else if (scenery.TryGetValue(place.Id,out var node)) node.Visible = visible;
            else if ((visible || local) && delta.LengthSquared() < nearest)
            {
                nearest = delta.LengthSquared();
                incoming = place;
            }
        }
        if (incoming != null)
        {
            var root = incoming.Kind == PlaceKind.Landing
                ? EnvironmentArt3D.Landing(incoming, Voyage.World.Seed)
                : EnvironmentArt3D.Build(incoming);
            AddChild(root);
            root.Position = NativeStage3D.Point(incoming.Position, incoming.Kind == PlaceKind.Landing ? Itinerary.Terrain[incoming.Style].Peak*.01f : 0);
            scenery.Add(incoming.Id, root);
        }
        if (Harbor is { Visible:true } port)
        {
            float home = 1 - Mathf.SmoothStep(0,.82f,arrival);
            port.Animate(ReducedMotion ? 0 : Clock, Rescued ? home : 0, PickleHome ? home : 0, Voyage.Answered ? Voyage.ReplyAge : null,HomeBell);
        }
        foreach (var island in Itinerary.Islands)
            if (scenery.TryGetValue(island.Id, out var ground))
                ground.GetNode<Node3D>(FlamePath).Visible = island.Style switch
                {
                    0 => Voyage.Lit > 0, 3 => Voyage.Lit > 2, _ => Voyage.Lit > 1 && (island.Style == 2) == Voyage.Risky
                };
        stage.SetWhirlpools(scenery.Values.OfType<Whirlpool3D>().Where(v => v.Visible));
    }

    public string? Footfall { get; private set; }
    V2? lastStep;
    float stride;

    float StepPhase(Shore shore, Crossing? ladder, float dt, out float speed)
    {
        speed = Math.Min(1, shore.Velocity.Length() / (ladder?.ClimbSpeed ?? 200));
        if (Voyage.Mode != VoyageMode.Ashore || shore.Flying || shore.Riding || shore.DashTime > 0)
        {
            lastStep = null;
            return Clock * 17;
        }
        var from = lastStep ?? shore.Position;
        lastStep = shore.Position;
        if (ladder is { } path)
        {
            float Rung(V2 point) => path.Rungs * (path.Rise(path.Progress(point))-path.Bottom)/(path.Top-path.Bottom);
            float next = Rung(shore.Position);
            if (Mathf.RoundToInt(Rung(from)) != Mathf.RoundToInt(next)) Footfall = "rung";
            return next * Mathf.Pi;
        }
        float distance = V2.Distance(from,shore.Position);
        if (dt > 0) speed = Math.Min(speed, distance / (200 * dt));
        float steps = stride + distance / 44;
        if (speed > .1f && (int)steps != (int)stride)
        {
            Footfall = "step";
            if (shore.Exploring)
                foreach (var crossing in shore.Map.Trails)
                {
                    if (crossing.Ridge || crossing.Lift) continue;
                    float t = crossing.Progress(shore.Position);
                    if (t<=0 || t>=1 || V2.DistanceSquared(shore.Position,V2.Lerp(crossing.Start,crossing.End,t))>=crossing.Width*crossing.Width) continue;
                    Footfall = "plank";
                    break;
                }
        }
        stride = steps % 2;
        return stride * Mathf.Pi;
    }

    void SyncWatch(float elapsed)
    {
        if (mastLight.Visible && Voyage.Stage==1 && Voyage.GhostFlag)
        {
            if (drowned==null) AddChild(drowned = SalvageArt.DrownedWatch());
            drowned.Visible = true;
            drowned.Position = boat.Position;
            for (int i=0;i<3;i++)
            {
                var ghost = drowned.GetChild<Node3D>(i);
                float t = elapsed-(i==0 ? 0 : i==1 ? .47f : .83f);
                float wave = ReducedMotion ? 0 : Mathf.Sin(t*3);
                float rise = ReducedMotion ? 1 : Mathf.SmoothStep(0,.58f,t);
                ghost.Position = new(1.31f+.16f*(i-1),.45f+.06f*wave+(i==1 ? .22f : 0)-1.22f*(1-rise),.87f+(i-1)*.97f);
                ghost.Rotation = new(.44f,-.40f+.17f*wave,.11f*wave);
                ghost.Scale = Vector3.One*(i==1 ? 1.2f : .94f);
            }
        }
        else if (drowned!=null) drowned.Visible = false;
    }

    void SyncBoat(float dt)
    {
        Footfall = null;
        int weapon = PreviewFitting ?? Voyage.Weapon;
        int rank = Math.Max(1,Voyage.Weapons[weapon]);
        var crew = Voyage.Stage==2 || Voyage.Mode==VoyageMode.Returning ? Voyage.Deckhand : Stop.None;
        var signature = (weapon,rank,Voyage.Rigging,crew,Voyage.GhostFlag,Voyage.Veil,Voyage.Trawl);
        if (fitting != signature)
        {
            fitting = signature;
            boat?.QueueFree();
            boat = ActorArt3D.Boat(weapon,rank,Voyage.Rigging,Voyage.GhostFlag,Voyage.Veil);
            skipper = boat.GetNode<Node3D>("Sculpture/Skipper");
            mainsail = boat.GetNode<MeshInstance3D>("Sculpture/MainSail");
            pipsBell = SalvageArt.PipsBell();
            mainsail.AddChild(pipsBell);
            canvasWind = default;
            mastLight = new Node3D { Position=Vector3.Up*ActorArt3D.BoatHudHeight };
            Lantern.Mount(mastLight,Vector3.Zero,1,false);
            boat.GetChild(0).AddChild(mastLight);
            deckhand = crew==Stop.None ? null : SalvageArt.Local(crew);
            if (deckhand!=null)
            {
                deckhand.Scale = Vector3.One*.47f;
                boat.GetChild(0).AddChild(deckhand);
            }
            trawl = Voyage.Trawl>0 ? SalvageArt.Trawl(true,Voyage.Trawl==2) : null;
            if (trawl!=null)
            {
                trawl.Position = new(0,.46f,.84f);
                trawl.Scale = Vector3.One*.64f;
                trawl.AddChild(catchFish = SalvageArt.SilverFish());
                boat.GetChild(0).AddChild(trawl);
            }
            AddChild(boat);
        }
        if (trawl!=null)
        {
            trawl.Rotation = new(-.85f-(ReducedMotion ? 0 : .09f*Mathf.Sin(Clock*3.5f)),0,0);
            catchFish!.Visible = Voyage.TrawlFull;
        }
        pipsBell.Visible = Voyage.PipsBell;
        if (pipsBell.Visible)
        {
            float age = Voyage.PulseDelay-Voyage.PulseCooldown;
            float swing = ReducedMotion ? 0 : Mathf.Sin(age*19)*Mathf.Exp(-age*4);
            pipsBell.Rotation = new(0,0,Mathf.Pi+swing);
        }
        bool boosting = !Menu && Voyage.IsBoosting && Voyage.Mode==VoyageMode.Sailing;
        float pressure = Math.Max(canvasWind.X,canvasWind.Y);
        float fill = Menu ? 0 : Mathf.MoveToward(pressure,boosting ? 1 : 0,dt*(boosting ? 6 : 4));
        var wind = new Vector2(ReducedMotion ? 0 : fill,Voyage.Tailwind ? fill : 0);
        if (wind != canvasWind)
        {
            canvasWind = wind;
            mainsail.SetInstanceShaderParameter(WindParameter,wind);
        }
        boat.Position = NativeStage3D.Point(Voyage.Position);
        boat.Rotation = new(0, -Voyage.Heading, 0);
        var target = Voyage.Enemies.MinBy(e => V2.DistanceSquared(e.Position, Voyage.Position));
        var aim = target == null ? 0 : Voyage.Heading - MathF.Atan2(target.Position.X - Voyage.Position.X, Voyage.Position.Y - target.Position.Y);
        ActorArt3D.AnimateBoat(boat, Clock, Voyage.Velocity.Length() * .01f, aim);
        var shore = Voyage.Beach;
        bool crossing = Voyage.Mode is VoyageMode.Landing or VoyageMode.Returning;
        hero.Visible = shore != null && (!crossing || Voyage.PierProgress >= .4f);
        skipper.Visible = !hero.Visible;
        mastLight.Visible = shore is { LookingBack:true };
        float elapsed = Clock-vistaStart;
        float pulse = 0;
        if (mastLight.Visible)
        {
            float beat = elapsed >= .83f ? elapsed-.83f : elapsed >= .47f ? elapsed-.47f : elapsed;
            if (!ReducedMotion) pulse = 1-Mathf.SmoothStep(0,.34f,beat);
            mastLight.Scale = Vector3.One*(.78f+1.34f*pulse);
        }
        SyncWatch(elapsed);
        if (deckhand!=null)
        {
            bool greeting = mastLight.Visible;
            deckhand.Position = greeting ? new(-.308f,.31f,-.135f) : new(.188f,.45f,.608f);
            deckhand.Rotation = new(0,greeting ? .48f : crew==Stop.Diver ? Mathf.Pi : 0,0);
            deckhand.GetChild<Node3D>(0).Rotation = new(0,0,greeting ? .21f+.48f*pulse : 0);
        }
        if (shore == null || !hero.Visible)
        {
            lastStep = null;
            stride = 0;
            return;
        }
        var local = shore.Position;
        float height = .205f + shore.Elevation*.01f;
        float scale = 1.10f;
        float heading = shore.Heading;
        var ladder = shore.Ladder;
        float phase = StepPhase(shore, ladder, dt, out float speed);
        if (crossing)
        {
            bool arrive = Voyage.Mode == VoyageMode.Landing;
            float t = (Voyage.PierProgress - .4f) / .6f;
            float jump = Math.Min(1, t * 2);
            var plank = Headlands.Port + new V2(0, 688);
            var helm = ToLocal(skipper.GlobalPosition);
            var deck = new V2(helm.X, helm.Z) / NativeStage3D.Unit - Voyage.Island.Position;
            local = t < .5f ? V2.Lerp(deck, plank, jump) : V2.Lerp(plank, local, t * 2 - 1);
            height = Mathf.Lerp(helm.Y, height, jump) + .78f * Mathf.Sin(jump * Mathf.Pi);
            scale = .60f + jump * .50f;
            heading = (arrive ? 0 : Mathf.Pi) - (1 - Mathf.SmoothStep(.35f, .6f, t)) * 1.25f;
            speed = 1;
        }
        if (Voyage.Mode == VoyageMode.Victory)
        {
            float t = Mathf.Clamp((Finale-.1f)/1.3f,0,1);
            float approach = Mathf.SmoothStep(0,1,t);
            var from = local-Shore.Beacon;
            var beside = new V2(-69,72);
            float start = Mathf.Atan2(from.Y,from.X);
            float turn = Mathf.AngleDifference(start,Mathf.Atan2(beside.Y,beside.X));
            float angle = start+turn*approach;
            var radial = new V2(Mathf.Cos(angle),Mathf.Sin(angle));
            float radius = Mathf.Lerp(from.Length(),beside.Length(),approach);
            local = Shore.Beacon + radial*radius;
            var travel = new V2(beside.Length()-from.Length(),turn*(from.Length()+beside.Length())*.5f);
            float distance = travel.Length();
            float facing = distance<8 ? 1.66f : start+Mathf.Atan2(travel.Y,travel.X)+Mathf.Pi/2;
            heading = Mathf.LerpAngle(heading,facing,Mathf.SmoothStep(0,.24f,Finale)) + turn*approach;
            heading += Mathf.AngleDifference(facing+turn,1.66f)*Mathf.SmoothStep(1.24f,1.68f,Finale);
            speed = Math.Min(1,distance*6*t*(1-t)/260);
            phase = approach*distance*Mathf.Pi/44;
        }
        float glide = 0;
        if (shore.Flying && shore.Chorus)
        {
            float edge = Math.Min(V2.Distance(local,shore.Launch),V2.Distance(local,shore.Destination));
            glide = Mathf.SmoothStep(0,310,edge);
            scale += .62f*glide;
        }
        hero.Position = NativeStage3D.Point(Voyage.Island.Position + local, height);
        hero.Scale = Vector3.One * (scale + .27f*TrailView);
        bool kite = shore.Flying && !shore.Chorus && !shore.Sliding;
        hero.Rotation = kite ? SalvageArt.KiteRotation(heading,Clock,ReducedMotion) : new(0, -heading, 0);
        CaptainArt.Animate(hero, Clock, speed, Math.Max(0,shore.Strike-Finale)/.22f, shore.Combo,
            Math.Max(0,shore.DashTime-Finale)/.18f, Math.Max(0,shore.Hurt-Finale)/.23f, ladder, phase, glide, kite, Finale);
    }

    void SyncEnemies()
    {
        var land = Voyage.Beach;
        var active = land?.Enemies ?? Voyage.Enemies;
        foreach (var e in creatures.Keys.Where(e => !active.Contains(e)).ToArray())
        {
            if (e.Kind == EnemyKind.Vesper && creatures[e] is SeaChoir sea && Clock < diveEnd)
            {
                float t = 1 - (diveEnd-Clock)/.9f;
                sea.Position = NativeStage3D.Point(e.Position + diveTravel*t*t, .3f*Mathf.Sin(t*Mathf.Pi)-2.9f*t*t);
                sea.Rotation = new(ReducedMotion ? 0 : -.65f*t,sea.Rotation.Y,0);
                SeaChoir.Animate(sea,e,Clock);
                continue;
            }
            creatures[e].QueueFree();
            creatures.Remove(e);
        }
        foreach (var e in active)
        {
            if (!creatures.TryGetValue(e, out var root))
            {
                root = land == null ? SeaChoir.Build(e.Kind) : ShoreChoir.Build(e.Kind);
                AddChild(root);
                if (land==null && e.Kind!=EnemyKind.Vesper) Overlay(root,shoal);
                creatures.Add(e, root);
            }
            var toward = e.Direction;
            if (toward == V2.Zero) toward = Voyage.Position - e.Position;
            root.Rotation = new(0, -MathF.Atan2(toward.X, -toward.Y), 0);
            float rise = Mathf.SmoothStep(0, Enemy.EmergenceDuration, e.Time);
            if (land == null)
            {
                float depth = e.Kind == EnemyKind.Vesper ? 2.2f : .92f;
                root.Position = NativeStage3D.Point(e.Position, -(1 - rise) * depth);
                SeaChoir.Animate(root, e, Clock);
            }
            else
            {
                root.Scale = Vector3.One * Math.Max(.001f, rise);
                root.Position = NativeStage3D.Point(Voyage.Island.Position + e.Position, .215f+Voyage.Beach!.Map.Peak*.01f);
                ShoreChoir.Animate(root, e, Clock, land);
            }
        }
    }
}
