using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Ability { Broadside, CursedWake, Stormcaller }

public enum Beast { Shark, Jelly, Phantom, Serpent, Hammerhead, Crown, Kraken, Tentacle }

public enum Splash { Foam, Dash, Shield, Damage, Burst }

public struct Pursuer
{
    public Beast Kind;
    public Vector2 At, Heading;
    public float Age, Speed, Phase, ChargeLength, CommittedUntil;
    public bool Spent;
    public readonly float Size=>Kind switch
    {
        Beast.Phantom=>57, Beast.Serpent=>45, Beast.Jelly=>34, Beast.Hammerhead=>55,
        Beast.Crown=>61, Beast.Kraken=>Survival.KrakenRadius, Beast.Tentacle=>Survival.ArmRadius, _=>27
    };
    public readonly bool Hunts=>Kind is Beast.Shark or Beast.Hammerhead;
    public readonly bool Breaching=>Kind is Beast.Kraken or Beast.Tentacle;
    public readonly bool Resistant=>Kind==Beast.Serpent || Breaching;
    public readonly bool Winding=>Kind==Beast.Serpent && Age<Survival.WarningTime ||
        Breaching && Age<Survival.BreachTime;

    internal readonly bool Touches(Vector2 from,Vector2 to,float dt,bool dashing)
    {
        var travel=to-from;
        float nearest=-Vector2.Dot(from,travel)/Math.Max(.001f,travel.LengthSquared());
        float range=Size+(dashing?116:34);
        if (!Breaching)
        {
            if ((from+travel*Math.Clamp(nearest,0,1)).LengthSquared()<range*range) return true;
            if (Kind!=Beast.Crown || dashing) return false;
            range=Survival.PulseRadius+34;
        }
        float start=Breaching?Survival.BreachTime:Survival.PulseTime;
        float end=start+(Breaching?Survival.StrikeDuration:Survival.PulseDuration);
        if (Age<start || Age-dt>=end || dt<=0) return false;
        float first=Math.Clamp(1+(start-Age)/dt,0,1);
        float last=Math.Clamp(1+(end-Age)/dt,0,1);
        return (from+travel*Math.Clamp(nearest,first,last)).LengthSquared()<range*range;
    }
}

