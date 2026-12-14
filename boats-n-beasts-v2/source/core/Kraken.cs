using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Survival
{
    public const float BreachTime=.96f, KrakenRadius=286, StrikeDuration=.59f, DiveTime=1.15f;
    float nextBreach=270;

    Maneuver SummonKraken(Sailing boat)
    {
        var forward=boat.Forward;
        float distance=Math.Clamp(boat.Speed*1.06f,540,1290);
        float turn=rng.Index(2)==0 ? -1 : 1;
        for(int i=0;i<5;i++)
        {
            float angle=i switch { 0=>0, 1=>.38f, 2=>-.38f, 3=>.85f, _=>-.85f }*turn;
            var aim=forward*MathF.Cos(angle)+Side(forward)*MathF.Sin(angle);
            var at=boat.Position+aim*distance;
            if (Blocked(boat.World,at,KrakenRadius+70)) continue;
            if (!Add(boat,Beast.Kraken,at,-aim,0)) break;
            nextBreach=Time+(Remaining>15?5.4f:3.8f);
            return Maneuver.Rumble;
        }
        nextBreach=Time+.25f;
        return Maneuver.None;
    }
}
