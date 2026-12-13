using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static bool OnBridge(Isle place,Vector3 p)
    {
        var bridge = Itinerary.Terrain[(int)place].Summit;
        System.Numerics.Vector2 at = new(p.X*100,p.Z*100);
        return System.Numerics.Vector2.Distance(bridge.Nearest(at),at) < bridge.Width+80;
    }

    static void IslandGarden(Sculptor art, Isle place, IslandShape coast, ref SeedRandom rng)
    {
        bool stone = place is Isle.Wreck or Isle.Crown;
        float phase = rng.Range(0, Mathf.Tau);
        for (int i = 0; i < 61; ++i)
        {
            float a = i * Mathf.Tau / 61 + rng.Range(-.022f,.022f);
            float back = 1-Mathf.SmoothStep(-.69f,.39f,Mathf.Sin(a));
            float bank = .51f + .33f*Mathf.Sin(6*a+phase) + .16f*Mathf.Cos(13*a);
            float rim = coast.Point(a).Length() * .01f;
            float bluff = Mathf.SmoothStep(5.84f, 7.05f, rim);
            if (!stone && back < .4f && rim < 5.88f) continue;
            var p = Around(a,rim - rng.Range(.08f,.24f),.055f);
            if (OnBridge(place,p) || p.Z > 4 && Mathf.Abs(p.X) < 3.2f) continue;
            float width = rng.Range(.32f,.64f) + bank*.45f + bluff*.57f;
            float height = rng.Range(.18f,.35f) + back*back*rng.Range(.32f,1.05f) + .24f*bank + bluff*(.27f + .62f*back);
            if (place == Isle.Crown) height += .39f * (.56f + back) * rng.Unit();
            bool ridge = bluff > .31f || bank > .47f || back > .26f || stone;
            bool town = place == Isle.Village && (Mathf.Abs(p.X) < 4f && p.Z<0 || Mathf.Abs(p.Z+2.3f)<.83f);
            if (ridge && !town) Rock(art,p,P(width,height,width*.88f),rng.Next());
            for (int shard=0; shard<3; shard++)
            {
                var chip = Around(a + rng.Range(-.06f,.06f),rim+rng.Range(-.23f,.27f)+bank*.23f,.064f);
                float size = rng.Range(.052f,.138f);
                art.Tube(chip-Vector3.Up*.09f,chip+Vector3.Up*size,size,size*.58f,stone ? Stone : Sand,5);
            }
            if (bank > .66f && !town)
            {
                var shelf = Around(a-.032f,rim+.18f,.056f);
                Rock(art,shelf,P(.81f,height*.64f,.84f),rng.Next());
                if(!stone) Shrub(art,shelf+Vector3.Up*(height*.56f),rng.Range(.14f,.31f),rng.Next());
            }
            if (place == Isle.Crown)
            {
                if (i%4 == 0) TideCrystal(art,p+Vector3.Up*(height*.69f),.5f+back*.55f);
                continue;
            }
            if (back > .25f && Mathf.Abs(p.X) > 3.28f && i%2 == 0 && !stone && !town)
            {
                var kind = i%4 == 0 ? Tree.Cypress : place == Isle.Orchard ? Tree.Blossom : Tree.Citrus;
                TreeAt(art,p+Vector3.Up*(height*.72f),(.71f+back)*rng.Range(.69f,1.18f),rng.Next(),style:kind);
            }
            if (stone)
            {
                if (i%3==0) DriftCoral(art,p*.939f+Vector3.Up*.12f,ref rng);
                continue;
            }
            if (ridge || bank>.29f) Shrub(art,p*.958f+Vector3.Up*.128f,rng.Range(.21f,.41f),rng.Next());
            for(int j=0;j<4;j++)
            {
                var tuft = Around(a+rng.Range(-.11f,.11f),rim-rng.Range(.32f,.64f)-bank*bank*.43f,.174f);
                if (j==0 && bank>.44f) Shrub(art,tuft,rng.Range(.08f,.18f),rng.Next());
                else Frond(art,tuft,rng.Range(-Mathf.Pi,Mathf.Pi),rng.Range(.13f,.52f),.08f,.17f,Leaves(Fern.Lerp(Leaf,rng.Unit())));
            }
        }
        if (place != Isle.Orchard) return;
        for (int i=0;i<18;i++)
        {
            var cluster = Around(rng.Range(-Mathf.Pi,Mathf.Pi),rng.Range(2.65f,5.17f),Plateau+.007f);
            for (int j=0;j<9;j++)
            {
                var p = cluster + Around(rng.Range(0,Mathf.Tau),rng.Range(0,.41f),0);
                var petal = Around(rng.Range(0,Mathf.Tau),rng.Range(.019f,.05f),0);
                var d = petal.Cross(Vector3.Up)*.52f;
                art.Quad(p-petal,p-d,p+petal,p+d, Blossom.Lerp(Linen,rng.Unit()*.69f),Vector3.Up);
            }
        }
    }

    static void SummitCliffs(Sculptor art, Isle place, IslandShape coast, float depth, ref SeedRandom rng)
    {
        for (int i=0;i<31;i++)
        {
            float a = Mathf.Pi*i/30;
            var p = NativeStage3D.Point(coast.Point(a),-depth);
            if (Mathf.Abs(p.X)<3.12f || OnBridge(place,p)) continue;
            float h = depth*(.46f+.38f*Mathf.Sin(7*a)+rng.Range(-.09f,.15f));
            var rock = p + Around(a,.19f,0);
            Rock(art,rock,P(1.29f,h,1.27f),rng.Next());
            var ledge = rock+Vector3.Up*(h*.86f);
            if (place is Isle.Orchard or Isle.Village) Shrub(art,ledge,.32f,rng.Next());
            if (place==Isle.Crown) TideCrystal(art,ledge,.85f);
            if (place==Isle.Wreck) DriftCoral(art,ledge,ref rng);
        }
        if (place==Isle.Orchard) BlossomFalls(art,coast,depth,ref rng);
    }

    public static System.Numerics.Vector2 BlossomSpring(IslandShape coast) => coast.Point(1.94f);

    static void BlossomFalls(Sculptor art, IslandShape coast, float depth, ref SeedRandom rng)
    {
        var lip = NativeStage3D.Point(BlossomSpring(coast),.17f);
        foreach (int side in new[]{-1,1})
        {
            for (int i=0;i<4;i++)
            {
                var p = lip + P(side*(.66f+i*.084f),-depth-.19f,.42f*side+i*.28f);
                float h = depth+.33f-i*1.14f;
                Rock(art,p,P(.96f,h,.97f),rng.Next());
                Shrub(art,p+Vector3.Up*(h*.87f),.28f,rng.Next());
            }
        }
        var spring = lip+P(.13f,.032f,-.35f);
        art.Ellipsoid(spring,P(.54f,.036f,.42f),new("26bcc5"),16,6);
        for (int i=0;i<8;i++)
        {
            float a = 2.95f+i*.51f;
            var p = spring+P(.55f*Mathf.Cos(a),-.045f,.41f*Mathf.Sin(a));
            art.Ellipsoid(p,P(.18f,rng.Range(.065f,.12f),.14f),Stone,6,4);
        }
        const float shelf = 3.38f;
        Vector3 Flow(float x,float t)
        {
            float arc = Mathf.Max(0,(t-.10f)/.90f);
            return lip+P(x*(.43f+.23f*t)+.08f-.27f*t, .071f-(depth+.20f-shelf)*arc*arc,
                .37f*x-.34f+1.66f*t+.25f*Mathf.Min(6*t,1)*(1-t)+.022f*Mathf.Sin(10*x));
        }
        Cascade(art,Flow,1,ref rng);
        var pool = Flow(0,1)+P(.93f,-.03f,.05f);
        Vector3 Edge(float a) => pool+P(2.38f*Mathf.Cos(a),0,1.13f*Mathf.Sin(a));
        Color Water(float a) => new(.5f+.5f*Mathf.Cos(a),.5f+.5f*Mathf.Sin(a),.63f,.78f);
        for (int i=0;i<32;i++)
        {
            float a = i*Mathf.Tau/32, b = (i+1)*Mathf.Tau/32;
            var u = Edge(a); var v = Edge(b);
            art.Triangle(pool,v,u,new(.5f,.5f,.63f,.78f),Water(b),Water(a),Vector3.Up,Vector3.Up,Vector3.Up);
            art.Quad(u,v,v-Vector3.Up*shelf,u-Vector3.Up*shelf,Stone,(u-pool).Normalized());
            if (i%2!=0 || i==2) continue;
            Rock(art,u-Vector3.Up*shelf,P(.86f,shelf,.68f),rng.Next());
            float h = rng.Range(.6f,.89f);
            Rock(art,u-Vector3.Up*.46f,P(.92f,h,.63f),rng.Next());
            if (i%6==0) Shrub(art,u+Vector3.Up*(.87f*h-.46f),.24f,rng.Next());
        }
        var outlet = Edge(Mathf.Tau/16);
        Vector3 Spill(float x,float t) => outlet+P(.81f*t-.14f+.17f*x,.063f-shelf*t*t,.47f*t-.07f-.33f*x);
        Cascade(art,Spill,.5f,ref rng);
        for (int i=0;i<15;i++)
        {
            float a = 1.15f+i*.047f;
            var rim = NativeStage3D.Point(coast.Point(a),.18f);
            Shrub(art,rim,rng.Range(.18f,.33f),rng.Next());
            int leaves = 3+(int)(7*Mathf.Pow(Mathf.Sin(4*a+.83f),2))+i%3;
            var stem = rim;
            for (int j=0;j<leaves;j++)
            {
                var tip = rim*1.044f+P(.071f*Mathf.Sin(j*.88f+i),-.178f*j-.14f,.04f);
                art.Tube(stem,tip,.024f,.017f,Leaf,5);
                float width = .145f-.073f*j/leaves;
                var side = P((j%2==0 ? 1 : -1)*width,0,.04f);
                var pigment = (i+j)%7==0 ? Blossom : Leaf.Lerp(Fern,rng.Unit());
                art.Ellipsoid(tip+side,P(width,.145f,.079f),new(pigment,.52f),5,3);
                stem = tip;
            }
        }
    }

    static void DriftCoral(Sculptor art, Vector3 p, ref SeedRandom rng)
    {
        var pigment = Coral.Lerp(Blossom,rng.Unit());
        for (int i=-1;i<=1;i++)
        {
            var fork = p+P(i*.13f,rng.Range(.11f,.21f),rng.Range(-.075f,.075f));
            art.Tube(p,fork,.041f,.033f,pigment,5);
            for (int j=0;j<2;j++)
            {
                var tip = fork+P(j*.12f-.042f,rng.Range(.071f,.137f),j*.059f);
                art.Tube(fork,tip,.025f,.016f,pigment.Lightened(.21f),5);
            }
        }
    }

    static void Outcrop(Sculptor art, Isle place, Vector3 spot, float radius, ref SeedRandom rng)
    {
        var old = art.Transform;
        art.Transform = new Transform3D(new Basis(Vector3.Up,rng.Range(-.52f,.42f)).Scaled(Vector3.One*radius),spot);
        if (place == Isle.Village)
        {
            SupplyCrate(art,P(-.28f,0,-.16f),.95f);
            Barrel(art,P(.41f,.02f,.31f),.65f);
            Barrel(art,P(-.44f,.01f,.48f),.43f);
        }
        else
        {
            Rock(art,P(0,-.07f,-.13f),P(1.62f,.96f,1.46f),rng.Next());
            Rock(art,P(-.46f,-.04f,.43f),P(.8f,.61f,.83f),rng.Next());
            if (place == Isle.Orchard)
            {
                Shrub(art,P(.21f,.77f,-.09f),.37f,rng.Next());
                Shrub(art,P(.43f,0,.39f),.38f,rng.Next());
            }
            else if (place == Isle.Crown)
            {
                TideCrystal(art,P(0,.68f,-.12f),1.04f);
                TideCrystal(art,P(.49f,.12f,.35f),.91f);
            }
            else
            {
                art.Tube(P(-.48f,.08f,.17f),P(.36f,1.3f,.19f),.23f,.14f,Wood,7);
                art.Tube(P(.16f,1.03f,.19f),P(.24f,1.16f,.19f),.194f,.19f,Brass,7);
                Barrel(art,P(.44f,0,.38f),.61f);
            }
        }
        art.Transform = old;
    }

    static void TideCrystal(Sculptor art, Vector3 p, float size)
    {
        for (int i = -1; i <= 1; ++i)
        {
            var middle = p+P(.12f*i,.25f,.06f*i)*size;
            var tip = p+P(.27f*i,i==0?.73f:.44f,.14f*i)*size;
            art.Tube(p,middle,.068f*size,.107f*size,new("136b82"),5);
            art.Tube(middle,tip,.107f*size,0,new("4acfb854"),5);
        }
    }

    static void LandingPier(Sculptor art,Isle island)
    {
        var rng = new SeedRandom(174);
        Color silk = island switch
        {
            Isle.Orchard => Blossom, Isle.Village => Jade, Isle.Wreck => Coral, _ => new("8885ff")
        };
        for (int i=0;i<14;i++)
        {
            var step = P((i%2==0 ? -.23f : .23f)+rng.Range(-.09f,.09f),Plateau-.025f,.36f+i*.322f);
            art.Boulder(step,P(.45f,.09f,.31f),Sand.Lerp(Pale,rng.Unit()),rng.Next());
        }
        foreach (int sign in new[] { -1, 1 })
        {
            art.RoundedBox(P(.387f*sign,.06f,6.15f),P(.11f,.19f,2.58f),.022f,Nightwood);
            foreach (float z in new[] { 5.11f, 6.17f, 7.29f })
            {
                var p = P(.468f*sign,0,z);
                art.Tube(p-Vector3.Up*.18f,p+Vector3.Up*.42f,.067f,.062f,Wood,7);
                art.Tube(p+Vector3.Up*.32f,p+Vector3.Up*.374f,.081f,.081f,Brass,8);
                art.Tube(p+Vector3.Up*.398f,p+Vector3.Up*.442f,.078f,.071f,Nightwood,7);
            }
            var post = P(sign*.468f,.38f,5.11f);
            var lamp = post + new Vector3(sign*.13f,0,-.39f);
            art.Tube(post,lamp+Vector3.Up*.31f,.066f,.052f,Nightwood,6);
            art.Tube(post+Vector3.Up*.29f,lamp+Vector3.Up*.29f,.051f,.051f,Nightwood,6);
            art.Tube(post,post+Vector3.Up*.36f,.069f,.056f,Nightwood,6);
            art.Tube(lamp+Vector3.Up*.29f,lamp+Vector3.Up*.365f,.167f,.107f,Brass,7);
            art.Ellipsoid(lamp+Vector3.Up*.52f,P(.14f,.219f,.14f),Lamp,8,5);
            art.Tube(lamp+Vector3.Up*.7f,lamp+Vector3.Up*.845f,.203f,.022f,Jade,7);
            art.Lights.Add((lamp+Vector3.Up*.52f,.74f,false));
            var foot = P(sign*2.11f,Plateau,3.74f);
            var top = foot + Vector3.Up*1.32f;
            art.Tube(foot,top,.088f,.063f,Nightwood,7);
            art.Tube(top,top+Vector3.Up*.18f,.108f,.015f,Brass,7);
            Barrel(art,foot+P(.11f*sign,0,.12f),.42f);
            Vector3 Line(float t) => (lamp+Vector3.Up*.74f).Lerp(top,t)-Vector3.Up*(.28f*Mathf.Sin(t*Mathf.Pi));
            for (int i=0;i<6;i++)
            {
                var a = Line(i/6f);
                var b = Line((i+1)/6f);
                art.Tube(a,b,.016f,.016f,Nightwood,4);
                var tip = a.Lerp(b,.54f)+P(sign*.06f,-.32f,.07f);
                art.Face(a.Lerp(b,.07f),a.Lerp(b,.93f),tip,Leaves(i%2==0 ? Linen : silk));
            }
            art.Face(top,top-Vector3.Up*.43f,top+P(sign*.86f,-.17f,.08f),Leaves(silk));
        }
        for (int i=0;i<16;i++)
        {
            float z = 4.834f+i*.166f;
            var p = P(0,.181f,z);
            art.RoundedBox(p,P(rng.Range(.93f,1.03f),.061f,.157f),.01f,Plank.Lerp(Brass,rng.Range(.06f,.39f)));
            for(int j=0;j<3;j++)
            {
                var grain = p+P(rng.Range(-.29f,.29f),.032f,rng.Range(-.063f,.063f));
                art.Face(grain-P(.14f,0,0),grain+P(.09f,0,.01f),grain+P(.052f,0,.023f),Wood);
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                var nail = p+P(.36f*sign,.03f,0);
                art.Tube(nail,nail+Vector3.Up*.006f,.019f,.019f,Nightwood,5);
            }
        }
    }

    static Node3D BellStand(Sculptor art, Isle place)
    {
        Vector3 At(float y) => NativeStage3D.Point(Shore.Beacon,Plateau+y);
        art.Tube(At(-.02f),At(.114f),.39f,.344f,Stone,8);
        art.Tube(At(.114f),At(.147f),.327f,.327f,Brass,8);
        art.Tube(At(.147f),At(.27f),.235f,.17f,Jade,8);
        art.Tube(At(.27f),At(.358f),.17f,.25f,Brass,8);
        art.Tube(At(.358f),At(.38f),.246f,.24f,Nightwood,8);
        for(int i=-1;i<=1;i+=2)
        {
            var side = Vector3.Right*i;
            var left = At(.16f)+side*.212f;
            var bend = At(.49f)+side*.301f;
            art.Tube(left,bend,.034f,.043f,place == Isle.Crown ? Jade : Brass,6);
            art.Tube(bend,At(.7f)+side*.219f,.043f,.004f,Brass,6);
        }
        var root = art.Finish(place.ToString());
        var fire = new Sculptor(DefaultLandmarkSizes);
        fire.Ellipsoid(At(.531f),P(.152f,.223f,.152f),new("ffcf4840"),10,7);
        fire.Tube(At(.62f),At(.926f)+P(.078f,0,.021f),.132f,0,Lamp,7);
        fire.Lights.Add((At(.593f),1.47f,false));
        var flame = fire.Finish("Flame");
        root.AddChild(flame);
        flame.Visible = false;
        return root;
    }
}

