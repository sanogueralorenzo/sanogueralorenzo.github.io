using Godot;
using BoatsNBeasts.Core;
using static Godot.Mathf;

namespace BoatsNBeasts;

public static partial class ShoreChoir
{
    static readonly Color Ink = new("201934"), Plum = new("753253"), Shade = new("422448");
    static readonly Color Gilt = new("edaf56"), Bronze = new("99452b"), Ivory = new("fff0d0"), Ash = new("b3a8bf");
    static readonly Color Coral = new("ff392932"), Honey = new("ffcb5d37"), Eclipse = new("100e25");
    static readonly Dictionary<string, ArrayMesh> Library = new();
    static readonly StringName Hit = "hit";

    sealed partial class Rig : Node3D
    {
        public Action<Enemy, float> Pose = null!;
        public readonly List<MeshInstance3D> Pieces = [];
        public float Flash, Beat, LastPose, Hush;

        public Node3D Part(string name, Action<ActorGeometry> build, Node3D? parent = null)
        {
            if (!Library.TryGetValue(name, out var mesh))
            {
                var b = new ActorGeometry();
                build(b);
                Library.Add(name, mesh = b.Mesh(DioramaSurface.Material));
            }
            var node = new MeshInstance3D { Mesh = mesh };
            node.SetInstanceShaderParameter("subject", .56f);
            (parent ?? this).AddChild(node);
            Pieces.Add(node);
            return node;
        }
    }

    public static Node3D Build(EnemyKind kind)
    {
        var rig = new Rig { Name = kind.ToString() };
        rig.Pose = kind switch
        {
            EnemyKind.Bloom => Bloom(rig),
            EnemyKind.Quill => Quill(rig),
            EnemyKind.Cantor => Cantor(rig),
            EnemyKind.Vesper => Vesper(rig),
            _ => Knell(rig)
        };
        return rig;
    }

    public static void Animate(Node3D root, Enemy e, float clock, Shore shore)
    {
        var rig = (Rig)root;
        float hit = Clamp(e.HitFlash * 8, 0, 1);
        hit *= e.Kind == EnemyKind.Vesper ? .23f : .61f;
        if (e.Kind == EnemyKind.Vesper)
        {
            rig.Beat = MoveToward(rig.Beat, 0, (e.Time-rig.LastPose)*5);
            rig.LastPose = e.Time;
            rig.Hush = shore.Silenced ? SmoothStep(0,.24f,Min(Shore.SilenceDuration-e.AttackClock,e.AttackClock)) : 0;
            foreach (var cue in shore.Warnings)
                if (cue.Owner == e)
                    rig.Beat = Max(rig.Beat,1-SmoothStep(0,.24f,cue.Remaining));
        }
        if (rig.Flash != hit)
        {
            rig.Flash = hit;
            foreach (var piece in rig.Pieces) piece.SetInstanceShaderParameter(Hit, hit);
        }
        rig.Pose(e, clock + e.Id * .87f);
    }

    static Vector3 Radial(float angle, float r, float y) => new(r * Cos(angle), y, r * Sin(angle));
    static Vector3[] Ring(float y, float r, int n = 16) =>
        Enumerable.Range(0, n).Select(i => Radial(i * Tau / n, r, y)).ToArray();

