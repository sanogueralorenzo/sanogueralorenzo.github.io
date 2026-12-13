using System.Numerics;
namespace BoatsNBeasts.Core;

public static class StartingArea
{
    public static readonly Vector2 Harbor = new(-120, -490);
    public static readonly Vector2 Spawn = Harbor + new Vector2(295, 295);
    public static Vector2 Departure(int tide) => tide switch
    {
        2 => new(875, 926),
        3 => new(-841, 745),
        _ => Spawn
    };
    public static readonly IReadOnlyList<Place> Places = Array.AsReadOnly<Place>([
        new("home:harbor", PlaceKind.Harbor, Harbor, 280, 147),
        new("home:shrine", PlaceKind.Island, new(932, 258), 124, 921),
        new("home:light", PlaceKind.Island, new(1420, 1200), 330, 590),
        new("home:tavern", PlaceKind.Island, new(-1380, 800), 330, 14),
        new("home:mill", PlaceKind.Island, new(1110, -624), 205, 282),
        new("home:arch", PlaceKind.Island, new(-730, 265), 214, 197),
        new("home:south", PlaceKind.Island, new(218, 1360), 117, 221),
        new("home:west", PlaceKind.Island, new(-670, 1400), 121, 381),
        new("home:rock", PlaceKind.Rock, new(-1010, -587), 52, 73),
        new("home:current", PlaceKind.Current, new(1310, -106), 245, 0)
    ]);
    public static bool Contains(ChunkKey key) => Math.Abs(key.X) <= 1 && Math.Abs(key.Y) <= 1;
    public static OceanChunk Generate(ChunkKey key) => new(key, Places.Where(p => OceanWorld.KeyAt(p.Position) == key).ToArray());
}