public partial class Beacons
{
    readonly Node3D[] gulls = [Gull(), Gull()];
    readonly Node3D pickle = Gull(true);
    float liftOff, freed, pulseAt = -2;

    public void Pulse(float clock) => pulseAt = clock;

    void LookoutGull(Voyage v,float clock,bool still,float vistaAge)
    {
        pickle.Visible = false;
        if (!v.Gull) freed = clock;
        float spread = 1;
        if (v.Gull && v.Beach is { LookingBack:true } hill)
        {
            var start = NativeStage3D.Point(v.Island.Position+hill.Position,1.42f+hill.Elevation*.01f);
            var end = NativeStage3D.Point(v.Position,5.8f);
            var forward = (end-start) with { Y=0 };
            forward = forward.Normalized();
            var left = Vector3.Up.Cross(forward);
            Vector3 Course(float age)
            {
                if (age>=6)
                {
                    float a = (age-6)*1.2f;
                    return end+left*(8-4*Mathf.Cos(a))+forward*4*Mathf.Sin(a);
                }
                return (start+left*1.2f).BezierInterpolate(start+left*10+forward*2+Vector3.Up*3,
                    end+left*4-forward*9.6f+Vector3.Up*2,end+left*4,age/6);
            }
            float t = still ? .34f : vistaAge;
            pickle.Position = Course(t);
            var flight = (Course(t+.01f)-pickle.Position).Normalized();
            float roll = Mathf.SmoothStep(0,1,t)*.37f-.54f*Mathf.SmoothStep(4.8f,6,t);
            pickle.Rotation = new(Mathf.Asin(flight.Y),Mathf.Atan2(-flight.X,-flight.Z),roll);
        }
        else if (v.Beach is { Secret:Secret.Chest, Exploring:true } beach)
        {
            float age = clock-freed;
            if (v.Gull && (still || age>3)) return;
            var site = beach.Site(Stop.Net);
            spread = Mathf.SmoothStep(0,.23f,age);
            var lift = new Vector3(.78f+1.16f*age,2.5f-.18f*age,2.32f-.79f*age);
            pickle.Position = NativeStage3D.Point(v.Island.Position+site,.22f+beach.Map.Height(site)*.01f)+lift*age;
            float yaw = Mathf.Atan2(-.78f-2.32f*age,-2.32f+1.58f*age);
            pickle.Rotation = new(.33f*spread,yaw,.4f*spread*(1-age/3));
        }
        else if (v.Gull && v.Mode==VoyageMode.Sailing)
        {
            float phase = still ? 0 : Mathf.Min(1,(clock-pulseAt)*.8f);
            float surge = Mathf.Sin(Mathf.Pi*phase);
            float pitch = .36f*Mathf.Sin(Mathf.Tau*phase);
            float bank = still ? 0 : Mathf.Sin(clock*1.6f);
            pickle.Position = NativeStage3D.Point(v.Position,1.53f+.17f*bank+surge*surge)
                + new Vector3(-1.32f-.43f*surge*surge,0,.74f+.22f*bank).Rotated(Vector3.Up,-v.Heading);
            pickle.Rotation = new(pitch,-v.Heading,.14f*bank-pitch);
        }
        else return;
        pickle.Visible = true;
        float flap = still ? 0 : Mathf.Sin(clock*14)*.55f;
        for (int w=0;w<2;w++)
        {
            int sign = w==0 ? -1 : 1;
            pickle.GetChild<Node3D>(w).Rotation = new(0,-sign*1.45f*(1-spread),sign*Mathf.Lerp(-.24f,flap,spread));
        }
    }

