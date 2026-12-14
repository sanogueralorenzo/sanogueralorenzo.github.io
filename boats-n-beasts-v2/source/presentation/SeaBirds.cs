using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class SeaBirds : Node3D
{
    readonly record struct Gull(MeshInstance3D Model,float Delay,float Offset,float Height,float Beat,float Tempo);
    readonly Gull[] gulls;
    readonly float major,minor,phase,rate;

    public static Dictionary<string,uint> Layout(Place[] islands,uint seed)
    {
        var rng=new SeedRandom(seed);
        int limit=2+rng.Index(2);
        var sites=new List<V2>();
        var flights=new Dictionary<string,uint>();
        var candidates=islands.Where(p=>p.Kind==PlaceKind.Island)
            .Select(p=>(Island:p,Seed:SeedRandom.Hash(seed,(int)p.Position.X,(int)p.Position.Y,p.Style)))
            .OrderBy(pair=>pair.Seed);
        foreach (var (island,key) in candidates)
        {
            var at=island.Position;
            if (sites.Any(site=>V2.DistanceSquared(at,Archipelago.NearestCopy(site,at))<2600*2600)) continue;
            sites.Add(at);
            flights.Add(island.Id,key);
            if (sites.Count==limit) break;
        }
        return flights;
    }

    public SeaBirds(Place island,uint seed)
    {
        var rng=new SeedRandom(seed);
        minor=island.Radius+rng.Range(79,133);
        major=minor+rng.Range(18,108);
        Rotation=new(0,rng.Range(0,Mathf.Tau),0);
        phase=rng.Range(0,Mathf.Tau);
        float radius=(major+minor)*.5f;
        rate=(rng.Index(2)==0?-1:1)*rng.Range(132,210)/radius;
        gulls=new Gull[1+rng.Index(3)];
        float delay=0;
        for (int i=0;i<gulls.Length;i++)
        {
            var bird=SalvageArt.Gull();
            AddChild(bird);
            bird.Scale=new(.66f,.52f,.56f);
            bird.SetInstanceShaderParameter("subject",1f);
            for(int j=0;j<2;j++)
            {
                var wing=bird.GetChild<MeshInstance3D>(j);
                wing.Scale=new(1.21f,1,1);
                wing.SetInstanceShaderParameter("subject",1f);
            }
            gulls[i]=new(bird,delay,rng.Range(-32,32),rng.Range(2.05f,2.94f),rng.Range(0,Mathf.Tau),rng.Range(13,17));
            delay+=Math.Sign(rate)*rng.Range(87,146)/radius;
        }
    }

    public void Advance(float clock)
    {
        foreach (var gull in gulls)
        {
            float beat=clock*2.1f+gull.Beat;
            float a=phase+clock*rate-gull.Delay+.04f*Mathf.Sin(beat*.35f);
            var (s,c)=MathF.SinCos(a);
            float x=major+gull.Offset, z=minor+gull.Offset;
            float flutter=Mathf.Sin(clock*gull.Tempo+gull.Beat)*Mathf.SmoothStep(.2f,.91f,Mathf.Sin(beat*.84f));
            float height=gull.Height+.28f*Mathf.Sin(beat*.73f)+.04f*flutter;
            var bird=gull.Model;
            bird.Position=NativeStage3D.Point(new(x*c,z*s),height);
            float yaw=MathF.Atan2(x*s*rate,-z*c*rate);
            float bank=-Math.Sign(rate)*(.19f+.21f*c*c);
            bird.Rotation=new(.07f*Mathf.Cos(beat*.73f),yaw,bank+.07f*Mathf.Sin(beat));
            for(int wing=0;wing<2;wing++)
            {
                float sign=wing*2-1;
                bird.GetChild<Node3D>(wing).Rotation=new(0,-sign*.14f,sign*(.12f+flutter*.74f));
            }
        }
    }
}
