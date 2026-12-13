using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class ShoreEffects
{
    static readonly Color Ruby = new("ff244a"), Shade = new("670e40");
    void CounterMark(Shore shore)
    {
        float wait = shore.CounterIn;
        if (wait>.55f) return;
        var p = Point(shore.Position,.29f);
        bool ready = wait<=0;
        float close = 1-Mathf.SmoothStep(0, Shore.BraceLead, wait);
        float gap = .32f+.43f*wait/.55f;
        if (ready)
        {
            paint.Arc(p,.31f,0,Mathf.Tau,.043f,Navy,32);
            paint.Arc(p,.31f,0,Mathf.Tau,.024f,Pearl,32);
        }
        p += GetViewport().GetCamera3D().GlobalBasis.Z * 3.5f;
        for (int side=-1;side<=1;side+=2)
        {
            var axis=Vector3.Right*side;
            var tip=p+axis*gap;
            for (int sign=-1;sign<=1;sign+=2)
            {
                var wing=Vector3.Back*((.138f+.042f*close)*sign);
                var end=tip+axis*.128f+wing;
                paint.Ribbon(tip-axis*.02f,end,.058f,.037f,Navy);
                paint.Ribbon(tip,end,.034f+.012f*close,.014f+.012f*close,ready ? Gold : Pearl);
                if (wait>Shore.BraceLead) continue;
                var tail=tip+axis*.32f;
                paint.Triangle(tip,end,tail,Navy);
                paint.Triangle(tip+axis*.025f,end-wing*.28f,tail-axis*.043f,ready ? Gold : Pearl);
                paint.Triangle(tip+axis*.025f,end-wing*.68f,tail-axis*.118f,Pearl);
            }
        }
    }

    void Warnings(List<AttackCue> cues,float y)
    {
        foreach (var cue in cues)
        {
            bool later = cues.Exists(first=>first.Owner==cue.Owner && first.Remaining+.1f<cue.Remaining);
            Warn(cue,y,later);
        }
    }
    void Warn(AttackCue cue, float y,bool later)
    {
        var p = Point(cue.Position, y);
        float r = cue.Radius * .01f, length = cue.Length * .01f, t = cue.Progress;
        var fill = new Color(Shade, .24f + t * .15f);
        var heat = new Color(Ruby, .18f + .18f * t);
        var rim = Ruby.Lerp(new("ffba58"), Mathf.SmoothStep(.74f, 1, t));
        var front = new Color(Pearl, .58f + .42f * t);
        if (later)
        {
            fill.A = .1f;
            heat.A = .08f;
            front.A = .23f;
            rim = new(Ruby,.45f);
        }
        void Edge(Vector3 a, Vector3 b)
        {
            if (!later) paint.Ribbon(a,b,.042f,.042f,Shade);
            paint.Ribbon(a,b,.021f,.021f,rim);
        }
        if (cue.Shape == CueShape.Lane)
        {
            var forward = new Vector3(cue.Direction.X,0,cue.Direction.Y);
            var side = new Vector3(-forward.Z,0,forward.X) * r;
            var end = p + forward * length;
            var line = p.Lerp(end, t);
            paint.Ribbon(p,end,r,r,fill);
            paint.Ribbon(p,line,r,r,heat);
            Edge(p-side,end-side);
            Edge(p+side,end+side);
            Edge(end-side,end+side);
            Edge(p-side,p+side);
            for (float d = .29f; d < length; d += .68f)
            {
                var at = p + forward * d;
                var tip = at + forward * .21f;
                paint.Ribbon(at-side*.43f,tip,.024f,.036f,rim);
                paint.Ribbon(at+side*.43f,tip,.024f,.036f,rim);
            }
            paint.Ribbon(line-side,line+side,.025f,.025f,front);
            return;
        }
        float inside = cue.Shape == CueShape.Ring ? length : 0;
        float angle = Mathf.Atan2(cue.Direction.Y, cue.Direction.X);
        bool fan = cue.Shape == CueShape.Fan;
        float start = fan ? angle - cue.HalfAngle : 0;
        float span = fan ? cue.HalfAngle * 2 : Mathf.Tau;
        float radius = Mathf.Lerp(inside,r,t);
        int count = fan ? 22 : r < 3 ? 40 : 56;
        for (int i = 0; i < count; i++)
        {
            var a = Polar(start + span*i/count,1);
            var b = Polar(start + span*(i+1)/count,1);
            void Band(float low, float high, Color tint)
            {
                paint.Triangle(p+a*low,p+a*high,p+b*high,tint);
                if (low > 0) paint.Triangle(p+a*low,p+b*high,p+b*low,tint);
            }
            Band(inside,r,fill);
            Band(inside,radius,heat);
            Edge(p+a*r,p+b*r);
            if (inside > 0) Edge(p+a*inside,p+b*inside);
            paint.Ribbon(p+a*radius,p+b*radius,.034f,.034f,front);
            if (i % 4 == 1)
                paint.Triangle(p+a*(r-.134f),p+a*r,p+b*.33f*r+a*.67f*r,rim);
        }
        if (fan)
        {
            Edge(p,p+Polar(start,r));
            Edge(p,p+Polar(start+span,r));
        }
    }
    void Impact(GameEvent ev, float t, float height)
    {
        var p = Point(ev.Position, height);
        float radius = ev.Value * .01f;
        var end = Point(ev.End,height);
        var tint = new Color(Ruby,.94f*(1-t));
        if (ev.Kind == "note")
        {
            paint.Arc(p,radius * (.74f+t*.26f),0,Mathf.Tau,.086f*(1-t),tint,48);
            paint.Arc(p,radius,0,Mathf.Tau,.031f,new(Pearl,1-t),48);
        }
        else if (ev.HalfAngle == 0)
        {
            var d = end-p;
            for (int i = -2; i <= 2; i++)
            {
                var offset = new Vector3(-d.Z,0,d.X).Normalized() * (i*.4f*radius);
                paint.Ribbon(p+offset+d*t,end+offset,.009f,.06f,i==0 ? new(Pearl,1-t) : tint);
            }
        }
        else
        {
            float angle = Mathf.Atan2(end.Z-p.Z,end.X-p.X);
            float spread = ev.HalfAngle;
            float edge = radius*(1-.21f*Mathf.Pow(1-t,4));
            float thickness = .14f*(1-t);
            for (int i=0;i<24;i++)
            {
                float u=i/24f, v=(i+1)/24f;
                var a=Polar(angle+spread*(2*u-1),1);
                var b=Polar(angle+spread*(2*v-1),1);
                float w=thickness*Mathf.Sin(u*Mathf.Pi), z=thickness*Mathf.Sin(v*Mathf.Pi);
                paint.Ribbon(p+a*edge,p+b*edge,w,z,tint);
                paint.Ribbon(p+a*(edge+w*.45f),p+b*(edge+z*.45f),w*.38f,z*.38f,new(Pearl,1-t));
                if (i%3!=0) continue;
                float r = edge*(.89f-.075f*Mathf.Cos(i*4));
                var tip=p+a*r;
                paint.Ribbon(tip-a*(.51f*(1-t)),tip,.003f,.044f,new(Gold,1-t));
            }
        }
    }
}
