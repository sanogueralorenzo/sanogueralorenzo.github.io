namespace BoatsNBeasts.Core;

public enum Contract { None, Explorer, Hunter, Salvager }
public sealed class Captain
{
    public int Silver, Wins, Voyages, BestKills, BestLevel, Islands, Sights, Beasts, Badges, Licenses = 1, Rerolls;
    public Supply Stores;
    public Contract Quest;
    public bool Owns(BoatKind boat) => (Licenses & (1 << (int)boat)) != 0;
    public static string TaskName(Contract task) => task switch
    {
        Contract.Explorer => "Visit 5 islands",
        Contract.Hunter => "Defeat 80 beasts",
        Contract.Salvager => "Open 2 beach chests",
        _ => "No contract"
    };
    public int Target => Quest switch { Contract.Explorer => 5, Contract.Hunter => 80, Contract.Salvager => 2, _ => 0 };
    public int Progress(Voyage r) => Quest switch
    {
        Contract.Explorer => r.IslandsVisited,
        Contract.Hunter => r.Kills,
        Contract.Salvager => r.TreasureCollected,
        _ => 0
    };
    public static int Reward(Contract job) => job == Contract.Salvager ? 6 : 4;
    public int CompleteContract(Voyage r)
    {
        if (Quest == Contract.None || Progress(r) < Target) return 0;
        int bonus = Reward(Quest);
        Silver += bonus;
        Quest = Contract.None;
        Badges |= 1;
        return bonus;
    }
    int loggedIslands;
    bool logged;
    public void Depart()
    {
        Stores = Supply.None;
        Rerolls = 0;
        loggedIslands = 0;
        logged = false;
    }
    public void Log(Voyage r)
    {
        if (!logged && (r.CombatTime >= 60 || r.Mode == VoyageMode.Defeat)) Voyages++;
        BestKills = Math.Max(BestKills, r.Kills);
        BestLevel = Math.Max(BestLevel, r.Level);
        Islands += r.IslandsVisited - loggedIslands;
        loggedIslands = r.IslandsVisited;
        Sights |= r.Sights;
        Beasts |= r.BeastsSeen;
        if (!logged && r.BossSlain) { Wins++; Badges |= 8; }
        logged = true;
        if (r.AdmiralSlain) Badges |= 2;
        if (r.Evolution != "") Badges |= 4;
    }
}
