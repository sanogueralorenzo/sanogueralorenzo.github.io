using Godot;
using BoatsNBeasts.Core;
using static System.MathF;

namespace BoatsNBeasts;

public partial class SeaChoir : Node3D
{
    static readonly Color Ink = new("201934"), Silk = new("463561"), Wine = new("753253"),
        Ivory = new("fff0d0"), Shade = new("c6a9b6"), Gilt = new("edaf56"),
        Coral = new Color("ff432d", .2f), Honey = new Color("ffd76c", .2f),
        Orchid = new("d147a9"), Azure = new("508ae6"), Glass = new("4fd1bc");
    static readonly Dictionary<(Action<ActorGeometry, int>, int), ArrayMesh> Cache = new();
    readonly List<MeshInstance3D> parts = new();
    MeshInstance3D body = null!;
    static readonly StringName Hit = "hit";
    bool flashing;

    MeshInstance3D Add(Node3D parent, Action<ActorGeometry, int> draw, int side = 0)
    {
        if (!Cache.TryGetValue((draw, side), out var mesh))
        {
            var b = new ActorGeometry();
            draw(b, side);
            Cache[(draw, side)] = mesh = b.Mesh(DioramaSurface.Material);
        }
        var part = new MeshInstance3D { Mesh = mesh };
        part.SetInstanceShaderParameter("subject", .56f);
        parent.AddChild(part);
        parts.Add(part);
        return part;
    }

    public static Node3D Build(EnemyKind kind)
    {
        var choir = new SeaChoir();
        void Pair(Action<ActorGeometry, int> form)
        {
            choir.Add(choir.body, form, -1);
            choir.Add(choir.body, form, 1);
        }
        choir.body = choir.Add(choir, kind switch
        {
            EnemyKind.Knell => Knell,
            EnemyKind.Bloom => Bloom,
            EnemyKind.Quill => Quill,
            EnemyKind.Cantor => Cantor,
            _ => Vesper
        });
        switch (kind)
        {
            case EnemyKind.Knell:
                Pair(Hand);
                choir.Add(choir.body, Pennants).SetInstanceShaderParameter("ink_trail", true);
                break;
            case EnemyKind.Bloom:
                for (int i = 0; i < 6; i++) choir.Add(choir.body, Petal);
                break;
            case EnemyKind.Quill:
                Pair(Blade);
                choir.Add(choir.body, Streamer).SetInstanceShaderParameter("ink_trail", true);
                break;
            case EnemyKind.Cantor: Pair(Harp); break;
            case EnemyKind.Vesper:
                Pair(Organ);
                var face = choir.Add(choir, Lens);
                choir.Add(face, Halo);
                choir.Add(face, Mask, -1);
                choir.Add(face, Mask, 1);
                break;
        }
        return choir;
    }

