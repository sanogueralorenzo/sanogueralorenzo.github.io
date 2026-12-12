using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Role { Ordinary, Guard, Migrant, Admiral, Golden, Phantom, Armored }
public enum SeaEvent { Calm, Migration, Fleet, Storm, Admiral, Hunt, Ghosts }
public sealed class Prize
{
    public Vector2 Position, Direction;
}

public sealed partial class Voyage
{
    static readonly (int Start, SeaEvent Kind, string Name, string Hint)[] Schedule =
    [
        (75, SeaEvent.Migration, "Crab migration", "Find a gap in the crossing"),
        (150, SeaEvent.Fleet, "Treasure fleet", "Catch the gold sails for silver"),
        (225, SeaEvent.Storm, "Squall", "Dodge lightning or lure beasts into it"),
        (300, SeaEvent.Admiral, "The Red Admiral", "Sink the armored crab for a bounty"),
        (390, SeaEvent.Hunt, "Golden quarry", "Chase the gilded ray"),
        (480, SeaEvent.Ghosts, "Ghost waters", "Phantoms yield extra XP"),
        (570, SeaEvent.Migration, "Crab migration", "Find a gap in the crossing"),
        (660, SeaEvent.Fleet, "Treasure fleet", "Catch the gold sails for silver"),
        (750, SeaEvent.Storm, "Squall", "Dodge lightning or lure beasts into it"),
        (840, SeaEvent.Ghosts, "Ghost waters", "Phantoms yield extra XP")
    ];
    public Vector2 StrikePoint { get; private set; }
    public float StrikeIn { get; private set; }
    public const float StrikeWarning = 1.7f, StrikeRadius = 165;
    int nextEvent;
    bool warned;
    public SeaEvent Weather { get; private set; }
    public float EventLeft { get; private set; }
    public bool AdmiralSlain { get; private set; }
    public List<Prize> Fleet { get; } = new();
    public string EventTitle => Weather == SeaEvent.Calm ? "" : Schedule[nextEvent - 1].Name;
    public string Forecast => nextEvent < Schedule.Length
        ? $"{Schedule[nextEvent].Name} in {Math.Ceiling(Schedule[nextEvent].Start - CombatTime)}s"
        : BossSpawned ? "No sails on the horizon" : $"Crownclaw in {Math.Ceiling(SpawnDirector.BossArrivalSeconds - CombatTime)}s";

    void UpdateEvents(float dt)
    {
        if (!warned && CombatTime >= SpawnDirector.BossArrivalSeconds - 12)
        {
            warned = true;
            Events.Add(new("thunder", Position));
            Notice("The water trembles  ·  Crownclaw approaches");
        }
        if (nextEvent < Schedule.Length && CombatTime >= Schedule[nextEvent].Start)
        {
            var wave = Schedule[nextEvent++];
            Weather = wave.Kind;
            EventLeft = Weather == SeaEvent.Admiral ? 70 : Weather == SeaEvent.Migration ? 18 : 35;
            Notice(wave.Name + "  ·  " + wave.Hint);
            Events.Add(new(Weather == SeaEvent.Storm ? "thunder" : "bell", Position));
            float angle = Random.Range(0, MathF.Tau);
            var course = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var side = new Vector2(-course.Y, course.X);
            if (Weather == SeaEvent.Migration)
            {
                for (int i = -8; i <= 8; i++)
                {
                    if (i == 1 || !Spawn(EnemyKind.Crab)) continue;
                    var crab = Enemies[^1];
                    crab.Position = World.Slide(Position, Position - course * Random.Range(730, 920) + side * (i * 85), 35);
                    crab.Role = Role.Migrant;
                    crab.Direction = course;
                    crab.SpeedMultiplier = 1.75f;
                }
            }
            if (Weather == SeaEvent.Fleet)
                for (int i = -1; i <= 1; i++)
                    Fleet.Add(new() { Position = World.Slide(Position, Position + course * 520 + side * (i * 210), 60), Direction = course });
            if (Weather is SeaEvent.Admiral or SeaEvent.Hunt && Spawn(Weather == SeaEvent.Hunt ? EnemyKind.Ray : EnemyKind.Crab))
            {
                var foe = Enemies[^1];
                bool golden = Weather == SeaEvent.Hunt;
                foe.Role = golden ? Role.Golden : Role.Admiral;
                foe.Health = foe.MaxHealth = golden ? 110 : 340;
                foe.SpeedMultiplier = golden ? 1.16f : 1.65f;
            }
        }
        if (Weather == SeaEvent.Calm) return;
        EventLeft -= dt;
        if (Weather == SeaEvent.Storm)
        {
            if (StrikeIn == 0 && EventLeft > StrikeWarning)
            {
                StrikeIn = StrikeWarning;
                StrikePoint = World.Slide(Position, Position + Velocity * .8f, 40);
            }
            else if (StrikeIn > 0 && (StrikeIn -= dt) <= 0)
            {
                Events.Add(new("arc", StrikePoint - new Vector2(80, 780), 0, StrikePoint));
                Events.Add(new("explosion", StrikePoint, StrikeRadius));
                if (Vector2.Distance(StrikePoint, Position) < StrikeRadius) DamagePlayer(16);
                foreach (var foe in Enemies)
                    if (Vector2.Distance(foe.Position, StrikePoint) < StrikeRadius + foe.Radius) Hit(foe, 48);
                StrikeIn = -3.5f;
            }
            else if (StrikeIn < 0) StrikeIn = Math.Min(0, StrikeIn + dt);
        }
        for (int i = Fleet.Count - 1; i >= 0; i--)
        {
            var prize = Fleet[i];
            var motion = World.Avoid(prize.Position, prize.Direction, 48, i);
            prize.Position = World.Slide(prize.Position, prize.Position + motion * (125 * dt), 48);
            if (Vector2.Distance(Position, prize.Position) > 95) continue;
            Fleet.RemoveAt(i);
            Earn(2);
            Xp += 8;
            Notice("Prize taken  ·  +2 silver and 8 XP");
        }
        if (EventLeft <= 0 || (Weather == SeaEvent.Fleet && Fleet.Count == 0) ||
            (Weather == SeaEvent.Hunt && !Enemies.Any(e => e.Role == Role.Golden)) ||
            (Weather == SeaEvent.Admiral && !Enemies.Any(e => e.Role == Role.Admiral)))
        {
            StrikeIn = 0;
            Fleet.Clear();
            Enemies.RemoveAll(e => e.Role is Role.Golden or Role.Admiral);
            Weather = SeaEvent.Calm;
        }
    }
}
