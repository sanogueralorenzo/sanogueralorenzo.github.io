using System.Numerics;
namespace BoatsNBeasts.Core;

public static class Itinerary
{
    public static readonly Vector2 Pier = new(138, 694);
    public static readonly Vector2 Village = new(4350, 950);
    public static readonly Vector2 Wreck = new(4740, -230);
    public static readonly Place[] Islands =
    [
        new("bell", PlaceKind.Landing, new(3250, -950), 585, 0),
        new("shelter", PlaceKind.Landing, new(6300, 930), 585, 1),
        new("salvage", PlaceKind.Landing, new(6600, -1290), 585, 2),
        new("crown", PlaceKind.Landing, new(9900, -600), 585, 3)
    ];
    public static Place Destination(int stage, bool risky) => Islands[stage == 0 ? 0 : stage == 2 ? 3 : risky ? 2 : 1];
}
