using Godot;

namespace BoatsNBeasts;

public static class CaptainArt
{
    static readonly Color Ink = new("201c39"), Navy = new("203867"), Lapis = new("2f648f");
    static readonly Color Gold = new("ffb632"), Ivory = new("fff1b0"), Skin = new("dc8852"), Hair = new("572536");
    static readonly Color Scarf = new("ff472a"), Wine = new("aa2344"), Glow = new("ffce5350");
    static readonly Vector3 Up = Vector3.Up, Fore = Vector3.Forward, Right = Vector3.Right;

    static MeshInstance3D Part(Node3D parent, string name, Vector3 pivot, ActorGeometry art)
    {
        var mesh = new MeshInstance3D { Name = name, Position = pivot, Mesh = art.Mesh(DioramaSurface.Material) };
        parent.AddChild(mesh);
        mesh.SetInstanceShaderParameter("subject", 1f);
        return mesh;
    }

    public static Node3D Build()
    {
        var root = new Node3D { Name = "Captain" };
        var hips = new Node3D { Name = "Hips" };
        root.AddChild(hips);
        var coat = new ActorGeometry();
        Vector3[] Waist(float y, float width, float depth) => Enumerable.Range(0, 12).Select(i =>
        {
            float a = i * Mathf.Tau / 12;
            return new Vector3(width * Mathf.Cos(a), y, depth * Mathf.Sin(a));
        }).ToArray();
        coat.Loft([Waist(-.067f,.134f,.09f), Waist(-.052f,.13f,.089f), Waist(.052f,.078f,.067f),
            Waist(.088f,.081f,.069f), Waist(.177f,.12f,.074f), Waist(.214f,.057f,.054f)],
            [Gold, Navy, Ink, Lapis, Navy]);
        coat.RoundBox(new(0,.07f,-.073f), new(.057f,.044f,.018f), .005f, Gold);
        coat.RoundBox(new(0,.07f,-.083f), new(.031f,.021f,.007f), .002f, Ink);
        for (int side = -1; side <= 1; side += 2)
        {
            coat.Tube([new(.074f*side,.181f,-.045f),new(.018f*side,.097f,-.067f)], .009f, Gold, 6);
            coat.Tube([new(.039f*side,.008f,-.071f),new(.08f*side,-.06f,-.072f)], .008f, Gold, 6);
            coat.Sphere(new(.112f*side,.17f,0),new(.051f,.021f,.065f),Gold);
            for (int i = 0; i < 3; ++i)
                coat.Sphere(new(.043f*side,.105f+.025f*i,-.068f),Vector3.One*.009f,Ivory,6,4);
        }
        coat.Sphere(new(0,.206f,0), new(.123f,.045f,.11f), Wine);
        coat.Sphere(new(0,.222f,0), new(.119f,.04f,.111f), Scarf);
        var body = Part(hips, "Coat", Vector3.Zero, coat);
        Part(body, "Head", Up * .309f, Head());
        for (int side = -1; side <= 1; side += 2)
        {
            var boot = new ActorGeometry();
            boot.Tube([Vector3.Zero,new(0,-.11f,.012f),new(0,-.178f,0)], [.046f,.04f,.038f], Ink);
            boot.Tube([Up*-.076f,Up*-.17f], [.055f,.04f], Hair);
            boot.Tube([Up*-.076f,Up*-.092f], .055f, Gold);
            boot.RoundBox(new(0,-.172f,-.022f), new(.09f,.068f,.141f), .028f, Hair);
            boot.RoundBox(new(0,-.203f,-.022f), new(.094f,.023f,.143f), .01f, Ink);
            Part(hips, side < 0 ? "Port" : "Starboard", Right*(side*.058f), boot);
            var arm = new ActorGeometry();
            var elbow = new Vector3(.036f*side,-.091f,.012f);
            var hand = new Vector3(.041f*side,-.135f,-.076f);
            arm.Tube([Vector3.Zero,elbow,hand],[.045f,.038f,.029f],Navy);
            arm.Tube([elbow.Lerp(hand,.49f),elbow.Lerp(hand,.72f)],.042f,Gold);
            arm.Sphere(hand,Vector3.One*.038f,Skin);
            if (side == 1) Crescent(arm,hand);
            Part(body, side < 0 ? "Sleeve" : "Bell", new(.11f*side,.151f,0), arm);
        }
        var ribbon = new ActorGeometry();
        ribbon.Polygon([new(-.043f,0,0),new(.043f,0,0),new(.041f,0,.173f),new(-.041f,0,.173f)],Scarf,Up);
        ribbon.Tube([new(-.039f,0,0),new(-.039f,0,.17f)],.006f,Gold,5);
        var knot = Part(body, "Ribbon", new(-.052f,.222f,.078f), ribbon);
        var tail = new ActorGeometry();
        tail.Polygon([new(-.041f,0,0),new(.04f,0,0),new(.027f,0,.196f),new(0,0,.121f),new(-.036f,0,.147f)], Scarf, Up);
        tail.Tube([new(-.039f,0,0),new(-.033f,0,.147f)],.006f,Gold,5);
        Part(knot, "Tail", Vector3.Back*.162f, tail);
        Animate(root, 0, 0, 0, 0, 0,false);
        return root;
    }

