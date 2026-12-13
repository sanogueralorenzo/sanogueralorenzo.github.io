using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public sealed class CaptainLog
{
    const string Path = "user://captain.cfg";
    public int Silver, Runs, Wins, Weapon, Charts, Lit, Weapons = 1;
    public int Letters;
    public Keepsake Charm;
    public int Music = 7, Effects = 8;
    public bool Assist, Still, Large, Fullscreen, Hold = true;
    public bool Unsaved { get; private set; }
    public bool Owns(int index) => (Weapons & 1 << index) != 0;
    public bool Owns(Keepsake charm) => charm switch
    {
        Keepsake.Bell => Lit >= 1, Keepsake.Feather => (Charts & 6) != 0, _ => true
    };
    public CaptainLog()
    {
        if (!TryLoad(Path) && !TryLoad(Path + ".bak")) TryLoad(Path + ".tmp");
    }
    bool TryLoad(string path)
    {
        using var file = new ConfigFile();
        if (file.Load(path) != Error.Ok) return false;
        string[] keys = ["silver", "runs", "wins", "weapons", "weapon", "charts", "lit", "charm", "music", "effects", "assist", "still", "large", "fullscreen", "hold"];
        if (keys.Any(key => !file.HasSectionKey("log", key) || file.GetValue("log", key).VariantType != Variant.Type.Int)) return false;
        int Number(string key, int fallback = 0, int limit = 9999999) =>
            Mathf.Clamp(file.GetValue("log", key, fallback).AsInt32(), 0, limit);
        Silver = Number("silver");
        Runs = Number("runs");
        Wins = Number("wins");
        Weapons = Number("weapons",1,63) | 1;
        Weapon = Number("weapon",0,5);
        if (!Owns(Weapon)) Weapon = 0;
        Charts = Number("charts",0,7);
        Lit = Number("lit",0,3);
        Charm = (Keepsake)Number("charm",0,2);
        if (!Owns(Charm)) Charm = Keepsake.Compass;
        Music = Number("music",7,10);
        Effects = Number("effects",8,10);
        Assist = Number("assist") == 1;
        Still = Number("still") == 1;
        Large = Number("large") == 1;
        Fullscreen = Number("fullscreen") == 1;
        Hold = Number("hold",1) == 1;
        int? ReadLetters()
        {
            var value = file.GetValue("log", "letters", -1);
            return value.VariantType == Variant.Type.Int && value.AsInt64() is >= 0 and <= 31 ? value.AsInt32() : null;
        }
        var letters = ReadLetters();
        if (letters == null && path == Path && file.Load(Path + ".bak") == Error.Ok)
            letters = ReadLetters();
        Letters = letters ?? 0;
        return true;
    }
    public void Save()
    {
        using var file = new ConfigFile();
        void Set(string key, int value) => file.SetValue("log", key, value);
        Set("silver", Silver);
        Set("runs", Runs);
        Set("wins", Wins);
        Set("weapons", Weapons);
        Set("weapon", Weapon);
        Set("charts", Charts);
        Set("letters", Letters);
        Set("lit", Lit);
        Set("charm", (int)Charm);
        Set("music", Music);
        Set("effects", Effects);
        Set("assist", Assist ? 1 : 0);
        Set("still", Still ? 1 : 0);
        Set("large", Large ? 1 : 0);
        Set("fullscreen", Fullscreen ? 1 : 0);
        Set("hold", Hold ? 1 : 0);
        Unsaved = true;
        if (file.Save(Path + ".tmp") != Error.Ok) return;
        using var dir = DirAccess.Open("user://");
        if (dir == null || dir.Rename("captain.cfg.tmp", "captain.cfg") != Error.Ok) return;
        Unsaved = false;
        file.Save(Path + ".bak");
    }
}
