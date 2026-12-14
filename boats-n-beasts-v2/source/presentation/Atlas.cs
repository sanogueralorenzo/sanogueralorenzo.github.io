using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    StarAtlas atlas=null!;
    Page beforeAtlas;
    int selectedHome=-1;
    bool wide;
    bool carrierSeen;
    Haven? lastHome;
    float starTime;
    string starNotice="",starDetail="";
    static Color Tint(Star type)=>type==Star.Calf?Gold:Mint;
    string StarName=>atlas.Carrying==Star.Calf?"Calf star":"Ray star";

    void DiscoverStars()
    {
        if (boat.Nearby is {} here && here!=lastHome)
        {
            bool duet=lastHome!=null && lastHome.Resident!=here.Resident;
            if (duet && atlas.Connect(lastHome!,here))
            {
                Notice("A duet at "+here.Name,"Sail faster between these two havens");
                Save();
            }
            music.Greet(here,duet);
            lastHome=here;
        }
        if ((boat.Events&Maneuver.Carrier)!=0) carrierSeen=false;
        if (!carrierSeen && boat.CarrierAge is >=2 and <12)
        {
            stars=carrierSeen=true;
            if (atlas.Receive(Star.Calf))
            {
                Notice("A calf star nestles in your sail");
                starTime+=8-boat.CarrierAge;
            }
            Save();
        }
        else if (stars && boat.CarrierAge>=2 && (boat.Events&Maneuver.Awaken)!=0 && atlas.Receive(Star.Ray))
        {
            boat.DeclineCall();
            Notice("A ray star nestles in your sail");
            Save();
        }
    }
    void Notice(string message,string detail="Slow beside a quiet island to give it a home")
    {
        starDetail=detail;
        starNotice=message;
        starTime=boat.Time;
    }
    bool Settle()
    {
        bool hadWind=atlas.FairWind;
        if (atlas.Settle(boat) is not {} home) return false;
        sea.Welcome(home);
        lastHome=home;
        waitForRelease=Input.IsMouseButtonPressed(MouseButton.Left);
        selectedHome=home.Index;
        string child=home.Resident==Star.Calf?"A calf":"A ray";
        Notice(child+" settles at "+home.Name,!hadWind && atlas.FairWind?"Fair wind   ·   Sail faster near every haven":
            "At port, open the star atlas to sail from here");
        music.Celebrate();
        Save();
        return true;
    }
    void HavenHint()
    {
        string key=device switch {Device.Pad=>"X",Device.Mouse=>"Click",_=>"E"};
        Plate(passageButton,new Color(Ink,.92f),Tint(atlas.Carrying));
        Text(key+"   ·   Give the "+StarName.ToLowerInvariant()+" a home",720,811,22,Cream);
    }
    void StarHud()
    {
        if (atlas.Carrying!=Star.None)
        {
            float beat=MathF.Sin(sea.Clock*3);
            Diamond(new(298,808),16+beat*2,Tint(atlas.Carrying));
            Diamond(new(298,808),7,Colors.White);
        }
        if (SightVisible || starNotice=="" || boat.Time-starTime is <0 or >5) return;
        Plate(new(40,40,490,96),new Color(Ink,.82f),new Color(Gold,.7f));
        Text(starNotice,285,68,22,Gold,title);
        Text(starDetail,285,107,19,Cream);
    }
    void OpenAtlas()
    {
        beforeAtlas=page;
        if (selectedHome<0) selectedHome=atlas.Homes.Count-1;
        Show(Page.Atlas);
    }
    void Browse(int direction)
    {
        int n=atlas.Homes.Count;
        if (n>0) selectedHome=(selectedHome+direction+n)%n;
    }
    void DrawAtlas()
    {
        DrawRect(Canvas,new Color(Ink,.69f));
        Plate(new(96,60,1248,780),new Color(Ink,.98f),Gold);
        Text("Star atlas",720,139,52,Cream,title);
        bool launch=beforeAtlas==Page.Port || beforeAtlas==Page.Journal && beforeJournal==Page.Port;
        bool carrying=atlas.Carrying!=Star.None;
        Text(carrying?StarName+" aboard   ·   Come to rest beside a quiet island to give it a home.":
            "Circle a singing shore for a ray star. Answer the whirlpool with Echo for a calf star.",720,206,21,Gold);
        Vector2 port=NauticalPalette.G(Archipelago.Spawn);
        var ship=NauticalPalette.G(boat.Position+boat.World.Origin);
        bool local=!wide && selectedHome>=0;
        var origin=local?NauticalPalette.G(atlas.Homes[selectedHome].Center):port;
        float extent=3600;
        if (!local)
        {
            extent=Math.Max(extent,ship.DistanceTo(port));
            foreach(var home in atlas.Homes) extent=Math.Max(extent,NauticalPalette.G(home.Center).DistanceTo(port));
        }
        Vector2 center=new(437,482);
        Vector2 Plot(Vector2 at)=>center+(at-origin)*(207/extent);
        Compass(203,280,23);
        for(int i=1;i<=4;i++) DrawCircle(center,i*55,new Color(Dim,.16f),false,1.5f,true);
        foreach(var (a,b) in atlas.Winds)
        {
            var p=Plot(NauticalPalette.G(atlas.Homes[a].Center))-center;
            var q=Plot(NauticalPalette.G(atlas.Homes[b].Center))-center;
            var axis=(q-p).Normalized();
            var foot=p-axis*p.Dot(axis);
            if (foot.LengthSquared()>=220*220) continue;
            float span=MathF.Sqrt(220*220-foot.LengthSquared());
            float from=Math.Max(-span,p.Dot(axis)),to=Math.Min(span,q.Dot(axis));
            if (from<to) DrawLine(center+foot+axis*from,center+foot+axis*to,new Color(Mint,.76f),4,true);
        }
        foreach(var home in atlas.Homes)
        {
            var point=Plot(NauticalPalette.G(home.Center));
            if (point.DistanceTo(center)<=220) Diamond(point,11,Tint(home.Resident));
        }
        var pier=Plot(port);
        if (pier.DistanceTo(center)<=220)
        {
            Diamond(pier,13,Gold);
            Text("Lantern Port",pier.X,pier.Y+29,17,Cream,body,true);
        }
        if (!launch && Plot(ship).DistanceTo(center)<=220)
        {
            var at=Plot(ship);
            var label=at+new Vector2(at.X>center.X?-46:46,0);
            DrawLine(at,label,Dim,1.5f,true);
            ShipMark(label,NauticalPalette.G(boat.Heading).Angle());
        }
        if (selectedHome>=0)
        {
            var chosen=atlas.Homes[selectedHome];
            var tint=Tint(chosen.Resident);
            var mark=Plot(NauticalPalette.G(chosen.Center));
            DrawCircle(mark,16,tint,false,2,true);
            Diamond(mark,10,tint);
            float side=mark.X>center.X?-1:1;
            var label=mark+new Vector2(side*138,mark.Y>center.Y+94?-42:42);
            DrawLine(mark,label-new Vector2(side*94,0),tint,1.5f,true);
            Text(chosen.Name,label.X,label.Y,18,tint,body,true);
            var delta=NauticalPalette.G(chosen.Center)-ship;
            string bearing=$"{MathF.Abs(delta.X)*.01f:0} {(delta.X>0?"east":"west")}   ·   {MathF.Abs(delta.Y)*.01f:0} {(delta.Y>0?"south":"north")}";
            Text($"Haven   {selectedHome+1} / {atlas.Homes.Count}     ·     {bearing}",1000,274,18,Dim);
            if (launch) Text("Depart from",1000,313,19,Cream);
            Text(chosen.Name,1000,365,38,tint,title);
            Text(chosen.Resident==Star.Calf?"Home to a star calf":"Home to a young sky ray",1000,422,21,Cream);
            if (launch)
            {
                Button(rayHome?"Sail with your sky ray":"Set sail from here",1000,rayHome?492:535,
                    ()=>Start(rayHome,atlas.Homes[selectedHome]),378);
                if (rayHome) Button("Sail alone",1000,564,()=>Start(false,atlas.Homes[selectedHome]),378);
            }
            else Text("Launch from this haven at port",1000,568,20,Dim);
            if (atlas.Homes.Count>1)
            {
                Button("‹",786,366,()=>Browse(-1),56,58);
                Button("›",1214,366,()=>Browse(1),56,58);
            }
            Button(local?"Show full atlas":"Show local waters",437,753,()=>wide=!wide,300);
        }
        else
        {
            Text("The first haven",1000,362,42,Cream,title);
            Text("Choose a shore without a song.",1000,436,22,Mint);
            Text("A young whale will learn to sing there.",1000,482,20,Cream);
            Text("Then you can set sail from its home.",1000,526,20,Cream);
        }
        Text(atlas.FairWind?"Sail between calf and ray havens to hear their duet.":"Shelter both kinds to bring a fair wind to your havens.",1000,636,18,Mint);
        if (atlas.FairWind) Text("Their song brings faster sailing between havens.",1000,666,18,Cream);
        Button(beforeAtlas==Page.Port?"Back to port":"Back to journal",1000,753,Back,316);
    }
}
