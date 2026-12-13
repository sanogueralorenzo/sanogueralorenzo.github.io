using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public bool Tailwind { get; private set; }
    float veilUntil;
    public const float TowDuration = 2;
    public float BrineTow { get; private set; }

    public void SpotBrine()
    {
        if (Stage!=0 || BrineTow>0 || Beach is not { LookingBack:true }) return;
        BrineTow = TowDuration;
        Events.Add(new("brine",Beach.Position));
    }

    public float VeilGuard => Math.Clamp(veilUntil - CombatTime,0,Invulnerable);
    public bool IsBoosting { get; private set; }
    public Vector2 CurrentFlow { get; private set; }
    public int BoostStarts { get; private set; }
    public int TreasureCollected { get; private set; }
    public int BarrelsBroken { get; private set; }
    public float CurrentRideTime { get; private set; }

    public bool CanBoost => !BoostExhausted && (IsBoosting ? Boost > 0 : Boost >= 8);

    void UpdateMovement(float dt, SailInput input)
    {
        var direction = OceanWorld.Unit(input.Move);
        if (!input.Boost) BoostExhausted = false;
        bool boosting = input.Boost && CanBoost && direction != Vector2.Zero;
        if (direction != Vector2.Zero)
            Heading = ApproachAngle(Heading, MathF.Atan2(direction.Y, direction.X) + MathF.PI / 2, dt * (boosting ? 12 : 10));
        var forward = new Vector2(MathF.Sin(Heading), -MathF.Cos(Heading));
        if (boosting && !IsBoosting)
        {
            float protection = Veil ? .44f : .22f;
            Invulnerable = Math.Max(Invulnerable, protection);
            if (Veil) veilUntil = CombatTime + protection;
            if (BrineTow<=0) Boost = Math.Max(0, Boost - 8);
            Velocity = Vector2.Lerp(Velocity, direction * Speed * 2.05f, .75f);
            BoostStarts++; Events.Add(new("boostStart", Position));
        }
        float recovery = VeilGuard > 0 ? 0 : 23;
        float paid = dt-BrineTow;
        if (paid<.0001f) paid = 0;
        if (BrineTow>0 && (boosting || BrineTow<TowDuration))
        {
            BrineTow -= dt;
            if (BrineTow<.0001f) BrineTow = 0;
        }
        Boost = Math.Clamp(Boost + (boosting ? paid * (Tailwind ? -28 : -38) : dt * recovery), 0, 100);
        if (boosting && Boost <= 0) { BoostExhausted = true; boosting = false; }
        IsBoosting = boosting;
        CurrentFlow = World.FlowAt(Position);
        if (CurrentFlow.LengthSquared() > 100) CurrentRideTime += dt;
        var wanted = (boosting ? direction * Speed * 2.05f : forward * (Speed * Math.Min(1, input.Move.Length()))) + CurrentFlow;
        Velocity = Vector2.Lerp(Velocity, wanted, 1 - MathF.Exp(-dt * (direction == Vector2.Zero ? 4.5f : boosting ? 7 : 4)));
        var old = Position;
        Position = SlideHull(old, Position + Velocity * dt, forward);
        float travel = Vector2.Distance(old, Position);
        if (travel < Speed*dt*.05f && travel < Velocity.Length()*dt*.5f) Velocity = (Position-old)/dt;
        Distance += travel; MaxDistance = Math.Max(MaxDistance, Position.Length());
        World.Stream(Position);
        foreach (var p in World.Places) if (Vector2.Distance(Position, p.Position) < 680) World.Discovered.Add(p.Id);

    }
    Vector2 SlideHull(Vector2 old, Vector2 target, Vector2 forward)
    {
        const float hullRadius = 30;
        var position = World.Slide(old, target, hullRadius);
        var bow = forward * 35;
        for (int pass = 0; pass < 2; pass++)
        {
            position += World.Slide(old + bow, position + bow, hullRadius) - (position + bow);
            position += World.Slide(old - bow, position - bow, hullRadius) - (position - bow);
        }
        return position;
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
                if (Vector2.Distance(alongHull, place.Position) > place.Radius + 30) continue;
            }
            else if (Vector2.Distance(Position, place.Position) > 140) continue;
            if (barrel && Health >= MaxHealth) continue;
            World.Depletion[place.Id] = 1;
            int reward = barrel ? 25 : 2;
            if (barrel)
            {
                Heal(reward);
                BarrelsBroken++;
            }
            else
            {
                SilverEarned += reward;
                TreasureCollected++;
                if (PulseCooldown > 0)
                {
                    PulseCooldown = 0;
                    Events.Add(new("recharged", Position));
                }
            }
            Events.Add(new(barrel ? "barrel" : "treasure", place.Position, reward));
        }
    }
}
