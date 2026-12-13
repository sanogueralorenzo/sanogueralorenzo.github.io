using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake : MeshInstance3D
{
    readonly record struct Foam(V2 Position,V2 Side,float Birth,float Power,float Spray);
    readonly List<Foam> trail=new();
    readonly ImmediateMesh water=new();
    static readonly Color White=new("fff9dd"), Aqua=new("70f5ec");

    public override void _Ready()
    {
        Mesh=water;
        CastShadow=ShadowCastingSetting.Off;
        MaterialOverride=new StandardMaterial3D {
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo=true
        };
    }
    public void Reset()
    {
        trail.Clear();
        water.ClearSurfaces();
    }
    void Quad(V2 a,V2 b,V2 c,V2 d,Color color,float height=.025f)
    {
        water.SurfaceSetColor(color);
        water.SurfaceAddVertex(NativeStage3D.Point(a,height));
        water.SurfaceAddVertex(NativeStage3D.Point(b,height));
        water.SurfaceAddVertex(NativeStage3D.Point(c,height));
        water.SurfaceAddVertex(NativeStage3D.Point(a,height));
        water.SurfaceAddVertex(NativeStage3D.Point(c,height));
        water.SurfaceAddVertex(NativeStage3D.Point(d,height));
    }
    public void Advance(Sailing boat)
    {
        water.ClearSurfaces();
        trail.RemoveAll(f=>boat.Time-f.Birth>1.35f);
        float drive=Math.Abs(boat.Bank)*.65f+boat.Boost+boat.Impact;
        if (boat.Speed>30 && (trail.Count==0 || boat.Time-trail[^1].Birth>=.014f))
        {
            var forward=boat.Forward;
            trail.Add(new(boat.Position-forward*57,new(-forward.Y,forward.X),boat.Time,boat.Power,drive));
        }
        if (trail.Count==0) return;
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        V2 left=default,right=default;
        for(int i=0;i<trail.Count;i++)
        {
            var point=trail[i];
            float age=boat.Time-point.Birth;
            float fade=MathF.Pow(1-age/1.36f,1.65f)*Math.Min(1,point.Power*2);
            float ripple=Mathf.Sin(point.Birth*46+age*11);
            var spread=point.Side*(22+age*(79+point.Power*46+point.Spray*77)+ripple*4);
            var a=point.Position+spread;
            var b=point.Position-spread;
            if(i>0 && point.Birth-trail[i-1].Birth<.06f && V2.Dot(point.Side,trail[i-1].Side)>.75f)
            {
                Quad(left,a,b,right,new Color(Aqua,.17f*fade));
                var foam=point.Side*(13+point.Spray*9);
                Quad(left,a,a-foam,left-foam,new Color(Aqua,.44f*fade));
                Quad(right,b,b+foam,right+foam,new Color(Aqua,.44f*fade));
                var crest=point.Side*(4+ripple*2);
                Quad(left,a,a-crest,left-crest,new Color(White,.92f*fade));
                Quad(right,b,b+crest,right+crest,new Color(White,.92f*fade));
            }
            float sparkle=Mathf.Sin(point.Birth*123);
            var center=(i%2==0?a:b)+spread*(sparkle*.19f);
            var u=V2.UnitX*(4+sparkle*2);
            var v=V2.UnitY*4;
            Quad(center-u,center-v,center+u,center+v,new Color(White,fade));
            left=a;right=b;
        }
        var side=new V2(-boat.Heading.Y,boat.Heading.X);
        for(int i=0;i<42;i++)
        {
            float t=(boat.Time*2.8f+i*.618f)%1;
            float h=t*(1-t)*(.39f+drive*.96f);
            float width=22+t*(28+drive*52+i%8*2);
            var pos=boat.Position+boat.Heading*(37-t*112)+side*(i%2==0?width:-width);
            float r=(3+i%4+drive)*boat.Power;
            var u=V2.UnitX*r;
            var v=V2.UnitY*r;
            Quad(pos-u,pos-v,pos+u,pos+v,new Color(White,(1-t)*boat.Power),h);
        }
        water.SurfaceEnd();
    }
}
