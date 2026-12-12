using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

// Read-only voyage presentation; owns bounded native scene resources.
public partial class OceanView3D : Node3D
{
    public Voyage Voyage = null!;
    public bool Menu;
    public Vector2 Camera;
    public float Clock;
    public float DepartureTime { get; private set; }
    public double DrawMs;
    public V2? Destination;
    public Vector2 Projection => new(NativeStage3D.Zoom, NativeStage3D.Zoom * NativeStage3D.Foreshortening);
    public int CachedScenery => scenery.Count;
    public int CachedEncounters => effects.CachedEncounters;
    public int TrailSamples => effects.TrailSamples;
    readonly Dictionary<string, Node3D> scenery = new();
    readonly Dictionary<int, Node3D> creatures = new();
    NativeStage3D stage = null!;
    Effects3D effects = null!;
    readonly Dictionary<Prize, Node3D> prizes = new();
    public float Impact { get; private set; }
    float dusk;
    Node3D? boat;
    string boatSignature = "";
    public override void _Ready()
    {
        stage = new(); AddChild(stage);
        effects = new(); AddChild(effects);
        Reset();
    }
    public Vector2 Screen(V2 p) => stage.Screen(p);
    public Vector2 ElevatedScreen(V2 p, float height) => stage.Screen(p, height);
    public V2 WorldPoint(Vector2 screen) => stage.WorldPoint(screen);
    public void Reset()
    {
        foreach (var root in scenery.Values) root.QueueFree(); scenery.Clear();
        foreach (var root in creatures.Values) root.QueueFree(); creatures.Clear();
        foreach (var root in prizes.Values) root.QueueFree();
        prizes.Clear();
        Impact = dusk = 0;
        boat?.QueueFree(); boat = null; boatSignature = "";
        ActorArt3D.ResetCache();
        effects.Reset(); Clock = 0; DepartureTime = 0; Camera = HomeCamera();
        stage.Follow(Camera); stage.SetWhirlpools(System.Array.Empty<Whirlpool3D>());
    }
    Vector2 HomeCamera() => new Vector2(StartingArea.Harbor.X, StartingArea.Harbor.Y) +
        GetViewport().GetVisibleRect().Size * new Vector2(.28f, .19f) / Projection;
    public void BeginSailing() { Menu = false; DepartureTime = 0; }
    public void Effect(GameEvent ev)
    {
        if (ev.Kind == "hurt") Impact = 1;
        if (ev.Kind == "warp") { Camera = NauticalPalette.G(ev.Position); effects.Reset(); }
        effects.Effect(ev);
    }
    public void Advance(float dt)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (Menu || Voyage.IsActive) Clock += dt;
        if (Menu) Camera = HomeCamera();
        else if (Voyage.Mode == VoyageMode.Sailing && (Voyage.Velocity.LengthSquared() > .01f || DepartureTime > 0))
        {
            DepartureTime += dt;
            var target = new Vector2(Voyage.Position.X + Voyage.Velocity.X * .16f, Voyage.Position.Y + Voyage.Velocity.Y * .16f);
            // Keep the dock framing until the player moves, then ease into tracking.
            float follow = Mathf.SmoothStep(0, 1, Mathf.Clamp((DepartureTime - .8f) / 2, 0, 1));
            Camera = Camera.Lerp(target, 1 - Mathf.Exp(-dt * 5 * follow));
        }
        Impact = Mathf.MoveToward(Impact, 0, dt * 4);
        var shake = new Vector2(Mathf.Sin(Clock * 95), Mathf.Cos(Clock * 113)) * Impact * 7;
        dusk = Mathf.MoveToward(dusk, Voyage.Weather == SeaEvent.Ghosts ? 1 : Voyage.Weather == SeaEvent.Storm ? .65f : 0, dt * .55f);
        stage.Follow(Camera + shake);
        stage.Advance(Clock, dusk);
        SyncScenery(); SyncActors();
        effects.Destination = Destination;
        effects.Sync(Voyage, Clock, dt);
        DrawMs = DrawMs * .95 + System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds * .05;
    }
    void SyncScenery()
    {
        var size = GetViewport().GetVisibleRect().Size / Projection;
        var visible = Voyage.World.Places.Where(p => (OceanWorld.IsSolid(p) || p.Kind == PlaceKind.Whirlpool) &&
            Math.Abs(p.Position.X - Camera.X) < size.X * .5f + p.Radius + 400 &&
            Math.Abs(p.Position.Y - Camera.Y) < size.Y * .5f + p.Radius + 500).ToArray();
        var keep = visible.Select(p => p.Id).ToHashSet();
        foreach (var id in scenery.Keys.Where(id => !keep.Contains(id)).ToArray()) { scenery[id].QueueFree(); scenery.Remove(id); }
        // Build at most one incoming island per frame, ahead of the visible edge during sailing.
        var incoming = visible.Where(p => !scenery.ContainsKey(p.Id)).OrderBy(p => V2.DistanceSquared(p.Position, new(Camera.X, Camera.Y))).FirstOrDefault();
        if (incoming != null)
        {
            var root = EnvironmentArt3D.Build(incoming); AddChild(root);
            root.Position = NativeStage3D.Point(incoming.Position); scenery.Add(incoming.Id, root);
        }
        stage.SetWhirlpools(scenery.Values.OfType<Whirlpool3D>());
    }
    void SyncActors()
    {
        foreach (var prize in prizes.Keys.Where(p => !Voyage.Fleet.Contains(p)).ToArray())
        {
            prizes[prize].QueueFree();
            prizes.Remove(prize);
        }
        foreach (var prize in Voyage.Fleet)
        {
            if (!prizes.TryGetValue(prize, out var ship))
            {
                prizes[prize] = ship = ActorArt3D.Boat(BoatKind.Cutter, new int[6]);
                AddChild(ship);
                ship.Scale = Vector3.One * .8f;
                ship.GetNode<MeshInstance3D>("Sculpture/MainSail").SetInstanceShaderParameter("tint", 1);
            }
            ship.Position = NativeStage3D.Point(prize.Position);
            ship.Rotation = new(0, -MathF.Atan2(prize.Direction.X, -prize.Direction.Y), 0);
            ActorArt3D.Animate(ship, Clock, 1);
        }
        string signature = Voyage.Boat + ":" + string.Join(',', Voyage.Weapons);
        if (signature != boatSignature)
        {
            boat?.QueueFree(); boat = ActorArt3D.Boat(Voyage.Boat, Voyage.Weapons); AddChild(boat); boatSignature = signature;
        }
        boat!.Position = NativeStage3D.Point(Voyage.Position);
        boat.Rotation = new(0, -Voyage.Heading, 0);
        var target = Voyage.Enemies.Where(e => e.Health > 0 && V2.DistanceSquared(e.Position, Voyage.Position) < 570 * 570).OrderBy(e => V2.DistanceSquared(e.Position, Voyage.Position)).FirstOrDefault();
        var aim = target == null ? 0 : Voyage.Heading - MathF.Atan2(target.Position.X - Voyage.Position.X, Voyage.Position.Y - target.Position.Y);
        ActorArt3D.AnimateBoat(boat, Clock, Voyage.Velocity.Length() * .01f, aim);
        var live = Voyage.Enemies.Select(e => e.Id).ToHashSet();
        foreach (var id in creatures.Keys.Where(id => !live.Contains(id)).ToArray()) { creatures[id].QueueFree(); creatures.Remove(id); }
        foreach (var enemy in Voyage.Enemies)
        {
            if (!creatures.TryGetValue(enemy.Id, out var root))
            {
                root = ActorArt3D.Creature(enemy.Kind); AddChild(root); creatures.Add(enemy.Id, root);
                var mesh = root.GetChild<MeshInstance3D>(0);
                mesh.SetInstanceShaderParameter("creature_kind", enemy.Kind switch { EnemyKind.Crab or EnemyKind.Leviathan => 1, EnemyKind.Puffer => 2, EnemyKind.Serpent => 3, _ => 4 });
                mesh.SetInstanceShaderParameter("creature_scale", enemy.Kind == EnemyKind.Leviathan ? 2.65f : 1);
                mesh.SetInstanceShaderParameter("phase", enemy.Id * .73f);
                mesh.SetInstanceShaderParameter("movement_rate", enemy.SpeedMultiplier);
            }
            float swelling = enemy.Fuse > 0 ? 1 - enemy.Fuse / Enemy.PufferFuseDuration : 0;
            float scale = enemy.Role switch { Role.Admiral => 2, Role.Guard => 1.5f, Role.Armored => 1.23f, Role.Golden => 1.35f, _ => 1 };
            root.Scale = Vector3.One * scale * (1 + swelling * .55f);
            var skin = root.GetChild<MeshInstance3D>(0);
            skin.SetInstanceShaderParameter("flash", enemy.HitFlash / .12f);
            skin.SetInstanceShaderParameter("tint", enemy.Shell > 0 ? 3 : enemy.Role switch
                { Role.Golden => 1, Role.Phantom => 2, Role.Admiral or Role.Guard => 4, Role.Armored => 3, _ => 0 });
            root.GetChild<MeshInstance3D>(0).SetInstanceShaderParameter("swelling", swelling);
            float emergence = Mathf.Clamp(enemy.Time / Enemy.EmergenceDuration, 0, 1);
            root.Position = NativeStage3D.Point(enemy.Position, -(1 - emergence) * (enemy.Kind == EnemyKind.Leviathan ? 1.2f : .6f));
            var toward = enemy.Role == Role.Migrant ? enemy.Direction : Voyage.Position - enemy.Position;
            if (enemy.Role == Role.Golden) toward = -toward;
            root.Rotation = new(0, -MathF.Atan2(toward.X, -toward.Y), 0);
            ActorArt3D.Animate(root, Clock + enemy.Id * .73f, enemy.Dash > 0 ? 3 : 1);
        }
    }
}
