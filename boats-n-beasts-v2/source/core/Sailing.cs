using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Helm(Vector2 Aim,bool Dash);

public sealed class Sailing(int rig)
{
    const float Recharge=1.45f;
    readonly float cruise=rig==2 ? 670 : 565;
    readonly float turnRate=rig switch { 1=>10, 2=>6.4f, _=>8 };
    public readonly Archipelago World=new();
    public Vector2 Position=Archipelago.Spawn, Forward=Vector2.UnitX, Heading=Vector2.UnitX;
    public float Speed, Bank, Time, Impact, Boost;
    public float Power=>Math.Min(1,Speed/750);
    public float Charge=>1-cooldown/Recharge;
    float cooldown,buffer,burst,eddy;

    public void Advance(float seconds,Helm helm)
    {
        if (helm.Dash) buffer=.13f;
        while (seconds>0)
        {
            float dt=Math.Min(seconds,1f/120);
            seconds-=dt;
            Time+=dt;
            Step(dt,helm.Aim);
        }
    }

    void Step(float dt,Vector2 aim)
    {
        Impact=Math.Max(0,Impact-dt*4);
        Boost=Math.Max(0,Boost-dt*2.5f);
        cooldown=Math.Max(0,cooldown-dt);
        eddy-=dt;
        float throttle=Math.Min(1,aim.Length());
        var intent=OceanWorld.Unit(aim,Heading);
        if (buffer>0 && cooldown<=0)
        {
            cooldown=Recharge;
            buffer=0;
            Heading=Forward=intent;
            Speed=cruise+540;
            burst=.15f;
            Boost=1;
        }
        buffer-=dt;
        burst-=dt;
        if (burst<=0)
        {
            float angle=Angle(Heading,intent);
            float rate=turnRate+(1-Power)*5;
            if (Speed<12) Heading=Forward=intent;
            else Heading=Rotate(Heading,Math.Clamp(angle,-dt*rate,dt*rate));
            float slip=Angle(Forward,Heading);
            float grip=(rig==1 ? 15 : 10)+(1-Power)*14;
            Forward=Rotate(Forward,slip*(1-MathF.Exp(-grip*dt)));
            float target=cruise*throttle;
            float response=throttle==0 ? 3.7f : Speed>cruise ? 4 : rig==0 ? 7 : 5;
            if (Vector2.Dot(intent,Forward)<-.45f) target=0;
            Speed+=(target-Speed)*(1-MathF.Exp(-dt*response));
            if (Speed<2 && throttle==0) Speed=0;
        }
        float lean=Math.Clamp(Angle(Forward,Heading)*2.2f,-1,1)*Math.Min(1,Speed/320);
        Bank+=(lean-Bank)*(1-MathF.Exp(-dt*13));
        Position+=Forward*Speed*dt;
        World.Center(Position);
        Coast();
    }

    static float Angle(Vector2 a,Vector2 b)=>MathF.Atan2(a.X*b.Y-a.Y*b.X,Vector2.Dot(a,b));
    static Vector2 Rotate(Vector2 v,float angle)
    {
        var (s,c)=MathF.SinCos(angle);
        return Vector2.Normalize(new(v.X*c-v.Y*s,v.Y*c+v.X*s));
    }

    void Coast()
    {
        foreach (var p in World.Islands)
        {
            var rel=Position-p.Position;
            if (rel.LengthSquared()>MathF.Pow(p.Radius+145,2)) continue;
            if (p.Kind==PlaceKind.Whirlpool)
            {
                if (eddy<=0 && Speed>160 && rel.Length()<p.Radius+75)
                {
                    Speed=Math.Max(Speed,cruise+390);
                    burst=.19f;
                    Boost=1;
                    eddy=1.6f;
                }
                continue;
            }
            var normal=OceanWorld.Unit(rel,Forward);
            float depth=p.Radius+54-rel.Length();
            if (p.Shape is { } island && !island.Overlap(rel,54,out normal,out depth)) continue;
            if (depth<=0) continue;
            Position+=normal*depth;
            float inward=-Vector2.Dot(Forward,normal);
            if (inward<=0) continue;
            float hit=inward*Speed;
            var tangent=new Vector2(-normal.Y,normal.X);
            if (Vector2.Dot(tangent,Forward)<0) tangent=-tangent;
            Forward=Heading=Vector2.Normalize(tangent+normal*(.08f+.28f*inward));
            Speed*=1-.52f*inward*inward;
            if (hit>190)
            {
                Impact=Math.Max(Impact,Math.Min(1,hit/560));
                Boost=burst=0;
            }
        }
    }
}
