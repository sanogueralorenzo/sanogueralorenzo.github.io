using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

// Presentation only. Samples actual simulation positions; never advances or changes the voyage.
public partial class Effects3D : Node3D
{
    static readonly Color Foam = new("f5ebcd"), Aqua = new("82dcca"), Coral = new("ff765a"),
        Cream = new("ffd382"), Amber = new("ff972d"), Magic = new("b59aed"), Rose = new("ed2756"), Ink = new("163742");
    readonly List<Sample> wake = new(80), skiffWake = new(32);
    readonly Dictionary<Shot, List<Sample>> trails = new();
    readonly Dictionary<int, List<Sample>> creatureWakes = new();
    readonly Dictionary<string, Encounter> encounters = new();
    readonly List<Burst> bursts = new(192);
    readonly List<Spark> sparks = new(512);
    readonly HashSet<Shot> liveShots = new();
    readonly HashSet<int> liveEnemies = new();
    readonly HashSet<string> livePlaces = new();
    readonly RandomNumberGenerator random = new() { Seed = 3819 };
    EffectsGeometry foam = null!, solid = null!;
    MultiMesh balls = null!;
    Mesh box = null!, sphere = null!, barrelMesh = null!;
    StandardMaterial3D barrelMaterial = null!;
    StandardMaterial3D wood = null!, woodDark = null!, brass = null!;
    Node3D? chest, lid;
    float time, sampleClock, unearthed, ground;
    int ballCount;
    bool initialized;
    public V2? Destination { get; set; }
    public int CachedEncounters => encounters.Count;
    public int TrailSamples => wake.Count + skiffWake.Count + trails.Values.Sum(t => t.Count) + creatureWakes.Values.Sum(t => t.Count);
    public int ActiveParticles => sparks.Count + bursts.Count;
    readonly record struct Sample(Vector3 P, Vector3 Forward, float Born, float Speed, bool Oiled = false);
    sealed class Burst { public string Kind = ""; public Vector3 P, End; public float Age, Life, Size; }
    sealed class Spark { public Vector3 P, V; public Color Color; public float Age, Life, Size; }
    sealed class Encounter { public Node3D Root = null!; public Place Place = null!; }
    static Vector3 World(V2 p, float height = .035f) => new(p.X * .01f, height, p.Y * .01f);
    static Color Fade(Color color, float alpha) => new(color, Mathf.Clamp(alpha, 0, 1));

