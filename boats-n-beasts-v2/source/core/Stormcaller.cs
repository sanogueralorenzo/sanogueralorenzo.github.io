using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Survival
{
    readonly Vector2[] bolts=new Vector2[16];
    int boltCount;
    float nextStorm;
    public ReadOnlySpan<Vector2> Bolts=>bolts.AsSpan(0,boltCount);

    Maneuver Stormcaller(Sailing boat)
    {
        if (Time<nextStorm || boat.Speed<boat.Cruise*.5f || Dash>.3f) return Maneuver.None;
        nextStorm=Time+.1f;
        Span<int> links=stackalloc int[bolts.Length];
        int n=0;
        float energy=1250;
        var from=boat.Position;
        while (n<links.Length)
        {
            float nearest=n==0 ? 630*630 : 305*305;
            int target=-1;
            for(int i=0;i<count;i++)
            {
                ref readonly var enemy=ref pack[i];
                if (enemy.Kind==Beast.Serpent || enemy.Age<=.48f) continue;
                var delta=enemy.At-from;
                float d=delta.LengthSquared();
                if (d>=nearest || d<1 || links[..n].Contains(i)) continue;
                if (n==0 && Vector2.Dot(delta,boat.Forward)<100) continue;
                float distance=MathF.Sqrt(d);
                if (ClearWater(boat.World,from,delta/distance,distance)<distance) continue;
                nearest=d;
                target=i;
            }
            if (target<0) break;
            if (n>0) energy-=MathF.Sqrt(nearest);
            if (energy<0) break;
            links[n++]=target;
            from=pack[target].At;
        }
        if (n<3) return Maneuver.None;
        nextStorm=Time+1.72f;
        boltCount=n;
        Chain=0;
        for(int i=0;i<n;i++)
        {
            bolts[i]=pack[links[i]].At;
            AbilityHit(bolts[i]);
        }
        links[..n].Sort();
        for(int i=n-1;i>=0;i--) pack[links[i]]=pack[--count];
        return Maneuver.Thunder;
    }
}
