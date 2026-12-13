using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    static readonly string[][] Packs =
    [
        ["ccc", "cccp", "prrcc", "srrpc"],
        ["crrcp", "sccpp", "rcrrrs", "cscrpc", "ppscppc", "rrcsrpc"],
        ["csrrpc", "rrccsprr", "cccsrpp", "ssrrcc", "b"]
    ];
    public int Wave { get; private set; }
    public int Waves => Packs[Stage].Length;
    public CueShape? LastHit { get; private set; }
    public bool SeaClear { get; private set; }
    public bool Boss => Enemies.Any(e => e.Kind == EnemyKind.Vesper);
    float waveDelay = 2, tideClock, fireClock;
    readonly Dictionary<Enemy, (Vector2 Last, float Delay)> pursuit = new();
    public readonly List<AttackCue> Warnings = new();
    float warningDelay;
    int fury, refrain;
    bool attacking, pulseQueued;

    void ResetWaves()
    {
        Wave = 0;
        SeaClear = false;
        waveDelay = 1.6f;
        attacking = pulseQueued = false;
        fireClock = tideClock = warningDelay = 0;
        Array.Clear(Cooldowns);
    }

    public const int GullBoost = 35;
    const int FlagRepair = 4;
    public float PulseRepair
    {
        get
        {
            if (!GhostFlag || Health >= MaxHealth || PulseCooldown > 0) return 0;
            foreach (var enemy in Enemies)
                if (InPulse(enemy)) return Math.Min(FlagRepair, MaxHealth-Health);
            return 0;
        }
    }
    float PulseRadius => MarasPulse ? 1060 : 340;
    bool InPulse(Enemy enemy) => Vector2.Distance(Position,enemy.Position) <= PulseRadius + enemy.Radius;
    public Vector2? DiveEscape(Vector2? course)
    {
        if (!CanBoost || IsBoosting) return null;
        foreach (var cue in Warnings)
        {
            if (cue.Remaining <= Invulnerable || !cue.Contains(Position)) continue;
            if (cue.Owner.Kind != EnemyKind.Vesper && PulseCooldown <= 0 && InPulse(cue.Owner)) continue;
            if (cue.Shape == CueShape.Ring)
            {
                course = null;
                if (cue.Owner.Kind == EnemyKind.Cantor)
                {
                    var radial = Position - cue.Position;
                    var outer = Warnings.Find(other => other.Owner==cue.Owner && other.Length==cue.Radius);
                    float gap = radial.Length();
                    if (outer != null && gap > 320)
                    {
                        var outwards = Escape(radial,outer.Radius+72-gap,ring:cue);
                        if (outwards!=default) return outwards;
                    }
                    return outer != null ? Escape(-radial,gap-68,ring:cue) : Escape(radial,cue.Radius+72-gap,ring:cue);
                }
            }
            var escape = cue.Shape is CueShape.Lane or CueShape.Fan ? new Vector2(-cue.Direction.Y, cue.Direction.X) : Position - cue.Position;
            if (cue.Owner.Kind == EnemyKind.Vesper && cue.Shape == CueShape.Fan)
            {
                var drift = Velocity * Math.Max(0,.3f-cue.Elapsed);
                var route = Escape(escape,215,cue,drift);
                return route != default || drift == default ? route : Escape(escape,215,cue);
            }
            return Escape(escape, cue.Shape is CueShape.Fan or CueShape.Disc ? 215 : 140);
        }
        if (PulseCooldown > 0)
            foreach (var shot in Shots)
                if (shot.Hostile && shot.Life > Invulnerable && Vector2.Distance(Position,shot.Target) < shot.Radius)
                    return Escape(Position - shot.Target,260);
        return null;

        Vector2 Escape(Vector2 escape, float reach, AttackCue? sweep = null, Vector2 drift = default, AttackCue? ring = null)
        {
            if (course is Vector2 target)
            {
                var line = CourseTurn(target) - Position;
                if (Clear(line / Math.Max(reach, line.Length())).HasValue) return Vector2.Zero;
            }
            if (ring != null && Clear(Vector2.Normalize(escape)) is Vector2 direct) return direct;
            var side = MathF.Abs(escape.X) > MathF.Abs(escape.Y) ? Vector2.UnitX : Vector2.UnitY;
            var other = new Vector2(side.Y,side.X);
            var diagonal = Vector2.Normalize(Vector2.One);
            var across = new Vector2(-diagonal.X,diagonal.Y);
            do
            {
                var route = Either(side) ?? Either(diagonal) ?? Either(across) ?? Either(other);
                if (route.HasValue) return route.Value;
                reach += 70;
            } while (sweep != null && reach <= 495);
            return Vector2.Zero;

            Vector2? Either(Vector2 axis)
            {
                if (sweep != null && Vector2.Dot(axis,Velocity) < -1) axis = -axis;
                return Clear(axis) ?? Clear(-axis);
            }

            Vector2? Clear(Vector2 side)
            {
                var end = Position + side * reach;
                var near = Position + side * 110;
                if (sweep != null && sweep.Contains(Position + drift + side * Math.Min(reach-25,Speed*1.5f))) return null;
                foreach (var shot in Shots)
                    if (shot.Hostile && Vector2.Distance(end,shot.Target) < shot.Radius + 30) return null;
                foreach (var cue in Warnings)
                {
                    if (cue.Contains(end)) return null;
                    if (cue.Shape != CueShape.Ring || cue.Owner == ring?.Owner) continue;
                    if (cue.Owner == sweep?.Owner ? SegmentDistance(cue.Position,end,end+drift) < cue.Radius+20 : cue.Contains(near)) return null;
                }
                if (!World.IsWater(near,55) || !World.IsWater(end,55)) return null;
                if (drift != default && !World.IsWater(end + drift,55)) return null;
                if (reach > 300 && !World.IsWater((near+end)*.5f,55)) return null;
                return side * reach;
            }
        }
    }

    public bool CanInterrupt
    {
        get
        {
            if (PulseCooldown > 0) return false;
            foreach (var shot in Shots)
                if (shot.Hostile && Vector2.Distance(Position,shot.Target) < shot.Radius) return true;
            foreach (var cue in Warnings)
                if (cue.Owner.Kind != EnemyKind.Vesper && cue.Owner.Telegraph > 0 && InPulse(cue.Owner) && cue.Contains(Position))
                    return true;
            return false;
        }
    }

    void Sail(float dt, SailInput input)
    {
        bool toVillage = Choosing && input.Course == Itinerary.Village;
        bool toWreck = Choosing && input.Course == Itinerary.Wreck;
        if (toVillage || toWreck)
            input = input with { Move = Bearing(toWreck ? Itinerary.Wreck : Itinerary.Village) - Position };
        if (Stage == 0) Departure(dt,input.Interact);
        var beforeMove = Position;
        if (!input.Interact || !CanDock) UpdateMovement(dt, input);
        CollectEncounters();
        if (Choosing)
        {
            float village = toWreck ? float.PositiveInfinity : Vector2.Distance(Position, Itinerary.Village);
            float wreck = toVillage ? float.PositiveInfinity : Vector2.Distance(Position, Itinerary.Wreck);
            if (Math.Min(village, wreck) > 210) return;
            Risky = wreck < village;
            RouteChosen = true;
            Events.Add(new("choice", Position));
            LightTheWay();
        }
        if (SeaClear)
        {
            if (!input.Interact || !InPort) return;
            Approach = Position;
            ApproachHeading = MathF.IEEERemainder(Heading, MathF.Tau);
            Velocity = default;
            IsBoosting = false;
            Beach = new(Stage, Risky, Gift, World.Seed, Events);
            Transition = 0;
            Mode = VoyageMode.Landing;
            Events.Add(new("dock", Position));
            return;
        }
        Signal(dt);
        if (Enemies.Count == 0 && CanStartWave())
        {
            waveDelay -= dt;
            if (waveDelay <= 0) StartWave();
        }
        bool tapped = input.Attack && !attacking;
        if (Enemies.Count == 0) pulseQueued = false;
        else if (tapped && PulseCooldown <= .12f + .0001f) pulseQueued = true;
        PulseCooldown -= dt;
        if (PulseCooldown < .0001f) PulseCooldown = 0;
        if ((tapped || pulseQueued) && PulseCooldown <= 0 && (!MarasPulse || Enemies.Count > 0))
        {
            pulseQueued = false;
            bool interrupted = false, connected = false;
            PulseCooldown = PulseDelay;
            if (Gull && Boost < 100)
            {
                float gain = Math.Min(GullBoost,100-Boost);
                Boost += gain;
                BoostExhausted = false;
                Events.Add(new("refill",Position,gain));
            }
            Events.Add(new("pulse", Position, PulseRadius));
            if (MarasPulse) Events.Add(new("chord", Position, PulseRadius));
            foreach (var e in Enemies)
            {
                if (!InPulse(e) && Vector2.Distance(beforeMove,e.Position) > PulseRadius + e.Radius) continue;
                connected = true;
                Hit(e, MarasPulse ? 40 : 25 + Stage * 6);
                if (e.Kind == EnemyKind.Vesper) continue;
                if (e.Telegraph > 0)
                {
                    interrupted = true;
                    e.ResetAttack();
                    Warnings.RemoveAll(cue => cue.Owner == e);
                }
                e.Position = World.Slide(e.Position, e.Position + OceanWorld.Unit(e.Position - Position) * 100, e.Radius);
            }
            if (GhostFlag && connected && Heal(FlagRepair)>0) Events.Add(new("mend",Position));
            int scattered = Shots.RemoveAll(s => s.Hostile && Vector2.Distance(s.Target, Position) < PulseRadius);
            MarasPulse = false;
            if (interrupted || scattered > 0) Events.Add(new("interrupt",Position));
        }
        attacking = input.Attack;
        if (tideClock > 0) tideClock -= dt;
        if (Gift.HasFlag(Blessing.Tide) && IsBoosting && tideClock <= 0)
        {
            tideClock = .34f;
            Events.Add(new("tidalWave", Position, 210));
            foreach (var e in Enemies)
                if (Vector2.Distance(e.Position, Position) < 210 + e.Radius) Hit(e, 18);
        }
        fireClock -= dt;
        ResolveAttacks(dt);
        UpdateEnemies(dt);
        UpdateWeapons(dt);
        UpdateShots(dt);
        bool fighting = Enemies.Count > 0;
        int fallen = Enemies.RemoveAll(e => e.Health <= 0);
        if (fallen > 0) Warnings.RemoveAll(cue => cue.Owner.Health <= 0);
        Shots.RemoveAll(s => s.Life <= 0);
        if (fighting && Stage == 2) CheckSkiff(fallen);
        if (Enemies.Count > 0 || Wave < Waves) return;
        SeaClear = true;
        MarasPulse = false;
        Shots.Clear();
        SilverEarned++;
        Events.Add(new("clear", Position));
    }

    void StartWave()
    {
        string pack = Packs[Stage][Wave++];
        if (Risky && Stage == 1) pack += Wave % 2 == 0 ? "rp" : "c";
        foreach (char c in pack)
            Spawn(c switch { 'r' => EnemyKind.Quill, 'p' => EnemyKind.Bloom, 's' => EnemyKind.Cantor, 'b' => EnemyKind.Vesper, _ => EnemyKind.Knell });
        waveDelay = 2.1f;
        Events.Add(new(Boss ? "boss" : Ambush ? "ambush" : "wave", Ambush ? Skiff!.Value : Position, Wave));
    }

    bool Obstructed(Vector2 from, Vector2 to, float radius)
    {
        foreach (var place in World.Places)
        {
            if (!OceanWorld.IsSolid(place)) continue;
            float near = SegmentDistance(place.Position, from, to);
            if (near < place.Radius * (place.Kind == PlaceKind.Island ? .82f : 1) + radius) return true;
        }
        return false;
    }

    Vector2 Arrival()
    {
        float start = Random.Range(0, MathF.Tau);
        Vector2? fallback = null;
        for (int i = 0; i < 48; i++)
        {
            float a = start + i * 2.4f;
            Vector2 center = Ambush && BesidePip && i < 16 ? Skiff!.Value : Position;
            Vector2 p = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * Random.Range(460, 640);
            if (Vector2.DistanceSquared(Position, p) < 340 * 340 || !World.IsWater(p, 90)) continue;
            fallback ??= p;
            if (!Obstructed(Position, p, 12) && Enemies.All(e => Vector2.DistanceSquared(e.Position, p) > 100 * 100)) return p;
        }
        return fallback ?? World.Slide(Position, Position + OceanWorld.Unit(Position - Island.Position) * 470, 90);
    }

    void Spawn(EnemyKind kind)
    {
        float hp = kind switch { EnemyKind.Knell => 38, EnemyKind.Bloom => 42, EnemyKind.Cantor => 61, EnemyKind.Quill => 44, _ => 2060 };
        if (kind != EnemyKind.Vesper) hp *= 1 + Stage * .83f;
        Enemies.Add(new() { Id = ++NextEnemyId, Kind = kind, Position = Arrival(), Health = hp, MaxHealth = hp,
            AttackClock = Random.Range(1, 3), SpeedMultiplier = Random.Range(.94f, 1.22f) });
    }

    static float ApproachAngle(float from, float to, float amount) => from + MathF.Atan2(MathF.Sin(to - from), MathF.Cos(to - from)) * Math.Min(1, amount);
    void UpdateEnemies(float dt)
    {
        warningDelay -= dt;
        var boss = Enemies.Find(e => e.Kind == EnemyKind.Vesper && e.Health > 0);
        if (boss != null && fury == 0 && boss.Health <= boss.MaxHealth * .67f)
        {
            fury++;
            Spawn(EnemyKind.Quill);
            Spawn(EnemyKind.Cantor);
            Events.Add(new("surge", Position));
        }
        else if (boss != null && fury == 1 && boss.Health <= boss.MaxHealth * .33f)
        {
            fury++;
            boss.AttackClock = Math.Min(.6f, boss.AttackClock);
            Events.Add(new("squall", boss.Position));
        }
        foreach (var e in Enemies)
        {
            if (e.Health <= 0) continue;
            e.Time += dt;
            if (e.Emerging) continue;
            if (e.Burn > 0)
            {
                float burning = Math.Min(e.Burn,dt);
                e.Burn -= burning;
                e.Health -= 13 * burning;
                if (e.Health <= 0) { Finish(e); continue; }
            }
            e.HitFlash = Math.Max(0, e.HitFlash - dt);
            if (e.Committed(dt, out var dive))
            {
                if (dive != default) e.Position = World.Slide(e.Position, e.Position + dive, e.Radius);
                pursuit.Remove(e);
                continue;
            }
            var to = Position - e.Position;
            float distance = to.Length();
            if (distance > 1060 || Stuck(e, dt, distance))
            {
                e.Position = Arrival();
                e.Time = 0;
                e.ResetAttack();
                pursuit.Remove(e);
                continue;
            }
            var dir = OceanWorld.Unit(to, Vector2.UnitY);
            e.Direction = dir;
            bool canAttack = e.AttackClock <= 0 && distance < 695 && !Obstructed(e.Position, Position, 12);
            Shot? bait = null;
            if (e.Kind == EnemyKind.Vesper && Weapon == (int)WeaponKind.Mine && e.AttackClock > -.75f)
            {
                float nearest = 345 * 345;
                foreach (var mine in Shots)
                {
                    if (mine.Hostile || mine.Kind != WeaponKind.Mine || mine.Life <= 0) continue;
                    float gap = Vector2.DistanceSquared(e.Position, mine.Position);
                    if (gap >= nearest) continue;
                    nearest = gap;
                    bait = mine;
                }
            }
            if (canAttack && e.Kind == EnemyKind.Vesper && bait == null)
            {
                Conduct(e, distance);
                continue;
            }
            if (canAttack && warningDelay <= 0 && e.TryAttack(true, distance, Warnings, Events))
            {
                warningDelay = e.Kind == EnemyKind.Cantor ? .88f : Stage == 0 ? .63f : .49f;
                continue;
            }
            float speed = e.SwimSpeed;
            var side = new Vector2(-dir.Y, dir.X);
            var motion = e.Kind switch
            {
                EnemyKind.Quill => OceanWorld.Unit(dir + side * (.55f * MathF.Sin(e.Time * 2 + e.Id))),
                EnemyKind.Cantor when distance < 210 => side * .65f,
                EnemyKind.Vesper when bait != null => OceanWorld.Unit(bait.Position - e.Position, dir) * 1.85f,
                EnemyKind.Vesper when distance < 185 => dir * .24f,
                _ => dir
            };
            foreach (var other in Enemies)
            {
                if (other == e || other.Health <= 0) continue;
                var sep = e.Position - other.Position; float len = sep.Length();
                if (len > .1f && len < e.Radius + other.Radius) motion += sep / len * .65f;
            }
            if (Weapon == (int)WeaponKind.Undertow && distance > 110 && distance < WhirlpoolRadius + 140)
                motion += dir * (94f / speed);
            if (e.Pull > 0)
            {
                e.Pull = Math.Max(0, e.Pull - dt);
                if (distance > 110) motion += dir * ((320 + (Weapons[1] - 1) * 160) / speed) * (e.Kind == EnemyKind.Vesper ? .25f : 1);
            }
            motion = World.Avoid(e.Position, motion, e.Radius, e.Id);
            e.Position = World.Slide(e.Position, e.Position + motion * speed * dt, e.Radius);
            var offset = e.Position - Position;
            if (offset.Length() < e.Radius + 25)
                e.Position = World.Slide(e.Position, Position + OceanWorld.Unit(offset, -dir) * (e.Radius + 25), e.Radius);
        }
    }

    bool Stuck(Enemy e, float dt, float gap)
    {
        if ((int)(e.Time * 2) == (int)((e.Time - dt) * 2)) return false;
        if (gap <= 125)
        {
            pursuit.Remove(e);
            return false;
        }
        var (last, delay) = pursuit.GetValueOrDefault(e);
        bool stalled = Vector2.DistanceSquared(last, e.Position) < 4 * 4;
        delay = stalled || Obstructed(e.Position, Position, e.Radius * .5f) ? delay + .5f : 0;
        pursuit[e] = (e.Position, delay);
        return delay > 3.25f;
    }

    void ResolveAttacks(float dt)
    {
        for (int i = Warnings.Count - 1; i >= 0; i--)
        {
            var cue = Warnings[i];
            if (cue.Owner.Health > 0 && !cue.Lands(dt, Events)) continue;
            Warnings.RemoveAt(i);
            if (cue.Owner.Health <= 0) continue;
            bool bloom = cue.Owner.Kind == EnemyKind.Bloom;
            if (bloom)
            {
                cue.Owner.Health = 0;
                pursuit.Remove(cue.Owner);
                BloomExplosions++;
            }
            if (!cue.Contains(Position) || Invulnerable > 0) continue;
            if (bloom) BloomBlastHits++;
            DamagePlayer(cue.Damage, cue.Shape);
        }
    }

    void Conduct(Enemy boss, float distance)
    {
        bool stars = refrain++ % 2 == 0 || distance > 550;
        if (stars)
        {
            ThrowBossBombs(boss);
            boss.Prepare(1.25f, .62f, 3.8f - fury * .32f);
        }
        else
        {
            float duration = 1.13f + fury * .58f;
            Warnings.Add(new(boss, boss.Position, 595, 1.13f, 14, CueShape.Fan, halfAngle: .78f));
            if (fury >= 1)
                Warnings.Add(new(boss, boss.Position, 465, 1.71f, 11, CueShape.Ring, 245));
            if (fury >= 2)
                Warnings.Add(new(boss, boss.Position, 245, duration, 11));
            boss.Prepare(duration, .88f, 3.7f);
        }
        Events.Add(new(stars ? "fallingStars" : "vesper", boss.Position, boss.Telegraph));
    }

    void ThrowBossBombs(Enemy boss)
    {
        var center = Position;
        int count = 3 + fury;
        float phase = Random.Range(0, MathF.Tau);
        var broadside = OceanWorld.Unit(Position - boss.Position, Vector2.UnitY);
        for (int i = 0; i < count && Shots.Count < 360; i++)
        {
            var target = center;
            if (fury == 2)
            {
                target += new Vector2(-broadside.Y, broadside.X) * ((i - 2) * 188);
                if (!World.IsWater(target, 20)) continue;
            }
            else if (i > 0)
            {
                float angle = phase + (i - 1) * MathF.Tau / (count - 1);
                target += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Random.Range(150, 240);
                if (!World.IsWater(target, 20)) continue;
            }
            float flight = 1.25f + i * .18f;
            Shots.Add(new() { Hostile = true, Position = boss.Position, Previous = boss.Position,
                Target = target, Velocity = (target - boss.Position) / flight, FlightDuration = flight,
                Damage = 14, Life = flight, Radius = 140 });
            BossBombsThrown++;
        }
    }
    void DamagePlayer(float damage, CueShape? shape = null)
    {
        if (Invulnerable > 0) return;
        LastHit = shape;
        Health -= damage * (Assist ? .5f : 1);
        Invulnerable = 1;
        Events.Add(new("hurt", Position, damage));
    }

    void Hit(Enemy e, float damage)
    {
        if (e.Health <= 0) return;
        e.Health -= damage;
        e.HitFlash = .12f;
        Events.Add(new("hit", e.Position, damage));
        if (Gift.HasFlag(Blessing.Ember)) e.Burn = 2.5f;
        if (Gift.HasFlag(Blessing.Storm) && fireClock <= 0)
        {
            var next = Enemies.Where(o => o != e && o.Health > 0 && Vector2.DistanceSquared(o.Position, e.Position) < 385 * 385)
                .MinBy(o => Vector2.DistanceSquared(o.Position, e.Position));
            if (next != null)
            {
                fireClock = .35f;
                Events.Add(new("lightning", e.Position, 0, next.Position));
                Hit(next, 23);
            }
            else if (e.Health>0)
            {
                fireClock = .65f;
                Events.Add(new("lightning",Position,0,e.Position));
                e.Health -= 12;
            }
        }
        if (e.Health <= 0) Finish(e);
    }

    void Finish(Enemy e)
    {
        pursuit.Remove(e);
        Kills++;
        if (Trawl>0 && !TrawlFull && Vector2.DistanceSquared(Position,e.Position)<=340*340)
        {
            haulStage = Stage;
            SilverEarned += Trawl;
            Events.Add(new("haul",e.Position,Trawl,Position));
        }
        Events.Add(new("kill", e.Position, e.Kind == EnemyKind.Vesper ? 2 : 1));
        if (e.Kind == EnemyKind.Vesper) Events.Add(new("calm", e.Position, 650));
    }

    float Heal(float amount)
    {
        float restored = Math.Min(amount, MaxHealth - Health);
        Health += restored;
        if (restored > 0) Events.Add(new("heal", Position, restored));
        return restored;
    }
}
