using Godot;

namespace BoatsNBeasts;

public static partial class SalvageArt
{
    static readonly Color Ink = new("282339"), Jade = new("17605f"), Red = new("eb362f"), Gold = new("ffbd36");
    static readonly Color Timber = new("673c37"), Oak = new("b5693f"), Straw = new("db9a58"), Ivory = new("ffe6aa");
    static readonly Color Brass = new("b36029"), Skin = new("dd8851"), Light = new("fff49138");

    static MeshInstance3D Model(ActorGeometry b, string name) => new MeshInstance3D
    {
        Name = name, Mesh = b.Mesh(DioramaSurface.Material)
    };

    public static Node3D Chart()
    {
        var b = new ActorGeometry();
        var tilt = Basis.FromEuler(new(.59f, -.2f, -.18f));
        Vector3 P(float x, float z, float h = 0) => tilt * new Vector3(x, h, z);
        var normal = tilt * Vector3.Up;
        b.Polygon([P(-.24f,-.186f),P(.24f,-.186f),P(.24f,.186f),P(-.24f,.186f)], Brass, normal);
        b.Polygon([P(-.24f,-.167f,.004f),P(.24f,-.167f,.004f),P(.24f,.167f,.004f),P(-.24f,.167f,.004f)], Ivory, normal);
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * .223f;
            b.Tube([P(x,-.22f,.023f),P(x,.22f,.023f)], .052f, Straw);
            b.Tube([P(x,-.198f,.023f),P(x,.198f,.023f)], .055f, Ivory);
            b.Tube([P(x,-.222f,.023f),P(x,.222f,.023f)], .029f, Timber);
            b.Tube([P(-.018f,side*.115f,.018f),P(.138f,-side*.091f,.018f)], .024f, Red, 6);
        }
        for (int i = 0; i < 6; i++)
            b.Sphere(P(-.146f+.021f*i,.112f-.043f*i,.012f), Vector3.One*.012f, Timber, 6, 4);
        var star = P(.26f,-.17f,.104f);
        b.Tube([star-Vector3.Up*.148f,star,star+Vector3.Up*.148f],[.001f,.027f,.001f],Light,5);
        b.Tube([star-Vector3.Right*.084f,star,star+Vector3.Right*.084f],[.001f,.019f,.001f],Light,5);
        return Model(b, "Chart");
    }

    public static Node3D Signal(bool green)
    {
        var b = new ActorGeometry();
        Color paper = green ? new("14d77c38") : new("f9921f38");
        Color glow = green ? new("48ffb142") : new("ffce5232");
        Color trim = green ? Jade : Red;
        b.RoundBox(new(0,.028f,0),new(.48f,.112f,.48f),.044f,Timber);
        b.RoundBox(new(0,.092f,0),new(.49f,.049f,.49f),.014f,Straw);
        Vector3[] Ring(float y, float r) => Enumerable.Range(0, 8).Select(i =>
        {
            float a = i * Mathf.Pi / 4;
            return new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
        }).ToArray();
        var paperRings = new[] { Ring(.136f,.158f), Ring(.235f,.207f), Ring(.4f,.207f), Ring(.49f,.155f) };
        b.Loft(paperRings, [paper, glow, paper]);
        for (int i = 0; i < 8; i++)
            b.Tube(paperRings.Select(r => r[i]).ToArray(), .011f, Brass, 5);
        b.Tube([new(0,.102f,0),new(0,.151f,0)], .179f, trim);
        b.Loft([Ring(.473f,.165f),Ring(.5f,.238f),Ring(.523f,.24f),Ring(.576f,.086f)], [Ink, Gold, trim]);
        b.Tube([new(0,.56f,0),new(0,.601f,0)], .096f, Ink);
        b.Crystal(new(0,.615f,0),new(.065f,.062f,.065f),glow);
        return Model(b, green ? "Jade" : "Amber");
    }

    public static Node3D Skiff()
    {
        var b = new ActorGeometry();
        Vector3[] Hull(float y, float scale)
        {
            Vector3 P(float x, float z) => new(x * scale, y + .094f*z*z, z * scale);
            return [P(0,-.86f),P(.214f,-.62f),P(.321f,-.26f),P(.338f,.21f),P(.273f,.77f),
                P(-.273f,.77f),P(-.338f,.21f),P(-.321f,-.26f),P(-.214f,-.62f)];
        }
        b.Loft([Hull(-.091f,.62f),Hull(.044f,.83f),Hull(.092f,.874f),Hull(.174f,.95f),
            Hull(.204f,.97f),Hull(.223f,1),Hull(.25f,1),Hull(.25f,.89f),Hull(.087f,.75f)],
            [Timber,Jade,Ivory,Jade,Timber,Oak,Straw,Timber]);
        b.Polygon(Hull(.087f,.75f), Oak, Vector3.Up);
        for (int i = -1; i <= 1; i++)
            b.RoundBox(new(0,.215f,i*.38f),new(.56f-Mathf.Abs(i)*.1f,.048f,.163f),.012f,Straw);
        foreach (int side in new[] { -1, 1 })
        {
            b.Tube([new(.335f*side,.14f,.21f),new(.335f*side,.29f,.21f)], .031f, Ink);
            for (int i = 0; i < 4; i++)
                b.Sphere(new(.32f*side,.195f,-.25f+.17f*i),new(.024f,.014f,.015f),Brass,6,4);
        }
        b.Tube([new(0,.175f,-.708f),new(0,.449f,-.82f)],[.068f,.041f],Timber);
        b.Sphere(new(0,.463f,-.82f),Vector3.One*.052f,Gold);
        for (int i = 0; i < 3; i++) b.Ring(new(0,.258f+.023f*i,-.385f),.127f-.018f*i,.014f,Ivory);
        var hull = Model(b, "Pip");
        var sailor = new ActorGeometry();
        Traveler(sailor, Vector3.Zero, .675f, TravelerKind.Rower);
        hull.AddChild(Model(sailor, "Rower"));
        foreach (int side in new[] { -1, 1 })
        {
            var oar = new ActorGeometry();
            Vector3 Point(float x, float z = 0) => new(side*x, 0, z);
            oar.Tube([Point(-.244f), Point(.56f)], .023f, Oak);
            oar.Tube([Point(-.045f), Point(.045f)], .031f, Ivory);
            oar.Polygon([Point(.31f),Point(.39f,-.084f),Point(.61f,-.071f),Point(.61f,.071f),Point(.39f,.084f)], Straw, Vector3.Up);
            var blade = Model(oar, side < 0 ? "Port" : "Starboard");
            blade.Position = new(.335f*side,.29f,.21f);
            hull.AddChild(blade);
        }
        return hull;
    }

    public static void Row(Node3D hull, float time, float effort)
    {
        float stroke = Mathf.Sin(time*5.6f)*effort;
        float dip = .44f + (.055f + .145f*Mathf.Cos(time*5.6f))*effort;
        var rotation = new Vector3(0,-.52f*stroke,-dip);
        hull.GetChild<Node3D>(1).Rotation = -rotation;
        hull.GetChild<Node3D>(2).Rotation = rotation;
        var rower = hull.GetChild<Node3D>(0);
        rower.Rotation = new(.15f*stroke,Mathf.Pi,0);
        rower.Position = new(0,.236f,.102f-.069f*stroke);
    }

    public static MeshInstance3D Mara()
    {
        var b = new ActorGeometry();
        Traveler(b, Vector3.Zero, 1, TravelerKind.Mara);
        return Model(b, "Mara");
    }

    enum TravelerKind { Pip, Mara, Nell, Rower }

    static void Traveler(ActorGeometry b, Vector3 feet, float size, TravelerKind kind)
    {
        bool mara = kind == TravelerKind.Mara, nell = kind == TravelerKind.Nell;
        Vector3 P(float x, float y, float z = 0) => feet + size * new Vector3(x,y,z);
        void Oval(Vector3 center, Vector3 radii, Color color) => b.Sphere(center, radii*size, color);
        Color coat = mara ? Gold : Jade;
        foreach (int side in new[] { -1, 1 })
        {
            float x = side*.069f;
            b.Tube([P(x,.036f),P(x,.21f)], .052f*size, Ink);
            b.RoundBox(P(x,.044f,-.018f),new Vector3(.105f,.078f,.162f)*size,.023f*size,Timber);
            if (nell && side < 0) continue;
            var hand = kind == TravelerKind.Rower ? P(side*.218f,.236f,-.16f) : !nell && side > 0 ? P(.237f,.607f,-.102f) : P(side*.178f,.243f,-.099f);
            var elbow = kind == TravelerKind.Rower ? P(side*.205f,.33f) : !nell && side > 0 ? P(.224f,.435f) : P(side*.193f,.322f);
            b.Tube([P(.098f*side,.382f),elbow,hand],[.062f*size,.05f*size,.039f*size],coat);
            b.Tube([elbow.Lerp(hand,.72f),elbow.Lerp(hand,.9f)],.05f*size,Ivory);
            Oval(hand,Vector3.One*.046f,Skin);
        }
        b.Tube([P(0,.141f),P(0,.173f)],[.163f*size,.159f*size],Ink,12);
        b.Tube([P(0,.17f),P(0,.404f)],[.163f*size,.117f*size],coat,12);
        for (int i=0;i<3;i++) Oval(P(0,.224f+.057f*i,-.15f+.011f*i),Vector3.One*.015f,Ink);
        Oval(P(0,.433f),new(.14f,.045f,.137f),Red);
        Oval(P(0,.541f,.02f),new(.167f,.151f,.16f),mara ? Gold : Ivory);
        Oval(P(0,.528f,-.054f),new(.125f,.121f,.122f),Skin);
        foreach (int side in new[] { -1, 1 })
            Oval(P(.052f*side,.531f,-.165f),new(.014f,.024f,.012f),Ink);
        Oval(P(0,.498f,-.172f),new(.022f,.018f,.018f),Skin);
        if (nell)
        {
            Oval(P(0,.687f,.021f),new(.193f,.091f,.18f),Ink);
            Oval(P(0,.704f,-.104f),new(.19f,.025f,.106f),Ink);
            b.Tube([P(0,.659f,.021f),P(0,.694f,.021f)],.192f*size,Gold,14);
            Oval(P(0,.71f,-.183f),new(.04f,.045f,.021f),Light);
            Oval(P(0,.544f,.17f),new(.105f,.103f,.11f),Ivory);
        }
        else if (mara)
        {
            b.Tube([P(.237f,.63f,-.102f),P(.237f,.737f,-.102f)],.018f*size,Timber);
            b.Tube([P(.237f,.683f,-.102f),P(.237f,.791f,-.102f)],[.035f*size,.094f*size],Brass,10);
            Oval(P(.237f,.789f,-.102f),new(.094f,.026f,.094f),Gold);
            Oval(P(.237f,.816f,-.102f),Vector3.One*.031f,Light);
            Oval(P(0,.609f,-.058f),new(.175f,.036f,.168f),Gold);
            for (int side = -1; side <= 1; side += 2)
                Oval(P(.106f*side,.564f,-.123f),new(.034f,.05f,.031f),Timber);
            b.Tube([P(-.048f,.425f,.054f),P(-.197f,.399f,.143f),P(-.284f,.283f,.269f)],
                [.039f*size,.057f*size,.023f*size],Red,6);
            b.Crystal(P(0,.623f,-.22f),new Vector3(.027f,.038f,.018f)*size,Light);
        }
        else
        {
            Oval(P(0,.627f),new(.17f,.104f,.17f),Red);
            b.Tube([P(0,.559f),P(0,.61f)], .178f*size, Red, 14);
            Oval(P(0,.736f),Vector3.One*.048f,Ivory);
            Oval(P(0,.437f,-.084f),new(.137f,.098f,.091f),Ivory);
            Oval(P(0,.469f,-.176f),new(.048f,.017f,.012f),Ink);
        }
    }
}
