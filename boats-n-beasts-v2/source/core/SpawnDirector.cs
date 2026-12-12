namespace BoatsNBeasts.Core;

// Time sets population and replenishment; sailing farther never accelerates combat.
public sealed class SpawnDirector
{
    public const float BossArrivalSeconds = 16 * 60;
    public const int BossEscortCount = 8;
    public float Credits, Clock;
    static readonly (float Seconds, float Count, float Income)[] Stages =
    [ (0, 4, .36f), (60, 7, .50f), (180, 12, .78f), (300, 18, 1.15f),
      (480, 26, 1.65f), (660, 34, 2.3f), (840, 45, 3.3f), (960, 54, 4f) ];

    static (float Count, float Income) At(float seconds)
    {
        for (int i = 1; i < Stages.Length; i++)
        {
            var a = Stages[i - 1]; var b = Stages[i];
            if (seconds > b.Seconds) continue;
            float t = Math.Clamp((seconds - a.Seconds) / (b.Seconds - a.Seconds), 0, 1);
            return (a.Count + (b.Count - a.Count) * t, a.Income + (b.Income - a.Income) * t);
        }
        return (Stages[^1].Count, Stages[^1].Income);
    }
    public int Target(float seconds) => (int)At(seconds).Count;
    public float Income(float seconds) => At(seconds).Income;
    public EnemyKind Kind(float seconds, float roll)
    {
        float puffer = .8f * Math.Clamp((seconds - 45) / 80, 0, 1);
        float serpent = .65f * Math.Clamp((seconds - 180) / 80, 0, 1);
        float ray = .55f * Math.Clamp((seconds - 300) / 80, 0, 1);
        float choice = roll * (1 + puffer + serpent + ray);
        if (choice < 1) return EnemyKind.Crab;
        if (choice < 1 + puffer) return EnemyKind.Puffer;
        return choice < 1 + puffer + serpent ? EnemyKind.Serpent : EnemyKind.Ray;
    }
    public int Tick(float dt, float seconds, int count, bool boss = false)
    {
        // Smooth minute-long swells leave breathing room. Never bank a burst of enemies.
        float pressure = .75f + .25f * MathF.Sin(seconds * MathF.Tau / 60);
        int target = boss ? BossEscortCount : Target(seconds);
        Credits = Math.Min(Credits + dt * Income(seconds) * pressure * (boss ? .45f : 1), 1);
        Clock += dt;
        if (Clock < .2f || Credits < 1 || count >= target) return 0;
        Clock = 0; Credits -= 1; return 1;
    }
}
