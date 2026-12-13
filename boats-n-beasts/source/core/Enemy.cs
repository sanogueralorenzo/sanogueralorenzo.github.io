using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Enemy
{
    public int Id;
    public EnemyKind Kind;
    public Vector2 Position, Direction;
    public float Health, MaxHealth, Time, AttackClock, HitFlash, Pull, Burn;
    public float SpeedMultiplier = 1;
    public const float BloomFuseDuration = 1.05f, EmergenceDuration = .45f;
    const float DiveDuration = .18f;
    public bool Emerging => Time < EmergenceDuration;
    public float Radius => Kind == EnemyKind.Vesper ? 74 : Kind == EnemyKind.Cantor ? 31 : 27;
    public float SwimSpeed => (Kind == EnemyKind.Knell ? 83 : Kind == EnemyKind.Bloom ? 105
        : Kind == EnemyKind.Cantor ? 111 : Kind == EnemyKind.Quill ? 135 : 73) * SpeedMultiplier;
    public float Telegraph { get; private set; }
    public float Windup => Telegraph > 0 ? 1 - Telegraph / windupDuration : 0;
    public float Recovery => recoveryDuration > 0 ? recovery / recoveryDuration : 0;
    public float Fuse => Kind == EnemyKind.Bloom ? Telegraph : 0;
    public float Dash => Kind == EnemyKind.Quill && Telegraph <= DiveDuration ? Telegraph : 0;
    float windupDuration, recovery, recoveryDuration, diveLength;

    internal void ResetAttack()
    {
        Telegraph = recovery = 0;
        Pull = 0;
        AttackClock = .65f;
    }

    internal void Prepare(float duration, float pause, float interval)
    {
        Telegraph = windupDuration = duration;
        recoveryDuration = pause;
        AttackClock = interval;
    }

    internal bool Committed(float dt, out Vector2 dive)
    {
        AttackClock -= dt;
        dive = default;
        if (Telegraph > 0)
        {
            float before = Telegraph;
            Telegraph = Math.Max(0, Telegraph - dt);
            if (Kind == EnemyKind.Quill && Telegraph < DiveDuration)
                dive = Direction * (diveLength * (Math.Min(before, DiveDuration) - Telegraph) / DiveDuration);
            if (Telegraph == 0) recovery = recoveryDuration;
            return true;
        }
        recovery = Math.Max(0, recovery - dt);
        return recovery > 0;
    }

    internal bool TryAttack(bool sea, float distance, List<AttackCue> cues, List<GameEvent> events)
    {
        if (AttackClock > 0) return false;
        string sound;
        switch (Kind)
        {
            case EnemyKind.Knell when distance <= (sea ? 205 : 142):
                Prepare(.83f, .72f, 2.45f);
                cues.Add(new(this, Position, sea ? 267 : 183, Telegraph, sea ? 7 : 5, CueShape.Fan, halfAngle: MathF.PI / 3));
                sound = "knell";
                break;
            case EnemyKind.Bloom when distance <= (sea ? 200 : 155):
                Prepare(BloomFuseDuration, .96f, 3.05f);
                cues.Add(new(this, Position, sea ? 248 : 210, Telegraph, sea ? 11 : 7));
                sound = "bloom";
                break;
            case EnemyKind.Quill when distance <= (sea ? 485 : 340):
                Prepare(.8f, 1.05f, 2.75f);
                diveLength = distance + (sea ? 140 : 112);
                cues.Add(new(this, Position, sea ? 74 : 53, Telegraph, sea ? 7 : 6, CueShape.Lane, diveLength));
                sound = "quill";
                break;
            case EnemyKind.Cantor when distance <= (sea ? 515 : 415):
                Prepare(1.44f, .85f, 3.55f);
                float step = sea ? 207 : 178;
                float inner = sea ? 147 : 87;
                cues.Add(new(this, Position, inner + step, .88f, sea ? 6 : 5, CueShape.Ring, inner));
                cues.Add(new(this, Position, inner + 2 * step, Telegraph, sea ? 6 : 5, CueShape.Ring, inner + step));
                sound = "cantor";
                break;
            default:
                return false;
        }
        events.Add(new(sound, Position, Telegraph));
        return true;
    }
}
