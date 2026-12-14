using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Ink=new("071d32"),Cream=new("fff1cd"),Gold=new("ffcf74"),Mint=new("7bf2d3"),Dim=new("accad2");
    readonly Font title=new SystemFont{FontNames=["Georgia","Palatino"],FontWeight=700};
    readonly Font body=new SystemFont{FontNames=["Avenir Next","Trebuchet MS"],FontWeight=650};
    readonly Font number=new SystemFont{FontNames=["Avenir Next","Arial"],FontWeight=900,FontItalic=true};
    static readonly string[] RigNames=["Swift  ·  Quick start","Kestrel  ·  Sharp turns","Tempest  ·  Top speed"];
    Rect2 Canvas=>new(-Position,GetViewportRect().Size);
    void Text(string value,float x,float y,int size,Color tint,Font? face=null,bool shade=false)
    {
        var font=face??body;
        var at=new Vector2(x-font.GetStringSize(value,fontSize:size).X*.5f,y+size*.34f).Round();
        if(shade) DrawStringOutline(font,at,value,HorizontalAlignment.Left,-1,size,6,new Color(Ink,.86f*tint.A));
        DrawString(font,at,value,HorizontalAlignment.Left,-1,size,tint);
    }
    void Plate(Rect2 r,Color fill,Color line)
    {
        float a=r.Position.X,b=r.Position.Y,x=r.End.X,y=r.End.Y,k=Math.Min(12,r.Size.Y*.2f);
        Vector2[] points=[new(a+k,b),new(x-k,b),new(x,b+k),new(x,y-k),new(x-k,y),new(a+k,y),new(a,y-k),new(a,b+k),new(a+k,b)];
        DrawColoredPolygon(points[..8],fill);
        DrawPolyline(points,line,1.5f,true);
    }
    void Diamond(Vector2 at,float size,Color c)
    {
        if(size<1) return;
        DrawColoredPolygon([at+Vector2.Up*size,at+Vector2.Right*size*.73f,at+Vector2.Down*size,at+Vector2.Left*size*.73f],c);
    }
    void Compass(float x,float y,float radius)
    {
        var center=new Vector2(x,y);
        DrawArc(center,radius*.73f,0,Mathf.Tau,64,Gold,1.6f,true);
        for(int i=0;i<8;i++)
        {
            var n=Vector2.FromAngle(i*Mathf.Pi/4);
            var p=n.Orthogonal()*radius*.124f;
            var tip=center+n*radius*(i%2==0?1:.63f);
            DrawColoredPolygon([center+p,tip,center],Cream);
            DrawColoredPolygon([center-p,tip,center],Gold);
        }
        DrawCircle(center,radius*.18f,Ink);
        DrawCircle(center,radius*.08f,Gold);
    }
    void Button(string label,float x,float y,Action action,float width=366,float height=60)
    {
        Rect2 rect=new(x-width*.5f,y-height*.5f,width,height);
        bool hot=selection==buttons.Count;
        buttons.Add((rect,action));
        Plate(rect,hot?Gold:new Color(Ink,.91f),hot?Cream:new Color(Dim,.53f));
        if(hot && width>100) foreach (int side in new[]{-1,1}) Diamond(new(x+side*(width*.5f-23),y),5,Ink);
        Text(label,x,y,22,hot?Ink:Cream);
    }
    void PortMenu()
    {
        var start=Canvas.Position;
        var end=Canvas.End;
        DrawPolygon([start,new(310,start.Y),new(310,end.Y),new(start.X,end.Y)],Enumerable.Repeat(new Color(Ink,.88f),4).ToArray());
        DrawPolygon([new(310,start.Y),new(867,start.Y),new(867,end.Y),new(310,end.Y)],
            [new(Ink,.88f),new(Ink,0),new(Ink,0),new(Ink,.88f)]);
        Compass(348,118,48);
        Text("B O A T S   ’ n ’   B E A S T S",348,207,22,Gold);
        Text("The Singing Isles",348,285,65,Cream,title);
        string welcome=playtest?"The sea is yours to explore":"Some shores sing when you circle them";
        if (stories.Count==0)
        {
            if (!playtest) Text("Mara is missing. Her bells are silent.",348,340,20,Cream);
            Text(welcome,348,playtest?361:377,22,Mint);
        }
        else Button((Unread(stories[story])?"New from ":"Talk to ")+stories[story].Speaker,348,363,Talk,300,48);
        Button(rayHome?"Sail with your sky ray":"Set sail",348,452,()=>Start(rayHome),408,72);
        if (rayHome) Button("Sail alone",348,534,()=>Start(),408);
        float y=rayHome?606:542;
        if (stars)
        {
            Button("Star atlas",348,y,OpenAtlas,408);
            y+=69;
        }
        if (!playtest)
        {
            Button("Captain’s journal",348,y,OpenJournal,408);
            y+=stars?64:72;
            Button("Three Bells Cove",348,y,()=>Land(Isle.None),408);
        }
        else y-=72;
        float step=stars?64:72;
        Button("Controls & sound",348,y+step,Guide,408);
        Button("Quit",348,y+step*2,CloseGame,408);
        Text("S E L E C T   A   S A I L",1050,719,18,Gold,body,true);
        Button("‹",809,786,()=>ChangeRig(-1),56,58);
        Plate(new(846,757,408,58),new Color(Ink,.9f),new Color(Gold,.56f));
        Text(RigNames[rig],1050,786,23,Cream);
        Button("›",1291,786,()=>ChangeRig(1),56,58);
    }
    void Overlay()
    {
        DrawRect(Canvas,new Color(Ink,.67f));
        Plate(new(358,65,724,770),new Color(Ink,.95f),new Color(Gold,.5f));
        Compass(720,137,37);
        if (page==Page.Guide)
        {
            Text("At the helm",720,222,52,Cream,title);
            Text("Steer with WASD, arrows, left stick or a held click.",720,288,22,Mint);
            Text("Release to coast. Turn sharply to drift.",720,331,22,Cream);
            Text("Dash with Space, controller A or right click.",720,374,22,Cream);
            Text(playtest?"Press Esc or Start to pause.":"Skim an island’s shallows to gain speed and refill your dash.",720,417,21,Gold);
            Text(playtest?"Switch cameras here at any time.":"Circle a glowing island in either direction to wake a sky ray.",720,454,20,Mint);
            Button($"Music   ·   {volume*100:0}%",720,505,()=>{
                volume=volume>=.99f?0:Math.Min(1,volume+.25f);
                Save();
            });
            Button($"Master sound   ·   {music.VolumeLinear*100:0}%",720,578,()=>{
                music.VolumeLinear=music.VolumeLinear>=.99f?0:Math.Min(1,music.VolumeLinear+.25f);
                Save();
            });
            Button(still?"Camera   ·   Steady":"Camera   ·   Dynamic",720,651,()=>{still=!still;Save();});
            Button(guideFromPause?"Back to pause":"Return to port",720,724,Back);
        }
        else
        {
            Text("Hove to",720,267,58,Cream,title);
            Text("Release to coast. Turn sharply to drift.",720,358,23,Mint);
            Text($"{SteerTip}     ·     {DashTip}",720,410,21,Gold);
            Button("Resume",720,500,Back);
            Button("Controls & sound",720,574,Guide);
            if (playtest) Button("Restart voyage",720,648,()=>Start(boat.Song.Awake));
            else Button("Captain’s journal",720,648,OpenJournal);
            Button("Return to port",720,722,Port);
        }
    }
    void SailingHud()
    {
        if (!still && boat.Boost>0)
        {
            var direction=NauticalPalette.G(boat.Forward);
            for(int i=0;i<46;i++)
            {
                var edge=Vector2.FromAngle(i*2.4f);
                var p=new Vector2(720,450)+edge*Canvas.Size*.52f-direction*((sea.Clock*1150+i*111)%250-125);
                DrawLine(p,p+direction*(boat.Boost*(42+i%7*15)),new Color(Cream,boat.Boost*.3f),1+i%2,true);
            }
        }
        var home=sea.Project(boat.World.Berth)-sea.Project(boat.Position);
        var dial=new Vector2(98,811);
        Plate(new(70,768,184,86),new Color(Ink,.82f),new Color(Gold,.55f));
        DrawCircle(dial,54,new Color(Ink,.95f),true,-1,true);
        DrawArc(dial,52,0,Mathf.Tau,80,new Color(Gold,.76f),1.6f,true);
        DrawArc(dial,43,0,Mathf.Tau,72,new Color(Dim,.37f),1.4f,true);
        for (int i=0;i<16;i++)
        {
            var n=Vector2.FromAngle(i*Mathf.Tau/16);
            DrawLine(dial+n*43,dial+n*(i%4==0?36:40),Dim,1.5f,true);
        }
        if (home.Length()>120) Diamond(dial+home.Normalized()*48,8,Gold);
        Text($"{boat.Speed*.19438f:0}",dial.X,dial.Y-4,27,boat.Surf>0?Gold:Cream,number);
        Text("KN",dial.X,dial.Y+17,12,Dim);
        if (boat.Wind>.1f) Text(boat.FairWind?"FAIR WIND":"WIND",98,733,16,new Color(Mint,boat.Wind),body,true);
        Text("DASH",198,boat.TideSong?795:798,16,boat.Charge>=1?Gold:Dim);
        if (boat.Calling) Text("CALL",198,751,16,Gold,body,true);
        if (boat.TideSong)
        {
            Diamond(new(175,844),8,boat.Echo?Mint:Dim);
            if (!boat.Echo) Diamond(new(175,844),4,Ink);
            Text("ECHO",210,844,12,boat.Echo?Mint:Dim);
        }
        float barY=boat.TideSong?816:827;
        DrawLine(new(163,barY),new(234,barY),new Color(Dim,.32f),6);
        DrawLine(new(163,barY),new(163+71*boat.Charge,barY),boat.Charge>=1?Gold:Mint,6);
        if (readyFlash>0 && boat.Charge>=1)
        {
            var stern=sea.Project(boat.Position-boat.Heading*108);
            float burst=Mathf.Sin(readyFlash*Mathf.Pi);
            Diamond(stern,11*burst,Mint);
            Diamond(stern,6*burst,Colors.White);
            DrawArc(dial,52+(1-readyFlash)*15,0,Mathf.Tau,72,new Color(Gold,readyFlash),2,true);
        }
        if (SightVisible) SightBanner();
        if (!playtest && device==Device.Mouse)
        {
            Plate(pauseButton,new Color(Ink,.78f),Dim);
            Text("Pause",pauseButton.GetCenter().X,pauseButton.GetCenter().Y,19,Cream);
        }
        if (stars) StarHud();
        if (Cove.Passage(boat)!=Isle.None) PassageHint();
        else if (stars && atlas.Shore(boat)!=null) HavenHint();
        else if (departed && boat.AtPort) Text(DockTip,720,816,23,Gold,body,true);
        else if (boat.Calling && boat.Time-callTime<5)
            Text("A call in the foam   ·   Dash twice to answer with Echo",720,816,23,Gold,body,true);
        else if (boat.CarrierAge<12)
        {
            float age=boat.CarrierAge;
            if (age is >2 and <7) Text("The Star Carrier",720,814,30,
                new Color(Cream,Math.Min(1,Math.Min(age-2,7-age))),title,true);
        }
        else if (playtest && (heardAt!=null || boat.Song.Awake)) return;
        else if (boat.Song.Resolved && boat.Time-boat.Song.WokeAt<5)
        {
            float age=boat.Time-boat.Song.WokeAt;
            string greeting=boat.Solo?"The island sings back":boat.Song.Harmony?"Your sky ray sings along":
                age<2.5f?"A sky ray has joined you":"Return to port with your companion";
            Text(greeting,720,816,23,
                new Color(Gold,Math.Clamp(Math.Min(age,5-age)*2,0,1)),body,true);
        }
        else if (echoUsed is float spent && !boat.Echo && boat.Time-spent<3.5f)
            Text("Skim the shallows or ride a whirlpool to refill Echo",720,816,21,Mint,body,true);
        else if (heardAt is float start)
        {
            float age=boat.Time-start;
            if (age<3.2f && boat.Song.Island!=null && !SightVisible) Text("The shore is singing",720,816,22,
                new Color(Mint,Math.Clamp(Math.Min(age,3.2f-age)*3,0,1)),body,true);
        }
        else if (SightVisible || stars) return;
        else if (underWay<3)
            Text($"{SteerTip}    ·    {DashTip}",720,816,22,new Color(Cream,Math.Min(1,3-underWay)),body,true);
        else if (!playtest && underWay<7)
            Text("Skim the shallows to refill your dash",720,816,22,new Color(Cream,Math.Clamp(Math.Min(underWay-3,7-underWay)*2,0,1)),body,true);
    }
    public override void _Draw()
    {
        buttons.Clear();
        if (page==Page.Port) PortMenu();
        else if (page==Page.Talk) DrawStory();
        else if (page==Page.Cove) DrawCove();
        else if(page==Page.Journal) DrawJournal();
        else if(page==Page.Atlas) DrawAtlas();
        else if(page==Page.Sail) SailingHud();
        else Overlay();
    }
}
