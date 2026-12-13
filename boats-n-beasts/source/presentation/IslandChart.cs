using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    const string ClosedTrails = "Trails reopen after combat";
    static readonly Rect2 ChartBounds = new(88,77,810,746);

    void IslandChart(Shore shore)
    {
        DrawRect(Canvas,new(Dark,.72f));
        Frame(new(66,55,1308,790),Dark,Brass,24);
        Frame(new(75,64,1290,772),Ink,new(Brass,.4f),19);
        Frame(ChartBounds,new("113f52"),Brass,15);
        for (int i=1;i<13;i++)
            DrawLine(new(88+i*62,78),new(88+i*62,822),new(SeaGlass,.1f),1);
        for (int j=1;j<12;j++)
            DrawLine(new(89,77+j*62),new(897,77+j*62),new(SeaGlass,.1f),1);
        var rose = new Vector2(162,run.Stage==0 ? 185 : 728);
        for (int i=0;i<=8;i++)
        {
            var axis = Vector2.FromAngle(i*Mathf.Pi/16);
            DrawLine(rose,rose+axis*new Vector2(1,run.Stage==0 ? 1 : -1)*Math.Min(716/Math.Max(.001f,axis.X),629/Math.Max(.001f,axis.Y)),new(Brass,.15f),1.25f,true);
        }
        Rose(rose,52,0);
        Label("N",rose.X,rose.Y-77,17,Paper,bold);
        var rng = new SeedRandom(1427);
        for (int i=0;i<164;i++)
        {
            var p = new Vector2(rng.Range(116,866),rng.Range(104,786));
            if (p.DistanceTo(rose)<74) continue;
            int n = rng.Index(4)+1;
            for (int j=0;j<n;j++)
            {
                DrawLine(p-Vector2.Right*8,p+Vector2.Right*rng.Range(5,16),new(SeaGlass,.22f),1.7f,true);
                p += new Vector2(rng.Range(-9,9),5);
            }
        }
        var map = shore.Map;
        var areas = map.Areas;
        float north = areas.Min(a=>a.Center.Y-a.Radius);
        float south = Headlands.Jetty.Y+205;
        float span = areas.Max(a=>a.Center.X+a.Radius)-areas.Min(a=>a.Center.X-a.Radius);
        float scale = Math.Min(683/span,636/(south-north));
        Vector2 At(V2 p) => ChartBounds.GetCenter()+new Vector2(p.X-map.MidpointX,p.Y-(north+south)*.5f)*scale;
        var destination = DrawChartLand(shore,At,scale,ref rng);
        bool launch = shore.BeaconLit && shore.Sailcloth && !shore.Flying && run.AtBell;
        bool atLoft = shore.BeaconLit && shore.Nearby==Stop.Canvas;
        bool loft = atLoft || !launch && shore.GuideToLoft && destination==shore.Site(Stop.Canvas);
        bool song = shore.AtSong;
        bool kite = shore.AtKite || shore.DeliveryStop==Stop.Kite;
        bool showRide = shore.Flying || shore.CanSlide || launch || loft || song || kite;
        if (showRide)
        {
            var start = loft && !atLoft ? shore.Site(Stop.Canvas) :
                kite && !shore.AtKite ? shore.Site(Stop.Kite) : shore.Position;
            var route = new Vector2[33];
            for (int i=0;i<route.Length;i++)
            {
                float t = i/32f;
                route[i] = At(loft ? Shore.LoftFlight(start,t) :
                    kite ? V2.Lerp(start,areas[2].Center,t) :
                    song ? V2.Lerp(start,shore.Destination,t) :
                    launch ? V2.Lerp(start,Headlands.Port,t) : shore.FlightPoint(t));
            }
            DrawPolyline(route,Dark,8,true);
            DrawPolyline(route,SeaGlass,4,true);
            for (int i=9;i<=23;i+=14)
            {
                var tip=route[i];
                var dir=route[i-1].DirectionTo(tip);
                var wing=dir.Orthogonal()*12;
                DrawColoredPolygon([tip,tip-dir*24+wing,tip-dir*24-wing],Dark);
                DrawColoredPolygon([tip-dir*5,tip-dir*21+wing*.62f,tip-dir*21-wing*.62f],SeaGlass);
            }
        }
        ChartKey(shore,At,showRide,destination);
    }

    V2? DrawChartLand(Shore shore,Func<V2,Vector2> At,float scale,ref SeedRandom rng)
    {
        var map = shore.Map;
        var areas = map.Areas;
        var outline = new Color("183742");
        Vector2 Point(int area) => At(areas[area].Center);
        var shapes = new Vector2[areas.Length][];
        foreach (var place in StartingArea.Places)
        {
            if (place.Kind!=PlaceKind.Terrace || place.Style/Itinerary.TerraceStride!=run.Island.Style) continue;
            int id=(int)(place.Style%Itinerary.TerraceStride);
            shapes[id]=place.Shape!.Shore.Where((_,i)=>i%6==0).Select(p=>Point(id)+NauticalPalette.G(p)*scale).ToArray();
        }
        shapes[5]=run.Island.Shape!.Shore.Where((_,i)=>i%6==0).Select(p=>Point(5)+NauticalPalette.G(p)*scale).ToArray();
        void Foothills(float border,Color pigment,float rise=0)
        {
            var edge=new Vector2[36];
            foreach (var (owner,hill) in map.Slopes)
            {
                float r=hill.Radius*scale;
                var center=At(hill.Center);
                for (int k=0;k<edge.Length;k++)
                {
                    float a=Mathf.Tau*k/edge.Length;
                    float fold=.064f*Mathf.Sin(5*a+owner)+.039f*Mathf.Cos(9*a+rise*3);
                    edge[k]=center+Vector2.FromAngle(a)*(r*(1-rise+fold)+border);
                }
                DrawColoredPolygon(edge,pigment);
            }
        }
        float Cliff(int i) => 19*areas[i].Height/map.Peak;
        void Land(float border,Color pigment,bool shadow=false)
        {
            foreach (var path in map.Trails)
            {
                if (!path.Ridge) continue;
                var a=At(path.Start); var b=At(path.End);
                var normal=a.DirectionTo(b).Orthogonal();
                var coast=new Vector2[26];
                for(int j=0;j<=12;j++)
                {
                    float t=j/12f;
                    var p=a.Lerp(b,t);
                    if (shadow) p.Y += Mathf.Lerp(Cliff(path.From),Cliff(path.To),t);
                    var edge=normal*((path.WidthAt(t)+43)*scale+border);
                    coast[j]=p+edge;
                    coast[25-j]=p-edge;
                }
                DrawColoredPolygon(coast,pigment);
            }
            for(int i=0;i<areas.Length;i++)
            {
                var center=Point(i);
                var coast=shapes[i];
                var offset=shadow ? Vector2.Down*Cliff(i) : Vector2.Zero;
                DrawColoredPolygon(coast.Select(p=>p+center.DirectionTo(p)*border+offset).ToArray(),pigment);
            }
        }
        void Coast(float border,Color pigment)
        {
            Foothills(border,pigment);
            Land(border,pigment,true);
        }
        Coast(14,new("286572"));
        Coast(9,new("46948a"));
        Coast(5,outline);
        Foothills(2,new("dbad6c"));
        var (slope,ground,top) = shore.Secret switch
        {
            Secret.Salvage => ("b05e47","bd764f","d8956a"),
            Secret.Chimes => ("8678b4","738db9","93bfd0"),
            Secret.Relay => ("3b947c","6ca880","98c986"),
            _ => ("719d50","96ad72","afc97f")
        };
        for (int layer=0;layer<5;layer++)
            Foothills(-1,outline.Lerp(new(slope),.39f+layer*.15f),layer*.16f);
        Land(2,new("99543c"),true);
        for(int i=0;i<areas.Length;i++)
        {
            var center=Point(i);
            float height=Cliff(i);
            foreach (var p in shapes[i])
            {
                if (p.Y<center.Y) continue;
                var bottom=p+Vector2.Down*height;
                DrawLine(p,bottom,p.X<center.X ? new("d79151") : new("653f36"),3,true);
            }
        }
        Land(4,outline);
        Land(2,new("fbd58e"));
        Land(-4,new("dbad6c"));
        Land(-8,new(ground));
        for(int i=0;i<areas.Length;i++)
        {
            var p=Point(i);
            float r=scale*areas[i].Radius;
            var tint=new Color(top).Lerp(new("e7ca8b"),.56f*areas[i].Height/map.Peak);
            DrawColoredPolygon(shapes[i].Select(q=>p.Lerp(q,.64f)).ToArray(),tint);
            for(int j=0;j<6;j++)
            {
                var spot=p+Vector2.FromAngle(j*1.07f)*r*rng.Range(.40f,.73f);
                float z=rng.Range(3.8f,7.4f);
                if (shore.Secret==Secret.Chest && j%2==0)
                {
                    DrawLine(spot,spot+Vector2.Down*z,new("734344"),2);
                    DrawCircle(spot,z*.81f,new("b85966"));
                    DrawCircle(spot+Vector2.Up*z*.42f,z*.73f,new("ffacaa"));
                }
                else if (shore.Secret==Secret.Salvage)
                {
                    var plank=new Vector2(z,-z*.34f);
                    DrawLine(spot-plank,spot+plank,new("834330"),3,true);
                    DrawLine(spot-plank+Vector2.Down*4,spot+plank+Vector2.Down*4,new("ad593a"),2,true);
                }
                else
                {
                    bool crystal=shore.Secret==Secret.Chimes;
                    var foot=spot+Vector2.Down*z;
                    var peak=spot+Vector2.Up*z*1.5f;
                    DrawColoredPolygon([foot-Vector2.Right*z,foot+Vector2.Right*z,peak],new(crystal?"c9fafa":"527856"));
                    DrawColoredPolygon([foot,foot+Vector2.Right*z,peak],new(crystal?"534c8d":"285854"));
                }
            }
        }
        foreach(var path in map.Trails)
        {
            var a=Point(path.From); var b=Point(path.To);
            if (path.Lift)
            {
                var cable=a.DirectionTo(b).Orthogonal()*8;
                foreach (int side in new[]{-1,1})
                    DrawLine(At(path.Start)+side*cable,At(path.End)+side*cable,Paper,2,true);
                var car=At(path.Start).Lerp(At(path.End),.5f)-cable*2.7f;
                DrawLine(car,car+cable*1.7f,Paper,3,true);
                Frame(new(car-new Vector2(13,14),new(26,28)),new("ae3530"),Dark,4);
                DrawRect(new(car-new Vector2(9,8),new(18,11)),Brass);
                DrawLine(car+Vector2.Up*9,car+Vector2.Down*4,Dark,3);
            }
            else if (!path.Ridge)
            {
                DrawLine(At(path.Start),At(path.End),outline,13,true);
                DrawLine(At(path.Start),At(path.End),new("c38152"),9,true);
                if (path.Ladder)
                {
                    var side=a.DirectionTo(b).Orthogonal()*10;
                    var middle=At(path.Start).Lerp(At(path.End),.5f);
                    for(int i=-1;i<=1;i++)
                    {
                        var rung=middle+a.DirectionTo(b)*i*9;
                        DrawLine(rung-side,rung+side,outline,6,true);
                        DrawLine(rung-side,rung+side,Brass,3,true);
                    }
                }
            }
            DrawLine(a,b,new("664533"),3,true);
        }
        DrawLine(Point(5),At(Shore.Beacon),new("664533"),3,true);
        DrawLine(Point(0),At(Headlands.Jetty),outline,12,true);
        DrawLine(Point(0),At(Headlands.Jetty),Brass,7,true);
        var start = shore.TrailStart;
        var last = At(start);
        if (shore.ChoosingCrew || shore.GuideToArticles && shore.Charter)
        {
            if (shore.GuideToArticles)
            {
                DrawDashedLine(last,Point(8),Paper,4,6);
                last = Point(8);
            }
            DrawDashedLine(last,Point(7),Paper,4,6);
            DrawDashedLine(last,Point(9),Paper,4,6);
            return null;
        }
        V2 destination = start;
        foreach (var place in map.WalkingRoute(shore))
        {
            destination = place;
            var at = At(place);
            if (last.DistanceTo(at)<1) continue;
            DrawLine(last,at,new("664533"),8,true);
            DrawDashedLine(last,at,Paper,4,6);
            last = at;
        }
        return destination;
    }

    enum ChartMark { Number, Ship, Beacon, Scrap, Glass, Overlook, Inn, Cook, Treasure }

    readonly record struct Seal(Vector2 Point,string Name,ChartMark Mark,int Number,bool Active);

    void ChartSeal(Vector2 center,float radius,Seal seal,bool lit)
    {
        Color rim = seal.Active ? SeaGlass : Brass;
        DrawCircle(center,radius+3,Dark,true,-1,true);
        DrawCircle(center,radius,rim,true,-1,true);
        if (seal.Mark==ChartMark.Number)
        {
            Label(seal.Number.ToString(),center.X,center.Y,18,Dark,bold);
            return;
        }
        float s = radius/16;
        Vector2 P(float x,float y) => center+new Vector2(x,y)*s;
        DrawCircle(center,radius-(seal.Active ? 3 : 2)*s,Ink,true,-1,true);
        switch (seal.Mark)
        {
            case ChartMark.Ship:
                DrawLine(P(-1,-11),P(-1,4),Brass,2*s,true);
                DrawColoredPolygon([P(0,-11),P(9,-8),P(0,-6)],Danger);
                DrawColoredPolygon([P(-3,-8),P(-3,3),P(-10,3)],Paper);
                DrawColoredPolygon([P(1,-5),P(9,2),P(1,2)],Paper);
                DrawColoredPolygon([P(-11,4),P(0,4),P(11,3),P(6,9),P(-6,9)],Brass);
                break;
            case ChartMark.Beacon:
                DrawColoredPolygon([P(-10,-1),P(10,-1),P(6,4),P(-6,4)],Brass);
                DrawLine(P(0,4),P(0,8),Paper,5*s,true);
                DrawLine(P(-6,8),P(6,8),Brass,3*s,true);
                DrawColoredPolygon([P(-5,-3),P(-4,-9),P(-2,-7),P(2,-13),P(6,-6),P(5,-3)],lit ? Paper : Danger);
                DrawColoredPolygon([P(-3,-2),P(1,-8),P(3,-2)],lit ? SeaGlass : Brass);
                if (lit)
                    for(int side=-1;side<=1;side+=2)
                        DrawLine(P(side*8,-4),P(side*11,-8),SeaGlass,2*s,true);
                break;
            case ChartMark.Glass:
                DrawLine(P(0,1),P(-5,10),Paper,2*s,true);
                DrawLine(P(0,1),P(5,10),Paper,2*s,true);
                DrawLine(P(-10,4),P(0,-1),Paper,4*s,true);
                DrawLine(P(-3,1),P(8,-5),Brass,7*s,true);
                DrawLine(P(6,-10),P(11,0),SeaGlass,3*s,true);
                break;
            case ChartMark.Overlook:
                DrawColoredPolygon([P(-12,0),P(-6,-5),P(0,-7),P(6,-5),P(12,0),P(6,5),P(0,7),P(-6,5)],Paper);
                DrawCircle(center,5*s,Ink,true,-1,true);
                DrawCircle(P(1,-1),2*s,SeaGlass,true,-1,true);
                break;
            case ChartMark.Cook:
                for (int i=-1;i<=1;i++)
                    DrawPolyline([P(i*5,-4),P(i*5+1,-7),P(i*5-1,-10)],Paper,2*s,true);
                DrawColoredPolygon([P(-11,-1),P(11,-1),P(8,5),P(4,8),P(-4,8),P(-8,5)],Brass);
                DrawLine(P(-11,-1),P(11,-1),Paper,3*s,true);
                DrawLine(P(-5,9),P(5,9),Paper,2*s,true);
                break;
            case ChartMark.Inn:
                DrawArc(P(5,0),5*s,-1.57f,1.57f,10,Brass,3*s,true);
                DrawColoredPolygon([P(-9,-6),P(5,-6),P(4,8),P(-8,8)],Brass);
                DrawLine(P(-5,-2),P(-5,5),Ink,2*s,true);
                DrawLine(P(0,-2),P(0,5),Ink,2*s,true);
                for (int i=0;i<3;i++) DrawCircle(P(-7+5*i,i==1 ? -8 : -6),3.7f*s,Paper,true,-1,true);
                break;
            case ChartMark.Treasure:
                DrawCircle(center,radius-2*s,Paper,true,-1,true);
                DrawLine(P(-7,-7),P(7,7),new("ac2239"),5*s,true);
                DrawLine(P(-7,7),P(7,-7),new("ac2239"),5*s,true);
                break;
            case ChartMark.Scrap:
                DrawColoredPolygon([P(-9,-6),P(-3,-9),P(3,-6),P(9,-9),P(9,6),P(3,9),P(-3,6),P(-9,9)],Paper);
                DrawLine(P(-4,-4),P(4,4),new("b82c39"),3*s,true);
                DrawLine(P(-4,4),P(4,-4),new("b82c39"),3*s,true);
                break;
        }
    }

    void ChartKey(Shore shore,Func<V2,Vector2> At,bool showRide,V2? destination)
    {
        if (controllerLost) Label("Controller disconnected",1130,94,17,Brass,bold,380);
        Label(shore.Exploring ? "I S L A N D   C H A R T" : ClosedTrails,1130,controllerLost ? 126 : 119,17,SeaGlass,bold,380);
        Label(Port,1130,170,43,Paper,title,391);
        Divider(1130,220,351);
        var captain = At(shore.Position);
        var seals = new List<Seal>();
        int index = 0;
        var delivery = shore.ChartDelivery;
        void KeyLabel(string name,float y,Color color)
        {
            float width = Math.Min(294,bold.GetStringSize(name,fontSize:log.Large ? 24 : 21).X);
            Label(name,1017+width*.5f,y,21,color,bold,294);
        }
        void Mark(V2 p,string name,ChartMark mark=ChartMark.Number)
        {
            bool active = destination.HasValue ? p==destination : p==shore.Site(Stop.Diver) || p==shore.Site(Stop.Hunter);
            var site=At(p);
            bool Clear(Vector2 point) => ChartBounds.Grow(active ? -30 : -20).HasPoint(point) && point.DistanceTo(captain)>=(active ? 43 : 34) &&
                seals.All(s=>s.Point.DistanceTo(point)>=(active || s.Active ? 49 : 40)) && shore.Map.Trails.All(path=>
                    point.DistanceTo(Geometry2D.GetClosestPointToSegment(point,At(shore.Map.Areas[path.From].Center),At(shore.Map.Areas[path.To].Center)))>=24);
            var at=site;
            if (mark is ChartMark.Ship or ChartMark.Inn or ChartMark.Cook)
                at=new(At(Headlands.Jetty).X+MathF.Sign(p.X)*63,ChartBounds.End.Y-29);
            else
                for (int i=0;i<36 && !Clear(at);i++)
                    at=site+Vector2.FromAngle(i*Mathf.Pi/6)*(30+18*(i/12));
            if (site!=at)
            {
                DrawLine(site,at,Dark,4,true);
                DrawCircle(site,5,Dark,true,-1,true);
                DrawCircle(site,3,active ? SeaGlass : Brass,true,-1,true);
            }
            if (active)
            {
                Jewel(at,24,Dark);
                Jewel(at,21,SeaGlass);
            }
            int number = mark==ChartMark.Number ? ++index : 0;
            var seal = new Seal(at,name,mark,number,active);
            seals.Add(seal);
            ChartSeal(at,mark==ChartMark.Number ? 15 : 17,seal,shore.BeaconLit);
        }
        Mark(Headlands.Jetty,"Ship at the pier",ChartMark.Ship);
        if (shore.Seeking) Mark(shore.Relic,"Mara’s chart scrap",ChartMark.Scrap);
        else Mark(Shore.Beacon,shore.BeaconLit && shore.Sailcloth ? "Glide from the beacon" : shore.BeaconLit ? "Beacon lit" : "Beacon",ChartMark.Beacon);
        Mark(shore.Site(Stop.Lookout),"Spyglass",ChartMark.Glass);
        Mark(shore.Site(Stop.Vista),shore.Lantern && !shore.Released ? "Overlook   ·   Sal’s lantern" : "Overlook   ·   Ship view",ChartMark.Overlook);
        if (delivery is Stop.EastRope or Stop.WestRope) Mark(shore.Site(delivery),"Roe’s trawl");
        else if (shore.AskedRoe && !shore.WonTrawl) Mark(shore.Map.Areas[17].Center,"Roe’s trawl");
        if (shore.Available(Stop.Corks) && (shore.AskedRoe || shore.WonTrawl || shore.Surveyed)) Mark(shore.Site(Stop.Corks),"Gold floats");
        if (shore.Available(Stop.Silk)) Mark(shore.Site(Stop.Silk),"Smugglers’ silk");
        else if (shore.Available(Stop.Weaver)) Mark(shore.Site(Stop.Weaver),"Lark’s loom");
        if (shore.Available(Stop.Hoard)) Mark(shore.Site(Stop.Hoard),"Mara’s red flag");
        if (shore.AskedWren && !shore.Mail) Mark(shore.Site(Stop.Letter),"Fig’s letter");
        if (delivery==Stop.Letter && !shore.Honey) Mark(shore.Site(Stop.Honey),"Wild honey");
        if (delivery is Stop.Kite or Stop.Letter) Mark(shore.Site(Stop.Kite),"Kite to the cove");
        if (shore.Delivering || shore.HasCatch) Mark(shore.Site(Stop.Cook),shore.Secret==Secret.Relay ? "Dot at the pier" : Cook+"’s stall",ChartMark.Cook);
        if (shore.Asked && !shore.Caught) Mark(shore.Site(Stop.Angler),"Fishing cove");
        bool relay = shore.Searching && shore.Secret==Secret.Relay;
        if (relay)
            Mark(shore.SearchPoint,$"Lantern run   ·   {RelayTarget(shore)}");
        else if (CacheKnown(shore))
        {
            bool chest = shore.Secret==Secret.Chest;
            Mark(shore.Site(Stop.Cache),chest ? "Red X   ·   Inn clue" : CacheName(shore),chest ? ChartMark.Treasure : ChartMark.Number);
        }
        if (shore.CanSlide || shore.Sliding || shore.Dug && !shore.Rigged) Mark(shore.Site(Stop.Rigger),"Rigger");
        if (shore.Available(Stop.Market) && shore.HasCatch) Mark(shore.Site(Stop.Market),"Dot’s lift market");
        if (shore.Available(Stop.Keeper) && shore.Lights>=2) Mark(shore.Site(Stop.Keeper),"Wick’s wind oil");
        if (shore.Available(Stop.Charter)) Mark(shore.Site(Stop.Charter),"Ship’s articles");
        if (shore.Charter && !shore.Hired)
        {
            Mark(shore.Site(Stop.Diver),"Minnow   ·   Mines");
            Mark(shore.Site(Stop.Hunter),"Pike   ·   Harpoon");
        }
        if (shore.AtGallery && shore.Exploring) Mark(shore.Site(shore.Crew),shore.Crew==Stop.Diver ? "Minnow   ·   Deckhand" : "Pike   ·   Deckhand");
        if (delivery==Stop.Canvas) Mark(shore.Site(Stop.Canvas),"Sailmaker’s loft");
        if (shore.BeaconLit && shore.Available(Stop.Canvas))
            Mark(shore.Site(Stop.Canvas),"Glide from the loft");
        if (shore.CanSlide) Mark(shore.Site(Stop.Runner),"Cargo line");
        if (shore.Available(Stop.GhostFlag)) Mark(shore.Site(Stop.GhostFlag),"Ghost flag");
        if (shore.Secret==Secret.Relay && shore.Lights<4 && (shore.Surveyed || shore.Lights>0))
            foreach (var (lamp,name) in new[]{(Stop.Garden,"Garden"),(Stop.WestGate,"West gate"),(Stop.EastGate,"East gate"),(Stop.Roof,"Rooftop")})
                if (!shore.HasLight(lamp)) Mark(shore.Site(lamp),name+" lantern");
        if (shore.Secret==Secret.Chimes && (shore.Surveyed || shore.Lights>0))
        {
            Stop[] shells = [Stop.Pearl,Stop.Conch,Stop.Shell];
            if (shore.Chorus && shore.Exploring && !shore.Flying && shore.Map.UphillArea(shore.Position) is >=6 and <=9)
            {
                var near = shells.MinBy(stop=>V2.DistanceSquared(shore.Position,shore.Site(stop)));
                Mark(shore.Site(near),$"Fly from {near}");
            }
            else foreach (var stop in shells)
                if (!shore.HasLight(stop)) Mark(shore.Site(stop),stop.ToString());
        }

        if (shore.Surveyed)
        {
            const int SurveyLimit = 11;
            void Note(Stop stop,string name)
            {
                if (seals.Count<SurveyLimit && shore.Available(stop)) Mark(shore.Site(stop),name);
            }
            if (delivery is not (Stop.EastRope or Stop.WestRope) && !shore.AskedRoe) Note(Stop.EastRope,"Trawlworks");
            if (!shore.AskedWren) Note(Stop.Post,"Wren’s post");
            Note(Stop.Net,"Gull Rock");
            if (!shore.BeaconLit && delivery!=Stop.Canvas) Note(Stop.Canvas,"Sailmaker’s loft");
            Note(Stop.Tea,"Tea house");
            Note(Stop.Bottle,"Bottle at the falls");
            Note(Stop.Sal,"Sal");
            if (shore.Secret==Secret.Salvage && seals.Count<SurveyLimit) Mark(shore.Map.Areas[11].Center,"Ratlines");
            if (!shore.Asked) Note(Stop.Angler,"Fishing cove");
        }

        if (InnErrand(shore) is { } errand) Mark(shore.Site(Stop.Inn),errand,ChartMark.Inn);
        float spacing = Math.Min(43,348f/(seals.Count-1));
        for (int i=0;i<seals.Count;i++)
        {
            float y = 245+i*spacing;
            ChartSeal(new(978,y),Math.Min(17,spacing*.5f-2),seals[i],shore.BeaconLit);
            if (seals[i].Active) Jewel(new(942,y),7,SeaGlass);
            KeyLabel(seals[i].Name,y,seals[i].Active ? SeaGlass : Paper);
        }

        void Captain(Vector2 p)
        {
            DrawCircle(p,12,Paper,true,-1,true);
            DrawCircle(p,10,new("bd3130"),true,-1,true);
            DrawCircle(p,4,Paper,true,-1,true);
        }
        Divider(1130,617,351);
        Captain(captain);
        Captain(new(978,653));
        KeyLabel("You are here",653,SeaGlass);
        DrawLine(new(958,697),new(998,697),new("664533"),9,true);
        DrawDashedLine(new(958,697),new(998,697),Paper,4,6);
        string trail = relay ? $"Lantern run   ·   {Mathf.CeilToInt(Shore.RelayTime-shore.SearchTime)}s" :
            delivery is Stop.EastRope or Stop.WestRope ? "Free Roe’s trawl" :
            shore.GuideToFlag ? "Ghost flag detour" :
            shore.GuideToArticles ? shore.Charter ? "Return to crew" : "Ship’s articles" :
            shore.ChoosingCrew ? "Choose a deckhand" :
            shore.Candidate==Stop.Diver ? "Meet Minnow" : shore.Candidate==Stop.Hunter ? "Meet Pike" :
            shore.Seeking ? "Recover the scrap" : delivery==Stop.Letter ? "Trail to the shrine" :
            shore.GuideToLoft && destination==shore.Site(Stop.Canvas) ? "Walk to the loft" :
            delivery==Stop.Vista ? shore.Lantern ? "Sal’s lantern" : "Walk to the overlook" :
            delivery==Stop.Silk ? "Silk ladder" :
            delivery==Stop.Weaver ? "Silk delivery" :
            delivery==Stop.Cook && shore.Delivering && shore.HasCatch ? "Letter and trout for Fig" :
            delivery!=Stop.None ? shore.Delivering ? "Letter delivery" : "Fish delivery" :
            shore.GuideToLine ? "Walk to the cargo line" :
            shore.BeaconLit ? "Walk to the pier" : shore.Exploring && shore.GuideToOverlook(false) ? "Beacon via overlook" : "Beacon trail";
        KeyLabel(trail,697,SeaGlass);
        if (showRide)
        {
            DrawLine(new(958,739),new(998,739),SeaGlass,4,true);
            KeyLabel(shore.Sliding || shore.CanSlide ? "Ride to the rigger" : shore.Chorus ? "Song flight" : shore.AtKite || delivery==Stop.Kite || shore.Flying && !shore.ToPort ? "Kite to cove" : "Glide to port",739,SeaGlass);
        }
        Row(controllerLost ? "Esc   ·   Pause menu" : history.Count==0 ? "Resume" : "Back",1130,showRide ? 795 : 775,342,Back);
    }
}
