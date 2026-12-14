using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

internal partial class HarborLife : Node3D
{
    readonly Node3D nell, arm, lamp;
    readonly MeshInstance3D scarf, mara, pickle, echo;
    readonly Node3D[] lights=new Node3D[3];
    public void Light(Isle notes)
    {
        for(int i=0;i<lights.Length;i++) lights[i].Visible=(notes&SeaChart.Isles[i])!=0;
    }
    readonly Node3D[] steam = new Node3D[8];

    public HarborLife(Node3D shore, float radius)
    {
        Name = "LanternPort";
        AddChild(shore);
        var life = new Node3D { Scale = Vector3.One * (radius / 2.8f) };
        AddChild(life);
        nell = SalvageArt.Nell(out arm, out lamp);
        nell.Position = new(1.48f,.191f,2.25f);
        nell.Rotation = new(0,-2.42f,0);
        life.AddChild(nell);
        life.AddChild(mara = SalvageArt.Mara());
        mara.Position = new(1.58f,.191f,3.21f);
        var ripple = new ActorGeometry();
        ripple.Ring(Vector3.Zero,.34f,.021f,new("ffdd7338"));
        mara.AddChild(echo = new MeshInstance3D { Mesh=ripple.Mesh(DioramaSurface.Material), Position=new(.237f,.79f,-.102f),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        life.AddChild(pickle = SalvageArt.Gull(true));
        pickle.Scale = Vector3.One*1.18f;
        var silk = new ActorGeometry();
        silk.Ring(new(1.96f,1.58f,1.8f),.067f,.042f,new("ec2928"));
        silk.Tube([new(1.96f,1.58f,1.8f),new(2.14f,1.47f,1.83f),new(2.42f,1.52f,1.8f),new(2.69f,1.41f,1.75f)],
            [.061f,.091f,.074f,.038f],new("f83332"),6);
        life.AddChild(scarf = new MeshInstance3D { Mesh = silk.Mesh(DioramaSurface.Material) });
        var puff = new ActorGeometry();
        puff.Sphere(Vector3.Zero,new(.125f,.105f,.114f),new("e0dfe0"),7,5);
        puff.Sphere(new(.086f,.039f,0),new(.094f,.09f,.087f),new("fcf0da"),7,5);
        var mesh = puff.Mesh(DioramaSurface.Material);
        for (int i=0;i<steam.Length;i++)
            life.AddChild(steam[i] = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        for(int i=0;i<lights.Length;i++)
        {
            var lantern=new ActorGeometry();
            Color glow=new(IsleLight.ColorOf(SeaChart.Isles[i]),.24f);
            lantern.Sphere(Vector3.Zero,new(.13f,.195f,.13f),glow,9,6);
            lantern.Ring(new(0,.14f,0),.103f,.024f,new("744226"));
            lantern.Ring(new(0,-.14f,0),.103f,.024f,new("744226"));
            lantern.Tube([new(0,-.18f,0),new(0,-.33f,0)],.018f,glow,6);
            life.AddChild(lights[i]=new MeshInstance3D {Mesh=lantern.Mesh(DioramaSurface.Material),Visible=false});
        }
        Animate(0,0,0);
    }

    public bool OverNell(Camera3D lens,Vector2 cursor)
    {
        var shoulder = lens.UnprojectPosition(nell.ToGlobal(Vector3.Up*.41f));
        var light = lens.UnprojectPosition(lamp.ToGlobal(Vector3.Down*.18f));
        return cursor.DistanceSquaredTo(shoulder)<=33*33 || cursor.DistanceSquaredTo(light)<=21*21;
    }

    public void Animate(float time, float homecoming, float perch=0, float? replyAge = null, float bell = 0)
    {
        for(int i=0;i<lights.Length;i++)
            lights[i].Position=new(-1.5f+i*.73f,1.12f+.16f*Mathf.Sin(time*1.3f+i*2),2.03f+.16f*i);
        float lift = Mathf.SmoothStep(-.7f,.7f,Mathf.Cos(time*1.95f));
        float angle = .33f - .71f*lift;
        if (replyAge is float age)
        {
            float reach = time <= 0 ? 1 : Mathf.SmoothStep(0,.34f,age);
            angle = Mathf.Lerp(angle,-.88f + .09f*Mathf.Sin(time*5),reach);
        }
        arm.Rotation = new(0,0,angle);
        lamp.Rotation = new(0,0,-angle);
        mara.Visible = scarf.Visible = homecoming > 0;
        mara.Transparency = scarf.Transparency = 1 - homecoming;
        if (mara.Visible)
        {
            echo.Visible = bell>0;
            echo.Transparency = 1-bell;
            mara.Rotation = new(0,-2.81f,time==0 ? 0 : .04f*Mathf.Sin(time*4)+.21f*bell);
        }
        pickle.Visible = perch>0;
        if (pickle.Visible)
        {
            float hop = Mathf.Max(0,-Mathf.Cos(time*1.41f)*8-7);
            pickle.Position = new(.96f,1.09f+.14f*hop,3.73f);
            pickle.Rotation = new(.06f*Mathf.Sin(time*3),-2.32f+.36f*Mathf.Sin(time*1.41f),0);
            pickle.Transparency = 1-perch;
            for (int i=0;i<2;i++)
            {
                var wing = pickle.GetChild<MeshInstance3D>(i);
                int side = 2*i-1;
                wing.Transparency = 1-perch;
                wing.Rotation = new(0,-side*(1.45f-hop),side*(hop*.63f-.24f));
            }
        }
        for (int i=0;i<steam.Length;i++)
        {
            var cap = i<4 ? new Vector3(-.157f,2.408f,-.207f) : new Vector3(1.043f,2.498f,-.933f);
            float t = (time*.29f + i*.25f + (i<4 ? 0 : .13f)) % 1;
            steam[i].Position = cap + new Vector3(t*t*.68f+.07f*t*Mathf.Sin(i+time*2),t*1.22f,-t*.16f);
            steam[i].Scale = Vector3.One*(.01f+.76f*Mathf.Sin(Mathf.Pi*t));
        }
    }
}

public static partial class SalvageArt
{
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

    internal static Node3D Nell(out Node3D arm, out Node3D lamp)
    {
        var b = new ActorGeometry();
        Traveler(b,Vector3.Zero,1,TravelerKind.Nell);
        var nell = Model(b,"Nell");
        b = new ActorGeometry();
        Vector3 elbow = new(-.134f,.008f,-.074f), hand = new(-.298f,.11f,-.162f);
        b.Tube([Vector3.Zero,elbow,hand],[.066f,.053f,.042f],Jade);
        b.Tube([elbow.Lerp(hand,.71f),elbow.Lerp(hand,.9f)],.053f,Ivory);
        b.Sphere(hand,Vector3.One*.048f,Skin);
        arm = Model(b,"Sleeve");
        arm.Position = new(-.098f,.382f,0);
        nell.AddChild(arm);
        b = new ActorGeometry();
        b.Tube([new(-.073f,-.107f,0),new(0,0,0),new(.073f,-.107f,0)],.013f,Ink,5);
        b.Tube([new(0,-.104f,0),new(0,-.264f,0)],.094f,Light,8);
        b.Tube([new(0,-.111f,0),new(0,-.063f,0)],[.125f,.04f],Brass,8);
        b.Tube([new(0,-.284f,0),new(0,-.255f,0)],.108f,Ink,8);
        lamp = Model(b,"NellLamp");
        Lantern.Mount(lamp,new(0,-.18f,0),.58f,false);
        lamp.Position = hand;
        arm.AddChild(lamp);
        return nell;
    }
}
