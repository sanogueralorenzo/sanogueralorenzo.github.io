using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    static readonly string[][] Packs =
    [
        ["ccc", "ccp", "ccrr", "pcpcr", "sccp"],
        ["cppr", "sccrr", "cprpr", "spcps"]
    ];

    public Vector2? Signal { get; private set; }
    public const int SignalCost = 3;
    public const float BurstRadius = 325;
    public float SignalStart => risky ? 0 : Lights*.16f;
    public float SignalProgress { get; private set; }
    public float SignalRadius => risky ? Reach : 135;
    public bool InSignal => Signal is { } point && Vector2.Distance(Position, point) <= SignalRadius;
    public CueShape LastHit { get; private set; }
    public int Wave { get; private set; }
    public const float ReadingTime = 4.8f;
    public int WaveCount => island == 2 ? 1 : Packs[island].Length;
    public string Objective => Wave == 0 ? "Climb to the beacon" : Clear ? "Reach the beacon" : Seeking ? "Recover the chart scrap"
        : Wave == 2 && Relic != default ? "Mara’s chart recovered"
        : risky && Signal.HasValue && !InSignal ? "Enter the gold ring"
        : Signal.HasValue && risky ? $"Strike the lantern  ·  {(int)(SignalProgress * SignalCost)}/{SignalCost}"
        : InSignal ? $"Hold the circle  ·  {MathF.Max(.1f,(1-SignalProgress)*SignalCost):0.0}s"
        : Signal.HasValue ? "Reach the lantern circle"
        : Buried ? $"Defeat the guards   ·   {Enemies.Count} left"
        : Silenced ? Vector2.Distance(Position, Crown!.Position) <= Reach + Lunge + Crown.Radius
            ? "Vesper silenced   ·   Strike!" : "Vesper silenced   ·   Close in"
        : island == 2 ? "Defeat Vesper" : $"Clear the shore  ·  {Wave}/{WaveCount}";
    public bool Seeking { get; private set; }
    public Vector2 Relic { get; private set; }
    public Enemy? Crown { get; private set; }
    Enemy? riposteSource;
    const float HitGrace = .82f;
    float guardTime;
    public float WatchLeft => guardTime/HitGrace;
    public const float SilenceDuration = 2.4f;
    public const float SecondVerse = .68f, LastVerse = .32f;
    enum Song { Ready, Playing, Spent }
    Song song;
    public bool Silenced => song == Song.Playing && Crown is { Health: > 0, AttackClock: > 0 };
    int nextId, pattern, phase;
    float respite, warningDelay;
    public bool Buried { get; private set; }

    public const float BraceLead = .15f;
    public const float RiposteDuration = 1.1f;
    public float CounterIn
    {
        get
        {
            float lead = Kettle>0 && Kettle>=DashCooldown ? Kettle : float.PositiveInfinity;
            foreach (var cue in Warnings)
                if (cue.Remaining >= DashCooldown && cue.Contains(Position))
                    lead = Math.Min(lead, cue.Remaining);
            return Math.Max(DashCooldown, lead - CounterWindow);
        }
    }

    void StartWave()
    {
        Wave++;
        if (island == 2)
        {
            Crown = Spawn(EnemyKind.Vesper, new(0, -125));
            return;
        }
        events.Add(new("wave", Position, Wave));
        if (island == 1)
        {
            SignalProgress = SignalStart;
            Signal = Wave switch
            {
                1 => new(233, 234),
                2 => new(-318, 57),
                4 => new(54, -173),
                _ => null
            };
        }
        var pack = Packs[island][Wave - 1];
        Pack(risky ? pack + "r" : pack);
    }

    void Pack(string pack)
    {
        float angle = random.Range(0, MathF.Tau);
        for (int i = 0; i < pack.Length; i++)
        {
            var kind = pack[i] switch
            {
                'p' => EnemyKind.Bloom, 'r' => EnemyKind.Quill, 's' => EnemyKind.Cantor, _ => EnemyKind.Knell
            };
            float a = angle + i * MathF.Tau / pack.Length;
            var point = new Vector2(MathF.Cos(a), MathF.Sin(a)) * random.Range(325, 460);
            if (Vector2.Distance(Position, point) < 250) point *= .4f;
            Spawn(kind, point);
        }
    }

    Enemy Spawn(EnemyKind kind, Vector2 point)
    {
        float hp = kind switch
        {
            EnemyKind.Vesper => 2600,
            EnemyKind.Cantor => 282,
            EnemyKind.Bloom => 120,
            EnemyKind.Quill => 164,
            _ => 135
        };
        if (island == 1) hp *= 1.2f;
        var e = new Enemy
        {
            Id = ++nextId, Kind = kind, Health = hp, MaxHealth = hp,
            SpeedMultiplier = random.Range(.92f, 1.08f), AttackClock = random.Range(.45f, 1.25f)
        };
        e.Position = OnLand(point, e.Radius);
        e.Direction = Unit(Position - e.Position, Vector2.UnitY);
        Enemies.Add(e);
        return e;
    }

    void ChargeSignal(float amount)
    {
        SignalProgress = Math.Min(1, SignalProgress + amount / SignalCost);
        var point = Signal!.Value;
        if (risky) events.Add(new("hit", point));
        if (SignalProgress < 1) return;
        Signal = null;
        events.Add(new($"note{Math.Min(3, Wave)}", point));
        int hits = 0;
        foreach (var e in Enemies)
        {
            if (e.Health <= 0 || Vector2.Distance(e.Position, point) > BurstRadius + e.Radius) continue;
            e.ResetAttack();
            Warnings.RemoveAll(cue => cue.Owner == e);
            Hit(e, 85);
            hits++;
        }
        events.Add(new("lanternBurst",point,hits));
    }

    void AdvanceEncounter(float dt)
    {
        Enemies.RemoveAll(e => e.Health <= 0);
        if (Enemies.Count == 0)
        {
            Warnings.Clear();
            if (Signal.HasValue) return;
            if (Buried) Rise();
            else if (Wave == WaveCount)
            {
                Clear = true;
                events.Add(new("clear", Position));
            }
            else if (Wave == 2 && Relic == default)
            {
                Seeking = true;
                Relic = new(Position.X > 0 ? -405 : 405, island == 0 ? -87 : 110);
            }
            else if (Seeking)
            {
                if (Vector2.Distance(Position, Relic) > 64) return;
                Seeking = false;
                events.Add(new("relic", Relic));
                respite = ReadingTime;
            }
            else if (respite <= 0) respite = .95f;
            else if ((respite -= dt) <= 0) StartWave();
            return;
        }
        if (Crown != null && !Buried && phase < 2 && Crown.Health <= Crown.MaxHealth * (phase == 0 ? SecondVerse : LastVerse))
            Burrow();
        warningDelay -= dt;
        for (int i = Warnings.Count - 1; i >= 0; i--)
        {
            var hit = Warnings[i];
            if (hit.Owner.Health > 0 && !hit.Lands(dt, events)) continue;
            Warnings.RemoveAt(i);
            if (hit.Owner.Health <= 0) continue;
            bool caught = hit.Contains(Position);
            if (counterWindow > hit.Remaining && (caught || hit.Contains(dashStart)))
            {
                counterWindow = float.NegativeInfinity;
                recovery = 0;
                Riposte = RiposteDuration;
                riposteSource = hit.Owner;
                events.Add(new("riposte", Position));
                continue;
            }
            if (!caught || Invulnerable > hit.Remaining) continue;
            Invulnerable = HitGrace;
            if (Guarded)
            {
                Guarded = false;
                guardTime = HitGrace;
                events.Add(new("watch",Position));
                events.Add(new("firstWatch",Position));
                continue;
            }
            LastHit = hit.Shape;
            DamageTaken += hit.Damage;
            Hurt = .23f;
            events.Add(new("hurt", Position, hit.Damage));
        }
        foreach (var e in Enemies) AdvanceEnemy(e, dt);
    }

    void AdvanceEnemy(Enemy e, float dt)
    {
        e.Time += dt;
        e.HitFlash = Math.Max(0, e.HitFlash - dt);
        if (e.Emerging) return;
        if (e.Committed(dt, out var dive))
        {
            if (dive != default) e.Position = OnLand(e.Position + dive, e.Radius);
            return;
        }
        var to = Position - e.Position;
        float distance = to.Length();
        var dir = Unit(to, Vector2.UnitY);
        e.Direction = dir;
        if (e.Kind == EnemyKind.Vesper && e.AttackClock <= 0 && distance < 640)
        {
            CrownAttack(e);
            return;
        }
        if (warningDelay <= 0 && e.TryAttack(false, distance, Warnings, events))
        {
            warningDelay = island == 0 ? .55f : .41f;
            return;
        }
        var tangent = new Vector2(-dir.Y, dir.X) * (e.Id % 2 == 0 ? -1 : 1);
        var motion = e.Kind switch
        {
            EnemyKind.Bloom when distance < 90 => tangent * .56f,
            EnemyKind.Cantor when distance < 220 => tangent,
            EnemyKind.Vesper when distance < 155 => Vector2.Zero,
            EnemyKind.Knell when distance < 82 => tangent * .32f,
            _ => dir
        };
        foreach (var other in Enemies)
        {
            if (other == e) continue;
            var away = e.Position - other.Position;
            if (away.Length() < e.Radius + other.Radius + 12) motion += Unit(away, tangent) * 1.35f;
        }
        foreach (var (center, radius) in Rocks[island])
        {
            var offset = center - e.Position;
            if (offset.Length() > radius + e.Radius + 30 || Vector2.Dot(offset, motion) < 0) continue;
            var edge = Unit(new Vector2(offset.Y, -offset.X), tangent);
            motion += edge * (Vector2.Dot(edge, dir) > 0 ? 1 : -1);
        }
        e.Position = OnLand(e.Position + motion * (dt * e.SwimSpeed), e.Radius);
        e.Position = OnLand(Outside(e.Position, Position, e.Radius + 12), e.Radius);
    }

    void Burrow()
    {
        phase++;
        song = Song.Ready;
        Buried = true;
        Warnings.Clear();
        Enemies.Remove(Crown!);
        events.Add(new("burrow", Crown!.Position, phase));
        Pack(phase == 1 ? "cpcpr" : "srrcc");
    }

    void Rise()
    {
        var boss = Crown!;
        Buried = false;
        boss.Position = OnLand(-Unit(Position, Vector2.UnitY) * 300, boss.Radius);
        boss.Direction = Unit(Position - boss.Position, Vector2.UnitY);
        boss.Time = boss.Burn = boss.HitFlash = 0;
        boss.ResetAttack();
        pattern = phase==2 ? 4 : 2;
        Enemies.Add(boss);
        events.Add(new("rise", boss.Position, phase));
    }

    void CrownAttack(Enemy e)
    {
        if (Chorus && song == Song.Ready)
        {
            song = Song.Playing;
            e.AttackClock = SilenceDuration;
            events.Add(new("silence",e.Position,phase));
            events.Add(new("tide",e.Position,225));
            events.Add(new(phase==2 ? "lastVerse" : "signal",e.Position));
            return;
        }
        song = Song.Spent;
        float tempo = 1 - phase * .07f;
        var side = new Vector2(-e.Direction.Y, e.Direction.X);
        float duration = 0;
        void Beat(CueShape shape, Vector2 origin, float radius, float time, float length = 0, float angle = 0, Vector2 aim = default)
        {
            duration = Math.Max(duration, time * tempo);
            Warnings.Add(new(e, origin, radius, time * tempo, 8, shape, length, angle, aim));
        }
        switch (pattern++ % (3 + phase))
        {
            case 0:
                Beat(CueShape.Fan, e.Position, 315, .94f, angle: 1.36f);
                Beat(CueShape.Fan, e.Position, 315, 1.72f, angle: 1.36f, aim: -e.Direction);
                break;
            case 1:
                Beat(CueShape.Lane, e.Position, 76, .91f, 680);
                for (int i = -1; i <= 1; i += 2)
                    Beat(CueShape.Lane, e.Position, 62, 1.54f, 510, aim: Unit(e.Direction + side * (i * 1.32f), e.Direction));
                break;
            case 2:
                Beat(CueShape.Disc, e.Position, 195, 1.03f);
                Beat(CueShape.Ring, e.Position, 375, 1.62f, 195);
                Beat(CueShape.Ring, e.Position, 555, 2.21f, 375);
                break;
            case 3:
                Beat(CueShape.Lane, Position - side * 490, 79, .98f, 980, aim: side);
                Beat(CueShape.Lane, Position - e.Direction * 490, 79, 1.66f, 980);
                break;
            case 4:
                for (int i = 0; i < 3; i++)
                {
                    float turn = i * MathF.Tau / 3;
                    var aim = e.Direction * MathF.Cos(turn) + side * MathF.Sin(turn);
                    Beat(CueShape.Fan, e.Position, 397, .89f + i * .57f, angle: 1.18f, aim: aim);
                }
                break;
        }
        e.Prepare(duration, .96f, Math.Max(3.42f * tempo, duration + 1.12f));
        events.Add(new("vesper", e.Position, duration));
    }
}