    public static void Animate(Node3D root, Enemy e, float clock)
    {
        var choir = (SeaChoir)root;
        float flash = e.Health > 0 ? e.HitFlash * (e.Kind==EnemyKind.Vesper ? 2 : 5) : 0;
        if (flash > 0 || choir.flashing)
        {
            foreach (var part in choir.parts) part.SetInstanceShaderParameter(Hit, flash);
            choir.flashing = flash > 0;
        }
        float t = clock * e.SpeedMultiplier + e.Id * 2.4f;
        float follow = Mathf.SmoothStep(.83f, 1, e.Recovery);
        float charge = Mathf.SmoothStep(0, 1, e.Windup) + follow;
        float release = e.Recovery * (1 - follow);
        var body = choir.body;
        var parts = choir.parts;
        float lift = .026f * Sin(t * 3);
        switch (e.Kind)
        {
            case EnemyKind.Knell:
                float clap = Mathf.SmoothStep(.86f,1,e.Windup)+e.Recovery*e.Recovery;
                float spread = charge*(1-clap);
                body.Position = new(0,lift+.12f*spread-.034f*clap,.08f*spread-.11f*clap);
                body.Rotation = new(.23f*spread-.24f*clap,0,.14f*Sin(t*4)*(1-charge));
                for (int i = 0; i < 2; i++)
                {
                    float s = i*2-1;
                    float row = s*Sin(t*4)*(1-charge);
                    var hand = parts[i+1];
                    hand.Position = new(s*(.21f+.044f*spread-.13f*clap),.34f+.071f*spread,-.15f*clap);
                    hand.Rotation = new(.18f*row+.33f*clap,s*(.63f*row-.21f*spread+1.61f*clap),
                        s*(.34f*Cos(t*4)*(1-charge)+1.16f*spread));
                }
                break;
            case EnemyKind.Bloom:
                body.Position = new(0, .08f + lift + .04f * charge, 0);
                body.Rotation = new(0, t * .58f + charge * 1.6f, 0);
                for (int i = 0; i < 6; i++)
                {
                    float yaw = i * Tau / 6;
                    var petal = parts[i + 1];
                    petal.Position = new(.1f * Sin(yaw), .03f, .1f * Cos(yaw));
                    petal.Rotation = new(.09f + .07f * Sin(t * 2 + i) + 1.34f * charge, yaw, 0);
                }
                break;
            case EnemyKind.Quill:
                float bank = Sin(e.Time * 2 + e.Id);
                body.Position = new(0, .16f + lift + .13f * charge, 0);
                body.Rotation = new(.15f * charge - .19f * release, 0, .32f * bank * (1 - charge));
                for (int i = 0; i < 2; i++)
                {
                    float s = i * 2 - 1;
                    parts[i + 1].Rotation = new(0, s * (-.98f * charge + .36f * release),
                        s * (.32f + .23f * Sin(5 * t) - .3f * charge));
                }
                parts[3].Rotation = new(.13f + .05f * Sin(t * 6), .35f * bank, 0);
                break;
            case EnemyKind.Cantor:
                float chord = Mathf.SmoothStep(0, .56f, e.Windup) + follow;
                body.Position = new(0, lift + .09f * charge, 0);
                body.Rotation = new(.06f * Sin(t * 2), 0, .09f * Cos(t * 2));
                for (int i = 0; i < 2; i++)
                {
                    float s = i * 2 - 1;
                    var harp = parts[i + 1];
                    harp.Position = new(s * .1f, .03f + .1f * chord, 0);
                    harp.Scale = new(1, .75f + .25f * chord, 1);
                    harp.Rotation = new(.93f + .12f * Sin(t * 3) - .72f * chord, 0,
                        s * (-.14f - .37f * chord - .39f * charge - .63f * release));
                }
                break;
            case EnemyKind.Vesper: choir.Sing(e, clock, charge, release); break;
        }
    }

    static Vector3[] Rim(float y, float r, int n = 12)
    {
        var ring = new Vector3[n];
        for (int i = 0; i < n; i++) ring[i] = new(r * Cos(Tau * i / n), y, r * Sin(Tau * i / n));
        return ring;
    }

    static void Knell(ActorGeometry b, int _)
    {
        b.Loft([Rim(-.08f,.17f),Rim(.052f,.23f),Rim(.093f,.33f),Rim(.159f,.33f),Rim(.19f,.28f),
            Rim(.33f,.237f),Rim(.49f,.2f),Rim(.55f,.108f)],[Ink,Wine,Gilt,Honey,Ink,Ink,Gilt]);
        for (int i=0;i<12;i++)
        {
            float a = Tau*i/12;
            Vector3 Tile(float u,float h,float r) => new(r*Sin(a+u),h,r*Cos(a+u));
            float edge = i==6 ? .41f : .215f+.054f*(i%2);
            var tip = Tile(0,edge,.366f-.29f*edge);
            var normal = Tile(0,.54f,1);
            var left = Tile(-.25f,edge+.037f,.343f-.29f*edge);
            var right = Tile(.25f,edge+.037f,.343f-.29f*edge);
            var crown = Tile(0,.54f,.17f);
            b.Polygon([left,tip,crown,Tile(-.25f,.49f,.207f)],Ivory,normal);
            b.Polygon([tip,right,Tile(.25f,.49f,.207f),crown],i%2==0 ? Shade : Ivory,normal);
            b.Tube([left,tip,right],.012f,Gilt,4);
        }
        b.Sphere(new(0,.383f,-.249f),new(.195f,.147f,.084f),Ink);
        b.Sphere(new(0,.395f,-.301f),new(.135f,.094f,.057f),Coral);
        b.Crystal(new(0,.416f,-.359f),new(.043f,.087f,.023f),Honey);
        for (int side=-1;side<=1;side+=2)
        {
            Vector3 P(float x,float y,float z) => new(x*side,y,z);
            b.Tube([P(.018f,.469f,-.311f),P(.136f,.533f,-.249f),P(.233f,.56f,-.114f)],
                [.024f,.048f,.002f],Ivory,6);
            b.Tube([P(.045f,.53f,0),P(.107f,.681f,0),P(0,.736f,0)],.029f,Gilt,6);
        }
        b.Crystal(new(0,.591f,.044f),new(.114f,.108f,.129f),Coral);
    }

