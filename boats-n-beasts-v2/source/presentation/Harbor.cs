using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    enum PortPage { None, Harbor, Shipyard, Market, Tavern, Log }
    PortPage port;
    readonly Captain captain = new();
    bool muted;

    void Open(PortPage page)
    {
        port = page;
        choosingBoat = false;
        BuildMenu();
    }
    void Purchase(int cost, Action take)
    {
        if (captain.Silver < cost) return;
        captain.Silver -= cost;
        take();
        SaveProgress();
        sound.Play("treasure");
        BuildMenu();
    }
    void HarborMenu()
    {
        var col = Panel(650, $"HOME PORT     /     {captain.Silver} SILVER", port == PortPage.Log ? "Captain’s log" : port.ToString(),
            port switch
            {
                PortPage.Shipyard => "A license is yours for every voyage.",
                PortPage.Market => "Take one provision and up to three rerolls on your next voyage.",
                PortPage.Tavern => "Choose one contract. Finish it in a single voyage to collect the bounty. You can retry until you succeed.",
                PortPage.Log => $"Voyages    {captain.Voyages}     /     Victories    {captain.Wins}     /     Islands visited    {captain.Islands}",
                _ => "Prepare a voyage, take a contract or revisit past discoveries."
            });
        void Row(string label, PortPage page, MenuGlyph icon) =>
            col.AddChild(MenuAction(label, icon, () => Open(page)));
        void Buy(string label, int price, Action take, bool taken = false)
        {
            col.AddChild(Button(taken ? label : $"{label}    ·    {price} silver", () => Purchase(price, take), false, taken || captain.Silver < price, true));
        }
        switch (port)
        {
            case PortPage.Harbor:
                Row("Shipyard", PortPage.Shipyard, MenuGlyph.Sail);
                Row("Market", PortPage.Market, MenuGlyph.Chest);
                Row("Tavern", PortPage.Tavern, MenuGlyph.Chart);
                Row("Captain’s log", PortPage.Log, MenuGlyph.Book);
                break;
            case PortPage.Shipyard:
                foreach (var boat in Enum.GetValues<BoatKind>())
                {
                    var spec = BoatSpec.For(boat);
                    bool owned = captain.Owns(boat);
                    Buy(spec.Name + (owned ? "   ·   Owned" : "   ·   " + spec.Ability), boat == BoatKind.Trawler ? 8 : 18,
                        () => { captain.Licenses |= 1 << (int)boat; SelectBoat(boat); }, owned);
                    col.AddChild(Label(spec.Description, 17));
                }
                break;
            case PortPage.Market:
                foreach (var (item, label) in new[] { (Supply.Chart, "Survey map   ·   90s wide chart"), (Supply.Wind, "Fair wind   ·   60s free boost"), (Supply.Crew, "Deckhand   ·   +8% reload") })
                {
                    if (captain.Stores == Supply.None) Buy(label, 3, () => captain.Stores = item);
                    else if (captain.Stores == item) col.AddChild(Label("Packed   ·   " + label, 20, true, NauticalPalette.Aqua));
                }
                Buy($"Upgrade reroll   ·   {captain.Rerolls}/3 packed", 1, () => captain.Rerolls++, captain.Rerolls >= 3);
                break;
            case PortPage.Tavern:
                foreach (var job in new[] { Contract.Explorer, Contract.Hunter, Contract.Salvager })
                {
                    bool signed = captain.Quest == job;
                    col.AddChild(Button($"{(signed ? "Signed   ·   " : "")}{Captain.TaskName(job)}    +{Captain.Reward(job)} silver",
                        () => { captain.Quest = job; SaveProgress(); BuildMenu(); }, signed));
                }
                break;
            case PortPage.Log:
                void Entry(string title, string text)
                {
                    col.AddChild(Label(title, 17, true, NauticalPalette.Aqua));
                    col.AddChild(Label(text == "" ? "Uncharted" : text, 19));
                }
                string Seen(int mask, string[] names) => string.Join("   ·   ", names.Where((_, i) => (mask & (1 << i)) != 0));
                Entry("Personal best", $"Level {captain.BestLevel}   ·   Beasts defeated    {captain.BestKills}");
                Entry("Coasts visited", Seen(captain.Sights, ["Wild isle", "Prison", "Watchtower", "Tavern", "Sea cave", "Ancient arch", "Lighthouse", "Market", "Windmill"]));
                Entry("Bestiary", Seen(captain.Beasts, ["Crab", "Puffer", "Serpent", "Ray", "Crownclaw"]));
                Entry("Honors", Seen(captain.Badges, ["Bounty hunter", "Admiral’s bane", "Inventor", "Crown breaker"]));
                break;
        }
        col.AddChild(Button(port == PortPage.Harbor ? "Back to title" : "Back to harbor",
            () => Open(port == PortPage.Harbor ? PortPage.None : PortPage.Harbor)));
    }

    void LoadProgress()
    {
        var cfg = new ConfigFile();
        if (cfg.Load("user://captain.cfg") != Error.Ok) return;
        int Read(string key, int fallback = 0) => Math.Max(0, (int)cfg.GetValue("captain", key, fallback));
        captain.Silver = Read("silver");
        captain.Wins = Read("wins");
        captain.Voyages = Read("voyages");
        captain.BestLevel = Read("level");
        captain.BestKills = Read("kills");
        captain.Islands = Read("islands");
        captain.Sights = Read("sights");
        captain.Beasts = Read("beasts");
        captain.Badges = Read("badges");
        captain.Licenses = Read("licenses", 1) | 1;
        var boat = (BoatKind)Read("boat");
        if (Enum.IsDefined(boat) && captain.Owns(boat)) selectedBoat = boat;
        captain.Rerolls = Read("rerolls");
        captain.Stores = (Supply)Read("stores");
        var quest = (Contract)Read("contract");
        if (Enum.IsDefined(quest)) captain.Quest = quest;
        muted = Read("muted") == 1;
    }
    void SaveProgress()
    {
        var cfg = new ConfigFile();
        void Write(string key, int value) => cfg.SetValue("captain", key, value);
        Write("silver", captain.Silver);
        Write("wins", captain.Wins);
        Write("voyages", captain.Voyages);
        Write("level", captain.BestLevel);
        Write("kills", captain.BestKills);
        Write("islands", captain.Islands);
        Write("sights", captain.Sights);
        Write("beasts", captain.Beasts);
        Write("badges", captain.Badges);
        Write("licenses", captain.Licenses);
        Write("boat", (int)selectedBoat);
        Write("rerolls", captain.Rerolls);
        Write("stores", (int)captain.Stores);
        Write("contract", (int)captain.Quest);
        Write("muted", muted ? 1 : 0);
        if (cfg.Save("user://captain.cfg") != Error.Ok) GD.PushWarning("Could not save the captain’s log.");
    }
}
