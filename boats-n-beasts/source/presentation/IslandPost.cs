using Godot;
using BitOperations = System.Numerics.BitOperations;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly (string From, string Port, string Clue, string[] Lines)[] Postbag =
    [
        ("Fig", "Blossom Key", "Bring the letter from the high shrine to the cook.",
         ["Captain,", "I steamed that letter twice.", "First time to get the salt off. Second time", "because a drawing came up under Pip’s name.", "It’s my stove. He even got the dent right.", "I’ve copied it for you."]),
        ("Dot", "Lantern Village", "Light all four lanterns above the village.",
         ["Captain,", "When the last lamp went up, the whole street", "came outside in their nightshirts.", "Old Rue waved at her husband across the bay.", "He’s been gone twelve years.", "Something waved back."]),
        ("Minnow", "Red Wreck", "Sign the articles and offer Minnow a berth.",
         ["Captain,", "I owe you a silver for the missing spoon.", "I tied it to the stern so I can hear the current.", "Pike says that’s no way to steer a ship.", "Ask him how many ships he’s had.", "Then ask him how many he’s still got."]),
        ("Pike", "Red Wreck", "Sign the articles and offer Pike a berth.",
         ["Captain,", "Minnow says I lost three ships.", "One was a raft. The second’s still tied up", "below the wreck. On a clear day you can", "see it right through the water.", "I’ll give her the third."]),
        ("Mara", "Crown Reef", "Find all three notes of Mara’s song.",
         ["You always rush the fourth note.", "I used to wait, just to make you cross.", "Then one night out there I heard somebody", "play it perfectly. Every beat in its place.", "That’s how I knew it wasn’t you.", "I kept looking."]),
        ("Nell", "Gull Rock", "Free the lookout tangled in the net above the loft.",
         ["Captain,", "Pickle flew right past my open window.", "I thought she’d forgotten me.", "Then the bell rang.", "There she was, swinging from the rope", "just like you taught her."]),
        ("Lark", "Lantern Village", "Bring the silk from the red sails down to Lark’s loom.",
         ["Captain,", "Customs came back for the silk.", "I told them to look for a very fast ship.", "“How fast?” the inspector asked.", "I pointed out the window.", "“You’ve just missed it.”"]),
        ("Sal", "Crown Reef", "Float Sal’s lantern from the overlook above your ship.",
         ["Captain,", "I slept through first watch.", "I haven’t done that since the wreck.", "When I woke, there was tea by my bunk.", "Three lumps of sugar.", "I’d forgotten how they spoiled me."])
    ];
    readonly Font handwriting = new SystemFont { FontNames = ["Baskerville", "Georgia", "Palatino", "DejaVu Serif"], FontItalic = true };
    int letter, newLetters;
    int LetterCount => BitOperations.PopCount((uint)log.Letters);
    int Unread => log.Letters & ~log.ReadPost;
    int UnreadCount => BitOperations.PopCount((uint)Unread);
    bool IsNew(int i) => (Unread & 1 << i) != 0;
    bool Received(int i) => (log.Letters & (1 << i)) != 0;

    void CollectLetter(string kind)
    {
        int i = kind switch
        {
            "saved" when run.PipsBell && run.Cover >= 1 && !log.PipHome => 0,
            "veil" => 6, "watch" when run.Beach is { Guarded:true } => 7,
            "gull" => 5, "delivered" => 0, "festival" => 1, "diver" => 2, "hunter" => 3,
            "shell" or "conch" or "pearl" when run.Beach is { Chorus:true } => 4,
            _ => -1
        };
        if (i < 0) return;
        if (kind == "saved")
        {
            log.PipHome = true;
            log.ReadPost &= ~1;
        }
        else if (Received(i)) return;
        log.Letters |= 1 << i;
        speaker += "   ·   NEW POST AT THE HARBOR";
        newLetters |= 1 << i;
        letter = (newLetters & (1 << 4)) != 0 ? 4 : i;
    }

    float readingTime;
    void ReadPost(float dt)
    {
        if (!IsNew(letter)) return;
        readingTime += dt;
        if (readingTime < .5f) return;
        sound.Cue(letter switch { 2 => "minnowPost", 3 => "pikePost", 4 => "fourth", _ => "unseal" });
        log.ReadPost |= 1 << letter;
        log.Save();
    }

    void OpenPost()
    {
        if (log.Wins > 0 && IsNew(4)) letter = 4;
        else if (Unread != 0 && !IsNew(letter)) letter = BitOperations.TrailingZeroCount((uint)Unread);
        else if (!Received(letter) && log.Letters != 0)
            letter = BitOperations.TrailingZeroCount((uint)log.Letters);
        ShowLetter();
    }

    void ShowLetter()
    {
        readingTime = 0;
        Open(Page.Post);
    }

    void Sketch(Vector2 at,Color color)
    {
        void Stroke(params Vector2[] points) => DrawPolyline(points.Select(p=>at+p).ToArray(),color,2.3f,true);
        if (letter==1)
        {
            Stroke(new(-15,-19),new(14,-21),new(18,-6),new(12,10),new(-10,12),new(-18,-4),new(-15,-19));
            Stroke(new(-13,-20),new(-2,-32),new(11,-21));
            Stroke(new(-9,16),new(12,14));
            Stroke(new(-5,6),new(-7,-3),new(2,-14),new(1,-6),new(6,-9),new(7,3),new(-5,6));
            Stroke(new(-32,23),new(-10,21),new(3,24),new(15,20),new(36,21));
            return;
        }
        if (letter==2)
        {
            Stroke(new(-11,1),new(-22,5),new(-29,15),new(-27,21),new(-21,23),new(-12,17),new(-8,6),
                new(21,-18),new(28,-22),new(30,-27),new(25,-29),new(20,-24),new(-11,1));
            Stroke(new(-24,17),new(-21,11),new(-16,8));
            Stroke(new(17,-26),new(25,-17),new(15,-22),new(21,-14));
            return;
        }
        if (letter==3)
        {
            Stroke(new(-35,0),new(-21,16),new(17,14),new(35,-5),new(-35,0));
            Stroke(new(-3,-1),new(-6,-34),new(18,-9),new(-3,-6));
            Stroke(new(-9,-26),new(-25,-6),new(-7,-8));
            Stroke(new(-37,20),new(-20,22),new(0,18),new(16,21),new(32,17));
            return;
        }
        if (letter==6)
        {
            Stroke(new(-23,-21),new(-27,-28),new(3,-28),new(0,-21),new(0,11),new(4,18),new(-28,18),new(-23,11),new(-23,-21));
            for (int i=0;i<6;i++) Stroke(new(-23,i*5-15),new(0,i*5-20));
            Stroke(new(0,4),new(9,10),new(17,9),new(25,-16),new(31,-22),new(37,-15),new(35,1),new(23,17),new(13,21));
            Stroke(new(27,-19),new(6,16),new(20,-23),new(25,-29),new(29,-26),new(27,-19));
            return;
        }
        if (letter==7)
        {
            Stroke(new(-32,-13),new(9,-14),new(4,13),new(-5,19),new(-19,19),new(-28,13),new(-32,-13));
            Stroke(new(8,-9),new(19,-9),new(21,-2),new(16,6),new(5,9));
            Stroke(new(-39,21),new(-17,23),new(7,21));
            foreach (int x in new[]{-20,-8}) Stroke(new(x,-18),new(x+3,-24),new(x-2,-30),new(x,-37));
            foreach (var q in new Vector2[]{new(13,13),new(26,12),new(21,0)})
                Stroke(q,q+new Vector2(10,-1),q+new Vector2(10,9),q+new Vector2(1,10),q);
            return;
        }
        if (letter==5)
        {
            Stroke(new(-38,4),new(-26,-3),new(-24,-12),new(-16,-17),new(-8,-15),new(0,-4),
                new(16,2),new(37,-1),new(22,9),new(8,16),new(-9,16),new(-20,11),new(-25,4),new(-38,4));
            Stroke(new(-8,2),new(1,0),new(24,6),new(11,10),new(2,10),new(-8,2));
            Stroke(new(-5,16),new(-6,24),new(-12,25));
            Stroke(new(5,16),new(6,24),new(0,25));
            DrawCircle(at+new Vector2(-18,-8),2.5f,color);
            return;
        }
        if (letter==4)
        {
            for (int i=0;i<4;i++)
            {
                var note = new Vector2(-33+i*18+(i==3 ? 13 : 0),19-i*7);
                DrawCircle(at+note,5,color,true,-1,true);
                Stroke(note+new Vector2(4,0),note+new Vector2(4,-26),note+new Vector2(11,-20));
            }
            return;
        }
        Stroke(new(-31,15),new(-30,-17),new(30,-20),new(29,-6),new(23,0),new(28,4),new(27,13),new(-31,15));
        Stroke(new(-37,-21),new(36,-24));
        Stroke(new(-24,-21),new(-24,-39),new(-16,-39),new(-16,-22));
        Stroke(new(-26,15),new(-27,22));
        Stroke(new(22,14),new(23,22));
        Stroke(new(-23,8),new(-22,-11),new(7,-12),new(7,8),new(-23,8));
        Stroke(new(-16,6),new(-13,-5),new(-10,0),new(-6,-9),new(0,6));
        DrawCircle(at+new Vector2(16,-10),3,color);
    }

    static Rect2 PostTab(int index) => new(720+(index-Postbag.Length*.5f)*143+3,628,137,52);

    void SelectLetter(int index)
    {
        letter = index;
        readingTime = 0;
    }

    void IslandPost()
    {
        var item = Postbag[letter];
        bool got = Received(letter);
        DrawRect(Canvas,new(Dark,.68f));
        Frame(new(279,79,882,554),new(Dark,.48f),Colors.Transparent,22);
        Frame(new(279,67,882,554),new("e8c496"),Brass,22);
        Frame(new(289,77,862,534),new("fbe6b9"),new("ac693f"),15);
        Frame(new(295,83,850,522),Colors.Transparent,new("bb8252"),12);
        Color wax = new("aa3634"), sepia = new("7d422b");
        Label("I S L A N D   P O S T",720,126,18,sepia,bold,462);
        Label(item.Port,720,173,36,Dark,title,580);
        DrawLine(new(355,215),new(1085,215),sepia,1.6f,true);
        Jewel(new(720,215),7,sepia);
        Vector2 mark = new(1052,153);
        DrawCircle(mark+new Vector2(0,3),39,new("743128"));
        DrawCircle(mark,39,wax);
        DrawArc(mark,33,0,Mathf.Tau,48,new("e59962"),2,true);
        Rose(mark,24,-.26f);
        if (got)
        {
            int size = log.Large ? 33 : 30;
            for (int i=0;i<item.Lines.Length;i++)
            {
                float y = 273+i*43;
                DrawLine(new(366,y+8),new(1074,y+8),new(Ink,.12f),1,true);
                string line = item.Lines[i];
                float width = handwriting.GetStringSize(line,fontSize:size).X;
                DrawString(handwriting,new(384,y),line,fontSize:Math.Min(size,(int)(size*670/width)),modulate:Ink);
            }
            DrawString(handwriting,new(885,563),"— "+item.From,fontSize:38,modulate:sepia);
            Sketch(new(420,553),sepia);
            if (letter == 0 && log.PipHome)
                DrawString(handwriting,new(482,562),"P.S. Still warm!  — Pip",fontSize:size,modulate:new Color("235974"));
        }
        else
        {
            Label("No letter yet",720,321,32,sepia,title,600);
            Label(item.Clue,720,394,23,Ink,text,747);
        }
        for (int i=0;i<Postbag.Length;i++)
        {
            var tab = PostTab(i);
            bool current = i==letter;
            bool hover = !Pad && tab.HasPoint(GetLocalMousePosition());
            var center = tab.GetCenter();
            Frame(tab,current ? new("fbe6b9") : new(Ink,.95f),hover || current ? Brass : sepia,8);
            if (hover) DrawLine(tab.Position+new Vector2(8,4),new(tab.End.X-8,tab.Position.Y+4),Brass,3);
            if (IsNew(i))
            {
                var seal = center-Vector2.Right*48;
                DrawCircle(seal,10,wax);
                Jewel(seal,5,Paper);
                center.X+=11;
            }
            Label(Postbag[i].From,center.X,center.Y,19,current ? Dark : Received(i) ? Paper : Mist,bold,IsNew(i) ? 97 : 120);
        }
        int next = (letter+1)%Postbag.Length;
        while (next != letter && !IsNew(next)) next = (next+1)%Postbag.Length;
        string action = next == letter ? "Turn the page" : $"Unread · {Postbag[next].From}";
        void Turn(int d)
        {
            SelectLetter(d == 0 && next != letter ? next : (letter+(d < 0 ? -1 : 1)+Postbag.Length)%Postbag.Length);
        }
        Row(action,720,731,465,()=>Turn(0),$"‹   {letter+1} / {Postbag.Length}   ›",Turn);
        Row("Back to log",720,799,465,Back);
    }
}
