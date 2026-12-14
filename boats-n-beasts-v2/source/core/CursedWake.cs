using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Eddy(Vector2 At,Vector2 Across,float Time);

public sealed partial class Survival
{
    public const float WakeLife=.72f;
    float turned=-10;
    readonly List<Eddy> wake=new(48);
    public IReadOnlyList<Eddy> Wake=>wake;

    void LeaveWake(Sailing boat)
    {
        while (wake.Count>0 && Time-wake[0].Time>WakeLife) wake.RemoveAt(0);
        if (boat.Shift!=default)
            for(int i=0;i<wake.Count;i++) wake[i]=wake[i] with {At=wake[i].At-boat.Shift};
        if (boat.Speed<boat.Cruise*.58f || boat.Impact>0) return;
        if (Time-turned>=2.65f && Math.Abs(boat.Bank)>.16f)
        {
            turned=Time;
            Chain=0;
        }
        if (Time-turned>.42f) return;
        if (wake.Count>0 && Vector2.DistanceSquared(wake[^1].At,boat.Position)<48*48) return;
        float width=48+46*Math.Min(1,Math.Abs(boat.Bank)*2);
        wake.Add(new(boat.Position,Side(boat.Forward)*width,Time));
    }

    bool InWake(Vector2 before,in Pursuer enemy)
    {
        if (enemy.Kind==Beast.Serpent) return false;
        var travel=enemy.At-before;
        float length=Math.Max(.001f,travel.LengthSquared());
        for(int i=wake.Count-1;i>=0;i--)
        {
            var eddy=wake[i];
            if (Time-eddy.Time<.19f) continue;
            var offset=eddy.At-before;
            if (offset.LengthSquared()>300*300) continue;
            float t=Math.Clamp(Vector2.Dot(offset,travel)/length,0,1);
            float radius=eddy.Across.Length()+enemy.Size;
            if ((offset-travel*t).LengthSquared()<radius*radius) return true;
        }
        return false;
    }
}
