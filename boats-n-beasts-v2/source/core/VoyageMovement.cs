using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public bool IsBoosting { get; private set; }
    public Vector2 CurrentFlow { get; private set; }
    public int TreasureCollected { get; private set; }

    void UpdateMovement(float dt, SailInput input)
    {
        var direction = OceanWorld.Unit(input.Move);
        if (Tailwind > 0) Boost = 100;
        if (!input.Boost || Tailwind > 0) BoostExhausted = false;
        bool boosting = input.Boost && !BoostExhausted && (IsBoosting ? Boost > 0 : Boost >= 8) && direction != Vector2.Zero;
        if (direction != Vector2.Zero)
            Heading = ApproachAngle(Heading, MathF.Atan2(direction.Y, direction.X) + MathF.PI / 2, dt * (boosting ? 12 : 10));
        var forward = new Vector2(MathF.Sin(Heading), -MathF.Cos(Heading));
        if (boosting && !IsBoosting)
        {
            Boost = Math.Max(0, Boost - 8);
            Velocity = Vector2.Lerp(Velocity, forward * Speed * 2.05f, .65f);
            Events.Add(new("boostStart", Position));
        }
        Boost = Math.Clamp(Boost + dt * (boosting ? -38 : input.Boost && BoostExhausted ? 0 : 23), 0, 100);
        if (boosting && Boost <= 0) { BoostExhausted = true; boosting = false; }
        IsBoosting = boosting;
        CurrentFlow = World.FlowAt(Position);
        if (Weather == SeaEvent.Storm)
            CurrentFlow = CurrentFlow * 1.65f + new Vector2(MathF.Sin(CombatTime * .6f) * 98, 55);
        // The bow responds first; a short velocity lag lets the stern drift through the turn.
        var wanted = (direction == Vector2.Zero ? Vector2.Zero : forward * Speed * (boosting ? 2.05f : 1)) + CurrentFlow;
        Velocity = Vector2.Lerp(Velocity, wanted, 1 - MathF.Exp(-dt * (direction == Vector2.Zero ? 4.5f : boosting ? 7 : 4)));
        var old = Position;
        float hullRadius = Boat == BoatKind.Cutter ? 30 : 37;
        Position = World.Slide(old, Position + Velocity * dt, hullRadius);
        var bow = forward * 35;
        for (int pass = 0; pass < 2; pass++)
        {
            Position += World.Slide(old + bow, Position + bow, hullRadius) - (Position + bow);
            Position += World.Slide(old - bow, Position - bow, hullRadius) - (Position - bow);
        }
        int sailed = (int)(Distance / 2000);
        Distance += Vector2.Distance(old, Position);
        if (Level is >= 2 and < 5 && sailed < (int)(Distance / 2000)) Xp++;
        float offshore = Vector2.Distance(Position, StartingArea.Spawn);
        if ((int)(offshore / 1800) > (int)(MaxDistance / 1800)) Xp++;
        MaxDistance = Math.Max(MaxDistance, offshore);
        World.Stream(Position);
    }
    void CollectEncounters()
    {
        foreach (var place in World.Places)
        {
            if (place.Kind is not (PlaceKind.Treasure or PlaceKind.Barrel) || World.Depletion.ContainsKey(place.Id)) continue;
            bool barrel = place.Kind == PlaceKind.Barrel;
            if (barrel)
            {
                var forward = new Vector2(MathF.Sin(Heading), -MathF.Cos(Heading));
                var alongHull = Position + forward * Math.Clamp(Vector2.Dot(place.Position - Position, forward), -35, 35);
                if (Vector2.Distance(alongHull, place.Position) > place.Radius + (Boat == BoatKind.Cutter ? 30 : 37)) continue;
            }
            else if (Vector2.Distance(Position, place.Position) > 140) continue;
            if (barrel && Health >= MaxHealth) continue;
            World.Depletion[place.Id] = 1;
            int reward = barrel ? 25 : place.Id == StartingArea.FirstChest.Id ? 4 : 12;
            if (barrel) Heal(reward); else Xp += reward;
            if (!barrel) TreasureCollected++;
            Events.Add(new(barrel ? "barrel" : "treasure", place.Position, reward));
        }
    }
}
