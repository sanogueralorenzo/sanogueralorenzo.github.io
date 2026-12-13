using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    void Festival()
    {
        Vector2 Cable(float t) => new(t * 1440, -165 + 263 * MathF.Pow(MathF.Abs(t * 2 - 1), 2));
        for (int i = 0; i < 60; i++)
            Line(Cable(i/60f), Cable((i+1)/60f), Ink, 4);
        for (int i = 0; i < 4; i++)
        {
            float size = i % 3 == 0 ? 1.16f : i % 3 == 1 ? .78f : .62f;
            var at = Cable(i < 3 ? .038f + i * .044f : .962f - (i-3) * .051f);
            DrawSetTransform(at, .093f * Mathf.Sin(clock*1.72f+i), Vector2.One * size);
            var top = new Vector2(0, i == 3 ? 93 : 63);
            Line(Vector2.Zero, top, Ink, 3);
            for(int j=0; j<5; j++) Disc(top,43+j*10,Alpha(Red,.045f));
            Line(top,top+Vector2.Down*62,Ink,4);
            Disc(top+Vector2.Down*48,5,Gold);
            DrawColoredPolygon([top+new Vector2(-3,53),top+new Vector2(3,53),top+new Vector2(6,74),top+new Vector2(-6,74)],Red);
            for(int j=-2;j<=2;j++)
                DrawArc(top+new Vector2(j*5,0),24-Math.Abs(j),0,Mathf.Tau,32,new("9b2e3d"),7,true);
            for(int j=-2;j<=2;j++)
                Disc(top+new Vector2(j*5,0),23-Math.Abs(j),Red.Lerp(Gold,.9f-.36f*Math.Abs(j)));
            for(int j=-1;j<=1;j+=2)
            {
                DrawRect(new(-13,top.Y+j*23-4,26,8),Ink);
                Line(top+new Vector2(-12,j*23),top+new Vector2(12,j*23),Gold,2);
            }
            Star(top,13,Ivory);
        }
        DrawSetTransform(Vector2.Zero);
    }
    void Front()
    {
        DrawPolygon([new(0,0), new(984,0), new(984,900), new(0,900)],
            [Alpha(Ink,.93f), Alpha(Ink,0), Alpha(Ink,0), Alpha(Ink,.93f)]);
        Festival();
        const float x = 369;
        float y = 226 + 4 * Mathf.Sin(clock * 1.35f);
        var center = new Vector2(x, y + 58);
        for (int i = 0; i < 72; i++)
        {
            float a = i * Mathf.Tau / 72;
            if (i is >= 14 and <= 22) continue;
            var d = Rad(a);
            Line(center + d * 228, center + d * (i % 9 == 0 ? 252 : i % 3 == 0 ? 241 : 234), Alpha(Gold, .44f), 1.7f);
            if (i % 9 == 0) Star(center + d * 261, 8, Gold);
        }
        Ring(center, 222, Alpha(Gold, .38f), 1);
        DrawArc(center, 242, 1.93f, 7.49f, 92, Alpha(Gold, .38f), 1, true);
        void Word(string word, float offset, int size, Color c)
        {
            float width = serif.GetStringSize(word, fontSize: size).X;
            float left = -width / 2;
            foreach (char ch in word)
            {
                float step = serif.GetStringSize(ch.ToString(), fontSize: size).X;
                float pos = left + step / 2;
                DrawSetTransform(new(x + pos, y + offset + pos * pos * .00042f), pos * .00084f);
                Text(ch.ToString(), 0, 0, size, c, true, 7);
                left += step;
            }
            DrawSetTransform(Vector2.Zero);
        }
        Word("BOATS", -56, 128, Ivory);
        Word("BEASTS", 103, 123, Gold);
        Text("’n’", x, y + 30, 49, Mint, true, 4);
        Rule(x - 154, y + 41, 75, Gold);
        Rule(x + 154, y + 41, 75, Gold);
        Disc(new(x, y + 222), 48, Ink);
        Ring(new(x, y + 222), 41, Gold, 2);
        Text("II", x, y + 218, 46, Ivory, true);
        Rule(x-199, 538, 48, Gold);
        Rule(x+199, 538, 48, Gold);
        Text("L A N T E R N    I S L E S", x, 538, 23, Mint, false, 2);
        Text("Circle the beasts. Cross your wake.", x, 577, 21, Ivory, false, 2);
        Button(x, 636, 354, captain.Unlocked(Run.Boat) ? "Set sail" : $"Sail {selected}", () => Launch(false), true);
        Button(x, 721, 354, "How to play", () => { help = true; Change(true); });
        Text(captain.Returns > 0 ? $"BEST  {captain.Best:N0}     /     BIGGEST HAUL  {captain.Biggest}" : "T H R E E    T I D E S    •    O N E    V O Y A G E", x, 793, 15, Ivory, false, 1);
        Plate(new(849, 697, 462, 132));
        bool available = captain.Unlocked(Run.Boat);
        string trait = Run.Boat switch
        {
            BoatKind.Trawler => "Wide net   /   Reinforced hull",
            BoatKind.Mage => "Long chains   /   Up to ×6",
            _ => "Fastest ship   /   Four hearts"
        };
        Button(896, 762, 60, "‹", () => Cycle(-1));
        Button(1264, 762, 60, "›", () => Cycle(1));
        Text((captain.Crowned(Run.Boat) ? "Royal " : "") + Run.Boat, 1080, 736, 30, available ? Ivory : Grey, true);
        Text(available ? trait : $"Bank tide {(int)Run.Boat} to unlock", 1080, 777, 17, available ? Mint : Gold);
        if (captain.Records[(int)Run.Boat] > 0) Text($"BEST    {captain.Records[(int)Run.Boat]:N0}", 1080, 804, 15, Gold);
        else for (int i = 0; i < 3; i++) Disc(new(1056 + 24 * i, 805), 4, (int)Run.Boat == i ? Gold : Grey);
        Button(1246, 61, 166, muted ? "Sound off" : "Sound on", ToggleSound);
    }
    void Cycle(int n)
    {
        var boat = (BoatKind)(((int)Run.Boat + n + 3) % 3);
        Run = new(Run.World.Seed, boat);
        ocean.Voyage = Run;
        if (!captain.Unlocked(boat)) return;
        selected = boat;
        SaveProgress();
    }
    void Instructions()
    {
        Plate(new(327, 96, 786, 709));
        Text("Captain’s guide", 720, 176, 50, Ivory, true);
        Rule(720, 232, 277, Gold);
        string[] lines = [
            "Drag a loop on the sea. Release to sail it.",
            "Or steer with WASD or arrows. Click to sail to a point.",
            "Cross your glowing trail to net everything inside.",
            "Pearls count for one, beasts for two. Big nets pay more.",
            "Dash through danger with Space or right-click.",
            "Dash across your wake for double points. Catches refill dash.",
            "Circle a star shrine to light its lantern.",
            "Each shrine restores one heart and gives five pearls once.",
            "Fill the hold, then loop the guardian.",
            "Bank at anchor or risk your score to double it next tide."
        ];
        for (int i = 0; i < lines.Length; i++)
            Text(lines[i], 720, 268 + i / 2 * 85 + i % 2 * 32, i % 2 == 0 ? 24 : 20, i % 2 == 0 ? Mint : Ivory);
        Button(720, 724, 264, "Back", Escape, true);
    }
    void PauseMenu()
    {
        Plate(new(439, 121, 562, 658));
        Text("At rest", 720, 215, 58, Ivory, true);
        Text($"{Run.Sea}    /    {Run.Score:N0} aboard", 720, 287, 22, Gold);
        Rule(720, 336, 147, Gold);
        Button(720, 415, 315, "Resume", Escape, true);
        Button(720, 502, 315, "How to play", () => { help = true; Change(true); });
        Button(720, 589, 315, muted ? "Sound off" : "Sound on", ToggleSound);
        Button(720, 676, 315, "Abandon voyage", () => Launch(true));
    }
    static (string, string, string) Detail(Charm c) => c switch
    {
        Charm.Spool => ("Longline", "Your wake lasts about", "3 more sailing seconds."),
        Charm.Wings => ("Tailwind", "Dash recharges in", "just 2.1 seconds."),
        Charm.Shell => ("Conch guard", "Block one hit. Recharge", "with a haul of 7 or more."),
        Charm.Magnet => ("Undertow", "Pull in targets just", "outside your loop."),
        Charm.Fortune => ("Midas pearl", "Every haul scores", "50% more points."),
        Charm.Hourglass => ("Borrowed time", "Keep your chain alive", "6 seconds longer."),
        Charm.Surge => ("Gold rush", "Turn invincible every", "2 catches in a chain."),
        Charm.Twin => ("Double claws", "Small beasts count", "for 4 instead of 2."),
        _ => ("Heartwood", "Gain a heart slot", "and repair 2 hearts.")
    };
    void Draft()
    {
        Text(Run.Hauls == 1 ? "F I R S T   C A T C H" : $"T I D E    {Run.Tide}    /    3", 720, 135, 20, Mint);
        Text("Choose a charm", 720, 214, 62, Ivory, true, 3);
        Text("Yours for the rest of this voyage", 720, 282, 22, Ivory);
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            var charm = Run.Choices[i];
            var (name, a, b) = Detail(charm);
            float x = 720 + (i - 1) * 362;
            float y = 528 + 54 * Mathf.Pow(1 - Mathf.Clamp((clock - entered - i * .055f) * 3.6f, 0, 1), 3);
            bool hot = Hot(new(x - 163, y - 186, 326, 386), () => { Run.Choose(index); sound.Play("treasure"); Change(); });
            if (hot) y -= 10;
            var rect = new Rect2(x - 163, y - 186, 326, 386);
            Plate(rect);
            if (hot) Frame(rect, Alpha(Mint, .08f), Mint, 15, 4);
            Seal(new(x,y - 88), 59, charm);
            Text(name, x, y + 14, 31, Gold, true);
            Text(a, x, y + 69, 21, Ivory);
            Text(b, x, y + 98, 21, Ivory);
            Text($"[  {i + 1}  ]", x, y + 156, 18, Mint);
        }
    }
    void Anchorage()
    {
        Plate(new(269, 121, 902, 658));
        Text($"TIDE  {Run.Tide}   /   {Run.Guardian.ToUpperInvariant()} CAUGHT", 720, 206, 20, Mint);
        Text("Bank or brave the tide?", 720, 290, 53, Ivory, true);
        Rule(720, 355, 260, Gold);
        Text($"{Run.Score:N0} aboard", 720, 424, 48, Gold, true);
        Text(Run.Hull == Run.Capacity ? "Sail on at full health with a new charm." : "Sail on with one heart restored and a new charm.", 720, 506, 24, Ivory);
        Text("Beat the next guardian to double it all. Sink and lose it all.", 720, 548, 22, Grey);
        Button(532, 647, 326, $"Bank {Run.Score:N0}", () => { Run.Bank(); Finish(); Change(); }, true);
        Button(912, 647, 326, $"Risk it   /   { (Run.Tide == 1 ? "Ghostwater" : "Storm Crown") }", () => { Run.Risk(); Change(); });
        if (captain.Cleared < Run.Tide)
        {
            var unlock = captain.Cleared == 0 && Run.Tide == 2 ? "Trawler and Mage" : ((BoatKind)Run.Tide).ToString();
            Text($"Bank to unlock {unlock}", 532, 717, 18, Mint);
        }
    }
    void Result()
    {
        bool won = Run.Mode == VoyageMode.Returned;
        Plate(new(320, 107, 800, 686));
        if (won)
        {
            var p = new Vector2(720, 106);
            for (int i = 0; i < 96; i++)
            {
                float speed = (i * 173 % 24) + 18;
                float t = (clock - entered) * speed;
                float x = (i * 137 % 1440) + 33 * Mathf.Sin(t * .054f + i);
                float y = (i * 181 + t * 3) % 900;
                if (x > 288 && x < 1152 && y > 74 && y < 825) continue;
                Star(new(x,y), 3 + 6 * Mathf.Abs(Mathf.Cos(i + t * .08f)), i % 3 == 0 ? Mint : Gold);
            }
            Disc(p, 52, Ink);
            Ring(p, 46, Gold);
            if (Run.Tide == 3)
            {
                DrawColoredPolygon([p + new Vector2(-28,-14), p + new Vector2(-13,0), p + new Vector2(0,-22),
                    p + new Vector2(13,0), p + new Vector2(28,-14), p + new Vector2(21,13), p + new Vector2(-21,13)], Gold);
                Line(p + new Vector2(-21,19), p + new Vector2(21,19), Gold, 5);
                Star(p, 7, Red);
            }
            else Pearl(p, 26);
        }
        Text(won ? record ? "N E W    R E C O R D" : "S A F E    I N    P O R T" : $"LOST TO   /   {Run.Loss.ToUpperInvariant()}", 720, 189, 21, won ? Mint : Red);
        Text(won ? Run.Tide == 3 ? "Crownclaw caught" : "Home with the tide" : "Lost at sea", 720, 266, 54, Ivory, true);
        var amount = won ? (int)Math.Round(Run.Score * (double)(1 - Mathf.Pow(1 - Mathf.Clamp((clock - entered) * 1.45f, 0, 1), 3))) : Run.Score;
        Text($"{amount:N0} {(won ? "banked" : "lost")}", 720, 359, 49, won ? Gold : Red, true);
        Rule(720, 426, 264, Gold);
        Text($"Nets  {Run.Hauls}   /   Dash finishes  {Run.Finishes}   /   Best haul  {Run.Biggest}   /   Chain  {Run.Peak}   /   Shrines  {Run.Lit}", 720, 482, 20, Ivory);
        string note = unlocked != "" ? unlocked :
            won ? $"{Run.Boat} record    {captain.Records[(int)Run.Boat]:N0}" : Run.Loss switch
            {
                "Whirlpool" => "Dash away from the center to escape the current.",
                "Crab" or "Ray" or "Serpent" or "The Wraith" => "Leave more room inside your loop for a moving beast.",
                _ => "Dash when the white ring reaches the red rim."
            };
        Text(note, 720, 548, 23, Mint);
        Button(548, 633, 306, "New voyage", () => Launch(false), true);
        Button(892, 633, 306, "Retry this sea", () => Launch(false, true));
        Button(720, 716, 314, "Harbor", () => Launch(true));
    }
}
