using Godot;
namespace BoatsNBeasts;

public static class NauticalPalette
{
    public static readonly Color Cream = new("ffedc9"), Coral = new("ef7754"), Aqua = new("89decc"), Navy = new("10282f");
    public static Vector2 G(System.Numerics.Vector2 value) => new(value.X, value.Y);
}
