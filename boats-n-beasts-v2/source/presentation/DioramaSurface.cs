using Godot;
namespace BoatsNBeasts;

public static class DioramaSurface
{
    internal static readonly StringName Clock = "clock", Night = "night";
    static readonly StringName Squall = "squall";
    static ShaderMaterial? material, water;
    public static ShaderMaterial Material => material ??= GD.Load<ShaderMaterial>("res://source/presentation/diorama-surface.tres");
    public static ShaderMaterial Water => water ??= GD.Load<ShaderMaterial>("res://source/presentation/native-water.tres");
    public static void SetOrigin(Vector2 offset)
    {
        Water.SetShaderParameter("sea_origin",offset);
        Material.SetShaderParameter("sea_origin",offset);
        Whirlpool3D.Material.SetShaderParameter("sea_origin",offset);
    }
    public static void Advance(float clock, float night, float squall)
    {
        Lantern.Advance(clock, night);
        Material.SetShaderParameter(Clock, clock);
        Material.SetShaderParameter(Night, night);
        Material.SetShaderParameter(Squall, squall);
        Water.SetShaderParameter(Clock, clock);
        Water.SetShaderParameter(Night, night);
        Water.SetShaderParameter(Squall, squall);
    }
}