    void EnsureReady()
    {
        if (initialized) return;
        initialized = true; foam = new(this, true); solid = new(this, false);
        box = EffectsGeometry.BeveledBox();
        sphere = new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 12, Rings = 6 };
        balls = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = sphere, InstanceCount = 1024, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D { Multimesh = balls, MaterialOverride = GD.Load<StandardMaterial3D>("res://source/presentation/spray.tres"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        wood = EffectsGeometry.Matte("a36a43"); woodDark = EffectsGeometry.Matte("6d4335"); brass = EffectsGeometry.Matte("f0c477");
        barrelMesh = BuildBarrelMesh();
        barrelMaterial = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .9f };
    }
    public void Reset()
    {
        wake.Clear(); skiffWake.Clear(); trails.Clear(); creatureWakes.Clear(); bursts.Clear(); sparks.Clear();
        foreach (var e in encounters.Values) e.Root.QueueFree(); encounters.Clear();
        time = sampleClock = 0; Destination = null;
        if (chest!=null) chest.Visible = false;
        if (initialized) { foam.Begin(); foam.End(); solid.Begin(); solid.End(); balls.VisibleInstanceCount = 0; }
    }
    public void Sync(Voyage voyage, float dt, bool still)
    {
        EnsureReady();
        // Use voyage time for transient effects so menus pause them.
        bool active = voyage.IsActive;
        float step = active ? Mathf.Clamp(dt, 0, .1f) : 0;
        time += step;
        if (step > 0)
        {
            foreach (var p in sparks) { p.Age += step; p.P += p.V * step; p.V *= MathF.Exp(-step * 2); p.V.Y -= step * 2.4f; }
            sparks.RemoveAll(p => p.Age >= p.Life);
            foreach (var b in bursts) b.Age += step;
            bursts.RemoveAll(b => b.Age >= b.Life);
            SampleTrails(voyage, step);
        }
        SyncEncounters(voyage);
        SyncChest(voyage,still);
        foam.Begin(); solid.Begin(); ballCount = 0;
        DrawWake(wake, .34f, 1.9f, 1, voyage);
        DrawWake(skiffWake, .25f, 1.28f, .85f, voyage);
        if (voyage.VeilGuard>0 && voyage.Mode==VoyageMode.Sailing)
        {
            var bow = World(voyage.Position,.19f);
            float angle = voyage.Heading-Mathf.Pi*.5f;
            float glow = Mathf.Min(1,voyage.VeilGuard*9);
            foam.Arc(bow,1.28f,angle-1.26f,2.52f,.15f,Fade(Ink,.82f*glow),28);
            foam.Arc(bow,1.28f,angle-1.24f,2.48f,.123f,Fade(Aqua,.85f*glow),28);
            foam.Arc(bow,1.39f,angle-1.24f,2.48f,.027f,Fade(Cream,glow),28);
            for (int i=-1;i<=1;i++)
            {
                float a = angle+i*.73f;
                var ray = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var hem = bow+ray*1.35f;
                var along = ray.Cross(Vector3.Up)*.09f;
                var point = ray*(i==0 ? .16f : .11f);
                foam.Triangle(hem-along,hem+point,hem+along,Fade(Foam,glow));
                foam.Triangle(hem-along,hem-point,hem+along,Fade(Cream,glow));
            }
        }
        if (voyage.Beach == null) DrawWhirlpool(voyage);
        if (voyage.Weapon == (int)WeaponKind.Coil && voyage.Enemies.Count > 0) DrawCoil(voyage);
        foreach (var enemy in voyage.Enemies)
        {
            if (enemy.Health <= 0) continue;
            if (creatureWakes.TryGetValue(enemy.Id, out var history)) DrawWake(history, enemy.Radius * .006f, .72f, .24f);
            DrawEmergence(enemy);
            if (enemy.Burn > 0 && !enemy.Emerging) DrawEmbers(enemy,World(enemy.Position,.12f));
        }
        if (voyage.Beach is { } shore)
            foreach (var enemy in shore.Enemies)
                if (enemy.Burn > 0 && !enemy.Emerging)
                    DrawEmbers(enemy,World(voyage.Island.Position+enemy.Position,.25f+shore.Map.Peak*.01f));
        foreach (var shot in voyage.Shots) if (shot.Life > 0) DrawShot(shot);
        foreach (var b in bursts) DrawBurst(b);
        foreach (var p in sparks) Ball(p.P, Vector3.One * p.Size * (1 - p.Age / p.Life), p.Color);
        DrawEncounters(voyage);
        if (Destination is V2 destination)
        {
            var p = World(destination, .05f);
            foam.Arc(p, .12f, -.4f, 2.1f, .012f, Fade(Cream,.55f),10);
            foam.Arc(p, .12f, 2.8f, 1.9f, .012f, Fade(Cream,.55f),10);
        }
        foam.End(); solid.End(); balls.VisibleInstanceCount = ballCount;
    }
    void SampleTrails(Voyage v, float dt)
    {
        wake.RemoveAll(s => time - s.Born > 2.15f);
        skiffWake.RemoveAll(s => time - s.Born > 1.28f);
        liveShots.Clear(); foreach (var s in v.Shots) if (!s.Hostile && s.Kind == WeaponKind.Arcane && s.Life > 0) liveShots.Add(s);
        foreach (var shot in trails.Keys.ToArray()) if (!liveShots.Contains(shot)) trails.Remove(shot);
        liveEnemies.Clear(); foreach (var e in v.Enemies) if (e.Health > 0) liveEnemies.Add(e.Id);
        foreach (var id in creatureWakes.Keys.ToArray()) if (!liveEnemies.Contains(id)) creatureWakes.Remove(id);
        sampleClock += dt; if (sampleClock < .045f) return; sampleClock %= .045f;
        var forward = new Vector3(Mathf.Sin(v.Heading), 0, -Mathf.Cos(v.Heading));
        if (v.Velocity.Length() > 20)
            AddSample(wake, new(World(v.Position) - forward * .64f, forward, time, v.Velocity.Length() * .01f, v.Tailwind && v.IsBoosting), 64);
        if (v.Skiff is { } boat && v.SkiffVelocity.Length() > 20)
        {
            var course = World(v.SkiffVelocity,0);
            var heading = course.Normalized();
            AddSample(skiffWake, new(World(boat) - heading * .42f, heading, time, course.Length()), 32);
        }
        foreach (var shot in liveShots)
        {
            if (!trails.TryGetValue(shot, out var history)) trails[shot] = history = new(20);
            AddSample(history, new(World(shot.Position,.21f), default, time, 0), 18);
        }
        foreach (var enemy in v.Enemies)
        {
            if (enemy.Health <= 0) continue;
            if (!creatureWakes.TryGetValue(enemy.Id,out var history)) creatureWakes[enemy.Id] = history = new(24);
            var p = World(enemy.Position); var d = history.Count > 0 ? p - history[^1].P : Vector3.Zero;
            if (d.LengthSquared() > .0001f)
            {
                var heading=d.Normalized();
                if(history.Count>0)
                {
                    // A dash reversal starts a new trail rather than folding two banks together.
                    if(history[^1].Forward.Dot(heading)<-.2f) history.Clear();
                    else heading=history[^1].Forward.Lerp(heading,.3f).Normalized();
                }
                AddSample(history,new(p,heading,time,1),24);
            }
            else if (history.Count == 0) AddSample(history, new(p, forward, time, 1), 24);
            history.RemoveAll(s => time - s.Born > 1);
        }
    }
    static void AddSample(List<Sample> history, Sample sample, int max)
    {
        if (history.Count > 0 && history[^1].P.DistanceSquaredTo(sample.P) > 16) history.Clear();
        history.Add(sample); if (history.Count > max) history.RemoveAt(0);
    }
    static bool InWarning(Voyage voyage, Vector3 point)
    {
        var p = new V2(point.X,point.Z)*100;
        foreach (var cue in voyage.Warnings)
            if (cue.Contains(p)) return true;
        foreach (var shot in voyage.Shots)
            if (shot.Hostile && shot.Life>0 && V2.DistanceSquared(p,shot.Target)<shot.Radius*shot.Radius) return true;
        return false;
    }