    static void Crescent(ActorGeometry art, Vector3 hand)
    {
        var hilt = hand + Fore*.087f;
        var basePoint = hand - Fore*.067f;
        art.Tube([basePoint, hilt], .016f, Ink);
        art.Sphere(basePoint, Vector3.One*.027f, Gold);
        art.Tube([hilt-Fore*.033f, hilt], [.025f,.066f], Gold);
        var points = new Vector3[6];
        for (int i = 0; i < points.Length; i++)
        {
            float a = i * .83f;
            points[i] = hilt + Fore*(Mathf.Sin(a)*.105f) + Right*((1-Mathf.Cos(a))*.085f);
        }
        art.Tube(points, [.017f,.025f,.033f,.031f,.018f,.002f], Glow);
        art.Tube([hilt,hilt+Right*.082f], .008f, Gold);
        art.Sphere(hilt+Right*.082f, Vector3.One*.031f, new("fff39b38"));
    }

    static ActorGeometry Head()
    {
        var art = new ActorGeometry();
        art.Sphere(Vector3.Back*.015f, new(.128f,.12f,.125f), Hair);
        art.Sphere(Fore*.036f, new(.109f,.103f,.105f), Skin);
        art.Sphere(new(0,-.02f,-.136f),new(.017f,.015f,.014f),Skin);
        for (int side = -1; side <= 1; side += 2)
        {
            art.Sphere(new(.046f*side,-.002f,-.129f),new(.014f,.026f,.011f),Ink);
            art.Sphere(new(.049f*side,.009f,-.139f),Vector3.One*.006f,Ivory,6,4);
            art.Sphere(new(.109f*side,-.022f,-.023f),new(.029f,.039f,.034f),Skin);
            art.Sphere(new(.13f*side,-.054f,-.041f),Vector3.One*.017f,Gold);
            art.Sphere(new(.095f*side,.027f,-.075f),new(.028f,.053f,.041f),Hair);
        }
        art.Sphere(new(0,.092f,0),new(.151f,.083f,.152f),Navy);
        const int n = 24;
        var rim = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = i*Mathf.Tau/n;
            float tip = Mathf.Pow(.5f+.5f*Mathf.Cos(a*3), 2);
            var direction = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            rim[i] = direction * (.171f+.069f*tip) + Up * (.134f-.061f*tip);
            if (i == 0) continue;
            art.Polygon([Up*.05f,rim[i-1],rim[i]], Ink, Up);
        }
        art.Tube(rim, .014f, Gold, 5);
        art.Tube([new(-.118f,.094f,-.117f),new(0,.105f,-.168f),new(.118f,.094f,-.117f)],.014f,Scarf);
        art.Crystal(new(0,.124f,-.175f),new(.033f,.046f,.022f), Ivory);
        art.Sphere(Up*.17f,Vector3.One*.018f,Gold);
        var quill = new Vector3(-.144f,.113f,.036f);
        var end = new Vector3(-.342f,.197f,.152f);
        art.Tube([quill,quill.Lerp(end,.62f)+Up*.023f,end],[.007f,.039f,.002f],Ivory,7);
        art.Tube([quill,quill.Lerp(end,.55f),end],.004f,Gold,5);
        return art;
    }

    public static void Animate(Node3D root, float clock, float speed, float strike, float dash, float hurt, bool climbing)
    {
        var hips = root.GetNode<Node3D>("Hips");
        var body = hips.GetNode<Node3D>("Coat");
        var ribbon = body.GetNode<Node3D>("Ribbon");
        float step = Mathf.Sin(clock * 17) * speed;
        float thrust = Mathf.Sin(strike * Mathf.Pi);
        float swing = Mathf.SmoothStep(.08f,.86f,strike);
        hips.Position = Up * (.215f + .032f*Mathf.Abs(step) + .004f*Mathf.Sin(clock*3) - .035f*dash);
        hips.GetNode<Node3D>("Port").Rotation = new(.78f*step-.5f*dash,0,.055f);
        hips.GetNode<Node3D>("Starboard").Rotation = new(-.78f*step+.7f*dash,0,-.055f);
        body.Rotation = new(-.23f*speed-.61f*dash+.29f*hurt,.19f*step+(.5f-swing)*thrust*1.35f,.22f*hurt);
        body.GetNode<Node3D>("Head").Rotation = new(.18f+.09f*speed,-.13f*step,.045f*Mathf.Sin(clock*2.7f));
        body.GetNode<Node3D>("Sleeve").Rotation = new(-.64f*step-.76f*thrust-.72f*dash,0,-.15f-.63f*thrust);
        body.GetNode<Node3D>("Bell").Rotation = new(.14f+.55f*step+.64f*thrust-.68f*dash,(.45f-swing)*thrust*2.7f-.4f,.2f+.75f*thrust);
        if (climbing)
        {
            body.Rotation = new(-.29f, .22f*step,0);
            body.GetNode<Node3D>("Sleeve").Rotation = new(2.15f+.53f*step,0,-.08f);
            body.GetNode<Node3D>("Bell").Rotation = new(2.15f-.53f*step,0,.08f);
        }
        ribbon.Rotation = new(.78f-.61f*speed-.22f*dash+.14f*Mathf.Sin(clock*4),-.43f+.21f*Mathf.Sin(clock*7),.37f);
        ribbon.GetNode<Node3D>("Tail").Rotation = new(.33f*Mathf.Sin(clock*9.2f),.44f*Mathf.Sin(clock*7.3f),.42f*Mathf.Sin(clock*5));
    }
}
