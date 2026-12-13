using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class ShoreEffects
{
    readonly Node3D[] fish = new Node3D[Itinerary.Islands.Length];
    Node3D? shown;
    float reeled = -2;

    void Angling(uint style,Shore shore,bool still)
    {
        var pool = Point(shore.Site(Stop.Angler)+new V2(18,242),.08f-shore.Elevation*.01f);
        var foot = Point(shore.Position);
        float age = shore.Caught ? time-reeled : 0;
        float rise = shore.Caught && still ? 1 : Mathf.SmoothStep(0,.59f,age);
        float beat = still ? 0 : Mathf.Sin(17*time);
        if (shore.Fishing)
        {
            float tug = shore.Bite ? .23f-.09f*beat : .04f*beat;
            var grip = foot+new Vector3(.18f,.39f,.09f);
            var bend = grip+new Vector3(.71f,1.18f,.36f);
            var tip = grip+new Vector3(1.15f,1.25f-tug,.84f);
            var last = grip;
            for (int i=1;i<=8;i++)
            {
                float t = i/8f;
                var next = grip.Lerp(bend,t).Lerp(bend.Lerp(tip,t),t);
                paint.Ribbon(last,next,.071f-t*.034f,.067f-t*.034f,Navy);
                paint.Ribbon(last+Vector3.Up*.016f,next+Vector3.Up*.016f,.036f-t*.02f,.034f-t*.02f,Gold);
                last = next;
            }
            paint.Ribbon(tip,pool,.009f,.009f,Pearl);
            Disc(pool,shore.Bite ? .072f : .119f,Pearl);
            Disc(pool+Vector3.Up*.014f,shore.Bite ? .05f : .088f,Ruby);
            paint.Arc(pool,.18f+(time*1.7f%1)*.34f,0,Mathf.Tau,shore.Bite ? .045f : .014f,Foam);
            if (!shore.Bite)
            {
                float gap = 1-shore.Bobber;
                var nose = pool+new Vector3(-1.85f*gap,0,.5f*gap);
                var tail = nose+new Vector3(style==2 ? -1 : -.72f,0,.13f*beat);
                var ink = new Color("073441",.58f);
                float span = style==2 ? .084f : style==3 ? .37f : .16f;
                paint.Ribbon(nose,nose.Lerp(tail,.31f),.02f,span,ink);
                paint.Ribbon(nose.Lerp(tail,.31f),tail,span,.033f,ink);
                paint.Ribbon(tail,tail+new Vector3(-.19f,0,.08f*beat),.034f,style<2 ? .136f : .012f,ink);
                return;
            }
        }
        if (!still && age<.53f && (shore.Caught || shore.Bobber<1.38f))
        {
            float t = shore.Fishing ? Mathf.Min(1,(shore.Bobber-1)*2.7f) : age/.53f;
            paint.Arc(pool,.29f+t*.73f,0,Mathf.Tau,.03f,new(Pearl,1-t));
            for (int i=0;i<11;i++)
            {
                var p = pool+Polar(i*2.4f,.19f+.63f*t)+Vector3.Up*(t*(1-t)*(1.3f+i%3));
                paint.Ribbon(p,p+Polar(i*2.4f,.085f)+Vector3.Up*.093f,.035f,0,new(Foam,1-t));
            }
        }
        var model = shown = fish[style];
        model.Visible = true;
        var from = pool+new Vector3(-.29f,.064f+.048f*beat,0);
        model.Position = from.Lerp(foot+Vector3.Up*(style==3 ? 2.05f : 1.83f),rise)+new Vector3(3.92f,3.72f,0)*(rise*(1-rise));
        model.Rotation = new(-.62f,.15f*beat,.19f+.1f*beat+rise*(1-rise)*2.3f);
        model.GetChild<Node3D>(0).Rotation = new(0,.52f*beat,0);
        model.Scale = Vector3.One*((.93f+.42f*rise)*(1-.99f*Mathf.SmoothStep(1.17f,1.45f,age)));
    }
}

public static partial class SalvageArt
{
    public static Node3D Fish(uint style)
    {
        var body = new ActorGeometry();
        var tail = new ActorGeometry();
        Color main = new(style switch { 0 => "f24159", 1 => "147785", 2 => "47f8ec", _ => "584aa9" });
        Color fin = style==0 ? Gold : style==1 ? new("ff7e0d") : new("93eaff");
        if (style==2)
        {
            body.Tube([new(-.32f,0,0),new(-.12f,-.07f,0),new(.08f,.03f,0),new(.27f,0,0)],[.05f,.082f,.106f,.07f],main);
            tail.Tube([Vector3.Zero,new(-.21f,.114f,0),new(-.43f,.016f,0),new(-.63f,.164f,0)],[.055f,.054f,.036f,.01f],main);
        }
        else
        {
            body.Sphere(Vector3.Zero,new(.328f,.181f,.136f),main);
            body.Sphere(new(.048f,-.065f,0),new(.26f,.135f,.121f),Ivory);
            if (style==3)
            {
                foreach (int s in new[]{-1,1})
                {
                    body.Polygon([new(.23f,0,0),new(-.16f,.49f*s,0),new(-.36f,.56f*s,0),new(-.23f,0,0)],main,Vector3.Back);
                    body.Tube([new(.17f,.077f*s,0),new(-.16f,.49f*s,0),new(-.36f,.56f*s,0)],[.019f,.027f,.005f],fin);
                    body.Sphere(new(-.166f,.36f*s,0),Vector3.One*.033f,Light);
                }
                tail.Tube([Vector3.Zero,new(-.28f,.031f,0),new(-.6f,-.11f,0)],[.046f,.027f,.009f],fin);
            }
            else
            {
                body.Polygon([new(-.19f,.09f,0),new(-.175f,.273f,0),new(.08f,.137f,0)],fin,Vector3.Back);
                for (int s=-1;s<=1;s+=2)
                    tail.Polygon([new(.064f,.068f*s,0),new(-.214f,.191f*s,0),new(-.154f,0,0),new(.064f,0,0)],fin,Vector3.Back);
            }
        }
        if (style==1)
        {
            body.Tube([new(.16f,.127f,0),new(.23f,.34f,0),new(.39f,.29f,0)],.017f,Gold);
            body.Sphere(new(.39f,.29f,0),Vector3.One*.084f,Light);
        }
        for (int s=-1;s<=1;s+=2)
        {
            body.Sphere(new(.195f,.055f,(style==2 ? .075f : .106f)*s),Vector3.One*.054f,Ink);
            body.Sphere(new(.212f,.076f,(style==2 ? .119f : .15f)*s),Vector3.One*.018f,Ivory);
            if(style!=2)
            {
                body.Polygon([new(.068f,.023f,.14f*s),new(-.126f,-.092f,.19f*s),new(-.103f,.023f,.17f*s)],fin,Vector3.Back*s);
                for(int i=0;i<3;i++)
                    body.Sphere(new(-.17f+.081f*i,.093f,.104f*s),Vector3.One*.025f,Gold);
            }
        }
        var root = Model(body,"Catch");
        var end = Model(tail,"Tail");
        end.Position = new(-.29f,0,0);
        root.AddChild(end);
        root.Visible = false;
        return root;
    }
}
