using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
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
        var rose = new Vector2(162,728);
        for (int i=0;i<=8;i++)
        {
            var axis = Vector2.FromAngle(i*Mathf.Pi/16);
            DrawLine(rose,rose+axis*new Vector2(1,-1)*Math.Min(716/Math.Max(.001f,axis.X),629/Math.Max(.001f,axis.Y)),new(Brass,.15f),1.25f,true);
        }
        Rose(rose,52,0);
        Label("N",rose.X,651,17,Paper,bold);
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
        DrawChartLand(shore,At,scale,ref rng);
        ChartKey(shore,At);
    }

    void DrawChartLand(Shore shore,Func<V2,Vector2> At,float scale,ref SeedRandom rng)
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
        void Land(float border,Color pigment)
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
                DrawColoredPolygon(coast.Select(p=>p+center.DirectionTo(p)*border).ToArray(),pigment);
            }
        }
        Land(14,new("286572"));
        Land(9,new("46948a"));
        Land(4,outline);
        Land(2,new("fbd58e"));
        Land(-4,new("dbad6c"));
        Land(-8,new("96ad72"));
        for(int i=0;i<areas.Length;i++)
        {
            var p=Point(i);
            float r=scale*areas[i].Radius;
            var tint=new Color("afc97f").Lerp(new("e7ca8b"),areas[i].Height/map.Peak);
            DrawColoredPolygon(shapes[i].Select(q=>p.Lerp(q,.64f)).ToArray(),tint);
            for(int j=0;j<6;j++)
            {
                var spot=p+Vector2.FromAngle(j*1.07f)*r*rng.Range(.40f,.73f);
                float z=rng.Range(3.8f,7.4f);
                var peak=spot-Vector2.Up*z;
                DrawColoredPolygon([peak-Vector2.Right*z,peak+Vector2.Right*z,spot+Vector2.Up*z*1.5f],new("527856"));
                DrawColoredPolygon([peak,peak+Vector2.Right*z,spot+Vector2.Up*z*1.5f],new("285854"));
            }
        }
        foreach(var path in map.Trails)
        {
            var a=Point(path.From); var b=Point(path.To);
            if(!path.Ridge)
            {
                DrawLine(At(path.Start),At(path.End),outline,13,true);
                DrawLine(At(path.Start),At(path.End),new("c38152"),9,true);
            }
            bool main=shore.BeaconLit ? map.PierTrail(path) : map.BeaconTrail(path);
            DrawLine(a,b,new Color("664533"),main ? 8 : 3,true);
            if(main) DrawDashedLine(a,b,Paper,4,6);
        }
        DrawLine(Point(5),At(Shore.Beacon),new("664533"),8,true);
        DrawDashedLine(Point(5),At(Shore.Beacon),Paper,4,6);
        DrawLine(Point(0),At(Headlands.Jetty),outline,12,true);
        DrawLine(Point(0),At(Headlands.Jetty),Brass,7,true);
        if (shore.BeaconLit) DrawDashedLine(Point(0),At(Headlands.Jetty),Paper,4,6);
    }

    void ChartKey(Shore shore,Func<V2,Vector2> At)
    {
        Label("I S L A N D   C H A R T",1130,119,17,SeaGlass,bold,380);
        Label(Port,1130,170,43,Paper,title,391);
        Divider(1130,220,351);
        var captain = At(shore.Position);
        var seals = new List<Vector2>();
        void KeyLabel(string name,float y,Color color)
        {
            float width = Math.Min(294,bold.GetStringSize(name,fontSize:log.Large ? 24 : 21).X);
            Label(name,1017+width*.5f,y,21,color,bold,294);
        }
        void Mark(V2 p,string name)
        {
            float y=263+45*seals.Count;
            string number=(seals.Count+1).ToString();
            void Seal(Vector2 center)
            {
                DrawCircle(center,18,Dark,true,-1,true);
                DrawCircle(center,15,Brass,true,-1,true);
                Label(number,center.X,center.Y,18,Dark,bold);
            }
            var site=At(p);
            var at=site;
            for (int i=0;i<8 && (!ChartBounds.Grow(-19).HasPoint(at) || at.DistanceTo(captain)<34 || seals.Any(s=>s.DistanceTo(at)<39));i++)
                at=site+Vector2.FromAngle(i*Mathf.Pi/4)*42;
            if (site!=at) DrawLine(site,at,Dark,4,true);
            seals.Add(at);
            Seal(at);
            Seal(new(978,y));
            KeyLabel(name,y,Paper);
        }
        Mark(Headlands.Jetty,"Ship at the pier");
        Mark(Shore.Beacon,shore.BeaconLit ? "Beacon lit" : "Beacon");
        Mark(shore.Site(Stop.Lookout),"Spyglass");
        if (shore.Available(Stop.Hoard)) Mark(shore.Site(Stop.Hoard),"Mara’s red flag");
        if (shore.AskedWren && !shore.Mail) Mark(shore.Site(Stop.Letter),"Fig’s letter");
        if (shore.Delivering || shore.HasCatch) Mark(shore.Site(Stop.Cook),Cook+"’s stall");
        if (shore.Asked && !shore.Caught) Mark(shore.Site(Stop.Angler),"Fishing cove");
        if (shore.Searching && shore.Secret==Secret.Relay)
            Mark(shore.SearchPoint,$"Lantern run   ·   {RelayTarget(shore)}");
        else if ((shore.Drank || shore.SearchTime>0) && !shore.Dug)
            Mark(shore.Site(Stop.Cache),shore.Secret switch
            {
                Secret.Chest => "Red X", Secret.Relay => "Lantern run",
                Secret.Salvage => "Lost cargo", _ => "Bells"
            });
        if (shore.Dug && !shore.Rigged) Mark(shore.Site(Stop.Rigger),"Rigger");
        if (shore.Available(Stop.Market) && shore.HasCatch) Mark(shore.Site(Stop.Market),"Lift market");
        else if (shore.Available(Stop.Keeper) && shore.Lights>=2) Mark(shore.Site(Stop.Keeper),"Wick’s wind oil");
        if (shore.Charter && !shore.Hired)
        {
            Mark(shore.Site(Stop.Diver),"Minnow");
            Mark(shore.Site(Stop.Hunter),"Pike");
        }
        if (shore.CanSlide) Mark(shore.Site(Stop.Runner),"Cargo line");
        if (shore.Lantern && !shore.Released) Mark(shore.Site(Stop.Vista),"Overlook");
        if (shore.Secret==Secret.Chimes && shore.Lights is >0 and <3)
            foreach (var stop in new[]{Stop.Pearl,Stop.Conch,Stop.Shell})
                if (!shore.HasLight(stop)) Mark(shore.Site(stop),stop.ToString());

        void Captain(Vector2 p)
        {
            DrawCircle(p,12,Paper,true,-1,true);
            DrawCircle(p,10,new("bd3130"),true,-1,true);
            DrawCircle(p,4,Paper,true,-1,true);
        }
        Divider(1130,611,351);
        Captain(captain);
        Captain(new(978,653));
        KeyLabel("You are here",653,SeaGlass);
        DrawLine(new(958,697),new(998,697),new("664533"),9,true);
        DrawDashedLine(new(958,697),new(998,697),Paper,4,6);
        KeyLabel(shore.BeaconLit ? "Walk to the pier" : "Beacon trail",697,SeaGlass);
        Row("Back",1130,775,342,Back);
    }
}
