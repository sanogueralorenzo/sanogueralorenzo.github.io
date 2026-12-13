using System.Numerics;
namespace BoatsNBeasts.Core;

public enum VoyageMode { Sailing, Draft, Anchorage, Returned, Sunk }
public readonly record struct GameEvent(string Kind, Vector2 Position, int Value = 0, Vector2[]? Loop = null);

public sealed partial class Voyage
{
    public readonly OceanWorld World;
    public readonly BoatKind Boat;
    public readonly Wake Wake = new();
    public readonly List<GameEvent> Events = new();
    public readonly HashSet<Charm> Charms = new();
    public readonly List<Charm> Choices = new();
    public readonly List<Vector2> Pearls = new();
    public Vector2 Position { get; private set; } = StartingArea.Spawn;
    public Vector2 Velocity { get; private set; }
    public float Heading { get; private set; } = MathF.PI;
    public VoyageMode Mode { get; private set; }
    public int Tide { get; private set; } = 1;
    public int Score { get; private set; }
    public int Cargo { get; private set; }
    public int Hull { get; private set; }
    public int Finishes { get; private set; }
    public int Hauls { get; private set; }
    public int Biggest { get; private set; }
    public const int ShrinePearls = 5;
    public int Lit { get; private set; }
    public int Stolen { get; private set; }
    public int Chain { get; private set; }
    public int Peak { get; private set; }
    public float ChainLeft { get; private set; }
    public float Shield { get; private set; }
    public float Dash { get; private set; }
    public float Cooldown { get; private set; }
    public float Gold { get; private set; }
    public bool Plated { get; private set; }
    public string Loss { get; private set; } = "";
    public int Target => Tide switch { 1 => 16, 2 => 29, _ => 43 };
    public string Sea => Tide switch { 1 => "Sunlit Bay", 2 => "Ghostwater", _ => "Storm Crown" };
    public string Guardian => Tide switch { 1 => "Red Admiral", 2 => "The Wraith", _ => "Crownclaw" };
    public int Capacity => (Boat == BoatKind.Trawler ? 5 : Boat == BoatKind.Mage ? 3 : 4) + (Has(Charm.Heart) ? 1 : 0);
    public float Reach => (Boat == BoatKind.Trawler ? 2700 : 2150) + (Has(Charm.Spool) ? 850 : 0);
    public float Margin => (Boat == BoatKind.Trawler ? 65 : 36) + (Has(Charm.Magnet) ? 80 : 0);
    public float ChainWindow => (Boat == BoatKind.Mage ? 14 : 10) + (Has(Charm.Hourglass) ? 6 : 0);
    public const float GoldDuration = 3.25f;
    public float DashDelay => Has(Charm.Wings) ? 2.1f : 4;
    public float Speed => Boat switch { BoatKind.Cutter => 322, BoatKind.Trawler => 262, _ => 304 };
    public bool Safe => Shield > 0 || Gold > 0 || Dash > 0;
    public int Multiplier => Math.Clamp(Chain, 1, Boat == BoatKind.Mage ? 6 : 4);
    SeedRandom rng, charms;
    float transition;
    VoyageMode pending;
    public bool Sailing => Mode == VoyageMode.Sailing && transition <= 0;
    bool Has(Charm charm) => Charms.Contains(charm);
    public Voyage(uint seed, BoatKind boat)
    {
        World = new(seed);
        World.Stream(Position);
        Boat = boat;
        rng = new(seed);
        charms = new(seed ^ 0x8df72u);
        Hull = Capacity;
        Wake.Reset(Position);
        Shoal(First, true);
    }
    void Settle(VoyageMode mode)
    {
        transition = .82f;
        pending = mode;
    }
    void Draft()
    {
        Choices.Clear();
        void Offer(params Charm[] group)
        {
            var pool = group.Where(c => !Has(c)).ToArray();
            Choices.Add(pool[charms.Index(pool.Length)]);
        }
        Offer(Charm.Heart, Charm.Shell, Charm.Surge);
        Offer(Charm.Magnet, Charm.Spool, Charm.Wings);
        Offer(Charm.Fortune, Charm.Hourglass, Charm.Twin);
        Mode = VoyageMode.Draft;
    }
    public void Choose(int slot)
    {
        if (Mode != VoyageMode.Draft || slot < 0 || slot >= Choices.Count) return;
        Charms.Add(Choices[slot]);
        if (Choices[slot] == Charm.Heart) Hull = Math.Min(Capacity, Hull + 2);
        Plated = Has(Charm.Shell);
        Shield = 2;
        Mode = VoyageMode.Sailing;
        if (Cargo >= Target) Summon();
        else Refill();
    }
    public void Bank()
    {
        if (Mode == VoyageMode.Anchorage) Mode = VoyageMode.Returned;
    }
    public void Risk()
    {
        if (Mode != VoyageMode.Anchorage || Tide >= 3) return;
        Tide++;
        Position = StartingArea.Departure(Tide);
        World.Stream(Position);
        Velocity = Vector2.Zero;
        Heading = MathF.PI;
        Cargo = Chain = 0;
        Dash = Cooldown = Gold = ChainLeft = 0;
        Hull = Math.Min(Capacity, Hull + 1);
        Wake.Reset(Position);
        Draft();
    }
    public void Tick(float dt, Vector2 steer, bool dash)
    {
        if (Mode != VoyageMode.Sailing) return;
        if (transition > 0)
        {
            transition -= dt;
            if (transition <= 0)
            {
                if (pending == VoyageMode.Draft) Draft();
                else Mode = pending;
            }
            return;
        }
        Shield = Math.Max(0, Shield - dt);
        Gold = Math.Max(0, Gold - dt);
        Dash = Math.Max(0, Dash - dt);
        Cooldown = Math.Max(0, Cooldown - dt);
        if (dash && Cooldown == 0)
        {
            Dash = .58f;
            Cooldown = DashDelay;
            Events.Add(new("dash", Position));
        }
        ChainLeft = Math.Max(0, ChainLeft - dt);
        if (ChainLeft <= 0) Chain = 0;
        var target = OceanWorld.Unit(steer) * Speed * (Dash > 0 ? 1.86f : Gold > 0 ? 1.15f : 1);
        Velocity = Vector2.Lerp(Velocity, target, 1 - MathF.Exp(-dt * (steer == default ? 14 : 10)));
        if (Velocity.LengthSquared() > 100)
        {
            float angle = MathF.Atan2(Velocity.X, -Velocity.Y) - Heading;
            Heading += MathF.Atan2(MathF.Sin(angle), MathF.Cos(angle)) * (1 - MathF.Exp(-dt * 16));
        }
        Position = World.Slide(Position + (Velocity + World.FlowAt(Position)) * dt, 36);
        World.Stream(Position);
        Explore(dt);
        if (!Sailing) return;
        if (Wake.Extend(Position, Reach, Speed * .89f) is { } loop) Haul(loop);
        if (Sailing) Encounter(dt);
    }
    void Explore(float dt)
    {
        foreach (var place in World.Places)
        {
            float distance = Vector2.Distance(place.Position, Position);
            if (place.Kind == PlaceKind.Whirlpool && distance < place.Radius)
            {
                Position += OceanWorld.Unit(place.Position - Position) * dt * 120;
                if (distance < 86) Hurt("Whirlpool");
            }
            if (place.Kind is not (PlaceKind.Barrel or PlaceKind.Treasure) || World.Depletion.Contains(place.Id)) continue;
            if (distance > (place.Kind == PlaceKind.Barrel ? 82 : 125)) continue;
            World.Depletion.Add(place.Id);
            Hull = Math.Min(Capacity, Hull + 1);
            int bonus = place.Kind == PlaceKind.Treasure ? 250 : 50;
            Score += bonus;
            Events.Add(new("treasure", place.Position, bonus));
        }
    }
    void Hurt(string cause)
    {
        if (Safe || !Sailing) return;
        Shield = 1.65f;
        if (Plated)
        {
            Plated = false;
            Events.Add(new("block", Position));
            return;
        }
        Chain = 0;
        ChainLeft = 0;
        Events.Add(new("hurt", Position));
        if (--Hull > 0) return;
        Loss = cause;
        Settle(VoyageMode.Sunk);
    }
    int Value(int pearls, int beasts, bool boss) => pearls + beasts * (Has(Charm.Twin) ? 4 : 2) + (boss ? 5 : 0);
    public int Estimate(Vector2[] loop)
    {
        int pearls = Pearls.Count(p => Wake.Contains(loop, p, Margin));
        int beasts = Enemies.Count(e => e != Boss && Wake.Contains(loop, e.Position, Margin + e.Radius));
        return Value(pearls, beasts, CaughtBoss(loop)) + ShrinePearls * World.Places.Count(p => EnclosesShrine(loop, p));
    }
    public bool Unlit(Place p) => p.Shrine && !World.Depletion.Contains(p.Id);
    bool EnclosesShrine(Vector2[] loop, Place p) => Unlit(p) && Wake.Contains(loop, p.Position, 0);
    bool CaughtBoss(Vector2[] loop) => Boss is { } boss && Wake.Contains(loop, boss.Position, Margin + boss.Radius);
    void Haul(Vector2[] loop)
    {
        int pearls = 0;
        for (int i = Pearls.Count - 1; i >= 0; --i)
        {
            if (!Wake.Contains(loop, Pearls[i], Margin)) continue;
            Events.Add(new("pearl", Pearls[i]));
            Pearls.RemoveAt(i);
            pearls++;
        }
        int beasts = 0;
        bool caughtBoss = CaughtBoss(loop);
        foreach (var enemy in Enemies.ToArray())
        {
            if (enemy == Boss || !Wake.Contains(loop, enemy.Position, Margin + enemy.Radius)) continue;
            Events.Add(new("splash", enemy.Position));
            Enemies.Remove(enemy);
            beasts++;
        }
        int haul = Value(pearls, beasts, caughtBoss);
        foreach (var p in World.Places)
        {
            if (!EnclosesShrine(loop, p)) continue;
            World.Depletion.Add(p.Id);
            Lit++;
            Hull = Math.Min(Capacity, Hull + 1);
            haul += ShrinePearls;
            Events.Add(new("lantern", p.Position, ShrinePearls));
        }
        if (haul > 0)
        {
            int stolen = Dangers.RemoveAll(d => Wake.Contains(loop, d.Position, Margin));
            if (stolen > 0)
            {
                Stolen += stolen;
                haul += 2 * stolen;
                Events.Add(new("steal", Position, stolen));
            }
        }
        Events.Add(new("net", Position, haul, loop));
        if (haul == 0) return;
        Hauls++;
        Biggest = Math.Max(Biggest, haul);
        Cargo += haul;
        Peak = Math.Max(Peak, ++Chain);
        ChainLeft = ChainWindow;
        int gain = (10 * haul + 5 * haul * (haul - 1)) * Multiplier;
        if (Has(Charm.Fortune)) gain += gain / 2;
        if (Dash > 0)
        {
            Finishes++;
            gain *= 2;
        }
        Score += gain;
        Events.Add(new(Dash > 0 ? "finish" : "haul", Position, gain));
        Cooldown = 0;
        if (Chain % (Has(Charm.Surge) ? 2 : 3) == 0)
        {
            Gold = GoldDuration;
            Events.Add(new("gold", Position));
        }
        if (Has(Charm.Shell) && haul >= 7) Plated = true;
        if (caughtBoss) PullBoss();
        else if (Hauls == 1) Settle(VoyageMode.Draft);
        else if (Cargo >= Target && Boss == null) Summon();
    }
}
