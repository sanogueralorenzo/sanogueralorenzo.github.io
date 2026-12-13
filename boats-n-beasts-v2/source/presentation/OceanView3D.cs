using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

// Read-only voyage presentation; owns bounded native scene resources.
public partial class OceanView3D : Node3D
{
    public Voyage Voyage = null!;
    public Captain Log = null!;
    public bool Menu;
    public Vector2 Camera;
    public float Clock;
    public float Impact { get; private set; }
    public bool Drawing;
    public Vector2 Projection => new(NativeStage3D.Zoom, NativeStage3D.Zoom * NativeStage3D.Foreshortening);
    readonly Dictionary<string, Node3D> scenery = new();
    readonly Dictionary<Place, Node3D> shrines = new();
    readonly Dictionary<int, Node3D> creatures = new();
    NativeStage3D stage = null!;
    Effects3D effects = null!;
    float dusk, sinking;
    Node3D? boat;
    BoatKind kind;
    public override void _Ready()
    {
        stage = new(); AddChild(stage);
        effects = new(); AddChild(effects);
        Reset();
    }
    public Vector2 Screen(V2 p) => stage.Screen(p);
    public V2 WorldPoint(Vector2 screen) => stage.WorldPoint(screen);
    public void Reset()
    {
        shrines.Clear();
        foreach (var root in scenery.Values) root.QueueFree(); scenery.Clear();
        foreach (var root in creatures.Values) root.QueueFree(); creatures.Clear();
        Impact = dusk = sinking = 0;
        boat?.QueueFree();
        boat = null;
        effects.Reset();
        Clock = 0;
        Camera = Menu ? HomeCamera() : NativeStage3D.Plan(Voyage.Position);
        stage.Follow(Camera);
    }
    Vector2 HomeCamera() => new(12, -172);
    public void Effect(GameEvent ev)
    {
        if (ev.Kind == "hurt") Impact = 1;
        effects.Effect(ev);
    }
    public void Advance(float dt)
    {
        Clock += dt;
        if (Voyage.Hull == 0) sinking = Mathf.MoveToward(sinking, 1, dt * 1.4f);
        if (Menu) Camera = HomeCamera();
        else if (!Drawing)
        {
            var target = NativeStage3D.Plan(Voyage.Position + Voyage.Velocity * .13f);
            if (Voyage.Boss is { } boss) target += NativeStage3D.Plan((boss.Position - Voyage.Position) * .16f);
            if (Voyage.Tutorial) target += new Vector2(94, -105);
            Camera = Camera.Lerp(target, 1 - Mathf.Exp(-dt * 6));
        }
        Impact = Mathf.MoveToward(Impact, 0, dt * 3.7f);
        var shake = new Vector2(Mathf.Sin(Clock * 95), Mathf.Cos(Clock * 113)) * Impact * 6;
        dusk = Mathf.MoveToward(dusk, Voyage.Tide switch { 2 => .74f, 3 => 1, _ => 0 }, dt);
        stage.Follow(Camera + shake, Menu ? 9.7f : 0);
        stage.Advance(Clock, Menu ? .49f : dusk, Mathf.SmoothStep(.75f, 1, dusk));
        SyncScenery();
        SyncActors();
        effects.Sync(Voyage, Clock, dt, Menu);
    }
    void SyncScenery()
    {
        var size = GetViewport().GetVisibleRect().Size / Projection;
        var visible = Voyage.World.Places.Where(p => (!Menu || p.Kind == PlaceKind.Harbor) && (OceanWorld.IsSolid(p) || p.Kind == PlaceKind.Whirlpool) &&
            Math.Abs(p.Position.X - Camera.X) < size.X * .5f + p.Radius + 400 &&
            Math.Abs(p.Position.Y - Camera.Y) < size.Y * .5f + p.Radius + 500).ToArray();
        foreach (var shrine in shrines.Keys.Where(p => !visible.Contains(p)).ToArray()) shrines.Remove(shrine);
        foreach (var (p, lights) in shrines) lights.Visible = !Voyage.Unlit(p);
        var keep = visible.Select(p => p.Id).ToHashSet();
        foreach (var id in scenery.Keys.Where(id => !keep.Contains(id)).ToArray()) { scenery[id].QueueFree(); scenery.Remove(id); }
        // Build at most one incoming island per frame, ahead of the visible edge during sailing.
        var incoming = visible.Where(p => !scenery.ContainsKey(p.Id)).OrderBy(p => V2.DistanceSquared(p.Position, new(Camera.X, Camera.Y))).FirstOrDefault();
        if (incoming != null)
        {
            var root = EnvironmentArt3D.Build(incoming); AddChild(root);
            root.Position = NativeStage3D.Point(Menu && incoming.Kind == PlaceKind.Harbor ? new V2(132, -548) : incoming.Position);
            if (Menu) root.Scale = Vector3.One * .548f;
            scenery.Add(incoming.Id, root);
            if (incoming.Shrine)
            {
                var lights = root.GetNode<Node3D>("Flame");
                lights.Visible = !Voyage.Unlit(incoming);
                shrines.Add(incoming, lights);
            }
        }
        stage.SetWhirlpools(scenery.Values.OfType<Whirlpool3D>());
    }
    void SyncActors()
    {
        if (boat == null || kind != Voyage.Boat)
        {
            kind = Voyage.Boat;
            boat?.QueueFree();
            boat = ActorArt3D.Boat(kind);
            AddChild(boat);
        }
        var pos = Menu ? Effects3D.Demo(Clock) : Voyage.Position;
        boat.Scale = Vector3.One * (Menu ? 1.28f : 1);
        boat.Position = NativeStage3D.Point(pos, -1.58f * sinking * sinking);
        boat.Rotation = new(0, Menu ? Clock * .42f - Mathf.Pi : -Voyage.Heading, sinking * .93f);
        boat.GetNode<MeshInstance3D>("Sculpture/MainSail").SetInstanceShaderParameter("tint", Voyage.Gold > 0 ? 1 : Log.Crowned(kind) ? 5 : 0);
        ActorArt3D.Animate(boat, Clock, Voyage.Velocity.Length() * .01f);
        foreach (var id in creatures.Keys.Where(id => !Voyage.Enemies.Any(e => e.Id == id)).ToArray())
        {
            creatures[id].QueueFree();
            creatures.Remove(id);
        }
        foreach (var enemy in Voyage.Enemies)
        {
            bool boss = enemy == Voyage.Boss;
            if (!creatures.TryGetValue(enemy.Id, out var root))
            {
                root = ActorArt3D.Creature(enemy.Kind);
                AddChild(root);
                creatures.Add(enemy.Id, root);
                var mesh = root.GetChild<MeshInstance3D>(0);
                mesh.SetInstanceShaderParameter("creature_kind", enemy.Kind switch { EnemyKind.Crab or EnemyKind.Leviathan => 1, EnemyKind.Puffer => 2, EnemyKind.Serpent => 3, _ => 4 });
                mesh.SetInstanceShaderParameter("creature_scale", enemy.Kind == EnemyKind.Leviathan ? 2.65f : 1);
                mesh.SetInstanceShaderParameter("phase", enemy.Id * .73f);
                mesh.SetInstanceShaderParameter("tint", Voyage.Tide == 2 ? 2 : boss && Voyage.Tide == 1 ? 4 : 0);
            }
            var skin = root.GetChild<MeshInstance3D>(0);
            float size = Menu ? 1.53f : boss ? (Voyage.Tide == 3 ? 1.35f : 2.3f) : 1.17f;
            float warn = enemy.Warning > 0 || Voyage.Dangers.Any(d => d.Cause == "Puffer" && V2.Distance(d.Position, enemy.Position) < 96) ? 1 : 0;
            skin.SetInstanceShaderParameter("swelling", warn * (.65f + .3f * Mathf.Sin(Clock * 18)));
            root.Scale = Vector3.One * size * (1 + warn * .16f);
            float rise = Menu || enemy.Id == 1 ? 1 : Mathf.SmoothStep(0, .54f, enemy.Age);
            root.Position = NativeStage3D.Point(enemy.Position, -(1 - rise) * size * .8f);
            var toward = Menu ? new V2(.3f * Mathf.Sin(Clock), 1) : enemy.Charge > 0 || enemy.Warning > 0 ? enemy.Aim : Voyage.Position - enemy.Position;
            root.Rotation = new(0, -MathF.Atan2(toward.X, -toward.Y), 0);
            ActorArt3D.Animate(root, Clock + enemy.Id * .73f, enemy.Charge > 0 ? 3 : 1);
        }
    }
}
