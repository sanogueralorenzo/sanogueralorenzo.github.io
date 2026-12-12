using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    void UpdateWeapons(float dt)
    {
        var forward = new Vector2(MathF.Sin(Heading), -MathF.Cos(Heading));
        for (int w = 0; w < Weapons.Length; w++)
        {
            Cooldowns[w] = Math.Max(0, Cooldowns[w] - dt * FireRateMultiplier);
            int rank = Weapons[w];
            if (rank == 0 || Cooldowns[w] > 0 || Shots.Count >= 360) continue;
            float range = w == 4 ? WhirlpoolRadius : w == 3 ? 285 * Area : 570 * Area;
            var target = Enemies.Where(e => e.Health > 0 && Vector2.DistanceSquared(e.Position, Position) < range * range)
                .OrderBy(e => Vector2.DistanceSquared(e.Position,Position)).FirstOrDefault();
            if (w == 2)
            {
                if (Velocity.Length() < Speed * .2f || Shots.Count(s => !s.Hostile && s.Kind == WeaponKind.Mine && s.Life > 0) >= 8) continue;
                var stern = Position - forward * 70;
                if (!World.IsWater(stern, 12)) continue;
                Shots.Add(new() { Kind = WeaponKind.Mine, Position = stern, Previous = stern, Damage = 38, Life = 10, Radius = (109+(rank-1)*30)*Area });
                Events.Add(new("mineDrop",stern));
            }
            else
            {
                if (target == null) continue;
                float damage = (w == 0 ? 15 : w == 1 ? 13 : w == 4 ? 11 + rank * 2 : w == 5 ? 23 : 18);
                if (w == 5)
                {
                    Events.Add(new("magic", Position));
                    var aim = OceanWorld.Unit(target.Position - Position, forward);
                    float distance = Math.Min(48, Vector2.Distance(Position, target.Position) * .55f);
                    for (int orb = 0; orb < rank; orb++)
                    {
                        float spread = (orb-(rank-1)/2f)*.3f;
                        var dir = new Vector2(aim.X*MathF.Cos(spread)-aim.Y*MathF.Sin(spread),aim.X*MathF.Sin(spread)+aim.Y*MathF.Cos(spread));
                        var start = Position + dir * distance;
                        Shots.Add(new() { Kind=WeaponKind.Arcane, Position=start, Previous=start, Velocity=dir*400, Damage=damage, Life=2.4f*Area, Radius=12 });
                    }
                }
                else if (w == 4)
                {
                    Events.Add(new("aura", Position, range));
                    foreach (var e in Enemies)
                    {
                        if (e.Health <= 0) continue;
                        float distance = Vector2.Distance(e.Position, Position);
                        if (Weapons[1] > 0 && distance < range * 1.8f && distance > range * .7f)
                            e.Pull = .32f;
                        if (distance > range + e.Radius) continue;
                        if (Weapons[3] > 0) Events.Add(new("arc", Position, 0, e.Position));
                        Hit(e, Weapons[3] > 0 ? damage + 5 : damage);
                    }
                }
                else if (w == 3)
                {
                    Vector2 from = Position; var chain = new HashSet<int>(); Enemy? hit = target;
                    for (int i = 0; i < 2 + rank && hit != null; i++)
                    {
                        chain.Add(hit.Id); Events.Add(new("arc", from, 0, hit.Position)); Hit(hit, damage);
                        from = hit.Position;
                        hit = Enemies.Where(e => e.Health > 0 && !chain.Contains(e.Id) && Vector2.DistanceSquared(e.Position,from) < MathF.Pow(180*Area,2)).OrderBy(e => Vector2.DistanceSquared(e.Position,from)).FirstOrDefault();
                    }
                }
                else
                {
                    var mount = Position + forward * 48;
                    if (Vector2.DistanceSquared(Position, target.Position) < 95 * 95) mount = Position;
                    var dir = OceanWorld.Unit(target.Position - mount, forward);
                    int count = w == 0 ? rank : 1;
                    for (int i=0;i<count;i++)
                    {
                        var start = mount + dir*24 + new Vector2(-dir.Y,dir.X)*((i-(count-1)/2f)*9);
                        Shots.Add(new() { Kind=(WeaponKind)w, Position=start, Previous=start, Velocity=dir*(w==1?580:650), Damage=damage, Life=(w==0?2.4f:1.15f)*Area, Radius=6, Pierce=w==1?1:0, Bounces=w==0?1:0 });
                    }
                    Events.Add(new(w==0?"shot":"harpoon",mount));
                }
            }
            Cooldowns[w] = (w==0?.85f:w==1?1.3f:w==2?2.4f:w==4?.6f:w==5?1.42f:1.55f)
                / (1+ReloadRank*.12f);
        }
    }
    static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
    {
        var v=b-a; float t=v.LengthSquared()>0?Math.Clamp(Vector2.Dot(p-a,v)/v.LengthSquared(),0,1):0;
        return Vector2.Distance(p,a+t*v);
    }
    void UpdateShots(float dt)
    {
        foreach (var s in Shots)
        {
            if (s.Life<=0) continue;
            if (s.Kind == WeaponKind.Arcane && !s.Hostile)
            {
                var target = Enemies.Where(e=>e.Health>0 && Vector2.DistanceSquared(e.Position,s.Position)<650*650*Area*Area).OrderBy(e=>Vector2.DistanceSquared(e.Position,s.Position)).FirstOrDefault();
                if (target != null)
                {
                    var offset = target.Position - s.Position;
                    var aim = OceanWorld.Unit(offset, s.Velocity / 400);
                    float turn = offset.LengthSquared() < 120 * 120 ? 1 : 1 - MathF.Exp(-dt * 10);
                    s.Velocity = OceanWorld.Unit(Vector2.Lerp(s.Velocity / 400, aim, turn), aim) * 400;
                }
            }
            s.Previous=s.Position; s.Position+=s.Velocity*dt; s.Life-=dt; s.Age+=dt;
            if (s.Hostile)
            {
                // Boss bombs pass over boats and terrain, then burst at their fixed landing point.
                if (s.Life <= 0)
                {
                    s.Position = s.Target;
                    Events.Add(new("bossExplosion", s.Target, s.Radius));
                    if (Vector2.Distance(Position, s.Target) < s.Radius + 23)
                        DamagePlayer(s.Damage);
                }
                continue;
            }
            if (s.Life<=0) continue;
            if (s.Kind==WeaponKind.Mine)
            {
                if (Weapons[5] > 0 && s.Age > .45f)
                {
                    var quarry = Enemies.Where(e => e.Health > 0).MinBy(e => Vector2.DistanceSquared(e.Position, s.Position));
                    if (quarry != null && Vector2.Distance(quarry.Position, s.Position) < 670 * Area)
                        s.Velocity = World.Avoid(s.Position, OceanWorld.Unit(quarry.Position - s.Position), 12, 0) * 210;
                    else s.Velocity = Vector2.Zero;
                    s.Position = World.Slide(s.Previous, s.Position, 12);
                }
                if (s.Life>0 && s.Age>=.5f && Enemies.Any(e=>e.Health>0 && Vector2.Distance(e.Position,s.Position)<55+e.Radius))
                {
                    s.Life=0; Events.Add(new("explosion",s.Position,s.Radius));
                    foreach(var e in Enemies) if(e.Health>0 && Vector2.Distance(e.Position,s.Position)<s.Radius+e.Radius) Hit(e,s.Damage);
                }
                continue;
            }
            var obstacle=World.Places.FirstOrDefault(p=>OceanWorld.IsSolid(p) && OceanWorld.Overlap(p,s.Position,2,out _,out _));
            if(obstacle!=null)
            {
                if(s.Kind==WeaponKind.Cannon && s.Bounces>0)
                {
                    OceanWorld.Overlap(obstacle,s.Position,2,out var normal,out _);
                    s.Velocity=Vector2.Reflect(s.Velocity,normal); s.Position=s.Previous+normal*3; s.Bounces--;
                    Events.Add(new("ricochet",s.Position));
                }
                else s.Life=0;
                continue;
            }
            foreach(var e in Enemies)
            {
                if(e.Health<=0 || s.Hit.Contains(e.Id) || SegmentDistance(e.Position,s.Previous,s.Position)>e.Radius+s.Radius) continue;
                s.Hit.Add(e.Id); Hit(e,s.Damage);
                if(s.Kind==WeaponKind.Harpoon && e.Health>0)
                {
                    e.Pull=.4f; Events.Add(new("pull",Position,Weapons[1],e.Position));
                }
                if(s.Kind==WeaponKind.Cannon && s.Bounces>0)
                {
                    var next=Enemies.Where(other=>other.Health>0 && !s.Hit.Contains(other.Id) && Vector2.DistanceSquared(other.Position,e.Position)<320*320*Area*Area).OrderBy(other=>Vector2.DistanceSquared(other.Position,e.Position)).FirstOrDefault();
                    // An isolated hit ends here; reversing looks like the monster firing back.
                    if (next == null)
                    {
                        if (Weapons[3] > 0 && e.Health > 0)
                        {
                            Events.Add(new("arc", Position, 0, e.Position));
                            Hit(e, 9);
                        }
                        s.Life = 0;
                        break;
                    }
                    if (Weapons[3] > 0)
                    {
                        Events.Add(new("arc", e.Position, 0, next.Position));
                        Hit(next, 12);
                    }
                    s.Position=e.Position;
                    s.Velocity=OceanWorld.Unit(next.Position-e.Position)*650;
                    s.Bounces--; Events.Add(new("ricochet",s.Position)); break;
                }
                if(s.Pierce--<=0) { s.Life=0; break; }
            }
        }
    }
}