    internal static MeshInstance3D Gull(bool lookout=false)
    {
        var body = new ActorGeometry();
        Color white = new("fff4dc"), bill = new("ffad31"), slate = new("26334e");
        body.Sphere(new(0,.13f,0),new(.105f,.1f,.204f),white,9,6);
        body.Sphere(new(0,.22f,-.148f),Vector3.One*.096f,white,9,6);
        body.Tube([new(0,.21f,-.217f),new(0,.19f,-.357f)],[.04f,.006f],bill,6);
        body.Tube([new(0,.13f,.095f),new(0,.18f,.31f)],[.072f,.019f],white,6);
        foreach (int sign in new[]{-1,1})
        {
            body.Sphere(new(sign*.081f,.239f,-.19f),Vector3.One*.017f,slate,6,4);
            body.Tube([new(sign*.045f,.08f,0),new(sign*.045f,0,0)],.014f,bill,5);
        }
        if (lookout)
        {
            body.Sphere(new(0,.32f,-.143f),new(.115f,.058f,.116f),slate,9,5);
            body.Sphere(new(0,.294f,-.223f),new(.106f,.018f,.111f),slate,9,4);
            body.Tube([new(0,.301f,-.143f),new(0,.333f,-.143f)],.114f,bill,10);
        }
        var bird = new MeshInstance3D { Mesh=body.Mesh(DioramaSurface.Material) };
        foreach (int sign in new[]{-1,1})
        {
            var wing = new ActorGeometry();
            Vector3 P(float x,float y,float z) => new(sign*x,y,z);
            var elbow = P(.29f,.093f,-.072f);
            var edge = P(.32f,.06f,.087f);
            wing.Polygon([P(0,0,-.08f),elbow,edge,P(0,0,.14f)],new("b4cbe0"),Vector3.Up);
            wing.Polygon([elbow,P(.54f,.025f,.14f),edge],slate,Vector3.Up);
            bird.AddChild(new MeshInstance3D { Mesh=wing.Mesh(DioramaSurface.Material),Position=P(.058f,.16f,0) });
        }
        return bird;
    }

