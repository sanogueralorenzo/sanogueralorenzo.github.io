using System.Numerics;
namespace BoatsNBeasts.Core;

public enum VoyageMode { Sailing, Landing, Ashore, Blessing, Returning, Victory, Defeat }
public enum Keepsake { Compass, Bell, Feather }
public enum EnemyKind { Knell, Bloom, Cantor, Quill, Vesper }
public enum WeaponKind { Cannon, Harpoon, Mine, Coil, Undertow, Arcane }
public sealed class Shot
{
    public Vector2 Position, Previous, Velocity, Target;
    public float Damage, Life, Radius, Age, FlightDuration; public bool Hostile;
    public WeaponKind Kind; public int Pierce, Bounces;
    public HashSet<int> Hit = new();
}
public readonly record struct GameEvent(string Kind, Vector2 Position, float Value = 0, Vector2 End = default, float HalfAngle = 0);
public readonly record struct SailInput(Vector2 Move, bool Boost, bool Attack, bool Interact, Vector2? Course = null);
public sealed partial class Voyage
{
    public OceanWorld World { get; }
    public SeedRandom Random;
    public int SilverEarned { get; private set; }
    public (int Silver, float Healing, float Bonus) BeaconReward { get; private set; }
    public VoyageMode Mode { get; private set; } = VoyageMode.Sailing;
    public bool IsActive => Mode is VoyageMode.Sailing or VoyageMode.Ashore or VoyageMode.Landing or VoyageMode.Returning;
    public bool Ended => Mode is VoyageMode.Defeat or VoyageMode.Victory;
    public Vector2 Position, Velocity;
    public float Heading, Health, Boost = 100, Invulnerable, Distance, MaxDistance;
    double elapsed;
    public float CombatTime => (float)elapsed;
    public int Kills;
    public float FireRateMultiplier => (IsBoosting ? 1.65f : 1) + Rigging*.18f;
    public bool BoostExhausted { get; private set; }
    public int Weapon { get; }
    public Keepsake Charm { get; }
    public const float RescueDuration = 3;
    float protectedUntil;
    public bool Rescued => protectedUntil > 0;
    public float CompassGuard => Math.Clamp(protectedUntil - CombatTime, 0, Invulnerable);
    public bool Assist { get; set; }
    public float PulseCooldown { get; private set; }
    public float PulseDelay => PipsBell ? 4 : 6;
    public bool Risky { get; private set; }
    public bool RouteChosen { get; private set; }
    public Blessing Gift { get; private set; }
    public int Stage { get; private set; }
    public int Lit { get; private set; }
    public Shore? Beach { get; private set; }
    public float Transition { get; private set; }
    public float PierProgress => Mode == VoyageMode.Returning ? 1 - Transition : Transition;
    public Vector2 Approach { get; private set; }
    public float ApproachHeading { get; private set; }
    public bool Choosing => Stage == 1 && !RouteChosen;
    public Place Island => Itinerary.Destination(Stage, Risky);
    public Vector2 Dock => Island.Position + Itinerary.Pier;
    bool AtPort(Vector2 point) => Vector2.DistanceSquared(point,Dock) < 275*275;
    public bool InPort => AtPort(Position);
    public Vector2 ChannelMarker => AtPort(Channel) ? Dock : Channel;
    public bool AtBell => Beach is { Clear: true } && Vector2.Distance(Beach.Position, Shore.Beacon) < 130;
    public bool AtPier => Beach != null && Beach.Position.Y > Headlands.Port.Y + 365 && Math.Abs(Beach.Position.X) < 150;
    public bool LitHere => Lit > Stage;
    public bool CanDock => Mode == VoyageMode.Sailing && SeaClear && InPort;
    public bool CanInteractAshore => Mode == VoyageMode.Ashore && Beach is { Flying:false, Searching:false, Riding:false } shore &&
        (shore.Watching || shore.Nearby != Stop.None || AtBell && (!LitHere || shore.Sailcloth) || LitHere && AtPier);
    public const float MaxHealth = 100;
    public const int MealThreshold = 45, MealHealing = 26;
    public float Speed => (Charm == Keepsake.Feather ? 290 : 248) + Rigging * 24;
    public float CoilRadius => 285 * Area;
    public float WhirlpoolRadius => 250 + 34 * (Weapons[4] - 1);
    public float Area => Risky && Stage == 2 ? 1.25f : 1;
    public int ReloadRank => Stage + (Risky && Stage == 2 ? 2 : 0);
    public readonly int[] Weapons = new int[6];
    public readonly float[] Cooldowns = new float[6];
    public readonly List<Enemy> Enemies = new();
    public readonly List<Shot> Shots = new();
    public readonly List<GameEvent> Events = new();
    public int NextEnemyId;
    public int BloomExplosions, BloomBlastHits;
    public int BossBombsThrown, BossExplosions, BossBlastHits;
    public Voyage(uint seed, int weapon, Keepsake charm)
    {
        World = new(seed);
        Random = new(seed ^ 0xa129f);
        Charm = charm;
        Weapon = weapon;
        Weapons[weapon] = 1;
        Health = MaxHealth;
        Position = StartingArea.Spawn;
        Heading = MathF.PI / 2;
        World.Stream(Position);
    }

