using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class ShoreEffects
{
    static readonly Color Ruby = new("ff244a"), Shade = new("670e40");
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
        else if ((end - p).Length() > radius + .01f)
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
            for (int i = 0; i < 4; i++)
                paint.Arc(p+Vector3.Up*.04f*i,radius*(1-.114f*i),angle-1+t,.96f,.073f*(1-t),i==0 ? new(Pearl,1-t) : tint);
        }
    }
}
