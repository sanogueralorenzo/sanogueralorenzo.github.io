using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Voice { Gold, Harmony, Drum, Ribbon, Pearl }
public readonly record struct Note(Vector2 At, int Beat, Voice Voice, int Fork = 0);
public readonly record struct Pickup(Vector2 At, int Beat, Voice Voice, bool Perfect, int Points);
public sealed partial class Regatta
{
    public const float Beat = 60f/128, Duration = 192*Beat;
    public readonly List<Note> Notes = new();
    public readonly List<Pickup> Hits = new();
    public int Chain, BestChain, Score, Collected, Pearls, Perfect, Ribbons;
    public Voice Part;
    public float Flash, Miss, Surge;
    int next = 1, held;
    readonly uint seed;
    int missed;
    public float Radius => (Rig==0 ? 71 : 59)+Speed*.04f;
    public bool UnderArch => Notes.Count>0 && Target.Fork==1 && Target.Beat>8;
    public Note Target
    {
        get
        {
            var best = Notes[0];
            for (int i=1;i<Notes.Count && Notes[i].Beat==best.Beat;i++)
                if (Vector2.DistanceSquared(Position,Notes[i].At)<Vector2.DistanceSquared(Position,best.At)) best=Notes[i];
            return best;
        }
    }
    static Vector2 Rotate(Vector2 v,float a) => new(v.X*MathF.Cos(a)-v.Y*MathF.Sin(a),v.X*MathF.Sin(a)+v.Y*MathF.Cos(a));
    void Chart()
    {
        int b=Notes.Count==0 ? next : Notes[^1].Beat+1;
        var origin=Notes.Count==0 ? Position : Notes[^1].At;
        var tangent=Notes.Count==0 ? Forward : OceanWorld.Unit(origin-(Notes.Count==1?Position:Notes[^2].At),Forward);
        if (Notes.Count>0 && Notes[^1].Fork!=0) return;
        for (;b<next+6 && b<192;b++)
        {
            float t=Notes.Count==0 ? Math.Clamp(b*Beat-Time,.18f,Beat*1.3f) : Beat;
            float forecast=BaseSpeed(Math.Min(1,Power+(b-next)*.023f));
            float distance=t*(forecast+(Speed-forecast)*MathF.Exp(-2.8f*(b*Beat-Time)));
            int phase=b%16;
            bool fork=phase==8 && b<184;
            float bend=b<6 ? 0 : .36f*MathF.Sin(b*.64f+seed%31);
            if (phase>=10 && phase<=14) bend=Part switch {Voice.Harmony=>-.34f,Voice.Drum=>.23f,_=>.16f};
            if (phase is 3 or 4 or 5 && b>16) bend=(b/16%2==0 ? -1:1)*.33f;
            var direction=Rotate(tangent,bend);
            Vector2 Pick(Vector2 dir)
            {
                for(int i=0;i<=18;i++)
                {
                    var trial=origin+Rotate(dir,((i+1)/2)*(i%2==0?-.32f:.32f))*distance;
                    if (World.Clear(origin,trial)) return trial;
                }
                return origin+dir*distance;
            }
            var point=Pick(direction);
            if (fork)
            {
                Notes.Add(new(point,b,Voice.Gold,1));
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var side=Pick(Rotate(direction,sign*.86f));
                    if (!Notes.Any(n=>n.Beat==b && Vector2.DistanceSquared(n.At,side)<MathF.Pow(distance*.63f,2)))
                        Notes.Add(new(side,b,sign<0 ? Voice.Harmony : Voice.Drum,sign<0 ? 2 : 3));
                }
                return;
            }
            var type=phase switch
            {
                3 or 4 or 5 when b>16=>Voice.Ribbon,
                14 when Part==Voice.Harmony=>Voice.Pearl,
                0 or 15=>Voice.Drum,
                6=>Voice.Harmony,
                _=>Part
            };
            Notes.Add(new(point,b,type));
            tangent=OceanWorld.Unit(point-origin,direction);
            origin=point;
        }
    }
    void Collect()
    {
        if (Notes.Count==0) return;
        var note=Target;
        float due=note.Beat*Beat-Time;
        float radius=Radius;
        var delta=note.At-Position;
        float distance=delta.Length();
        if (due>0 || due>-.13f && distance>radius) return;
        if (distance<=radius)
        {
            bool perfect=distance<radius*.61f && due>-.07f;
            missed=0;
            if (perfect) Perfect++;
            Collected++;
            BestChain=Math.Max(BestChain,++Chain);
            Power=Math.Min(1,Power+(perfect?.034f:.025f));
            Flash=1;
            if (note.Fork!=0)
            {
                Part=note.Voice;
                Announce(Part switch { Voice.Harmony=>"Pearl passage",Voice.Drum=>"Drum rush",_=>"Melody" });
            }
            if (UnderArch && perfect) { Surge=.76f; Announce("Arch sprint"); }
            if (note.Voice==Voice.Pearl) Pearls++;
            if (note.Voice==Voice.Drum) Surge=Math.Max(Surge,.31f);
            held=note.Voice==Voice.Ribbon ? held+1 : 0;
            if (held==3)
            {
                Ribbons++;
                Surge=.72f;
                if (Flight>.1f) { Score+=450; Announce("Wave rider"); }
                else { airborne=.62f; Announce("Ribbon surge"); }
            }
            int points=(perfect?150:100)*(1+Math.Min(5,Chain/8))+(held==3?500:0)+(note.Voice==Voice.Pearl?900:0);
            Score+=points;
            Hits.Add(new(note.At,note.Beat,note.Voice,perfect,points));
            if (note.Fork!=0) Notes.Clear();
            else Notes.RemoveAt(0);
        }
        else
        {
            Chain=held=0;
            Power=Math.Max(0,Power-.064f);
            Miss=1;
            if (++missed>=2 || note.Fork!=0 || Vector2.Dot(Forward,delta)<-radius || distance>Speed*.48f)
            {
                Notes.Clear();
                missed=0;
            }
            else Notes.RemoveAt(0);
        }
        next++;
        Chart();
    }
}
