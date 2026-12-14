using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

static class IsleLight
{
    public static Color ColorOf(Isle isle)=>isle switch
    {
        Isle.Moonwell=>new("84f6ed"),Isle.Glass=>new("f4adff"),_=>new("ffcc69")
    };
    public static MeshInstance3D Build(Isle isle)
    {
        var art=new ActorGeometry();
        Color glow=new(ColorOf(isle),.25f);
        Color brass=new("b36f46");
        art.Ring(Vector3.Zero,.63f,.038f,brass);
        art.Ring(new(0,.045f,0),.59f,.019f,glow);
        if (isle==Isle.Moonwell)
        {
            var points=new Vector3[18];
            var widths=new float[18];
            for(int i=0;i<points.Length;i++)
            {
                float t=i/17f;
                float a=Mathf.Pi*(.18f+1.64f*t);
                points[i]=new Vector3(MathF.Cos(a),MathF.Sin(a),0)*.55f+Vector3.Up*.65f;
                widths[i]=.01f+.16f*MathF.Sin(Mathf.Pi*t);
            }
            art.Tube(points,widths,glow);
            art.Crystal(new(.18f,.68f,0),new(.09f,.19f,.1f),glow);
        }
        else
        {
            int count=isle==Isle.Glass?3:5;
            for(int i=0;i<count;i++)
            {
                float t=i/(count-1f)*2-1;
                float h=isle==Isle.Glass?.8f-.45f*MathF.Abs(t):i%2==0?.49f:.25f;
                art.Crystal(new(t*.66f,.55f,0),new(.15f,h,.15f),glow);
            }
        }
        return new MeshInstance3D {Mesh=art.Mesh(DioramaSurface.Material),Position=Vector3.Up*4.05f,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};
    }
}
