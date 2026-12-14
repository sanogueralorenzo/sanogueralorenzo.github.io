using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Beast { Shark, Jelly, Phantom, Serpent }

public enum Splash { Foam, Dash, Shield, Damage }

public struct Pursuer
{
    public Beast Kind;
    public Vector2 At, Heading;
    public float Age, Speed, Phase, ChargeLength, Hold;
    public bool Hunter;
    public readonly float Size=>Kind switch { Beast.Phantom=>57, Beast.Serpent=>45, Beast.Jelly=>34, _=>27 };
    public readonly bool Winding=>Kind==Beast.Serpent && Age<Survival.WarningTime;
}

public sealed partial class Survival(uint seed)
{
    public const int Duration=300, MaxHull=5, RepairCost=6, DashCredit=2, Capacity=256;
    public const float WarningTime=.85f, DashTime=.45f, Grace=2.25f;
    readonly Pursuer[] pack=new Pursuer[Capacity];
    readonly List<(Vector2 At,Splash Kind)> splashes=new();
    SeedRandom rng=new(seed);
    int count;
    float scatter;
    double elapsed;
    float nextPack=4.5f,nextSerpent=122;
    public ReadOnlySpan<Pursuer> Pack=>pack.AsSpan(0,count);
    public IReadOnlyList<(Vector2 At,Splash Kind)> Splashes=>splashes;
    public float Time=>(float)elapsed;
    public int Seconds=>(int)elapsed;
    public float Remaining=>(float)(Duration-elapsed);
    public int Tide=>Math.Min(4,(int)elapsed/60);
    public int Hull {get;private set;}=MaxHull;
    public int Banished {get;private set;}
    public int Repairs {get;private set;}
    public int Streak {get;private set;}
    public int BestStreak {get;private set;}
    public float Shield {get;private set;}
    public float Dash {get;private set;}
    public Beast LastHit {get;private set;}
    public bool Won=>elapsed>=Duration && Hull>0;
    public bool Over=>Hull==0 || Won;

    internal Maneuver Advance(float dt,Sailing boat,Vector2 previous)
    {
        splashes.Clear();
        int second=Seconds;
        elapsed=Math.Min(Duration,elapsed+dt);
        if (Won)
        {
            count=0;
            return Maneuver.Victory;
        }
        var events=Remaining<=15 && second!=Seconds ? Maneuver.Countdown : Maneuver.None;
        Shield=Math.Max(0,Shield-dt);
        Dash=Math.Max(0,Dash-dt);
        if ((boat.Events&Maneuver.Dash)!=0)
        {
            Dash=DashTime;
            Streak=0;
        }
        if (boat.Shift!=default)
        {
            for(int i=0;i<count;i++) pack[i].At-=boat.Shift;
            origin-=boat.Shift;
        }
        bool carve=(boat.Events&Maneuver.Breaker)!=0;
        bool vortex=(boat.Events&Maneuver.Whirlpool)!=0;
        if (vortex) scatter=.65f;
        else scatter=Math.Max(0,scatter-dt);
        Separate(dt);
        for(int i=count-1;i>=0;i--)
        {
            ref var enemy=ref pack[i];
            var from=enemy.At-previous;
            Move(ref enemy,boat,dt);
            var to=enemy.At-boat.Position;
            if (to.LengthSquared()>3600*3600 || enemy.Age>10 ||
                carve && enemy.Hunter && to.LengthSquared()<1200*1200 ||
                scatter>0 && to.LengthSquared()<460*460 ||
                enemy.Kind==Beast.Serpent && (enemy.Age-WarningTime)*enemy.Speed>=enemy.ChargeLength ||
                Blocked(boat.World,enemy.At,enemy.Size))
            {
                if (to.LengthSquared()<1700*1700) splashes.Add((enemy.At,Splash.Foam));
            }
            else
            {
                if (enemy.Winding || enemy.Age<=.48f) continue;
                var travel=to-from;
                float t=Math.Clamp(-Vector2.Dot(from,travel)/Math.Max(.001f,travel.LengthSquared()),0,1);
                float range=enemy.Size+(Dash>0 ? 116 : 34);
                if ((from+travel*t).LengthSquared()>=range*range) continue;
                splashes.Add((enemy.At,Dash>0 ? Splash.Dash : Shield>0 ? Splash.Shield : Splash.Damage));
                events|=Contact(enemy.Kind);
            }
            pack[i]=pack[--count];
        }
        if (Hull==0) return Maneuver.Sunk;
        if ((events&Maneuver.Damage)!=0 || (boat.Events&Maneuver.Impact)!=0) clean=false;
        return events|Direct(boat);
    }

