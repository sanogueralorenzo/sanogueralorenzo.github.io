using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Beast { Shark, Jelly, Phantom, Serpent }

public struct Pursuer
{
    public Beast Kind;
    public Vector2 At, Heading;
    public float Age, Speed, Phase, ChargeLength;
    public readonly float Size=>Kind switch { Beast.Phantom=>57, Beast.Serpent=>45, Beast.Jelly=>34, _=>27 };
    public readonly bool Winding=>Kind==Beast.Serpent && Age<Survival.WarningTime;
}

public sealed class Survival(uint seed)
{
    public const int Duration=300, MaxHull=5, RepairCost=6, Capacity=256;
    public const float WarningTime=.85f, DashTime=.45f, Grace=2.25f;
    readonly Pursuer[] pack=new Pursuer[Capacity];
    readonly List<(Vector2 At,bool Foam)> splashes=new();
    SeedRandom rng=new(seed);
    int count,formation;
    double elapsed;
    float nextPack=4.5f,nextSerpent=122,nextRush=19;
    public ReadOnlySpan<Pursuer> Pack=>pack.AsSpan(0,count);
    public IReadOnlyList<(Vector2 At,bool Foam)> Splashes=>splashes;
    public float Time=>(float)elapsed;
    public float Remaining=>(float)(Duration-elapsed);
    public int Tide=>Math.Min(4,(int)elapsed/60);
    public int Hull {get;private set;}=MaxHull;
    public int Banished {get;private set;}
    public int Repairs {get;private set;}
    public int Streak {get;private set;}
    public int BestStreak {get;private set;}
    public float Shield {get;private set;}
    public float Dash {get;private set;}
    public float RushIn=>nextRush-Time;
    public Beast LastHit {get;private set;}
    public bool Won=>elapsed>=Duration && Hull>0;
    public bool Over=>Hull==0 || Won;

    internal Maneuver Advance(float dt,Sailing boat,Vector2 previous)
    {
        splashes.Clear();
        elapsed=Math.Min(Duration,elapsed+dt);
        var events=Maneuver.None;
        Shield=Math.Max(0,Shield-dt);
        Dash=Math.Max(0,Dash-dt);
        if ((boat.Events&Maneuver.Dash)!=0)
        {
            Dash=DashTime;
            Streak=0;
        }
        for(int i=0;i<count;i++) pack[i].At-=boat.Shift;
        Separate(dt);
        for(int i=count-1;i>=0;i--)
        {
            ref var enemy=ref pack[i];
            var from=enemy.At-previous;
            Move(ref enemy,boat,dt);
            var to=enemy.At-boat.Position;
            if (to.LengthSquared()>3400*3400 || enemy.Age>10 ||
                enemy.Kind==Beast.Serpent && (enemy.Age-WarningTime)*enemy.Speed>=enemy.ChargeLength ||
                Blocked(boat.World,enemy.At,enemy.Size))
            {
                if (to.LengthSquared()<1700*1700) splashes.Add((enemy.At,true));
            }
            else
            {
                if (enemy.Winding || enemy.Age<=.48f) continue;
                var travel=to-from;
                float t=Math.Clamp(-Vector2.Dot(from,travel)/Math.Max(.001f,travel.LengthSquared()),0,1);
                float range=enemy.Size+(Dash>0 ? 116 : 34);
                if ((from+travel*t).LengthSquared()>=range*range) continue;
                splashes.Add((enemy.At,false));
                events|=Contact(enemy.Kind);
            }
            pack[i]=pack[--count];
        }
        if (Over) return Won ? Maneuver.Victory : Maneuver.Sunk;
        if (Time>=nextRush) Rush(boat);
        if (Time>=nextPack && Time<Duration-1) SendPack(boat);
        if (Time>=nextSerpent && Time<Duration-1.2f && LaunchSerpent(boat)) events|=Maneuver.Warning;
        return events;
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
        if (Hull==MaxHull || ++Repairs<RepairCost) return Maneuver.Smash;
        Repairs=0;
        Hull++;
        return Maneuver.Smash|Maneuver.Repair;
    }

    static bool Blocked(Archipelago world,Vector2 at,float size)
    {
        foreach(var place in world.Islands.Values)
        {
            var delta=at-place.Position;
            float bound=place.Radius*1.04f+size;
            if (delta.LengthSquared()>bound*bound) continue;
            if (place.Shape is { } island)
            {
                if (delta.Length()<=island.Point(MathF.Atan2(delta.Y,delta.X)).Length()*1.04f+size) return true;
            }
            else if (place.Kind!=PlaceKind.Rock) return true;
        }
        return false;
    }

    static Vector2 Side(Vector2 heading)=>new(-heading.Y,heading.X);
    void Separate(float dt)
    {
        for(int i=0;i<count;i++)
        {
            ref var a=ref pack[i];
            if (a.Kind!=Beast.Shark) continue;
            for(int j=0;j<i;j++)
            {
                ref var b=ref pack[j];
                var delta=a.At-b.At;
                if (delta.LengthSquared()>=88*88 || b.Kind!=Beast.Shark) continue;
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
        if (enemy.Kind==Beast.Shark)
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

    void Rush(Sailing boat)
    {
        var forward=boat.Forward;
        var side=Side(forward);
        float gap=rng.Range(-430,430);
        int lanes=3+Tide;
        for(int row=0;row<4+Tide*2;row++)
        for(int sign=-1;sign<=1;sign+=2)
        for(int lane=0;lane<lanes;lane++)
        {
            float x=gap+sign*(420+lane*132+rng.Range(-36,36));
            float y=1670+row*123+lane*45+rng.Range(-30,30);
            var at=boat.Position+forward*y+side*x;
            Add(boat,Beast.Shark,at,-forward,rng.Range(490,620)+Tide*54);
        }
        nextRush+=30;
    }

    void SendPack(Sailing boat)
    {
        float beat=Time%30;
        bool finale=Time>270;
        if (beat>26 && !finale)
        {
            nextPack=Time+30-beat;
            return;
        }
        float pressure=Math.Clamp(Time/Duration+(beat>18?.22f:0),0,1);
        int side=rng.Index(2)*2-1;
        var ahead=boat.Forward;
        var across=Side(ahead)*side;
        int pattern=formation++%6;
        bool bloom=Time>25 && (pattern==2 || Tide==1 && pattern==4);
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

    bool Add(Sailing boat,Beast kind,Vector2 at,Vector2 heading,float speed)
    {
        if (count>=Capacity) return false;
        var enemy=new Pursuer{Kind=kind,At=at,Heading=heading,Speed=speed,Phase=rng.Range(0,MathF.Tau)};
        if (Blocked(boat.World,at,enemy.Size)) return false;
        pack[count++]=enemy;
        return true;
    }
}
