using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void FloatLine(Sculptor art,Vector3 start,Vector3 end,int count,float sag)
    {
        Vector3 Cord(float t) => start.Lerp(end,t)-Vector3.Up*(4*t*(1-t)*sag);
        for (int i=0;i<count;i++)
        {
            var a = Cord((float)i/count);
            var b = Cord((float)(i+1)/count);
            art.Tube(a,b,.023f,.023f,Wood,5);
            art.Ellipsoid(a.Lerp(b,.5f),P(.115f,.141f,.115f),i%3==1 ? Linen : Coral,8,5);
        }
    }

    static void Trawlworks(Sculptor art,int index,float top,ref SeedRandom rng)
    {
        Vector3 At(float x,float z) => P(x,top,z);
        var up = Vector3.Up;
        var right = Vector3.Right;
        void Pole(Vector3 at,float height)
        {
            var tip = at+up*height;
            art.Tube(at-up*.09f,tip,.102f,.071f,Nightwood,8);
            art.Tube(tip-up*.33f,tip-up*.08f,.079f,.078f,Coral,8);
            art.Ellipsoid(tip,P(.106f,.131f,.106f),Lamp,8,5);
        }
        if (index==2)
        {
            var post = At(-3.28f,.33f);
            Pole(post,1.52f);
            var crate = At(-2.29f,1.04f);
            SupplyCrate(art,crate,.69f);
            FloatLine(art,post+up*1.39f,crate+up*.73f,5,.23f);
        }
        if (index==16)
        {
            var hut = At(.85f,-2.51f);
            House(art,hut,1.23f,-.24f,true);
            var rack = At(2.73f,-1.78f);
            Pole(rack,2.37f);
            FloatLine(art,hut+up*1.86f,rack+up*2.27f,7,.36f);
            for (int i=-6;i<=6;i++)
            {
                var spot = At(i*.32f,2.98f);
                art.RoundedBox(spot,P(.312f,.079f,1.52f+.24f*Mathf.Cos(i)),.018f,i%3==0 ? Wood : Plank);
                if (i%3==0) Pole(spot+Vector3.Back*.56f,.75f);
                if (i%2==0) Barrel(art,spot,.56f);
            }
            for (int i=-1;i<=1;i++)
                SupplyCrate(art,At(2.61f+i*.6f,-.8f-i*.14f),.62f);
            var sign = At(-3.04f,-.79f);
            Pole(sign,1.78f);
            FloatLine(art,sign+up*1.65f,At(-2.54f,-1.33f)+up*.17f,5,.05f);
        }
        if (index==17)
        {
            var heel = At(-.36f,-1.87f);
            var yard = heel+up*3.26f;
            art.Tube(heel,yard+up*.86f,.19f,.092f,Wood,9);
            art.Tube(yard-right*2.41f,yard+right*2.41f,.102f,.12f,Nightwood,8);
            art.Face(yard+up*.81f,yard+P(1.38f,.37f,.15f),yard+up*.18f,Leaves(Coral));
            foreach (int side in new[]{-1,1})
            {
                var end = yard+right*(side*2.16f);
                art.Tube(heel+up*1.54f,end,.122f,.071f,Plank,7);
                art.Tube(yard+up*.71f,end,.032f,.032f,Wood,6);
                var tie = yard+right*(side*1.52f);
                art.Tube(tie,tie+P(0,-.59f,.16f),.033f,.033f,Linen,6);
                var axis = end-P(0,2.02f,0);
                art.Tube(end,axis,.028f,.028f,Wood,6);
                art.Ellipsoid(axis,P(.19f,.31f,.19f),Lamp,9,6);
                art.Tube(axis+up*.24f,axis+up*.41f,.27f,.064f,Jade,7);
                art.Lights.Add((axis,1.5f,false));
                CliffGull(art,end+up*.09f,side);
            }
            var hub = heel+P(0,.87f,.29f);
            for (int i=0;i<10;i++)
            {
                Vector3 Spoke(int k) => P(Mathf.Cos(k*Mathf.Tau/10),Mathf.Sin(k*Mathf.Tau/10),0);
                art.Tube(hub,hub+Spoke(i)*.83f,.057f,.043f,Plank,6);
                art.Tube(hub+Spoke(i)*.64f,hub+Spoke(i+1)*.64f,.09f,.09f,Brass,6);
            }
            art.Ellipsoid(hub,P(.19f,.19f,.18f),Coral);
            for (int i=0;i<13;i++) art.RoundedBox(At(-.36f,i*.173f-2.19f),P(4.56f,.053f,.166f),.014f,i%3==0 ? Wood : Plank);
        }
        if (index==18)
        {
            House(art,At(-.92f,-2.43f),1.16f,.24f,false);
            TreeAt(art,At(1.27f,-2.92f),2.94f,rng.Next(),style:Tree.Blossom);
            for (int i=-2;i<=2;i++)
            {
                var beam = At(i*1.11f,1.26f);
                Pole(beam,1.24f);
                if (i==2) break;
                FloatLine(art,beam+up*1.16f,beam+up*1.16f+right*1.11f,4,.18f);
                for (int j=0;j<3;j++)
                {
                    var fish = beam+P(.179f+j*.363f,.57f,.057f);
                    art.Tube(fish+up*.36f,fish+up*.59f,.015f,.015f,Wood,5);
                    art.Tube(fish,fish+up*.41f,.096f,.024f,j==0 ? Jade : Stone,7);
                    art.Face(fish+up*.31f,fish+P(.119f,.48f,0),fish+P(-.119f,.48f,0),Leaves(Coral));
                    art.Ellipsoid(fish+P(0,.122f,.081f),Vector3.One*.039f,Nightwood,6,4);
                }
            }
            for (int i=0;i<5;i++) CliffGull(art,At(i*.78f-1.93f,2.23f+.51f*Mathf.Sin(7*i)),i%2==0 ? 1 : -1);
        }
        if (index==19)
        {
            var tree = At(-2,-1.51f);
            TreeAt(art,tree,4.51f,rng.Next(),style:Tree.Blossom);
            var tip = At(1.58f,-2.67f);
            Pole(tip,2.11f);
            Lanterns(art,tree+up*2.49f,tip+up*2.04f,12);
            for (int i=0;i<6;i++)
            {
                float a=i*.35f;
                var cache = At(-1.34f-1.53f*Mathf.Cos(a),-.74f+1.53f*Mathf.Sin(a));
                Barrel(art,cache,.57f);
                art.Ellipsoid(cache+up*.71f,Vector3.One*.175f,Brass,9,6);
            }
        }
        if (index!=20) return;
        var center = At(-1.03f,-2.23f)+up*1.42f;
        foreach (int side in new[]{-1,1})
        {
            var post = center+right*(side*1.27f);
            Pole(post-up*1.42f,1.52f);
            for (int i=-7;i<7;i++)
            {
                Vector3 Hull(int k) => center+P(k*.308f,.0152f*k*k,side*(.81f-.0123f*k*k));
                var a = Hull(i);
                var b = Hull(i+1);
                var keel = P(0,-.63f,0);
                art.Quad(a,b,b with { Z=center.Z }+keel,a with { Z=center.Z }+keel,Leaves(i%3==0 ? Jade : Wood));
                art.Tube(a,b,.083f,.083f,Linen,7);
                if (i%4==0) CliffGull(art,a+up*.076f,side);
            }
        }
        TreeAt(art,At(-3.28f,-.46f),3.4f,rng.Next(),style:Tree.Cypress);
        FloatLine(art,center+P(-1.82f,.58f,.61f),center+P(1.82f,.58f,.61f),11,.71f);
    }
}

