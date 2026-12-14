using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake
{
    void SingingShore(Sailing boat)
    {
        var song=boat.Song;
        float fade=song.Awake?Math.Max(0,1-(boat.Time-song.WokeAt)*.62f):1;
        if (fade<=0) return;
        foreach(var island in boat.World.Islands.Values)
        {
            if (!island.Sings || V2.Distance(boat.Position,island.Position)>island.Radius+1860) continue;
            bool active=song.Island==island.Id;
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
                bool lit=active && (song.Awake || Mathf.PosMod(a-song.Start,Mathf.Tau)<=song.Span);
                float light=fade*(.74f+.21f*MathF.Cos(phase));
                water.SurfaceSetColor(lit?new(1.9f,.85f,.09f,light):new(.18f,1.36f,1.69f,light*.62f));
                water.SurfaceAddVertex(NativeStage3D.Point(p,.064f));
                water.SurfaceSetColor(new(.27f,.22f,1.6f,0));
                water.SurfaceAddVertex(NativeStage3D.Point(p+dir*(lit?120:80),.064f));
            }
            water.SurfaceEnd();
            water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
            for(int i=0;i<48;i++)
            {
                float a=i*Mathf.Tau/48;
                float beat=clock*(1.6f+i%4*.44f)+i*8;
                float pulse=.5f+.5f*MathF.Cos(beat);
                bool lit=active && (song.Awake || Mathf.PosMod(a-song.Start,Mathf.Tau)<=song.Span);
                var dir=new V2(MathF.Cos(a),MathF.Sin(a));
                var pos=island.Position+shore[i*shore.Length/48]+dir*(75+37*MathF.Sin(beat*.5f));
                float rise=.12f+pulse*(lit?1.05f:.53f)+(1-fade)*3;
                float size=(i%4==0?25:11)*(.56f+.56f*pulse)*fade;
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
