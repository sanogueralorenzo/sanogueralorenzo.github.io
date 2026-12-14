using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

partial class SeaBirds : Node3D
{
    readonly MeshInstance3D[] gulls=[SalvageArt.Gull(),SalvageArt.Gull(),SalvageArt.Gull()];
    readonly float radius,phase,rate;

    public SeaBirds(Place island)
    {
        radius=island.Radius+128;
        phase=island.Style*2.4f%Mathf.Tau;
        rate=(152+island.Style%39)/radius;
        foreach (var bird in gulls)
        {
            AddChild(bird);
            bird.Scale=new(.66f,.52f,.56f);
            bird.SetInstanceShaderParameter("subject",1f);
            for(int i=0;i<2;i++)
            {
                var wing=bird.GetChild<MeshInstance3D>(i);
                wing.Scale=new(1.21f,1,1);
                wing.SetInstanceShaderParameter("subject",1f);
            }
        }
    }

    public void Advance(float clock)
    {
        for(int i=0;i<gulls.Length;i++)
        {
            var bird=gulls[i];
            float beat=clock*2.1f+phase+i*2.4f;
            float a=phase+clock*rate-i*.31f+.05f*Mathf.Sin(beat*.35f);
            float distance=radius+(i==1?64:i==2?-43:0)+22*Mathf.Sin(beat*.45f);
            float flutter=Mathf.Sin(clock*15+phase+i*2)*Mathf.SmoothStep(.2f,.91f,Mathf.Sin(beat*.84f));
            float height=2.1f+i*.31f+.28f*Mathf.Sin(beat*.73f)+.04f*flutter;
            bird.Position=new(Mathf.Cos(a)*distance*.01f,height,Mathf.Sin(a)*distance*.01f);
            bird.Rotation=new(.07f*Mathf.Cos(beat*.73f),Mathf.Pi-a+.12f*Mathf.Cos(beat*.45f),-.31f+.12f*Mathf.Sin(beat));
            for(int wing=0;wing<2;wing++)
            {
                float sign=wing*2-1;
                bird.GetChild<Node3D>(wing).Rotation=new(0,-sign*.14f,sign*(.12f+flutter*.74f));
            }
        }
    }
}
