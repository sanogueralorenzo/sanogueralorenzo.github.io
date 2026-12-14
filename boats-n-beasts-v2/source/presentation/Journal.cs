using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    SeaChart chart=null!;
    Page beforeJournal;
    Isle sight;
    float sightedAt;

    void RecordSight()
    {
        var found=chart.Sight(boat);
        if (found==Isle.None) return;
        boat.WindSail=chart.Seen==Isle.All;
        sea.Home(chart.Seen,SongKnown,false);
        music.Charted(found);
        sight=found;
        sightedAt=boat.Time;
        Save();
    }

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
        string entry=(stars,SongKnown,chart.Seen==Isle.All) switch
        {
            (true,_,_)=>"The fallen stars were young whales. The Star Carrier leads them home.",
            (_,true,true)=>"The sea is singing. Something stirs beneath the whirling foam.",
            (_,true,_)=>"The keel glows. Three island lights must answer the bell song.",
            (_,_,true)=>"At Lantern Port, the bells of Three Bells Cove begin with the moon.",
            _=>"The lighthouse keeper heard three notes before the stars went out."
        };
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
            var point=Plot(isle);
            if (known)
            {
                DrawCircle(point,12,IsleLight.ColorOf(isle),false,2,true);
                Diamond(point,7,IsleLight.ColorOf(isle));
                Text(SeaChart.Name(isle),point.X,point.Y+27,16,Cream,body,true);
            }
            string heading=known?SeaChart.Name(isle):isle switch
            {
                Isle.Moonwell=>"A moon over the southeast shore",
                Isle.Glass=>"A glint beyond the northwest reefs",
                _=>"A crown in the northeast"
            };
            string note=known?isle switch
            {
                Isle.Moonwell=>"A low bell. Its echo turned the water to glass.",
                Isle.Glass=>"A high chime. A crown reflected in the glass.",
                _=>"A middle note. The crown bears a moon seal."
            }:isle switch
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
        if (SongKnown) Text("Echo   ·   Dash twice. Skim or ride a whirlpool to refill.",974,656,18,Mint);
        if (chart.Seen==Isle.All) Text("Wind sail   ·   Hold dash while steering for more speed.",974,682,18,Gold);
        Button("Close journal",974,756,Back,302);
    }
}
