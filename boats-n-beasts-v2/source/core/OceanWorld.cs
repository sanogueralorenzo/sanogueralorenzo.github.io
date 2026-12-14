using System.Numerics;
namespace BoatsNBeasts.Core;

public struct SeedRandom
{
    public uint State;
    public SeedRandom(uint seed) => State = seed == 0 ? 1 : seed;
    public uint Next() { uint x = State; x ^= x << 13; x ^= x >> 17; x ^= x << 5; return State = x; }
    public float Unit() => (Next() >> 8) / 16777216f;
    public float Range(float min, float max) => min + (max - min) * Unit();
    public int Index(int count) => (int)(Next() % count);
    public static uint Hash(uint seed, int x, int y, uint salt = 0)
    {
        unchecked { uint h = seed ^ (uint)x * 0x9e3779b9 ^ (uint)y * 0x85ebca6b ^ salt;
        h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; return h ^ (h >> 16); }
    }
}
public enum PlaceKind { Island, Rock, Harbor, Treasure, Whirlpool }
public sealed record Place(string Id, PlaceKind Kind, Vector2 Position, float Radius, uint Style, float Heading = 0)
{
    public Isle Isle {get;init;}
    public Haven? Home {get;internal set;}
    public bool Sings=>NaturalSong || Home!=null;
    public bool NaturalSong {get;init;}
    public uint? Flock { get; init; }
    IslandShape? shape;
    public IslandShape? Shape => Kind == PlaceKind.Island ? shape ??= new(Radius, Style) : null;
}

public static class OceanWorld
{
    public const float PrisonIslandRadius = 1200;
    public const float MaxIslandRadius = 1400;
    public static bool IsPrisonIsland(float radius, uint style) => radius >= PrisonIslandRadius && IsPrisonStyle(style);
    private static bool IsPrisonStyle(uint style) => new SeedRandom(style ^ 0xa43fu).Index(8) == 0;
    public const float IslandTreasureChance = .15f;
    static IEnumerable<Place> ShoreRocks(Place land)
    {
        var rng = new SeedRandom(land.Style);
        float angle = rng.Range(0, MathF.Tau);
        for (int rock = 0; rock < 2; rock++)
        {
            float a = angle + rock * .42f;
            yield return new(land.Id.Replace(":land", $":shore:{rock}"), PlaceKind.Rock,
                land.Position + land.Shape!.Point(a) * 1.04f + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 85,
                rng.Range(24, 35), rng.Next());
        }
    }
    // The same shore anchor reserves a clear patch in the procedural island art.
    public static Place? IslandTreasure(Place island)
    {
        if (island.Kind != PlaceKind.Island || island.Id.StartsWith("home:")) return null;
        var rng = new SeedRandom(island.Style ^ 0x4ba173u);
        if (rng.Unit() >= IslandTreasureChance) return null;
        var shape = island.Shape!;
        var rocks = ShoreRocks(island).ToArray();
        int start = rng.Index(IslandShape.Sides);
        for (int attempt = 0; attempt < 32; attempt++)
        {
            int side = (start + attempt * 6) % IslandShape.Sides;
            var a = shape.Shore[side]; var b = shape.Shore[(side + 1) % IslandShape.Sides];
            var normal = Unit(new Vector2(b.Y - a.Y, a.X - b.X));
            var coast = (a + b) * .5f;
            var chest = coast - normal * 22;
            var approach = coast + normal * 100;
            // Keep the chest on land and an entire boat clear of concave shores/rocks.
            if (!shape.Overlap(chest, 0, out _, out float depth) || depth < 18 ||
                shape.Overlap(approach, 75, out _, out _) ||
                shape.Overlap(coast + normal * 200, 75, out _, out _) ||
                rocks.Any(p => Vector2.Distance(p.Position, island.Position + approach) < p.Radius + 85 ||
                    Vector2.Distance(p.Position, island.Position + chest) < p.Radius + 45)) continue;
            return new(island.Id + ":treasure", PlaceKind.Treasure, island.Position + chest, 22,
                rng.Next(), MathF.Atan2(normal.X, normal.Y));
        }
        return null;
    }
    public static Vector2 Unit(Vector2 v, Vector2 fallback = default) => v.LengthSquared() > .0001f ? Vector2.Normalize(v) : fallback;
}
