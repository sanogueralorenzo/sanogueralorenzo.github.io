using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake : MeshInstance3D
{
    readonly record struct Foam(V2 At,V2 Forward,float Birth,float Power,float Bank,float Surge,float Gold)
    {
        public V2 Side=>new(-Forward.Y,Forward.X);
        public V2 Edge(int side,float age)
        {
            float curl=Mathf.Sin(Birth*27+side*1.8f+age*6);
            float spread=Power*87+Surge*66+18;
            float width=39+age*(spread*(1-Bank*side*.64f)+curl*9);
            return At+Side*(width*side);
        }
    }
    readonly List<Foam> trail=new(80);
    readonly ImmediateMesh water=new();
    static readonly Color White=new("fff9e9"), Aqua=new("5ef9ed"), Sun=new("ffac32"), Gleam=new("ffeb8b");
    V2 splash;
    float struck=-1;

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
        struck=-1;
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
    void Drop(V2 center,float size,Color tint,float height)
    {
        var u=V2.UnitX*size;
        var v=V2.UnitY*size;
        Quad(center-u,center-v,center+u,center+v,tint,height);
    }
    public void Advance(Sailing boat)
    {
        water.ClearSurfaces();
        while (trail.Count>0 && boat.Time-trail[0].Birth>1.4f) trail.RemoveAt(0);
        if ((boat.Events&Maneuver.Impact)!=0)
        {
            splash=boat.Position+boat.Heading*58;
            struck=boat.Time;
        }
        if (boat.Speed>30 && (trail.Count==0 || boat.Time-trail[^1].Birth>=.016f))
            trail.Add(new(boat.Position-boat.Forward*44,boat.Forward,boat.Time,boat.Power,boat.Bank,boat.Boost,boat.Surf));
        if (trail.Count==0 && boat.Time-struck>.45f) return;
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for(int i=0;i<trail.Count;i++)
        {
            var point=trail[i];
            float age=boat.Time-point.Birth;
            float fade=MathF.Pow(1-age/1.41f,1.55f)*Math.Min(1,point.Power*2);
            float noise=Mathf.Sin(point.Birth*87+Mathf.Cos(point.Birth*19)*15);
            var tint=Aqua.Lerp(Sun,point.Gold);
            float streak=Mathf.Sin(point.Birth*57+noise*18);
            var middle=point.At+point.Side*(noise*31);
            var along=point.Forward*(6+3*streak);
            var across=point.Side*(3+streak);
            Quad(middle-along,middle+across,middle+along,middle-across,new Color(tint,fade*(.32f+.24f*streak)),.034f);
            if (i==0) continue;
            var prev=trail[i-1];
            if (point.Birth-prev.Birth>.06f || V2.Dot(point.Forward,prev.Forward)<.86f) continue;
            for(int side=-1;side<=1;side+=2)
            {
                var a=prev.Edge(side,boat.Time-prev.Birth);
                var b=point.Edge(side,age);
                float length=V2.Dot(b-a,point.Forward);
                if (length<=.25f || length>52)
                {
                    Drop(b+point.Side*noise*12,4+streak,new Color(White,.6f*fade),.05f);
                    continue;
                }
                float crest=.7f+.3f*Mathf.Sin(point.Birth*33+age*6+side*2);
                float width=(13+point.Gold*10+point.Surge*14-point.Bank*side*9)*crest;
                var edge=point.Side*side;
                var last=prev.Side*side;
                Quad(a,b,b-edge*width,a-last*width,new Color(tint,(.53f+.34f*point.Gold)*fade));
                width=crest*(4+point.Power*4+noise*2);
                Quad(a,b,b-edge*width,a-last*width,new Color(White.Lerp(Gleam,point.Gold),fade*crest));
                Drop(b+edge*(noise*(6+age*21)),3+noise*1.7f,new Color(White,fade),.038f);
            }
        }
        if (boat.Speed>30) Bow(boat);
        float t=(boat.Time-struck)/.45f;
        if (t<1)
            for (int i=0;i<36;i++)
            {
                var offset=new V2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f))*((24+i*3)*t);
                Drop(splash+offset,7-t*5,new Color(White,1-t*t),t*(1-t)*(1.6f+i%7*.32f)+.03f);
            }
        water.SurfaceEnd();
    }
    void Bow(Sailing boat)
    {
        var front=boat.Heading;
        var across=new V2(-front.Y,front.X);
        for (int sign=-1;sign<=1;sign+=2)
        {
            float drive=Math.Max(0,-sign*boat.Bank)+boat.Boost+.38f*boat.Surf;
            var side=across*sign;
            var tip=boat.Position+front*70+side*17;
            var shoulder=boat.Position+front*19+side*47;
            var stern=boat.Position-front*59+side*(52+drive*17);
            var color=new Color(White,boat.Power*.86f);
            Quad(tip,shoulder,shoulder-side*9,tip-side*3,color,.055f);
            Quad(shoulder,stern,stern-side*3,shoulder-side*9,new Color(Aqua,boat.Power*.57f),.04f);
            for(int i=0;i<30;i++)
            {
                float t=(boat.Time*(2.6f+i%5*.16f)+i*.618f+sign*.27f+1)%1;
                float h=t*(1-t)*(.58f+drive*1.14f)*boat.Power;
                float width=26+t*(37+drive*48+i%8*3);
                var pos=boat.Position+front*(63-t*(104+i%6*13))+side*width;
                Drop(pos,(3+i%5+drive*2)*boat.Power,new Color(White,(1-t*t)*boat.Power),h+.04f);
            }
        }
    }
}