public sealed partial class Survival(uint seed,Ability power)
{
    public const int Duration=300, MaxHull=5, RepairCost=6, DashCredit=2, Capacity=256;
    public const float WarningTime=.85f, DashTime=.5f, Grace=2.25f;
    readonly Pursuer[] pack=new Pursuer[Capacity];
    readonly List<(Vector2 At,Splash Kind)> splashes=new();
    SeedRandom rng=new(seed);
    int count;
    float scatter;
    double elapsed;
    public ReadOnlySpan<Pursuer> Pack=>pack.AsSpan(0,count);
    public IReadOnlyList<(Vector2 At,Splash Kind)> Splashes=>splashes;
    public float Time=>(float)elapsed;
    public int Seconds=>(int)elapsed;
    public float Remaining=>(float)(Duration-elapsed);
    public int Tide=>Math.Min(4,(int)elapsed/60);
    public int Hull {get;private set;}=MaxHull;
    public Ability Power {get;}=power;
    public int Banished {get;private set;}
    public int AbilityKills {get;private set;}
    public int Chain {get;private set;}
    public int BestChain {get;private set;}
    public float SinceHit=>Time-lastHitTime;
    float lastHitTime=-10;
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
            if (Power==Ability.Broadside)
                foreach(ref var flare in flares.AsSpan()) flare.Start-=boat.Shift;
            if (Power==Ability.Stormcaller)
                for(int i=0;i<boltCount;i++) bolts[i]-=boat.Shift;
        }
        bool carve=(boat.Events&Maneuver.Breaker)!=0;
        bool vortex=(boat.Events&Maneuver.Whirlpool)!=0;
        if (vortex) scatter=.65f;
        else scatter=Math.Max(0,scatter-dt);
        if (Power==Ability.CursedWake) LeaveWake(boat);
        Separate(dt);
        for(int i=count-1;i>=0;i--)
        {
            ref var enemy=ref pack[i];
            var before=enemy.At;
            var from=before-previous;
            bool winding=enemy.Winding;
            Move(ref enemy,boat,dt);
            var to=enemy.At-boat.Position;
            if (enemy.Breaching)
            {
                if (winding && !enemy.Winding) events|=Maneuver.Breach;
                if (enemy.Age>=BreachTime+DiveTime)
                {
                    pack[i]=pack[--count];
                    continue;
                }
                if (enemy.Spent || enemy.Age-dt>=BreachTime+StrikeDuration) continue;
            }
            if (to.LengthSquared()>3600*3600 || enemy.Age>10 ||
                carve && enemy.Hunts && Vector2.Dot(to,boat.Forward)<0 && to.LengthSquared()<1200*1200 ||
                scatter>0 && !enemy.Breaching && to.LengthSquared()<460*460 ||
                enemy.Kind==Beast.Serpent && (enemy.Age-WarningTime)*enemy.Speed>=enemy.ChargeLength ||
                Blocked(boat.World,enemy.At,enemy.Size))
            {
                if (to.LengthSquared()<1700*1700) splashes.Add((enemy.At,Splash.Foam));
            }
            else
            {
                if (enemy.Winding || enemy.Age<=.48f) continue;
                if (enemy.Touches(from,to,dt,Dash>0))
                {
                    splashes.Add((enemy.At,Dash>0 ? Splash.Dash : Shield>0 ? Splash.Shield : Splash.Damage));
                    events|=Contact(enemy.Kind);
                    if (enemy.Breaching)
                    {
                        enemy.Spent=true;
                        if (Dash>0)
                        {
                            followUp=0;
                            scatter=Math.Max(scatter,.42f);
                        }
                        continue;
                    }
                }
                else if (Power==Ability.Broadside && SweptByFlare(before,enemy,dt) ||
                         Power==Ability.CursedWake && InWake(before,enemy))
                    events|=AbilityHit(enemy.At);
                else continue;
            }
            pack[i]=pack[--count];
        }
        if (Hull==0) return Maneuver.Sunk;
        if (Power==Ability.Broadside) events|=Broadside(boat);
        if (Power==Ability.Stormcaller) events|=Stormcaller(boat);
        return events|Direct(boat);
    }

    Maneuver AbilityHit(Vector2 at)
    {
        lastHitTime=Time;
        splashes.Add((at,Splash.Burst));
        Banished++;
        AbilityKills++;
        BestChain=Math.Max(BestChain,++Chain);
        return Power==Ability.CursedWake ? Maneuver.Haunt : Maneuver.Burst;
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
        if (Hull==MaxHull || Streak>DashCredit || ++Repairs<RepairCost) return Maneuver.Smash;
        Hull++;
        Repairs=0;
        return Maneuver.Smash|Maneuver.Repair;
    }

    static bool Blocked(Archipelago world,Vector2 at,float size)
    {
        foreach(var place in world.Islands.Values)
        {
            if (place.Kind==PlaceKind.Whirlpool) continue;
            var delta=at-place.Position;
            float bound=place.Radius*1.04f+size+(place.Kind==PlaceKind.Harbor?160:0);
            if (delta.LengthSquared()>bound*bound) continue;
            if (place.Shape is { } island)
            {
                if (island.Overlap(delta,size,out _,out _)) return true;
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
            if (!a.Hunts) continue;
            for(int j=0;j<i;j++)
            {
                ref var b=ref pack[j];
                if (!b.Hunts) continue;
                float spacing=54+a.Size+b.Size;
                var delta=a.At-b.At;
                if (delta.LengthSquared()>=spacing*spacing) continue;
                float distance=delta.Length();
                var push=delta*((spacing-distance)*Math.Min(.5f,dt*12)/Math.Max(1,distance));
                a.At+=push;
                b.At-=push;
            }
        }
    }

    static void Move(ref Pursuer enemy,Sailing boat,float dt)
    {
        enemy.Age+=dt;
        if (enemy.Winding || enemy.Breaching) return;
        if (enemy.Kind==Beast.Serpent) dt=Math.Min(dt,enemy.Age-WarningTime);
        if (enemy.Hunts && enemy.Age>=enemy.CommittedUntil)
        {
            var delta=boat.Position-enemy.At;
            float distance=delta.Length();
            var toward=OceanWorld.Unit(delta);
            float closing=Vector2.Dot(enemy.Heading*enemy.Speed-boat.Forward*boat.Speed,toward);
            if (distance<=Math.Max(355,closing*.25f)) enemy.CommittedUntil=enemy.Age+.25f;
            else
            {
                float curve=Vector2.Dot(toward,Side(enemy.Heading));
                float agility=enemy.Kind==Beast.Hammerhead ? .62f : 1.4f+.34f*MathF.Sin(enemy.Phase);
                float turn=Math.Clamp(curve*3,-agility,agility);
                enemy.Heading=Vector2.Normalize(enemy.Heading+Side(enemy.Heading)*(turn*dt));
            }
        }
        enemy.At+=enemy.Heading*(enemy.Speed*dt);
    }

    bool LaunchSerpent(Sailing boat)
    {
        var side=Side(boat.Forward)*(rng.Index(2)*2-1);
        var target=boat.Position+boat.Forward*(Math.Min(1380,boat.Speed)*1.2f);
        var start=target+side*850;
        nextSerpent=Time+.6f;
        float length=0;
        while (length<3100 && !Blocked(boat.World,start-side*length,45)) length+=50;
        if (length<950 || !Add(boat,Beast.Serpent,start,-side,2320)) return false;
        pack[count-1].ChargeLength=length;
        nextSerpent=Time+rng.Range(4.8f,7.5f)-(Tide-2)*1.1f;
        return true;
    }

    bool Add(Sailing boat,Beast kind,Vector2 at,Vector2 heading,float speed,float commitment=0)
    {
        if (count>=Capacity) return false;
        var enemy=new Pursuer{Kind=kind,At=at,Heading=heading,Speed=speed,CommittedUntil=commitment,Phase=rng.Range(0,MathF.Tau)};
        if (Blocked(boat.World,at,enemy.Size)) return false;
        pack[count++]=enemy;
        return true;
    }
}
