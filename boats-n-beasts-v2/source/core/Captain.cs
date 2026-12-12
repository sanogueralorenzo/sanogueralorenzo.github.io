namespace BoatsNBeasts.Core;

public enum BoatKind { Cutter, Trawler, Mage }
public enum Charm { Spool, Wings, Shell, Magnet, Heart, Fortune, Hourglass, Surge, Twin }
public sealed class Captain
{
    public int Best, Biggest, Returns, Cleared, Crowns;
    public bool Crowned(BoatKind boat) => (Crowns & (1 << (int)boat)) != 0;
    public int[] Records = new int[3];
    public bool Unlocked(BoatKind boat) => Cleared >= (int)boat;
    public void Record(Voyage run)
    {
        Biggest = Math.Max(Biggest, run.Biggest);
        if (run.Mode != VoyageMode.Returned) return;
        Returns++;
        if (run.Tide == 3) Crowns |= 1 << (int)run.Boat;
        Cleared = Math.Max(Cleared, run.Tide);
        Best = Math.Max(Best, run.Score);
        Records[(int)run.Boat] = Math.Max(Records[(int)run.Boat], run.Score);
    }
}
