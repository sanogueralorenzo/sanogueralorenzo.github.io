using System.Numerics;
namespace BoatsNBeasts.Core;

public static class Itinerary
{
    public const uint TerraceStride = 32;
    public static uint TerraceSeed(uint style) => style/TerraceStride*10 + style%TerraceStride;
    public static readonly Vector2 Pier = Headlands.Port + new Vector2(138, 694);
    public static readonly Vector2 Village = new(4350, 950);
    public static readonly Vector2 Wreck = new(4740, -230);
    public static readonly Place[] Islands =
    [
        new("bell", PlaceKind.Landing, new(3250, -3590), 585, 0),
        new("shelter", PlaceKind.Landing, new(7010, -1080), 585, 1),
        new("salvage", PlaceKind.Landing, new(6600, -6190), 585, 2),
        new("crown", PlaceKind.Landing, new(11750, -3240), 585, 3)
    ];
    public static readonly Headlands[] Terrain = Islands.Select(p => new Headlands(p.Style)).ToArray();
    public static IEnumerable<Place> Foothills()
    {
        foreach (var island in Islands)
        {
            var map = Terrain[island.Style];
            for (int i=0;i<3;i++)
                yield return new($"{island.Id}:pier:{i}", PlaceKind.Causeway, island.Position + Headlands.Port + new Vector2(0,590+57*i), 54, 0);
            foreach (var (area,hill) in map.Slopes)
                yield return new($"{island.Id}:hill:{area}", PlaceKind.Causeway, island.Position + hill.Center, hill.Radius, 0);
            foreach (var path in map.Trails)
            {
                float margin = path.Ridge ? 85 : 9;
                int count = (int)MathF.Ceiling(path.Length / (path.Width + margin));
                for (int j=1;j<count;j++)
                {
                    float t = (float)j/count;
                    var at = Vector2.Lerp(path.Start,path.End,t);
                    yield return new($"{island.Id}:{path.From}-{path.To}:{j}", PlaceKind.Causeway, island.Position + at, path.WidthAt(t)+margin, 0);
                }
            }
            for (int i = 0; i < map.Areas.Length; i++)
            {
                if (i==5) continue;
                var area = map.Areas[i];
                yield return new($"{island.Id}:{i}", PlaceKind.Terrace, island.Position + area.Center, area.Radius, island.Style * TerraceStride + (uint)i);
            }
        }
    }
    public static Place Destination(int stage, bool risky) => Islands[stage == 0 ? 0 : stage == 2 ? 3 : risky ? 2 : 1];
}
