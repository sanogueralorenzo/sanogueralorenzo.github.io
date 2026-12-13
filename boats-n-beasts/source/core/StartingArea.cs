using System.Numerics;
namespace BoatsNBeasts.Core;

// The title and every voyage share real geography, including styles and collision.
// Leave the surrounding home chunks open so random offshore land cannot overlap it.
public static class StartingArea
{
    public static readonly Vector2 Harbor = new(-120, -490);
    // Alongside the outer dock, with bow/stern clearance for every boat.
    public static readonly Vector2 Spawn = Harbor + new Vector2(315, 295);
    public static readonly Vector2[] Chimes = [new(715,-177), new(1250,-160), new(1900,-140)];
    public static readonly Place Salvage = new("home:salvage", PlaceKind.Treasure, new(3718, -21), 22, 15, -.34f);
    public static readonly IReadOnlyList<Place> Places = Array.AsReadOnly<Place>([
        .. Itinerary.Islands,
        .. Itinerary.Foothills(),
        new("home:archway", PlaceKind.Island, new(2360, 830), 260, 197),
        new("home:reef", PlaceKind.Rock, new(1680, -1270), 58, 55),
        new("home:harborlight", PlaceKind.Island, new(5010, 2590), 250, 14),
        new("home:eel", PlaceKind.Island, new(7720, 2750), 155, 34),
        new("home:twins", PlaceKind.Island, new(9030, 1270), 210, 32),
        new("home:bone", PlaceKind.Rock, new(9080, 410), 52, 7),
        new("home:vortex", PlaceKind.Whirlpool, new(8710, 630), 236, 1),
        new("home:stream", PlaceKind.Current, Chimes[2], 245, 0),
        Salvage,
        new("home:keg", PlaceKind.Barrel, new(2730, 84), 23, 55),
        new("home:keg2", PlaceKind.Barrel, new(9680, 1140), 23, 4),
        new("home:harbor", PlaceKind.Harbor, Harbor, 280, 147),
        new("home:island", PlaceKind.Island, new(990, 275), 125, 921),
        new("home:lighthouse", PlaceKind.Island, new(1420, 1200), 330, 590),
        new("home:tavern", PlaceKind.Island, new(-1380, 800), 330, 14),
        new("home:mill", PlaceKind.Island, new(1110, -624), 205, 282),
        new("home:arch", PlaceKind.Island, new(-730, 265), 214, 197),
        new("home:rock", PlaceKind.Rock, new(-1010, -587), 52, 73),
        new("home:current", PlaceKind.Current, Chimes[1], 245, 0)
    ]);
    public static bool Contains(ChunkKey key) => key.X is >= -1 and <= 13 && key.Y is >= -8 and <= 3;
    public static OceanChunk Generate(ChunkKey key) => new(key, Places.Where(p => OceanWorld.KeyAt(p.Position) == key).ToArray());
}
