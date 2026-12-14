using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake
{
    Isle response;
    float responseAt;
    public void Resonate(Isle isle,Sailing boat)
    {
        response=isle;
        responseAt=boat.Time;
    }
    void Answer(Sailing boat)
    {
        float age=boat.Time-responseAt;
        const int count=32;
        const float delay=.014f,travel=1.1f;
        if (response==Isle.None || age<=0 || age>=travel+(count-1)*delay) return;
        var source=SeaChart.Location(response)-boat.World.Origin;
        var color=IsleLight.ColorOf(response);
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
        for(int i=0;i<count;i++)
        {
            float t=(age-i*delay)/travel;
            if (t<=0 || t>=1) continue;
            float a=t*6+i*Mathf.Tau/count;
            float arc=MathF.Sin(t*Mathf.Pi);
            var pos=V2.Lerp(source,boat.Position,Mathf.SmoothStep(0,1,t))
                +new V2(MathF.Cos(a),MathF.Sin(a))*(72+arc*102);
            Star(pos,4.7f-4.3f*t+2*arc,arc*(i%5==0?24:12),new Color(color,Math.Min(1,arc*4)));
        }
        water.SurfaceEnd();
    }

    void SingingShore(Sailing boat,V2 ray)
    {
        var song=boat.Song;
        float age=boat.Time-song.WokeAt;
        foreach(var island in boat.World.Islands.Values)
        {
            if (!island.Sings) continue;
            bool active=song.Island==island.Id;
            bool reveal=active && song.Resolved;
            if (!reveal && V2.Distance(boat.Position,island.Position)>island.Radius+1860) continue;
            float fade=reveal?Math.Max(0,1-age*.62f):1;
            if (fade<=0) continue;
            bool Lit(float angle)=>active && (song.Resolved || Mathf.PosMod(angle-song.Start,Mathf.Tau)<=song.Span);
            float clock=boat.Time;
            var shore=island.Shape!.Shore;
            water.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip,spray);
            for(int i=0;i<=shore.Length;i++)
            {
                float a=Mathf.Tau*i/shore.Length;
                float phase=a*11-clock*3;
                var dir=new V2(MathF.Cos(a),MathF.Sin(a));
                float edge=48+MathF.Sin(phase)*8;
                var p=island.Position+shore[i%shore.Length]+dir*edge;
                bool lit=Lit(a);
                float light=fade*(.74f+.21f*MathF.Cos(phase));
                water.SurfaceSetColor(lit?new(1.9f,.67f,.04f,light):new(.18f,1.36f,1.69f,light*.62f));
                water.SurfaceAddVertex(NativeStage3D.Point(p,.064f));
                water.SurfaceSetColor(new(.27f,.22f,1.6f,0));
                water.SurfaceAddVertex(NativeStage3D.Point(p+dir*(lit?120:80),.064f));
            }
            water.SurfaceEnd();
            water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
            if (reveal)
            {
                for(int i=0;i<18;i++)
                {
                    float t=age*1.6f-i*.027f;
                    if (t<0 || t>1) continue;
                    float arc=MathF.Sin(t*Mathf.Pi);
                    var pos=V2.Lerp(island.Position,ray,t);
                    float height=1+3.7f*arc;
                    Star(pos,height,(i==0?37:13-i*.5f)*(.4f+arc),new(2,1.45f,.39f,(1-i*.045f)*Math.Min(1,arc*5)));
                }
            }
            for(int i=0;i<48;i++)
            {
                float a=i*Mathf.Tau/48;
                float beat=clock*(1.6f+i%4*.44f)+i*8;
                float pulse=.5f+.5f*MathF.Cos(beat);
                bool lit=Lit(a);
                var dir=new V2(MathF.Cos(a),MathF.Sin(a));
                var pos=island.Position+shore[i*shore.Length/48]+dir*(75+37*MathF.Sin(beat*.5f));
                float rise=.12f+pulse*(lit?1.05f:.53f);
                if (reveal)
                {
                    float flight=Mathf.SmoothStep(0,1,(1-fade)*1.7f-i%5*.09f);
                    pos=V2.Lerp(pos,ray+dir*(52+60*pulse),flight);
                    rise+=MathF.Sin(flight*Mathf.Pi)*(1.4f+pulse)+flight;
                }
                float size=(i%4==0?25:11)*(.56f+.56f*pulse)*MathF.Sqrt(fade);
                Star(pos,rise,size,lit?new(2,1.32f,.34f,fade):new(.53f,1.76f,2,fade));
            }
            water.SurfaceEnd();
        }
    }

    void Star(V2 pos,float height,float size,Color tint)
    {
        water.SurfaceSetColor(tint);
        for(int j=0;j<4;j++)
        {
            float a=j*Mathf.Pi*.5f;
            var axis=new V2(MathF.Cos(a),MathF.Sin(a));
            var normal=new V2(-axis.Y,axis.X)*size*.23f;
            water.SurfaceAddVertex(NativeStage3D.Point(pos+axis*size*(j%2==0?.9f:1.65f),height));
            water.SurfaceAddVertex(NativeStage3D.Point(pos+normal,height));
            water.SurfaceAddVertex(NativeStage3D.Point(pos-normal,height));
        }
    }
}