    static void Pennants(ActorGeometry b, int _)
    {
        for (int side=-1;side<=1;side+=2)
        {
            Vector3 P(float x,float y,float z) => new(x*side,y,z);
            b.Tube([P(0,.59f,.066f),P(.191f,.659f,.169f),P(.31f,.544f,.34f),P(.226f,.41f,.57f)],
                [.025f,.087f,.069f,.002f],new("ef3447"),5);
            b.Tube([P(.03f,.614f,.072f),P(.186f,.586f,.082f),P(.276f,.48f,.216f),P(.365f,.44f,.336f)],
                [.018f,.063f,.042f,.001f],Wine,5);
        }
    }

    static void Hand(ActorGeometry b, int s)
    {
        Vector3 P(float x, float y, float z) => new(x * s, y, z);
        b.Tube([P(-.04f,0,0), P(.096f,.016f,.034f), P(.195f,-.13f,0)], [.063f,.072f,.11f], Ink, 7);
        b.Tube([P(.161f,-.072f,.01f), P(.18f,-.107f,0)], .112f, Gilt, 8);
        b.Sphere(P(.239f,-.14f,-.02f),new(.105f,.06f,.123f),Ivory);
        b.Crystal(P(.243f,-.081f,-.021f),new(.075f,.04f,.082f),Wine);
        b.Crystal(P(.243f,-.063f,-.021f),new(.05f,.04f,.061f),Coral);
        for (int j = 0; j < 4; j++)
        {
            float z = (j - 1.5f) * .059f;
            float x = .41f - 2 * z * z - j * .009f;
            b.Tube([P(.26f,-.14f,z), P(x - .045f,-.154f,z * 1.25f), P(x,-.24f,z * 1.45f)],
                [.033f,.032f,.02f], j == 2 ? Gilt : Ivory, 6);
        }
        b.Tube([P(.22f,-.145f,-.067f), P(.235f,-.18f,-.168f), P(.28f,-.235f,-.18f)], [.049f,.039f,.02f], Ivory, 6);
    }

    static void Bloom(ActorGeometry b, int _)
    {
        b.Sphere(new(0,.025f,0),new(.23f,.13f,.23f), Ink);
        b.Sphere(new(0,.19f,0),new(.17f,.19f,.17f), Coral);
        b.Sphere(new(0,.29f,0),new(.129f,.103f,.129f), Honey);
        for (int i = 0; i < 6; i++)
        {
            var d = new Vector3(Cos(i * Tau / 6), 0, Sin(i * Tau / 6));
            b.Tube([d * .14f, d * .235f + Vector3.Up * .084f, d * .376f + Vector3.Up * .12f],
                [.045f,.073f,.001f], Orchid, 5);
        }
    }

    static void Petal(ActorGeometry b, int _)
    {
        Vector3 a = new(0,0,.047f), ridge = new(0,.25f,.194f), tip = new(0,.596f,-.042f);
        for (int side = -1; side <= 1; side += 2)
        {
            var edge = new Vector3(side * .153f,.28f,.145f);
            var lip = new Vector3(side * .102f,.413f,.114f);
            b.Polygon([a, edge, ridge], Ink, Vector3.Back);
            b.Polygon([edge, lip, ridge], Wine, Vector3.Back);
            b.Polygon([ridge, lip, tip], side == 1 ? Ivory : Orchid, Vector3.Back);
            b.Tube([edge, lip, tip], [.011f,.017f,.006f], Gilt, 5);
            b.Polygon([a, edge, lip, tip, new(0,.263f,.095f)], Orchid, Vector3.Forward);
        }
        b.Tube([a, new(0,.232f,.092f), tip], [.013f,.023f,.001f], Honey, 5);
    }

    static void Quill(ActorGeometry b, int _)
    {
        Vector3 point = new(0,-.075f,-.516f), crest = new(0,.205f,-.05f), tail = new(0,.103f,.28f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 corner = new(.163f * s,0,.15f);
            b.Polygon([point, crest, corner], Ink, Vector3.Up);
            b.Polygon([corner, crest, tail], Azure, Vector3.Up);
            b.Polygon([point,corner,tail], Ink, Vector3.Down);
            b.Tube([point,corner], [.005f,.026f], Gilt, 5);
            b.Tube([new(s*.063f,.14f,-.016f), new(s*.106f,.21f,.137f), new(s*.13f,.11f,.26f)],
                [.038f,.029f,.001f], Ivory, 6);
        }
        b.Sphere(new(0,.094f,-.16f),new(.078f,.084f,.127f),Coral);
        b.Tube([new(0,.205f,-.05f), point], [.026f,.001f], Honey, 5);
    }

