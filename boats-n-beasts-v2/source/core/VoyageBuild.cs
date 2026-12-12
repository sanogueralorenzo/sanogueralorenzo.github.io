using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Supply { None, Chart, Wind, Crew }
public sealed partial class Voyage
{
    public int Rerolls { get; private set; }
    public float AbilityCooldown { get; private set; }
    public const float AbilityInterval = 14;
    public float Overdrive { get; private set; }
    public float Ward { get; private set; }
    public string Evolution => Pair(0, 3) ? "Storm Cannon" : Pair(1, 4) ? "Maelstrom" :
        Pair(2, 5) ? "Seeking Mines" : Pair(3, 4) ? "Thunderstorm" : "";
    bool Pair(int a, int b) => Weapons[a] > 0 && Weapons[b] > 0;
    public string Combo(int item)
    {
        if (WeaponCount == WeaponSlots) return "";
        return item switch
        {
            3 when Weapons[0] > 0 => "Storm Cannon  ·  charged ricochets",
            1 when Weapons[4] > 0 => "Maelstrom  ·  vortex pulls beasts in",
            2 when Weapons[5] > 0 => "Seeking Mines  ·  mines chase beasts",
            3 when Weapons[4] > 0 => "Thunderstorm  ·  electrified whirlpool",
            _ => ""
        };
    }
    bool OtherChoice(int i) => CanUpgrade(i) && (i < Weapons.Length) == (UpgradeChoices[0] < Weapons.Length) && !UpgradeChoices.Contains(i);
    public bool CanReroll => Mode == VoyageMode.Upgrade && Rerolls > 0 && UpgradeChoices.Count > 0 &&
        Enumerable.Range(0, UpgradeNames.Length).Any(OtherChoice);
    public void Reroll()
    {
        if (!CanReroll) return;
        var alternatives = Enumerable.Range(0, UpgradeNames.Length).Where(OtherChoice).ToArray();
        var old = UpgradeChoices.ToArray();
        UpgradeChoices.Clear();
        foreach (var i in alternatives.Concat(old.OrderBy(_ => buildRandom.Next())).Take(3)) UpgradeChoices.Add(i);
        Rerolls--;
    }

    void Activate()
    {
        if (AbilityCooldown > 0 || !IsActive) return;
        AbilityCooldown = AbilityInterval;
        switch (Boat)
        {
            case BoatKind.Cutter:
                Overdrive = 4;
                Boost = 100;
                BoostExhausted = false;
                Array.Clear(Cooldowns);
                Events.Add(new("boostStart", Position));
                break;
            case BoatKind.Trawler:
                Ward = 4;
                Invulnerable = 4;
                AbilityCharge = 1;
                break;
            case BoatKind.Mage:
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * MathF.Tau / 12;
                    var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    Shots.Add(new() { Kind = WeaponKind.Arcane, Position = Position + dir * 60, Velocity = dir * 400, Life = 2.5f, Radius = 12, Damage = 18 });
                }
                Events.Add(new("magic", Position));
                break;
        }
        Events.Add(new("calm", Position, 340));
    }

    void PrepareNextUpgrade()
    {
        UpgradeChoices.Clear();
        if (PendingUpgrades == 0) { Mode = VoyageMode.Sailing; return; }
        RollUpgrades();
        if (UpgradeChoices.Count == 0 && Health >= MaxHealth)
        {
            Earn(PendingUpgrades);
            PendingUpgrades = 0;
            Mode = VoyageMode.Sailing;
            return;
        }
        Mode = VoyageMode.Upgrade;
    }
    public void TakeUpgradeHeal()
    {
        if (Mode != VoyageMode.Upgrade || PendingUpgrades == 0 || UpgradeChoices.Count > 0) return;
        Heal(25); PendingUpgrades--; PrepareNextUpgrade();
    }
    void RollUpgrades()
    {
        UpgradeChoices.Clear();
        // Alternate categories, starting with weapons; use the other when one is maxed.
        bool offerWeapons = (Level - PendingUpgrades) % 2 == 1;
        var available = Enumerable.Range(0, UpgradeNames.Length)
            .Where(i => CanUpgrade(i) && (i < Weapons.Length) == offerWeapons).ToList();
        if (available.Count == 0)
            available = Enumerable.Range(0, UpgradeNames.Length)
                .Where(i => CanUpgrade(i) && (i < Weapons.Length) != offerWeapons).ToList();
        if (offerWeapons && WeaponCount == 1 && available.Count > 3)
        {
            int starter = Array.FindIndex(Weapons, rank => rank > 0);
            if (available.Remove(starter)) UpgradeChoices.Add(starter);
        }
        while (UpgradeChoices.Count < 3 && available.Count > 0) { int i = buildRandom.Index(available.Count); UpgradeChoices.Add(available[i]); available.RemoveAt(i); }
    }
    public int Rank(int option) => option < 6 ? Weapons[option] : option == 6 ? HullRank : option == 7 ? EngineRank : option == 8 ? ReloadRank : AreaRank;
    public bool CanUpgrade(int option) => option >= 0 && option < UpgradeNames.Length && Rank(option) < 5
        && (option >= Weapons.Length || Rank(option) > 0 || WeaponCount < WeaponSlots);
    public bool Upgrade(int option)
    {
        if (Mode != VoyageMode.Upgrade || PendingUpgrades == 0 || !UpgradeChoices.Contains(option) || !CanUpgrade(option)) return false;
        string previous = Evolution;
        if (option < 6) Weapons[option]++;
        else if (option == 6) { HullRank++; Heal(25); }
        else if (option == 7) EngineRank++;
        else if (option == 8) ReloadRank++;
        else AreaRank++;
        PendingUpgrades--; PrepareNextUpgrade();
        if (previous != Evolution) Notice("Evolved  ·  " + Evolution);
        Events.Add(new("upgrade", Position)); return true;
    }
    public static readonly string[] UpgradeNames = ["Cannon", "Harpoon", "Mines", "Lightning", "Whirlpool", "Arcane Orbs", "Hull", "Speed", "Reload", "Reach"];
    public static readonly string[] UpgradeDescriptions = [
        "Cannonballs bounce between foes and off rocks.",
        "Pierces enemies and pulls them closer.",
        "Drops mines behind you as you sail.",
        "Lightning jumps from enemy to enemy.",
        "A damaging ring around your boat.",
        "Magic orbs chase nearby enemies.",
        "Take more hits.",
        "Outrun trouble.",
        "Keep every weapon firing.",
        "Extend attack range and area."];
    public string UpgradeBenefit(int option)
    {
        int rank = Rank(option);
        if (rank >= 5) return "Max level.";
        return option switch
        {
            0 => rank == 0 ? "Fires a bouncing cannonball." : $"Another cannonball. {rank + 1} per shot.",
            1 => rank == 0 ? "Hooks enemies and pulls them closer." : "Harpoon pulls harder. +160 pull speed.",
            2 => rank == 0 ? "Leaves explosive mines in your wake." : "Bigger mine blasts. +30 blast radius.",
            3 => rank == 0 ? "Lightning hits up to 3 enemies." : $"One more lightning target. {rank + 3} total.",
            4 => rank == 0 ? "Hits nearby enemies in every direction." : "Whirlpool gains 30 radius and 2 damage.",
            5 => rank == 0 ? "Fires a homing magic orb." : $"Another magic orb. {rank + 1} per cast.",
            6 => "+25 hull and repair 25 health.",
            7 => "+10% sailing speed.",
            8 => "+12% fire rate for every weapon.",
            _ => "+15% attack range and area."
        };
    }
}
