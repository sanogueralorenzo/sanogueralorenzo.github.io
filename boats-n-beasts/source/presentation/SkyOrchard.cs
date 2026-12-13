using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void Suspension(Sculptor art,Crossing trail,System.Numerics.Vector2 origin)
    {
        var along = NativeStage3D.Point(trail.End-trail.Start);
        var side = along.Normalized().Cross(Vector3.Up);
        var up = Vector3.Up;
        float edge = Crossing.Anchorage / trail.Length;
        Vector3 Deck(float t) => NativeStage3D.Point(trail.Start-origin,Plateau+trail.Rise(t)*.01f)+along*t;
        foreach (int sign in new[]{-1,1})
        {
            var dir = side*sign;
            var rail = dir*(trail.Width*.01f);
            Vector3 Base(float t) => Deck(Mathf.Lerp(edge,1-edge,t))+rail;
            Vector3 Cable(float t) => Base(t)+dir*(.48f+.42f*(2*t-1)*(2*t-1))+up*(.91f+1.32f*(2*t-1)*(2*t-1));
            for (int end=0;end<2;end++)
            {
                var foot = Base(end);
                var head = Cable(end);
                var axis = (head-foot).Normalized();
                art.Tube(foot-axis*.58f,head+axis*.14f,.129f,.085f,Nightwood,8);
                art.Tube(foot+axis*.46f,foot+axis*.62f,.135f,.133f,Coral,8);
                art.Tube(head-axis*.14f,head+axis*.15f,.107f,.112f,Brass,8);
                art.Tube(head,Deck(end)+rail+up*.49f,.032f,.032f,Wood,5);
                if (sign==1-2*end) CliffGull(art,head+axis*.12f,sign);
                else
                {
                    var lamp = head+up*.31f;
                    art.Ellipsoid(lamp,P(.135f,.19f,.135f),Lamp,8,5);
                    art.Tube(lamp+up*.14f,lamp+up*.31f,.184f,.022f,Jade,7);
                }
            }
            const int spans = 18;
            for (int i=0;i<spans;i++)
            {
                float t=i/(float)spans;
                var a = Cable(t);
                var b = Cable((i+1f)/spans);
                art.Tube(a,b,.037f,.037f,Wood,6);
                if (i>0)
                {
                    art.Tube(Base(t)-up*.08f,a,.019f,.019f,Linen,4);
                    art.Tube(a.Lerp(b,-.063f),a.Lerp(b,.063f),.059f,.059f,Brass,6);
                }
                var tip = a.Lerp(b,.5f)+dir*.46f-up*.41f;
                var tint = i%3==1 ? Linen : (i/3)%2==0 ? Coral : Jade;
                art.Face(a.Lerp(b,.14f),a.Lerp(b,.86f),tip,Leaves(tint));
            }
        }
    }

    static void SkyOrchard(Sculptor art,int index,float top,ref SeedRandom rng)
    {
        Vector3 At(float x,float z) => P(x,top,z);
        if (index==15)
        {
            var mast = At(0,-2.08f);
            art.Tube(mast,mast+Vector3.Up*4.36f,.17f,.092f,Nightwood,9);
            var yard = mast+Vector3.Up*2.54f;
            art.Tube(yard-Vector3.Right*2.88f,yard+Vector3.Right*2.88f,.084f,.084f,Plank);
            for (int i=-8;i<=8;i++)
            {
                var foot = mast+Around(i*Mathf.Tau/17,.61f,3.22f);
                art.Tube(foot,foot+(foot-mast-Vector3.Up*3.22f)*.31f+Vector3.Up*.61f,.124f,.161f,i%2==0 ? Plank : Wood,6);
                if (i%4==0) CliffGull(art,foot+Vector3.Up*.75f,i<0 ? -1 : 1);
            }
            foreach (int side in new[]{-1,1})
            {
                var tip=yard+Vector3.Right*side*2.75f;
                art.Tube(tip,mast+Vector3.Up*4.18f,.021f,.021f,Bark,5);
                var anchor=At(side*2.8f,-1.98f);
                Lanterns(art,anchor+Vector3.Up*.62f,yard+Vector3.Right*side*.41f,9);
                Barrel(art,anchor,.73f);
                SupplyCrate(art,anchor+P(-side*.58f,0,.12f),.52f);
                CliffGull(art,tip+Vector3.Up*.08f,side);
                for (int i=1;i<=5;i++)
                {
                    var knot=yard+Vector3.Right*side*i*.44f;
                    art.Face(knot,knot+Vector3.Right*side*.39f,knot+P(.19f*side,-.54f,.14f),Leaves(i%2==0 ? Linen : Coral));
                }
            }
        }
        if (index==10)
        {
            foreach (int side in new[]{-1,1})
            {
                var tree = At(side*2.23f,-1.35f);
                TreeAt(art,tree,2.28f,rng.Next(),style:Tree.Blossom);
                TreeAt(art,At(side*2.71f,-.48f),1.64f,rng.Next(),style:Tree.Cypress);
                var lamp = tree+P(-side*.69f,.88f,.26f);
                art.Tube(tree+Vector3.Up*1.04f,lamp+Vector3.Up*.47f,.081f,.036f,Bark,6);
                art.Tube(lamp,lamp+Vector3.Up*.47f,.017f,.017f,Nightwood,5);
                art.Ellipsoid(lamp,P(.117f,.168f,.117f),Lamp,8,5);
                art.Tube(lamp-Vector3.Up*.15f,lamp-Vector3.Up*.22f,.085f,.044f,Coral,6);
                art.Lights.Add((lamp,.69f,false));
                for (int i=0;i<24;i++)
                {
                    var p=tree+P(-side*rng.Range(.12f,1.28f),.012f,rng.Range(-.36f,1.61f));
                    art.Ellipsoid(p,P(.061f,.014f,.046f),Blossom.Lerp(Linen,rng.Unit()),5,3);
                }
            }
        }
        if (index==11)
        {
            House(art,At(-.95f,-2.36f),.97f,.21f,false);
            TreeAt(art,At(-2.35f,-1.84f),2.64f,rng.Next(),style:Tree.Blossom);
            TeaKettle(art,At(KettleBase.X,KettleBase.Z));
            var mast = At(1.87f,-2.22f);
            art.Tube(mast,mast+Vector3.Up*2.18f,.055f,.036f,Bark,6);
            Lanterns(art,At(-.48f,-1.67f)+Vector3.Up*1.68f,mast+Vector3.Up*2.13f,8);
        }
        if (index==12)
        {
            var rail = At(1.45f,-2.25f)+Vector3.Up*1.97f;
            foreach (int side in new[]{-1,1})
            {
                var post = rail+Vector3.Right*(side*1.81f);
                art.Tube(post-Vector3.Up*1.98f,post+Vector3.Up*.16f,.089f,.051f,Wood,7);
                art.Tube(post,post+Vector3.Up*.085f,.076f,.076f,Brass,7);
                Barrel(art,post+P(-side*.34f,-1.97f,.42f),.33f);
            }
            art.Tube(rail-Vector3.Right*1.98f,rail+Vector3.Right*1.98f,.046f,.046f,Nightwood,6);
            for (int i=-1;i<=1;i++)
            {
                Vector3 Sail(float u,float v) => rail+P(i*1.19f+u+.53f*v,
                    -v*(1.35f-.57f*u+.21f*i),.38f*Mathf.Sin(Mathf.Pi*v)+v*(.33f+.11f*Mathf.Sin(9*u)));
                for (int j=0;j<10;j++)
                for (int k=0;k<8;k++)
                {
                    float u=j*.1f-.5f,v=k*.125f;
                    var tint = k==6 || j==0 ? i==0 ? Jade : Coral : k==7 ? Brass : Linen;
                    art.Quad(Sail(u,v),Sail(u+.1f,v),Sail(u+.1f,v+.125f),Sail(u,v+.125f),Leaves(tint),Vector3.Back);
                }
            }
        }
        if (index==13)
        {
            var nest = At(1.46f,-1.83f);
            for (int i=0;i<23;i++)
            {
                float a=i*Mathf.Tau/23;
                var p=nest+Around(a,.45f,rng.Range(.064f,.13f));
                art.Tube(p-Around(a+1.57f,.31f,.044f),p+Around(a+1.57f,.34f,.11f),
                    .074f,.041f,i%2==0 ? Brass : Ochre,5);
            }
            for (int i=0;i<3;i++)
                art.Ellipsoid(nest+Around(i*2.1f,.169f,.19f),P(.122f,.177f,.123f),new("b4f4ed"),8,5);
            CliffGull(art,nest+P(.77f,0,.36f),-1);
            CliffGull(art,At(-2.51f,-.61f),1);
            TreeAt(art,At(.35f,-2.59f),1.92f,rng.Next(),style:Tree.Cypress);
        }
        if (index!=14) return;
        var dial = At(-.65f,1.35f);
        art.Tube(dial,dial+Vector3.Up*.024f,1.06f,1.03f,Jade,48);
        art.Transform = new Transform3D(Basis.Identity,dial+Vector3.Up*(.024f-Plateau));
        CompassInlay(art,Isle.Orchard,Linen);
        art.Transform = Transform3D.Identity;
        for (int i=0;i<23;i++)
        {
            float angle = -.12f+i*.12f;
            var bed = Around(angle,rng.Range(2.79f,2.92f),top);
            if (i is <6 or >17) Shrub(art,bed,rng.Range(.18f,.31f),rng.Next());
            else
            {
                Grasses(art,bed,new("b9bc57"),rng.Next());
                Grasses(art,bed-Around(angle,.21f,0),new("efb75d"),rng.Next());
                if (i is 8 or 9 or 16)
                    Rock(art,bed+Around(angle,.23f,-.15f),P(.73f,.43f,.65f),rng.Next());
            }
            for (int j=0;j<4;j++)
            {
                var p=bed+Around(rng.Range(0,Mathf.Tau),rng.Range(.21f,.65f),.013f);
                if ((p with {Y=0}).Length()<2.9f)
                    art.Ellipsoid(p,P(.068f,.014f,.043f),Blossom.Lerp(Linen,rng.Unit()),5,3);
            }
        }
        foreach (int side in new[]{-1,1})
        {
            var post = side<0 ? At(-2,-1.96f) : At(2.63f,-.93f);
            var bar = post + P(-side*.39f,1.76f,0);
            art.Tube(post,post+Vector3.Up*1.97f,.092f,.066f,WineCloth,8);
            art.Tube(bar-Vector3.Right*.68f,bar+Vector3.Right*.68f,.072f,.072f,Nightwood,7);
            art.Ellipsoid(post+Vector3.Up*1.99f,P(.106f,.126f,.106f),Lamp,8,5);
            for (int j=0;j<4;j++)
            {
                var cord=bar+P(side*(.17f-.209f*j),0,.034f);
                var rim=cord-P(0,.96f-j*.133f,0);
                art.Tube(cord,rim,.014f,.014f,Linen,5);
                art.Tube(cord-Vector3.Up*.21f,rim,.047f,.071f,Brass,7);
                art.Tube(rim,rim-Vector3.Up*.061f,.089f,.083f,Jade,7);
                art.Face(rim,rim+P(.29f,-.29f,.085f),rim+P(.13f,-.36f,.042f),Leaves(j%2==0 ? Coral : Linen));
            }
        }
    }

    static readonly Vector3 KettleBase = new(.69f,0,-2.24f), Spout = new(.424f,.76f,.134f);
    public static Vector3 KettleSteam => KettleBase+Spout+Vector3.Up*Plateau;

    static void TeaKettle(Sculptor art,Vector3 at)
    {
        art.Tube(at,at+Vector3.Up*.31f,.31f,.26f,Stone,9);
        art.Tube(at+Vector3.Up*.27f,at+Vector3.Up*.36f,.25f,.22f,Lamp,9);
        var pot=at+Vector3.Up*.53f;
        art.Ellipsoid(pot,P(.31f,.224f,.31f),Jade);
        art.Tube(pot+Vector3.Up*.16f,pot+Vector3.Up*.23f,.23f,.14f,Brass);
        art.Ellipsoid(pot+Vector3.Up*.248f,P(.073f,.069f,.073f),Coral);
        Vector3 Handle(float a) => pot+P(.269f*Mathf.Cos(a),.086f+.32f*Mathf.Sin(a),-.052f);
        for (int i=0;i<10;i++)
            art.Tube(Handle(i*Mathf.Pi/10),Handle((i+1)*Mathf.Pi/10),.032f,.032f,Nightwood,6);
        var spout = at+Spout;
        art.Tube(pot+P(.16f,-.11f,.079f),spout,.143f,.063f,Jade,9);
        for (int i=0;i<5;i++)
        {
            var p=spout+P(.06f*Mathf.Sin(i*1.57f)+i*.026f,.097f+i*.114f,0);
            art.Ellipsoid(p,Vector3.One*(.048f+i*.011f),Leaves(Linen),7,4);
        }
        art.Lights.Add((at+Vector3.Up*.29f,.54f,false));
    }

    static void CliffGull(Sculptor art,Vector3 at,int side)
    {
        var head = at+P(side*.172f,.419f,.02f);
        art.Ellipsoid(at+Vector3.Up*.22f,P(.31f,.182f,.171f),Linen);
        art.Ellipsoid(head,P(.176f,.169f,.163f),Linen);
        art.Ellipsoid(head+P(side*.072f,.054f,.139f),Vector3.One*.032f,Nightwood,7,4);
        art.Tube(head+P(side*.124f,0,.029f),head+P(side*.356f,-.038f,.088f),.069f,.013f,Ochre,7);
        art.Ellipsoid(at+P(-side*.084f,.242f,.108f),P(.238f,.113f,.089f),new("92adc9"));
        art.Tube(at+P(-side*.19f,.237f,.124f),at+P(-side*.46f,.31f,.081f),.088f,.012f,Nightwood,6);
    }
}
