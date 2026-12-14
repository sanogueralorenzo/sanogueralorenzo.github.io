using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Helm(Vector2 Aim,Vector2? Dash=null,bool Hold=false);

[Flags]
public enum Maneuver
{
    None=0, Dash=1, Breaker=2, Whirlpool=4, Impact=8, Ready=16,
    Chorus=32, Awaken=64, Carrier=128, Call=256
}

public sealed class Sailing(int rig,Archipelago world)
{
    const float Recharge=1.65f;
    internal readonly float Cruise=rig==2 ? 1340 : 1130;
    readonly float turnRate=rig switch { 1=>10, 2=>6.4f, _=>8 };
    public readonly Archipelago World=world;
    public readonly IslandSong Song=new();
    public Vector2 Position=Archipelago.Spawn, Forward=Vector2.UnitX, Heading=Vector2.UnitX;
    public Vector2 Shift {get;private set;}
    public bool TideSong {get;private set;}
    public bool Echo {get;private set;}
    public bool WindSail;
    public bool Solo {get;init;}
    public bool FairWind {get;private set;}
    public Haven? Nearby {get;private set;}
    public void Depart(Haven home)
    {
        var berth=home.Center+home.Mooring;
        Position=berth-World.Center(berth);
        Forward=Heading=OceanWorld.Unit(home.Mooring);
    }
    public Isle Skimmed {get;private set;}
    public Vector2 DashOrigin {get;private set;}
    public Vector2 DashDirection=>dashAim;
    public bool Calling {get;private set;}
    public void DeclineCall()=>Calling=false;
    float carrierAt=-100;
    public float CarrierAge=>Time-carrierAt;
    public float Wind {get;private set;}
    public void LearnSong()=>Echo=TideSong=true;
    public float Speed, Bank, Time, Impact, Boost;
    public float Power=>Math.Min(1,Speed/1500);
    public float Charge=>1-cooldown/Recharge;
    public float Surf=>Math.Min(1,surf*1.5f);
    public bool AtPort=>Vector2.DistanceSquared(Position,World.Berth)<195*195 && Speed<190;
    public Maneuver Events {get; private set;}
    Vector2 dashAim,shore;
    float cooldown,buffer,burst,eddy,surf,skim,recovery;
    string? riding,blocked;
    float slide;
    bool ridingWind;

    public void Advance(float seconds,Helm helm)
    {
        Events=Maneuver.None;
        Skimmed=Isle.None;
        Shift=default;
        if (helm.Dash is Vector2 press)
        {
            buffer=.14f;
            dashAim=OceanWorld.Unit(press,Heading);
        }
        while (seconds>0)
        {
            float dt=Math.Min(seconds,1f/120);
            seconds-=dt;
            Time+=dt;
            Step(dt,helm.Aim,helm.Hold);
        }
        if (World.FairWind)
        {
            FairWind=World.InWind(Position);
            Nearby=null;
            float gap=310;
            foreach (var place in World.Islands.Values)
            {
                if (place.Home==null) continue;
                var offset=Position-place.Position;
                if (offset.Length()<place.Radius+600) FairWind=true;
                if (!place.Shape!.Overlap(offset,gap,out _,out float depth)) continue;
                gap-=depth;
                Nearby=place.Home;
            }
        }
        Events|=Song.Listen(this);
        if ((Events&Maneuver.Awaken)!=0)
        {
            cooldown=0;
            Echo=TideSong;
        }
    }

    void Step(float dt,Vector2 aim,bool hold)
    {
        Impact=Math.Max(0,Impact-dt*4);
        Boost=Math.Max(0,Boost-dt*2.6f);
        bool spendEcho=Echo && cooldown>.14f && burst<=0;
        if (cooldown>0 && cooldown<=dt) Events|=Maneuver.Ready;
        cooldown=Math.Max(0,cooldown-dt);
        eddy=Math.Max(0,eddy-dt);
        surf=Math.Max(0,surf-dt);
        recovery=Math.Max(0,recovery-dt);
        float throttle=Math.Min(1,aim.Length());
        var intent=OceanWorld.Unit(aim,Heading);
        if (buffer>0 && (cooldown<=0 || spendEcho))
        {
            DashOrigin=World.Origin+Position;
            if (spendEcho)
            {
                Echo=false;
                if (Calling)
                {
                    Calling=false;
                    carrierAt=Time;
                    Events|=Maneuver.Carrier;
                }
            }
            ridingWind=WindSail;
            cooldown=Recharge;
            buffer=0;
            Events=(Events&~Maneuver.Ready)|Maneuver.Dash;
            Forward=dashAim;
            Speed=Cruise+500+Surf*125;
            burst=.115f;
            recovery=.14f;
            Boost=1;
        }
        buffer=Math.Max(0,buffer-dt);
        burst=Math.Max(0,burst-dt);
        if (burst>.065f || throttle==0 && (burst>0 || recovery>0)) intent=Forward;
        if (shore!=default && Vector2.Dot(intent,shore)<0) intent=AlongShore(intent,shore);
        ridingWind&=hold;
        bool drawing=(ridingWind || FairWind) && throttle>.65f && Vector2.Dot(aim,Forward)>throttle*.5f && Impact==0;
        Wind=Math.Clamp(Wind+(drawing?dt*2.8f:-dt*6),0,1);
        float rate=turnRate+(1-Power)*5;
        if (Speed<10 && throttle>0)
        {
            Forward=intent;
            recovery=.115f;
        }
        if (burst>0 || recovery>0)
        {
            Forward=Turn(Forward,intent,rate*dt);
            Heading=Turn(Heading,Forward,dt*25);
        }
        else
        {
            Heading=Turn(Heading,intent,rate*dt);
            float grip=(rig==1 ? 15 : 10)+(1-Power)*14;
            Forward=Rotate(Forward,Angle(Forward,Heading)*(1-MathF.Exp(-grip*dt)));
        }
        if (burst<=0)
        {
            float target=(Cruise+Surf*190+Wind*315)*throttle;
            float response=throttle==0 ? 4.8f : Speed>Cruise ? 4.5f : rig==0 ? 7 : 5;
            if (Vector2.Dot(intent,Forward)<-.45f) target=0;
            Speed+=(target-Speed)*(1-MathF.Exp(-dt*response));
            if (Speed<2 && throttle==0) Speed=0;
        }
        float lean=Math.Clamp(Angle(Forward,Heading)*2.2f,-1,1)*Math.Min(1,Speed/320);
        Bank+=(lean-Bank)*(1-MathF.Exp(-dt*13));
        Position+=Forward*Speed*dt;
        var shift=World.Center(Position);
        Position-=shift;
        Shift+=shift;
        Coast(dt,throttle);
    }

