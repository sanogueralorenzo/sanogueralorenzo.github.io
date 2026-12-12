using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public int IslandsVisited { get; private set; }
    public int Sights { get; private set; }
    public int Crew { get; private set; }
    public float Tailwind { get; private set; }
    public float Rally { get; private set; }
    public float ChartTime { get; private set; }
    public bool AtDock { get; private set; }
    public bool Departed { get; private set; }
    public bool Charted(Place p) => World.Discovered.Contains(p.Id) || ChartTime > 0;
    public float ChartScale => ChartTime > 0 ? 36 : 17;
    public bool Fresh(Place p) => !World.Depletion.ContainsKey(p.Id);
    public void Notice(string message) => Events.Add(new("notice", Position, Message: message));
    public void Earn(int coins)
    {
        SilverEarned += coins;
        Events.Add(new("silver", Position, coins));
    }
    public static string Service(Place p) => p.Kind switch
    {
        PlaceKind.Whirlpool => "Slipstream  ·  warp",
        PlaceKind.Harbor => "Home port",
        _ => p.Landmark switch
        {
            LandmarkKind.Lighthouse => "Beacon  ·  reveal chart",
            LandmarkKind.Prison => "Prison  ·  rescue crew",
            LandmarkKind.SeaCave => "Cave  ·  guarded chest",
            LandmarkKind.Watchtower => "Lookout  ·  forecast",
            LandmarkKind.Tavern => "Tavern  ·  repairs",
            LandmarkKind.Windmill => "Mill  ·  tailwind",
            LandmarkKind.MarketStall => "Market  ·  supplies",
            LandmarkKind.AncientArch => "Arch  ·  insight",
            _ => ""
        }
    };

    void Explore(float dt)
    {
        ChartTime = Math.Max(0, ChartTime - dt);
        Tailwind = Math.Max(0, Tailwind - dt);
        Rally = Math.Max(0, Rally - dt);
        float harborRange = Vector2.Distance(Position, StartingArea.Harbor);
        Departed |= harborRange > 800;
        AtDock = Departed && harborRange < 460 && !FightingBoss;
        foreach (var p in World.Places)
        {
            float range = Vector2.Distance(Position, p.Position);
            if (range < 780 + p.Radius || ChartTime > 0) World.Discovered.Add(p.Id);
            if (!Fresh(p)) continue;
            if (p.Kind == PlaceKind.Whirlpool && range < 74 && !FightingBoss && Weather != SeaEvent.Admiral)
            {
                var from = Position;
                var dir = OceanWorld.Unit(Velocity, Vector2.UnitX);
                World.Stream(from + dir * 3300);
                for (int i = 0; i < 36; i++)
                {
                    var exit = from + dir * 3300 + new Vector2(MathF.Cos(i * 2.4f), MathF.Sin(i * 2.4f)) * (i * 42);
                    if (!World.IsWater(exit, 200) || World.Places.Any(x => x.Kind == PlaceKind.Whirlpool && Vector2.Distance(exit, x.Position) < 350)) continue;
                    World.Depletion[p.Id] = 1;
                    Position = exit;
                    World.Stream(exit);
                    Shots.Clear();
                    Invulnerable = 3;
                    ChartTime = 15;
                    Events.Add(new("warp", exit));
                    Notice("Through the maelstrom  ·  new waters charted");
                    return;
                }
                World.Stream(from);
            }
            if (p.Kind != PlaceKind.Island || range > p.Radius * 1.04f + 165 ||
                !OceanWorld.Overlap(p, Position, 165, out _, out _)) continue;
            IslandsVisited++;
            if (p.Id != "home:island")
            {
                Xp += 4;
                Events.Add(new("landfall", Position, 4));
            }
            World.Depletion[p.Id] = 1;
            Sights |= 1 << (int)p.Landmark;
            switch (p.Landmark)
            {
                case LandmarkKind.Lighthouse:
                    ChartTime = 60;
                    Notice("Beacon lit  ·  expanded chart for 60s");
                    break;
                case LandmarkKind.Prison:
                    if (Crew < 3) { Crew++; Notice("Sailor rescued  ·  +8% reload this voyage"); }
                    else { Earn(3); Notice("Crew rescued  ·  3 silver"); }
                    break;
                case LandmarkKind.Watchtower:
                    Notice("Lookout  ·  " + Forecast);
                    ChartTime = Math.Max(30, ChartTime);
                    break;
                case LandmarkKind.SeaCave:
                    if (BossSlain)
                    {
                        Earn(2);
                        Notice("Abandoned treasure  ·  +2 silver");
                    }
                    else if (Spawn(EnemyKind.Crab))
                    {
                        var guard = Enemies[^1];
                        guard.Role = Role.Guard;
                        guard.Health = guard.MaxHealth = 75;
                        guard.SpeedMultiplier = 1.65f;
                        guard.Position = World.Slide(Position, Position + OceanWorld.Unit(Position - p.Position) * 340, 55);
                        Notice("Cave guardian  ·  defeat it for 18 XP and 2 silver");
                    }
                    break;
                case LandmarkKind.Tavern:
                    Heal(35);
                    Rally = 30;
                    Notice("Tavern  ·  hull patched and rapid fire for 30s");
                    break;
                case LandmarkKind.MarketStall:
                    Rerolls++;
                    Notice("Market supplies  ·  +1 reroll");
                    break;
                case LandmarkKind.Windmill:
                    Tailwind = 35;
                    Notice("Fair wind  ·  free boost for 35s");
                    break;
                case LandmarkKind.AncientArch:
                    Xp += 16;
                    Notice("Ancient knowledge  ·  +16 XP");
                    break;
                default: continue;
            }
            Events.Add(new("discovery", Position));
        }
    }
}
