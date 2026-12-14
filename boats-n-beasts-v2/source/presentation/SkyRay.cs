using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class SkyRay : MeshInstance3D
{
    public V2 At { get; private set; }
    float flank=1;
    float yaw;
    public override void _Ready()
    {
        var art=new ActorGeometry();
        Color midnight=new("24245f"), iris=new("5349ad"), reef=new("27c8ce");
        Color moon=new(.53f,.98f,1,.25f), sun=new(1,.77f,.26f,.25f);
        art.Sphere(new(0,0,-.08f),new(.43f,.21f,.75f),midnight);
        art.Sphere(new(0,-.06f,-.13f),new(.41f,.18f,.71f),moon);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 Wing(float t,float v)
            {
                float z=-.73f+1.09f*t+.27f*MathF.Sin(t*Mathf.Pi)+1.53f*(1-t)*v;
                float h=.03f+.13f*(1-t)*MathF.Sin(v*Mathf.Pi)-.1f*t;
                return new(sign*(.14f+1.55f*t),h,z);
            }
            float[] bands=[0,.085f,.29f,.62f,.88f,1];
            Color[] colors=[moon,reef,iris,midnight,reef];
            for(int i=0;i<14;i++)
            {
                float t=i/14f,u=(i+1)/14f;
                for(int j=0;j<colors.Length;j++)
                {
                    float v=bands[j],w=bands[j+1];
                    art.Polygon([Wing(t,v),Wing(u,v),Wing(u,w),Wing(t,w)],colors[j],Vector3.Up);
                }
                if (i>=3 && i<12 && i%2==1)
                    art.Sphere(Wing(t,.52f)+Vector3.Up*.015f,new(.038f,.024f,.054f),moon,7,4);
            }
            art.Tube([new(sign*.25f,0,-.5f),new(sign*.32f,.02f,-.77f),new(sign*.29f,.08f,-.96f),
                new(sign*.2f,.15f,-1.08f)],[.13f,.1f,.056f,.005f],moon);
            art.Sphere(new(sign*.265f,.112f,-.5f),new(.082f,.066f,.10f),midnight);
            art.Sphere(new(sign*.283f,.15f,-.53f),new(.045f,.043f,.057f),sun);
        }
        art.Crystal(new(0,.201f,-.1f),new(.134f,.045f,.3f),sun);
        for(int j=0;j<3;j++)
            art.Sphere(new(0,.19f-j*.037f,.18f+j*.16f),new(.04f,.025f,.05f),moon,7,4);
        var tail=new Vector3[20];
        var radii=new float[tail.Length];
        for(int i=0;i<tail.Length;i++)
        {
            float t=i/(tail.Length-1f);
            tail[i]=new(0,.03f-.19f*t,.4f+1.84f*t);
            radii[i]=.018f+.104f*(1-t)*(1-t);
        }
        art.Tube(tail,radii,reef,6);
        art.Crystal(tail[^1],new(.072f,.065f,.18f),sun);
        Mesh=art.Mesh(DioramaSurface.Material);
        SetInstanceShaderParameter("subject",1f);
        SetInstanceShaderParameter("sky_ray",true);
        Visible=false;
    }

    public void Advance(Sailing boat,float clock,float dt,bool sailing,bool atSea)
    {
        bool reset=!Visible || dt==0;
        Visible=atSea && boat.Song.Awake;
        if (!Visible) return;
        float age=boat.Time-boat.Song.WokeAt;
        float leap=boat.Song.Harmony ? MathF.Sin(Math.Clamp(age/1.6f,0,1)*MathF.PI):0;
        float rise=boat.Song.Harmony?1:Mathf.SmoothStep(0,1.1f,age);
        float bob=.2f*MathF.Sin(clock*2.3f);
        var forward=boat.Forward;
        var side=new V2(-forward.Y,forward.X);
        if (reset)
        {
            flank=boat.Song.Island is string id && boat.World.Islands.TryGetValue(id,out var island)
                && V2.Dot(side,island.Position-boat.Position)>0 ? -1:1;
        }
        side*=flank;
        float wave=clock*.86f;
        var target=boat.Position-forward*155+side*(277+34*MathF.Sin(wave));
        if (!sailing)
        {
            target=new(-254+72*MathF.Cos(wave),-87+42*MathF.Sin(wave));
            forward=new(-MathF.Sin(wave),.58f*MathF.Cos(wave));
        }
        At=reset?target:V2.Lerp(At-boat.Shift,target,1-MathF.Exp(-dt*8));
        float heading=-MathF.Atan2(forward.X,-forward.Y);
        yaw=reset?heading:Mathf.LerpAngle(yaw,heading,1-MathF.Exp(-dt*7));
        Position=NativeStage3D.Point(At,sailing?Mathf.Lerp(-.5f,1.65f+bob+leap*1.8f,rise):1.16f+bob);
        Rotation=new(.07f*MathF.Cos(clock*2.3f)+.48f*(1-rise),yaw,sailing?-.35f*boat.Bank+leap*.8f:.23f);
        Scale=Vector3.One*(sailing?.94f:.67f);
    }
}
