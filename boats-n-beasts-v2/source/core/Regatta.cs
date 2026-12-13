using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Helm(Vector2 Aim,bool Drift,bool Jump);

public sealed partial class Regatta
{
    public readonly Archipelago World=new();
    public readonly int Rig;
    public Vector2 Position=Archipelago.Spawn, Forward=Vector2.UnitX, Heading=Vector2.UnitX;
    public float Speed, Power, Bank, Drift, Time, Distance, Flight, Shake, Spray;
    public float Lead { get; private set; }
    public bool Finished => Time>=Duration;
    public float Storm => Math.Clamp(Math.Min((Time-36)/8,(66-Time)/7),0,1);
    public bool Chase => Time>=64 && !Finished;
    public float Gap=450;
    public Vector2 Strike;
    public float Thunder, Vortex;
    public int Escapes;
    public string Event="";
    public float EventLife;
    float airborne, bump, sling, stun, charge;
    int bolt=84;
    double elapsed;
    public Regatta(uint seed,int rig)
    {
        this.seed=seed;
        Rig=rig;
        Speed=BaseSpeed(0);
        Chart();
    }
    float BaseSpeed(float power) => 276+(Rig==2 ? 704:610)*(1.32f*power-.32f*power*power);
    void Announce(string text)
    {
        Event=text;
        EventLife=1.25f;
    }
    public void Advance(float seconds,Helm helm)
    {
        Hits.Clear();
        while (seconds>0 && !Finished)
        {
            float dt=Math.Min(seconds,1f/120);
            seconds-=dt;
            elapsed+=dt;
            Time=Math.Min(Duration,(float)elapsed);
            Step(dt,helm);
            helm=helm with {Jump=false};
        }
    }
    void Step(float dt,Helm helm)
    {
        Flash=Math.Max(0,Flash-dt*3.4f);
        Miss=Math.Max(0,Miss-dt*3);
        Shake=Math.Max(0,Shake-dt*4);
        Spray=Math.Max(0,Spray-dt*2);
        EventLife-=dt;
        bump-=dt;
        sling-=dt;
        stun-=dt;
        Surge=Math.Max(0,Surge-dt);
        if (helm.Jump && airborne<=0 && Flight==0)
        {
            float fraction=Time/Beat;
            if (Math.Abs(fraction-MathF.Round(fraction))<.16f && Chain>0)
            {
                Surge=.49f;
                Score+=125;
                Announce("On-beat leap");
            }
            airborne=.64f;
            Spray=1;
        }
        if (airborne>0)
        {
            airborne=Math.Max(0,airborne-dt);
            Flight=MathF.Sin(airborne*MathF.PI/.64f);
            if (airborne==0) { Spray=1; Surge=Math.Max(Surge,.24f); }
        }
        var intent=OceanWorld.Unit(helm.Aim,Heading);
        float pace=BaseSpeed(Power);
        bool drifting=helm.Drift && Flight==0;
        if (Notes.Count>0 && !drifting)
        {
            var goal=Target.At-Position;
            var toward=OceanWorld.Unit(goal,intent);
            float align=Vector2.Dot(intent,toward);
            float guide=helm.Aim.LengthSquared()<.01f ? 0 : Math.Clamp((align-.75f)*5,0,1);
            if (goal.LengthSquared()>45*45 && align>.55f)
                intent=OceanWorld.Unit(Vector2.Lerp(intent,toward,guide*.90f),intent);
            float remain=Target.Beat*Beat-Time;
            if (remain>.04f && align>.7f)
                pace+=Math.Clamp((goal.Length()-pace*remain)*2.6f,-pace*.12f,pace*.16f);
        }
        float difference=Angle(Heading,intent);
        float rudder=drifting ? 8.5f : (Rig==1 ? 6.7f : 5.6f)-Power*1.05f;
        Heading=Rotate(Heading,Math.Clamp(difference,-dt*rudder,dt*rudder));
        float slip=Angle(Forward,Heading);
        float grip=drifting ? 2.75f : Rig==1 ? 18 : 13;
        Forward=Vector2.Normalize(Rotate(Forward,slip*(1-MathF.Exp(-dt*grip))));
        Bank+=(Math.Clamp(slip*1.7f+difference*.27f,-1,1)-Bank)*(1-MathF.Exp(-dt*11));
        if (drifting) charge=Math.Min(1,charge+dt*(Math.Abs(slip)*2.7f+.08f));
        else if (charge>0)
        {
            if (charge>.18f)
            {
                Surge=Math.Max(Surge,charge*(Rig==1?1.3f:.93f));
                Announce("Slingshot");
            }
            charge=0;
        }
        Drift=charge;
        float boost=(Surge>0 ? 1+Math.Min(.29f,Surge*.85f) : 1);
        pace*=boost*(drifting?.86f:1)*(stun>0?.66f:1);
        Speed+=(pace-Speed)*(1-MathF.Exp(-dt*6));
        Position+=Forward*Speed*dt;
        World.Center(Position);
        Obstacles(dt);
        Distance+=Speed*dt;
        float ghostPace=Math.Min(785,300+Time*33);
        Lead+=(Speed-ghostPace-Math.Clamp(Lead*.23f,-245,245))*dt;
        Collect();
    }
    static float Angle(Vector2 a,Vector2 b) => MathF.Atan2(a.X*b.Y-a.Y*b.X,Vector2.Dot(a,b));
    void Impact(string reason)
    {
        if (bump>0 || Flight>.15f) return;
        bump=.75f;
        Shake=Spray=1;
        Power=Math.Max(0,Power-.10f);
        Speed*=.74f;
        stun=.32f;
        Announce(reason);
    }
    void Obstacles(float dt)
    {
        Vortex=0;
        foreach (var p in World.Islands)
        {
            var rel=Position-p.Position;
            if (rel.LengthSquared()>MathF.Pow(p.Radius+170,2)) continue;
            var normal=OceanWorld.Unit(rel,Forward);
            if (p.Kind==PlaceKind.Whirlpool)
            {
                Vortex=Math.Clamp((p.Radius+155-rel.Length())/145,0,1);
                if (Vortex>0 && sling<=0)
                {
                    Surge=1.1f;
                    sling=1.8f;
                    Announce("Vortex boost");
                }
                float angle=Angle(Forward,normal);
                if (Flight<.2f) Forward=Rotate(Forward,-MathF.CopySign(1,angle)*Vortex*dt*2);
                continue;
            }
            float depth=p.Radius+45-rel.Length();
            if (p.Shape is { } island && !island.Overlap(rel,49,out normal,out depth)) continue;
            if (depth<=0 || p.Kind==PlaceKind.Rock && Flight>.14f) continue;
            Position+=normal*depth;
            float inward=Vector2.Dot(Forward,normal);
            if (inward>=0) continue;
            if (inward<-.4f) Impact("Reef");
            Forward=Heading=OceanWorld.Unit(Forward-1.36f*inward*normal,normal);
        }
        if (Time>=bolt*Beat-Beat*2 && bolt<136)
        {
            if (Thunder==0)
            {
                var ahead=Notes.FirstOrDefault(n=>n.Beat==bolt);
                Strike=ahead.Beat==bolt ? ahead.At : Position+Forward*Speed*Beat*2;
            }
            Thunder=Math.Clamp(1-(bolt*Beat-Time)/(Beat*2),.001f,1);
            if (Time>=bolt*Beat)
            {
                if (Vector2.Distance(Strike,Position)<141)
                {
                    if (Flight>.15f) { Score+=700; Announce("Storm rider"); Surge=.6f; }
                    else Impact("Lightning");
                }
                Thunder=0;
                bolt+=8;
            }
        }
        if (!Chase) return;
        Gap=Math.Min(510,Gap+(Speed-754)*dt*.29f);
        if (Gap>110) return;
        if (Flight>.1f) { Escapes++; Score+=1000; Announce("Leviathan leap"); }
        else Impact("Caught by the tide");
        Gap=485;
    }
}
