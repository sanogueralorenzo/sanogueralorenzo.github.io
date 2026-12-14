using System.Numerics;
namespace BoatsNBeasts.Core;

[Flags]
public enum Isle { None=0, Moonwell=1, Glass=2, Crown=4, All=Moonwell|Glass|Crown }

public sealed class SeaChart(uint seed, Isle seen)
{
    public static readonly Isle[] Isles=[Isle.Moonwell,Isle.Glass,Isle.Crown];
    public uint Seed {get;}=seed;
    public Isle Seen {get;private set;}=seen;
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
    public Isle Sight(Sailing boat)
    {
        foreach(var place in boat.World.Islands.Values)
        {
            if (place.Isle==Isle.None || (Seen&place.Isle)!=0) continue;
            if (Vector2.Distance(boat.Position,place.Position)>place.Radius+265) continue;
            Seen|=place.Isle;
            return place.Isle;
        }
        return Isle.None;
    }
}
