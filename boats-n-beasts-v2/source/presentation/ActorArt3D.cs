using Godot;
using BoatsNBeasts.Core;
using System;
using System.Collections.Generic;

namespace BoatsNBeasts;

public static partial class ActorArt3D
{
    static readonly Dictionary<string, ArrayMesh> Cache = new();
    public static void ResetCache() => Cache.Clear();
    static Material Material => DioramaSurface.Material;
    static readonly Color Cream = new("f7ddab"), Wood = new("a36a40"), Deck = new("c68c53"),
        DarkWood = new("704429"), Brass = new("d5a664"), Glass = new("284958"),
        Coral = new("e65b3c"), Pupil = new("192e31"), Teal = new("28bdc441"), Purple = new("8146ba");

    public static Node3D Boat(int weapon, int rank, int rigging, bool ghostFlag = false, bool veil = false)
    {
        string key = $"boat-{weapon}-{rank}-{veil}";
        if (!Cache.TryGetValue(key, out var mesh))
        {
            var b = new ActorGeometry();
            BuildBoat(b, weapon, rank);
            if (veil) BowSilk(b);
            // The visual hull is larger than its simulation collider.
            b.Scale(BoatScale);
            Cache[key] = mesh = b.Mesh(Material);
        }
        var root = Instance(mesh, key);
        root.GetChild<MeshInstance3D>(0).SetInstanceShaderParameter("subject", 1f);
        string cloth = $"main-sail-{rigging}-{ghostFlag}";
        if (!Cache.TryGetValue(cloth,out var sailMesh))
        {
            var sailGeometry = new ActorGeometry(); MainSail(sailGeometry,rigging,ghostFlag);
            Cache[cloth] = sailMesh = sailGeometry.Mesh(Material);
        }
        var sail = new MeshInstance3D { Name = "MainSail", Mesh = sailMesh, Scale = BoatScale * new Vector3(1.22f, 1, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        sail.SetInstanceShaderParameter("sail_motion", true);
        sail.SetInstanceShaderParameter("subject", 1f);
        sail.SetInstanceShaderParameter("light_through_surface", .72f);
        root.GetChild(0).AddChild(sail);
        if (weapon is 0 or 1) AddAimedWeapon(root, weapon, rank, new(0, .26f, -.325f), 1, "AimPrimary");
        if (!Cache.TryGetValue("skipper", out var skipper))
        {
            var person = new ActorGeometry();
            Crewmate(person, Vector3.Zero, 0);
            person.Scale(BoatScale);
            Cache["skipper"] = skipper = person.Mesh(Material);
        }
        var captain=new MeshInstance3D { Name = "Skipper", Mesh = skipper, Position = new Vector3(-.055f, .34f, .325f) * BoatScale };
        captain.SetInstanceShaderParameter("subject",1f);
        root.GetChild(0).AddChild(captain);
        return root;
    }

    static Node3D Instance(ArrayMesh mesh, string name)
    {
        var root = new Node3D { Name = name };
        root.AddChild(new MeshInstance3D { Name = "Sculpture", Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        return root;
    }

    static readonly Vector2[] HullProfile =
    [new(.014f, -.565f), new(.104f, -.50f), new(.201f, -.40f), new(.260f, -.28f), new(.303f, -.10f),
        new(.321f, .12f), new(.320f, .30f), new(.312f, .39f), new(.299f, .46f), new(.281f, .50f), new(.248f, .52f)];

    static float Width(float z)
    {
        for (int i = 1; i < HullProfile.Length; i++)
        {
            var start = HullProfile[i - 1];
            var end = HullProfile[i];
            if (z <= end.Y) return Mathf.Lerp(start.X, end.X, (z - start.Y) / (end.Y - start.Y));
        }
        return HullProfile[^1].X;
    }

    static Vector3[] HullRing(float y, float scale)
    {
        var points = new Vector3[HullProfile.Length * 2];
        for (int i = 0; i < HullProfile.Length; i++)
        {
            var station = HullProfile[i];
            float end = MathF.Abs(station.Y) / .565f;
            float sheer = (station.Y < 0 ? .081f : .032f) * end * end * end * scale;
            float length = station.Y * (station.Y < 0 ? scale : Mathf.Lerp(scale, 1, .65f));
            points[i] = new(station.X * scale, y + sheer, length);
            points[points.Length - i - 1] = new(-station.X * scale, y + sheer, length);
        }
        return points;
    }

    static void BuildBoat(ActorGeometry b, int weapon, int rank)
    {
        Color stripe = new(weapon == 5 ? "644980" : "205f69");
        Color gunwale = new("eda452"), topPlank = new("bb3838");
        b.Loft([HullRing(-.055f, .67f), HullRing(.022f, .86f), HullRing(.147f, .977f),
            HullRing(.181f, .991f), HullRing(.205f, 1)], [stripe.Darkened(.42f), stripe, stripe.Lightened(.08f), topPlank]);
        b.Polygon(HullRing(.206f, 1), Deck, Vector3.Up);
        b.ClosedTube(HullRing(.221f, .987f), .019f, gunwale, 7);
        b.ClosedTube(HullRing(.150f, .981f), .009f, Brass, 6);
        for (int i = -2; i <= 2; i++)
            b.Tube([new(i * .086f, .222f, -.28f), new(i * .086f, .216f, -.08f), new(i * .086f, .216f, .27f)], .004f, Wood, 4);
        foreach (int side in new[] { -1, 1 })
        {
            foreach (float z in new[] { -.22f, .03f, .24f })
            {
                float x = side * Width(z) * .97f;
                b.Tube([new(x, .229f, z), new(x, .299f, z)], .015f, DarkWood, 6);
            }
            b.Tube([new(side * .240f, .314f, -.28f), new(side * .307f, .299f, .03f),
                new(side * .307f, .307f, .24f), new(side * .286f, .337f, .34f)], .016f, gunwale, 6);
            foreach (float z in new[] { -.25f, -.05f, .15f, .34f })
            {
                float x = Width(z), y = .105f + z * z * .18f;
                b.Tube([new(side * (x - .035f), y, z), new(side * (x + .014f), y, z)], .035f, Brass, 9);
                b.Sphere(new(side * (x + .015f), y, z), new(.007f, .024f, .024f), Pupil, 9, 5);
            }
        }
        Quarterdeck(b, stripe, gunwale);
        for (int i = 0; i < 2; i++)
            b.RoundBox(new(0, .237f + i * .044f, .23f + i * .035f), new(.13f, .04f, .05f), .004f, Deck);
        BoatCrew(b);
        PirateRig(b);
        RamFigurehead(b);
        if (weapon >= 2) Equipment(b, weapon, rank, new(0, .25f, -.34f), .95f);
    }

    static void Quarterdeck(ActorGeometry b, Color stripe, Color gunwale)
    {
        Color frame = new("6d382f");
        b.RoundBox(new(0, .265f, .402f), new(.49f, .11f, .211f), .010f, Wood);
        b.RoundBox(new(0, .327f, .406f), new(.52f, .025f, .228f), .010f, Deck);
        Vector3 Stern(float x, float y, float offset = 0) => new(x, y, .532f + (y - .24f) * .16f + offset);
        b.Polygon([Stern(-.213f, .041f), Stern(.213f, .041f), Stern(.248f, .35f), Stern(-.248f, .35f)], stripe, Vector3.Back);
        b.Polygon([Stern(-.222f, .113f, .003f), Stern(.222f, .113f, .003f),
            Stern(.246f, .331f, .003f), Stern(-.246f, .331f, .003f)], frame, Vector3.Back);
        b.Tube([Stern(-.254f, .351f), Stern(.254f, .351f)], .019f, gunwale, 6);
        foreach (int side in new[] { -1, 1 })
        {
            b.Polygon([new(side * .245f, .196f, .493f), Stern(side * .231f, .196f),
                Stern(side * .246f, .331f), new(side * .245f, .331f, .493f)], Wood, Vector3.Right * side);
            b.Tube([Stern(side * .205f, .056f), Stern(side * .251f, .354f)], .018f, Wood, 6);
            b.Tube([new(side * .257f, .342f, .308f), new(side * .257f, .378f, .308f),
                new(side * .257f, .378f, .505f), Stern(side * .251f, .354f)], .013f, gunwale, 6);
            b.RoundBox(new(side * .247f, .266f, .424f), new(.014f, .058f, .072f), .004f, frame);
            b.RoundBox(new(side * .256f, .266f, .424f), new(.007f, .034f, .046f), .002f, new("edb765"));
            var lamp = Stern(side * .25f,.45f);
            b.Tube([lamp-Vector3.Up*.11f,lamp],.018f,frame,6);
            b.Sphere(lamp,new(.043f,.059f,.043f),new Color("ffb64e40"),8,4);
            b.Sphere(lamp+Vector3.Up*.05f,new(.052f,.026f,.052f),stripe,8,4);
        }
        for (int row = 0; row < 2; row++)
            for (int column = 0; column < 4; column++)
            {
                float x = (column - 1.5f) * .096f, y = .177f + row * .075f, z = Stern(x, y).Z;
                b.RoundBox(new(x, y, z + .005f), new(.076f, .060f, .013f), .003f, new("b97742"));
                b.RoundBox(new(x, y, z + .014f), new(.059f, .044f, .009f), .003f,
                    row == 1 ? new("ffd68b") : new("ecab59"));
            }
    }

    const float MastHeight = 1.66f;
    public static float BoatHudHeight => (MastHeight + .025f) * BoatScale.Y;

    static void PirateRig(ActorGeometry b)
    {
        b.Tube(new[] { new Vector3(0, .22f, .015f), new Vector3(0, MastHeight, .015f) }, new[] { .024f, .014f }, DarkWood, 8);
        foreach (int side in new[] { -1, 1 })
            b.Tube(new[] { new Vector3(0, 1.445f, .015f), new Vector3(side * .303f, .30f, .17f) }, .0045f, DarkWood, 5);
        b.Sphere(new(0, MastHeight, .015f), new(.025f, .025f, .025f), Brass);
    }

    static void MainSail(ActorGeometry b,int rigging,bool ghostFlag)
    {
        b.Tube([new(-.39f,1.41f,.015f),new(.39f,1.41f,.015f)],.015f,Wood);
        b.Tube([new(-.31f,.68f,.015f),new(.31f,.68f,.015f)],.011f,Wood);
        Color scarlet = new("cb3438"), sun = new("ffb525"), ocean = new("104968");
        if (rigging>0)
        {
            for (int side=-1;side<=1;side+=2)
            {
                var pin = new Vector3(side*.393f,1.41f,.015f);
                float reach = rigging==2 ? .65f : .565f;
                var tip = new Vector3(side*reach,1.41f,.015f);
                b.Tube([pin,tip],.012f,Wood,6);
                b.Sphere(tip,Vector3.One*.022f,sun,7,4);
                Vector3 Wing(int x,int y)
                {
                    float u=x/4f, v=y/8f;
                    float inner=.36f+.034f*v+.067f*Mathf.Sin(v*Mathf.Pi);
                    float outer=Mathf.Lerp(.377f,reach,v);
                    return new(side*Mathf.Lerp(inner,outer,u),.77f+v*.61f,.015f-.034f*Mathf.Sin(u*Mathf.Pi)*Mathf.Sin(v*Mathf.Pi));
                }
                b.Tube([new(side*.31f,.68f,.015f),Wing(0,0)],.008f,Wood,5);
                for (int y=0;y<8;y++) for (int x=0;x<4;x++)
                {
                    var tint = y==6 ? Cream : rigging==1 ? scarlet : y==7 || x==3 ? sun : ocean;
                    b.Polygon([Wing(x,y),Wing(x+1,y),Wing(x+1,y+1),Wing(x,y+1)],tint,Vector3.Forward);
                }
                var block = pin-Vector3.Up*.095f;
                b.Tube([pin,block],.012f,DarkWood,6);
                b.Sphere(pin,Vector3.One*.026f,sun,7,4);
                b.Sphere(block,new(.035f,.049f,.028f),Brass,7,4);
                b.Tube([block-Vector3.Back*.03f,block+Vector3.Back*.03f],.016f,Pupil,6);
            }
        }
        Vector3 Flag(float u, float v) => new((rigging==2 ? .63f : .45f)*u,1.55f+.088f*v,.015f+.18f*u);
        if (ghostFlag) SalvageArt.GhostFlag(b,Flag(0,0)+Vector3.Up*.07f,true);
        else for (int i=0;i<10;i++)
        {
            float u=i*.1f, end=u+.1f;
            foreach (int side in new[]{-1,1})
                b.Polygon([Flag(u,side),Flag(end,side),Flag(end*.67f,0),Flag(u*.67f,0)],rigging==2 && side<0 ? sun : new("e52f3e"),Vector3.Back);
        }
        float WidthAt(float v) => Mathf.Lerp(.60f, .72f, v) + .16f * Mathf.Sin(v * Mathf.Pi);
        Vector3 Cloth(float u, float v) => new(
            (u - .5f) * WidthAt(v),
            .68f + v * .72f - .025f * MathF.Sin(u * Mathf.Pi) * (1 - v),
            .015f - .14f * MathF.Sin(u * Mathf.Pi) * MathF.Sin(v * Mathf.Pi));
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
        {
            var patch = new[] { Cloth(x / 8f, y / 8f), Cloth((x + 1) / 8f, y / 8f),
                Cloth((x + 1) / 8f, (y + 1) / 8f), Cloth(x / 8f, (y + 1) / 8f) };
            bool edge = x is 0 or 7;
            bool hem = edge || y==0 || y==7;
            Color cloth = y==7 ? scarlet : edge ? Cream : new("fff0cb");
            if (rigging>0 && hem) cloth = rigging==2 ? ocean : scarlet;
            if (rigging==2 && edge && y is 0 or 7) cloth = sun;
            b.Polygon(patch,cloth,Vector3.Forward);
        }
        if (rigging==2)
        {
            for (int i=0;i<=1;i++)
            {
                var strand = new Vector3[5];
                for (int j=0;j<=4;j++) strand[j] = Cloth(i,j/4f);
                b.Tube(strand,.012f,sun,5);
            }
        }
    }

    static void BowSilk(ActorGeometry b)
    {
        Color jade = new("1ca99b"), sun = new("ffcd66");
        b.Sphere(new(0,.329f,-.632f),new(.082f,.052f,.067f),jade);
        b.Crystal(new(0,.329f,-.699f),new(.037f,.046f,.018f),sun);
        foreach (int side in new[]{-1,1})
        {
            Vector3 Edge(float t,float hem)
            {
                float drape = Mathf.Sin(t*Mathf.Pi);
                return new(side*(.05f+.228f*t+.082f*drape+hem*(.018f+.032f*drape)),
                    .336f-.115f*drape-hem*(.022f+.049f*drape),-.638f+.42f*t);
            }
            var normal = new Vector3(side,1,-1);
            for (int i=0;i<10;i++)
            {
                float a=i*.1f,z=a+.1f;
                void Strip(float top,float bottom,Color color) =>
                    b.Polygon([Edge(a,top),Edge(z,top),Edge(z,bottom),Edge(a,bottom)],color,normal);
                Strip(-1,-.78f,sun);
                Strip(-.78f,.50f,jade);
                Strip(.50f,.73f,Cream);
                Strip(.73f,1,Glass);
            }
            b.Sphere(Edge(1,0),new(.042f,.048f,.043f),sun);
        }
    }

    static void RamFigurehead(ActorGeometry b)
    {
        b.Tube(new[] { new Vector3(0, .22f, -.47f), new Vector3(0, .30f, -.61f), new Vector3(0, .39f, -.65f) }, new[] { .045f, .042f, .052f }, Cream, 8);
        b.Sphere(new(0, .415f, -.665f), new(.084f, .075f, .075f), Cream);
        b.Sphere(new(0, .395f, -.727f), new(.065f, .044f, .045f), new("f5e5be"));
        foreach (int side in new[] { -1, 1 })
        {
            b.Tube([new(side*.213f,.265f,-.37f),new(side*.103f,.299f,-.505f),new(side*.037f,.329f,-.561f)],.035f,Brass,7);
            b.Tube([new(side*.207f,.29f,-.381f),new(side*.101f,.325f,-.505f),new(side*.037f,.355f,-.561f)],.022f,new("45d6bc45"),7);
            b.Sphere(new(side * .07f, .44f, -.635f), new(.044f, .046f, .028f), Brass);
            b.Sphere(new(side * .087f, .441f, -.65f), new(.020f, .025f, .014f), DarkWood);
            b.Sphere(new(side * .091f, .43f, -.657f), new(.016f, .015f, .015f), Cream);
            b.Sphere(new(side * .05f, .431f, -.721f), new(.010f, .012f, .007f), Pupil);
        }
    }

    static void Crystal(ActorGeometry b, Vector3 p, float s)
    {
        b.Sphere(p, new Vector3(.095f, .035f, .087f) * s, DarkWood);
        b.Tube(new[] { p, p + Vector3.Up * .15f * s }, .029f * s, Brass, 8);
        b.Crystal(p + Vector3.Up * .34f * s, new Vector3(.145f, .35f, .125f) * s, Purple);
        b.Ring(p + Vector3.Up * .14f * s, .063f * s, .012f * s, Brass);
        b.Ring(p + Vector3.Up * .278f * s, .152f * s, .009f * s, Brass);
        for (int i=0;i<6;i++)
        {
            float a=(i+.5f)*Mathf.Tau/6;
            var spoke=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var basePoint=p+(.141f*spoke+Vector3.Up*.278f)*s;
            var tip=p+(.012f*spoke+Vector3.Up*.68f)*s;
            b.Tube([basePoint,tip],[.009f*s,.003f*s],new("decaff43"),5);
            b.Sphere(basePoint,Vector3.One*.022f*s,Brass,6,4);
        }
    }
}