    Maneuver Contact(Beast kind)
    {
        if (Dash<=0)
        {
            if (Shield>0) return Maneuver.None;
            LastHit=kind;
            Hull--;
            Shield=Grace;
            return Maneuver.Damage;
        }
        BestStreak=Math.Max(BestStreak,++Streak);
        Banished++;
        return Streak<=DashCredit ? Maneuver.Smash|Mend(1) : Maneuver.Smash;
    }

    Maneuver Mend(int points)
    {
        if (Hull==MaxHull) return Maneuver.None;
        Repairs+=points;
        if (Repairs<RepairCost) return Maneuver.None;
        Hull++;
        Repairs=Hull==MaxHull ? 0 : Repairs-RepairCost;
        return Maneuver.Repair;
    }

    static bool Blocked(Archipelago world,Vector2 at,float size,bool route=false)
    {
        foreach(var place in world.Islands.Values)
        {
            if (place.Kind==PlaceKind.Whirlpool) continue;
            var delta=at-place.Position;
            float bound=place.Radius*1.04f+size+(place.Kind==PlaceKind.Harbor?160:0);
            if (delta.LengthSquared()>bound*bound) continue;
            if (place.Shape is { } island)
            {
                if (route ? island.Overlap(delta,size,out _,out _)
                    : delta.Length()<=island.Point(MathF.Atan2(delta.Y,delta.X)).Length()*1.04f+size) return true;
                continue;
            }
            float gap=delta.Length()-place.Radius;
            if (place.Kind==PlaceKind.Harbor)
            {
                var normal=OceanWorld.Unit(delta);
                Sailing.Pier(delta,ref gap,ref normal);
            }
            if (gap<size) return true;
        }
        return false;
    }

    static Vector2 Side(Vector2 heading)=>new(-heading.Y,heading.X);
    void Separate(float dt)
    {
        for(int i=0;i<count;i++)
        {
            ref var a=ref pack[i];
            if (a.Kind!=Beast.Shark || a.Age<a.Hold) continue;
            for(int j=0;j<i;j++)
            {
                ref var b=ref pack[j];
                var delta=a.At-b.At;
                if (delta.LengthSquared()>=88*88 || b.Kind!=Beast.Shark || b.Age<b.Hold) continue;
                float distance=delta.Length();
                var push=delta*((88-distance)*Math.Min(.5f,dt*12)/Math.Max(1,distance));
                a.At+=push;
                b.At-=push;
            }
        }
    }

    static void Move(ref Pursuer enemy,Sailing boat,float dt)
    {
        enemy.Age+=dt;
        if (enemy.Winding) return;
        if (enemy.Kind==Beast.Serpent) dt=Math.Min(dt,enemy.Age-WarningTime);
        if (enemy.Kind==Beast.Shark && enemy.Age>=enemy.Hold)
        {
            var delta=boat.Position-enemy.At;
            float distance=delta.Length();
            if (distance>300)
            {
                var toward=delta/distance;
                float curve=Vector2.Dot(toward,Side(enemy.Heading));
                float turn=Math.Clamp(curve*3,-1.48f,1.48f);
                enemy.Heading=Vector2.Normalize(enemy.Heading+Side(enemy.Heading)*(turn*dt));
            }
        }
        enemy.At+=enemy.Heading*(enemy.Speed*dt);
    }

