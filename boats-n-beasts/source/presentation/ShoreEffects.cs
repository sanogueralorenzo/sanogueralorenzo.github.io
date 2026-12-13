using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class ShoreEffects : Node3D
{
    const float MelodyRadius = 1.72f;
    static readonly Color Gold = new("ffce4e"), Pearl = new("fff5cc"), Foam = new("6affed"), Red = new("ff4737"), Navy = new("271933");
    readonly List<(GameEvent Ev, float At, float Life)> sparks = new();
    EffectsGeometry paint = null!;
    readonly List<(Vector3 Head,Vector3 Tip,V2? Chime)> notes = new(3);
    float time, lastBattle;
    readonly Node3D tackle = SalvageArt.Tackle();

    public V2? NoteTarget(Camera3D lens,Vector2 cursor,V2 dock)
    {
        foreach (var (head,tip,chime) in notes)
        {
            var nearest = Geometry2D.GetClosestPointToSegment(cursor,lens.UnprojectPosition(head),lens.UnprojectPosition(tip));
            if (cursor.DistanceSquaredTo(nearest)<30*30) return chime ?? dock;
        }
        return null;
    }

    public override void _Ready()
    {
        paint = new(this,true);
        AddChild(tackle);
        foreach (var island in Itinerary.Islands)
            AddChild(fish[island.Style] = SalvageArt.Fish(island.Style));
    }
    public void Reset() => sparks.Clear();
    public void Play(GameEvent ev)
    {
        if (ev.Kind=="catch") reeled = time;
        float life = ev.Kind switch
        {
            "burrow" or "rise" or "lanternBurst" => .72f,
            "chord" or "carillon" => .8f,
            "counter" or "echo" => .32f,
            "voice" => .64f,
            "swipe" or "note" => .27f,
            "slam" or "bloomExplosion" or "tide" or "tidalWave" or "riposte" => .42f,
            "slash" or "lightning" or "dash" => .23f,
            "kill" or "bell" or "relic" => .85f,
            "buried" => 2.24f, "fitted" => 1.05f,
            "hoard" or "wager" or "haul" => 1.23f,
            "summit" => VoyageAudio.ImitationLength,
            "ghostFlag" => 2.1f,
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
    void Answer(Voyage v,bool still)
    {
        var from = v.ReplyFrom;
        for (int i=0;i<StartingArea.Chimes.Length;i++)
        {
            var to = StartingArea.Chimes[i];
            float t = v.ReplyAge/.48f-i;
            if (t < 0) break;
            if (!still && t <= 1)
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
            if (!still && t >= 1 && t < 4)
                paint.Arc(p,.22f+(t-1)*.56f,0,Mathf.Tau,.036f,new(Gold,(4-t)/3),48);
            if (v.ChimeActive(i)) Note(p,still ? 0 : Mathf.Sin((t-1)*1.44f),1,Gold,to);
            from = to;
        }
        if (v.MarasPulse || v.Notes < StartingArea.Chimes.Length)
            Melody(Point(v.Position,.08f),v.Notes,MelodyRadius,0,still);
    }

    void Melody(Vector3 p,int count,float radius,float t,bool still)
    {
        float fade = 1-t*t;
        float spread = .32f+1.76f*t;
        for (int i=0;i<count;i++)
        {
            float a = Mathf.Pi*.5f+(1-i)*spread;
            float wave = still ? 0 : Mathf.Sin(time*4-i);
            float scale = .8f+1.35f*Mathf.Sin(t*Mathf.Pi);
            Note(p+Polar(a,radius),wave,scale*fade,Gold,carried:true);
            if (count<StartingArea.Chimes.Length) continue;
            for (int side=-1;side<=1;side+=2)
            {
                float gap = .3f*scale/radius;
                float span = (1-i)*side==1 ? .74f-.48f*t : spread*.45f-gap;
                if (span<.03f) continue;
                float start = a+side*gap;
                span *= side;
                paint.Arc(p,radius,start,span,.026f,new(Gold,fade));
                paint.Arc(p,radius+.1f,start,span*.77f,.014f,new(Pearl,fade));
                var tip = p+Polar(start+span,radius);
                var ray = Vector3.Up*.19f*fade;
                var across = Vector3.Right*.06f*fade;
                paint.Triangle(tip-ray,tip+across,tip-across,new(Gold,fade));
                paint.Triangle(tip+ray,tip+across,tip-across,new(Pearl,fade));
            }
        }
    }

    public void Sync(Voyage v, float clock, float finale, bool still, float trailView)
    {
        notes.Clear();
        time = clock;
        if (!v.SeaClear) lastBattle = time;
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
            if (v.Stage == 0 && v.Answered && !v.SeaClear) Answer(v,still);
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
            else if (v.SeaClear)
            {
                Mark(Point(v.Dock, .05f), Gold);
                if (v.Stage==2 && !v.InPort) Voices(v,still);
            }
        }
        else
        {
            Land(v,shore,still,trailView);
            if (finale>0) LastLight(finale);
        }
        if (shore is { WatchLeft:>0 })
        {
            var p = Point(shore.Position,.29f);
            float fade = Mathf.SmoothStep(0,.23f,shore.WatchLeft);
            paint.Arc(p,1.18f,0,Mathf.Tau,.06f,new(Navy,fade),48);
            paint.Arc(p,1.18f,-Mathf.Pi/2,Mathf.Tau*shore.WatchLeft,.034f,new(Foam,fade),48);
            for (int i=-1;i<=1;i++)
                paint.Arc(p,1.3f,Mathf.Pi*.5f+i*1.66f-.48f,.96f,.024f,new(Pearl,fade));
        }
        if (v.CompassGuard > 0 && v.Mode is VoyageMode.Sailing or VoyageMode.Ashore)
            Compass(shore == null ? Point(v.Position,.1f) : Point(shore.Position,.28f),
                shore == null ? 1.19f : .72f, v.CompassGuard/Voyage.RescueDuration, still);
        Sparks(shore,v.Gift,still);
        if (shore!=null && (!shore.Exploring || shore.Kettle>0)) CounterMark(shore);
        paint.End();
    }

    void Voices(Voyage v, bool still)
    {
        var path = Point(v.ChannelMarker-v.Position,0).LimitLength(10);
        if (path.Length()<3) return;
        var side = path.Normalized().Cross(Vector3.Up);
        float spacing = Mathf.Lerp(.235f,.064f,Mathf.SmoothStep(4,9,Mathf.Abs(path.Z)));
        for (int i=0;i<3;i++)
        {
            float age = time-lastBattle-.4f-i*.5f;
            if (age<0) break;
            float wave = still ? 0 : Mathf.Sin(age*3);
            float scale = Mathf.SmoothStep(3,5,path.Length())*(still ? 1 : Mathf.SmoothStep(0,.2f,age));
            var p = Point(v.Position,.08f)+path*(.31f+i*spacing)+side*(i==1 ? -.68f : i==2 ? .84f : .26f);
            Note(p,wave,scale,Foam);
        }
    }

    void Note(Vector3 p,float wave,float scale,Color accent,V2? chime=null,bool carried=false)
    {
        if (!carried) paint.Arc(p,(.22f+.04f*wave)*scale,0,Mathf.Tau,.014f,new(accent,.75f),24);
        p.Y += (.26f+.09f*wave)*scale;
        var color = carried ? accent : Gold;
        Disc(p,.13f*scale,color);
        Disc(p,.082f*scale,Pearl);
        var stem = p+new Vector3(.087f,0,0)*scale;
        var top = stem+new Vector3(.048f,.33f,-.26f)*scale;
        if (!carried && scale>.35f) notes.Add((p,top,chime));
        paint.Ribbon(stem,top,.028f*scale,.028f*scale,Pearl);
        paint.Ribbon(top,top+new Vector3(.17f,-.11f,.07f)*scale,.062f*scale,.008f*scale,color);
    }

    void DrownedCrew(Shore shore,float age,bool still)
    {
        var site = shore.Site(Stop.GhostFlag);
        var origin = Point(site,1.62f+(shore.Map.Height(site)-shore.Elevation)*.01f);
        for (int i=0;i<3;i++)
        {
            float t = (age-(i==0 ? 0 : i==1 ? .32f : .54f))/1.54f;
            if (t<=0 || t>=1) continue;
            float size = Mathf.SmoothStep(0,.143f,t)*(1-Mathf.SmoothStep(.64f,1,t));
            Vector3 Drift(float u) => origin+new Vector3(.64f+(i-1)*(.46f+u*1.33f),u*1.68f+.26f*Mathf.Sin(u*Mathf.Pi),u*.47f);
            var note = Drift(still ? .36f : t);
            if (!still)
                for (int j=0;j<8;j++)
                {
                    float u = Mathf.Max(0,t-j*.039f);
                    paint.Ribbon(Drift(u),Drift(Mathf.Max(0,u-.039f)),.007f*(8-j),.007f*(7-j),new(Foam,.1f*(8-j)*size));
                }
            Note(note,0,1.26f*size,Foam);
        }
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

    void Footing(Shore shore, Vector3 foot, float trailView)
    {
        float scale = 1+.68f*trailView;
        float Slope(V2 axis)
        {
            if (!shore.Exploring) return 0;
            float front = shore.Map.Height(shore.Position+axis*15,shore.CarPosition);
            float back = shore.Map.Height(shore.Position-axis*15,shore.CarPosition);
            return Math.Abs(front-back)<30 ? (front-back)/30 : 0;
        }
        var dx = new Vector3(1,Slope(V2.UnitX),0);
        var dz = new Vector3(0,Slope(V2.UnitY),1);
        if (shore.Exploring) foot.Y += .07f;
        var last = dx*scale;
        for (int i=1;i<=28;i++)
        {
            float a = i*Mathf.Tau/28;
            var next = (dx*Mathf.Cos(a)+dz*Mathf.Sin(a))*scale;
            paint.Triangle(foot,foot+.25f*last,foot+.25f*next,new(Navy,.34f));
            paint.Ribbon(foot+.275f*last,foot+.275f*next,.035f*scale,.035f*scale,Navy);
            paint.Ribbon(foot+.266f*last,foot+.266f*next,.016f*scale,.016f*scale,shore.Riposte>0 ? Pearl : Gold);
            last = next;
        }
    }

    void Land(Voyage v, Shore shore, bool still, float trailView)
    {
        Position = Point(v.Island.Position, shore.Elevation*.01f);
        if (v.Mode == VoyageMode.Ashore)
        {
            var foot = Point(shore.Position);
            if (shore.Searching)
            {
                var at = Point(shore.SearchPoint,.26f+(shore.Map.Height(shore.SearchPoint)-shore.Elevation)*.01f);
                Mark(at,shore.Secret==Secret.Relay ? Foam : Gold);
                if (shore.Secret==Secret.Salvage)
                {
                    for (int i=0;i<3;i++) paint.Arc(at+Vector3.Up*i*.057f,.23f,0,Mathf.Tau,.032f,Pearl);
                    paint.Ribbon(at+Vector3.Up*.09f,Point(shore.Site(Stop.Cache),.34f),.019f,.019f,Gold);
                }
            }
            if (shore.Sliding)
            {
                if (still) return;
                var pulley = foot+Vector3.Up*1.34f;
                var aft = new Vector3(-Mathf.Sin(shore.Heading),0,Mathf.Cos(shore.Heading));
                var side = Vector3.Up.Cross(aft);
                float travel = V2.Distance(shore.Platform,shore.Map.RunnerStart);
                float speed = Mathf.SmoothStep(0,220,Mathf.Min(travel,V2.Distance(shore.Platform,shore.Destination)));
                for (int i=0;i<15;i++)
                {
                    float t = (time*3.6f+i*.47f)%1;
                    var trail = aft*(1.6f+.73f*Mathf.Cos(i*7))+side*(.79f*Mathf.Sin(i*11));
                    var spark = pulley+trail*(speed*t)+Vector3.Up*(.91f-t)*t;
                    paint.Ribbon(spark,spark+trail*(.18f*speed),.054f,.012f,new(i%3==0 ? Pearl : Gold,(1-t)*speed));
                }
                return;
            }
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
                    var basis = Basis.FromEuler(SalvageArt.KiteRotation(shore.Heading,time,still));
                    var tip = Point(shore.Position,.22f) + basis*SalvageArt.KiteWing(side);
                    Vector3 Silk(float u) => tip + u*(aft*3.3f
                        + wing*(.31f+.12f*Mathf.Sin(time*6-u*8))
                        + Vector3.Up*(-.31f+.09f*Mathf.Sin(time*7-u*11)));
                    for (int j=0;j<16;j++)
                    {
                        float t = j/16f;
                        paint.Ribbon(Silk(t),Silk(t+.0625f),.064f*(1-t),.064f*(1-t-.0625f),new(j<5 ? Gold : Pearl,1-t));
                    }
                }
                return;
            }
            if (shore.Climbing) return;
            Footing(shore,foot,trailView);
            if (shore.Kettle>0)
            {
                var hill = shore.Map.Areas[11];
                var tip = Point(hill.Center,(hill.Height-shore.Elevation)*.01f)+EnvironmentArt3D.KettleSteam;
                float boil = 1-shore.Kettle/Shore.KettleTime;
                for (int i=0;i<8;i++)
                {
                    float u = still ? i/8f : (boil*3+i/8f)%1;
                    var puff = tip+new Vector3(.12f+.38f*u+.14f*Mathf.Sin(u*8),.24f+u*(.73f+boil),.04f);
                    Disc(puff,.08f+.16f*u,new(Pearl,.8f*(1-u)));
                }
            }
            if (shore.Signal is { } signal)
            {
                var at = Point(signal);
                float radius = shore.SignalRadius * .01f;
                var color = v.Risky ? Gold : Foam;
                Mark(at, color);
                paint.Arc(at, radius, 0, Mathf.Tau, .046f, Navy, 64);
                paint.Arc(at, radius, 0, Mathf.Tau, shore.InSignal && v.Risky ? .043f : .021f, color, 64);
                if (v.Risky)
                {
                    float segment = Mathf.Tau/Shore.SignalCost;
                    for (int i=0;i<Shore.SignalCost;i++)
                    {
                        float start = i*segment-Mathf.Pi/2+.10f;
                        paint.Arc(at,radius-.13f,start,segment-.20f,.088f,Navy,20);
                        if (i<shore.SignalProgress*Shore.SignalCost)
                            paint.Arc(at,radius-.13f,start,segment-.20f,.064f,Pearl,20);
                    }
                }
                else if (shore.SignalProgress > 0)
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

    void TideWave(Vector3 p,float radius,float t,Blessing gifts,bool still)
    {
        float size = radius*(still ? 1 : 1-Mathf.Pow(1-t,6)), fade = 1-Mathf.SmoothStep(.4f,1,t);
        var crest = gifts.HasFlag(Blessing.Ember) ? Flame : gifts.HasFlag(Blessing.Storm) ? Violet : Pearl;
        for (int i=0;i<6;i++)
        {
            float a = i*Mathf.Tau/6 + (still ? 0 : t*.42f);
            paint.Arc(p,size,a,.86f,.046f*fade,new(Foam,fade*.88f),9);
            paint.Arc(p,size+.055f,a+.28f,.32f,.018f*fade,new(Pearl,fade),5);
            var last = p+Polar(a,size);
            for (int j=1;j<=8;j++)
            {
                float u = j/8f, curl = Mathf.Sin(u*Mathf.Pi);
                var next = p+Polar(a+.86f*u,size-.18f*curl)+Vector3.Up*(curl*.28f*fade);
                paint.Ribbon(last,next,.069f*fade,.074f*fade,new(crest,fade));
                if (j is 3 or 5 && gifts.HasFlag(Blessing.Ember))
                {
                    var tip = next + Vector3.Up*(j==3 ? .37f : .24f)*fade + Polar(a+1.96f,.1f);
                    paint.Triangle(last,next,tip,new(Flame,fade));
                    paint.Triangle(last,next,last.Lerp(tip,.54f),new(Pearl,fade));
                }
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

    void FreeVoices(Vector3 origin,float t,bool still)
    {
        float burst = still ? .42f : Mathf.Sqrt(t);
        float fade = 1-t*t;
        for (int i=0;i<12;i++)
        {
            float a = i*Mathf.Tau/12;
            float r = .85f+burst*(i%2==0 ? 1.52f : 1.13f);
            var foot = origin+Polar(a,r);
            var wing = Polar(a+Mathf.Pi/2,.094f*fade);
            var tip = foot+Polar(a,.41f*fade)+Vector3.Up*.24f;
            paint.Triangle(foot-wing,foot,tip,new(Gold,fade));
            paint.Triangle(foot,foot+wing,tip,new(Pearl,fade));
            paint.Arc(origin,r,a-.17f,.34f,.034f*fade,new(Gold,fade),6);
        }
        for (int i=-1;i<=1;i++)
        {
            var bend = new Vector3(i*1.42f,i==0 ? 1.71f : .77f,0);
            Vector3 Path(float u) => origin.Lerp(Point(Shore.Beacon,.53f),u)+bend*Mathf.Sin(u*Mathf.Pi);
            float size = Mathf.SmoothStep(0,.17f,t)*(1-Mathf.SmoothStep(.78f,1,t));
            if (!still)
                for (int j=0;j<10;j++)
                {
                    float u = Mathf.Max(0,t-.026f*j);
                    paint.Ribbon(Path(u),Path(Mathf.Max(0,u-.026f)),.005f*(10-j),.005f*(9-j),new(Foam,.09f*(10-j)*size));
                }
            Note(Path(still ? .45f : t),0,1.38f*size,Foam);
        }
    }

    void Silver(Vector3 origin,float age,bool still,int count)
    {
        for (int coin=0;coin<count;coin++)
        {
            int side = Math.Sign(2*coin+1-count);
            float t = age-(still ? 0 : coin*(count==2 ? .22f : .105f));
            if (t<=0 || t>=1) continue;
            float lift = still ? 0 : Mathf.Max(0,1-t/.29f);
            float fade = 1-Mathf.SmoothStep(.76f,1,t);
            float spread = count==2 ? .31f+.34f*lift : .52f*(1-lift);
            var center = origin+new Vector3(side*spread,1.91f+.084f*side-1.46f*lift*lift,-.12f);
            var up = new Vector3(0,.72f,-.69f).Normalized();
            var axis = Vector3.Right.Rotated(up,side*lift*Mathf.Pi);
            Vector3 Rim(int i) => axis*Mathf.Cos(i*Mathf.Pi/8)+up*Mathf.Sin(i*Mathf.Pi/8);
            for (int i=0;i<16;i++)
            {
                var a = Rim(i);
                var b = Rim(i+1);
                var edge = new Color(i<8 ? Colors.Azure : Colors.LightSteelBlue,fade);
                paint.Triangle(center,center+a*.234f,center+b*.234f,new(Navy,fade));
                paint.Triangle(center+a*.134f,center+a*.206f,center+b*.206f,edge);
                paint.Triangle(center+a*.134f,center+b*.134f,center+b*.206f,edge);
            }
            for (int sign=-1;sign<=1;sign+=2)
                paint.Triangle(center+up*.098f,center+axis*(.069f*sign),center-up*.098f,new(Pearl,fade));
            float shine = still ? 0 : 1-Mathf.Abs(t-.36f)*5;
            if (shine<=0) continue;
            var glint = center+up*.14f+axis*(side*.14f);
            for (int i=0;i<16;i+=4)
                paint.Triangle(glint+Rim(i+4)*.035f,glint-Rim(i+4)*.035f,glint+Rim(i)*(.18f*shine),Colors.White);
        }
    }

    void Sparks(Shore? shore,Blessing gifts,bool still)
    {
        bool atSea = shore == null;
        tackle.Visible = false;
        sparks.RemoveAll(s => time >= s.At + s.Life);
        foreach (var (ev, at, life) in sparks)
        {
            if (shore!=null && ev.Kind is "buried" or "fitted")
            {
                bool found = ev.Kind=="buried";
                var site = found && shore.Secret==Secret.Chest ? Effects3D.ChestSite(shore,ev.Position) : ev.Position;
                var start = Point(site,.30f+(shore.Map.Height(site)-shore.Elevation)*.01f);
                float age = time-at;
                if (found) Silver(start,age-.36f,still,3);
                if (found && age<1.37f) continue;
                float rise = still ? 1 : Mathf.SmoothStep(found ? 1.37f : 0,found ? 1.56f : .28f,age);
                float take = still ? 0 : Mathf.SmoothStep(life-.38f,life,age);
                var goal = found ? Point(shore.Position,.78f) : Point(shore.Site(Stop.Rigger),.81f);
                tackle.Visible = true;
                tackle.Position = (start+Vector3.Up*(.45f+rise*(found ? 1.48f : 1.6f))).Lerp(goal,take);
                tackle.Scale = Vector3.One*Mathf.Max(.001f,rise*(1-take));
                tackle.Rotation = new(-.67f,.42f*(1-rise)-.23f,take*.67f);
                continue;
            }
            if (ev.Kind=="ghostFlag")
            {
                if (shore!=null) DrownedCrew(shore,time-at,still);
                continue;
            }
            if (ev.Kind=="haul")
            {
                if (atSea) Silver(Point(ev.End),time-at,still,(int)ev.Value);
                continue;
            }
            if (ev.Kind is "hoard" or "wager")
            {
                if (shore!=null) Silver(Point(shore.Position),time-at,still,ev.Kind=="wager" ? 1 : 2);
                continue;
            }
            float t = (time - at) / life;
            if (ev.Kind=="voice")
            {
                if (!atSea) continue;
                float size = 1.12f*(1-Mathf.SmoothStep(.54f,1,t));
                Vector3 Lift(float u) => Point(ev.Position,.48f+1.28f*u)+Vector3.Left*(.23f*Mathf.Sin(u*Mathf.Pi));
                if (!still)
                    for (int i=1;i<=3;i++)
                        Disc(Lift(t-i*.11f),(.08f-.017f*i)*size,new(Foam,.88f*(1-t)));
                Note(Lift(still ? .37f : t),0,size,Foam,carried:true);
                continue;
            }
            if (ev.Kind=="summit")
            {
                if (shore?.Crown is not { } crown) continue;
                for (int i=0;i<4;i++)
                {
                    float beat = time-at-i*VoyageAudio.ImitationBeat;
                    if (beat<0) break;
                    var note = Point(crown.Position,3.14f+i*.14f)+Vector3.Right*((i-1.5f)*.79f);
                    float size = still ? 1.22f : 1.22f+.44f*(1-Mathf.SmoothStep(0,.18f,beat));
                    Note(note,0,size*(1-Mathf.SmoothStep(.84f,1,t)),Red,carried:true);
                }
                continue;
            }
            if (ev.Kind=="carillon" && shore!=null)
            {
                var center = Point(ev.Position,.29f+(shore.Map.Height(ev.Position)-shore.Elevation)*.01f);
                float lift = still ? .44f : 1-(1-t)*(1-t);
                float size = 1.22f*(1-Mathf.SmoothStep(.64f,1,t));
                for (int side=-1;side<=1;side+=2)
                {
                    var pipe = center+new Vector3(side*(1.96f+lift*.78f),3.02f-ev.Value*.43f+lift*.54f,0);
                    Note(pipe,0,size,Gold,carried:true);
                }
                continue;
            }
            if (ev.Kind=="lanternBurst" && shore!=null)
            {
                var center = Point(ev.Position,.29f);
                var tint = shore.Secret==Secret.Salvage ? Gold : Foam;
                float fade = 1-Mathf.SmoothStep(.26f,1,t);
                float radius = Shore.BurstRadius*.01f*(still ? 1 : 1-Mathf.Pow(1-t,5));
                for (int i=0;i<12;i++)
                {
                    float a = i*Mathf.Tau/12;
                    paint.Arc(center,radius,a+.048f,.428f,.038f,new(tint,.8f*fade),6);
                    var pike = center+Polar(a,radius);
                    var ray = Polar(a,.19f*fade);
                    var cross = Polar(a+Mathf.Pi/2,.07f*fade);
                    paint.Triangle(pike-ray,pike+cross,pike-cross,new(tint,fade));
                    paint.Triangle(pike+ray,pike+cross,pike-cross,new(Pearl,fade));
                }
                continue;
            }
            if (ev.Kind=="chord")
            {
                if (atSea && !still)
                    Melody(Point(ev.Position,.08f),StartingArea.Chimes.Length,Mathf.Lerp(MelodyRadius,ev.Value*.01f,t),t,false);
                continue;
            }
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
            else if (!atSea && ev.Kind=="kill" && ev.Value==2)
                FreeVoices(p,t,still);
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
                TideWave(p,ev.Value*.01f,t,gifts,still);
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
