using Godot;
using V2 = System.Numerics.Vector2;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    public static Node3D Brine()
    {
        var art = new Sculptor(DefaultLandmarkSizes);
        Color blue = new("25749b"), fin = new("203e71"), pearl = new("ffedc6"), foam = new("7af5ed");
        art.Ellipsoid(P(0,0,-.18f),P(.39f,.36f,.62f),blue,16,10);
        art.Ellipsoid(P(0,-.105f,-.34f),P(.38f,.25f,.49f),pearl);
        art.Tube(P(0,0,.07f),P(0,.015f,.68f),.32f,.095f,blue);
        art.Tube(P(0,.015f,.67f),P(0,.23f,.84f),.095f,.075f,fin);
        for (int i=-1;i<=1;i+=2)
        {
            var eye = P(i*.32f,.09f,-.47f);
            art.Ellipsoid(eye,Vector3.One*.079f,Nightwood);
            art.Ellipsoid(eye+P(i*.036f,.042f,-.046f),Vector3.One*.027f,pearl);
            art.Tube(P(i*.32f,0,-.18f),P(i*.64f,.114f,.13f),.125f,.015f,fin);
            art.Tube(P(0,.21f,.84f),P(i*.37f,.35f,.99f),.098f,.012f,fin);
            for(int j=0;j<3;j++)
                art.Ellipsoid(P(i*.22f,.283f,-.26f+j*.146f),Vector3.One*(.052f-.008f*j),foam,7,4);
        }
        var root = art.Finish("Brine");
        var spray = new Sculptor(DefaultLandmarkSizes);
        for (int i=-1;i<=1;i++)
        {
            var tip = P(i*.14f,.68f-.16f*i*i,i*.115f);
            spray.Tube(Vector3.Zero,tip,.034f,.017f,foam,6);
            spray.Ellipsoid(tip,Vector3.One*.061f,pearl);
            spray.Ellipsoid(tip*1.32f,Vector3.One*.036f,foam);
        }
        var spout = spray.Finish("Spout");
        spout.Position = P(0,.34f,-.26f);
        root.AddChild(spout);
        return root;
    }
}

public partial class Beacons
{
    public static readonly V2 BrineAtPier = new(139,68);
    readonly Node3D brine = EnvironmentArt3D.Brine();

    void Whale(Voyage v,float t,bool still)
    {
        bool sailing = v.Stage==1 && v.Beach==null && v.BrineTow>0;
        brine.Visible = v.Stage==0 && (v.Beach?.LookingBack==true || v.BrineTow>0) || sailing;
        if (!brine.Visible) return;
        float phase = still ? 0 : t*2.8f;
        float departure = sailing ? 1 : v.Mode==VoyageMode.Returning ? Mathf.SmoothStep(.26f,1,v.Transition) : 0;
        var beside = v.Position + V2.Lerp(BrineAtPier,new(225,118),departure);
        float depth = sailing ? 1-Mathf.SmoothStep(0,.6f,v.BrineTow) : 0;
        if (sailing && !v.World.IsWater(beside,75)) depth = 1;
        brine.Position = NativeStage3D.Point(beside,.078f+.058f*Mathf.Sin(phase)-depth);
        brine.Rotation = new(.14f*Mathf.Cos(phase),sailing ? -v.Heading : Mathf.Lerp(1.23f,Mathf.Pi,departure),.07f*Mathf.Sin(phase));
        float jet = still ? 1 : Mathf.SmoothStep(.05f,.65f,Mathf.Sin(phase*.65f));
        brine.GetNode<Node3D>("Spout").Scale = Vector3.One*(jet*(1-depth));
    }
}
