using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Survival
{
    public const float BreachTime=.96f, StrikeDuration=.59f, DiveTime=1.15f;
    public const float KrakenRadius=286, ArmRadius=188;
    const float SecondWarning=BreachTime+StrikeDuration+.08f;
    public bool DoubleStrike=>followUp>0;
    float nextBreach=270,followUp;
    int breaches;

    Maneuver Kraken(Sailing boat)
    {
        if (Remaining<=BreachTime+StrikeDuration) return Maneuver.None;
        bool arm=followUp>0 && Time>=followUp;
        if (!arm && Time<nextBreach) return Maneuver.None;
        followUp=0;
        var forward=boat.Forward;
        float distance=Math.Clamp(boat.Speed*1.06f,540,1220);
        float turn=rng.Index(2)==0 ? -1 : 1;
        var kind=arm?Beast.Tentacle:Beast.Kraken;
        ReadOnlySpan<float> angles=arm ? [.17f,-.17f] : [0,.38f,-.38f,.85f,-.85f];
        foreach(float angle in angles)
        {
            var aim=forward*MathF.Cos(angle)+Side(forward)*(turn*MathF.Sin(angle));
            var at=boat.Position+aim*distance;
            if (Blocked(boat.World,at,(arm?ArmRadius:KrakenRadius)+70)) continue;
            if (!Add(boat,kind,at,-aim,0)) break;
            if (!arm)
            {
                nextBreach=Time+(Remaining>15?5.4f:3.8f);
                if (++breaches%2==0 && Remaining>2*SecondWarning) followUp=Time+SecondWarning;
            }
            return Maneuver.Rumble;
        }
        if (!arm) nextBreach=Time+.25f;
        return Maneuver.None;
    }
}
