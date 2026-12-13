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

    internal static void Handbell(ActorGeometry b, Vector3 hand, float size)
    {
        Vector3 At(float h) => hand + Vector3.Up*(h*size);
        b.Tube([At(.023f),At(.13f)],.018f*size,Timber);
        b.Tube([At(.076f),At(.184f)],[.035f*size,.094f*size],Brass,10);
        b.Sphere(At(.182f),new Vector3(.094f,.026f,.094f)*size,Gold);
        b.Sphere(At(.209f),Vector3.One*(.031f*size),Light);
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
