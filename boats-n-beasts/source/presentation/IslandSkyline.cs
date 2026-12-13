using Godot;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void BlossomHill(Sculptor art)
    {
        var tower = P(.81f,.87f,-5.88f);
        Rock(art,tower-Vector3.Up*.99f,P(2.04f,1.14f,1.62f),173);
        var basePose = new Transform3D(new Basis(Vector3.Up,-.21f).Scaled(Vector3.One*.73f),tower);
        art.Append(lighthouseMesh ??= BuildLighthouse(),basePose);
        art.Lights.Add((basePose*P(0,2.72f,0),1.08f,true));
        House(art,P(-.84f,.33f,-5.81f),.63f,-.17f,true);
        var left = P(-2.31f,1.03f,-5.35f);
        var right = P(2.39f,1.31f,-5.42f);
        Rock(art,left-Vector3.Up*1.18f,P(1.59f,1.46f,1.46f),213);
        Rock(art,right-Vector3.Up*1.45f,P(1.53f,1.65f,1.46f),183);
        TreeAt(art,left,2.31f,761,style:Tree.Blossom);
        TreeAt(art,right,1.65f,182,style:Tree.Blossom);
        Lanterns(art,left+Vector3.Up*.51f,tower+P(-.28f,.92f,.36f),13);
        Lanterns(art,tower+P(.28f,.92f,.36f),right+Vector3.Up*.59f,7);
        TreeAt(art,P(-5.59f,.28f,-.42f),1.73f,146,style:Tree.Cypress);
        TreeAt(art,P(5.53f,.24f,-1.05f),1.44f,567,style:Tree.Blossom);
    }

    static void FishingVillage(Sculptor art)
    {
        for (int i = -2; i <= 2; ++i)
        {
            var p = Around(-Mathf.Pi*.5f + i*.307f,5.96f,.49f + .49f*Mathf.Cos(i*2.93f));
            Rock(art,p-Vector3.Up*(p.Y+.28f),P(1.88f,p.Y+.44f,1.34f),(uint)(184+i));
            House(art,p,.76f,-i*.24f,i%2==0);
            if (i == 0) House(art,p+Vector3.Up*1.03f,.56f,.17f,false);
            if (i%2 == 0) art.Lights.Add((p+P(0,.55f,.6f),.74f,false));
        }
        foreach (int side in new[]{-1,1})
        {
            var old = art.Transform;
            art.Transform = new Transform3D(new Basis(Vector3.Up,-side*.77f).Scaled(Vector3.One*.74f),P(side*5.32f,.19f,-2.31f));
            MarketStall(art);
            art.Transform = old;
            var pole = P(5.56f*side,1.76f,-.93f);
            art.Tube(pole-Vector3.Up*1.63f,pole,.053f,.04f,Wood);
            art.Ellipsoid(pole,P(.069f,.11f,.069f),Lamp);
            Lanterns(art,pole,P(3.47f*side,1.61f,-4.52f),15);
            Lanterns(art,P(3.47f*side,1.61f,-4.52f),P(0,2.48f,-5.73f),15);
        }
    }

    static void LostGalleon(Sculptor art)
    {
        var old = art.Transform;
        art.Transform = new Transform3D(Basis.FromEuler(P(.12f,.13f,-.12f)), P(-.36f,.48f,-6.03f));
        Vector3 Rib(float x, float y, float side)
        {
            float edge = x*x*.121f;
            return P(x, y+edge-.27f,side*(.42f-.31f*edge+.17f*y));
        }
        for (int i = -5; i <= 4; i++)
        {
            float x = .55f*i;
            for(int side=-1;side<=1;side+=2)
            {
                art.Tube(Rib(x,-.48f,side),Rib(x,1.47f+.15f*Mathf.Sin(i*3.5f),side),.08f,.04f,Wood,6);
                for(int j=0; j<7; j++)
                {
                    if (Mathf.Abs(i-1)<2 && j > 3 && side > 0) continue;
                    float y = -.47f+j*.233f;
                    var board = j==5 ? Nightwood : j==6 ? Brass : Wood.Lerp(Plank,.19f*((i+5+j)%4));
                    art.Quad(Rib(x,y,side),Rib(x+.55f,y,side),Rib(x+.55f,y+.223f,side),Rib(x,y+.223f,side),board);
                }
            }
            if(i%2==0)
                art.Tube(Rib(x,.86f,-1),Rib(x,.86f,1),.066f,.066f,Nightwood,6);
        }
        var peak = P(-.37f,3.59f,0);
        art.Tube(P(-1,0,0),peak,.124f,.068f,Wood);
        art.Tube(P(-2.41f,2.32f,0),P(1.03f,2.89f,0),.069f,.054f,Wood);
        for(int i=-2;i<=2;i++)
            art.Tube(peak-Vector3.Up*.23f,Rib(i*1.31f,1.27f,-1),.012f,.012f,Nightwood,4);
        for (int i=0;i<14;i++)
        {
            var p = P(-2.36f+.235f*i,2.32f+.039f*i,.045f);
            float extent = .99f+.36f*Mathf.Cos(i*2.46f);
            Vector3 Cloth(float x,float y) => p + P(x-.19f*y,-y,.36f*Mathf.Sin(y*2.1f));
            var cloth = Leaves(i%3==0 ? Coral : WineCloth);
            art.Quad(Cloth(0,0),Cloth(.23f,0),Cloth(.23f,.46f),Cloth(0,.46f),cloth);
            art.Face(Cloth(0,.46f),Cloth(.23f,.46f),Cloth(.13f,extent),cloth);
        }
        art.Ellipsoid(peak,Vector3.One*.102f,Brass);
        art.Transform = old;
        for (int i=0; i<8; ++i)
        {
            var p = Around(-.66f+.21f*i,5.67f,.05f);
            if (OnBridge(Isle.Wreck,p)) continue;
            var q = p+P(.23f,1.11f+.53f*Mathf.Cos(i*.71f),.26f);
            art.Tube(p,q,.134f,.064f,Wood,5);
            art.Tube(q-Vector3.Up*.17f,q,.084f,.069f,Brass,5);
            var previous = Around(-.87f+.21f*i,5.67f,.46f);
            if (i>0 && !OnBridge(Isle.Wreck,previous)) art.Tube(p+Vector3.Up*.49f,previous,.103f,.074f,Nightwood,5);
        }
    }

    static readonly Color WineCloth = new("8a3042");

    static void CrownGate(Sculptor art)
    {
        var slab = new Color("323750");
        var patina = new Color("147881");
        for (int i = -3; i <= 3; i++)
        {
            float h = i == 0 ? 3.5f : 2.74f-.31f*Mathf.Abs(i);
            var p = Around(-Mathf.Pi*.5f+.181f*i,5.89f,-.16f);
            art.Tube(p,p+Vector3.Up*h,.66f,.43f,slab,7);
            art.Tube(p+Vector3.Up*(h-.25f),p+Vector3.Up*(h-.12f),.489f,.48f,Brass,7);
            art.Tube(p+Vector3.Up*h,p+Vector3.Up*(h+.76f),.434f,.027f,patina,7);
            art.Ellipsoid(p+Vector3.Up*(h+.76f),Vector3.One*.135f,Lamp,7,4);
        }
        var center = P(0,1.77f,-5.28f);
        Vector3 Arc(float t,float r) => center+P(Mathf.Cos(t)*r,Mathf.Sin(t)*r,0);
        for (int i=0; i<24; i++)
        {
            float a = i*Mathf.Tau/24, b = (i+1)*Mathf.Tau/24;
            art.Tube(Arc(a,1.03f),Arc(b,1.03f),.066f,.066f,Brass,7);
            if (i%3 == 0) art.Face(Arc(a-.19f,.95f),Arc(a+.19f,.95f),Arc(a,.47f),Lamp);
        }
        art.Ellipsoid(center,P(.38f,.38f,.14f),patina);
        art.Ellipsoid(center+Vector3.Back*.095f,P(.22f,.22f,.16f),Lamp);
        art.Lights.Add((center+Vector3.Back*.24f,1.36f,false));
        for(int side=-1;side<=1;side+=2)
        {
            for (int i=0; i<5; i++)
            {
                var p = Around(-.85f+i*.324f,5.81f);
                p.X *= side;
                if (OnBridge(Isle.Crown,p)) continue;
                var tip = p + P(-side*.44f,1.94f-i*.23f,0);
                var joint = p.Lerp(tip,.58f)+P(.61f*side,0,.21f);
                art.Tube(p,joint,.338f,.256f,slab,7);
                art.Tube(joint,tip,.256f,.015f,patina,7);
                art.Tube(joint,joint.Lerp(tip,.17f),.264f,.24f,Brass,7);
            }
        }
    }
}
