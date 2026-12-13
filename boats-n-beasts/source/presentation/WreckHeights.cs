using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void ReefSpur(Sculptor art,Vector3 peak,Vector3 side,uint seed)
    {
        var along = Vector3.Up.Cross(side);
        for (int i=-3;i<=4;i++)
        {
            var ledge = peak+side*(i*.67f)+along*(.61f*Mathf.Sin(i*3.8f));
            float height = peak.Y-.31f*i*i-.81f*Mathf.Sin(4*i);
            Rock(art,ledge with {Y=-.17f},P(2.46f,height+.17f,2.13f),(uint)(seed+i));
        }
    }

    static void Ratlines(Sculptor art,Crossing path,System.Numerics.Vector2 origin)
    {
        var along = NativeStage3D.Point(path.End-path.Start).Normalized();
        var side = along.Cross(Vector3.Up);
        var foot = NativeStage3D.Point(path.Start-origin,Plateau+path.Bottom*.01f)+along*(path.LadderStart*.01f);
        var head = foot+along*(Crossing.LadderSpan*.01f)+Vector3.Up*((path.Top-path.Bottom)*.01f);
        ReefSpur(art,head-side*3.71f+along*.74f-Vector3.Up*1.87f,side,247);
        foreach (int sign in new[]{-1,1})
        {
            var beam = side*sign;
            Vector3 Peg(float t) => foot+beam*t+along*.12f-Vector3.Up*.14f;
            var pin = head+beam*1.05f+along*.15f;
            art.Tube(Peg(.73f),Peg(3.59f),.123f,.091f,Nightwood,8);
            art.Tube(Peg(3.31f),Peg(3.57f),.123f,.119f,Brass,8);
            for (int i=0;i<4;i++)
                art.Tube(Peg(1.1f+.78f*i),pin+beam*(.074f*i),.037f,.024f,Wood,6);
            for (int i=1;i<path.Rungs;i++)
            {
                float t = (float)i/path.Rungs;
                art.Tube(Peg(1.1f).Lerp(pin,t),Peg(3.44f).Lerp(pin+beam*.222f,t),.017f,.017f,Linen,5);
            }
            art.Tube(head+beam*.77f,pin+beam*.52f,.108f,.092f,Nightwood,7);
            var lamp = pin+beam*.42f-Vector3.Up*.49f;
            art.Tube(pin+beam*.42f,lamp,.021f,.021f,Brass,5);
            art.Ellipsoid(lamp,P(.123f,.213f,.123f),Lamp,8,5);
            art.Tube(lamp+Vector3.Up*.17f,lamp+Vector3.Up*.29f,.186f,.061f,WineCloth,8);
            art.Lights.Add((lamp,.95f,false));
        }
        CliffGull(art,foot-side*3.35f,1);
    }

    static void GhostMast(Sculptor art,Crossing path,System.Numerics.Vector2 origin)
    {
        var along = NativeStage3D.Point(path.End-path.Start).Normalized();
        var side = along.Cross(Vector3.Up);
        var deck = NativeStage3D.Point(path.Start-origin,Plateau+path.Bottom*.01f);
        var mast = deck+along*(path.LadderStart*.01f+1.56f);
        var yard = mast+Vector3.Up*((path.Top-path.Bottom)*.01f-.21f);
        Vector3 Spar(float x) => yard+side*x+Vector3.Up*(.12f*x);
        var keel = mast-Vector3.Up*(mast.Y+.25f);
        art.Tube(keel,yard,.41f,.23f,Nightwood,10);
        Rock(art,keel,P(1.74f,1.26f,1.31f),208);
        Rock(art,keel+side*.86f,P(.88f,.78f,.83f),432);
        for (int i=0;i<3;i++)
        {
            var band = mast-Vector3.Up*(1.14f+i*.22f);
            art.Tube(band,band+Vector3.Up*.13f,.37f,.37f,i==1 ? Brass : Wood,10);
        }
        art.Tube(mast-Vector3.Up*1.42f,mast-along*1.62f-Vector3.Up*.25f,.21f,.14f,Wood,8);
        art.Tube(Spar(-4.4f),Spar(4.4f),.143f,.111f,Wood,9);
        foreach (int sign in new[]{-1,1})
        {
            var end = Spar(sign*4.18f);
            var bollard = deck+side*sign*.84f;
            art.Tube(bollard-Vector3.Up*.41f,bollard+Vector3.Up*.85f,.11f,.094f,Nightwood,8);
            art.Tube(bollard+Vector3.Up*.57f,end,.025f,.025f,Linen,6);
            art.Tube(bollard+Vector3.Up*.71f,bollard+Vector3.Up*.85f,.117f,.111f,Brass,7);
            art.Tube(Spar(sign*3.95f),end,.17f,.16f,Brass,8);
            var lamp = end-Vector3.Up*.73f;
            art.Tube(end,lamp,.021f,.021f,Nightwood,5);
            art.Ellipsoid(lamp,P(.15f,.26f,.15f),new("62fff633"),8,5);
            art.Tube(lamp+Vector3.Up*.21f,lamp+Vector3.Up*.36f,.21f,.054f,Brass,8);
            art.Lights.Add((lamp,1.27f,false));
        }
        Vector3 Cloth(int i,int j)
        {
            float u=i*.25f, v=j*.24f;
            float swell=Mathf.Sin(v*.54f)*(.57f+.12f*Mathf.Cos(4*u));
            return Spar(u*(1-.023f*v))-Vector3.Up*v+along*(.13f+swell);
        }
        for (int i=-15;i<15;i++)
        {
            int rows = i switch { -12 or 7 => 6, -11 or -10 or 8 => 13, -5 or 4 or 11 => 18, _ => 22 };
            for (int j=0;j<rows;j++)
            {
                var tint = j is 1 or 18 ? new Color("58e5da4d") : i%4==0 ? new Color("173378") : new Color("1d4297");
                var a=Cloth(i,j);
                var b=Cloth(i+1,j);
                if (j==rows-1 && i%3!=0)
                    art.Face(a,b,Cloth(i+1,j+1+i*i%5),tint);
                else art.Quad(a,b,Cloth(i+1,j+1),Cloth(i,j+1),tint);
            }
        }
    }

    static void GhostPennant(Sculptor art,float top)
    {
        var glow = new Color("62fff633");
        var basePoint = P(-3.96f,top-.14f,-1.2f);
        var head = basePoint+P(-.22f,2.22f,0);
        art.Tube(basePoint-Vector3.Up*.36f,head,.117f,.064f,Nightwood,8);
        art.Tube(head-Vector3.Up*.11f,head,.134f,.124f,Brass,8);
        var lamp = head+Vector3.Up*.19f;
        art.Ellipsoid(lamp,P(.16f,.25f,.16f),glow,8,6);
        art.Tube(lamp+Vector3.Up*.19f,lamp+Vector3.Up*.32f,.19f,.062f,Brass,8);
        art.Lights.Add((lamp,1.14f,false));
        Vector3 Rag(float t,int edge) => head+P(-2.36f*t+.39f*t*(1-edge*edge),
            -.63f+.12f*Mathf.Sin(7*t)+edge*(.32f+.14f*t),.16f*Mathf.Sin(5*t));
        for (int i=0;i<12;i++)
        {
            float a=i/12f,b=(i+1)/12f;
            foreach (int edge in new[]{-1,1})
            {
                art.Quad(Rag(a,edge),Rag(b,edge),Rag(b,0),Rag(a,0),i<2 ? Brass : new Color("16499c"),Vector3.Back);
                art.Tube(Rag(a,edge),Rag(b,edge),.025f,.025f,glow,5);
            }
        }
        for (int i=0;i<3;i++)
        {
            var point = Rag(.32f+i*.21f,0)+P(0,.08f,.065f);
            foreach (int edge in new[]{-1,1})
                art.Tube(point-Vector3.Right*.12f,point+P(.12f,.18f*edge,0),.042f,.042f,glow,5);
        }
    }

    static void SignalFlags(Sculptor art,Crossing path,System.Numerics.Vector2 origin)
    {
        var along = NativeStage3D.Point(path.End-path.Start).Normalized();
        var side = along.Cross(Vector3.Up);
        Vector3 At(float t) => NativeStage3D.Point(System.Numerics.Vector2.Lerp(path.Start,path.End,t)-origin,Plateau+path.Rise(t)*.01f);
        foreach (int sign in new[]{-1,1})
        {
            float t = sign<0 ? .36f : .63f;
            var foot = At(t)+side*sign*.96f;
            var head = foot+Vector3.Up*2.87f+side*sign*.46f;
            art.Tube(foot-Vector3.Up*.86f,head,.115f,.055f,Nightwood,7);
            art.Tube(head-Vector3.Up*.26f,head,.095f,.066f,Brass,7);
            var cleat = At(t+.18f)+side*sign*.91f+Vector3.Up*.46f;
            Vector3 Line(float u) => head.Lerp(cleat,u)-Vector3.Up*(.48f*Mathf.Sin(Mathf.Pi*u));
            for (int i=0;i<9;i++)
            {
                var a=Line(i/9f);
                var b=Line((i+1)/9f);
                art.Tube(a,b,.016f,.016f,Linen,5);
                if (i is 0 or 8) continue;
                var tip = a.Lerp(b,.5f)+side*sign*(.66f+.12f*Mathf.Sin(i)) - Vector3.Up*.29f;
                art.Face(a,b,tip,Leaves(i%2==0 ? Linen : Coral));
            }
            CliffGull(art,foot+Vector3.Up*.52f,sign);
        }
    }

    static void BrokenBow(Sculptor art,float top)
    {
        var glow = new Color("62fff633");
        Vector3 Hull(float i,float h) => Around(1.21f-i*.072f,5.74f-.19f*h,top+h+.01f*i*i);
        for (int i=0;i<=10;i++)
        {
            float tall = i<3 ? .23f+.12f*i : .92f+.28f*Mathf.Sin(i*1.75f);
            var rib = Hull(i,tall);
            art.Tube(Hull(i,-.42f),rib,.113f,.071f,Nightwood,7);
            art.Tube(Hull(i,tall-.11f),rib,.08f,.074f,Brass,7);
            if (i==10) break;
            for (int j=0;j<6;j++)
            {
                if (i<3 && j>i || i==6 && j>3) continue;
                float h = j*.18f-.32f;
                var color = j switch { 2 => Nightwood, 4 => WineCloth, 5 => Coral, _ => Plank };
                art.Quad(Hull(i,h),Hull(i+1,h),Hull(i+1,h+.17f),Hull(i,h+.17f),color);
            }
            if (i>1)
            {
                var left = Hull(i,.12f);
                var right = Hull(i+1,.12f);
                var plank = Around(1.21f-i*.072f,.34f,.23f);
                art.Quad(left,right,right+plank,left+plank,i%2==0 ? Wood : Plank,Vector3.Up);
                art.Tube(left+plank,Hull(i,tall-.12f),.06f,.048f,Wood,6);
                art.Tube(left+plank,right+plank,.043f,.043f,i%3==0 ? Brass : WineCloth,6);
            }
            if (i>=3 && i!=6)
                art.Tube(Hull(i,.76f),Hull(i+1,.76f),.05f,.05f,Brass,6);
            if (i is 3 or 5 or 8)
            {
                var face = Around(1.21f-(i+.5f)*.072f,1,0);
                var port = Hull(i+.5f,.23f);
                art.Tube(port,port+face*.07f,.187f,.183f,Brass,9);
                art.Tube(port+face*.07f,port+face*.08f,.127f,.127f,glow,9);
            }
        }
        var spar = Hull(10,.61f)+P(.95f,1.21f,-.96f);
        art.Tube(Hull(8,.56f),spar,.126f,.042f,Wood,7);
        art.Tube(Hull(10,-.27f),spar,.024f,.024f,Linen,5);
        CliffGull(art,spar,1);

        var root = P(-3.52f,top-.44f,4.87f);
        var peak = root+P(-.94f,4.23f,-2.64f);
        art.Tube(root,peak,.213f,.108f,Nightwood,9);
        Vector3 Sail(float u,float v) => root+P(-1.75f+3.38f*u+.15f*v,2.41f+1.45f*u-v*2.29f,
            -2.63f+2.19f*u+.46f*Mathf.Sin(v*Mathf.Pi)+.09f*Mathf.Sin(11*u));
        art.Tube(root.Lerp(peak,.67f),Sail(.33f,0),.13f,.09f,Wood,7);
        art.Tube(Sail(-.05f,0),Sail(1.05f,0),.098f,.085f,Wood,7);
        for (int side=0;side<=1;side++) art.Tube(peak,Sail(side,0),.025f,.025f,Linen,5);
        for (int i=0;i<20;i++)
        {
            float u=i*.05f,v=u+.05f;
            var color = Leaves(i is 0 or 19 ? Brass : WineCloth.Lerp(Coral,.66f+.21f*Mathf.Sin(13*u)));
            for (int j=0;j<3;j++)
            {
                float h = j*.15f;
                art.Quad(Sail(u,h),Sail(v,h),Sail(v,h+.15f),Sail(u,h+.15f),color,Vector3.Back);
            }
            float drop = .7f+.18f*Mathf.Sin(i*1.7f)-.13f*Mathf.Cos(6*u);
            art.Face(Sail(u,.45f),Sail(v,.45f),Sail(u+.075f,drop),color);
        }
        Vector3 Moon(int j,float r)
        {
            float a = -.32f+j*.27f;
            return Sail(.67f-.17f*r*Mathf.Cos(a),.24f+.145f*r*Mathf.Sin(a))+Vector3.Back*.062f;
        }
        float Inner(int j) => 1-.59f*Mathf.Sin(j*Mathf.Pi/18);
        for (int i=0;i<18;i++)
            art.Quad(Moon(i,1),Moon(i+1,1),Moon(i+1,Inner(i+1)),Moon(i,Inner(i)),Leaves(Linen),Vector3.Back);
        var star = Sail(.716f,.19f)+Vector3.Back*.09f;
        var span = Vector3.Right*.09f;
        art.Face(star-span,star+span,star+Vector3.Up*.19f,glow);
        art.Face(star-span,star+span,star-Vector3.Up*.19f,glow);
        art.Tube(peak-Vector3.Up*.24f,peak,.143f,.131f,Brass,7);
        art.Ellipsoid(peak+Vector3.Up*.13f,P(.15f,.24f,.15f),glow,8,5);
        art.Face(peak,peak-P(0,.63f,0),peak+P(-1.94f,-.27f,.17f),Leaves(WineCloth));
    }

    static void WreckHeights(Sculptor art,int index,float top,ref SeedRandom rng)
    {
        float radius = index==12 ? 3.82f : index==13 ? 3.54f : 3.28f;
        var across = index is 10 or 12 ? Vector3.Right : Vector3.Back;
        var along = across.Cross(Vector3.Up);
        for (int i=-12;i<=12;i++)
        {
            float width = radius/12.6f;
            float z = width*i;
            float length = Mathf.Sqrt(radius*radius-z*z);
            var mid = P(0,top+.033f,0)+along*z;
            var a = mid-across*(length-rng.Range(0,.42f));
            var b = mid+across*(length-rng.Range(0,.42f));
            var seam = a.Lerp(b,rng.Range(.25f,.75f));
            var edge = along*(width*.48f);
            var tint = Wood.Lerp(Plank,rng.Range(.18f,.92f));
            art.Quad(a-edge,a+edge,seam+edge,seam-edge,tint,Vector3.Up);
            seam+=across*.016f;
            art.Quad(seam-edge,seam+edge,b+edge,b-edge,tint.Darkened(.11f),Vector3.Up);
            if (i%2==0)
                art.Tube(seam+across*.072f,seam+across*.072f+Vector3.Up*.013f,.027f,.023f,Nightwood,5);
        }
        float first = index switch { 10 => -2.91f, 11 => -2.78f, 12 => -.41f, 14 => -2.65f, _ => -.98f };
        int ribs = index switch { 10 => 5, 11 => 10, 12 => 5, 13 => 8, _ => 9 };
        Vector3 Hull(float i,float y) => Around(first+.239f*i,radius-.27f+y*.18f,top+y);
        for (int i=0;i<=ribs;i++)
        {
            float tall = rng.Range(.72f,1.19f);
            var tip = Hull(i,tall);
            art.Tube(Hull(i,-.09f),tip,.11f,.079f,Nightwood,7);
            art.Tube(Hull(i,tall-.11f),tip,.086f,.081f,Brass,7);
            if (i==ribs) break;
            for (int j=0;j<3;j++)
            {
                float y=j*.19f;
                float end=i==ribs-1 && j>0 ? i+.26f*j : i+1;
                art.Quad(Hull(i,y),Hull(end,y),Hull(end,y+.18f),Hull(i,y+.18f),j==2 ? WineCloth : Plank);
            }
            if (i<ribs-2) art.Tube(Hull(i,.59f),Hull(i+1,.59f),.049f,.049f,Brass,6);
        }
        if (index==14)
        {
            ReefSpur(art,P(2.47f,top-1.43f,3.18f),P(.96f,0,-.28f),941);
            var basePoint = P(0,top,-2.83f);
            var tip = basePoint+P(.86f,2.57f,-3.38f);
            art.Tube(basePoint-Vector3.Up*.36f,tip,.21f,.074f,Nightwood,9);
            for (int i=0;i<6;i++)
                art.Tube(basePoint.Lerp(tip,.56f+.066f*i),basePoint.Lerp(tip,.58f+.066f*i),.148f,.143f,i%2==0 ? Linen : Brass,8);
            foreach (int side in new[]{-1,1})
            {
                var post = Hull(side<0 ? 1 : 8,.61f);
                art.Tube(post,tip,.022f,.022f,Linen,5);
                art.Ellipsoid(post+Vector3.Up*.68f,P(.13f,.26f,.13f),new("62fff633"),8,5);
                art.Lights.Add((post+Vector3.Up*.71f,1.12f,false));
                for (int j=0;j<6;j++)
                {
                    var coral = Around(side<0 ? -3.4f+.18f*j : .7f+.18f*j,3.27f,top);
                    Rock(art,coral-Vector3.Up*.1f,P(.6f,.36f,.51f),rng.Next());
                    DriftCoral(art,coral+Vector3.Up*.1f,ref rng);
                }
            }
            CliffGull(art,tip,1);
        }
        if (index==10)
        {
            var foot = P(1.74f,top,-1.15f);
            var hub = foot+P(0,1.27f,.22f);
            art.Tube(foot,foot+Vector3.Up*1.45f,.33f,.19f,Nightwood,8);
            art.Tube(foot,foot+Vector3.Up*.18f,.49f,.44f,Brass,8);
            art.Tube(hub-Vector3.Back*.26f,hub+Vector3.Back*.15f,.23f,.18f,Brass,10);
            art.Ellipsoid(hub+Vector3.Back*.17f,P(.108f,.108f,.048f),Lamp,8,5);
            for (int i=0;i<32;i++)
            {
                float a=i*Mathf.Tau/32;
                Vector3 Rim(float angle,float r) => hub+P(Mathf.Cos(angle)*r,Mathf.Sin(angle)*r,0);
                art.Tube(Rim(a,.78f),Rim(a+Mathf.Tau/32,.78f),.087f,.087f,i%4==0 ? Brass : Nightwood,7);
                if (i%4!=0) continue;
                art.Tube(hub,Rim(a,1.06f),.063f,.052f,Plank,7);
                art.Ellipsoid(Rim(a,1.09f),Vector3.One*.085f,i==8 ? Lamp : Brass,7,4);
            }
            art.Lights.Add((hub+Vector3.Back*.43f,1.19f,false));
        }
        if (index==11)
        {
            GhostPennant(art,top);
            var foot = P(-1.06f,top,-1.84f);
            var peak = foot+P(-.62f,3.04f,-.24f);
            var perch = foot.Lerp(peak,.53f);
            art.Tube(foot,peak,.27f,.109f,Wood,10);
            art.Tube(perch-Vector3.Up*.41f,perch,.36f,.91f,Nightwood,12);
            art.Tube(perch,perch+Vector3.Up*.084f,.93f,.93f,Brass,12);
            for (int i=0;i<12;i++)
            {
                var p = perch+Around(i*Mathf.Tau/12,.86f,.47f);
                art.Tube(p-Vector3.Up*.47f,p,.054f,.043f,Plank,6);
                art.Tube(p,perch+Around((i+1)*Mathf.Tau/12,.86f,.47f),.052f,.052f,WineCloth,6);
            }
            foreach (int side in new[]{-1,1})
            {
                var peg = foot+P(side*1.84f,.14f,.42f);
                art.Tube(peg-Vector3.Up*.18f,peg+Vector3.Up*.21f,.123f,.094f,Nightwood,6);
                art.Tube(peg,perch+Vector3.Right*(side*.64f),.027f,.027f,Linen,5);
            }
            Vector3 Pennant(float t,float drop) => peak+P(2.95f*t,-.11f-.31f*t-drop+.16f*Mathf.Sin(8*t),.28f*Mathf.Sin(7*t));
            for (int i=0;i<16;i++)
            {
                float u=i/16f, v=(i+1)/16f;
                art.Quad(Pennant(u,0),Pennant(v,0),Pennant(v,.62f-.35f*v),Pennant(u,.62f-.35f*u),
                    Leaves(i is 1 or 2 ? Brass : Coral),Vector3.Back);
            }
            CliffGull(art,perch+P(.63f,.51f,.55f),1);
        }
        if (index==12)
        {
            Vector3 Stern(float x,float y) => P(.98f+x,top+y+.095f*x,-1.65f-.18f*x*x);
            for (int i=-3;i<=3;i++)
            {
                float x=i*.57f;
                var left=Stern(x-.283f,0);
                var right=Stern(x+.283f,0);
                for (int j=0;j<9;j++)
                {
                    var h=Vector3.Up*(j*.22f);
                    var color=j is 2 or 7 ? Brass : j is 3 or 4 or 5 ? i==-2 ? Nightwood : Lamp : j==8 ? WineCloth : Wood;
                    art.Quad(left+h,right+h,right+h+Vector3.Up*.209f,left+h+Vector3.Up*.209f,color,Vector3.Back);
                }
                art.Tube(left,left+Vector3.Up*2.06f,.081f,.064f,Nightwood,7);
                art.Tube(Stern(x,.65f),Stern(x,1.33f),.022f,.022f,Brass,5);
                var eave=Stern(x-.29f,2.02f);
                var end=Stern(x+.29f,2.02f);
                art.Quad(eave,end,end+P(0,.29f,-.85f),eave+P(0,.29f,-.85f),WineCloth,Vector3.Up);
                art.Tube(eave,end,.087f,.087f,Brass,7);
            }
            art.Lights.Add((Stern(.54f,.91f)+Vector3.Back*.33f,1.6f,false));
        }
        if (index==13)
        {
            var map = Itinerary.Terrain[(int)Isle.Wreck];
            Vector3 Rope(float t)
            {
                var site = System.Numerics.Vector2.Lerp(map.RunnerStart,map.RunnerEnd,t);
                return NativeStage3D.Point(site-map.Areas[13].Center,Plateau+1.37f+map.LineHeight(t)*.01f);
            }
            var alongLine = (Rope(1)-Rope(0)).Cross(Vector3.Up).Normalized();
            foreach (float t in new[]{0f,.1f,.89f,1f})
            {
                var tip = Rope(t);
                art.Tube(tip-alongLine*.94f,tip+alongLine*.94f,.074f,.074f,Nightwood,7);
                foreach (var side in new[]{-1,1})
                {
                    var peg = tip+alongLine*side*.79f;
                    art.Tube(peg-Vector3.Up*2.32f,peg,.076f,.065f,Wood,7);
                    art.Tube(peg,peg+Vector3.Up*.19f,.094f,.065f,Brass,7);
                    art.Ellipsoid(peg+Vector3.Up*.28f,P(.097f,.153f,.097f),Lamp,7,5);
                }
            }
            art.Tube(Rope(0),Rope(.1f),.032f,.032f,Linen,6);
            art.Tube(Rope(.1f),Rope(.89f),.032f,.032f,Linen,6);
            art.Tube(Rope(.89f),Rope(1),.032f,.032f,Linen,6);
            var dial = P(0,top+.045f,0);
            for (int i=0;i<16;i++)
            {
                float a=i*Mathf.Tau/16;
                var point=dial+Around(a,i%4==0 ? 1.72f : i%2==0 ? 1.21f : .81f,0);
                art.Face(dial,point,dial+Around(a-.19f,.54f,0),Linen);
                art.Face(dial,dial+Around(a+.19f,.54f,0),point,Coral);
            }
            var foot=P(2.45f,top,-.45f);
            var breast=foot+P(.21f,1.07f,.18f);
            var head=breast+P(.39f,.82f,.18f);
            art.Tube(foot,breast,.54f,.35f,WineCloth,8);
            art.Ellipsoid(breast,P(.47f,.65f,.46f),Brass);
            art.Tube(breast,head,.31f,.19f,Brass,8);
            art.Ellipsoid(head,P(.29f,.25f,.26f),Pale);
            art.Tube(head,head+P(.49f,-.085f,.25f),.148f,.014f,Ochre,6);
            art.Ellipsoid(head+P(.03f,.037f,.25f),Vector3.One*.058f,Nightwood,7,4);
            for (int i=0;i<7;i++)
            {
                var end=breast+P(-.33f-i*.21f,1.87f-i*.184f,-.18f-i*.048f);
                art.Tube(breast,end,.19f,.013f,i%2==0 ? Brass : Pale,7);
            }
        }
    }
}
