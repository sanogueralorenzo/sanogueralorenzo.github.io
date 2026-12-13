using Godot;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void BellPipes(Sculptor art,Core.Crossing span,System.Numerics.Vector2 origin)
    {
        var along = NativeStage3D.Point(span.End-span.Start);
        var forward = along.Normalized();
        var side = forward.Cross(Vector3.Up);
        var slate = new Color("39365c");
        for (int i=0;i<3;i++)
        {
            float t = Core.Headlands.BellProgress(i);
            var center = NativeStage3D.Point(span.Start-origin,Plateau+.055f+span.Rise(t)*.01f)+along*t;
            var edge = side*span.Width*.01f;
            art.Quad(center-edge-forward*.12f,center-edge+forward*.12f,center+edge+forward*.12f,center+edge-forward*.12f,Brass,Vector3.Up);
            for (int j=-i;j<=i;j+=2)
                art.Ellipsoid(center+side*(.19f*j),P(.092f,.038f,.09f),Lamp,8,4);
            foreach (int sign in new[]{-1,1})
            {
                var basePoint = center+side*sign*1.54f;
                for (int j=-1;j<=1;j++)
                {
                    var root = basePoint+forward*(j*.48f)+side*sign*.23f*Mathf.Abs(j);
                    var lip = root+Vector3.Up*(2.21f-i*.43f-.84f*Mathf.Abs(j)+.16f*j);
                    art.Tube(root with { Y=0 },root,.68f,.46f,slate,6);
                    art.Tube(root,lip,.31f,.22f,Jade,8);
                    art.Tube(lip,lip+Vector3.Up*.16f,.25f,.32f,Brass,8);
                    art.Tube(lip+Vector3.Up*.16f,lip+Vector3.Up*.17f,.235f,.235f,Nightwood,8);
                    if (j==0) TideCrystal(art,lip+Vector3.Up*.15f,1.09f);
                }
            }
        }
    }

    static void CrownHeights(Sculptor art,int index,float top)
    {
        if (index==14)
        {
            var post = P(-1.92f,top,.54f);
            art.Tube(post,post+Vector3.Up*1.64f,.083f,.061f,Wood);
            Lanterns(art,post+Vector3.Up*1.6f,post+P(-1.16f,0,1.38f),6);
            PrisonAnchor(art,post+P(0,.76f,.11f),1.12f,Brass);
            return;
        }
        if (index==15)
        {
            OverlookDeck(art,top);
            return;
        }
        var altar = index switch
        {
            10 => P(.91f,top,-2.2f),
            11 => P(-.48f,top,-1.75f),
            12 => P(0,top,-2.32f),
            _ => P(-1.66f,top,-1.47f)
        };
        Color slate = new("39365c"), copper = new("cb8453");
        if (index==11)
        {
            art.Transform=new Transform3D(Basis.Identity.Scaled(Vector3.One*1.75f),altar);
            AncientArch(art,845);
            art.Transform=Transform3D.Identity;
            var bell=altar+Vector3.Up*1.66f;
            art.Tube(bell,bell+Vector3.Up*.64f,.093f,.093f,Brass);
            art.Tube(bell,bell-Vector3.Up*.62f,.28f,.44f,Jade,12);
            art.Tube(bell-Vector3.Up*.62f,bell-Vector3.Up*.77f,.44f,.59f,copper,12);
            art.Ellipsoid(bell-Vector3.Up*.83f,Vector3.One*.142f,Lamp);
            art.Lights.Add((bell-Vector3.Up,1.46f,false));
            return;
        }
        if (index==12)
        {
            for(int i=0;i<48;i++)
            {
                float a=Mathf.Tau*i/48;
                var p=Around(a,2.04f,top+.024f);
                var end=Around(a+Mathf.Tau/48,2.04f,top+.024f);
                art.Tube(p,end,.027f,.027f,Brass,5);
                if (i%4==0) art.Face(p,end,Around(a+.065f,1.57f,top+.023f),Lamp);
            }
            var center=altar+Vector3.Up*1.76f;
            Vector3 Moon(float t,float r) => center+P(Mathf.Cos(t)*r,Mathf.Sin(t)*r,0);
            for(int i=0;i<32;i++)
            {
                float a=i*Mathf.Tau/32, b=(i+1)*Mathf.Tau/32;
                art.Tube(Moon(a,1.71f),Moon(b,1.71f),.092f,.092f,copper,7);
                art.Tube(Moon(a,1.44f),Moon(b,1.44f),.034f,.034f,Lamp,6);
                if (i%4==0) TideCrystal(art,Moon(a,1.62f),.74f);
            }
            art.Lights.Add((center,2.3f,false));
            return;
        }
        for(int i=-2;i<=2;i++)
        {
            var basePoint=altar+P(i*.58f,0,.135f*i*i);
            float height=(i==0 ? 2.86f : 2.37f-.54f*Math.Abs(i))*(index==10 ? 1 : .82f);
            var tip=basePoint+Vector3.Up*height;
            art.Tube(basePoint-Vector3.Up*.11f,tip,.38f,.285f,slate,6);
            art.Tube(tip-Vector3.Up*.24f,tip-Vector3.Up*.14f,.316f,.316f,copper,6);
            TideCrystal(art,tip,i==0 ? 1.83f : 1.05f);
        }
        PrisonAnchor(art,altar+P(0,1.21f,.4f),1.94f,Brass);
        art.Lights.Add((altar+P(0,2.51f,.55f),1.75f,false));
    }

    static void OverlookDeck(Sculptor art,float top)
    {
        var heel=P(.89f,top,-1.66f);
        var yard=heel+P(-.28f,2.69f,0);
        var peak=heel+P(-.41f,3.89f,0);
        art.Tube(heel,peak,.16f,.07f,Wood,9);
        art.Tube(yard-P(1.96f,.16f,0),yard+P(1.96f,.16f,0),.074f,.065f,Plank);
        art.Tube(peak-P(0,.19f,0),peak,.086f,.086f,Brass);
        art.Face(peak,peak-P(1.22f,.19f,0),peak-P(0,.54f,0),WineCloth);
        for (int i=-1;i<=1;i++)
        {
            var hook=yard+P(1.47f*i,.12f*i,.08f);
            var light=hook-P(0,i==0 ? 1.25f : .82f,0);
            art.Tube(hook,light,.021f,.021f,Nightwood,5);
            art.Tube(light,light+Vector3.Up*.48f,.208f,.201f,Lamp,8);
            art.Tube(light+Vector3.Up*.48f,light+Vector3.Up*.62f,.28f,.078f,WineCloth,8);
            art.Tube(light-Vector3.Up*.066f,light,.23f,.23f,Brass,8);
            art.Lights.Add((light,1.18f,false));
            if (i!=0) Lanterns(art,peak,hook,6);
        }
        for (int i=-4;i<=4;i++)
        {
            var plank=P(-.65f+i*.27f,top+.01f,1.89f);
            art.RoundedBox(plank,P(.263f,.065f,2.31f-.037f*i*i),.013f,i%4==0 ? WineCloth : Plank);
        }
        for (int i=-1;i<=1;i+=2)
        {
            var p=P(-.65f+i*1.28f,top,2.61f);
            art.Tube(p,p+Vector3.Up*.61f,.12f,.085f,Nightwood,7);
            art.Tube(p+Vector3.Up*.49f,p+Vector3.Up*.57f,.124f,.123f,Brass,7);
            art.Ellipsoid(p+Vector3.Up*.72f,P(.12f,.19f,.12f),Lamp);
        }
    }
}
