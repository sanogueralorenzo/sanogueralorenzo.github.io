using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    const string LogPath = "user://wake.cfg";
    readonly Captain captain = new();
    BoatKind selected;
    bool record;
    string unlocked = "";
    void LoadProgress()
    {
        using var cfg = new ConfigFile();
        if (cfg.Load(LogPath) != Error.Ok) return;
        int Read(string key) => Math.Max(0, (int)cfg.GetValue("log", key, 0));
        captain.Crowns = Read("crowns");
        captain.Best = Read("best");
        captain.Returns = Read("returns");
        captain.Biggest = Read("haul");
        captain.Cleared = Math.Min(3, Read("cleared"));
        for (int i = 0; i < 3; i++) captain.Records[i] = Read($"ship{i}");
        selected = (BoatKind)Math.Min(2, Math.Min(captain.Cleared, Read("selected")));
        muted = Read("silent") == 1;
    }
    void SaveProgress()
    {
        using var cfg = new ConfigFile();
        void Write(string key, int n) => cfg.SetValue("log", key, n);
        Write("crowns", captain.Crowns);
        Write("best", captain.Best);
        Write("returns", captain.Returns);
        Write("haul", captain.Biggest);
        Write("cleared", captain.Cleared);
        for (int i = 0; i < 3; i++) Write($"ship{i}", captain.Records[i]);
        Write("selected", (int)selected);
        Write("silent", muted ? 1 : 0);
        if (cfg.Save(LogPath) != Error.Ok) GD.PushWarning("Could not save the log.");
    }
    void Finish()
    {
        record = Run.Mode == VoyageMode.Returned && Run.Score > captain.Best;
        int before = captain.Cleared;
        bool gilded = captain.Crowned(Run.Boat);
        captain.Record(Run);
        var rewards = new List<string>();
        if (before < 1 && captain.Cleared >= 1) rewards.Add("Trawler");
        if (before < 2 && captain.Cleared >= 2) rewards.Add("Mage");
        if (!gilded && captain.Crowned(Run.Boat)) rewards.Add($"Royal {Run.Boat} sail");
        unlocked = rewards.Count == 0 ? "" : "Unlocked   ·   " + string.Join("   /   ", rewards);
        SaveProgress();
        sound.Play(Run.Mode == VoyageMode.Returned ? "victory" : "defeat");
    }
}