    static void Blade(ActorGeometry b, int s)
    {
        Vector3 P(float x, float y, float z) => new(s * x, y, z);
        var shoulder = P(.165f,0,.29f);
        var elbow = P(.43f,.08f,-.04f);
        var tip = P(.69f,.125f,.13f);
        var front = P(.04f,.013f,-.287f);
        var fold = P(.29f,.186f,.087f);
        b.Polygon([front, elbow, fold], Ivory, Vector3.Up);
        b.Polygon([elbow, tip, fold], Ink, Vector3.Up);
        b.Polygon([front, shoulder, fold], Azure, Vector3.Up);
        b.Polygon([shoulder,fold,tip], Ink, Vector3.Up);
        b.Polygon([front,elbow,tip,shoulder], Silk, Vector3.Down);
        b.Polygon([fold, tip, P(.36f,.07f,.22f)], Shade, Vector3.Up);
        b.Tube([front,elbow,tip],[.021f,.021f,.001f], Gilt, 5);
        b.Tube([fold, tip],[.024f,.001f], Azure, 5);
    }

    static void Streamer(ActorGeometry b, int _)
    {
        for (int i = -1; i <= 1; i++)
        {
            Vector3 P(float u, float edge)
            {
                float width = (1 - u) * (i == 0 ? .111f : .042f);
                return new(i * (.093f + u * .23f) + width * edge + .08f * Sin(6 * u + i),
                    .046f + .065f * Sin(8 * u + i) + .031f * edge, .105f + u * (1.12f + i * .13f));
            }
            for (int j = 0; j < 9; j++)
            {
                float a = j / 9f, c = (j + 1) / 9f;
                b.Polygon([P(a,-1),P(c,-1),P(c,1),P(a,1)], i == 0 ? Ink : Azure, Vector3.Up);
            }
            for (int j = 0; j < 3; j++)
                b.Sphere(P(1 + .12f * j,0), Vector3.One * (.032f - .01f * j), Ink, 6, 4);
        }
    }

    static void Pipe(ActorGeometry b, Vector3 from, Vector3 to, float width, Color enamel)
    {
        var axis = (to - from).Normalized();
        var rim = to - width * .48f * axis;
        b.Tube([from, rim], [width * .57f,width * .85f], enamel, 8);
        b.Tube([rim, to], [width * .91f,width * 1.14f], Gilt, 8);
        b.Tube([to, to + width * .06f * axis], width * .78f, Ink, 8);
        b.Tube([to + width * .06f * axis, to + width * .13f * axis], width * .45f, Coral, 6);
    }

    static void Cantor(ActorGeometry b, int _)
    {
        b.Loft([Rim(-.15f,.147f), Rim(.113f,.269f), Rim(.18f,.233f), Rim(.214f,.172f),
            Rim(.316f,.162f), Rim(.408f,.077f)], [Ink, Silk, Glass, Ink, Gilt]);
        b.Crystal(new(0,.407f,0),new(.105f,.164f,.105f), Coral);
        b.Crystal(new(0,.386f,-.084f),new(.041f,.066f,.042f), Honey);
        for (int s = -1; s <= 1; s += 2)
        {
            b.Tube([new(.025f * s,.18f,-.215f), new(.173f * s,.358f,-.144f), new(.18f * s,.495f,-.062f)],
                [.016f,.092f,.001f], Ivory, 5);
            b.Tube([new(.08f * s,.17f,-.156f), new(.19f * s,.205f,.09f), new(.22f * s,.12f,.37f),
                new(.147f*s,.02f,.51f)], [.045f,.08f,.041f,.002f], Glass, 5);
        }
    }

    static void Harp(ActorGeometry b, int s)
    {
        Vector3 P(float x, float y, float z) => new(s * x, y, z);
        b.Tube([P(0,.015f,0),P(.164f,.204f,0),P(.218f,.45f,0),P(.164f,.64f,0)],
            [.111f,.097f,.077f,.034f], Ink, 7);
        b.Tube([P(.05f,.032f,0),P(.218f,.151f,0),P(.286f,.45f,0),P(.181f,.728f,0)],
            [.045f,.063f,.051f,.001f], Glass, 6);
        for (int i = 0; i < 3; i++)
        {
            float x = i * .098f;
            Pipe(b, P(.01f + x * .69f,.06f,0), P(x,.49f + .145f * i,-.065f - .044f * i), .067f, i == 1 ? Glass : Ivory);
        }
        b.Tube([P(-.04f,.23f,-.04f),P(.229f,.269f,-.106f)], .027f, Gilt, 5);
    }
}
