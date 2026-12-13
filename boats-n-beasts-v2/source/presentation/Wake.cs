using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    readonly record struct Foam(V2 Position,V2 Side,float Birth,float Width);
    readonly List<Foam> trail=new();
    readonly List<(Pickup Hit,float At)> bursts=new();
    static Color Tint(Voice type)=>type switch
    {
        Voice.Ribbon=>Mint, Voice.Harmony=>new("64caff"),Voice.Drum=>Red,Voice.Pearl=>new("ffc1ff"),_=>Gold
    };
    void ResetSpray()
    {
        trail.Clear();
        bursts.Clear();
    }
    void Spray(float dt)
    {
        foreach(var hit in race.Hits) bursts.Add((hit,race.Time));
        bursts.RemoveAll(b=>race.Time-b.At>.54f);
        if(countdown>0 || dt<=0) return;
        trail.RemoveAll(f=>race.Time-f.Birth>1.39f);
        var forward=race.Forward;
        if (trail.Count==0 || race.Time-trail[^1].Birth>=.011f)
            trail.Add(new(race.Position-forward*75,new(-forward.Y,forward.X),race.Time,30+race.Power*13+race.Spray*25));
    }
    void Whitewater()
    {
        Color color=Tint(race.Part);
        Vector2 l=default,r=default;
        for(int i=0;i<trail.Count;i++)
        {
            var point=trail[i];
            float age=race.Time-point.Birth;
            float fade=MathF.Pow(1-age/1.4f,1.65f);
            var spread=point.Side*(point.Width+age*(95+race.Power*57));
            var a=sea.Project(point.Position+spread);
            var b=sea.Project(point.Position-spread);
            if(i>0)
            {
                for(int lane=1;lane<=3;lane++)
                {
                    float t=lane*.25f;
                    DrawLine(a.Lerp(b,t),l.Lerp(r,t),new Color(Mint,.38f*fade),lane==2 ? 6:2,true);
                }
                DrawLine(l,a,new Color(color,.28f*fade),11,true);
                DrawLine(r,b,new Color(color,.28f*fade),11,true);
                DrawLine(l,a,new Color(Cream,fade),3,true);
                DrawLine(r,b,new Color(Cream,fade),3,true);
                float sparkle=Mathf.Sin(point.Birth*123);
                DrawCircle(a+(a-b)*(.048f*sparkle),1.8f+sparkle,new Color(Cream,fade));
                DrawCircle(b+(a-b)*(.079f*sparkle),2.7f-sparkle,new Color(Mint,fade));
            }
            l=a;r=b;
        }
        if (still) return;
        float drive=Mathf.SmoothStep(.44f,1,race.Power)+race.Surge*.51f;
        if (drive<=0) return;
        Vector2 direction=NauticalPalette.G(race.Forward);
        for(int i=0;i<60;i++)
        {
            var edge=Vector2.FromAngle(i*2.4f);
            var p=new Vector2(720,450)+edge*new Vector2(736,478)-direction*((sea.Clock*1150+i*111)%250-125);
            DrawLine(p,p+direction*(drive*(42+i%7*15)),new Color(Cream,drive*.19f),1+i%2,true);
        }
    }
    void Bursts()
    {
        foreach(var (hit,time) in bursts)
        {
            float age=(race.Time-time)/.54f;
            var c=sea.Project(hit.At);
            var color=Tint(hit.Voice);
            DrawArc(c,22+age*102,0,Mathf.Tau,48,new Color(color,.84f*(1-age)),3,true);
            for(int i=0;i<11;i++)
            {
                var dir=Vector2.FromAngle(i*2.4f);
                var star=c+dir*(22+MathF.Sqrt(age)*(61+i*5))-Vector2.Down*(age*65);
                Diamond(star,Math.Max(.1f,8*(1-age)),i%2==0 ? color:Cream);
            }
        }
    }
    void Glyph(Vector2 p,Voice type,float scale,float alpha)
    {
        Color color=new(Tint(type),alpha);
        var glow=new Color(color,alpha*.076f);
        for(int i=1;i<=5;i++) DrawCircle(p,scale*(20+i*6),glow);
        DrawCircle(p,scale*26,new Color(Ink,.84f*alpha),true,-1,true);
        DrawArc(p,scale*26,0,Mathf.Tau,46,color,scale*2.3f,true);
        void Stroke(float x,float y,float x2,float y2,float width)=>DrawLine(p+new Vector2(x,y)*scale,p+new Vector2(x2,y2)*scale,color,scale*width,true);
        void NoteHead(float x,float y)
        {
            var at=p+new Vector2(x,y)*scale;
            DrawCircle(at,5.8f*scale,color,true,-1,true);
            DrawCircle(at+new Vector2(2,-1)*scale,5.2f*scale,color,true,-1,true);
            Stroke(x+6,y,x+6,-13,3.3f);
        }
        switch(type)
        {
            case Voice.Pearl:
                Diamond(p,17,color); Diamond(p,8,Cream);break;
            case Voice.Harmony:
                NoteHead(-12,11);NoteHead(3,7); Stroke(-6,-11,9,-14,5);break;
            case Voice.Drum:
                Stroke(-9,15,5,-3,5);Stroke(5,-3,-6,-3,5);Stroke(-6,-3,10,-16,5);break;
            default:
                NoteHead(-6,10);Stroke(0,-13,10,-7,5);Stroke(10,-7,11,-1,3);break;
        }
    }
    void PathNotes()
    {
        var start=sea.Project(race.Position);
        foreach(var note in race.Notes)
        {
            var p=sea.Project(note.At);
            var line=p-start;
            float len=line.Length();
            if (note.Voice==Voice.Ribbon && len>100)
            {
                var a=start+line.Normalized()*65;
                DrawLine(a,p,new Color(Mint,.24f),20,true);
                DrawLine(a,p,new Color(Mint,.7f),4,true);
            }
            else if(len>96)
                for(float d=63;d<len-36;d+=19)
                    DrawCircle(start+line*(d/len),2.6f,new Color(Tint(note.Voice),.74f));
            if (note.Fork==0) start=p;
        }
        foreach(var n in race.Notes)
        {
            var p=sea.Project(n.At);
            float beats=n.Beat-race.Time/Regatta.Beat;
            if (n.Voice==Voice.Ribbon && n.Beat%16==5 && beats<3.2f)
            {
                var path=race.Notes.FirstOrDefault(v=>v.Beat==n.Beat-1);
                var heading=(p-sea.Project(path.Beat==0?race.Position:path.At)).Normalized();
                var lateral=heading.Orthogonal();
                var last=p+lateral*-92;
                for(int j=-8;j<=8;j++)
                {
                    var crest=p+lateral*(j*11)+heading*(22-.34f*j*j+3*Mathf.Sin(j*1.3f+race.Time*6));
                    DrawLine(last,crest,new Color(Mint,.45f),15,true);
                    DrawLine(last,crest,Cream,3,true);
                    last=crest;
                }
            }
            if (beats>5.8f) continue;
            float alpha=Math.Clamp(1.4f-beats*.16f,.36f,1);
            if (beats<1.2f)
            {
                var center=sea.Project(race.Position);
                if (!Canvas.Grow(-45).HasPoint(p))
                {
                    var d=(p-center).Normalized();
                    var arrow=center+d*164;
                    var side=d.Orthogonal()*11;
                    DrawColoredPolygon([arrow+side,arrow-side,arrow+d*23],Gold);
                }
                DrawArc(p,31+Math.Max(0,beats)*44,0,Mathf.Tau,50,new Color(Tint(n.Voice),.82f),2.4f,true);
            }
            Glyph(p,n.Voice,(beats<1.2f ? 1.09f:.86f)+race.Flash*.07f,alpha);
        }
    }
    void RaceHud()
    {
        Whitewater();
        Bursts();
        if (race.Thunder>0)
        {
            var pos=sea.Project(race.Strike);
            float radius=pos.DistanceTo(sea.Project(race.Strike+V2.UnitX*141));
            DrawCircle(pos,radius,new Color(Red,race.Thunder*.34f));
            DrawArc(pos,radius,0,Mathf.Tau,64,Red,3,true);
            DrawArc(pos,radius*(1-race.Thunder),0,Mathf.Tau,60,Cream,3,true);
            Text("JUMP",pos.X,pos.Y-60,19,Cream,body,true);
        }
        PathNotes();
        if(countdown>0)
        {
            Text("WASD to steer    ·    Space to drift    ·    F to jump",720,765,26,Cream,body,true);
            Text($"{Mathf.CeilToInt(countdown/Regatta.Beat)}",720,303,106,Gold,number,true);
        }
        Plate(new(39,38,256,80),new Color(Ink,.85f),new Color(Gold,.57f));
        Text($"{race.Score:N0}",167,78,41,Cream,number);
        Plate(new(634,29,172,93),new Color(Ink,.78f),new Color(Gold,.31f));
        int left=(int)MathF.Ceiling(Regatta.Duration-race.Time);
        Text($"{left/60}:{left%60:00}",720,63,34,Cream,number,true);
        for (int i=0;i<4;i++) Diamond(new(684+i*24,106),i==(int)(race.Time/Regatta.Beat)%4?10:5,i==(int)(race.Time/Regatta.Beat)%4?Gold:Dim);
        Text($"{race.Chain}×",1282,76,(int)(54+race.Flash*10),race.Miss>0?Red:Gold,number,true);
        Text("C H A I N",1282,128,16,Cream,body,true);
        Plate(new(37,749,255,122),new Color(Ink,.72f),new Color(Mint,.24f));
        float speed=countdown>0?0:race.Speed*.19438f;
        Text($"{speed:0}",121,797,56,Cream,number,true);
        Text("KNOTS",226,809,18,Cream,body,true);
        DrawLine(new(62,849),new(265,849),Ink,8);
        DrawLine(new(62,849),new(63+race.Power*202,849),race.Surge>0?Red:Mint,6);
        string hint=race switch
        {
            { Drift:>.15f }=>"Release to surge",
            { EventLife:>0 }=>race.Event,
            { Thunder:>0 }=>"Jump the storm",
            { Time:>64 and <67 }=>"Outrun the Leviathan",
            { Time:>14 and <17 }=>"Beat the ghost sail",
            { Time:>2 and <4 }=>"Choose a color",
            { Time:>7 and <9 }=>"Follow the green ribbon",
            _=>""
        };
        if(hint!="") Text(hint,720,794,27,Cream,body,true);
        if (race.Chase) Text($"Leviathan   {race.Gap/10:0} m",1254,830,23,Gold,body,true);
        else if(race.Time>14) Text($"Ghost   {race.Lead/10:+0;-0;0} m",1254,830,23,Mint,body,true);
        if (race.Flash>.1f && bursts.Count>0)
        {
            var hit=bursts[^1].Hit;
            var pos=sea.Project(race.Position);
            Text(hit.Perfect?$"Perfect   +{hit.Points}":$"+{hit.Points}",pos.X,pos.Y+104-race.Flash*14,21,hit.Perfect?Gold:Cream,body,true);
        }
    }
}