    public void Tick(float dt, SailInput input)
    {
        dt = Math.Clamp(dt, 0, .05f);
        if (!IsActive) return;
        elapsed += dt;
        Invulnerable = Math.Max(0, Invulnerable - dt);
        if (Mode == VoyageMode.Sailing) Sail(dt, input);
        else if (Mode == VoyageMode.Ashore) Walk(dt, input);
        else CrossPier(dt);
        if (Rations > 0 && Health <= MealThreshold)
        {
            Heal(MealHealing);
            Events.Add(new("ration", Beach?.Position ?? Position, rations.Dequeue()));
        }
        if (Health > 0) return;
        if (Charm == Keepsake.Compass && !Rescued)
        {
            protectedUntil = CombatTime + RescueDuration;
            Health = 35;
            Invulnerable = RescueDuration;
            if (Beach != null) Beach.Invulnerable = RescueDuration;
            Events.Add(new("rescue", Position));
            return;
        }
        Health = 0;
        Mode = VoyageMode.Defeat;
        Events.Add(new("defeat", Position));
    }

    void Walk(float dt, SailInput input)
    {
        var shore = Beach!;
        float damage = shore.DamageTaken;
        int kills = shore.Kills;
        bool seeking = shore.Seeking;
        if (shore.Kettle>0 || shore.Fishing && shore.CastAge<Shore.CastTime) input = input with { Interact=false };
        shore.Tick(dt, input.Move, input.Boost, input.Attack, input.Interact && CanInteractAshore);
        if (shore.Kettle>0)
        {
            shore.TeaWager(dt);
            if (shore.WonWager) SilverEarned++;
        }
        World.Stream(Island.Position + shore.Position);
        Kills += shore.Kills - kills;
        if (seeking && !shore.Seeking) Heal(14);
        if (Invulnerable <= 0) Health -= (shore.DamageTaken - damage) * (Assist ? .5f : 1);
        if (shore.Searching)
        {
            if (shore.Search(dt,input)) Treasure(shore);
            return;
        }
        if (Health <= 0 || !input.Interact || shore.Flying) return;
        var stop = shore.Nearby;
        if (stop != Stop.None)
        {
            Visit(shore,stop);
            if (shore.Watching) shore.StandStill(input.Move);
        }
        else if (AtBell && !LitHere)
        {
            Lit++;
            shore.BeaconLit = true;
            int silver = Stage == 1 && Risky ? 5 : 3;
            SilverEarned += silver;
            Events.Add(new("bell", Shore.Beacon));
            Mode = Stage == 2 ? VoyageMode.Victory : VoyageMode.Blessing;
            if (Mode == VoyageMode.Blessing)
            {
                int healing = Stage == 1 && !Risky ? 45 : 20;
                float restored = Heal(healing + (Charm == Keepsake.Bell ? 15 : 0));
                BeaconReward = (silver, restored, Math.Max(0,restored-healing));
            }
        }
        else if (AtBell && shore.Sailcloth) shore.TakeFlight(true);
        else if (LitHere && AtPier)
        {
            Transition = 0;
            Mode = VoyageMode.Returning;
            Events.Add(new("dock", Position));
        }
    }

    public void Choose(Blessing gift)
    {
        if (Mode != VoyageMode.Blessing || gift is not (Blessing.Storm or Blessing.Tide or Blessing.Ember) || Gift.HasFlag(gift)) return;
        Gift |= gift;
        Mode = VoyageMode.Ashore;
    }

    void CrossPier(float dt)
    {
        bool landing = Mode == VoyageMode.Landing;
        Transition = Math.Min(1, Transition + dt / (landing ? 1.55f : 1.75f));
        float t = Math.Min(1, PierProgress / .4f);
        t *= t * (3 - 2 * t);
        if (landing)
        {
            var target = Vector2.Lerp(Approach, Dock, t);
            float across = Math.Clamp((Dock.X - Approach.X - 60) / 140, 0, 1);
            target += Vector2.UnitY * (MathF.Sin(MathF.PI * t) * 178 * across);
            Heading = ApproachHeading * (1 - t);
            Position = t == 1 ? Dock : SlideHull(Position, target, new(MathF.Sin(Heading), -MathF.Cos(Heading)));
        }
        else Heading = MathF.PI * (1 - t);
        if (Transition < 1) return;
        if (landing)
        {
            Mode = VoyageMode.Ashore;
            Invulnerable = Beach!.Invulnerable = 1.25f;
            if (Stage == 2) Heal(25);
        }
        else
        {
            Stage++;
            Weapons[Weapon]++;
            if (Stage==2) BrineTow = 0;
            Beach = null;
            Mode = VoyageMode.Sailing;
            Heading = MathF.PI;
            BoostExhausted = false;
            PulseCooldown = 0;
            Boost = 100;
            ResetWaves();
        }
    }
}
