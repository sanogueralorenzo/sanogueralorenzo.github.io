using System.Numerics;
namespace BoatsNBeasts.Core;

public struct Flare
{
    public Vector2 Start,Direction;
    public float Reach;

    public readonly Vector2 Point(float distance)=>Start+Direction*distance;
}

public sealed partial class Survival
{
    const float Range=940,Reload=1.85f,FlareSpeed=4350;
    readonly Flare[] flares=new Flare[3];
    float portReady,starboardReady,fired=-10;

    public int Volley {get;private set;}
    public float FlareAge=>Time-fired;
    public Vector2 BroadsideDirection {get;private set;}
    public ReadOnlySpan<Flare> Flares=>flares;
    public int BroadsideKills {get;private set;}
    public int BestBroadside {get;private set;}

    public static float Travel(float age,int index)=>Math.Max(0,age-.026f*index)*FlareSpeed;

    static float ClearWater(Archipelago world,Vector2 from,Vector2 direction,float length)
    {
        for(float d=0;d<length;d+=40)
            if (Blocked(world,from+direction*d,22)) return Math.Max(0,d-20);
        return length;
    }

    Maneuver Broadside(Sailing boat)
    {
        if (FlareAge<.48f || boat.Speed<boat.Cruise*.5f || Dash>.3f ||
            Time<portReady && Time<starboardReady) return Maneuver.None;
        var forward=boat.Heading;
        var side=Side(forward);
        int left=0,right=0;
        foreach(ref readonly var enemy in Pack)
        {
            if (enemy.Age<.48f || enemy.Kind==Beast.Serpent) continue;
            var offset=enemy.At-boat.Position;
            float across=Vector2.Dot(offset,side);
            float span=Math.Abs(across);
            if (span is <180 or >Range || Time<(across<0 ? portReady : starboardReady)) continue;
            var crossing=offset+enemy.Heading*(enemy.Speed*span/FlareSpeed);
            if (Math.Abs(Vector2.Dot(crossing,forward))>95+span*.27f) continue;
            float distance=offset.Length();
            if (ClearWater(boat.World,boat.Position,offset/distance,distance)<distance) continue;
            if (across<0) left++;
            else right++;
        }
        if (left+right==0) return Maneuver.None;
        bool port=left>right || left==right && portReady<starboardReady;
        BroadsideDirection=port?-side:side;
        if (port) portReady=Time+Reload;
        else starboardReady=Time+Reload;
        fired=Time;
        Volley=0;
        for(int i=0;i<flares.Length;i++)
        {
            ref var flare=ref flares[i];
            var spread=forward*(1-i);
            flare.Start=boat.Position+BroadsideDirection*57+spread*46;
            flare.Direction=Vector2.Normalize(BroadsideDirection+spread*.28f);
            flare.Reach=ClearWater(boat.World,flare.Start,flare.Direction,Range);
        }
        return Maneuver.Broadside;
    }

    bool SweptByFlare(Vector2 before,in Pursuer enemy,float dt)
    {
        if (FlareAge>.34f || enemy.Kind==Beast.Serpent) return false;
        for(int i=0;i<flares.Length;i++)
        {
            ref readonly var flare=ref flares[i];
            float start=Travel(FlareAge-dt,i),end=Travel(FlareAge,i);
            if (end<=0 || start>=flare.Reach) continue;
            var motion=enemy.At-before;
            if (start==0) motion*=Math.Min(1,end/(FlareSpeed*dt));
            var offset=enemy.At-motion-flare.Point(start);
            var travel=motion-flare.Direction*(end-start);
            float limit=Math.Min(1,(flare.Reach-start)/(end-start));
            float t=Math.Clamp(-Vector2.Dot(offset,travel)/Math.Max(.001f,travel.LengthSquared()),0,limit);
            float radius=enemy.Size+62;
            if ((offset+travel*t).LengthSquared()<radius*radius) return true;
        }
        return false;
    }
}
