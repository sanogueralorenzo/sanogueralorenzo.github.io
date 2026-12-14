using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    SeaChart chart=null!;
    Page beforeJournal;
    Isle sight;
    float sightedAt;
    bool SightVisible=>sight!=Isle.None && boat.Time-sightedAt<3.5f;

    void SightBanner()
    {
        var tint=IsleLight.ColorOf(sight);
        bool answered=chart.Answered(sight);
        string action=sight switch
        {
            Isle.Moonwell=>"Drifted to rest",
            Isle.Glass=>"Skimmed the shallows",
            _=>"Dashed out to sea"
        };
        string control=device switch { Device.Pad=>"A",Device.Mouse=>"right click",_=>"Space" };
        string hint=!answered?Riddle(sight):boat.WindSail?$"Wind sail   ·   Hold {control} while steering":action+"   ·   A lamp lights at port";
        float opacity=Math.Clamp((3.5f-boat.Time+sightedAt)*3,0,1);
        Plate(new(40,40,490,96),new Color(Ink,.8f*opacity),new Color(tint,.55f*opacity));
        Text(SeaChart.Name(sight),285,67,26,new Color(tint,opacity),title);
        Text(hint,285,108,19,new Color(Cream,opacity));
        for (int i=0;i<3;i++)
        {
            var isle=SeaChart.Isles[i];
            var p=new Vector2(452+i*23,67);
            Diamond(p,10,new Color(chart.Answered(isle)?IsleLight.ColorOf(isle):Dim,opacity));
            if (!chart.Answered(isle)) Diamond(p,6,new Color(Ink,opacity));
        }
    }

    void RecordSight()
    {
        var previous=chart.Seen;
        var found=chart.Sight(boat);
        if (found==Isle.None) return;
        boat.WindSail=chart.WindSail;
        sea.Home(chart.Notes,SongKnown,false);
        if (chart.Answered(found))
        {
            music.Charted(found);
            sea.Resonate(found,boat);
        }
        sight=found;
        sightedAt=boat.Time;
        if (previous!=chart.Seen || chart.Answered(found)) Save();
    }

    static string Riddle(Isle isle)=>isle switch
    {
        Isle.Moonwell=>"The moon sings when the boat drifts to a stop.",
        Isle.Glass=>"Race along the shallows to make the glass ring.",
        _=>"The crown answers a dash away from its shore."
    };

    void OpenJournal()
    {
        beforeJournal=page;
        Show(Page.Journal);
    }

    void ShipMark(Vector2 at,float heading)
    {
        var facing=Vector2.FromAngle(heading);
        var side=facing.Orthogonal();
        Vector2[] hull=[at+facing*15,at+side*8,at-facing*10+side*7,at-facing*10-side*7,at-side*8,at+facing*15];
        DrawColoredPolygon(hull[..^1],Colors.White);
        DrawPolyline(hull,Ink,3,true);
    }

    void DrawJournal()
    {
        DrawRect(Canvas,new Color(Ink,.7f));
        Plate(new(120,66,1200,768),new Color(Ink,.98f),Gold);
        Text("Captain’s journal",720,145,52,Cream,title);
        string entry=(stars,SongKnown,chart.WindSail) switch
        {
            (true,_,_)=>"The fallen stars were young whales. The Star Carrier leads them home.",
            (_,true,true)=>"Ride a whirlpool, then dash twice to answer the call in the foam.",
            (_,true,_)=>"The keel glows. Three island lights must answer the bell song.",
            (_,_,true)=>"At Lantern Port, the bells of Three Bells Cove begin with the moon.",
            _=>"Mara vanished with the stars. Her song began with the moon."
        };
        if (boat.Calling) entry="A call hums in your keel. Dash twice to sing back.";
        Text(entry,720,213,21,Gold);
        Vector2 center=new(424,490);
        var position=NauticalPalette.G(boat.Position+boat.World.Origin);
        const float scale=.056f;
        Vector2 Plot(Isle isle)=>center+NauticalPalette.G(SeaChart.Location(isle))*scale;
        var grid=new Color(Dim,.22f);
        for(int k=-4;k<=4;k++)
        {
            DrawLine(center+new Vector2(-208,k*52),center+new Vector2(208,k*52),grid);
            DrawLine(center+new Vector2(k*52,-208),center+new Vector2(k*52,208),grid);
        }
        Compass(242,311,23);
        Text("N",242,275,14,Gold);
        var port=Plot(Isle.None);
        Diamond(port,14,Gold);
        Text("Lantern Port",port.X,port.Y-30,16,Cream,body,true);
        float y=320;
        foreach(var isle in SeaChart.Isles)
        {
            bool known=(chart.Seen&isle)!=0;
            bool answered=chart.Answered(isle);
            var point=Plot(isle);
            if (known)
            {
                DrawCircle(point,12,IsleLight.ColorOf(isle),false,2,true);
                if (answered) Diamond(point,7,IsleLight.ColorOf(isle));
                Text(SeaChart.Name(isle),point.X,point.Y+27,16,Cream,body,true);
            }
            string heading=known?SeaChart.Name(isle):isle switch
            {
                Isle.Moonwell=>"A moon over the southeast shore",
                Isle.Glass=>"A glint beyond the northwest reefs",
                _=>"A crown in the northeast"
            };
            string note=answered?isle switch
            {
                Isle.Moonwell=>"A low bell. Its echo turned the water to glass.",
                Isle.Glass=>"A high chime. A crown reflected in the glass.",
                _=>"A middle note. The crown bears a moon seal."
            }:known?Riddle(isle):isle switch
            {
                Isle.Moonwell=>"A silver crescent floats above the trees.",
                Isle.Glass=>"Three violet spires catch the morning light.",
                _=>"The keeper saw five points of gold."
            };
            Text(heading,974,y,25,known?IsleLight.ColorOf(isle):Cream,title);
            Text(note,974,y+44,19,known?Cream:Dim);
            y+=126;
        }
        var ship=center+position*scale;
        bool outside=(ship-center).Abs().X>208 || (ship-center).Abs().Y>208;
        if (!outside) ShipMark(ship,NauticalPalette.G(boat.Heading).Angle());
        ShipMark(new(307,742),0);
        Text(outside?"Beyond the chart":"Your ship",430,742,17,Mint);
        if (outside)
            Text($"{Math.Abs(position.X)*.01f:0} {(position.X>0?"east":"west")}   ·   {Math.Abs(position.Y)*.01f:0} {(position.Y>0?"south":"north")}",424,775,17,Cream);
        if (!SongKnown && melody>0) Text(melody==1?"Cove   ·   The low bell waits for the highest voice.":"Cove   ·   Two voices await the crown.",974,656,18,Mint);
        if (SongKnown) Text("Echo   ·   Dash twice. Skim or ride a whirlpool to refill.",974,656,18,Mint);
        if (chart.WindSail) Text("Wind sail   ·   Hold dash while steering for more speed.",974,682,18,Gold);
        if (rayHome || boat.Song.Awake) Text(rayHome?"The sky ray calls Lantern Port home.":"A sky ray sails in your wake.",424,708,17,Mint);
        if (stars) Button("Star atlas",837,756,OpenAtlas,233);
        Button("Close journal",stars?1094:974,756,Back,stars?243:302);
    }
}