    static float Angle(Vector2 a,Vector2 b)=>MathF.Atan2(a.X*b.Y-a.Y*b.X,Vector2.Dot(a,b));
    static Vector2 Turn(Vector2 from,Vector2 to,float limit)=>Rotate(from,Math.Clamp(Angle(from,to),-limit,limit));
    static Vector2 Rotate(Vector2 v,float angle)
    {
        var (s,c)=MathF.SinCos(angle);
        return Vector2.Normalize(new(v.X*c-v.Y*s,v.Y*c+v.X*s));
    }
    Vector2 AlongShore(Vector2 aim,Vector2 normal)
    {
        var tangent=new Vector2(-normal.Y,normal.X);
        float side=Vector2.Dot(aim,tangent);
        if (slide==0 || Math.Abs(side)>.6f)
        {
            if (Math.Abs(side)<.24f) side=Vector2.Dot(Forward,tangent);
            slide=side<0 ? -1 : 1;
        }
        return tangent*slide;
    }

    float Clearance(Vector2 normal)
    {
        float alignment=Vector2.Dot(Heading,normal);
        return 46+28*alignment*alignment;
    }
    void Contact(Vector2 normal,float distance)
    {
        float clearance=Clearance(normal);
        if (distance>clearance+18) return;
        shore=normal;
        if (distance>=clearance) return;
        Position+=normal*(clearance-distance);
        float inward=-Vector2.Dot(Forward,normal);
        if (inward<=0) return;
        float hit=inward*Speed;
        Forward=Vector2.Normalize(AlongShore(Forward,normal)+normal*(.04f+.16f*inward));
        Speed*=1-.55f*inward*inward;
        recovery=.09f;
        if (hit>205 && Impact==0)
        {
            Events|=Maneuver.Impact;
            Impact=Math.Max(Impact,Math.Min(1,hit/560));
            Boost=burst=surf=0;
        }
    }

    internal static void Pier(Vector2 rel,ref float gap,ref Vector2 normal)
    {
        var offset=rel-new Vector2(157,245);
        var point=offset-Vector2.Clamp(offset,new(-49,-130),new(49,130));
        float dock=point.Length()-16;
        float blend=Math.Clamp(.5f+(gap-dock)/160,0,1);
        gap+=(dock-gap)*blend-80*blend*(1-blend);
        normal=OceanWorld.Unit(Vector2.Lerp(normal,OceanWorld.Unit(point),blend),normal);
    }

    void Coast(float dt,float throttle)
    {
        shore=default;
        bool carving=false,nearRide=false,nearBlock=false;
        foreach (var p in World.Islands.Values)
        {
            var rel=Position-p.Position;
            if (rel.LengthSquared()>MathF.Pow(p.Radius+250,2)) continue;
            if (p.Kind==PlaceKind.Whirlpool)
            {
                if (eddy<=0 && Speed>160 && rel.Length()<p.Radius*1.1f)
                {
                    Echo=TideSong;
                    Events|=Maneuver.Whirlpool;
                    if (WindSail && TideSong && CarrierAge>=12 && World.CanCall && !Calling)
                    {
                        cooldown=buffer=0;
                        Calling=true;
                        Events|=Maneuver.Call;
                    }
                    Speed=Math.Max(Speed,Cruise+390);
                    Boost=1;
                    surf=1.24f;
                    eddy=1.6f;
                }
                continue;
            }
            var normal=OceanWorld.Unit(rel,Forward);
            float gap=rel.Length()-p.Radius;
            if (p.Kind==PlaceKind.Harbor) Pier(rel,ref gap,ref normal);
            if (p.Shape is { } island)
            {
                if (!island.Overlap(rel,198,out normal,out float depth)) continue;
                gap=198-depth;
                nearRide|=p.Id==riding;
                if (gap<=Clearance(normal)) blocked=p.Id;
                else if (blocked==p.Id && gap>Clearance(normal)+28) blocked=null;
                nearBlock|=blocked==p.Id;
                if (p.Id!=blocked && gap is >59 and <162 && throttle>.5f && Speed>Cruise*.72f &&
                    Impact==0 && Math.Abs(Vector2.Dot(Forward,normal))<.56f)
                {
                    carving=true;
                    skim+=Speed*dt;
                    if (skim>=85)
                    {
                        Skimmed=p.Isle;
                        surf=1.18f;
                        if (riding!=p.Id)
                        {
                            riding=p.Id;
                            nearRide=true;
                            cooldown=0;
                            Echo=TideSong;
                            Events|=Maneuver.Breaker;
                        }
                    }
                }
            }
            Contact(normal,gap);
        }
        if (shore==default) slide=0;
        if (!carving) skim=0;
        if (!nearRide) riding=null;
        if (!nearBlock) blocked=null;
    }
}
