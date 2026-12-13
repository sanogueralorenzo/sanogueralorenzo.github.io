using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static Node3D Shrine(Sculptor art, Place place)
    {
        float r = place.Radius * .01f;
        var at = new Vector2(0,0);
        float room = 0;
        for (int i=0; i<27; ++i)
        {
            var p = Vector2.FromAngle(i*2.4f)*r*(i/27f)*.55f;
            float fit = InlandClearance(place.Shape!,p);
            if (fit <= room) continue;
            room=fit;
            at=p;
        }
        var start=P(at.X,.17f,at.Y);
        float scale = Math.Min(1.16f, room*1.65f);
        var old=art.BeginWorldProp();
        art.Transform=new Transform3D(new Basis(Vector3.Up,-.26f).Scaled(Vector3.One*scale),start);
        art.Tube(Vector3.Zero,Vector3.Up*.14f,.59f,.53f,Nightwood,8);
        art.Tube(Vector3.Up*.14f,Vector3.Up*.20f,.55f,.51f,Brass,8);
        for(int side=-1;side<=1;side+=2)
        {
            var foot=P(side*.352f,.19f,0);
            art.Tube(foot,foot+Vector3.Up*.94f,.067f,.05f,Coral,8);
            art.Tube(foot,foot+Vector3.Up*.18f,.101f,.084f,Jade,8);
            art.RoundedBox(foot+Vector3.Up*.84f,P(.21f,.13f,.24f),.02f,Brass);
        }
        art.RoundedBox(P(0,1.13f,0),P(1.19f,.105f,.44f),.02f,Coral);
        for(int i=0;i<8;i++)
        {
            Vector3 Rim(int j) => P((j-4)*.173f,1.23f+.012f*(j-4)*(j-4),0);
            art.Tube(Rim(i),Rim(i+1),.109f,.109f,Jade,6);
        }
        art.Tube(P(0,.7f,0),P(0,1.12f,0),.013f,.013f,Brass,6);
        art.Ellipsoid(P(0,.715f,0),P(.207f,.278f,.207f),Nightwood,10,6);
        art.Tube(P(0,.48f,0),P(0,.52f,0),.123f,.149f,Brass,8);
        art.EndProp(old);
        ShoreGarden(art, place);
        var root=art.Finish("Shrine");
        var flame=new Node3D { Name="Flame", Position=start+Vector3.Up*.715f*scale, Scale=Vector3.One*scale, Visible=false };
        var orb = new ActorGeometry();
        orb.Sphere(Vector3.Zero,P(.217f,.28f,.217f),Lamp);
        flame.AddChild(new MeshInstance3D{Mesh=orb.Mesh(DioramaSurface.Material)});
        Lantern.Mount(flame,Vector3.Zero,1.36f,false);
        root.AddChild(flame);
        return root;
    }
}
