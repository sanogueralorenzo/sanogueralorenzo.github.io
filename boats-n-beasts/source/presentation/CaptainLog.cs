using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public sealed class CaptainLog
{
    const string Path = "user://captain.cfg";
    public int Silver, Runs, Wins, Weapon, Charts, Lit, Weapons = 1;
    public int Letters, ReadPost;
    public bool PipHome;
    public Keepsake Charm;
    public int Music = 7, Effects = 8;
    public bool Assist, Still, Large, Fullscreen, Hold = true;
    bool recoveredTemp;
    float retryDelay;
    public bool Unsaved { get; private set; }
    public bool Owns(int index) => (Weapons & 1 << index) != 0;
    public bool Owns(Keepsake charm) => charm switch
    {
        Keepsake.Bell => Lit >= 1, Keepsake.Feather => (Charts & 6) != 0, _ => true
    };
    public CaptainLog()
    {
        recoveredTemp = !TryLoad(Path) && !TryLoad(Path + ".bak") && TryLoad(Path + ".tmp");
    }
    bool TryLoad(string path)
    {
        using var file = new ConfigFile();
        if (file.Load(path) != Error.Ok) return false;
        string[] keys = ["runs", "wins", "charts", "lit"];
        if (keys.Any(key => !file.HasSectionKey("log", key) || file.GetValue("log", key).VariantType != Variant.Type.Int)) return false;
        if (!file.HasSectionKey("log","charm") && !file.HasSectionKey("log","hold")) return false;
        using var backup = new ConfigFile();
        bool? hasBackup = null;
        bool Backup() => hasBackup ??= path == Path && backup.Load(Path+".bak") == Error.Ok;
        static int? Read(ConfigFile source,string key,int limit)
        {
            var value = source.GetValue("log",key,-1);
            if (value.VariantType != Variant.Type.Int) return null;
            long n = value.AsInt64();
            return n >= 0 && n <= limit ? (int)n : null;
        }
        int Number(string key, int fallback = 0, int limit = 9999999) =>
            Read(file,key,limit) ?? (Backup() ? Read(backup,key,limit) : null) ?? fallback;
        static (int Silver,int Owned,int Selected) Shipyard(ConfigFile source) =>
            (Read(source,"silver",9999999) ?? -1,Read(source,"weapons",63) ?? 0,Read(source,"weapon",5) ?? -1);
        static bool Valid((int Silver,int Owned,int Selected) data) =>
            data.Silver >= 0 && (data.Owned & 1) != 0 && (data.Selected < 0 || (data.Owned & 1 << data.Selected) != 0);
        var yard = Shipyard(file);
        if (!Valid(yard) && Backup())
        {
            var previous = Shipyard(backup);
            if (Valid(previous)) yard = previous;
        }
        Silver = Math.Max(0,yard.Silver);
        Weapons = yard.Owned | 1;
        Weapon = yard.Selected < 0 ? Number("weapon",0,5) : yard.Selected;
        if (!Owns(Weapon)) Weapon = 0;
        Runs = Number("runs");
        Wins = Number("wins");
        Charts = Number("charts",0,7);
        Lit = Number("lit",0,3);
        Charm = (Keepsake)Number("charm",0,2);
        if (!Owns(Charm)) Charm = Keepsake.Compass;
        Music = Number("music",7,10);
        Effects = Number("effects",8,10);
        Assist = Number("assist",0,1) == 1;
        Still = Number("still",0,1) == 1;
        Large = Number("large",0,1) == 1;
        Fullscreen = Number("fullscreen",0,1) == 1;
        Hold = Number("hold",1,1) == 1;
        Letters = Number("letters",0,byte.MaxValue);
        PipHome = (Letters & 1) != 0 && Number("pip_home",0,1)==1;
        ReadPost = Number("read_post",0,byte.MaxValue) & Letters;
        return true;
    }
    public void Retry(float dt)
    {
        if (Unsaved && (retryDelay -= dt) <= 0) Save();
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
        Set("pip_home", PipHome ? 1 : 0);
        Set("read_post", ReadPost);
        Set("lit", Lit);
        Set("charm", (int)Charm);
        Set("music", Music);
        Set("effects", Effects);
        Set("assist", Assist ? 1 : 0);
        Set("still", Still ? 1 : 0);
        Set("large", Large ? 1 : 0);
        Set("fullscreen", Fullscreen ? 1 : 0);
        Set("hold", Hold ? 1 : 0);
        retryDelay = 5;
        Unsaved = true;
        using var dir = DirAccess.Open("user://");
        if (dir == null) return;
        if (recoveredTemp)
        {
            if (dir.Rename("captain.cfg.tmp","captain.cfg") != Error.Ok) return;
            recoveredTemp = false;
        }
        var expected = file.EncodeToText();
        bool Commit(string name) =>
            file.Save(Path+".tmp") == Error.Ok &&
            Godot.FileAccess.GetFileAsString(Path+".tmp") == expected &&
            dir.Rename("captain.cfg.tmp",name) == Error.Ok;
        if (!Commit("captain.cfg")) return;
        Unsaved = false;
        Commit("captain.cfg.bak");
    }
}
