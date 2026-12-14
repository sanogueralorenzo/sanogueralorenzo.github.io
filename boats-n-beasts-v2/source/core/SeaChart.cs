using System.Numerics;
namespace BoatsNBeasts.Core;

[Flags]
public enum Isle { None=0, Moonwell=1, Glass=2, Crown=4, All=Moonwell|Glass|Crown }

public sealed class SeaChart(uint seed, Isle seen, Isle notes)
{
    public static readonly Isle[] Isles=[Isle.Moonwell,Isle.Glass,Isle.Crown];
    public uint Seed {get;}=seed;
    public Isle Seen {get;private set;}=seen;
    public Isle Notes {get;private set;}=notes;
    public bool WindSail=>Notes==Isle.All;
    public bool Answered(Isle isle)=>(Notes&isle)!=0;
    public static Isle Site(int x,int y)=>(x,y) switch
    {
        (1,1)=>Isle.Moonwell,(-2,-1)=>Isle.Glass,(2,-2)=>Isle.Crown,_=>Isle.None
    };
    public static Vector2 Location(Isle isle)=>isle switch
    {
        Isle.Moonwell=>new(990,595),Isle.Glass=>new(-3200,-1600),
        Isle.Crown=>new(3200,-3200),_=>Archipelago.Spawn
    };
    public static string Name(Isle isle)=>isle switch
    {
        Isle.Moonwell=>"Moonwell",Isle.Glass=>"Glass Reach",Isle.Crown=>"Crown of Tides",_=>"Lantern Port"
    };
    public Isle Nearby {get;private set;}
    public void Depart()=>Nearby=Isle.None;
    public Isle Sight(Sailing boat)
    {
        var last=Nearby;
        Nearby=Isle.None;
        foreach(var place in boat.World.Islands.Values)
        {
            var isle=place.Isle;
            if (isle==Isle.None || Answered(isle)) continue;
            var relative=boat.Position-place.Position;
            bool launched=false;
            if (isle==Isle.Crown && (boat.Events&Maneuver.Dash)!=0)
            {
                var start=boat.DashOrigin-Location(isle);
                launched=start.Length()<=place.Radius+265 && Vector2.Dot(start,boat.DashDirection)>start.Length()*.25f;
            }
            if (!launched && relative.Length()>place.Radius+(last==isle?390:265)) continue;
            Nearby=isle;
            Seen|=isle;
            bool answer=isle switch
            {
                Isle.Moonwell=>relative.Length()<=place.Radius+265 && boat.Speed<110 && boat.Impact==0,
                Isle.Glass=>boat.Skimmed==isle,
                Isle.Crown=>launched,
                _=>false
            };
            if (answer) Notes|=isle;
            if (answer || last!=isle) return isle;
        }
        return Isle.None;
    }
}