    void DrawWake(List<Sample> history, float width, float life, float strength, Voyage? voyage = null)
    {
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 prior = default;
            bool masked = false;
            float last = 0;
            for (int i = 0; i < history.Count; i++)
            {
                var sample = history[i];
                float age = (time - sample.Born) / life;
                if (age >= 1) continue;
                var side = new Vector3(-sample.Forward.Z, 0, sample.Forward.X) * sign;
                float crest = .5f + .5f * MathF.Sin(sample.Born * 15 + sign * 2 + age * 9);
                float speed = Math.Min(1, sample.Speed * .39f);
                float spread = width * (.84f + 2.1f * Mathf.Sqrt(age) + .18f * crest);
                var p = sample.P + side * spread;
                bool warning = voyage != null && InWarning(voyage,p);
                float alpha = (1-age) * strength * speed;
                if (masked || warning) alpha *= .11f;
                masked = warning;
                float weight = (.016f + .042f * crest) * strength * (1-age);
                if (last > 0 && prior.DistanceSquaredTo(p) < (strength == 1 ? 1.44f : .36f))
                {
                    if (sample.Oiled)
                    {
                        foam.Ribbon(prior,p,last*4,weight*4,Fade(Amber,alpha*.36f));
                        foam.Ribbon(prior,p,last*1.5f,weight*1.5f,Fade(Cream,alpha));
                    }
                    else foam.Ribbon(prior,p,last*2.4f,weight*2.4f,Fade(Aqua,alpha*.31f));
                    foam.Ribbon(prior,p,last,weight,Fade(Foam,alpha*.87f));
                    var offset = side * (.14f + .13f * age);
                    if (crest > .27f) foam.Ribbon(prior+offset,p+offset,.003f,weight*.55f,Fade(Foam,alpha*.79f));
                    if (strength == 1 && age < .49f)
                    {
                        var fleck = p - side * (.16f + crest * .24f);
                        foam.Ribbon(fleck,fleck+sample.Forward*.15f,.028f,.009f,Fade(sample.Oiled ? Cream : Aqua,alpha*.69f));
                        if (sample.Oiled && Mathf.Sin(sample.Born*24 + sign*1.7f)>.9f)
                        {
                            var glint = fleck + Vector3.Up*(age*.48f);
                            float size = .11f*Mathf.Sin(age*6.4f);
                            for (int tip=-1;tip<=1;tip+=2)
                            {
                                foam.Ribbon(glint,glint+Vector3.Right*(tip*size),size*.33f,0,Fade(Cream,alpha));
                                foam.Ribbon(glint,glint+Vector3.Back*(tip*size*1.7f),size*.34f,0,Fade(Foam,alpha));
                            }
                        }
                    }
                }
                prior = p;
                last = weight;
            }
        }
    }

    void FallingStar(Shot s)
    {
        var center = World(s.Target,.066f);
        float radius = s.Radius*.01f;
        float heat = 1 - Mathf.SmoothStep(0,.66f,s.Life);
        var fill = Fade(Rose,.16f + .33f*heat);
        var rim = Coral.Lerp(Cream,heat);
        for (int i=0; i<32; i++)
        {
            var a = Ray(i*Mathf.Tau/32);
            var b = Ray((i+1)*Mathf.Tau/32);
            foam.Triangle(center,center+a*radius,center+b*radius,fill);
            if (i%8 != 4) continue;
            var side = new Vector3(-a.Z,0,a.X)*.12f;
            var basePoint = center+a*(radius-.025f);
            foam.Triangle(basePoint-side,basePoint+side,basePoint-a*(.12f+.28f*heat),rim);
        }
        foam.Arc(center,radius,0,Mathf.Tau,.052f,Ink,32);
        foam.Arc(center,radius,0,Mathf.Tau,.027f,rim,32);
        if (heat>0) foam.Arc(center,radius*heat,0,Mathf.Tau,.027f,Fade(Foam,heat),32);

        Vector3 At(float age)
        {
            float t = age/s.FlightDuration;
            return World(s.Position-s.Velocity*(s.Age-age),.12f+.4f*(1-t)+Mathf.Sin(t*Mathf.Pi)*1.8f);
        }
        var head = At(s.Age);
        var tail = At(Mathf.Max(0,s.Age-.22f));
        foam.Ribbon(tail,head,0,.126f,Fade(Coral,.77f));
        foam.Ribbon(tail,head,0,.065f,Cream);
        var up = new Vector3(0,.48f,-.88f);
        for (int sign=-1;sign<=1;sign+=2)
        {
            foam.Triangle(head-Vector3.Right*.096f,head+Vector3.Right*.096f,head+up*(sign*.29f),Foam);
            foam.Triangle(head-up*.094f,head+up*.094f,head+Vector3.Right*(sign*.22f),Cream);
        }
    }

    void DrawShot(Shot s)
    {
        if (s.Hostile) { FallingStar(s); return; }
        var p = World(s.Position, s.Kind == WeaponKind.Mine ? .1f : .24f);
        var dir = World(OceanWorld.Unit(s.Velocity),0)*100;
        if (s.Kind == WeaponKind.Arcane)
        {
            if (trails.TryGetValue(s,out var trail))
            {
                for (int i = 1; i < trail.Count; i++)
                {
                    float alpha = i/(float)trail.Count; var a = trail[i-1].P; var b = trail[i].P;
                    foam.Ribbon(a,b,.012f*alpha,.022f*alpha,Fade(Magic,alpha*.55f));
                    if (i%4 == 0) Ball(a+new Vector3(.018f,.015f,0),Vector3.One*.025f*alpha,Magic);
                }
                if(trail.Count>0) foam.Ribbon(trail[^1].P,p,.019f,.027f,Fade(Magic,.55f));
            }
            Ball(p,Vector3.One*.17f,new("7958ad")); Ball(p+new Vector3(-.02f,.043f,-.015f),Vector3.One*.1f,Magic);
            Ball(p+new Vector3(-.034f,.077f,-.025f),Vector3.One*.04f,new("e5d5fa"));
        }
        else if (s.Kind == WeaponKind.Mine)
        {
            Ball(p,Vector3.One*.25f,new("304a50"));
            for (int i=0;i<4;i++) { float a=i*Mathf.Pi*.5f; Ball(p+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.14f,Vector3.One*.062f,brass.AlbedoColor); }
            Ball(p+Vector3.Up*.12f,Vector3.One*.083f,s.Age>=.5f?Aqua:Cream);
            if (s.Position != s.Previous)
            {
                var tail = World(s.Previous-s.Position,0).Normalized();
                foam.Ribbon(p+tail*.13f,p+tail*.53f,.043f,.002f,Fade(Aqua,.54f));
            }
        }
        else if (s.Kind == WeaponKind.Cannon)
        {
            Ball(p,Vector3.One*.13f,Ink); Ball(p+new Vector3(-.022f,.033f,-.017f),Vector3.One*.066f,Cream);
            foam.Ribbon(p-dir*.35f,p-dir*.06f,.009f,.026f,Fade(Cream,.56f));
        }
        else if (s.Kind == WeaponKind.Harpoon)
        {
            var side=new Vector3(-dir.Z,0,dir.X); solid.Ribbon(p-dir*.29f,p,.019f,.026f,brass.AlbedoColor);
            solid.Triangle(p+dir*.075f,p-dir*.09f+side*.065f,p-dir*.06f-side*.065f,Cream);
        }
    }
    static Vector3 Ray(float a) => new(Mathf.Cos(a),0,Mathf.Sin(a));
    void DrawCoil(Voyage v)
    {
        var center = World(v.Position,.055f);
        float radius = v.CoilRadius * .01f;
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Tau / 8;
            foam.Arc(center,radius,angle-.20f,.4f,.015f,Fade(Aqua,.53f),7);
            var ray = Ray(angle);
            var along = new Vector3(-ray.Z,0,ray.X);
            var p = center + ray * radius;
            var a = p - along*.04f + ray*.06f;
            var b = p + along*.04f - ray*.06f;
            foam.Ribbon(p-along*.24f,a,.004f,.026f,Aqua);
            foam.Ribbon(a,b,.026f,.026f,Foam);
            foam.Ribbon(b,p+along*.24f,.026f,.004f,Aqua);
        }
    }
    void DrawWhirlpool(Voyage v)
    {
        if (v.Weapons[(int)WeaponKind.Undertow] <= 0) return;
        var center = World(v.Position, .046f); float radius = v.WhirlpoolRadius * .01f;
        foreach (var e in v.Enemies)
        {
            if (e.Emerging || e.Telegraph > 0 || e.Recovery > 0) continue;
            var offset = World(e.Position,.046f)-center;
            float reach = offset.Length();
            if (reach <= radius || reach >= radius+1.4f) continue;
            float bearing = Mathf.Atan2(offset.Z,offset.X);
            for (int i=0;i<3;i++)
            {
                float t = (time*1.65f+i/3f)%1;
                float length = Mathf.Lerp(reach,radius-.18f,t);
                float turn = bearing + .22f*Mathf.Sin(t*Mathf.Pi);
                Vector3 At(float a,float r) => center + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
                float alpha = .94f*Mathf.Sin(t*Mathf.Pi);
                foam.Ribbon(At(turn-.06f,length+.19f),At(turn,length),.012f,.05f,Fade(Aqua,alpha));
                foam.Ribbon(At(turn,length),At(turn+.035f,length-.18f),.05f,.014f,Fade(Foam,alpha));
            }
        }
        // Five separated curls keep the actual attack extent visible without a solid HUD circle.
        for (int arm = 0; arm < 5; arm++)
        {
            float start = time * .7f + arm * Mathf.Tau / 5;
            float flow = (time*.86f + arm*.4f)%1;
            var drift = Ray(start-.46f+.46f*flow);
            var spray = center+drift*(radius+1.4f*(1-flow));
            foam.Ribbon(spray,spray+drift*.19f,.026f,.003f,Fade(Aqua,.52f*Mathf.Sin(flow*Mathf.Pi)));
            var last = center + new Vector3(Mathf.Cos(start),0,Mathf.Sin(start)) * radius * .94f;
            for (int i=1;i<=14;i++)
            {
                float t=i/14f, angle=start+t*.67f;
                float r=radius*(.94f+.06f*Mathf.Sin(t*Mathf.Pi*.5f));
                var next=center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*r;
                float fade=Mathf.Sin(t*Mathf.Pi);
                foam.Ribbon(last,next,.017f,.023f,Fade(Aqua,.66f*fade)); last=next;
            }
        }
    }
    void DrawEmbers(Enemy e,Vector3 center)
    {
        float radius = e.Radius*.014f;
        float glow = Mathf.SmoothStep(0,.4f,e.Burn);
        for (int i=0;i<7;i++)
        {
            float a = e.Id+i*Mathf.Tau/7;
            var basePoint = center + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius;
            float t = (time*1.8f+i*.37f)%1;
            var rise = new Vector3(.06f*Mathf.Sin(a+time*7),.34f,-.16f);
            var width = Vector3.Right*(.055f+.034f*Mathf.Sin(a+time*8))*glow;
            var tip = basePoint+rise*(.98f+.31f*Mathf.Sin(a+time*10));
            foam.Triangle(basePoint-width,basePoint+width,tip,Fade(Coral,glow));
            foam.Triangle(basePoint-width*.6f,basePoint+width*.6f,basePoint.Lerp(tip,.62f),Fade(Cream,glow));
            Ball(basePoint+rise*(1+t),Vector3.One*(.077f*glow*(1-t)),Cream);
        }
    }
    void DrawEmergence(Enemy e)
    {
        float t = e.Time / Enemy.EmergenceDuration;
        if (t >= 1.5f) return;
        DrawSurf(World(e.Position,.063f),t,e.Radius / 27,e.Id);
    }
    void DrawSurf(Vector3 p, float t, float scale, int seed)
    {
        var shadow = Fade(Ink,.92f*(1 - Mathf.SmoothStep(.04f,.81f,t)));
        float fade = 1 - Mathf.SmoothStep(.66f,1.5f,t);
        float radius = scale * (.38f + .44f*t);
        Vector3 Crest(int i) => Ray(Mathf.Tau*i/24)*radius*(1+.061f*Mathf.Sin(seed+i*1.57f));
        for (int i=0;i<24;i++)
        {
            var edge = Crest(i);
            var next = Crest(i+1);
            if (shadow.A>0) foam.Triangle(p,p+edge,p+next,shadow);
            if (i%7<2) continue;
            float width = (.024f+.016f*Mathf.Sin(i*3.62f))*scale;
            foam.Ribbon(p+edge,p+next,width,.021f*scale,Fade(Foam,.86f*fade));
            foam.Ribbon(p+edge*.93f,p+next*.92f,.052f*scale,width,Fade(Aqua,.58f*fade));
        }
        for (int i=0;i<12;i++)
        {
            float jump = t-.13f-i%4*.054f;
            if (jump<=0 || jump>=1) continue;
            var dir = Ray(seed+i*2.4f);
            float height = jump*(1-jump)*(.94f+i%5*.49f);
            var tip = p+scale*(dir*(.23f+.73f*jump) + Vector3.Up*height);
            var heel = p+scale*(dir*(.19f+.34f*jump) + Vector3.Up*height*.23f);
            if (jump<.65f)
                foam.Ribbon(heel,tip,.062f*scale,.009f*scale,Fade(Aqua,.78f*(1-jump/.65f)));
            Ball(tip,new Vector3(.71f,1,.71f)*scale*(.05f+i%3*.044f)*(1-jump),Foam);
        }
    }
    void Ball(Vector3 p, Vector3 scale, Color color)
    {
        if(ballCount>=1024 || scale.X<.002f) return;
        balls.SetInstanceTransform(ballCount,new Transform3D(Basis.Identity.Scaled(scale),p));
        balls.SetInstanceColor(ballCount++,color);
    }
    public void Effect(GameEvent ev)
    {
        if (ev.Kind is "barrel" or "interrupt" && bursts.Count < 192)
            bursts.Add(new() { Kind = ev.Kind, P = World(ev.Position, .06f), Life = .55f });
        if(ev.Kind is "arc" or "pull" or "aura" or "pulse" or "explosion" or "calm" or "bloomExplosion" or "bossExplosion")
        {
            if(bursts.Count<192) bursts.Add(new() {Kind=ev.Kind,P=World(ev.Position,ev.Kind is "arc" or "pull"?.3f:.05f),End=World(ev.End,.3f),Life=ev.Kind is "arc" or "pull"?.2f:ev.Kind=="calm"?1.3f:ev.Kind is "bloomExplosion" or "bossExplosion"?.6f:.48f,Size=ev.Value*.01f});
        }
        int count=ev.Kind switch {"hit"=>2,"kill"=>7,"explosion"=>15,"hurt"=>5,"shot"=>3,"ricochet"=>4,"barrel"=>3,"heal" or "treasure" or "silver"=>6,"boostStart"=>9,_=>0};
        for(int i=0;i<count && sparks.Count<512;i++)
        {
            float a=random.RandfRange(0,Mathf.Tau), speed=random.RandfRange(.25f,ev.Kind=="explosion"?2.5f:1.2f);
            sparks.Add(new() {P=World(ev.Position,.18f),V=new(Mathf.Cos(a)*speed,random.RandfRange(.35f,1.1f),Mathf.Sin(a)*speed),Life=random.RandfRange(.16f,.4f),Size=random.RandfRange(.025f,.065f),Color=ev.Kind=="hurt"?Coral:ev.Kind=="boostStart"?Foam:Cream});
        }
    }
    void DrawBurst(Burst b)
    {
        float t=b.Age/b.Life, alpha=1-t;
        if (b.Kind == "pulse")
        {
            float front = b.Size*(1-.83f*alpha*alpha);
            for (int i=0;i<16;i++)
            {
                float a = (i+.5f)*Mathf.Tau/16;
                float lift = Mathf.Sin(t*Mathf.Pi)*(.08f+.035f*(i%3));
                var crest = b.P + Vector3.Up*lift;
                float radiusAtEdge = front + lift*Mathf.Sin(7.4f*i);
                var edge = crest + Ray(a)*radiusAtEdge;
                var tail = b.P + Ray(a+.08f)*(front-.6f);
                foam.Arc(crest,radiusAtEdge-.09f,a-.08f,.37f,.14f*alpha,Fade(Aqua,.9f*alpha),5);
                foam.Arc(crest,radiusAtEdge,a-.06f,.19f+i%4*.043f,.052f*alpha,Fade(Foam,1.6f*alpha),5);
                foam.Ribbon(tail,edge,.008f,.105f*alpha,Fade(Aqua,alpha));
                var spray = edge + (Ray(a)*.87f+Vector3.Up)*lift*2.2f;
                Ball(spray,Vector3.One*(.12f*alpha),Foam);
            }
            return;
        }
        if (b.Kind == "interrupt")
        {
            float ring = 1.12f+1.2f*(1-alpha*alpha*alpha);
            for (int i=0;i<8;i++)
            {
                float a = i*Mathf.Tau/8;
                var spoke = Ray(a);
                var wing = Ray(a+Mathf.Pi/2)*.17f*alpha;
                var point = b.P + spoke*ring;
                var tip = point + spoke*((i%2==0?.88f:.54f)*alpha);
                var basePoint = point - spoke*(.5f*alpha);
                foam.Arc(b.P,ring,a+.12f,.54f,.031f,Fade(Cream,alpha*1.6f),8);
                foam.Triangle(basePoint,point-wing,tip,Fade(Amber,alpha*1.5f));
                foam.Triangle(basePoint,point+wing,tip,Fade(Foam,alpha*1.5f));
            }
            return;
        }
        if (b.Kind == "barrel")
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.Tau / 6 + .3f;
                var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var p = b.P + direction * (.15f + t * .42f) + Vector3.Up * Mathf.Sin(t * Mathf.Pi) * .25f;
                var edge = new Vector3(-direction.Z, .6f, direction.X) * .04f * alpha;
                var tip = direction * .11f * alpha;
                solid.Triangle(p - edge - tip, p + edge - tip, p + edge + tip, new Color("986039"));
                solid.Triangle(p - edge - tip, p + edge + tip, p - edge + tip, new Color("986039"));
            }
            foam.Arc(b.P, .28f + t * .48f, .3f, 4.8f, .02f, Fade(Foam, alpha * .45f));
            return;
        }
        if (b.Kind == "calm" && t >= .17f)
        {
            var at = b.P.Lerp(b.End,Mathf.SmoothStep(.12f,.8f,t));
            at.Y = .063f;
            DrawSurf(at,(t-.17f)*1.82f,2.4f,0);
        }
        if (b.Kind is "bloomExplosion" or "bossExplosion")
        {
            float blastRadius = b.Size;
            const int rings = 6, sides = 24;
            Vector3 Point(int ring, int side)
            {
                float latitude = ring * Mathf.Pi * .5f / rings, longitude = side * Mathf.Tau / sides;
                return b.P + new Vector3(Mathf.Cos(latitude) * Mathf.Cos(longitude), Mathf.Sin(latitude), Mathf.Cos(latitude) * Mathf.Sin(longitude)) * blastRadius;
            }
            for (int ring = 0; ring < rings; ring++)
                for (int side = 0; side < sides; side++)
                {
                    var a = Point(ring, side); var c = Point(ring + 1, side + 1);
                    var normal = ((a + c) * .5f - b.P).Normalized();
                    float light = .68f + .32f * Mathf.Max(0, normal.Dot(new Vector3(-.45f, .8f, -.4f).Normalized()));
                    var blastColor = Fade(new Color("ed4939") * light, alpha * .52f);
                    foam.Triangle(a, Point(ring, side + 1), c, blastColor);
                    foam.Triangle(a, c, Point(ring + 1, side), blastColor);
                }
            return;
        }
        if(b.Kind is "arc" or "pull")
        {
            var delta=b.End-b.P; var side=new Vector3(-delta.Z,0,delta.X).Normalized(); var last=b.P;
            int segments=b.Kind=="arc"?7:4;
            for(int i=1;i<=segments;i++)
            {
                var p=b.P.Lerp(b.End,i/(float)segments);
                if(i<segments) p+=side*(b.Kind=="arc"?(i%2==0?-.12f:.12f):.025f);
                foam.Ribbon(last,p,b.Kind=="arc"?.021f:.012f,b.Kind=="arc"?.021f:.012f,Fade(b.Kind=="arc"?Aqua:Cream,alpha*.85f)); last=p;
            }
            return;
        }
        float radius=b.Size>0?b.Size:1.3f;
        bool aura=b.Kind=="aura"; float r=radius*(aura?.82f+t*.18f:.3f+t*.7f);
        var color=b.Kind=="explosion"?Cream:Aqua;
        int arms=aura?3:5;
        for(int i=0;i<arms;i++)
        {
            float start=i*Mathf.Tau/arms+t*(aura?1.5f:.2f);
            foam.Arc(b.P,r,start,aura?1.45f:.68f,aura?.018f:.025f,Fade(color,alpha*(aura?.38f:.65f)),18);
        }
    }

    void SyncEncounters(Voyage v)
    {
        livePlaces.Clear();
        foreach(var p in v.World.Places)
        {
            if(p.Kind is not (PlaceKind.Treasure or PlaceKind.Barrel)) continue;
            if(v.World.Depletion.GetValueOrDefault(p.Id)>0) continue;
            if(V2.DistanceSquared(v.Position,p.Position)>1800*1800) continue;
            livePlaces.Add(p.Id);
            if(!encounters.TryGetValue(p.Id,out var encounter))
            {
                encounter=new() {Root=new Node3D(),Place=p}; AddChild(encounter.Root); encounters[p.Id]=encounter;
                if(p.Kind==PlaceKind.Treasure) BuildTreasure(encounter.Root);
                else if(p.Kind==PlaceKind.Barrel) EffectsGeometry.Part(encounter.Root, barrelMesh, barrelMaterial, Vector3.Zero, Vector3.One);
            }
            bool keg = p.Kind==PlaceKind.Barrel;
            encounter.Root.Position=World(p.Position,.048f+Mathf.Sin(time*1.9f+p.Style%29)*.026f);
            encounter.Root.Rotation=new(.08f, keg ? Mathf.DegToRad(p.Style%360) : p.Heading, Mathf.Sin(time*1.6f+p.Style%11)*.045f);
        }
        foreach(var id in encounters.Keys.ToArray()) if(!livePlaces.Contains(id)) {encounters[id].Root.QueueFree();encounters.Remove(id);}
    }
    public static V2 ChestSite(Shore shore,V2 captain)
    {
        var mark = shore.Site(Stop.Cache);
        if (Math.Abs(mark.X-captain.X)<70 && Math.Abs(mark.Y-captain.Y)<68)
            mark.X = captain.X+(captain.X<mark.X-15 ? 70 : -70);
        return mark;
    }

    void SyncChest(Voyage v, bool still)
    {
        if (v.Beach is not { Secret:Secret.Chest, Dug:true } shore)
        {
            if (chest!=null) chest.Visible = false;
            return;
        }
        if (chest==null)
        {
            chest = new Node3D { Visible=false, Rotation=new(0,.22f,0), Scale=Vector3.One*1.48f };
            AddChild(chest);
            lid = BuildTreasure(chest);
            lid.AddChild(SalvageArt.ChestSeal());
            EffectsGeometry.Part(chest,box,EffectsGeometry.Matte("2b2136"),new(0,.273f,0),new(.47f,.013f,.34f));
        }
        if (!chest.Visible)
        {
            chest.Visible = true;
            unearthed = time;
            var site = ChestSite(shore,shore.Position);
            ground = .21f+shore.Map.Height(site)*.01f;
            chest.Position = World(v.Island.Position+site,ground);
        }
        if (unearthed<0) return;
        float age = still ? 1 : time-unearthed;
        float rise = Mathf.SmoothStep(0,.19f,age);
        float open = Mathf.SmoothStep(.17f,.41f,age);
        chest.Position = chest.Position with { Y=ground-.76f*(1-rise) };
        lid!.Rotation = new(-1.86f*open-.12f*Mathf.Sin(open*Mathf.Pi),0,0);
        if (open>=1) unearthed = -1;
    }

    Node3D BuildTreasure(Node3D root)
    {
        EffectsGeometry.Part(root,box,woodDark,new(0,.14f,0),new(.54f,.26f,.4f));
        for(int i=0;i<3;i++)
        {
            foreach(float z in new[]{-.201f,.201f}) EffectsGeometry.Part(root,box,wood,new(0,.062f+i*.078f,z),new(.52f,.067f,.024f));
        }
        var hinge = new Node3D { Position=new(0,.27f,-.204f) };
        root.AddChild(hinge);
        var top = new Vector3(0,0,.204f);
        EffectsGeometry.Part(hinge,ChestArch(.54f,.204f,true),woodDark,top,Vector3.One);
        EffectsGeometry.Part(hinge,box,woodDark,top,new(.54f,.024f,.408f));
        const int slats=9;
        for(int i=0;i<slats;i++)
            EffectsGeometry.Part(hinge,ChestArch(.536f,.208f,false,-Mathf.Pi*.5f+i*Mathf.Pi/slats+.008f,Mathf.Pi/slats-.016f),wood,top,Vector3.One);
        foreach(float x in new[]{-.18f,.18f})
        {
            EffectsGeometry.Part(hinge,ChestArch(.04f,.219f,false),brass,top+Vector3.Right*x,Vector3.One);
            foreach(float z in new[]{-.219f,.219f})
            {
                EffectsGeometry.Part(root,box,brass,new(x,.14f,z),new(.041f,.26f,.025f));
                foreach(float y in new[]{.07f,.205f}) EffectsGeometry.Part(root,sphere,brass,new(x,y,z+Mathf.Sign(z)*.016f),new(.022f,.022f,.016f));
            }
        }
        foreach (float z in new[] { -.216f, .216f })
            EffectsGeometry.Part(root,box,brass,new(0,.265f,z),new(.54f,.04f,.027f));
        EffectsGeometry.Part(root,box,brass,new(0,.278f,.222f),new(.075f,.115f,.03f));
        EffectsGeometry.Part(root,box,brass,new(0,.239f,.246f),new(.062f,.074f,.03f));
        EffectsGeometry.Part(root,sphere,woodDark,new(0,.24f,.266f),new(.014f,.025f,.007f));
        return hinge;
    }
    static ArrayMesh BuildBarrelMesh()
    {
        using var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            var normal = (b-a).Cross(c-a).Normalized();
            st.SetColor(color); st.SetNormal(normal);
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(b);
        }
        Vector3 Point(float x, float r, float angle) => new(x, Mathf.Cos(angle)*r, Mathf.Sin(angle)*r);
        void Strip(float x0, float x1, float r0, float r1, bool metal)
        {
            for (int i=0;i<12;i++)
            {
                float a=i*Mathf.Tau/12+(metal?0:.012f), b=(i+1)*Mathf.Tau/12-(metal?0:.012f);
                var p=Point(x0,r0,a); var q=Point(x1,r1,a); var r=Point(x1,r1,b); var s=Point(x0,r0,b);
                var color=metal?new Color("586268"):new Color(i%3==0?"ad7545":"966039");
                Triangle(p,s,r,color); Triangle(p,r,q,color);
            }
        }
        float[] xs=[-.31f,-.23f,0,.23f,.31f], radii=[.185f,.225f,.24f,.225f,.185f];
        for(int i=0;i<4;i++) Strip(xs[i],xs[i+1],radii[i],radii[i+1],false);
        Strip(-.25f,-.20f,.226f,.237f,true); Strip(.20f,.25f,.237f,.226f,true);
        for(int end=-1;end<=1;end+=2) for(int i=0;i<12;i++)
        {
            var a=Point(end*.312f,.182f,i*Mathf.Tau/12); var b=Point(end*.312f,.182f,(i+1)*Mathf.Tau/12);
            if(end>0) Triangle(new(end*.312f,0,0),a,b,new Color("795234"));
            else Triangle(new(end*.312f,0,0),b,a,new Color("795234"));
        }
        void Mark(float x, float z, float w, float d)
        {
            var a = new Vector3(x-w/2, .245f, z-d/2); var b = new Vector3(x+w/2, .245f, z-d/2);
            var c = new Vector3(x+w/2, .245f, z+d/2); var e = new Vector3(x-w/2, .245f, z+d/2);
            Triangle(a, c, b, Aqua); Triangle(a, e, c, Aqua);
        }
        Mark(0, 0, .26f, .092f); Mark(0, 0, .092f, .24f);
        return st.Commit();
    }
    static ArrayMesh ChestArch(float length,float radius,bool caps,float start=-Mathf.Pi*.5f,float sweep=Mathf.Pi)
    {
        using var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Vector3 na,Vector3 nb,Vector3 nc)
        {st.SetNormal(na);st.AddVertex(a);st.SetNormal(nb);st.AddVertex(b);st.SetNormal(nc);st.AddVertex(c);}
        int segments=Math.Max(3,(int)(24*sweep/Mathf.Pi));
        for(int i=0;i<segments;i++)
        {
            float a=start+sweep*i/segments,b=start+sweep*(i+1)/segments;
            var n0=new Vector3(0,Mathf.Cos(a),Mathf.Sin(a));var n1=new Vector3(0,Mathf.Cos(b),Mathf.Sin(b));
            var p0=n0*radius-Vector3.Right*length*.5f;var p1=n0*radius+Vector3.Right*length*.5f;
            var p2=n1*radius+Vector3.Right*length*.5f;var p3=n1*radius-Vector3.Right*length*.5f;
            Triangle(p0,p1,p2,n0,n0,n1);Triangle(p0,p2,p3,n0,n1,n1);
            if(caps)
            {
                Triangle(-Vector3.Right*length*.5f,p0,p3,Vector3.Left,Vector3.Left,Vector3.Left);
                Triangle(Vector3.Right*length*.5f,p2,p1,Vector3.Right,Vector3.Right,Vector3.Right);
            }
        }
        return st.Commit();
    }
    static readonly Vector2[] HeartHalf = [new(0,.52f), new(.36f,.84f), new(.75f,.8f), new(1,.45f), new(.92f,0), new(0,-.96f)];
    static Vector3 SupplyCenter(Encounter e) => e.Root.Position + new Vector3(0,.58f,-.46f);
    public V2? SupplyAt(Camera3D lens, Vector2 cursor, bool hurt)
    {
        foreach (var e in encounters.Values)
        {
            bool barrel = e.Place.Kind == PlaceKind.Barrel;
            if (barrel && !hurt) continue;
            if (barrel && lens.UnprojectPosition(SupplyCenter(e)).DistanceSquaredTo(cursor) <= 20*20) return e.Place.Position;
            var center = e.Root.Position + Vector3.Up * (barrel ? .08f : .23f);
            if (lens.UnprojectPosition(center).DistanceSquaredTo(cursor) <= 27*27) return e.Place.Position;
        }
        return null;
    }
    void DrawSupply(Vector3 center)
    {
        var up = new Vector3(0,.48f,-.88f);
        void Half(float width, Color color)
        {
            Vector3 Point(Vector2 q) => center + Vector3.Right * (q.X * width) + up * (q.Y * Mathf.Abs(width));
            for (int i=1; i<HeartHalf.Length; i++)
                foam.Triangle(center, Point(HeartHalf[i-1]), Point(HeartHalf[i]), color);
        }
        Half(.23f, Ink);
        Half(-.23f, Ink);
        Half(.17f, Aqua);
        Half(-.17f, Aqua);
    }

    void DrawEncounters(Voyage v)
    {
        foreach(var e in encounters.Values)
        {
            if (e.Place.Kind==PlaceKind.Treasure)
            {
                float gleam=Mathf.Pow(Mathf.Max(0,Mathf.Sin(time*1.5f+e.Place.Style%13)),10);
                var center=World(e.Place.Position,.64f);
                var color=Fade(Cream,.6f+gleam*.4f);
                float span=.095f+gleam*.084f;
                var up = new Vector3(0,span,-span);
                foam.Ribbon(center-Vector3.Right*span,center+Vector3.Right*span,.019f,.019f,color);
                foam.Ribbon(center-up,center+up,.017f,.017f,color);
                var water = World(e.Place.Position);
                for (int i=0;i<3;i++) foam.Arc(water,.51f+gleam*.06f,time+i*Mathf.Tau/3,1.47f,.018f,color,14);
                continue;
            }
            if (v.Health < Voyage.MaxHealth) DrawSupply(SupplyCenter(e));
            var p=World(e.Place.Position,.034f);float radius=.32f;
            foam.Arc(p,radius,time*.3f+e.Place.Style%13,.95f,.009f,Fade(Foam,.24f));
            foam.Arc(p,radius*1.1f,time*.3f+e.Place.Style%13+3.2f,.65f,.008f,Fade(Foam,.2f));
        }
        foreach(var place in v.World.Places)
        {
            if(place.Kind!=PlaceKind.Current || V2.DistanceSquared(v.Position,place.Position)>1500*1500) continue;
            var center=World(place.Position,.028f);var dir=World(OceanWorld.FlowDirection(place),0)*100;var side=new Vector3(-dir.Z,0,dir.X);
            for(int lane=-1;lane<=1;lane++) for(int i=0;i<2;i++)
            {
                float x=((i*2.31f+time*.65f+lane*.57f+4.5f)%4.5f)-2.25f;
                float alpha=(1-Mathf.Abs(x)/2.25f)*.16f;
                Vector3 Point(float along)=>center+dir*along+side*(lane*.37f+Mathf.Sin(along*1.7f+lane)*.085f);
                var last=Point(x-.36f);
                // Sparse curved, tapered streaks travel with the current rather than making a dash grid.
                for(int segment=1;segment<=7;segment++)
                {
                    float t=segment/7f;var next=Point(x-.36f+t*.45f);
                    float width=.002f+Mathf.Sin(t*Mathf.Pi)*.008f;
                    foam.Ribbon(last,next,width,width,Fade(Aqua,alpha));last=next;
                }
            }
        }
    }
}
