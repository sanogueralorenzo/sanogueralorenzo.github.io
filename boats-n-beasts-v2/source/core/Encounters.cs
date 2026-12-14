using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Formation { Jaws, Bloom, Hunt, Blockade, Crossfire, Maelstrom }

public sealed partial class Survival
{
    static readonly int[] Beats=[15,32,49,67,83,101,113,128,145,161,174,186,198,213,225,236,247,258,270,280,286,291,297];
    readonly Formation[] encounters=Arrange(seed);
    int beat;
    float started=-10,drift,tail,approach,gap;
    Vector2 origin;
    public Formation Pattern {get;private set;}
    public float SinceStart=>Time-started;
    public Vector2 Course {get;private set;}
    public Vector2 Opening=>origin+Side(Course)*(drift*(SinceStart-1.2f));
    public bool Passage=>SinceStart<2.3f && Pattern!=Formation.Hunt;
    public int Escapes {get;private set;}
    bool clean;
    public float Rear=>tail-approach*SinceStart;

    static Formation[] Arrange(uint seed)
    {
        var random=new SeedRandom(seed^0xc6a4a793u);
        Formation[] waves=[
            Formation.Jaws,Formation.Bloom,Formation.Hunt,
            Formation.Blockade,Formation.Jaws,Formation.Hunt,Formation.Bloom,
            Formation.Hunt,Formation.Blockade,Formation.Bloom,Formation.Jaws,
            Formation.Crossfire,Formation.Hunt,Formation.Blockade,Formation.Crossfire,Formation.Bloom,
            Formation.Maelstrom,Formation.Crossfire,Formation.Hunt,Formation.Blockade,
            Formation.Jaws,Formation.Crossfire,Formation.Maelstrom
        ];
        void Shuffle(int start,int end)
        {
            for(int i=end;i>start;i--)
            {
                int j=start+random.Index(i-start+1);
                (waves[i],waves[j])=(waves[j],waves[i]);
            }
        }
        Shuffle(4,6);
        Shuffle(7,10);
        Shuffle(12,15);
        Shuffle(17,19);
        return waves;
    }

    Maneuver Direct(Sailing boat)
    {
        if (beat<Beats.Length && Time>=Beats[beat])
        {
            started=Time;
            Pattern=encounters[beat++];
            if (Pattern==Formation.Hunt || !FindCourse(boat)) Pursuit(boat);
            else Banks(boat);
            nextPack=Time+(Passage?2.45f:1.25f);
            return Maneuver.Rush;
        }
        if (Passage && clean)
        {
            var delta=boat.Position-Opening;
            float along=Vector2.Dot(delta,Course);
            if (along+approach*SinceStart>1300 && Math.Abs(Vector2.Dot(delta,Side(Course)))>gap-112)
                clean=false;
            if (clean && along>Rear)
            {
                clean=false;
                if (boat.Speed<=650) return Maneuver.None;
                Escapes++;
                return Maneuver.Escape|Mend(3);
            }
        }
        float until=beat<Beats.Length ? Beats[beat]-Time : Remaining;
        if (until>1.9f && Time>=nextPack && Remaining>1) SendPack(boat);
        if (until>2.6f && !Passage && Time>=nextSerpent && LaunchSerpent(boat)) return Maneuver.Warning;
        return Maneuver.None;
    }

    bool FindCourse(Sailing boat)
    {
        origin=boat.Position;
        bool fleet=Pattern is Formation.Crossfire or Formation.Blockade;
        drift=(rng.Index(2)*2-1)*(fleet?225:Pattern==Formation.Maelstrom?170:90);
        gap=(fleet?476:425)-Tide*20;
        approach=Pattern==Formation.Bloom?92:515+Tide*34;
        var forward=boat.Forward;
        var across=Side(forward)*(rng.Index(2)*2-1);
        float angle=rng.Range(.56f,.72f);
        for(int i=0;i<6;i++)
        {
            var (s,c)=MathF.SinCos(angle+i/2*.37f);
            Course=forward*c+across*(i%2==0?s:-s);
            bool clear=true;
            foreach(ref readonly var enemy in Pack)
            {
                if (enemy.Kind!=Beast.Jelly) continue;
                var offset=enemy.At-origin;
                float ahead=Vector2.Dot(offset,Course);
                if (ahead<140 || ahead>2400) continue;
                var future=offset+enemy.Heading*(enemy.Speed*ahead/1220);
                if (Math.Abs(Vector2.Dot(future,Side(Course)))<225) clear=false;
            }
            if (!clear) continue;
            for(float distance=140;distance<=2330;distance+=85)
            {
                float lateral=drift*(distance/1220-1.2f)*Math.Min(1,distance/850);
                var at=origin+Course*distance+Side(Course)*lateral;
                if (!Blocked(boat.World,at,distance<370?84:186,true)) continue;
                clear=false;
                break;
            }
            if (clear) return true;
        }
        return false;
    }

    void Pursuit(Sailing boat)
    {
        Pattern=Formation.Hunt;
        var forward=boat.Forward;
        for(int i=0;i<12+Tide*4;i++)
        {
            float flank=(i%2==0?1:-1)*(185+i%6*87);
            var at=boat.Position-forward*(1120+i*38)+Side(forward)*flank;
            Add(boat,Beast.Shark,at,forward,Math.Max(1180,boat.Speed)+rng.Range(115,265),hunter:true);
        }
    }

    void Banks(Sailing boat)
    {
        clean=true;
        var side=Side(Course);
        bool fleet=Pattern is Formation.Crossfire or Formation.Blockade;
        bool storm=Pattern==Formation.Maelstrom;
        int rows=storm?12:Pattern==Formation.Bloom?3:fleet?4:4+Tide/2;
        for(int row=0;row<rows;row++)
        {
            bool rear=row>=rows/2;
            var kind=Pattern switch
            {
                Formation.Bloom=>Beast.Jelly,
                Formation.Blockade=>Beast.Phantom,
                Formation.Crossfire when rear=>Beast.Phantom,
                Formation.Maelstrom when row%5==3=>Beast.Phantom,
                _=>Beast.Shark
            };
            int lanes=kind==Beast.Phantom?7:storm?10:8+Tide;

            float depth=storm ? 1490+row*118+(rear?430:0)
                : kind==Beast.Jelly ? 1320+row*530 : 1420+row*174+(rear?830:0);
            tail=depth+95;
            float flank=Pattern==Formation.Crossfire && rear ? 260 : 0;
            for(int bank=-1;bank<=1;bank+=2)
            for(int lane=0;lane<lanes;lane++)
            {
                float x=gap+flank*1.65f+lane*(kind==Beast.Phantom?224:storm?128:163)+rng.Range(-18,18);
                float y=depth+lane*29+rng.Range(-32,32);
                var at=Opening+Course*y+side*(bank*x);
                var velocity=side*(drift-bank*flank)-Course*approach;
                Add(boat,kind,at,Vector2.Normalize(velocity),velocity.Length(),hold:2.45f);
            }
        }
    }
}
