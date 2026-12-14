using Godot;
namespace BoatsNBeasts;

partial class Shoal
{
    static void Hammerhead(ActorGeometry art)
    {
        Wash(art,1.62f);
        for(int s=-1;s<=1;s+=2)
        {
            art.Polygon([new(s*.38f,.065f,.26f),new(s*.69f,.065f,.97f),new(s*.83f,.055f,2.09f),
                new(s*.56f,.065f,.93f)],Gold,Vector3.Up);
            art.Polygon([new(s*.66f,.064f,.74f),new(s*.87f,.064f,1.21f),new(s*.92f,.065f,1.69f)],Ivory,Vector3.Up);
        }
        art.Sphere(new(0,.16f,-.12f),new(.34f,.26f,.66f),Ink);
        art.Sphere(new(0,.18f,-.55f),new(.7f,.21f,.23f),Gold);
        art.Tube([new(0,.2f,.18f),new(0,.1f,1.02f)],[.25f,.062f],Violet,7);
        art.Tube([new(0,.33f,-.12f),new(0,.82f,.33f)],[.2f,.014f],Gold,5);
        art.Tube([new(0,.1f,.82f),new(0,.52f,1.13f)],[.12f,.015f],Gold,5);
        for(int s=-1;s<=1;s+=2)
        {
            art.Sphere(new(s*.57f,.22f,-.55f),new(.141f,.14f,.17f),Ink,7,4);
            art.Sphere(new(s*.57f,.32f,-.62f),new(.082f,.08f,.084f),Eye,6,4);
            art.Polygon([new(0,.26f,-.32f),new(s*.72f,.08f,.44f),new(0,.2f,.18f)],Gold,Vector3.Up);
        }
    }

    static void Crown(ActorGeometry art)
    {
        Jelly(art);
        for(int i=0;i<6;i++)
        {
            var axis=new Vector3(MathF.Cos(i*Mathf.Tau/6),0,MathF.Sin(i*Mathf.Tau/6));
            art.Tube([axis*.2f+Vector3.Up*.36f,axis*.31f+Vector3.Up*.63f],[.105f,.013f],Gold,5);
            art.Sphere(axis*.305f+Vector3.Up*.61f,Vector3.One*.044f,Eye,5,3);
        }
        art.Scale(Vector3.One*1.72f);
    }

    static void Tentacle(ActorGeometry art)
    {
        Color skin=new("672674"),sucker=new("ff9988");
        art.Tube([new(-.62f,-.38f,.14f),new(-.91f,.78f,.04f),new(-.44f,2.1f,-.29f),
            new(.54f,2.48f,-.16f),new(1.21f,1.93f,.06f),new(.95f,1.08f,.27f),new(.44f,1.29f,.33f)],
            [.72f,.65f,.51f,.4f,.28f,.16f,.02f],skin,10);
        for(int i=0;i<7;i++)
        {
            float a=i*.49f;
            var at=new Vector3(-1.04f*MathF.Cos(a),1.15f+1.33f*MathF.Sin(a),.46f-.23f*MathF.Sin(a));
            float size=.22f-i*.014f;
            art.Sphere(at,Vector3.One*size,sucker,7,4);
            art.Sphere(at+Vector3.Back*size*.58f,Vector3.One*size*.54f,Ink,6,4);
        }
    }

    static void Kraken(ActorGeometry art)
    {
        Color skin=new("672674"),lip=new("c43673"),sucker=new("ff9988"),fire=new("ff712440");
        art.Sphere(new(0,.86f,-.18f),new(1.48f,1.5f,1.36f),skin);
        art.Sphere(new(0,.8f,.54f),new(1.29f,1.08f,.96f),Ink);
        for(int i=0;i<8;i++)
        {
            float a=(i+.5f)*Mathf.Tau/8;
            var axis=new Vector3(MathF.Cos(a),0,MathF.Sin(a));
            var side=new Vector3(-axis.Z,0,axis.X);
            float h=axis.Z>.5f?.82f:1.86f+.47f*MathF.Cos(a*3);
            Vector3 elbow=axis*2.08f+Vector3.Up*h;
            Vector3 curl=axis*2.61f+Vector3.Up*(h+.16f)+side*.24f;
            art.Tube([axis*.72f,axis*1.58f+Vector3.Up*.24f,elbow,curl,axis*2.74f+side*.46f+Vector3.Up*(h-.37f),
                axis*2.43f+side*.55f+Vector3.Up*(h-.56f)],[.56f,.43f,.29f,.22f,.13f,.03f],skin);
            for(int j=0;j<4;j++)
            {
                var at=elbow.Lerp(curl,j/3f)+Vector3.Up*(.247f-j*.024f);
                art.Sphere(at,Vector3.One*(.105f-j*.008f),sucker,6,4);
            }
        }
        for(int s=-1;s<=1;s+=2)
        {
            art.Tube([new(s*.69f,1.66f,-.42f),new(s*1.15f,2.35f,-.64f),new(s*.92f,2.82f,-.9f)],
                [.35f,.18f,.012f],Gold);
            art.Sphere(new(s*.61f,1.45f,1),new(.49f,.42f,.35f),lip);
            art.Sphere(new(s*.61f,1.53f,1.14f),new(.379f,.327f,.302f),fire);
            art.Sphere(new(s*.56f,1.66f,1.36f),new(.091f,.214f,.099f),Ink,7,4);
            art.Tube([new(s*.12f,1.73f,1.16f),new(s*.9f,2, .84f),new(s*1.36f,2.16f,.4f)],
                [.18f,.194f,.018f],skin);
            art.Tube([new(s*.82f,.72f,1.13f),new(s*.45f,.57f,1.5f),new(0,.55f,1.56f)],.104f,lip,6);
            for(int i=0;i<3;i++)
            {
                float x=s*(.16f+.25f*i);
                art.Tube([new(x,1,1.42f-i*.07f),new(x,.74f-i*.05f,1.59f-i*.053f)],[.136f,.009f],Ivory,6);
            }
        }
    }
}