    static void Arc(ActorGeometry b, Vector3 center, float r, float start, float end, float width, Color color)
    {
        int n = CeilToInt((end - start) * 5);
        var path = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = Lerp(start, end, i / (float)n);
            path[i] = center + new Vector3(Cos(a) * r, Sin(a) * r, 0);
        }
        b.Tube(path, width, color, 6);
    }

    static void Fold(ActorGeometry b, Vector3 basePoint, Vector3 left, Vector3 peak, Vector3 right, Color face, Color bevel)
    {
        var n = new Vector3(0, 1, -1);
        b.Polygon([basePoint, left, peak], face, n);
        b.Polygon([basePoint, right, peak], bevel, n);
    }

    static void Slit(ActorGeometry b, Vector3 p, float scale)
    {
        b.Sphere(p, new Vector3(.143f, .073f, .045f) * scale, Eclipse);
        b.Sphere(p + Vector3.Forward * .038f * scale, new Vector3(.099f, .043f, .024f) * scale, Coral);
        b.Crystal(p + Vector3.Forward * .064f * scale, new Vector3(.016f, .046f, .011f) * scale, Honey);
    }

    static void Hand(ActorGeometry b, bool open)
    {
        b.Tube([new(0, -.113f, 0), new(0, -.057f, 0)], [.114f, .089f], Gilt);
        b.Tube([new(0, -.089f, 0), new(0, -.021f, 0)], [.112f, .115f], Ink);
        b.RoundBox(new(0, .023f, 0), new(.222f, .144f, .164f), .044f, Ivory);
        b.Crystal(new(0, .034f, -.083f), new(.057f, .069f, .019f), Bronze);
        b.Crystal(new(0, .035f, -.097f), new(.036f, .052f, .018f), Coral);
        for (int i = 0; i < 4; ++i)
        {
            float x = (i - 1.5f) * .055f;
            float y = .249f - .026f * Abs(i - 1);
            var knuckle = new Vector3(x, .089f, -.007f);
            var joint = new Vector3(x * (open ? 1.34f : 1), open ? y * .75f : .142f, open ? -.009f : -.05f);
            var nail = new Vector3(open ? x * 1.57f : x, open ? y : .118f, open ? -.056f : -.122f);
            b.Tube([knuckle, joint], [.034f, .028f], Ivory, 6);
            b.Sphere(joint, Vector3.One * .031f, Bronze, 7, 4);
            b.Tube([joint, nail], [.03f, open ? .012f : .025f], Ivory, 6);
            b.Sphere(nail, Vector3.One * (open ? .012f : .023f), Gilt, 6, 4);
        }
        b.Tube([new(-.089f, .016f, 0), new(-.157f, .053f, -.036f), new(-.142f, .109f, -.085f)],
            [.045f, .036f, .017f], Ivory, 6);
        b.Ring(new(0, -.084f, 0), .11f, .009f, Gilt);
    }

    static void Braid(ActorGeometry b)
    {
        b.Tube([Vector3.Zero,Vector3.Up*.39f,Vector3.Up],[.046f,.061f,.052f],Ink,7);
        for (int i=0;i<2;i++)
        {
            var strand = new Vector3[12];
            for (int j=0;j<strand.Length;j++)
            {
                float t=j/11f;
                strand[j]=Radial((t*2.4f+i)*Pi,.036f,t);
            }
            b.Tube(strand,.033f,i==0 ? Plum : new("c03945"),5);
        }
        b.Tube([Vector3.Up*.78f,Vector3.Up*.91f],.076f,Gilt,7);
    }

    static void Tie(Node3D cord,Vector3 from,Vector3 to)
    {
        var reach=to-from;
        var turn=new Basis(new Quaternion(Vector3.Up,reach.Normalized()));
        cord.Transform=new(turn*Basis.Identity.Scaled(new(1,reach.Length(),1)),from);
    }

    static Action<Enemy, float> Knell(Rig rig)
    {
        var bell = rig.Part("Knell", b =>
        {
            b.Loft([Ring(-.186f, .291f), Ring(-.144f, .314f), Ring(-.087f, .248f), Ring(.128f, .183f), Ring(.201f, .102f)],
                [Bronze, Gilt, Ink, Gilt]);
            b.Tube([new(0, .184f, 0), new(0, .224f, 0)], [.144f, .099f], Bronze);
            b.Ring(new(0, .214f, 0), .112f, .018f, Gilt);
            Arc(b, new(0, .28f, 0), .077f, -.65f, Pi + .65f, .023f, Gilt);
            b.Crystal(new(0, .281f, 0), new(.026f, .039f, .024f), Honey);
            for (int side=-1;side<=1;side+=2)
            {
                Vector3 P(float x,float y,float z) => new(side*x,y,z);
                b.Tube([P(.01f,.263f,0),P(.157f,.334f,.092f),P(.227f,.284f,.135f),P(.164f,.219f,.092f),P(.01f,.263f,0)],.033f,Plum,7);
                b.Tube([P(.05f,.27f,0),P(.183f,.174f,.213f),P(.263f,.017f,.298f),P(.179f,-.054f,.351f)],
                    [.032f,.061f,.042f,.003f],new("c03945"),6);
            }
            b.Crystal(new(0,.258f,-.027f),new(.071f,.074f,.069f),Coral);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Tau / 12;
                float y = i is 8 or 9 ? .069f : -.074f + .026f * Sin(i * 12.34f);
                Vector3 P(float u, float h) => Radial(a + u, .237f - .318f * h, h);
                b.Polygon([P(.01f, y), P(.5f, y + .033f), P(.5f, .124f), P(.01f, .149f)], i % 3 == 0 ? Gilt : Ivory, Radial(a + .2f, 1, .34f));
                b.Tube([P(.01f, y), P(.5f, y + .033f)], .011f, Bronze, 5);
                b.Sphere(Radial(a, .29f, -.124f), Vector3.One * .019f, Ink, 6, 4);
            }
            Slit(b, new(0, .006f, -.205f), 1.17f);
            b.Sphere(new(0, -.192f, 0), Vector3.One * .077f, Coral);
        });
        var feet = new Node3D[2];
        var fists = new Node3D[2];
        var shoulders = new Node3D[2];
        var cuffs = new Node3D[2];
        for (int i = 0; i < 2; i++)
        {
            feet[i] = rig.Part("Knell boot", b =>
            {
                b.Tube([new(0, .029f, 0), new(0, .259f, .014f)], [.051f, .036f], Ink);
                b.Tube([new(0, .061f, 0), new(0, .089f, 0)], .06f, Gilt);
                b.Sphere(new(0, .042f, -.031f), new(.079f, .043f, .111f), Ink);
            });
            fists[i] = rig.Part("Knell fist", b => Hand(b, false));
            shoulders[i] = rig.Part("Knell cord",Braid);
            cuffs[i] = rig.Part("Knell cord",Braid);
        }
        return (e, t) =>
        {
            float step = Sin(9 * t) * (1 - e.Windup) * (1 - e.Recovery);
            float coil = SmoothStep(0, .88f, e.Windup) + e.Recovery * e.Recovery;
            float strike = SmoothStep(.87f, 1, e.Windup) + e.Recovery * e.Recovery;
            bell.Position = new(0, .392f + .037f * Abs(step) + .086f * coil - .143f * strike, .089f * coil - .19f * strike);
            bell.Rotation = new(.21f + .22f * coil - .7f * strike, .38f * coil - .53f * strike, .142f * step);
            for (int i = 0; i < 2; i++)
            {
                int side = 2 * i - 1;
                feet[i].Position = new(.122f * side, .075f * Max(0, step * side), .105f * Cos(9 * t) * side);
                var fist = fists[i];
                fist.Position = new(side * (.407f + .21f * coil - .31f * strike), .324f + .06f * side * step + .439f * coil - .484f * strike, -.119f - .07f * step * side + .16f * coil - .676f * strike);
                fist.Rotation = new(-1.54f + 1.54f * coil - 2.22f * strike, side * (.09f + .48f * coil), side * (.25f - .78f * coil));
                fist.Scale = new Vector3(side,1,1)*(1.18f+.32f*coil);
                var shoulder=bell.Transform*new Vector3(side*.156f,.078f,.025f);
                var wrist=fist.Transform*new Vector3(0,-.079f,0);
                var elbow=shoulder.Lerp(wrist,.52f)+new Vector3(side*.126f,-.094f-.055f*coil,.114f+.062f*step*side);
                Tie(shoulders[i],shoulder,elbow);
                Tie(cuffs[i],elbow,wrist);
            }
        };
    }

    static Action<Enemy, float> Bloom(Rig rig)
    {
        Color orchid = new("cb4795"), purple = new("592960");
        var seed = rig.Part("Eclipse", b =>
        {
            b.Sphere(Vector3.Zero, new(.19f, .187f, .19f), Ink, 10, 6);
            b.Ring(new(0, .093f, 0), .15f, .027f, Gilt);
            b.Sphere(new(0, .148f, 0), new(.115f, .09f, .115f), Coral);
            b.Sphere(new(0, .184f, 0), new(.083f, .072f, .083f), Eclipse);
            b.Crystal(new(0, .249f, 0), new(.018f, .054f, .064f), Honey);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Tau / 6;
                b.Tube([Radial(a, .068f, -.1f), Radial(a, .093f, -.24f), Radial(a + .69f, .04f, -.309f)],
                    [.037f, .022f, .002f], i % 2 == 0 ? Plum : Ink, 6);
            }
        });
        var petals = new Node3D[8];
        for (int i = 0; i < 8; i++)
        {
            petals[i] = rig.Part("Bloom petal", b =>
            {
                Vector3 mid = new(.229f, .078f, 0), tip = new(.414f, .142f, 0);
                foreach (int side in new[] { -1, 1 })
                {
                    var rim = new Vector3(.256f, .017f, side * .114f);
                    b.Polygon([Vector3.Zero, mid, rim], purple, Vector3.Up);
                    b.Polygon([mid, rim, mid.Lerp(tip, .33f)], side > 0 ? orchid : Plum, Vector3.Up);
                    b.Polygon([mid.Lerp(tip, .33f), rim, tip], side > 0 ? Ivory : Ash, Vector3.Up);
                    b.Tube([rim, tip], .009f, Gilt, 5);
                }
                b.Tube([Vector3.Zero, mid, tip], [.012f, .018f, .004f], orchid, 6);
                b.Sphere(mid, Vector3.One * .03f, Coral, 7, 4);
            });
        }
        return (e, t) =>
        {
            float curl = 1 - SmoothStep(0, .79f, e.Windup) + .46f * e.Recovery;
            float y = .404f + .038f * Sin(3.2f * t) + .109f * e.Windup - .135f * e.Recovery;
            seed.Position = new(0, y + .085f * e.Windup, 0);
            seed.Rotation = new(-.24f, .67f * t, 0);
            for (int i = 0; i < petals.Length; i++)
            {
                float a = Tau * i / 8 + .39f * t + .88f * e.Windup;
                var petal = petals[i];
                petal.Position = new(.103f * Cos(a), y - .056f, -.103f * Sin(a));
                petal.Rotation = new(0, a, .17f * Sin(3 * t + i * 2.41f) + curl * (i % 2 == 0 ? .57f : .28f) - .48f * e.Windup);
                petal.Scale = Vector3.One * (i % 2 == 0 ? .93f : 1.24f);
            }
        };
    }

    static Action<Enemy, float> Quill(Rig rig)
    {
        Color blue = new("4476e1"), sky = new("9aeeff45");
        var body = rig.Part("Quill", b =>
        {
            b.Tube([new(0, -.177f, .173f), new(0, 0, .038f), new(0, .04f, -.204f)], [.031f, .142f, .103f], Ink);
            Fold(b, new(0, .133f, .25f), new(-.176f, 0, .07f), new(0, .144f, -.211f), new(.176f, 0, .07f), blue, Shade);
            foreach (int s in new[] { -1, 1 })
            {
                var point = new Vector3(.155f * s, -.046f, -.566f);
                var ridge = new Vector3(.117f * s, .082f, -.164f);
                Fold(b, ridge, new(.037f * s, -.044f, -.179f), point, new(.185f * s, -.023f, -.26f), Ivory, blue);
                b.Tube([ridge, point], [.016f, .003f], Gilt, 5);
                b.Tube([new(0, -.114f, .089f), new(s * .064f, -.196f, .069f), new(s * .049f, -.3f, .213f)],
                    [.036f, .042f, .003f], Plum, 6);
                b.Tube([new(s * .106f, .071f, -.241f), new(s * .106f, .122f, -.103f), new(s * .217f, .236f, .066f)],
                    [.02f, .052f, .001f], Ivory, 6);
            }
            Slit(b, new(0, .126f, -.204f), .91f);
        });
        var wings = new Node3D[2];
        for (int i = 0; i < 2; i++)
            wings[i] = rig.Part("Quill fold", b =>
            {
                Vector3 peak = new(.197f, .134f, .026f), basePoint = new(0, 0, .235f);
                Vector3 tip = new(.475f, .184f, .411f), rim = new(.247f, -.002f, .34f);
                b.Polygon([Vector3.Zero, peak, basePoint], Ink, Vector3.Up);
                b.Polygon([Vector3.Zero, new(.235f, .044f, -.14f), peak], Gilt, Vector3.Up);
                b.Polygon([new(.235f, .044f, -.14f), peak, tip], Ivory, Vector3.Up);
                b.Polygon([peak, rim, tip], blue, Vector3.Up);
                b.Polygon([basePoint, rim, peak], Shade, Vector3.Up);
                Fold(b, peak, rim, new(.24f, -.049f, .702f), basePoint, blue, Ash);
                b.Tube([new(.235f, .044f, -.14f), tip], [.014f, .002f], sky, 5);
            }, body);
        return (e, t) =>
        {
            float ready = SmoothStep(0, .65f, e.Windup);
            float dive = e.Dash > 0 ? 1 : e.Recovery * e.Recovery;
            body.Position = new(0, .386f + .049f * Sin(4 * t) + .245f * ready - .125f * dive, .155f * ready - .215f * dive);
            body.Rotation = new(-.023f - .17f * ready + .37f * dive, .27f * Sin(t * 3) * (1 - ready), .21f * Cos(t * 4) + dive * .68f);
            for (int i = 0; i < 2; i++)
            {
                int s = 2 * i - 1;
                wings[i].Scale = new(s, 1, 1);
                wings[i].Position = new(s * .079f, 0, -.106f);
                wings[i].Rotation = new(.15f * Cos(t * 4), s * (.08f + .47f * ready - .91f * dive), s * (.23f * Sin(t * 4) + .29f * ready + .68f * dive));
            }
        };
    }

    static Action<Enemy, float> Cantor(Rig rig)
    {
        Color teal = new("109594"), seafoam = new("58f1cf43");
        var body = rig.Part("Cantor", b =>
        {
            b.Loft([Ring(-.422f, .247f), Ring(-.356f, .211f), Ring(-.189f, .128f), Ring(.014f, .184f), Ring(.12f, .071f)],
                [Shade, Ink, Ink, teal]);
            for (int i = 0; i < 10; i++)
            {
                float a = Tau * i / 10;
                var hem = Radial(a, .287f, -.404f + .067f * Sin(i * 6.7f));
                Fold(b, Radial(a, .214f, .051f), Radial(a - .32f, .171f, -.156f), hem, Radial(a + .32f, .171f, -.156f),
                    i % 2 == 0 ? teal : Shade, i % 2 == 0 ? Ink : Plum);
                b.Tube([hem, hem + Vector3.Down * .039f], [.019f, .003f], Gilt, 6);
            }
            b.Ring(new(0, .047f, 0), .187f, .026f, Gilt);
            b.Sphere(new(0, .2f, 0), new(.142f, .172f, .126f), Ink);
            foreach (int s in new[] { -1, 1 })
            {
                Fold(b, new(.012f * s, .313f, -.068f), new(.126f * s, .162f, -.081f), new(.037f * s, .105f, -.177f),
                    new(.142f * s, .383f, -.026f), Ivory, Ash);
                b.Tube([new(0, .067f, .042f), new(.244f * s, .235f, .063f), new(.243f * s, .497f, .067f)],
                    [.021f, .032f, .016f], Gilt, 6);
                b.Crystal(new(.243f * s, .508f, .067f), new(.038f, .099f, .038f), seafoam);
                b.Tube([new(0, .032f, -.104f), new(.355f * s, .119f, .028f)], [.061f, .012f], teal);
            }
            Slit(b, new(0, .222f, -.126f), .84f);
            b.Crystal(new(0, -.099f, -.198f), new(.046f, .149f, .048f), seafoam);
        });
        var arms = new Node3D[2];
        for (int i = 0; i < 2; i++)
            arms[i] = rig.Part("Conductor", b =>
            {
                b.Tube([Vector3.Zero, new(.126f, -.09f, 0), new(.201f, -.035f, -.202f)],
                    [.073f, .062f, .114f], Ink, 8);
                b.Tube([new(.19f, -.04f, -.182f), new(.202f, -.035f, -.21f)], .116f, Gilt, 8);
                b.Sphere(new(.211f, -.028f, -.239f), new(.059f, .062f, .073f), Ivory);
                b.Tube([new(.212f, -.097f, -.218f), new(.343f, .234f, -.371f)], [.022f, .009f], teal, 6);
                b.Crystal(new(.343f, .234f, -.371f), new(.034f, .051f, .036f), seafoam);
            }, body);
        return (e, t) =>
        {
            float call = SmoothStep(0, .36f, e.Windup);
            float beat = SmoothStep(.48f, .61f, e.Windup) * (1 - SmoothStep(.61f, .83f, e.Windup))
                + SmoothStep(.91f, 1, e.Windup) + e.Recovery * e.Recovery;
            body.Position = new(0, .541f + .053f * Sin(3.6f * t) + .122f * call - .135f * beat, 0);
            body.Rotation = new(.078f + .091f * call - .22f * beat, .065f * Sin(t * 3.34f), .039f * Cos(4 * t));
            for (int i = 0; i < 2; i++)
            {
                int s = 2 * i - 1;
                arms[i].Position = new(.123f * s, .041f, 0);
                arms[i].Scale = new(s, 1, 1);
                arms[i].Rotation = new(.16f * Sin(4 * t) * s + .76f * call - 1.1f * beat, .38f * s, s * (.092f + .56f * call - .95f * beat));
            }
        };
    }
}
