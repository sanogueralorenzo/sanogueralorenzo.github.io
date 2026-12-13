using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Leviathan : Node3D
{
    readonly Node3D[] spine=new Node3D[12];
    readonly V2[] track=new V2[12];
    static readonly Color Scales=new("173955"), Fin=new("27bdb7"), Glow=new("53ffff44"), Ruby=new("ff53352f");
    public override void _Ready()
    {
        for(int i=0;i<spine.Length;i++)
        {
            var b=new ActorGeometry();
            b.Sphere(Vector3.Zero,new(.81f,.68f,.93f),Scales,12,8);
            b.Sphere(new(0,-.22f,-.06f),new(.82f,.39f,.86f),Fin,11,7);
            b.Tube([new(0,.38f,-.3f),new(0,.92f,.08f),new(0,1.35f,.64f)],[.32f,.19f,.015f],Fin,6);
            foreach(int side in new[]{-1,1})
            {
                b.Sphere(new(side*.712f,.14f,-.064f),new(.13f,.106f,.42f),Glow,8,5);
                if (i>0) continue;
                b.Tube([new(side*.45f,.33f,0),new(side*.81f,.76f,.41f),new(side*.91f,1.13f,1.06f)],[.23f,.147f,.005f],new("ffd677"));
                b.Sphere(new(side*.56f,.27f,-.61f),new(.21f,.15f,.16f),Ruby,10,6);
                b.Sphere(new(side*.56f,.37f,-.68f),new(.052f,.072f,.066f),Scales);
                for(int j=0;j<4;j++)
                {
                    var fang=new Vector3(side*(.13f+j*.12f),.02f,-1.51f+.047f*j);
                    b.Tube([fang,fang+Vector3.Down*.27f],[.077f,.007f],new("ffefa1"),6);
                }
            }
            if(i==0)
            {
                b.Sphere(new(0,.14f,-1),new(.71f,.26f,.67f),Scales);
                b.Sphere(new(0,-.25f,-1.08f),new(.62f,.144f,.52f),Ruby);
            }
            AddChild(spine[i]=new MeshInstance3D{Mesh=b.Mesh(DioramaSurface.Material)});
            spine[i].Scale=Vector3.One*(i==0 ? 1.17f:1-i*.059f);
        }
    }
    public void Follow(Regatta race)
    {
        var at=race.Position-race.Forward*race.Gap;
        var across=new V2(-race.Forward.Y,race.Forward.X);
        at+=across*(MathF.Sin(race.Time*3)*race.Gap*.18f);
        for(int i=0;i<spine.Length;i++)
        {
            var dir=i==0 || !Visible ? race.Forward:OceanWorld.Unit(track[i-1]-track[i],race.Forward);
            track[i]=i==0?at:track[i-1]-dir*(128-6*i);
            float lift=.4f*MathF.Sin(5*race.Time-i*1.04f);
            spine[i].Position=NativeStage3D.Point(track[i],i==0 ? .53f+lift*.4f : lift-.22f);
            spine[i].Rotation=new(0,-MathF.Atan2(dir.X,-dir.Y),lift*.32f);
        }
        Visible=true;
    }
}
