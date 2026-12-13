using Godot;
namespace BoatsNBeasts;

public static class DioramaSurface
{
    static ShaderMaterial? material, water;
    public static ShaderMaterial Material => material ??= new() { Shader = GD.Load<Shader>("res://source/presentation/diorama-surface.gdshader") };
    public static ShaderMaterial Water => water ??= new() { Shader = GD.Load<Shader>("res://source/presentation/native-water.gdshader") };
    public static void Advance(float clock, float night, float squall)
    {
        Lantern.Advance(clock, night);
        Material.SetShaderParameter("clock", clock);
        Material.SetShaderParameter("night", night);
        Material.SetShaderParameter("squall", squall);
        Water.SetShaderParameter("clock", clock);
        Water.SetShaderParameter("night", night);
        Water.SetShaderParameter("squall", squall);
    }
}
