using System.Numerics;
namespace BoatsNBeasts.Core;

public enum CueShape { Disc, Fan, Lane, Ring }

public sealed class AttackCue(Enemy owner, Vector2 position, float radius, float duration, float damage,
    CueShape shape = CueShape.Disc, float length = 0, float halfAngle = 0, Vector2 direction = default)
{
    public Enemy Owner => owner;
    public Vector2 Position => position;
    public Vector2 Direction { get; } = direction == default ? owner.Direction : direction;
    public CueShape Shape => shape;
    public float Radius => radius;
    public float Length => length;
    public float HalfAngle => halfAngle;
    public float Progress => Math.Min(elapsed / duration, 1);
    public float Remaining => duration-elapsed;
    internal float Elapsed => elapsed;
    internal float Damage => damage;
    float elapsed;

    public bool Contains(Vector2 point)
    {
        var delta = point - Position;
        float forward = Vector2.Dot(delta, Direction);
        if (Shape == CueShape.Lane)
            return forward >= 0 && forward <= Length &&
                MathF.Abs(delta.X * Direction.Y - delta.Y * Direction.X) <= Radius;
        float distance = delta.Length();
        if (distance > Radius) return false;
        return Shape switch
        {
            CueShape.Fan => forward >= distance * MathF.Cos(HalfAngle),
            CueShape.Ring => distance >= Length,
            _ => true
        };
    }

    internal bool Lands(float dt, List<GameEvent> events)
    {
        elapsed += dt;
        if (elapsed < duration) return false;
        events.Add(Shape switch
        {
            CueShape.Fan => new("swipe", Position, Radius, Position + Direction * Radius, HalfAngle),
            CueShape.Lane => new("swipe", Position, Radius, Position + Direction * Length),
            CueShape.Ring => new("note", Position, Radius),
            _ => new(Owner.Kind == EnemyKind.Bloom ? "bloomExplosion" : "slam", Position, Radius)
        });
        return true;
    }
}
