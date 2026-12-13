using System.Numerics;
namespace BoatsNBeasts.Core;

public enum EnemyKind { Crab, Puffer, Serpent, Ray, Leviathan }

public sealed class Enemy(EnemyKind kind, Vector2 position, int id)
{
    public readonly int Id = id;
    public readonly EnemyKind Kind = kind;
    public Vector2 Position = position, Home = position, Aim;
    public float Age, Wait, Warning, Charge;
    public float Radius => Kind == EnemyKind.Leviathan ? 86 : 34;
}

public sealed class Danger(Vector2 at, float size, float delay, string cause)
{
    public readonly Vector2 Position = at;
    public readonly float Radius = size, Duration = delay;
    public readonly string Cause = cause;
    public float Remaining = delay;
}

public sealed partial class Voyage
{
    public static readonly Vector2 First = StartingArea.Spawn + new Vector2(234, 0);
    public readonly List<Enemy> Enemies = new();
    public readonly List<Danger> Dangers = new();
    public Enemy? Boss { get; private set; }
    public int Knots { get; private set; }
    float refill, storm = 2;
    int serial;
    public bool Tutorial => Hauls == 0 && serial == 1;
    public Vector2? Guide
    {
        get
        {
            if (Boss != null) return Boss.Position;
            var closest = Enemies.MinBy(e => Vector2.DistanceSquared(Position, e.Position));
            if (closest != null) return closest.Position;
            return Pearls.Count > 0 ? Pearls.MinBy(p => Vector2.DistanceSquared(Position, p)) : null;
        }
    }
    static Vector2 Dir(float a) => new(MathF.Cos(a), MathF.Sin(a));
    Enemy Spawn(EnemyKind kind, Vector2 center)
    {
        var enemy = new Enemy(kind, center, ++serial) { Wait = rng.Range(1, 3) };
        Enemies.Add(enemy);
        return enemy;
    }
    void Shoal(Vector2 center, bool first)
    {
        var kind = first ? EnemyKind.Crab : (EnemyKind)rng.Index(Tide + 1);
        Spawn(kind, center);
        int n = first ? 4 : rng.Index(4) + 2;
        float angle = first ? .785f : rng.Range(0, MathF.Tau);
        for (int i = 0; i < n; ++i)
            Pearls.Add(center + Dir(angle + i * MathF.Tau / n) * (first ? 121 : rng.Range(98, 159)));
    }
    Vector2? FindWater(bool boss)
    {
        float angle = rng.Range(0, MathF.Tau);
        for (int i = 0; i < 70; i++)
        {
            var p = Position + Dir(angle + i * 2.4f) * rng.Range(410, (boss ? 540 : 820) + i * 12);
            if (!World.IsWater(p, 310) || !World.IsWater(Vector2.Lerp(p, Position, .5f), 65)) continue;
            if (!boss && (Enemies.Any(e => Vector2.Distance(e.Home, p) < 535) ||
                Pearls.Any(q => Vector2.Distance(q, p) < 340))) continue;
            return p;
        }
        return null;
    }
    void Refill()
    {
        refill = .9f;
        Pearls.RemoveAll(p => Vector2.Distance(Position, p) > 1550);
        Enemies.RemoveAll(e => Vector2.Distance(Position, e.Position) > 1450);
        while (Enemies.Count < 2 + Tide && Pearls.Count < 9 + Tide * 2 && FindWater(false) is { } p)
            Shoal(p, false);
    }
    void Summon()
    {
        Enemies.Clear();
        Dangers.Clear();
        Pearls.Clear();
        Knots = Tide;
        Boss = Spawn(Tide switch { 1 => EnemyKind.Crab, 2 => EnemyKind.Serpent, _ => EnemyKind.Leviathan }, Position);
        Surface();
    }
    void Surface()
    {
        var e = Boss!;
        var water = FindWater(true);
        if (water == null)
        {
            var start = e.Home;
            for (int i = 0; i < 32; i++)
            {
                var p = Position + Dir(i * MathF.Tau / 32) * 430;
                if (!World.IsWater(p, 190)) continue;
                start = p;
                break;
            }
            water = start;
        }
        e.Position = e.Home = water.Value;
        e.Age = e.Charge = e.Warning = 0;
        e.Wait = Tide == 2 ? 1.1f : 1.7f;
        Events.Add(new("boss", e.Position));
    }
    void PullBoss()
    {
        Events.Add(new("splash", Boss!.Position));
        Dangers.Clear();
        if (--Knots > 0)
        {
            Surface();
            return;
        }
        Enemies.Clear();
        Boss = null;
        if (Tide > 1) Score *= 2;
        Events.Add(new("victory", Position));
        Settle(Tide == 3 ? VoyageMode.Returned : VoyageMode.Anchorage);
    }
    void Encounter(float dt)
    {
        if (Tutorial && Vector2.Distance(Position, First) < 950) return;
        if (Boss == null && (refill -= dt) <= 0) Refill();
        if (Tide == 3 && (storm -= dt) <= 0)
        {
            storm = 3.25f;
            Dangers.Add(new(Position + Velocity * .48f, 181, 1.12f, "Lightning"));
        }
        foreach (var e in Enemies)
        {
            e.Age += dt;
            var delta = Position - e.Position;
            float distance = delta.Length();
            bool boss = e == Boss;
            if (boss && distance > 1350) { Surface(); continue; }
            if (e.Age < .55f || (Tutorial && e.Id == 1)) continue;
            if (distance < e.Radius + (boss ? 56 : 30)) Hurt(boss ? Guardian : e.Kind.ToString());
            if (e.Charge > 0)
            {
                e.Charge -= dt;
                e.Position = World.Slide(e.Position + e.Aim * (dt * 560), e.Radius);
                if (e.Charge <= 0 && !boss) e.Home = e.Position;
                continue;
            }
            if (e.Warning > 0)
            {
                e.Warning -= dt;
                if (e.Warning <= 0)
                {
                    e.Charge = boss ? .48f : .72f;
                    if (boss)
                        for (int i = 0; i < 3; i++)
                            Dangers.Add(new(e.Position + e.Aim * (145 * i), 147, 1.18f + .22f * i, Guardian));
                }
                continue;
            }
            float range = boss ? 860 : 490;
            if ((e.Wait -= dt) <= 0 && distance < range)
            {
                e.Wait = boss ? (Tide == 2 ? 6.2f : 3.1f - .38f * Tide) : 5.8f;
                if (e.Kind is EnemyKind.Ray or EnemyKind.Serpent)
                {
                    e.Warning = boss ? 1.05f : .92f;
                    e.Aim = OceanWorld.Unit(delta);
                    Events.Add(new("warn", e.Position));
                }
                else if (boss)
                {
                    var target = Position + Velocity * .44f;
                    Dangers.Add(new(target, 155, 1.36f, Guardian));
                    int count = Tide == 1 ? 0 : 7 - Knots;
                    for (int i = 0; i < count; ++i)
                        Dangers.Add(new(e.Position + Dir(i * MathF.Tau / count + e.Age) * 268, 126, 1.55f, Guardian));
                    Events.Add(new("warn", target));
                }
                else if (e.Kind == EnemyKind.Puffer)
                    Dangers.Add(new(e.Position, 202, 1.48f, "Puffer"));
            }
            var point = e.Home + Dir(e.Age * .92f + e.Id) * (boss ? 75 : 40);
            var movement = distance < range && e.Kind == EnemyKind.Crab && !boss
                ? OceanWorld.Unit(delta) * (30 + 12 * Tide) : (point - e.Position) * 1.25f;
            e.Position = World.Slide(e.Position + movement * dt, e.Radius);
        }
        for (int i = Dangers.Count - 1; i >= 0; --i)
        {
            var danger = Dangers[i];
            if ((danger.Remaining -= dt) > 0) continue;
            Dangers.RemoveAt(i);
            Events.Add(new(danger.Cause == "Lightning" ? "thunder" : "blast", danger.Position, (int)danger.Radius));
            if (Vector2.Distance(Position, danger.Position) < danger.Radius) Hurt(danger.Cause);
        }
    }
}
