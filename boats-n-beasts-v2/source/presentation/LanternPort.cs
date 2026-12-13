using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static readonly Color Lamp = new("ffb85440"), Nightwood = new("413049"), Jade = new("127376"), Coral = new("ee553d");
    static readonly Dictionary<bool, ArrayMesh> Houses = new();
    static void House(Sculptor art, Vector3 at, float size, float yaw, bool red)
    {
        if (!Houses.TryGetValue(red, out var mesh)) Houses[red] = mesh = BuildHouse(red);
        art.Append(mesh, art.Transform * new Transform3D(new Basis(Vector3.Up,yaw).Scaled(Vector3.One*size),at));
    }
    static ArrayMesh BuildHouse(bool red)
    {
        var b = new ActorGeometry();
        var tile = red ? Coral : Jade;
        var deep = red ? new Color("98364a") : new Color("153e55");
        var bright = red ? new Color("ff9354") : new Color("39bfab");
        Box(b,P(0,.1f,0),1.87f,.22f,1.37f,Nightwood);
        Box(b,P(0,.68f,0),1.69f,1.14f,1.22f,Linen);
        foreach (int sign in new[]{-1,1})
        {
            foreach(int side in new[]{-1,1}) Box(b,P(sign*.8f,.71f,side*.58f),.11f,1.22f,.11f,Nightwood);
            Box(b,P(0,.32f,sign*.614f),1.72f,.10f,.065f,Wood);
            Box(b,P(sign*.52f,.7f,.623f),.354f,.47f,.085f,Jade);
            Box(b,P(sign*.52f,.7f,.67f),.243f,.362f,.036f,Lamp);
            Box(b,P(sign*.52f,.7f,.694f),.024f,.38f,.032f,Nightwood);
            Box(b,P(sign*.52f,.47f,.68f),.40f,.068f,.18f,Wood);
            Box(b,P(sign*.85f,.71f,.08f),.09f,.45f,.53f,Nightwood);
            Box(b,P(sign*.9f,.71f,.08f),.02f,.33f,.45f,Lamp);
            for(int j=-1;j<=1;j++) Box(b,P(sign*.92f,.71f,.08f+j*.13f),.03f,.39f,.026f,Wood);
        }
        Box(b,P(0,.52f,.633f),.49f,.86f,.094f,Nightwood);
        Box(b,P(0,.50f,.693f),.375f,.80f,.058f,Jade);
        Box(b,P(0,.106f,.76f),.65f,.16f,.42f,Ochre);
        Box(b,P(0,1.11f,0),1.994f,.115f,1.5f,Nightwood);
        for (int side=-1; side<=1; side+=2)
        {
            Vector3 Tile(float u, float t) => P(u*(1.08f-.24f*t),1.13f+.64f*t*t+.14f*u*u,side*(1-t)*.88f);
            b.Polygon([P(side*.839f,1.07f,-.64f),P(side*.839f,1.07f,.64f),P(side*.839f,1.89f,0)], Linen, Vector3.Right*side);
            for(int i=0;i<14;i++)
            {
                float l=i/7f-1, r=(i+1)/7f-1;
                for(int j=0;j<6;j++)
                {
                    float a=j/6f, z=(j+1)/6f;
                    var lift=Vector3.Up*.021f;
                    var tint=tile.Lerp((i+j)%3==0?bright:deep, .09f+.06f*((i*7+j)%5));
                    b.Polygon([Tile(l,a)+lift,Tile(r,a)+lift,Tile(r,z),Tile(l,z)],tint,Vector3.Up);
                    b.Polygon([Tile(l,a),Tile(r,a),Tile(r,a)+lift,Tile(l,a)+lift],deep,side*Vector3.Back);
                }
                b.Tube([Tile(l,0),Tile(r,0)],.045f,deep,5);
            }
            var end=Tile(side,1);
            b.Tube([end,end+P(side*.18f,.16f,0)],.09f,Brass,6);
            b.Sphere(end+P(side*.18f,.16f,0),Vector3.One*.093f,Brass);
            var tassel=Tile(side,0);
            b.Tube([tassel,tassel-Vector3.Up*.36f],.014f,Nightwood,5);
            b.Sphere(tassel-Vector3.Up*.26f,P(.082f,.121f,.082f),Lamp);
        }
        b.Tube(Enumerable.Range(0,15).Select(i=>P((i-7)*.121f,1.8f+.14f*Mathf.Pow((i-7)/7f,2),0)).ToArray(),.074f,deep,6);
        var port = P(0,1.26f,.773f);
        b.Sphere(port,P(.328f,.328f,.126f),Nightwood);
        b.Sphere(port+P(0,0,.061f),P(.265f,.265f,.12f),Brass);
        b.Sphere(port+P(0,0,.112f),P(.213f,.213f,.11f),Lamp);
        Box(b,port+P(0,0,.22f),.038f,.43f,.04f,Jade);
        Box(b,port+P(0,0,.22f),.43f,.038f,.04f,Jade);
        Box(b,P(.51f,1.76f,-.27f),.24f,.89f,.24f,Ochre);
        Box(b,P(.51f,2.19f,-.27f),.34f,.125f,.34f,Brass);
        Box(b,P(.51f,2.26f,-.27f),.22f,.02f,.22f,Nightwood);
        return b.Mesh(DioramaSurface.Material);
    }
    static void Lanterns(Sculptor art, Vector3 a, Vector3 b, int count)
    {
        Vector3 Cable(float t) => a.Lerp(b,t) - Vector3.Up * (.32f * Mathf.Sin(t*Mathf.Pi));
        for(int i=1;i<=count;i++)
        {
            var p=Cable(i/(float)count);
            art.Tube(Cable((i-1)/(float)count),p,.014f,.014f,Nightwood,4);
            if(i==count)continue;
            if(i%2==0)
            {
                art.Tube(p,p-Vector3.Up*.18f,.027f,.027f,Nightwood,5);
                art.Ellipsoid(p-Vector3.Up*.12f,P(.077f,.10f,.077f), Lamp,7,4);
            }
            else art.Face(p-P(.079f,0,0),p+P(.079f,0,0),p+P(.06f,-.22f,.03f),Leaves(i%4==1?Coral:Linen));
        }
    }

    static void Spring(Sculptor art)
    {
        var old = art.Transform;
        art.Transform *= new Transform3D(new Basis(Vector3.Up, -.52f), P(-1.52f, 0, 1.06f));
        var rng = new SeedRandom(514);
        Rock(art, Vector3.Zero, P(1.08f, 1.17f, .89f), 121);
        for (int i = 0; i < 6; ++i)
        {
            float side = i % 2 == 0 ? -1 : 1;
            float height = 1.26f - i * .143f;
            var p = P(side * rng.Range(.42f, .57f), .03f, i * .165f - .14f);
            Rock(art, p, P(.54f, height, .57f), rng.Next(), true);
        }
        Vector3 Flow(float x, float t) => P(x * (.21f + .10f * t * t), 1.125f - 1.08f * t * t, .052f + t * 1.12f + .044f * Mathf.Sin(x * 8));
        for (int i = -4; i < 4; i++)
        {
            var tint = new Color(new Color("29afd3").Lerp(new("b1fff4"), rng.Unit()), .78f);
            for (int j = 0; j < 8; ++j)
            {
                float a = i * .25f, t = j * .125f;
                art.Quad(Flow(a,t),Flow(a+.25f,t),Flow(a+.25f,t+.125f),Flow(a,t+.125f),tint);
            }
        }
        for (int i = 0; i < 19; i++)
            art.Ellipsoid(P(rng.Range(-.34f,.34f),rng.Range(.06f,.19f),rng.Range(1.0f,1.31f)),
                P(.135f,.116f,.124f) * rng.Range(.45f,1.29f), new("dbfff680"), 7, 4);
        art.Transform = old;
    }

    static void Port(Sculptor art, float r)
    {
        var old = art.Transform;
        art.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * (r/2.8f)), Vector3.Zero);
        var rng = new SeedRandom(993);
        for(int i=0;i<12;i++)
        {
            float a=-.24f-i*.276f;
            float height=.38f+Math.Max(0,-Mathf.Sin(a))*rng.Range(.46f,1.12f);
            var foot=P(Mathf.Cos(a)*1.94f,.076f,Mathf.Sin(a)*1.88f);
            Rock(art,foot,P(1.03f,height,.94f),rng.Next());
            Shrub(art,foot+Vector3.Up*(height*.92f),rng.Range(.26f,.45f),rng.Next());
        }
        TreeAt(art,P(-1.18f,.72f,-1.35f),1.96f,141,style:Tree.Blossom);
        TreeAt(art,P(.16f,1.14f,-1.72f),1.74f,18,style:Tree.Cypress);
        TreeAt(art,P(.78f,.91f,-1.70f),1.34f,123,style:Tree.Cypress);
        TreeAt(art,P(1.65f,.64f,-.96f),1.51f,81,style:Tree.Bay);
        Rock(art,P(-.15f,.1f,-.9f),P(2.92f,.84f,1.94f),34);
        House(art,P(.61f,.78f,-.86f),.76f,-.32f,false);
        House(art,P(-.56f,.193f,.19f),.98f,.29f,true);
        TreeAt(art,P(-1.84f,.18f,.32f),1.68f,43,style:Tree.Blossom);
        TreeAt(art,P(1.76f,.17f,-.04f),1.33f,73,style:Tree.Citrus);
        for(int i=0;i<13;i++)
        {
            float a=1.84f+i*.12f;
            var p=P(Mathf.Cos(a)*1.94f,.12f,Mathf.Sin(a)*1.87f);
            Shrub(art,p,rng.Range(.19f,.38f),rng.Next());
        }
        for(int i=0;i<8;i++)
        {
            var p=P(-.24f+i*.211f,.20f,1.15f+.49f*Mathf.Sin(i*.29f));
            art.Boulder(p,P(.34f,.054f,.28f),i%3==0?Sand:Pale,rng.Next());
        }
        Spring(art);
        Dock(art,2.8f);
        foreach (var at in new[]{P(.96f,.18f,3.73f),P(2.17f,.18f,3.73f)})
        {
            art.Tube(at,at+Vector3.Up*.59f,.053f,.043f,Nightwood,6);
            art.Ellipsoid(at+Vector3.Up*.67f,P(.117f,.151f,.117f),Lamp,8,5);
            art.Tube(at+Vector3.Up*.81f,at+Vector3.Up*.91f,.15f,.03f,Jade,6);
            art.Lights.Add((art.Transform*(at+Vector3.Up*.67f),.75f*r/2.8f,false));
        }
        art.Lights.Add((art.Transform*P(-.34f,1.33f,1.26f),.76f*r/2.8f,false));
        var mast=P(1.96f,.18f,1.8f);
        art.Tube(mast,mast+Vector3.Up*1.62f,.056f,.042f,Wood,7);
        art.Ellipsoid(mast+Vector3.Up*1.66f,Vector3.One*.085f,Brass);
        Lanterns(art,P(-1.39f,1.6f,1.18f),mast+Vector3.Up*1.56f,12);
        Barrel(art,P(.93f,.18f,.94f),.37f);
        Barrel(art,P(1.27f,.18f,.87f),.28f);
        art.Transform=old;
    }
}