    void SendPack(Sailing boat)
    {
        float beat=Time%30;
        bool finale=Time>=285;
        if (beat>26 && !finale)
        {
            nextPack=Time+30-beat;
            return;
        }
        float pressure=Math.Clamp(Time/Duration+(beat>18?.18f:0),0,1);
        int side=rng.Index(2)*2-1;
        var ahead=boat.Forward;
        var across=Side(ahead)*side;
        int pattern=rng.Index(6);
        bool bloom=Time>26 && (pattern==2 || Tide==1 && pattern==4);
        bool intercept=Time>60 && (pattern==3 || Tide>=3 && pattern==0);
        var kind=bloom ? Beast.Jelly : intercept ? Beast.Phantom : Beast.Shark;
        int number=kind switch
        {
            Beast.Phantom=>2+Tide,
            Beast.Jelly=>6+Tide*2,
            _=>4+(int)(pressure*11)
        };
        float offset=rng.Range(-400,400);
        float angle=pattern switch
        {
            0=>.12f, 1=>.87f, 2=>.35f, 3=>1.16f, 4=>1.85f, _=>.52f
        };
        var axis=ahead*MathF.Cos(angle)+across*MathF.Sin(angle);
        float speed=480+pressure*350;
        for(int i=0;i<number && count<Capacity;i++)
        {
            float lane=i-(number-1)*.5f;
            float drift=rng.Range(-55,55);
            Vector2 at,heading;
            float pace;
            if (bloom)
            {
                at=boat.Position+ahead*rng.Range(1650,2000)+across*(offset+lane*137+Math.Sign(lane)*160);
                heading=-across;
                pace=rng.Range(45,105);
            }
            else if (intercept)
            {
                float reach=1550+Math.Abs(lane)*68;
                at=boat.Position+ahead*(1250+lane*255)+across*reach;
                pace=rng.Range(840,1020);
                var target=boat.Position+ahead*(boat.Speed*reach/pace+lane*290+offset);
                heading=OceanWorld.Unit(target-at);
            }
            else if (pattern==1 && Tide>0)
            {
                float wing=i%2==0?1:-1;
                var flank=ahead*.78f+across*(wing*.626f);
                at=boat.Position+flank*(1750+lane*101+wing*240)+Side(flank)*drift;
                heading=OceanWorld.Unit(boat.Position+ahead*(1120+wing*325)-at);
                Add(boat,kind,at,heading,speed,hold:1.45f);
                continue;
            }
            else
            {
                at=boat.Position+axis*(1810+Math.Abs(lane)*60+drift)+Side(axis)*(lane*155+offset);
                heading=OceanWorld.Unit(boat.Position+ahead*(angle>.6f ? 850 : 200)-at);
                pace=speed*rng.Range(.84f,1.12f);
            }
            Add(boat,kind,at,heading,pace);
        }
        nextPack=Time+rng.Range(.87f,1.12f)*(finale?.43f:float.Lerp(2.7f,.68f,MathF.Sqrt(pressure)));
    }

    bool LaunchSerpent(Sailing boat)
    {
        var side=Side(boat.Forward)*(rng.Index(2)*2-1);
        var target=boat.Position+boat.Forward*(Math.Min(1380,boat.Speed)*1.2f);
        var start=target+side*850;
        nextSerpent=Time+.6f;
        if (Time%30>26 && Time<270) return false;
        float length=0;
        while (length<3100 && !Blocked(boat.World,start-side*length,45)) length+=50;
        if (length<950 || !Add(boat,Beast.Serpent,start,-side,2320)) return false;
        pack[count-1].ChargeLength=length;
        nextSerpent=Time+rng.Range(4.8f,7.5f)-(Tide-2)*1.1f;
        return true;
    }

    bool Add(Sailing boat,Beast kind,Vector2 at,Vector2 heading,float speed,float hold=0,bool hunter=false)
    {
        if (count>=Capacity) return false;
        var enemy=new Pursuer{Kind=kind,At=at,Heading=heading,Speed=speed,Hold=hold,Hunter=hunter,Phase=rng.Range(0,MathF.Tau)};
        if (Blocked(boat.World,at,enemy.Size)) return false;
        pack[count++]=enemy;
        return true;
    }
}