    void PierGulls(Voyage v,float clock,bool still)
    {
        if (v.Beach==null) liftOff=clock+.94f;
        for (int i=0;i<gulls.Length;i++)
        {
            var bird = gulls[i];
            float t = still ? 0 : Math.Max(0,clock-liftOff-i*.24f);
            bird.Visible = v.Stage==0 && !v.Ended && t<4.8f && System.Numerics.Vector2.Distance(v.Position,v.Dock) < 1600;
            if (!bird.Visible) continue;
            int side = i==0 ? 1 : -1;
            float spread = Mathf.SmoothStep(0,.21f,t);
            float rise = 1-Mathf.Exp(-t*2.5f);
            var pier = NativeStage3D.Point(v.Island.Position+Headlands.Port);
            bird.Position = pier + new Vector3(side*(.468f+1.74f*rise)-.4f*t*t,.442f+rise*1.22f+t*1.82f,6.17f-t*(2.62f+.48f*t));
            bird.Rotation = new(.26f*spread*(1-rise),-.55f*side*(1-rise)+.18f*t,-side*.29f*spread+.09f*t);
            float flap = Mathf.Sin(t*18)*(.88f-.75f*Mathf.SmoothStep(.6f,1.69f,t));
            for (int w=0;w<2;w++)
            {
                int sign = w==0 ? -1 : 1;
                bird.GetChild<Node3D>(w).Rotation = new(0,-sign*1.45f*(1-spread),sign*(flap*spread-.24f));
            }
        }
    }
}
