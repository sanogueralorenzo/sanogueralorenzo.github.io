using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Cove
{
    public static readonly Vector2[] Keys=[new(-725,120),new(762,-120),new(0,-760)];
    public static readonly Vector2[] Shells=[new(-789,185),new(837,-153),new(-68,-824)];
    public static readonly Vector2 Pier=new(0,412);
    public Vector2 At=Pier, Facing=-Vector2.UnitY;
    public float Steps,Speed;
    public static readonly Isle[] Bells=[Isle.Moonwell,Isle.Crown,Isle.Glass];
    public int Phrase {get;private set;}
    public Isle Last {get;private set;}
    public float Ring {get;private set;}
    int held=-1;

    public static Isle Passage(Sailing boat)
    {
        if (boat.Speed>250) return Isle.None;
        foreach(var place in boat.World.Islands.Values)
            if (place.Isle!=Isle.None && (place.Isle!=Isle.Moonwell || boat.Speed<110) && Vector2.Distance(boat.Position,place.Position)<place.Radius+235)
                return place.Isle;
        return Isle.None;
    }

    public Cove(Isle entrance,int phrase)
    {
        Phrase=phrase;
        int index=Array.IndexOf(Bells,entrance);
        if (index>=0) At=Keys[index]*.83f;
    }
    public bool AtPier => Vector2.Distance(At,Pier)<84;

    static bool Walkable(Vector2 point)
    {
        if (point.Y is >-223 and <-85 && (point.X is >-258 and <-82 or >84 and <244)) return false;
        if (point.Length()<274 || Math.Abs(point.X)<53 && point.Y is >0 and <454) return true;
        foreach (var key in Keys)
        {
            if (Vector2.DistanceSquared(point,key)<151*151) return true;
            var t=Math.Clamp(Vector2.Dot(point,key)/key.LengthSquared(),0,1);
            if (Vector2.Distance(point,key*t)<49) return true;
        }
        return false;
    }
    public Isle Move(Vector2 input,float dt)
    {
        Speed=Math.Min(1,input.Length());
        if (Speed>.01f) Facing=Vector2.Normalize(input);
        var delta=Facing*(Speed*246*dt);
        var old=At;
        foreach (var key in Keys)
        {
            var direction=Vector2.Normalize(key);
            float distance=Vector2.Dot(At,direction);
            if (distance<208 || distance>key.Length()+54) continue;
            float along=Vector2.Dot(delta,direction);
            if (Math.Abs(along)<delta.Length()*.95f || distance>key.Length()-116 && along>0) continue;
            var correction=direction*distance-At;
            if (correction.Length()>135) continue;
            delta=direction*along+OceanWorld.Unit(correction)*Math.Min(correction.Length(),.8f*Math.Abs(along));
        }
        if (Walkable(At+delta)) At+=delta;
        else if (Walkable(At+new Vector2(delta.X,0))) At.X+=delta.X;
        else if (Walkable(At+new Vector2(0,delta.Y))) At.Y+=delta.Y;
        Steps+=Vector2.Distance(At,old)*.048f;
        Ring=Math.Max(0,Ring-dt);
        if (held>=0 && Vector2.Distance(At,Shells[held])>95) held=-1;
        for (int i=0;i<Shells.Length;i++)
        {
            if (held==i || Vector2.Distance(At,Shells[i])>76) continue;
            held=i;
            Last=Bells[i];
            Ring=1;
            if (Phrase<3) Phrase=Last==SeaChart.Isles[Phrase]?Phrase+1:Last==Isle.Moonwell?1:0;
            return Last;
        }
        return Isle.None;
    }
}
