using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class ShoreEffects : Node3D
{
    static readonly Color Gold = new("ffce4e"), Pearl = new("fff5cc"), Foam = new("6affed"), Red = new("ff4737"), Navy = new("271933");
    readonly List<(GameEvent Ev, float At, float Life)> sparks = new();
    EffectsGeometry paint = null!;
    float time;
    public override void _Ready()
    {
        paint = new(this,true);
        foreach (var island in Itinerary.Islands)
            AddChild(fish[island.Style] = SalvageArt.Fish(island.Style));
    }
    public void Reset() => sparks.Clear();
    public void Play(GameEvent ev)
    {
        if (ev.Kind=="catch") reeled = time;
        float life = ev.Kind switch
        {
            "burrow" or "rise" => .72f,
            "counter" or "echo" => .32f,
            "swipe" or "note" => .27f,
            "slam" or "bloomExplosion" or "tide" or "tidalWave" or "riposte" => .42f,
            "slash" or "lightning" or "dash" => .23f,
            "kill" or "bell" or "relic" or "fitted" or "buried" or "hoard" => .85f,
            "hit" or "ember" => .27f,
            _ => 0
        };
        if (life > 0) sparks.Add((ev, time, life));
    }
    static Vector3 Point(V2 p, float y = .235f) => NativeStage3D.Point(p, y);
    static Vector3 Polar(float a, float r) => new(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
    void Disc(Vector3 p, float radius, Color tint)
    {
        for (int i = 0; i < 36; i++) paint.Triangle(p, p + Polar(i * Mathf.Tau / 36, radius), p + Polar((i+1) * Mathf.Tau / 36, radius), tint);
    }
    void Mark(Vector3 p, Color color)
    {
        for (int i = 0; i < 4; i++) paint.Arc(p, .47f + .04f * Mathf.Sin(time * 4), time + i * Mathf.Pi / 2, 1.15f, .022f, color);
        for (int i = 0; i < 10; i++)
        {
            float t = (time * .64f + i * .1f) % 1;
            var a = p + Polar(i * 2.4f + time, .3f) + Vector3.Up * t * 1.2f;
            paint.Ribbon(a, a + Vector3.Up * .10f + Vector3.Right * .02f, .023f, 0, new(color, 1-t));
        }
    }
    void Answer(Voyage v)
    {
        var from = v.ReplyFrom;
        for (int i=0;i<StartingArea.Chimes.Length;i++)
        {
            var to = StartingArea.Chimes[i];
            float t = v.ReplyAge/.48f-i;
            if (t < 0) break;
            if (t <= 1)
            {
                for (int j=0;j<12;j++)
                {
                    float f = t-j*.023f;
                    if (f < 0) break;
                    var spark = Point(V2.Lerp(from,to,f),.1f+.29f*Mathf.Sin(f*Mathf.Pi));
                    Disc(spark,.093f-j*.007f,j<3 ? Pearl : Gold);
                }
            }
            var p = Point(to,.074f);
            if (t >= 1 && t < 4)
                paint.Arc(p,.22f+(t-1)*.56f,0,Mathf.Tau,.036f,new(Gold,(4-t)/3),48);
            if (t >= 1 && v.Position.X < to.X+180)
            {
                var tip = p+Vector3.Up*.48f;
                for (int j=0;j<6;j++)
                {
                    var a = p+Vector3.Up*.22f+Polar(j*Mathf.Tau/6,.117f);
                    var b = p+Vector3.Up*.22f+Polar((j+1)*Mathf.Tau/6,.117f);
                    paint.Triangle(p,a,b,Gold);
                    paint.Triangle(tip,a,b,j%2==0 ? Pearl : Gold);
                }
                paint.Arc(p,.27f,0,Mathf.Tau,.018f,Gold);
            }
            from = to;
        }
    }
    public void Sync(Voyage v, float clock, float finale, bool still)
    {
        time = clock;
        paint.Begin();
        var shore = v.Beach;
        if (shore != null && (shore.Fishing || shore.Caught && time-reeled<1.45f))
            Angling(v.Island.Style,shore,still);
        else if (shown != null)
        {
            shown.Visible = false;
            shown = null;
        }
        if (shore == null)
        {
            Position = Vector3.Zero;
            if (v.Stage == 0 && v.Answered && !v.SeaClear) Answer(v);
            Warnings(v.Warnings,.066f);
            foreach (var lantern in v.Lanterns) Mark(Point(lantern,.078f), Gold);
            if (v.Skiff is { } pip && v.Stage == 2 && v.PipTarget.HasValue)
            {
                var at = Point(pip,.071f);
                if (v.Cover >= 1)
                {
                    paint.Arc(at,.75f,0,Mathf.Tau,.036f,Navy,40);
                    paint.Arc(at,.75f,0,Mathf.Tau,.019f,Gold,40);
                }
                else
                {
                    float radius = Voyage.EscortRadius * .01f;
                    for (int i=0;i<24;i++)
                        paint.Arc(at,radius,i*Mathf.Tau/24,.215f,.022f,new(Foam,.72f),5);
                    paint.Arc(at,radius-.064f,-Mathf.Pi/2,Mathf.Tau*v.Cover,.037f,Gold,72);
                }
            }
            if (v.Choosing)
            {
                Mark(Point(Itinerary.Village, .05f), Foam);
                Mark(Point(Itinerary.Wreck, .05f), Gold);
            }
            else if (v.SeaClear) Mark(Point(v.Dock, .05f), Gold);
        }
        else
        {
            Land(v,shore);
            if (finale>0) LastLight(finale);
        }
        if (v.CompassGuard > 0 && v.Mode is VoyageMode.Sailing or VoyageMode.Ashore)
            Compass(shore == null ? Point(v.Position,.1f) : Point(shore.Position,.28f),
                shore == null ? 1.19f : .72f, v.CompassGuard/Voyage.RescueDuration, still);
        Sparks(shore == null,v.Gift);
        if (shore is { Exploring:false }) CounterMark(shore);
        paint.End();
    }

    void Compass(Vector3 center, float radius, float remaining, bool still)
    {
        float rise = still ? 1 : Mathf.SmoothStep(0,.14f,1-remaining);
        float turn = (1-rise)*Mathf.Pi;
        float r = radius*(.66f+.34f*rise);
        float fade = Mathf.SmoothStep(0,.08f,remaining);
        paint.Arc(center,r,-Mathf.Pi/2,Mathf.Tau,.039f,new(Navy,fade),48);
        paint.Arc(center,r,-Mathf.Pi/2,Mathf.Tau*remaining,.024f,new(Foam,fade),48);
        for (int i=0;i<8;i++)
        {
            var axis = Polar(turn+i*Mathf.Pi/4,1);
            var side = Vector3.Up.Cross(axis)*.085f;
            var p = center+axis*r;
            var tip = p+axis*(i%2==0 ? .32f : .16f);
            paint.Triangle(p-side,tip,p,new(Pearl,fade));
            paint.Triangle(p+side,tip,p,new(Gold,fade));
        }
    }

    void LastLight(float finale)
    {
        var bell=Point(Shore.Beacon);
        void Chime(Vector3 from,float age,Color color)
        {
            if (age<=0 || age>=1) return;
            float wave = Mathf.Sqrt(age);
            paint.Arc(from,2.3f*wave,0,Mathf.Tau,.032f*(1-age),new(color,1-age),64);
            for (int i=0;i<18;i++)
            {
                float angle = i*Mathf.Tau/18;
                var p = from+Polar(angle,1.65f*wave)+Vector3.Up*(.24f+age*(.58f+.34f*Mathf.Sin(17*i)));
                paint.Triangle(p-Vector3.Right*.023f,p+Vector3.Right*.023f,p+Vector3.Up*.117f,new(color,1-age));
            }
        }
        Chime(bell,finale,Pearl);
        Chime(bell,finale-.34f,Pearl);
        Chime(bell,finale-.56f,Pearl);
        Chime(bell+new Vector3(.86f,0,.6f),(finale-1.6f)*.59f,Gold);
    }

    void Land(Voyage v, Shore shore)
    {
        Position = Point(v.Island.Position, shore.Elevation*.01f);
        if (v.Mode == VoyageMode.Ashore)
        {
            var foot = Point(shore.Position);
            if (shore.Searching)
            {
                var at = Point(shore.SearchPoint,.26f+(shore.Map.Height(shore.SearchPoint)-shore.Elevation)*.01f);
                Mark(at,shore.Secret==Secret.Relay ? Foam : Gold);
                if (shore.Secret==Secret.Relay) Mark(foot,Foam);
                if (shore.Secret==Secret.Salvage)
                {
                    for (int i=0;i<3;i++) paint.Arc(at+Vector3.Up*i*.057f,.23f,0,Mathf.Tau,.032f,Pearl);
                    paint.Ribbon(at+Vector3.Up*.09f,Point(shore.Site(Stop.Cache),.34f),.019f,.019f,Gold);
                }
            }
            if (shore.Sliding) return;
            if (shore.Flying)
            {
                var aft = new Vector3(-Mathf.Sin(shore.Heading),0,Mathf.Cos(shore.Heading));
                if (shore.Chorus)
                {
                    for (int i=0;i<3;i++)
                    {
                        Vector3 Echo(float u) => foot+aft*u+Polar(time*4-u*2+i*Mathf.Tau/3,.22f+u*.124f)
                            + Vector3.Up*(.14f+.14f*Mathf.Sin(time*5-u*3+i));
                        for (int j=0;j<24;j++)
                            paint.Ribbon(Echo(j*.17f),Echo((j+1)*.17f),.055f,.048f,new(i==0 ? Gold : Foam,1-j/24f));
                    }
                    paint.Arc(foot,.39f,0,Mathf.Tau,.052f,Pearl);
                }
                else for (int side=-1;side<=1;side+=2)
                {
                    var wing = Vector3.Up.Cross(aft)*side;
                    Vector3 Silk(float u) => foot + aft*(.48f+u*3.3f)
                        + wing*(1.42f+u*(.31f+.12f*Mathf.Sin(time*6-u*8)))
                        + Vector3.Up*(1.04f-.31f*u+.18f*Mathf.Sin(time*3)*side+.09f*Mathf.Sin(time*7-u*11)*u);
                    for (int j=0;j<16;j++)
                    {
                        float t = j/16f;
                        paint.Ribbon(Silk(t),Silk(t+.0625f),.064f*(1-t),.064f*(1-t-.0625f),new(j<5 ? Gold : Pearl,1-t));
                    }
                }
                return;
            }
            if (shore.Climbing) return;
            paint.Arc(foot, .275f, 0, Mathf.Tau, .033f, Navy, 28);
            Disc(foot, .235f, new(Navy, .34f));
            paint.Arc(foot, .266f, 0, Mathf.Tau, .015f, shore.Riposte > 0 ? Pearl : Gold, 28);
            if (shore.Signal is { } signal)
            {
                var at = Point(signal);
                float radius = shore.SignalRadius * .01f;
                var color = v.Risky ? Gold : Foam;
                Mark(at, color);
                paint.Arc(at, radius, 0, Mathf.Tau, .046f, Navy, 64);
                paint.Arc(at, radius, 0, Mathf.Tau, .021f, color, 64);
                if (shore.SignalProgress > 0)
                    paint.Arc(at, radius - .09f, -Mathf.Pi / 2, Mathf.Tau * shore.SignalProgress, .044f, Pearl, 64);
            }
            if (shore.Seeking) Mark(Point(shore.Relic), Gold);
            if (shore.Clear)
            {
                var goal = v.LitHere ? Headlands.Jetty : Shore.Beacon;
                Mark(Point(goal,.235f+(shore.Map.Height(goal)-shore.Elevation)*.01f), Foam);
            }
        }
        if (v.Mode == VoyageMode.Landing) return;
        foreach (var e in shore.Enemies)
        {
            var p = Point(e.Position);
            Disc(p, e.Radius * .009f, new(Navy,.28f));
            if (e.Emerging)
            {
                for (int i=0;i<3;i++) paint.Arc(p,.45f+i*.05f,time*5+i*2.1f,1.9f,.036f,Ruby);
            }
        }
        Warnings(shore.Warnings,.25f);
    }
    static readonly Color Violet = new("ba92ff"), Flame = new("ff9146");

    void TideWave(Vector3 p,float radius,float t,Blessing gifts)
    {
        float size = radius*Mathf.Sqrt(t), fade = 1-t*t;
        var crest = gifts.HasFlag(Blessing.Ember) ? Flame : gifts.HasFlag(Blessing.Storm) ? Violet : Pearl;
        for (int i=0;i<6;i++)
        {
            float a = i*Mathf.Tau/6 + t*.42f;
            paint.Arc(p,size,a,.86f,.028f*fade,new(Foam,fade*.84f),9);
            paint.Arc(p,size+.055f,a+.28f,.32f,.018f*fade,new(Pearl,fade),5);
            var last = p+Polar(a,size);
            for (int j=1;j<=8;j++)
            {
                float u = j/8f, curl = Mathf.Sin(u*Mathf.Pi);
                var next = p+Polar(a+.86f*u,size-.18f*curl)+Vector3.Up*(curl*.28f*fade);
                paint.Ribbon(last,next,.04f*fade,.045f*fade,new(crest,fade));
                last = next;
            }
        }
    }

    void StormBolt(Vector3 from,Vector3 to,float t,bool burning)
    {
        var side = (to-from).Cross(Vector3.Up).Normalized();
        var bend = side*(.17f+.44f*Mathf.Abs(side.X))+Vector3.Up*.83f;
        var last = from;
        for (int i=1;i<=9;i++)
        {
            float u = i/9f, arch = Mathf.Sin(u*Mathf.Pi);
            var next = from.Lerp(to,u)+arch*(bend+side*(i%2==0 ? -.17f : .17f));
            float width = .09f*(1-t*t);
            var color = burning ? Violet.Lerp(Flame,u) : Violet;
            paint.Ribbon(last,next,width,width,new(color,1-t*t));
            paint.Ribbon(last,next,width*.36f,width*.36f,new(Pearl,1-t));
            last = next;
        }
        for (int i=0;i<5;i++)
        {
            var tip = to+Polar(i*Mathf.Tau/5,.13f+.42f*t);
            paint.Ribbon(to,tip,.052f*(1-t),0,new(burning ? Flame : Pearl,1-t));
        }
    }

    void Sparks(bool atSea,Blessing gifts)
    {
        sparks.RemoveAll(s => time >= s.At + s.Life);
        foreach (var (ev, at, life) in sparks)
        {
            float t = (time - at) / life;
            if (ev.Kind is "swipe" or "note")
            {
                Impact(ev,t,atSea ? .17f : .46f);
                continue;
            }
            var p = Point(ev.Position, atSea ? .17f : .42f);
            var target = Point(ev.End, .42f);
            var color = ev.Kind switch
            {
                "slam" or "bloomExplosion" or "ember" => Red, "tide" => Foam, _ => Gold
            };
            if (ev.Kind is "slash" or "counter")
            {
                float angle = Mathf.Atan2(target.Z-p.Z, target.X-p.X);
                bool counter = ev.Kind == "counter";
                if (counter)
                {
                    var center = p.Lerp(target,.65f);
                    for (int side=-1; side<=1; side+=2)
                    {
                        var blade = Polar(angle+side*.76f,.75f+t*.46f)+Vector3.Up*.34f;
                        paint.Ribbon(center-blade,center+blade,.135f*(1-t),0,new(Foam,1-t*t));
                        paint.Ribbon(center-blade,center+blade,.052f*(1-t),0,new(Pearl,1-t*t));
                    }
                }
                float sweep = ev.Value == 3 ? Mathf.Tau : Mathf.Pi;
                int sign = ev.Value == 2 ? -1 : 1;
                float r = (target - p).Length();
                for (int i = 0; i < 30; ++i)
                {
                    float f = i / 30f;
                    float a = angle + sign * (f - .5f + .4f * (t-.5f)) * sweep;
                    float width = .095f * Mathf.Sin(f * Mathf.Pi) * (1-t);
                    paint.Ribbon(p + Polar(a, r), p + Polar(a+sign*sweep/30, r), width, width, new(Pearl, 1-t*t));
                    paint.Ribbon(p + Polar(a, r*.89f), p + Polar(a+sign*sweep/30, r*.89f), width, width, new(counter ? Foam : Gold,.7f*(1-t)));
                }
            }
            else if (ev.Kind is "burrow" or "rise")
            {
                float spread = ev.Kind=="rise" ? t : 1-t;
                float radius = .56f+spread*1.14f;
                float fade = 1-t*t;
                for (int i=0;i<12;i++)
                {
                    float angle = i*Mathf.Tau/12+spread*.65f;
                    var axis = Polar(angle,1);
                    var side = axis.Cross(Vector3.Up)*.087f;
                    var basePoint = p+axis*radius;
                    var tip = basePoint+(axis+Vector3.Up)*(i%2==0 ? .52f : .28f)*fade;
                    paint.Triangle(basePoint-side,basePoint,tip,new(Violet,fade));
                    paint.Triangle(basePoint,basePoint+side,tip,new(Pearl,fade));
                    paint.Arc(p,radius,angle+.06f,.4f,.026f*fade,new(Violet,fade),6);
                }
            }
            else if (ev.Kind == "echo")
            {
                var side = Vector3.Up.Cross(target-p).Normalized();
                var last = p;
                for (int i=1;i<=16;i++)
                {
                    float u = i/16f;
                    var crest = Mathf.Sin(u*Mathf.Pi);
                    var tip = p.Lerp(target,u) + crest * (Vector3.Up*.44f + side*(.4f+t*.48f));
                    float width = (.025f+.058f*crest)*(1-t);
                    paint.Ribbon(last,tip,width,width,new(Foam,1-t*t));
                    paint.Ribbon(last,tip,width*.33f,width*.33f,new(Pearl,1-t));
                    last = tip;
                }
                paint.Arc(target,.32f+t*.45f,0,Mathf.Tau,.044f*(1-t),Pearl);
            }
            else if (ev.Kind=="lightning")
                StormBolt(p+Vector3.Up*.35f,target+Vector3.Up*.35f,t,gifts.HasFlag(Blessing.Ember));
            else if (ev.Kind=="tidalWave")
                TideWave(p,ev.Value*.01f,t,gifts);
            else if (ev.Kind=="dash")
                paint.Ribbon(p,target,.026f,.048f,new(Foam,1-t));
            else
            {
                float r = ev.Kind is "slam" or "bloomExplosion" or "tide" ? ev.Value * .01f : ev.Kind is "hit" or "ember" ? .28f : 1;
                for (int i = 0; i < 15; i++)
                {
                    float a = i * 2.4f;
                    float d = r * (.41f + .58f * Mathf.Sin(i*22) * Mathf.Sin(i*22)) * Mathf.Sqrt(t);
                    var tip = p + Polar(a,d) + Vector3.Up * Mathf.Sin(t * Mathf.Pi) * (r * .36f);
                    paint.Ribbon(tip, tip + Polar(a, .17f), .037f, 0, new(i % 3 == 0 ? Pearl : color, 1-t));
                }
                paint.Arc(p with { Y = .28f }, r * Mathf.Sqrt(t), 0, Mathf.Tau, .033f, new(color, 1-t), 40);
            }
        }
    }
}
