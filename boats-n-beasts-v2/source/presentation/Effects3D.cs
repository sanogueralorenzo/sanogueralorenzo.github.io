using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

// Presentation only. Samples actual simulation positions; never advances or changes the voyage.
public partial class Effects3D : Node3D
{
    static readonly Color Foam = new("f5ebcd"), Aqua = new("82dcca"), Coral = new("ff765a"),
        Cream = new("ffd382"), Gold = new("ffb238");
    readonly List<Sample> wake = new(80);
    readonly Dictionary<string, Encounter> encounters = new();
    readonly HashSet<string> livePlaces = new();
    MultiMesh balls = null!;
    EffectsGeometry foam = null!;
    Mesh box = null!, sphere = null!, barrelMesh = null!;
    StandardMaterial3D barrelMaterial = null!;
    StandardMaterial3D wood = null!, woodDark = null!, brass = null!;
    float time, sampleClock;
    int ballCount;
    bool initialized;
    readonly record struct Sample(Vector3 P, Vector3 Forward, float Born);
    sealed class Encounter { public Node3D Root = null!; public Place Place = null!; }
    static Vector3 World(V2 p, float height = .035f) => new(p.X * .01f, height, p.Y * .01f);
    static Color Fade(Color color, float alpha) => new(color, Mathf.Clamp(alpha, 0, 1));

