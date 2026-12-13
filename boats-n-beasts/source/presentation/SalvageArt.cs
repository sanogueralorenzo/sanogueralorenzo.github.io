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

    internal static void GhostFlag(ActorGeometry b,Vector3 root,bool atSea)
    {
        float scale = atSea ? 1 : 2.65f;
        Color glow = new("62fff633");
        Vector3 Cloth(float x,float y) => root+new Vector3(x,y+.023f*Mathf.Sin(10*x),
            .31f*x+.05f*Mathf.Sin(12*x)+(atSea ? Mathf.SmoothStep(.32f,.65f,x)*y : 0))*scale;
        for (int i=0;i<16;i++)
        {
            float u=i*.05f,v=u+.05f;
            foreach (int side in new[]{-1,1})
            {
                float h=.13f*side;
                b.Polygon([Cloth(u,h),Cloth(v,h),Cloth(.65f*v,0),Cloth(.65f*u,0)],i<2 ? Gold : new("16499c"),Vector3.Back);
                b.Tube([Cloth(u,h),Cloth(v,h)],.01f*scale,glow,5);
            }
        }
        var skull=Cloth(.24f,0);
        b.Sphere(skull,new Vector3(.094f,.088f,.047f)*scale,glow);
        b.RoundBox(skull-Vector3.Up*.073f*scale,new Vector3(.103f,.057f,.054f)*scale,.009f*scale,glow);
        foreach(int side in new[]{-1,1})
            b.Tube([skull+new Vector3(.038f*side,0,-.051f)*scale,skull+new Vector3(.038f*side,0,.051f)*scale],.021f*scale,Ink,7);
    }

    internal static Node3D DrownedWatch()
    {
        var crew = new Node3D();
        Color glow = new("51cfc733"), coat = new("104b6733"), hat = new("203859");
        for (int i=0;i<3;i++)
        {
            var b = new ActorGeometry();
            b.Tube([new(.22f,-.21f,.11f),new(.09f,-.26f,.04f),new(0,-.16f,0),new(0,0,0),new(0,.065f,0)],[.003f,.04f,.085f,.13f,.085f],coat,10);
            b.Sphere(new(0,.164f,0),new(.134f,.124f,.118f),glow,12,7);
            b.RoundBox(new(0,.081f,-.059f),new(.144f,.071f,.082f),.02f,glow);
            foreach (int side in new[]{-1,1})
            {
                b.Sphere(new(side*.052f,.149f,-.109f),new(.026f,.036f,.017f),Ink,8,5);
                var hand = new Vector3(side*.176f,side==1 ? .088f : -.026f,-.079f);
                b.Tube([new(side*.086f,.016f,0),new(side*.154f,-.012f,-.022f),hand],.035f,coat,7);
                b.Sphere(hand,new(.038f,.043f,.038f),glow,8,5);
            }
            b.Sphere(new(0,.085f,-.104f),new(.017f,.021f,.011f),Ink,7,4);
            b.Tube([new(-.105f,.04f,-.07f),new(0,-.008f,-.139f),new(.105f,.04f,-.07f)],.015f,glow);
            b.Sphere(new(.025f,-.112f,.012f),new(.109f,.024f,.11f),hat,10,4);
            b.RoundBox(new(.025f,-.112f,-.10f),new(.063f,.044f,.02f),.005f,Gold);
            b.Sphere(new(0,.247f,0),new(.139f,.07f,.135f),hat,10,5);
            if (i==1)
            {
                b.Tube([new(-.22f,.34f,0),new(0,.271f,-.114f),new(.22f,.34f,0)],[.022f,.087f,.022f],hat);
                b.Tube([new(-.22f,.36f,0),new(0,.353f,-.114f),new(.22f,.36f,0)],.013f,Gold);
                b.Crystal(new(0,.311f,-.189f),new(.025f,.035f,.022f),Light);
            }
            else
            {
                b.Sphere(new(0,.225f,0),new(.144f,.032f,.143f),coat,12,5);
                b.Tube([new((i-1)*.093f,.229f,0),new((i-1)*.204f,.186f,.08f),new((i-1)*.266f,.246f,.099f)],[.046f,.037f,.003f],glow);
            }
            var sailor = Model(b,"Watch"+i);
            sailor.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            crew.AddChild(sailor);
        }
        return crew;
    }

    public static Node3D ChestSeal()
    {
        var b = new ActorGeometry();
        var center = new Vector3(0,-.021f,.204f);
        b.RoundBox(center,new(.48f,.016f,.352f),.008f,Ink);
        center.Y -= .013f;
        b.Ring(center,.108f,.007f,Gold);
        for (int i=0;i<8;i++)
        {
            float a = i*Mathf.Pi/4;
            var axis = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var side = Vector3.Up.Cross(axis)*.031f;
            var tip = center+axis*(i%2==0 ? .147f : .082f);
            b.Polygon([center+side,center-side,tip],i%2==0 ? Ivory : Brass,Vector3.Down);
        }
        return Model(b,"Compass rose");
    }

    public static Node3D Tackle()
    {
        var b = new ActorGeometry();
        Vector3[] Rim(float y,float radius) => Enumerable.Range(0,17).Select(i =>
            new Vector3(radius*Mathf.Cos(i*Mathf.Pi/8),y+radius*Mathf.Sin(i*Mathf.Pi/8),0)).ToArray();
        b.Tube(Rim(.29f,.099f),.03f,Gold,7);
        b.RoundBox(Vector3.Zero,new(.39f,.47f,.20f),.102f,Brass);
        b.RoundBox(new(0,.02f,.079f),new(.37f,.46f,.113f),.07f,Gold);
        b.Tube([new(0,0,.13f),new(0,0,.156f)],.146f,Ink,16);
        b.Tube([new(0,0,.156f),new(0,0,.177f)],.107f,Straw,16);
        b.Sphere(new(0,0,.19f),Vector3.One*.055f,Light);
        b.Tube([new(0,-.22f,0),new(0,-.36f,0),new(.105f,-.38f,0),new(.126f,-.30f,0)],[.04f,.04f,.032f,.012f],Gold,8);
        var block = Model(b,"Brass block");
        block.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return block;
    }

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

    public static ArrayMesh SkyLantern(bool lit)
    {
        var b = new ActorGeometry();
        Color silk = lit ? new("ff802639") : new("139696");
        Color band = lit ? Light : new("b5f4de");
        Vector3[] Hoop(float y,float r) => Enumerable.Range(0,8).Select(i =>
        {
            float a = Mathf.Pi*(i+.5f)/4;
            return new Vector3(r*Mathf.Cos(a),y,r*Mathf.Sin(a));
        }).ToArray();
        var rings = new[]{ Hoop(.125f,.148f),Hoop(.286f,.217f),Hoop(.52f,.25f),Hoop(.668f,.214f),Hoop(.706f,.119f) };
        b.Loft(rings,[silk,band,silk,Red]);
        b.Polygon(rings[^1],Gold,Vector3.Up);
        for (int i=0;i<8;i++)
            b.Tube(rings.Select(h => h[i]).ToArray(),.01f,Brass,5);
        b.Tube([new(0,.095f,0),new(0,.143f,0)],.158f,Gold);
        b.Crystal(new(0,.397f,.222f),new(.082f,.101f,.034f),Red);
        b.Crystal(new(0,.75f,0),new(.065f,.075f,.065f),lit ? Light : Gold);
        return b.Mesh(DioramaSurface.Material);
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

    internal static void Handbell(ActorGeometry b, Vector3 hand, float size)
    {
        Vector3 At(float h) => hand + Vector3.Up*(h*size);
        b.Tube([At(.023f),At(.13f)],.018f*size,Timber);
        b.Tube([At(.076f),At(.184f)],[.035f*size,.094f*size],Brass,10);
        b.Sphere(At(.182f),new Vector3(.094f,.026f,.094f)*size,Gold);
        b.Sphere(At(.209f),Vector3.One*(.031f*size),Light);
    }

    public static MeshInstance3D PipsBell()
    {
        var b = new ActorGeometry();
        Handbell(b,Vector3.Zero,.94f);
        b.Tube([Vector3.Zero,new(0,.052f,0)],.026f,Red);
        b.Sphere(Vector3.Up*.072f,new(.06f,.024f,.06f),Gold);
        var bell = Model(b,"PipsBell");
        bell.Position = new(-.301f,.68f,.015f);
        return bell;
    }

    public static MeshInstance3D Mara()
    {
        var b = new ActorGeometry();
        Traveler(b, Vector3.Zero, 1, TravelerKind.Mara);
        return Model(b, "Mara");
    }

    enum TravelerKind { Local, Mara, Nell, Rower }

    static void Traveler(ActorGeometry b, Vector3 feet, float size, TravelerKind kind, Color? uniform = null, Color? hair = null)
    {
        bool mara = kind == TravelerKind.Mara, nell = kind == TravelerKind.Nell;
        Vector3 P(float x, float y, float z = 0) => feet + size * new Vector3(x,y,z);
        void Oval(Vector3 center, Vector3 radii, Color color) => b.Sphere(center, radii*size, color);
        Color coat = uniform ?? (mara ? Gold : Jade), locks = hair ?? (mara ? Gold : Ivory);
        foreach (int side in new[] { -1, 1 })
        {
            float x = side*.069f;
            b.Tube([P(x,.036f),P(x,.21f)], .052f*size, Ink);
            b.RoundBox(P(x,.044f,-.018f),new Vector3(.105f,.078f,.162f)*size,.023f*size,Timber);
            if (nell && side < 0 || kind==TravelerKind.Local && side>0) continue;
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
        Oval(P(0,.541f,.02f),new(.167f,.151f,.16f),locks);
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
            Handbell(b,P(.237f,.607f,-.102f),size);
            Oval(P(0,.609f,-.058f),new(.175f,.036f,.168f),Gold);
            for (int side = -1; side <= 1; side += 2)
                Oval(P(.106f*side,.564f,-.123f),new(.034f,.05f,.031f),Timber);
            b.Tube([P(-.048f,.425f,.054f),P(-.197f,.399f,.143f),P(-.284f,.283f,.269f)],
                [.039f*size,.057f*size,.023f*size],Red,6);
            b.Crystal(P(0,.623f,-.22f),new Vector3(.027f,.038f,.018f)*size,Light);
        }
        else if (kind == TravelerKind.Local)
        {
            foreach (int side in new[]{-1,1})
            {
                Oval(P(.115f*side,.55f,-.107f),new(.044f,.069f,.042f),locks);
                Oval(P(.081f*side,.5f,-.145f),new(.027f,.016f,.012f),new("ea6848"));
            }
            b.Tube([P(-.042f,.486f,-.162f),P(0,.471f,-.165f),P(.042f,.486f,-.162f)],.009f,Ink,5);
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