public static partial class SalvageArt
{
    public static MeshInstance3D Trawl(bool aboard,bool gold)
    {
        var b = new ActorGeometry();
        Vector3 Knot(int i,int j)
        {
            float u=i*.125f,v=j*.167f;
            return new(u*(1-.77f*v),-.19f*(1-u*u)-v*.66f,.16f*(1-u*u)+v*.094f);
        }
        for (int i=-8;i<=8;i++)
        {
            var knot = Knot(i,0);
            if (i%2==0) b.Sphere(knot,Vector3.One*.122f,i%4==0 ? gold ? Gold : Red : Ivory);
            for (int j=0;j<6;j++)
            {
                var a = Knot(i,j);
                if (i<8)
                {
                    b.Tube([a,Knot(i+1,j)],j==0 ? .042f : .013f,Oak,5);
                    b.Tube([a,Knot(i+1,j+1)],.017f,Ivory,5);
                }
                if (i>-8) b.Tube([a,Knot(i-1,j+1)],.017f,Ivory,5);
            }
        }
        foreach (int side in new[]{-1,1})
            b.Tube([Knot(side*8,0),Knot(side*8,6),Knot(0,6)],.037f,Timber,6);
        if (aboard)
        {
            foreach (int side in new[]{-1,1})
            {
                Vector3 Lead(int i)
                {
                    var p = new Vector3(side*(.51f-.007f*i*i),-.046f-.063f*Mathf.Sin(Mathf.Pi*i/6),-.21f-.155f*i);
                    return p.Rotated(Vector3.Right,.85f)/.64f;
                }
                for (int i=0;i<7;i++)
                {
                    b.Tube([i==0 ? Knot(side*8,0) : Lead(i-1),Lead(i)],.026f,Oak,6);
                    b.Sphere(Lead(i),Vector3.One*.122f,i%2==0 ? gold ? Gold : Red : Ivory);
                }
            }
        }
        return Model(b,"Trawl");
    }

    public static MeshInstance3D SilverFish()
    {
        var b = new ActorGeometry();
        var p = new Vector3(0,-.48f,.205f);
        b.Sphere(p,new(.41f,.217f,.185f),new("b5fafb"));
        b.Sphere(p+new Vector3(-.237f,.04f,.144f),Vector3.One*.056f,Ink);
        for (int i=-1;i<=1;i+=2)
            b.Tube([p+Vector3.Right*.25f,p+new Vector3(.58f,i*.16f,0)],[.096f,.06f],Jade);
        return Model(b,"Catch");
    }
}
