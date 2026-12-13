using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class SeaBirds : Node3D
{
    readonly MeshInstance3D[] gulls=[SalvageArt.Gull(),SalvageArt.Gull(),SalvageArt.Gull()];
    readonly V2 outward;
    float flight=-1;

    public SeaBirds(Place island)
    {
        float angle=(island.Style%4-2f)*Mathf.Pi*.5f;
        outward=new V2(Mathf.Cos(angle),Mathf.Sin(angle));
        Position=NativeStage3D.Point(island.Shape!.Point(angle)*1.04f+outward*116);
        foreach (var gull in gulls)
        {
            AddChild(gull);
            gull.Scale=Vector3.One*.63f;
        }
    }

    public void Advance(float dt,float clock,Sailing boat)
    {
        var local=NativeStage3D.Point(boat.Position)-GlobalPosition;
        float distance=local.LengthSquared();
        if (dt==0 || flight>=5 && distance>22*22) flight=-1;
        if (flight<0 && boat.Speed>130 && distance<3.6f*3.6f) flight=0;
        if (flight>=0) flight+=dt;
        Visible=flight>=0 ? flight<5 : distance<20*20;
        if (!Visible) return;
        var side=new V2(-outward.Y,outward.X);
        for(int i=0;i<gulls.Length;i++)
        {
            var bird=gulls[i];
            float t=Math.Max(0,flight-i*.076f);
            float lift=Mathf.SmoothStep(0,.4f,t);
            float flap=Mathf.Sin(21*t+i)*Mathf.Lerp(.76f,.14f,Mathf.SmoothStep(.7f,1.5f,t));
            float phase=clock*2.3f+i*3.1f;
            float climb=2.4f*(1-Mathf.Exp(-t*1.5f));
            bird.Scale=Vector3.One*(.63f-.62f*Mathf.SmoothStep(3.4f,4.8f,t));
            float height=climb+flap*.052f*lift+.025f*Mathf.Sin(phase)-.022f;
            var course=V2.Normalize(outward+side*((i-1)*.64f+.17f*Mathf.Sin(t*2)));
            var start=side*((i-1)*71)+outward*(i==1 ? 23:-12);
            var position=start+course*(t*(395+i*31)*Mathf.SmoothStep(0,.65f,t));
            bird.Position=NativeStage3D.Point(position,height);
            bird.Rotation=new(.32f*lift*Mathf.Exp(-t),-MathF.Atan2(course.X,-course.Y)+.16f*Mathf.Sin(phase*.65f),.11f*lift*Mathf.Sin(phase));
            for(int wing=0;wing<2;wing++)
            {
                float sign=wing*2-1;
                bird.GetChild<Node3D>(wing).Rotation=new(0,-sign*1.44f*(1-lift),sign*Mathf.Lerp(-.25f,flap,lift));
            }
        }
    }
}