    void EnsureReady()
    {
        if (initialized) return;
        initialized = true; foam = new(this, true);
        box = EffectsGeometry.BeveledBox();
        sphere = new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 12, Rings = 6 };
        balls = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = sphere, InstanceCount = 1024, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D { Multimesh = balls, MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .82f }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        wood = EffectsGeometry.Matte("a36a43"); woodDark = EffectsGeometry.Matte("6d4335"); brass = EffectsGeometry.Matte("f0c477");
        barrelMesh = BuildBarrelMesh();
        barrelMaterial = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .9f };
    }
    static void AddSample(List<Sample> history, Sample sample, int max)
    {
        if (history.Count > 0 && history[^1].P.DistanceSquaredTo(sample.P) > 16) history.Clear();
        history.Add(sample); if (history.Count > max) history.RemoveAt(0);
    }
    void DrawWake(List<Sample> history, float width, float life, float strength)
    {
        for (int i = 1; i < history.Count; i++)
        {
            var previous = history[i - 1]; var sample = history[i];
            float age = (time - sample.Born) / life;
            if (age >= 1) continue;
            var side = new Vector3(-sample.Forward.Z, 0, sample.Forward.X);
            float travel = sample.P.DistanceTo(previous.P);
            if (travel < .015f) continue;
            float opacity = MathF.Pow(1 - age, 1.6f) * strength;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float angle = sample.P.X * 13.1f + sample.P.Z * 11.7f + sign * 2;
                float bias = .5f + .37f * MathF.Sin(angle) + .13f * MathF.Sin(angle * 1.52f);
                if (bias < .24f) continue;
                var start = sample.P + side * sign * (width + .39f * age + .20f * bias);
                var end = start - sample.Forward * (travel * (.95f + 1.05f * bias) + .10f * age)
                    + side * sign * (.055f + age * .13f);
                var ridge = start.Lerp(end, .52f) - side * sign * (.03f + bias * .051f);
                float edge = (.024f + bias * .039f) * Mathf.Lerp(.7f, 1, strength);
                var color = Fade(Aqua.Lerp(Foam, bias * strength), opacity * (.56f + .30f * bias));
                foam.Triangle(start, ridge + side * edge, end, color);
                foam.Triangle(start, end, ridge - side * edge, color);
            }
        }
    }

    void Ball(Vector3 p, Vector3 scale, Color color)
    {
        if(ballCount>=1024 || scale.X<.002f) return;
        balls.SetInstanceTransform(ballCount,new Transform3D(Basis.Identity.Scaled(scale),p));
        balls.SetInstanceColor(ballCount++,color);
    }
    void SyncEncounters(Voyage v)
    {
        livePlaces.Clear();
        foreach(var p in v.World.Places)
        {
            if(p.Kind is not (PlaceKind.Treasure or PlaceKind.Barrel)) continue;
            if(v.World.Depletion.Contains(p.Id)) continue;
            if(V2.DistanceSquared(v.Position,p.Position)>1800*1800) continue;
            livePlaces.Add(p.Id);
            if(!encounters.TryGetValue(p.Id,out var encounter))
            {
                encounter=new() {Root=new Node3D(),Place=p}; AddChild(encounter.Root); encounters[p.Id]=encounter;
                if(p.Kind==PlaceKind.Treasure) BuildTreasure(encounter.Root);
                else if(p.Kind==PlaceKind.Barrel) EffectsGeometry.Part(encounter.Root, barrelMesh, barrelMaterial, Vector3.Zero, Vector3.One);
            }
            encounter.Root.Position=World(p.Position,p.Kind==PlaceKind.Barrel?.045f+Mathf.Sin(time*1.9f+p.Style%29)*.018f:p.Kind==PlaceKind.Treasure?.055f:.02f);
            encounter.Root.Rotation=p.Kind==PlaceKind.Barrel
                ? new(.08f, p.Style % 360 * Mathf.Pi / 180, Mathf.Sin(time*1.6f+p.Style%11)*.045f)
                : new(0, p.Kind==PlaceKind.Treasure?p.Heading:0, 0);
        }
        foreach(var id in encounters.Keys.ToArray()) if(!livePlaces.Contains(id)) {encounters[id].Root.QueueFree();encounters.Remove(id);}
    }
    void BuildTreasure(Node3D root)
    {
        EffectsGeometry.Part(root,box,woodDark,new(0,.14f,0),new(.54f,.26f,.4f));
        for(int i=0;i<3;i++)
        {
            foreach(float z in new[]{-.201f,.201f}) EffectsGeometry.Part(root,box,wood,new(0,.062f+i*.078f,z),new(.52f,.067f,.024f));
        }
        EffectsGeometry.Part(root,ChestArch(.54f,.204f,true),woodDark,new(0,.27f,0),Vector3.One);
        const int slats=9;
        for(int i=0;i<slats;i++)
            EffectsGeometry.Part(root,ChestArch(.536f,.208f,false,-Mathf.Pi*.5f+i*Mathf.Pi/slats+.008f,Mathf.Pi/slats-.016f),wood,new(0,.27f,0),Vector3.One);
        foreach(float x in new[]{-.18f,.18f})
        {
            EffectsGeometry.Part(root,ChestArch(.04f,.219f,false),brass,new(x,.27f,0),Vector3.One);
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
    }
    static ArrayMesh BuildBarrelMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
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
        var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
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
    void DrawEncounters(Voyage v)
    {
        foreach(var e in encounters.Values)
        {
            if (e.Place.Kind==PlaceKind.Treasure)
            {
                float gleam=Mathf.Pow(Mathf.Max(0,Mathf.Sin(time*1.5f+e.Place.Style%13)),10);
                var center=World(e.Place.Position,.64f);
                var color=Fade(Cream,.23f+gleam*.67f);
                foam.Ribbon(center-Vector3.Right*.10f,center+Vector3.Right*.10f,.012f,.012f,color);
                foam.Ribbon(center-Vector3.Back*.10f,center+Vector3.Back*.10f,.012f,.012f,color);
                continue;
            }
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
    readonly List<(GameEvent Effect, float Born)> bursts = new();
    public static V2 Demo(float t) => Voyage.First + new V2(-Mathf.Cos(t * .42f), Mathf.Sin(t * .42f)) * 236;
    public void Reset()
    {
        wake.Clear();
        bursts.Clear();
        foreach (var e in encounters.Values) e.Root.QueueFree();
        encounters.Clear();
        time = sampleClock = 0;
    }
    public void Effect(GameEvent ev) => bursts.Add((ev, time));
    public void Sync(Voyage v, float clock, float dt, bool menu)
    {
        EnsureReady();
        time = clock;
        foam.Begin();
        ballCount = 0;
        if (!menu)
        {
            SyncEncounters(v);
            DrawEncounters(v);
        }
        var ship = World(menu ? Demo(time) : v.Position);
        Minnows(ship, menu ? World(Voyage.First) : ship);
        if ((sampleClock -= dt) <= 0)
        {
            sampleClock = .035f;
            var f = menu ? Demo(time + .01f) - Demo(time) : v.Velocity;
            AddSample(wake, new(ship, World(f, 0).Normalized(), time), 52);
        }
        DrawWake(wake, .33f, 1.45f, .9f);
        var line = v.Wake.Points;
        int count = menu ? 76 : line.Count;
        var color = v.Gold > 0 ? Cream : new Color("77ffe4");
        Vector3 At(int i) => World(menu ? Demo(time - (count - 1 - i) * .162f) : line[i], .052f);
        for (int i = 1; i < count; ++i)
        {
            float opacity = .48f + .5f * Math.Min(1, i / 20f);
            var a = At(i - 1);
            var b = At(i);
            float pulse = .5f + .5f * Mathf.Sin(time * 4.7f - i * .38f);
            float width = .13f + .036f * pulse;
            foam.Ribbon(a, b, width, width, Fade(color, opacity * .22f));
            foam.Ribbon(a, b, .039f, .039f, Fade(color, opacity));
            if ((count - i) % 6 == 0)
            {
                Ball(b, Vector3.One * .106f, Foam);
                float glint = .136f * pulse * pulse;
                foam.Ribbon(b-Vector3.Back*glint,b+Vector3.Back*glint,.025f,.025f,Fade(Foam,pulse));
            }
        }
        if (count > 4)
        {
            var p = At(0);
            foam.Arc(p, .21f + .045f * Mathf.Sin(time * 5), 0, Mathf.Tau, .018f, color);
            Ball(p, Vector3.One * .25f, Gold);
        }
        if (v.Safe || v.Plated)
        {
            for (int i = 0; i < 3; i++)
                foam.Arc(ship, .87f, time * 2 + i * Mathf.Tau / 3, 1.85f, v.Safe ? .052f : .022f, v.Plated ? Cream : color);
        }
        foreach (var p in v.Pearls) Pearl(p);
        foreach (var e in v.Enemies)
        {
            var p = World(e.Position);
            bool boss = e == v.Boss;
            float radius = boss ? 1.6f : .56f;
            for (int i = 0; i < 3; i++)
                foam.Arc(p, radius + .06f * Mathf.Cos(time * 3 + i), i * 2.1f + time * .56f, 1.6f,
                    boss ? .042f : .018f, boss ? Cream : Fade(Foam, .52f));
            if (e.Warning > 0)
            {
                var end = World(e.Position + e.Aim * (boss ? 269 : 403));
                foam.Ribbon(p, end, .7f, .7f, Fade(Coral, .48f));
                var dir = (end - p).Normalized();
                var side = new Vector3(-dir.Z, 0, dir.X);
                for (int i = 0; i < 3; ++i)
                {
                    var tip = p.Lerp(end, ((1 - e.Warning) + i) / 3);
                    foam.Ribbon(tip - dir * .18f + side * .24f, tip, .043f, .043f, Foam);
                    foam.Ribbon(tip - dir * .18f - side * .24f, tip, .043f, .043f, Foam);
                }
            }
        }
        foreach (var d in v.Dangers)
        {
            var p = World(d.Position);
            float radius = d.Radius * .01f;
            float phase = 1 - d.Remaining / d.Duration;
            for (int i = 0; i < 44; ++i)
            {
                Vector3 Point(float a) => p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
                foam.Triangle(p, Point(i * Mathf.Tau / 44), Point((i + 1) * Mathf.Tau / 44), Fade(Coral, .16f + phase * .34f));
            }
            Ball(p, Vector3.One * .2f, Coral);
            foam.Arc(p, .20f, 0, Mathf.Tau, .026f, Cream);
            foam.Arc(p, radius, 0, Mathf.Tau, .044f, Coral, 48);
            foam.Arc(p, radius * phase, 0, Mathf.Tau, .024f, Foam, 48);
        }
        bursts.RemoveAll(b => time - b.Born > .8f);
        foreach (var (ev, born) in bursts) Burst(ev, (time - born) / .8f, ship);
        foam.End();
        balls.VisibleInstanceCount = ballCount;
    }
    void Minnows(Vector3 ship, Vector3 center)
    {
        for (int x = -2; x <= 2; ++x)
        for (int y = -1; y <= 1; ++y)
        {
            int a = Mathf.RoundToInt(center.X / 7) + x, b = Mathf.RoundToInt(center.Z / 7) + y;
            uint seed = SeedRandom.Hash(711, a, b);
            if (seed % 3 != 0) continue;
            float angle = time * .18f + seed % 160;
            var dir = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = new Vector3(-dir.Z, 0, dir.X);
            var group = new Vector3(a * 7, .023f, b * 7) - side * 2.8f;
            for (int i = 0; i < 8; i++)
            {
                var p = group - dir * (i % 4 * .54f + Mathf.Sin(angle * 2 + i) * .16f)
                    + side * (.22f * (i % 4) + (i / 4) * .54f);
                var away = p - ship;
                p += away.Normalized() * Math.Max(0, 2.2f - away.Length());
                var tail = p - dir * .18f + side * (.047f * Mathf.Sin(time * 12 + i));
                var c = new Color(.03f, .14f, .22f, .36f);
                foam.Triangle(p + dir * .16f, p + side * .055f, p - side * .055f, c);
                foam.Triangle(tail, p + side * .055f, p - side * .055f, c);
                foam.Triangle(tail.Lerp(p, .3f), tail + side * .067f, tail - side * .067f, c);
            }
        }
    }
    void Pearl(V2 at)
    {
        float phase = time * 3 + at.X * .02f;
        var p = World(at);
        foam.Arc(p, .32f, 0, Mathf.Tau, .022f, Fade(Cream, .64f));
        foam.Arc(p, .33f, 0, Mathf.Tau, .098f, Fade(Gold, .14f));
        foam.Arc(p, .38f, phase * .6f, 1.26f, .016f, Fade(Foam, .87f), 8);
        p.Y = .22f + .052f * Mathf.Sin(phase);
        Ball(p, Vector3.One * .39f, Gold);
        Ball(p + new Vector3(-.036f, .056f, .033f), Vector3.One * .334f, Cream);
        Ball(p + new Vector3(-.073f, .16f, .085f), Vector3.One * .115f, Foam);
        Ball(p + new Vector3(.062f, .118f, .14f), Vector3.One * .067f, new("ffeeca"));
        float shimmer = Mathf.Pow(Math.Max(0, Mathf.Sin(phase * .6f)), 6);
        var center = p + new Vector3(.18f, .19f, 0);
        foam.Ribbon(center - Vector3.Right * .19f, center + Vector3.Right * .19f, .027f, .027f, Fade(Foam, shimmer));
        foam.Ribbon(center - Vector3.Back * .24f, center + Vector3.Back * .24f, .031f, .031f, Fade(Foam, shimmer));
    }
    void Burst(GameEvent ev, float t, Vector3 ship)
    {
        var p = World(ev.Position);
        float alpha = 1 - t;
        if (ev.Kind == "pearl")
        {
            var bead = p.Lerp(ship, Mathf.SmoothStep(.08f, .87f, t));
            bead.Y += .23f + t * alpha * 7;
            Ball(bead, Vector3.One * .42f * Mathf.SmoothStep(0, .45f, alpha), Gold);
            return;
        }
        if (ev.Loop is { } loop)
        {
            float pull = Mathf.SmoothStep(.1f, .96f, t);
            var prev = World(loop[^1]).Lerp(ship, pull);
            for (int i = 0; i < loop.Length; i++)
            {
                var next = World(loop[i]).Lerp(ship, pull);
                foam.Ribbon(prev, next, .08f, .08f, Fade(ev.Value > 0 ? Cream : Foam, alpha));
                if (ev.Value > 0 && i % 4 == 0)
                {
                    var cross = World(loop[(i + loop.Length / 2) % loop.Length]).Lerp(ship, pull);
                    foam.Ribbon(prev, cross, .016f, .016f, Fade(Foam, alpha * .65f));
                }
                prev = next;
            }
        }
        if (ev.Kind == "thunder" && t < .34f)
        {
            var last = p;
            float power = 1 - t / .34f;
            for (int i=1; i<=14; i++)
            {
                var next = p + new Vector3(.12f*i+.29f*Mathf.Sin(i*14.8f+p.X),i*.83f,-.19f*i);
                var side = Vector3.Right * (.039f * power);
                foam.Triangle(last-side, last+side, next+side, Fade(Foam,power));
                foam.Triangle(last-side, next+side, next-side, Fade(Foam,power));
                side *= 6;
                var aura = Fade(new("94baff"),.27f * power);
                foam.Triangle(last-side,last+side,next+side,aura);
                foam.Triangle(last-side,next+side,next-side,aura);
                last = next;
            }
        }
        if (ev.Kind is not ("splash" or "lantern" or "haul" or "finish" or "hurt" or "blast" or "thunder" or "treasure" or "boss" or "dash")) return;
        bool red = ev.Kind is "hurt" or "blast";
        var color = red ? Coral : ev.Kind is "finish" or "lantern" ? Gold : ev.Kind is "haul" or "treasure" ? Cream : Aqua;
        if (ev.Kind == "finish") foam.Arc(p, 3 * (1 - alpha * alpha), 0, Mathf.Tau, .04f * alpha, Fade(Foam, alpha), 64);
        foam.Arc(p, ev.Kind is "blast" or "thunder" ? ev.Value * .01f : 2 * (1 - alpha * alpha), 0, Mathf.Tau, .072f * alpha, Fade(color, alpha), 42);
        for (int i = 0; i < 22; i++)
        {
            float a = i * 2.4f;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var dot = p + dir * ((.55f + .3f * (i % 6)) * (1 - alpha * alpha));
            dot.Y += t * alpha * (3 + i % 7);
            Ball(dot, Vector3.One * (.14f * alpha), i % 3 == 0 ? Foam : color);
        }
    }
}
