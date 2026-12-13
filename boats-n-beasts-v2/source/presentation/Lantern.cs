using Godot;
namespace BoatsNBeasts;

internal static class Lantern
{
    static ShaderMaterial? aura;
    static ArrayMesh? beam;
    static readonly QuadMesh Halo = new() { Size = new(2.25f,2.25f) };
    public static void Advance(float clock, float night)
    {
        aura?.SetShaderParameter(DioramaSurface.Clock,clock);
        aura?.SetShaderParameter(DioramaSurface.Night,night);
    }
    static ArrayMesh Shaft()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Edge(float t, float sign)
        {
            tool.SetUV(new(t,.5f+.5f*sign));
            tool.AddVertex(new(t*8,-t*2.45f,sign*(.07f+t*1.33f)));
        }
        Edge(0,-1); Edge(1,-1); Edge(1,1);
        Edge(0,-1); Edge(1,1); Edge(0,1);
        return tool.Commit();
    }
    public static void Mount(Node3D owner, Vector3 at, float scale, bool sweep, Color? light = null)
    {
        aura ??= GD.Load<ShaderMaterial>("res://source/presentation/lantern.tres");
        void Add(Mesh mesh, bool ray)
        {
            var sprite = new MeshInstance3D { Mesh=mesh, Position=at, Scale=Vector3.One*scale,
                MaterialOverride=aura, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = ray ? 10 : 2 };
            sprite.SetInstanceShaderParameter("phase", at.X*6);
            sprite.SetInstanceShaderParameter("sweep",ray);
            if (light is { } tint) sprite.SetInstanceShaderParameter("tint",new Vector3(tint.R,tint.G,tint.B));
            owner.AddChild(sprite);
        }
        Add(Halo,false);
        if (sweep) Add(beam ??= Shaft(),true);
        owner.AddChild(new OmniLight3D { Position=at, LightColor=light ?? new Color("ff973f"), LightEnergy=.68f,
            OmniRange=scale*2.75f, OmniAttenuation=1.36f, LightSpecular=0 });
    }
}
