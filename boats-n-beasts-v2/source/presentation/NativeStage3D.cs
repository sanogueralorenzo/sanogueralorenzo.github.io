using Godot;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

// Central coordinate conversion; simulation retains its own units.
public partial class NativeStage3D : Node3D
{
    public const float Unit = .01f, Zoom = .70f, Foreshortening = .71f;
    public Camera3D Lens { get; private set; } = null!;
    DirectionalLight3D sun = null!;
    int whirlpoolCount = -1;
    readonly Vector4[] whirlpools = new Vector4[32];
    MeshInstance3D sea = null!;
    public static Vector3 Point(V2 p, float height = 0) => new(p.X * Unit, height, p.Y * Unit);
    public override void _Ready()
    {
        GetViewport().Msaa3D = Viewport.Msaa.Msaa2X;
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new("0b5668"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new("c1b3df"), AmbientLightEnergy = .6f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
            SsaoEnabled = true, SsaoRadius = .46f, SsaoIntensity = 2.4f, SsaoLightAffect = .78f,
            GlowEnabled = true, GlowIntensity = .74f, GlowStrength = .94f, GlowBloom = .05f,
            GlowHdrThreshold = 1.14f, GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            TonemapMode = Godot.Environment.ToneMapper.Linear
        };
        AddChild(new WorldEnvironment { Environment = environment });
        sun = new DirectionalLight3D
        {
            LightColor = new("fff0cc"), LightEnergy = 1.3f, ShadowEnabled = true,
            DirectionalShadowMaxDistance = 65, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            ShadowBlur = .54f, ShadowBias = .065f, ShadowNormalBias = .48f
        };
        AddChild(sun); sun.Position = new(-12, 13, 5); sun.LookAt(Vector3.Zero);
        Lens = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, KeepAspect = Camera3D.KeepAspectEnum.Height, Near = .1f, Far = 100, Current = true };
        AddChild(Lens);
        var lines = GD.Load<ShaderMaterial>("res://source/presentation/etching.tres");
        Lens.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One * 2 },
            MaterialOverride = lines, ExtraCullMargin = 100,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        sea = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(384, 384) }, MaterialOverride = DioramaSurface.Water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(sea); Follow(Vector2.Zero);
    }
    public void Overlook(Vector3 captain, Vector3 boat, bool spyglass, int stage)
    {
        Vector3 forward = (boat-captain) with { Y=0 };
        forward = forward.Normalized();
        Lens.Projection = Camera3D.ProjectionType.Perspective;
        float distance = captain.DistanceTo(boat);
        float halfHeight = 2.62f * (GetViewport().GetVisibleRect().Size.Y / 900);
        Lens.Fov = spyglass ? Mathf.RadToDeg(2*Mathf.Atan(halfHeight/distance)) : 43;
        Lens.Position = captain - forward*6.4f + Vector3.Up*7.4f + Vector3.Up.Cross(forward)*(stage==2 ? -2.4f : 2.2f);
        var target = boat + Vector3.Up*ActorArt3D.BoatHudHeight*.48f;
        if (stage==0) target += Vector3.Up.Cross(forward)*.58f;
        Lens.LookAt(spyglass ? target : Lens.Position + forward - Vector3.Up*.76f);
        sea.Position = boat;
    }
    public void Follow(Vector2 center, float sizeOverride = 0, float pitch = 0)
    {
        Lens.Projection = Camera3D.ProjectionType.Orthogonal;
        var target = new Vector3(center.X * Unit, 0, center.Y * Unit);
        Lens.Size = sizeOverride > 0 ? sizeOverride : GetViewport().GetVisibleRect().Size.Y / (Zoom / Unit);
        float distance = Mathf.Max(44,Lens.Size*.62f);
        Lens.Far = Mathf.Max(100,distance+Lens.Size*.52f);
        float elevation = Mathf.Lerp(Mathf.Asin(Foreshortening),1.566f,pitch);
        Lens.Position = target + new Vector3(0,Mathf.Sin(elevation),Mathf.Cos(elevation))*distance;
        Lens.LookAt(target); sea.Position = target;
    }
    public void SetWhirlpools(System.Collections.Generic.IEnumerable<Whirlpool3D> surfaces)
    {
        int count = 0;
        bool changed = false;
        foreach (var vortex in surfaces)
        {
            if (count == whirlpools.Length) break; // The streamed world holds at most 25 chunks.
            var p = vortex.GlobalPosition;
            var slot = new Vector4(p.X, p.Z, vortex.Radius * Whirlpool3D.WaterCutout, 0);
            changed |= whirlpools[count] != slot;
            whirlpools[count++] = slot;
        }
        if (!changed && count == whirlpoolCount) return;
        whirlpoolCount = count;
        using Variant packed = whirlpools;
        DioramaSurface.Water.SetShaderParameter("whirlpools", packed);
        DioramaSurface.Water.SetShaderParameter("whirlpool_count", count);
    }
    public void Advance(float clock, float night = 0, float squall = 0)
    {
        sun.LightColor = new Color("fff0cc").Lerp(new("b8d7ff"), night).Lerp(new("ffc4e9"), squall);
        sun.LightEnergy = 1.32f - .39f * night;
        DioramaSurface.Advance(clock, night, squall);
        Whirlpool3D.Advance(clock,night,squall);
    }
    public Vector2 Screen(V2 p, float height = 0) => Lens.UnprojectPosition(Point(p, height));
    public V2 WorldPoint(Vector2 screen)
    {
        var origin = Lens.ProjectRayOrigin(screen); var direction = Lens.ProjectRayNormal(screen);
        var hit = origin - direction * (origin.Y / direction.Y);
        return new(hit.X / Unit, hit.Z / Unit);
    }
}
