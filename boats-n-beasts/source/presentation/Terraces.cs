using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static Node3D BuildTerrace(Place place)
    {
        var island = (Isle)(place.Style / Itinerary.TerraceStride);
        int index = (int)(place.Style % Itinerary.TerraceStride);
        var map = Itinerary.Terrain[(int)island];
        var area = map.Areas[index];
        var seed = Itinerary.TerraceSeed(place.Style);
        var rng = new SeedRandom(71491 + seed * 3149);
        var art = new Sculptor(DefaultLandmarkSizes);
        float top = area.Height * .01f + Plateau, radius = area.Radius * .01f;
        Color grass = island switch
        {
            Isle.Orchard => new("9bbc54"), Isle.Village => new("60ad87"),
            Isle.Wreck => new("ab775a"), _ => new("51647b")
        };
        Color path = island == Isle.Crown ? new("99838c") : new("ecbd7e");
        IEnumerable<Crossing> nearby = map.Trails.Where(c => V2.Distance(c.Start,area.Center)<area.Radius || V2.Distance(c.End,area.Center)<area.Radius);
        float clearance = nearby.Any(c=>c.Arched) ? 1.72f : 1.25f;
        var exits = nearby.Select(c => V2.Distance(c.Start,area.Center)<area.Radius ? c.Start : c.End)
            .Select(p => NativeStage3D.Point(p-area.Center)).ToArray();
        float Trail(Vector3 p) => exits.Min(d => p.DistanceTo(d * Mathf.Clamp(p.Dot(d)/d.LengthSquared(),0,1.4f)));
        Color Turf(Vector3 p)
        {
            float stripe = .16f * Mathf.Sin(3*p.X+4*p.Z) + .11f * Mathf.Cos(7*p.X-p.Z);
            float d = Trail(p);
            if (index == 0 && p.Z>0) d = Math.Min(d,Math.Abs(p.X));
            return grass.Lerp(Jade,.53f*Mathf.SmoothStep(radius*.47f,radius,p.Length()+stripe))
                .Lerp(path,.91f*(1-Mathf.SmoothStep(.27f,1.16f,d+stripe))).Lightened(.32f*stripe);
        }
        const int sides = 80;
        float Radius(float a) => place.Shape!.Point(a).Length()*.01f;
        Headland(art,radius,seed,place.Shape,true);
        for (int i=0;i<sides;i++)
        {
            float a = Mathf.Tau*i/sides, b = Mathf.Tau*(i+1)/sides;
            var u = Vector3.Zero; var v = Vector3.Zero;
            for (int j=1;j<=14;j++)
            {
                var w = Around(a,Radius(a)*j/14,0);
                var z = Around(b,Radius(b)*j/14,0);
                var h = Vector3.Up * top;
                art.Triangle(u+h,v+h,w+h,Turf(u),Turf(v),Turf(w),Vector3.Up,Vector3.Up,Vector3.Up);
                art.Triangle(w+h,v+h,z+h,Turf(w),Turf(v),Turf(z),Vector3.Up,Vector3.Up,Vector3.Up);
                u=w; v=z;
            }
            Bluff(art,u,v,top,index==0 ? Sand : Stone,i);
            if (island==Isle.Orchard && top>5 && i%5==0 && Trail(u)>1.12f)
            {
                var shelf = u*.985f + Vector3.Up*(top*(.48f+.17f*Mathf.Cos(i*.24f+index)));
                uint key = seed*101+(uint)i;
                Rock(art,shelf,P(.86f,.48f,.79f),key,true);
                var vine = shelf+u.Normalized()*.48f+Vector3.Up*.36f;
                for (int j=0;j<4+i%3;j++)
                {
                    var leaf = vine+P(.11f*Mathf.Cos(j*2+i),-.19f*j,.06f*Mathf.Sin(j+i));
                    art.Ellipsoid(leaf,P(.21f-.018f*j,.23f,.188f),Jade.Lerp(Fern,.22f+.13f*j),6,4);
                }
            }
            if (island==Isle.Village && index>=6 && u.Z<-.42f || island==Isle.Wreck && index>=10) continue;
            if (island==Isle.Orchard && index>=10 && (u.Z<-.42f || index==14)) continue;
            if (index==2 && u.Z>0 && Mathf.Abs(u.X)<1.35f || Trail(u)<clearance || index==0 && u.Z>0 && Mathf.Abs(u.X)<1.6f) continue;
            var p = u*.944f + Vector3.Up*top;
            float exposure = Mathf.Sin(4*a+index*1.9f)+.58f*Mathf.Cos(7*a-index*.6f);
            if (i%4==0)
            {
                var stone = new SeedRandom(rng.Next());
                if (exposure>.26f)
                {
                    var outward = u.Normalized();
                    float scale = stone.Range(.55f,1.24f)+.25f*exposure;
                    float height = stone.Range(.86f,1.57f);
                    Rock(art,p+outward*.26f-Vector3.Up*.87f,P(1.22f*scale,height,scale),stone.Next());
                    var companion = p+outward.Cross(Vector3.Up)*(.42f*scale);
                    Rock(art,companion-Vector3.Up*.31f,P(.72f,.55f,.68f),stone.Next());
                    Grasses(art,companion-outward*.31f,grass,stone.Next());
                }
            }
            if (i%6==0 && u.Z<-.42f && Trail(u)>2.06f)
            {
                if (island==Isle.Crown) TideCrystal(art,p,1.74f);
                else if (island==Isle.Wreck) DriftCoral(art,p,ref rng);
                else TreeAt(art,p,rng.Range(1.28f,2.14f),rng.Next(),style:i%12==0 ? Tree.Cypress : island==Isle.Orchard ? Tree.Blossom : Tree.Citrus);
            }
            else if (i%3!=0)
            {
                float size = rng.Range(.17f,.47f);
                uint key = rng.Next();
                if (island==Isle.Orchard && index==0 && p.Z>3 && p.X>0)
                {
                    p.Z -= .46f;
                    size *= .65f;
                }
                if (exposure<-.39f) Shrub(art,p,size,key);
                else if (exposure<1.08f)
                {
                    Grasses(art,p,grass,key);
                    Grasses(art,p-u.Normalized()*size,grass,key+1);
                }
            }
        }
        bool fork = nearby.Count() >= 3;
        foreach (var crossing in nearby)
        {
            var end = V2.Distance(crossing.Start,area.Center)<area.Radius ? crossing.Start : crossing.End;
            bool climb = map.BeaconTrail(crossing);
            if (crossing.From == index)
            {
                if (island==Isle.Wreck && index==12) SignalFlags(art,crossing,area.Center);
                if (island==Isle.Wreck && index==8) GhostMast(art,crossing,area.Center);
                if (island==Isle.Wreck && index==10) Ratlines(art,crossing,area.Center);
                if (crossing==map.BellSpan) BellPipes(art,crossing,area.Center);
                if (crossing.Suspended) Suspension(art,crossing,area.Center);
                if (crossing.Lift) LiftCable(art,crossing,area.Center);
                else if (crossing.Ridge) Ridge(art,crossing,area.Center,grass,path,climb,island,ref rng);
                else Trestle(art,crossing,area.Center,climb,ref rng);
            }
            var d = NativeStage3D.Point(end-area.Center);
            if (fork && climb && crossing.From==index) CompassStone(art,Vector3.Up*(top+.018f),d.Normalized());
            int count = Mathf.CeilToInt(d.Length()/.47f);
            var step = d/count;
            for (int j=2;j<count;j++)
            {
                var p = step*j + Vector3.Up*(top+.025f);
                Paving(art,p,step,grass,climb,rng.Next());
            }
        }
        foreach (var (owner,hill) in map.Slopes)
            if (owner==index) Hillside(art,map,hill,area.Center,seed,island);
        if (island==Isle.Village && index>=6)
        {
            Vector3? lastPost = null;
            for (int i=index==6 ? -1 : -3;i<=3;i++)
            {
                float angle = Mathf.Pi*.5f+i*.45f;
                var outward = Around(angle,1,0);
                var ledge = outward*(Radius(angle)+.29f);
                var site = area.Center+new V2(ledge.X,ledge.Z)*100;
                if (map.Trails.Any(c=>V2.Distance(site,c.Nearest(site))<c.WidthAt(c.Progress(site))+108)) continue;
                ledge.Y = top-2.5f-.67f*(i&1);
                Rock(art,ledge-Vector3.Up*.52f,P(2.04f,1.01f,1.98f),rng.Next());
                House(art,ledge,.84f,-i*.39f,(i&1)==0);
                if (index is 10 or 14 or 15)
                {
                    var post = ledge+outward*1.12f;
                    var tip = post+Vector3.Up*.94f;
                    art.Tube(post-Vector3.Up*.34f,tip,.052f,.038f,Nightwood,6);
                    if (lastPost is { } from && from.DistanceTo(tip)<3.45f) DryingSilk(art,from,tip);
                    lastPost = tip;
                }
            }
        }
        if (index==0) LandingPier(art,island);
        District(art,island,index,top,ref rng);
        return art.Finish("Terrace");
    }

    static void Hillside(Sculptor art, Headlands map, Terrace hill, V2 origin, uint seed, Isle island)
    {
        var center = NativeStage3D.Point(hill.Center-origin);
        var rng = new SeedRandom(81109+seed*537);
        const int sides = 40;
        var shade = new Color(island switch { Isle.Wreck=>"563c49", Isle.Crown=>"322f62", _=>"15595b" });
        var lime = new Color(island switch { Isle.Wreck=>"d38450", Isle.Crown=>"5ca7bb", _=>"a0bf53" });
        var last = new Vector3[sides];
        for (int j=0;j<7;j++)
        {
            var row = new Vector3[sides];
            for (int i=0;i<sides;i++)
            {
                float a = Mathf.Tau*i/sides;
                float fold = .067f*Mathf.Sin(5*a+seed)+.04f*Mathf.Sin(9*a+j*.65f);
                float r = j switch { 0=>1,1=>.91f,2=>.72f,3=>.62f,4=>.42f,5=>.24f,_=>0 };
                float h = j switch { 0=>-.02f,1=>.22f,2=>.34f,3=>.61f,4=>.74f,5=>.91f,_=>.93f };
                if (j is >0 and <6) { r+=.62f*fold; h+=fold; }
                row[i]=center+Around(a,r*hill.Radius*.01f,h*hill.Height*.01f);
            }
            if (j>0) for (int i=0;i<sides;i++)
            {
                int k = (i+1)%sides;
                bool cliff = j is 1 or 3;
                var color = cliff ? Stone.Lerp(Jade,rng.Range(.08f,.32f)) : shade.Lerp(lime,.29f+.085f*Mathf.Sin(i*.68f+seed));
                var cap = cliff ? Stone.Lightened(.13f) : color.Lerp(lime,.48f);
                var n = (last[i]-center) with {Y=cliff ? .32f : 6};
                n=n.Normalized();
                art.Triangle(last[i],last[k],row[i],color,color,cap,n,n,n);
                art.Triangle(last[k],row[k],row[i],color,cap,cap,n,n,n);
                if (cliff || i%2==1 || j>=5 && i%4==0 || hill.Height<200 && (i+j)%4==0) continue;
                var p=last[i].Lerp(row[i],rng.Range(.2f,.75f));
                var point=origin+new V2(p.X,p.Z)*100;
                if (map.Areas.Any(t=>V2.Distance(point,t.Center)<t.Radius+31) ||
                    map.Trails.Any(t=>V2.Distance(point,t.Nearest(point))<t.WidthAt(t.Progress(point))+63)) continue;
                if (island==Isle.Crown)
                {
                    float height = rng.Range(.55f,1.4f);
                    art.Tube(p-Vector3.Up*1.82f,p+Vector3.Up*height,.73f,.51f,Stone,6);
                    if (i%4==0) TideCrystal(art,p+Vector3.Up*height,rng.Range(1.05f,2.21f));
                    continue;
                }
                if (island==Isle.Wreck)
                {
                    if (i%6==0) DriftCoral(art,p,ref rng);
                    else Rock(art,p-Vector3.Up*.29f,P(.93f,.79f,1.04f),rng.Next());
                    continue;
                }
                if (j>=5 && rng.Unit()<.57f)
                {
                    Shrub(art,p,.61f,rng.Next());
                    continue;
                }
                if (rng.Unit()<.19f) Rock(art,p-Vector3.Up*.32f,P(1.15f,1.12f,1.24f),rng.Next(),true);
                else TreeAt(art,p-Vector3.Up*.13f,rng.Range(1.12f,j>=5 ? 1.61f : 2.42f),rng.Next(),
                    style:rng.Unit()<.27f ? Tree.Blossom : i%4==0 ? Tree.Bay : Tree.Cypress);
            }
            last=row;
        }
    }

    static void Bluff(Sculptor art, Vector3 u, Vector3 v, float top, Color stone, int i)
    {
        var baseColor = stone.Lerp(Nightwood,.3f+.11f*Mathf.Sin(i*1.7f));
        float Fold(Vector3 p) => .073f*Mathf.Sin(.74f*p.X+.36f*p.Z+top)+.038f*Mathf.Cos(1.39f*p.Z-.83f*p.X);
        float left = Fold(u), right = Fold(v);
        var a = u*1.06f-Vector3.Up*.18f;
        var b = v*1.06f-Vector3.Up*.18f;
        void Layer(float r,float h,float slope,Color color)
        {
            Vector3 Edge(Vector3 p,float fold) => p*(r+fold*slope)+Vector3.Up*((h+fold*Mathf.Sin(h*Mathf.Pi))*top);
            var c = Edge(u,left);
            var d = Edge(v,right);
            var normal = (b-a).Cross(c-a).Normalized();
            if (normal.Dot(u+v)<0) normal = -normal;
            art.Quad(a,c,d,b,color,normal);
            a=c;
            b=d;
        }
        Layer(1.03f,.21f,.38f,baseColor.Darkened(.29f));
        Layer(.97f,.28f,.24f,stone);
        Layer(.946f,.54f,-.35f,baseColor);
        Layer(1.014f,.59f,-.22f,baseColor.Darkened(.27f));
        Layer(.985f,.64f,-.26f,stone.Lerp(Jade,.19f));
        Layer(.97f,.83f,.27f,baseColor);
        Layer(1,.87f,.17f,baseColor.Darkened(.27f));
        Layer(1,1,0,stone.Lightened(.12f));
    }

    static void CompassStone(Sculptor art,Vector3 center,Vector3 north)
    {
        var east = north.Cross(Vector3.Up);
        Vector3 Point(float a) => north*Mathf.Cos(a)+east*Mathf.Sin(a);
        for (int i=0;i<32;i++)
        {
            float a = i*Mathf.Tau/32;
            var u = Point(a);
            var v = Point(a+Mathf.Tau/32);
            art.Triangle(center,center+u*.54f,center+v*.54f,Jade,Stone,Stone,Vector3.Up,Vector3.Up,Vector3.Up);
            art.Quad(center+u*.54f,center+v*.54f,center+v*.61f,center+u*.61f,i%4==0 ? Pale : Brass,Vector3.Up);
            if (i%4!=0) continue;
            var basePoint = center+Vector3.Up*.014f;
            var tip = basePoint+u*(i==0 ? .7f : i%8==0 ? .48f : .32f);
            var wing = u.Cross(Vector3.Up)*(i%8==0 ? .103f : .066f);
            art.Face(basePoint,basePoint+wing,tip,i==0 ? Lamp : Pale);
            art.Face(basePoint,basePoint-wing,tip,i==0 ? Brass : Ochre);
        }
        art.Ellipsoid(center+Vector3.Up*.014f,P(.154f,.054f,.154f),Brass,10,5);
        art.Ellipsoid(center+Vector3.Up*.046f,P(.076f,.026f,.076f),Nightwood,8,4);
    }

    static void Grasses(Sculptor art,Vector3 at,Color grass,uint seed)
    {
        var rng = new SeedRandom(seed);
        var root = Leaves(grass.Lerp(Jade,.39f));
        float size = rng.Range(.16f,.34f);
        for (int j=0;j<11;j++)
        {
            float angle = j*2.4f;
            var blade = Around(angle,size,0);
            var basePoint = at+blade*rng.Range(.06f,.58f)-Vector3.Up*.035f;
            var edge = blade.Cross(Vector3.Up)*.117f;
            var tip = basePoint+blade*.46f+Vector3.Up*(size*rng.Range(.44f,1.32f));
            var tint = Leaves(grass.Lerp(Pale,rng.Range(.04f,.5f)));
            var n = (Vector3.Up+blade).Normalized();
            art.Triangle(basePoint-edge,basePoint+edge,tip,root,root,tint,n,n,n);
        }
    }

    static void Paving(Sculptor art,Vector3 at,Vector3 stride,Color grass,bool climb,uint seed)
    {
        var rng = new SeedRandom(seed);
        var side = stride.Cross(Vector3.Up).Normalized();
        if (!climb)
        {
            art.Boulder(at+side*rng.Range(-.21f,.21f)-Vector3.Up*.019f,P(.44f,.098f,.26f),Pale,seed);
            return;
        }
        float width = rng.Range(.36f,.65f);
        var middle = at+side*rng.Range(-.17f,.17f);
        float split = rng.Range(.34f,.66f);
        var n = side.Cross(stride).Normalized();
        if (seed%5<2)
        {
            Slab(middle-side*(width*(1-split)),width*split-.014f);
            Slab(middle+side*(width*split),width*(1-split)-.014f);
        }
        else Slab(middle,width);
        void Slab(Vector3 center,float span)
        {
            var color = Pale.Lerp(Stone,rng.Range(.08f,.39f));
            var border = color.Lerp(grass,.24f).Darkened(.3f);
            float tilt = rng.Range(-.07f,.07f);
            ReadOnlySpan<Vector2> rim = [new(-.77f,-.44f),new(.39f,-.42f),new(.96f,-.25f),new(1,.14f),
                new(.69f,.39f),new(-.24f,.45f),new(-.94f,.32f),new(-1,-.14f)];
            var last = center-side*span-stride*(.14f+tilt);
            foreach (var corner in rim)
            {
                var p = center+side*(corner.X*span)+stride*(corner.Y+corner.X*tilt);
                var bevel = Vector3.Up*.087f;
                art.Triangle(center,last,p,color.Lightened(.16f),color,color,n,n,n);
                art.Quad(last,p,center.Lerp(p,1.06f)-bevel,center.Lerp(last,1.06f)-bevel,border,Vector3.Up);
                last=p;
            }
        }
    }

    static void Ridge(Sculptor art,Crossing trail,V2 origin,Color grass,Color path,bool climb,Isle island,ref SeedRandom rng)
    {
        var along = NativeStage3D.Point(trail.End-trail.Start);
        var side = along.Normalized().Cross(Vector3.Up);
        int count = Mathf.CeilToInt(along.Length()/.28f);
        Vector3 Center(float t) => NativeStage3D.Point(trail.Start-origin,Plateau+.027f+trail.Rise(t)*.01f)+along*t;
        Vector3 Bend(float t)
        {
            if (island!=Isle.Orchard || trail.Shoulder==0) return Vector3.Zero;
            float bend = Mathf.Sin(Mathf.Tau*t+.83f*trail.From);
            return side*((trail.WidthAt(t)-trail.Width)*.0038f*bend);
        }
        for (int i=0;i<count;i++)
        {
            float t = (float)i/count, next = (float)(i+1)/count;
            var start = Center(t); var end = Center(next);
            var p = start+Bend(t); var q = end+Bend(next);
            var c = path.Lerp(Sand,rng.Range(.05f,.25f));
            if (i%2==1) Paving(art,p+Vector3.Up*.038f,end-Center((float)(i-1)/count),grass,climb,rng.Next());
            foreach (int sign in new[]{-1,1})
            {
                var dir = side*sign;
                Vector3 Verge(int j) => dir*(trail.WidthAt((float)j/count)*.01f+.58f+.17f*Mathf.Sin(.72f*j+sign)+.19f*Mathf.Cos(.31f*j));
                var u=start+Verge(i); var v=end+Verge(i+1);
                var a = trail.Shoulder>0 ? p.MoveToward(u,1.24f) : u;
                var b = trail.Shoulder>0 ? q.MoveToward(v,1.24f) : v;
                art.Triangle(p,q,a,c,c,grass,Vector3.Up,Vector3.Up,Vector3.Up);
                art.Triangle(q,b,a,c,grass,grass,Vector3.Up,Vector3.Up,Vector3.Up);
                if (trail.Shoulder>0)
                {
                    var shade = grass.Lerp(Jade,.48f);
                    art.Triangle(a,b,u,grass,grass,shade,Vector3.Up,Vector3.Up,Vector3.Up);
                    art.Triangle(b,v,u,grass,shade,shade,Vector3.Up,Vector3.Up,Vector3.Up);
                    if (i%3==0 && a.DistanceTo(u)>1) HillsidePlants(art,a,u,q-p,grass,island,SeedRandom.Hash(rng.State,i,sign));
                }
                art.Quad(u,v,v with { Y=0 },u with { Y=0 },Stone,dir);
                if (i%2==0)
                {
                    var key = rng.Next();
                    Rock(art,u with { Y=-.06f },P(1.42f,u.Y*.97f+.16f,1.36f),key);
                    if (key%5<3) Shrub(art,u+Vector3.Up*.03f,.18f+.041f*(key%7),key);
                    Grasses(art,u.Lerp(p,.21f),grass,rng.Next());
                }
                if (i==1 && climb)
                {
                    var foot = p+dir*.97f;
                    art.Tube(foot,foot+Vector3.Up*.85f,.059f,.044f,Wood,6);
                    art.Ellipsoid(foot+Vector3.Up*.76f,P(.138f,.21f,.138f),Lamp);
                    art.Tube(foot+Vector3.Up*.96f,foot+Vector3.Up*1.12f,.193f,.01f,Jade,7);
                    art.Lights.Add((foot+Vector3.Up*.76f,1.24f,false));
                }
            }
        }
    }

    static void HillsidePlants(Sculptor art,Vector3 start,Vector3 end,Vector3 step,Color grass,Isle island,uint seed)
    {
        var rng = new SeedRandom(seed);
        var side = start.DirectionTo(end);
        var color = island==Isle.Orchard ? Blossom : Brass;
        var tint = Leaves(color.Lerp(Linen,rng.Range(.04f,.97f)));
        var clump = start.Lerp(end,rng.Range(.08f,.77f));
        for (int i=0;i<9;i++)
        {
            var root = clump+side*rng.Range(-.35f,.35f)+step*rng.Range(-1.3f,1.3f);
            Grasses(art,root,grass,rng.Next());
            if (rng.Unit()<.38f) continue;
            if (island==Isle.Crown)
            {
                if (i%3==0) TideCrystal(art,root,rng.Range(.31f,.87f));
                continue;
            }
            if (island==Isle.Wreck)
            {
                if (i%2==0) DriftCoral(art,root,ref rng);
                continue;
            }
            var head = root+P(.036f,rng.Range(.18f,.34f),.02f);
            art.Tube(root-Vector3.Up*.048f,head,.013f,.009f,Leaves(Leaf),3);
            for (int j=0;j<5;j++)
            {
                float angle = j*Mathf.Tau/5;
                var tip = head+Around(angle,.083f,.038f);
                var edge = Around(angle+Mathf.Pi*.5f,.043f,0);
                art.Triangle(head,tip-edge,tip+edge,Leaves(Brass),tint,tint,Vector3.Up,Vector3.Up,Vector3.Up);
            }
        }
    }

    static void Trestle(Sculptor art,Crossing trail,V2 origin,bool climb,ref SeedRandom rng)
    {
        var along = NativeStage3D.Point(trail.End-trail.Start);
        var side = along.Normalized().Cross(Vector3.Up);
        int count = trail.Arched ? 60 : Mathf.CeilToInt(along.Length()/.208f);
        float width = trail.Width*.01f;
        int foot = trail.Ladder ? Mathf.RoundToInt(count*trail.LadderStart/trail.Length) : count;
        int head = trail.Ladder ? Mathf.RoundToInt(count*(trail.LadderStart+Crossing.LadderSpan)/trail.Length) : count;
        Vector3 Step(int i)
        {
            float t = (float)i/count;
            if (trail.Ladder && i==foot) t=trail.LadderStart/trail.Length;
            if (trail.Ladder && i==head) t=(trail.LadderStart+Crossing.LadderSpan)/trail.Length;
            return NativeStage3D.Point(trail.Start-origin,Plateau+.018f+trail.Rise(t)*.01f)+along*t;
        }
        for (int i=0;i<count;i++)
        {
            var p = Step(i);
            var q = Step(i+1);
            var end = p.Lerp(q,.963f);
            var d = side*(width+rng.Range(.04f,.106f));
            var timber = Plank.Lerp(Ochre,rng.Range(.05f,.78f));
            if (i>=foot && i<head)
            {
                if (i!=foot) continue;
                var top=Step(head);
                var rail=side*(width+.044f);
                foreach (int sign in new[]{-1,1})
                    art.Tube(p+rail*sign,top+rail*sign,.077f,.077f,Wood,7);
                for (int j=0;j<=trail.Rungs;j++)
                {
                    var at=p.Lerp(top,(float)j/trail.Rungs);
                    art.Tube(at-rail,at+rail,.041f,.041f,Pale,7);
                    foreach (int sign in new[]{-1,1})
                    {
                        var joint=at+rail*sign;
                        var wrap=(top-p).Normalized()*.043f;
                        art.Tube(joint-wrap,joint+wrap,.087f,.087f,j%3==0 ? Brass : Linen,7);
                    }
                }
                continue;
            }
            art.Quad(p-d,p+d,end+d,end-d,timber,Vector3.Up);
            art.Quad(p-d,p+d,p+d-Vector3.Up*.105f,p-d-Vector3.Up*.105f,Wood);
            foreach (int sign in new[]{-1,1})
            {
                var a = p + side*width*sign;
                var b = q + side*width*sign;
                if (trail.Arched)
                {
                    var rise = Vector3.Up;
                    art.Quad(a,b,b-rise*.39f,a-rise*.39f,WineCloth);
                    art.Tube(a-rise*.38f,b-rise*.38f,.087f,.087f,Brass,6);
                    art.Tube(a+rise*.57f,b+rise*.57f,.062f,.062f,Coral,7);
                    art.Tube(a+rise*.28f,b+rise*.28f,.047f,.047f,WineCloth,6);
                    if (i%3==0 && i%12!=0)
                        art.Tube(a-rise*.33f,a+rise*.61f,.059f,.059f,WineCloth,6);
                    if (i%12!=0 && i!=count-1) continue;
                    var basePoint = i==count-1 ? b : a;
                    var light = basePoint+rise*.91f;
                    art.Tube(basePoint-rise*.44f,light,.094f,.076f,Coral,8);
                    art.Ellipsoid(light,P(.148f,.226f,.148f),Lamp,8,6);
                    art.Tube(light+rise*.19f,light+rise*.36f,.211f,.023f,Jade,8);
                    art.Lights.Add((light,1.02f,false));
                    continue;
                }
                art.Tube(a-Vector3.Up*.089f,b-Vector3.Up*.089f,.089f,.089f,Nightwood,5);
                if ((i>=head ? i-head : i)%5!=0) continue;
                var post = a+Vector3.Up*.51f;
                art.Tube(a-Vector3.Up*.34f,post,.062f,.051f,Wood,6);
                art.Tube(post-Vector3.Up*.08f,post,.071f,.068f,Brass,6);
                int last = Math.Min(i<foot ? foot : count,i+5);
                var next = Step(last)+side*width*sign+Vector3.Up*.44f;
                if (last==count || last==foot)
                {
                    art.Tube(next-Vector3.Up*.78f,next,.062f,.051f,Wood,6);
                    art.Tube(next,next+Vector3.Up*.07f,.071f,.068f,Brass,6);
                }
                var sag = post.Lerp(next,.5f)-Vector3.Up*.13f;
                art.Tube(post,sag,.018f,.018f,Linen,4);
                art.Tube(sag,next,.018f,.018f,Linen,4);
                if (i==0 && climb)
                {
                    art.Ellipsoid(post+Vector3.Up*.17f,P(.117f,.18f,.117f),Lamp,8,5);
                    art.Tube(post+Vector3.Up*.33f,post+Vector3.Up*.46f,.184f,.014f,Jade,7);
                    art.Lights.Add((post,.98f,false));
                }
            }
        }
    }

    static void Inn(Sculptor art, Isle isle, Vector3 spot, int side)
    {
        var pose = art.Transform = new Transform3D(new Basis(Vector3.Up,-side*.32f),spot);
        House(art,Vector3.Zero,1.24f,0,isle is Isle.Orchard or Isle.Village);
        var crest = P(-.13f,2.27f,.15f);
        if (isle==Isle.Orchard)
        {
            art.Transform *= new Transform3D(Basis.Identity.Scaled(Vector3.One*1.36f),crest);
            CliffGull(art,Vector3.Zero,1);
            art.Ellipsoid(P(.16f,.38f,.166f),P(.059f,.044f,.026f),Coral);
            art.Transform = pose;
            for (int i=-1;i<=1;i+=2)
            {
                var cherry = crest+P(i*.204f,-.35f,.448f);
                art.Tube(crest+P(0,.05f,.137f),cherry,.031f,.018f,Jade,6);
                art.Ellipsoid(cherry,Vector3.One*.163f,new("cc1538"));
                art.Ellipsoid(cherry+P(-.049f,.105f,.105f),Vector3.One*.036f,Linen,6,4);
            }
        }
        else if (isle==Isle.Village)
        {
            var at = crest+P(-.013f,.138f,.313f);
            art.Ellipsoid(at,P(.508f,.342f,.268f),new("138399"));
            art.Ellipsoid(at+P(-.06f,-.089f,.077f),P(.43f,.255f,.221f),Linen);
            art.Ellipsoid(at+P(-.226f,.068f,.245f),Vector3.One*.057f,Nightwood);
            art.Tube(at+P(.315f,0,0),at+P(.72f,.336f,.078f),.201f,.083f,Jade);
            for (int i=-1;i<=1;i+=2)
            {
                art.Tube(at+P(.72f,.336f,.078f),at+P(.69f+i*.287f,.553f,.098f),.131f,.012f,new("26cbc0"));
                var jet = at+P(-.16f+i*.121f,.561f,0);
                art.Tube(at+P(-.16f,.258f,0),jet,.046f,.024f,Linen,6);
                art.Ellipsoid(jet+P(i*.103f,.024f,0),Vector3.One*.061f,Lamp,7,4);
            }
        }
        else if (isle==Isle.Wreck)
        {
            var bowl = crest+P(-.218f,-.025f,.322f);
            art.Tube(bowl,bowl+P(.854f,.771f,0),.054f,.105f,Brass);
            art.Ellipsoid(bowl,P(.356f,.323f,.115f),Brass);
            art.Ellipsoid(bowl+P(0,.016f,.051f),P(.275f,.244f,.093f),Wood);
            for (int i=0;i<2;i++)
                art.Ellipsoid(bowl+P(.014f,-.313f-i*.16f,.168f+i*.14f),P(.066f,.092f,.069f),Lamp);
        }
        else
        {
            var bell = crest+P(0,.154f,.318f);
            for (int i=-1;i<=1;i+=2)
                art.Tube(crest+P(i*.476f,-.222f,.318f),crest+P(i*.426f,.824f,.318f),.09f,.077f,Nightwood);
            art.Tube(crest+P(-.67f,.813f,.318f),crest+P(.67f,.813f,.318f),.091f,.091f,Brass);
            art.Tube(bell,bell+Vector3.Up*.219f,.369f,.263f,Brass);
            art.Tube(bell+Vector3.Up*.218f,bell+Vector3.Up*.659f,.263f,.179f,Brass);
            art.Tube(bell,bell+Vector3.Up*.093f,.389f,.33f,Lamp);
            art.Ellipsoid(bell+P(0,-.124f,.139f),Vector3.One*.112f,Brass);
        }
        art.Transform = Transform3D.Identity;
    }

    static void District(Sculptor art,Isle isle,int index,float top,ref SeedRandom rng)
    {
        int side = isle is Isle.Village or Isle.Crown ? -1 : 1;
        var spot = P(-side*2.32f,top,-2.50f);
        if (index==0)
        {
            Inn(art,isle,spot,side);
            art.Lights.Add((spot+P(0,1.14f,1),1.17f,false));
            art.Transform = new Transform3D(new Basis(Vector3.Up,side*.35f),P(side*2.75f,top,-2.07f));
            MarketStall(art);
            art.Transform = Transform3D.Identity;
            if (isle==Isle.Village)
            {
                var roof = spot + P(.92f,1.73f,.82f);
                Lanterns(art,roof,P(-2.75f,top+1.57f,-2.07f),19);
                House(art,spot+P(.85f,0,-1.65f),1.56f,.29f,false);
            }
            if (isle==Isle.Wreck) BrokenBow(art,top);
            if (isle==Isle.Crown)
                foreach (int bank in new[]{-1,1})
                    TideCrystal(art,P(bank*3.14f,top,4.41f),2.12f);
        }
        if (index==1)
        {
            if (isle==Isle.Orchard)
            {
                art.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One*1.5f),P(2.44f,top,-2.33f));
                Windmill(art);
                art.Transform = Transform3D.Identity;
                for (int i=0;i<4;i++)
                {
                    var tree = P(-4.17f+.36f*i,top,-2.27f-.55f*i);
                    TreeAt(art,tree,rng.Range(1.48f,2.09f),rng.Next(),style:Tree.Blossom);
                    for (int j=0;j<18;j++)
                    {
                        var petal = tree+Around(rng.Range(0,Mathf.Tau),rng.Range(.12f,.89f),.009f);
                        art.Face(petal-P(.05f,0,0),petal+P(0,0,.058f),petal+P(.04f,0,-.01f),Blossom.Lerp(Linen,rng.Unit()));
                    }
                }
            }
            else if (isle==Isle.Village) House(art,P(-2.52f,top,-2.08f),1.31f,-.25f,false);
            else if (isle==Isle.Wreck) SalvageCamp(art,P(2.21f,top,-2.16f));
            else for(int i=-1;i<=1;i+=2) TideCrystal(art,P(2.68f*i,top,-2.3f),3.2f);
        }
        if (index==2)
        {
            House(art,P(-side*1.27f,top,-1.95f),.92f,.13f,false);
            for (int i=0;i<9;i++)
                art.RoundedBox(P(0,top-.014f,2.57f+i*.20f),P(rng.Range(1.59f,1.68f),.084f,.192f),.012f,Plank.Lerp(Ochre,rng.Unit()*.47f));
            foreach (int bank in new[]{-1,1})
            {
                var post=P(bank*.76f,top,4.13f);
                art.Tube(post-Vector3.Up*(top+.11f),post+Vector3.Up*.28f,.085f,.071f,Wood,7);
                art.Tube(post+Vector3.Up*.15f,post+Vector3.Up*.24f,.085f,.085f,Linen,7);
            }
            Barrel(art,P(-1.93f,top,2.26f),.47f);
        }
        if (index==3)
        {
            float x=Itinerary.Terrain[(int)isle].Pine.X*.01f;
            Rock(art,P(x,top,-2.71f),P(2.29f,.87f,1.34f),rng.Next());
            TreeAt(art,P(x,top+.7f,-2.77f),2.24f,rng.Next(),style:Tree.Cypress);
        }
        if (index==4) SalvageCamp(art,P(side*1.14f,top,-1.87f));
        if (isle==Isle.Orchard && (index==2 || index>=16)) Trawlworks(art,index,top,ref rng);
        else if (isle==Isle.Orchard && index>=10) SkyOrchard(art,index,top,ref rng);
        else if (isle==Isle.Orchard) OrchardPost(art,index,top,ref rng);
        else if (index>=6)
        {
            if (isle==Isle.Village) Rooftops(art,index,top);
            else if (isle==Isle.Wreck && index>=10) WreckHeights(art,index,top,ref rng);
            else if (isle==Isle.Wreck) Breakers(art,index,top,ref rng);
            else ChoirCliffs(art,index,top);
        }
    }

    static void SalvageCamp(Sculptor art,Vector3 at)
    {
        SupplyCrate(art,at,.82f);
        Barrel(art,at+P(.59f,0,.37f),.46f);
        art.Tube(at,at+P(-.54f,2.82f,0),.134f,.071f,Wood,8);
        art.Tube(at+P(-1.42f,2.02f,0),at+P(.68f,1.85f,0),.067f,.056f,Plank,7);
        Vector3 Sail(float u,float v) => at+P(-1.36f+1.94f*u+.29f*v,1.97f-.13f*u-v*(1.54f-.42f*u),v*(.31f-.09f*u)+.17f*Mathf.Sin(v*Mathf.Pi));
        for (int i=0;i<12;i++)
        {
            float u=i/12f,v=(i+1)/12f;
            var cloth=i%3==0 ? Linen.Darkened(.09f) : Linen;
            art.Quad(Sail(u,0),Sail(v,0),Sail(v,.69f),Sail(u,.69f),cloth);
            art.Face(Sail(u,.69f),Sail(v,.69f),Sail(u+.038f,i%4==1 ? .78f : 1.07f),cloth);
        }
        var lift=Vector3.Back*.035f;
        art.Quad(Sail(.13f,.24f)+lift,Sail(.36f,.2f)+lift,Sail(.39f,.47f)+lift,Sail(.16f,.51f)+lift,WineCloth);
    }
}
