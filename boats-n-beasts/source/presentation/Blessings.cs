using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color[] GiftTints = [new("c2a2ff"),new("52e3db"),new("ff8961")];
    static readonly string[] GiftMoves = ["Your hits chain lightning", "Your boosts and dodges", "Your hits ignite foes"];
    static readonly string[] GiftResults = ["to another enemy.", "release a tidal wave.", "for lingering damage."];

    string GiftName => run.Gift.ToString().Replace(", "," + ");
    string WaveAction => run.Beach == null ? "Boost" : "Dodge";
    string GiftHint => run.Gift switch
    {
        Blessing.Storm => "Hits chain lightning",
        Blessing.Tide => $"{WaveAction} for waves",
        Blessing.Ember => "Hits ignite foes",
        Blessing.Ember | Blessing.Tide => $"{WaveAction} for fire waves",
        Blessing.Storm | Blessing.Tide => $"{WaveAction} for lightning",
        Blessing.Storm | Blessing.Ember => "Lightning spreads fire",
        _ => ""
    };

    void Blessings()
    {
        DrawRect(Canvas,new(Dark,.77f));
        bool link = run.Gift != Blessing.None;
        Label(link ? "T H E   S E C O N D   L I G H T" : "T H E   F I R S T   L I G H T",720,49,18,Brass,bold);
        var reward = run.BeaconReward;
        string health = reward.Healing > 0 ? $"+{reward.Healing:0.#} HP" : "Full health";
        if (reward.Bonus > 0) health += $"   ·   {reward.Bonus:0.#} from Nell’s bell";
        Label(health,228,49,19,SeaGlass,bold,394,true);
        Label($"+{reward.Silver} silver   ·   {log.Silver} in purse",1212,49,19,Brass,bold,394,true);
        string signal = link ? "Two lights burning. One more to bring me home." : "Meet me at the last light.";
        Label($"“{signal}”  — Mara",720,98,26,SeaGlass,title,1020,true);
        Label(link ? $"Bind a gift to {run.Gift}" : "A gift from the tide",720,171,51,Paper,title,950,true);
        Label(link ? "Keep both powers through the last passage." : "Choose a blessing to carry at sea and ashore.",720,230,23,Paper);
        for (int i=0;i<3;i++)
        {
            var gift = (Blessing)(1<<i);
            if (run.Gift.HasFlag(gift)) continue;
            int index = buttons.Count;
            bool active = focus == index;
            float lift = active ? 18 : 0;
            float x = link ? 499+index*442 : 354+index*366, y = 513-lift;
            var tint = GiftTints[i];
            var r = new Rect2(x-164,y-196,328,451);
            buttons.Add((r.GrowSide(Side.Bottom,lift),() =>
            {
                run.Choose(gift);
                sound.Cue("choice");
                ShowPage(Page.Play);
                heldSteering = Steering();
                Say(link ? "Mara" : "Nell", link ? "Two notes together. I heard you all the way out here." :
                    run.Beach!.Sailcloth ? "Spread your sailcloth here. The wind will carry you to the pier." :
                    "Catch the wind at the sailmaker’s loft. Glide to your ship.");
            },null));
            Frame(r.Grow(5),Dark,active ? Brass : new(tint,.4f),33);
            Frame(r,Ink.Lerp(tint,pressed == index ? .34f : active ? .14f : .04f),active ? Paper : new(tint,.4f),30);
            Frame(r.Grow(-9),Colors.Transparent,new(tint,.37f),23);
            for (int k=-1;k<=1;k+=2)
            {
                Jewel(new(x+142*k,y+32),7,tint);
                Jewel(new(x+142*k,y-153),3,Brass);
                Jewel(new(x+142*k,y+212),3,Brass);
            }
            Sigil(new(x,y-61),gift,tint,active);
            Label(gift.ToString(),x,y+77,38,Paper,title,280);
            Divider(x,y+115,197);
            var lines = (run.Gift | gift) switch
            {
                Blessing.Ember | Blessing.Tide => ("Boost and dodge waves", "set enemies ablaze."),
                Blessing.Storm | Blessing.Tide => ("Boost and dodge waves", "carry lightning."),
                Blessing.Storm | Blessing.Ember => ("Chain lightning spreads", "fire between enemies."),
                _ => (GiftMoves[i],GiftResults[i])
            };
            Label(lines.Item1,x,y+153,21,Paper,bold,284);
            Label(lines.Item2,x,y+186,21,Paper,bold,284);
            if (active)
            {
                if (link) Label($"{gift}   ·   {GiftMoves[i]} {GiftResults[i]}",720,818,21,SeaGlass,bold,960,true);
                Jewel(new(x,y+258),18,Dark);
                Jewel(new(x,y+258),13,Brass);
                Jewel(new(x,y+258),7,Paper);
            }
        }
    }

    void Sigil(Vector2 p, Blessing gift, Color tint, bool active)
    {
        float time = active && !log.Still ? clock : 0;
        DrawCircle(p,99,Dark);
        for (int i=0;i<16;i++)
        {
            var axis = Vector2.FromAngle(i*Mathf.Pi/8+time*.16f);
            var side = axis.Orthogonal()*5;
            var at = p+axis*93;
            DrawColoredPolygon([at-side,p+axis*(i%2==0?110:102),at+side],i%2==0 ? Brass : tint);
            DrawLine(p+axis*65,p+axis*89,new(tint,.35f),2,true);
        }
        DrawArc(p,97,0,Mathf.Tau,96,Brass,2,true);
        DrawArc(p,89,0,Mathf.Tau,96,new(tint,.45f),1.5f,true);
        for (int i=8;i>0;i--) DrawCircle(p,i*10,new(tint,.037f));
        void Shape(Color color, params Vector2[] points)
        {
            for (int i=0;i<points.Length;i++) points[i]+=p;
            DrawColoredPolygon(points,color);
        }
        switch (gift)
        {
            case Blessing.Storm:
                Shape(tint,new(0,-65),new(43,-65),new(10,-8),new(47,-8),new(-27,73),new(-7,14),new(-46,14));
                Shape(Paper,new(0,-65),new(20,-65),new(-12,-2),new(18,-2),new(-27,73),new(-7,14),new(-46,14));
                Jewel(p+new Vector2(53,32),6,Brass);
                Jewel(p+new Vector2(-47,-39),9,Paper);
                break;
            case Blessing.Tide:
                for (int k=0;k<3;k++)
                {
                    var origin = p+Vector2.FromAngle(k*Mathf.Tau/3)*29;
                    var last = origin;
                    for (int j=1;j<=44;j++)
                    {
                        float f=j/44f;
                        var q = origin+Vector2.FromAngle(k*Mathf.Tau/3+5*f-4.1f)*f*55;
                        DrawLine(last,q,k==1 ? Paper : tint,3+Mathf.Sin(f*Mathf.Pi)*12,true);
                        last=q;
                    }
                    DrawCircle(origin,6,Brass);
                }
                break;
            case Blessing.Ember:
                Shape(tint,new(-44,32),new(-52,-20),new(-26,-4),new(-9,-75),new(21,-5),new(43,-38),new(50,13),new(35,48),new(0,65));
                Shape(Brass,new(-35,17),new(-16,22),new(-4,-30),new(14,19),new(34,-4),new(29,38),new(0,65));
                Shape(Paper,new(0,9),new(16,43),new(0,65),new(-16,43));
                Jewel(p+new Vector2(21,-59),6,Brass);
                break;
        }
    }
}
