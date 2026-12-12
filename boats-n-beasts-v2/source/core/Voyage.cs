using System.Numerics;
namespace BoatsNBeasts.Core;

public enum VoyageMode { Sailing, Upgrade, Paused, Defeat, Victory }
public enum BoatKind { Cutter, Trawler, Mage }
public enum EnemyKind { Crab, Puffer, Serpent, Ray, Leviathan }
public enum WeaponKind { Cannon, Harpoon, Mine, Coil, Undertow, Arcane }
public sealed class Enemy
{
    public Role Role;
    public int Id; public EnemyKind Kind; public Vector2 Position, Direction;
    public float Health, MaxHealth, Time, AttackClock, Telegraph, Dash, HitFlash, Pull, Fuse;
    public float SpeedMultiplier = 1, Shell;
    public int Phase;
    public const float PufferFuseDuration = 1.05f, PufferTriggerRadius = 125, PufferBlastRadius = 155;
    public const float EmergenceDuration = .45f;
    public bool Emerging => Time < EmergenceDuration;
    public float Radius => Role == Role.Admiral ? 55 : Role == Role.Guard ? 40 : Kind == EnemyKind.Leviathan ? 74 : Kind == EnemyKind.Serpent ? 31 : 27;
    public float SwimSpeed => (Kind == EnemyKind.Crab ? 83 : Kind == EnemyKind.Puffer ? 105
        : Kind == EnemyKind.Serpent ? 111 : Kind == EnemyKind.Ray ? 135 : 73) * SpeedMultiplier;
}
public sealed class Shot
{
    public Vector2 Position, Previous, Velocity, Target;
    public float Damage, Life, Radius, Age, FlightDuration; public bool Hostile;
    public WeaponKind Kind; public int Pierce, Bounces;
    public HashSet<int> Hit = new();
}
public readonly record struct GameEvent(string Kind, Vector2 Position, float Value = 0, Vector2 End = default, string Message = "");
public readonly record struct SailInput(Vector2 Move, bool Boost, bool Ability = false);
public sealed partial class Voyage
{
    public OceanWorld World { get; }
    public SeedRandom Random;
    SeedRandom buildRandom;
    SeedRandom silverRandom;
    public int SilverEarned { get; private set; }
    public float NextSilverTime { get; private set; }
    float SilverInterval() => 30 + silverRandom.Unit() * 20;
    public SpawnDirector Director { get; } = new();
    public VoyageMode Mode = VoyageMode.Sailing;
    public bool IsActive => Mode == VoyageMode.Sailing;
    public BoatKind Boat { get; }
    public Vector2 Position, Velocity;
    public float Heading, Health, Boost = 100, CombatTime, Invulnerable, Distance, MaxDistance;
    public int Kills, Level = 1, Xp, HullRank, EngineRank, ReloadRank, AreaRank;
    public float AbilityCharge;
    public float FireRateMultiplier => (Overdrive > 0 ? 2.6f : Boat == BoatKind.Cutter && IsBoosting ? 1.65f : 1) *
        (1 + .08f * Crew) * (Rally > 0 ? 1.35f : 1);
    public readonly List<int> UpgradeChoices = new();
    public bool BossSpawned, BossSlain;
    public bool FightingBoss => BossSpawned && !BossSlain;
    public bool BoostExhausted { get; private set; }
    public const int WeaponSlots = 2;
    public int WeaponCount => Weapons.Count(rank => rank > 0);
    public readonly int[] Weapons = new int[6];
    public readonly float[] Cooldowns = new float[6];
    public readonly List<Enemy> Enemies = new();
    public readonly List<Shot> Shots = new();
    public readonly List<GameEvent> Events = new();
    public int BeastsSeen { get; private set; }
    int NextEnemyId;
    public BoatSpec Spec => BoatSpec.For(Boat);
    public float MaxHealth => Spec.Hull + HullRank * 25;
    public float Speed => Spec.Speed * (1 + EngineRank * .1f);
    public int PendingUpgrades { get; private set; }
    public float WhirlpoolRadius => (182 + Math.Max(0, Weapons[4] - 1) * 30) * Area;
    public int NextXp => Level switch { 1 => 4, 2 => 8, 3 => 12, _ => 7 + Level * 3 };
    public float Area => 1 + AreaRank * .15f;
    public Voyage(uint seed, BoatKind boat, Supply supply = Supply.None, int rerolls = 0)
    {
        World = new(seed); Random = new(seed ^ 0xa129f); buildRandom = new(seed ^ 0x77291); Boat = boat; Health = MaxHealth;
        silverRandom = new(seed ^ 0xfaa79);
        Rerolls = rerolls;
        if (supply == Supply.Chart) ChartTime = 90;
        if (supply == Supply.Wind) Tailwind = 60;
        if (supply == Supply.Crew) Crew = 1;
        Weapons[boat == BoatKind.Cutter ? 0 : boat == BoatKind.Trawler ? 4 : 5] = 1;
        NextSilverTime = SilverInterval();
        Position = StartingArea.Spawn;
        Heading = MathF.PI;
        World.Stream(Position);
    }
    public void Tick(float dt, SailInput input)
    {
        dt = Math.Clamp(dt, 0, .05f);
        if (!IsActive) return;
        CombatTime += dt; Invulnerable = Math.Max(0, Invulnerable - dt);
        AbilityCooldown = Math.Max(0, AbilityCooldown - dt);
        Ward = Math.Max(0, Ward - dt);
        Overdrive = Math.Max(0, Overdrive - dt);
        if (input.Ability) Activate();
        UpdateMovement(dt, input);
        Explore(dt);
        UpdateEvents(dt);
        CollectEncounters();
        int spawn = Director.Tick(dt, CombatTime, Enemies.Count(e => e.Kind != EnemyKind.Leviathan), BossSpawned || Weather == SeaEvent.Admiral);
        if (!BossSlain && spawn > 0 && Spawn())
        {
            var newcomer = Enemies[^1];
            if (Weather == SeaEvent.Ghosts && Random.Unit() < .4f)
            {
                newcomer.Role = Role.Phantom;
                newcomer.SpeedMultiplier *= 1.25f;
            }
            else if (!BossSpawned && CombatTime > 180 && NextEnemyId % 11 == 0)
            {
                newcomer.Role = Role.Armored;
                newcomer.Health = newcomer.MaxHealth *= 2.4f;
                newcomer.SpeedMultiplier *= 1.32f;
            }
        }
        if (CombatTime >= SpawnDirector.BossArrivalSeconds && !BossSpawned)
        {
            if (Spawn(EnemyKind.Leviathan))
            {
                BossSpawned = true;
                Boost = 100;
                AbilityCooldown = 0;
                Heal(30);
                foreach (var escort in Enemies.Where(e => e.Kind != EnemyKind.Leviathan && e.Health > 0).OrderBy(e => Vector2.DistanceSquared(e.Position, Position)).Skip(SpawnDirector.BossEscortCount)) escort.Health = 0;
                Events.Add(new("boss", Enemies[^1].Position));
            }
        }
        UpdateAbility(dt);
        UpdateEnemies(dt);
        if (Health > 0 && IsActive)
        {
            UpdateWeapons(dt);
            UpdateShots(dt);
        }
        Enemies.RemoveAll(e => e.Health <= 0 || (e.Kind != EnemyKind.Leviathan && e.Role != Role.Admiral && Vector2.DistanceSquared(e.Position, Position) > 1600 * 1600));
        Shots.RemoveAll(s => s.Life <= 0);
        if (Mode == VoyageMode.Victory) return;
        if (Health <= 0) { Health = 0; Mode = VoyageMode.Defeat; Events.Add(new("defeat", Position)); }
        else
        {
            while (Xp >= NextXp) { Xp -= NextXp; Level++; PendingUpgrades++; Events.Add(new("level", Position)); }
            if (PendingUpgrades > 0) PrepareNextUpgrade();
        }
    }
    static float ApproachAngle(float from, float to, float amount) => from + MathF.Atan2(MathF.Sin(to - from), MathF.Cos(to - from)) * Math.Min(1, amount);
    bool Spawn(EnemyKind? forced = null)
    {
        if (Enemies.Count >= 80) return false;
        var kind = forced ?? Director.Kind(CombatTime, Random.Unit());
        Vector2 p = default;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float angle = Random.Range(0, MathF.Tau);
            if (forced == null && CombatTime > 60 && attempt == 0 && Velocity.LengthSquared() > 10000 && NextEnemyId % 3 == 0)
                angle = MathF.Atan2(Velocity.Y, Velocity.X) + Random.Range(-.60f, .60f);
            p = Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Random.Range(760, 940);
            if (World.IsWater(p, 80)) break;
            if (attempt == 19) return false;
        }
        float hp = kind == EnemyKind.Leviathan ? 2050 : kind == EnemyKind.Crab ? 27 : kind == EnemyKind.Puffer ? 38 : kind == EnemyKind.Ray ? 43 : 52;
        if (kind != EnemyKind.Leviathan) hp *= 1 + .75f * Math.Clamp((CombatTime - 120) / 810, 0, 1);
        BeastsSeen |= 1 << (int)kind;
        Enemies.Add(new() { Id = ++NextEnemyId, Kind = kind, Position = p, Health = hp, MaxHealth = hp, AttackClock = Random.Range(1, 3), SpeedMultiplier = Random.Range(.85f, 1.4f) });
        return true;
    }
    void UpdateEnemies(float dt)
    {
        // Pairwise separation keeps nearby silhouettes legible.
        foreach (var e in Enemies)
        {
            if (e.Health <= 0) continue;
            e.Time += dt;
            if (e.Emerging) continue;
            e.Shell = Math.Max(0, e.Shell - dt);
            e.AttackClock -= dt; e.HitFlash = Math.Max(0, e.HitFlash - dt);
            Vector2 d = Position - e.Position; float distance = d.Length(); Vector2 dir = OceanWorld.Unit(d, Vector2.UnitY);
            float speed = e.SwimSpeed;
            Vector2 motion = dir;
            if (e.Kind == EnemyKind.Puffer)
            {
                // Once armed, hold still and commit to the blast; sailing away avoids it.
                if (e.Fuse > 0)
                {
                    e.Fuse = Math.Max(0, e.Fuse - dt);
                    if (e.Fuse <= 0)
                    {
                        e.Health = 0;
                        Events.Add(new("pufferExplosion", e.Position, Enemy.PufferBlastRadius));
                        if (distance < Enemy.PufferBlastRadius + 23)
                            DamagePlayer(22);
                    }
                    continue;
                }
                else if (distance <= Enemy.PufferTriggerRadius)
                {
                    e.Fuse = Enemy.PufferFuseDuration;
                    continue;
                }
            }
            if (e.Kind == EnemyKind.Serpent)
            {
                if (e.AttackClock <= 0 && e.Dash <= 0) { e.Telegraph = .85f; e.Direction = dir; e.AttackClock = 4.3f; }
                if (e.Telegraph > 0) { e.Telegraph -= dt; motion *= .1f; if (e.Telegraph <= 0) e.Dash = .7f; }
                if (e.Dash > 0) { e.Dash -= dt; motion = e.Direction; speed *= 3.4f; }
            }
            if (e.Kind == EnemyKind.Ray)
            {
                // Weave toward the boat and attack by contact, never by firing.
                var side = new Vector2(-dir.Y, dir.X);
                motion = OceanWorld.Unit(dir + side * (.4f * MathF.Sin(e.Time * 2 + e.Id)));
            }
            if (e.Role == Role.Migrant) motion = e.Direction;
            if (e.Role == Role.Golden) motion = -dir;
            if (e.Kind == EnemyKind.Leviathan || e.Role == Role.Admiral)
            {
                if (distance > 1200) e.Position = World.Slide(Position, Position - dir * 1000, e.Radius);
                if (e.AttackClock <= 0)
                {
                    ThrowBossBombs(e);
                    e.AttackClock = e.Role == Role.Admiral ? 4.5f : 4.1f - e.Phase * .6f;
                }
                if (distance < 220) motion *= .2f;
            }
            foreach (var other in Enemies)
            {
                if (other == e || other.Health <= 0) continue;
                var sep = e.Position - other.Position; float len = sep.Length();
                if (len > .1f && len < e.Radius + other.Radius) motion += sep / len * .65f;
            }
            if (e.Pull > 0)
            {
                e.Pull = Math.Max(0, e.Pull - dt);
                if (distance > 110) motion += dir * ((320 + (Weapons[1] - 1) * 160) / speed) * (e.Kind == EnemyKind.Leviathan ? .25f : 1);
            }
            motion = World.Avoid(e.Position, motion, e.Radius, e.Id);
            e.Position = World.Slide(e.Position, e.Position + motion * speed * dt, e.Radius);
            if (e.Kind != EnemyKind.Puffer && distance < e.Radius + 23) DamagePlayer(e.Kind == EnemyKind.Leviathan ? 24 : 11);
        }
    }
    void ThrowBossBombs(Enemy boss)
    {
        var center = Position;
        int count = boss.Role == Role.Admiral ? 1 : 3 + boss.Phase;
        float phase = Random.Range(0, MathF.Tau);
        for (int i = 0; i < count && Shots.Count < 360; i++)
        {
            var target = center;
            if (i > 0)
            {
                float angle = phase + (i - 1) * MathF.Tau / (count - 1);
                target += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Random.Range(150, 240);
                if (!World.IsWater(target, 20)) continue;
            }
            float flight = 1.25f + i * .18f;
            Shots.Add(new() { Hostile = true, Position = boss.Position, Previous = boss.Position,
                Target = target, Velocity = (target - boss.Position) / flight, FlightDuration = flight,
                Damage = boss.Role == Role.Admiral ? 22 : 30, Life = flight, Radius = 140 });
        }
    }
    void DamagePlayer(float damage)
    {
        if (Invulnerable > 0 || !IsActive) return;
        Health -= damage; Invulnerable = .8f; Events.Add(new("hurt", Position, damage));
    }
    void Hit(Enemy e, float damage)
    {
        if (e.Health <= 0 || e.Shell > 0 || Health <= 0) return;
        if (e.Kind == EnemyKind.Leviathan)
        {
            damage *= .65f;
            float threshold = e.MaxHealth * (2 - e.Phase) / 3;
            if (e.Phase < 2 && e.Health - damage <= threshold)
            {
                e.Health = threshold;
                e.Shell = 4;
                e.AttackClock = .1f;
                e.Phase++;
                Notice("Shell closed  ·  dodge the barrage");
                Events.Add(new("thunder", e.Position));
                return;
            }
        }
        e.Health -= damage; e.HitFlash = .12f; Events.Add(new("hit", e.Position, damage));
        if (e.Health > 0) return;
        Kills++; Xp += e.Kind == EnemyKind.Leviathan ? 25 : 1;
        switch (e.Role)
        {
            case Role.Admiral:
                AdmiralSlain = true;
                Xp += 28; Earn(5);
                Notice("Red Admiral defeated  ·  +5 silver");
                break;
            case Role.Guard:
                Xp += 17; Earn(2);
                Notice("Cave treasure  ·  +18 XP and 2 silver");
                Events.Add(new("treasure", e.Position, 18));
                break;
            case Role.Golden:
                Xp += 24; Earn(4);
                Notice("Golden quarry  ·  +25 XP and 4 silver");
                break;
            case Role.Phantom: case Role.Armored: Xp += 2; break;
        }
        if (CombatTime >= NextSilverTime)
        {
            Earn(1);
            NextSilverTime = CombatTime + SilverInterval();
        }
        Events.Add(new("kill", e.Position, e.Kind == EnemyKind.Leviathan ? 2 : 1));
        if (e.Kind == EnemyKind.Leviathan)
        {
            Earn(10); BossSlain = true; Mode = VoyageMode.Victory;
            // Mark dead/expired rather than mutate lists being traversed by the current attack.
            foreach (var other in Enemies) other.Health = 0;
            foreach (var shot in Shots) shot.Life = 0;
            Events.Add(new("victory", Position)); Events.Add(new("calm", Position, 1000));
        }
    }
    void Heal(float amount)
    {
        float restored = Math.Min(amount, MaxHealth - Health);
        Health += restored;
        if (restored > 0) Events.Add(new("heal", Position, restored));
    }
    void UpdateAbility(float dt)
    {
        if (Boat != BoatKind.Trawler) return;
        AbilityCharge += dt / 6;
        if (AbilityCharge < 1) return;
        AbilityCharge -= 1;
        Events.Add(new("bulwark", Position, 270));
        foreach (var shot in Shots) if (shot.Hostile && Vector2.Distance(shot.Position, Position) < 270) shot.Life = 0;
        foreach (var e in Enemies)
            if (e.Health > 0 && Vector2.Distance(e.Position, Position) < 270 + e.Radius)
            {
                Hit(e, 14);
                e.Position = World.Slide(e.Position, e.Position + OceanWorld.Unit(e.Position - Position) * 65, e.Radius);
            }
    }
}

public sealed record BoatSpec(string Name, float Hull, float Speed, string Ability, string Description)
{
    public static readonly BoatSpec[] All = [
        new("Gunboat", 100, 235, "Overdrive", "Bouncing cannonballs. Boost for 65% faster fire. E refills boost and unleashes a 4s barrage."),
        new("Aura", 155, 185, "Aegis", "Whirlpool and a pulse every 6s that repels beasts and clears shots. E shields you for 4s."),
        new("Mage", 115, 215, "Starfall", "Homing orbs seek the nearest beast. E casts a nova of twelve seeking stars.")
    ];
    public static BoatSpec For(BoatKind kind) => All[(int)kind];
}
