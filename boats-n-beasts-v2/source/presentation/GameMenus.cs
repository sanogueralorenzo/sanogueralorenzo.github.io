using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    StyleBoxFlat Box(Color bg, int radius = 14, Color? border = null)
    {
        var s = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius, ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 15, ContentMarginBottom = 15 };
        if (border != null) { s.BorderColor = border.Value; s.SetBorderWidthAll(2); } return s;
    }
    Label Label(string text, int size = 22, bool heading = false, Color? color = null)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeFontOverride("font", heading ? titleFont : bodyFont); l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", color ?? NauticalPalette.Cream); return l;
    }
    Button Button(string text, Action action, bool primary = false, bool disabled = false, bool purchase = false)
    {
        var b = new Button { Text = text, CustomMinimumSize = new(0, 46), Disabled = disabled, MouseDefaultCursorShape = disabled ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand };
        b.AddThemeFontOverride("font", bodyFont); b.AddThemeFontSizeOverride("font_size", 19);
        b.AddThemeColorOverride("font_color", primary ? NauticalPalette.Navy : NauticalPalette.Cream); b.AddThemeColorOverride("font_hover_color", NauticalPalette.Navy); b.AddThemeColorOverride("font_focus_color", primary ? NauticalPalette.Navy : NauticalPalette.Cream); b.AddThemeColorOverride("font_pressed_color", NauticalPalette.Navy); b.AddThemeColorOverride("font_disabled_color", new Color(NauticalPalette.Cream, .72f));
        b.AddThemeStyleboxOverride("normal", Box(primary ? NauticalPalette.Aqua : new Color("1d4149"), 9, primary ? null : new Color("547774")));
        b.AddThemeStyleboxOverride("hover", Box(NauticalPalette.Aqua, 9)); b.AddThemeStyleboxOverride("pressed", Box(NauticalPalette.Aqua, 9)); b.AddThemeStyleboxOverride("focus", Box(new Color(0, 0, 0, 0), 9, NauticalPalette.Aqua)); b.AddThemeStyleboxOverride("disabled", Box(new Color("102838"), 9));
        if (purchase)
        {
            b.AddThemeColorOverride("font_color", new Color("edc77e"));
            b.AddThemeStyleboxOverride("normal", Box(new Color("1d4149"), 9, new Color("8c784e")));
        }
        Tween? hover = null;
        void AnimateHover(float scale)
        {
            if (b.Disabled) return;
            hover?.Kill(); b.PivotOffset = b.Size / 2;
            hover = b.CreateTween(); hover.TweenProperty(b, "scale", Vector2.One * scale, .12);
        }
        b.MouseEntered += () => AnimateHover(1.015f);
        b.MouseExited += () => AnimateHover(1);
        b.Pressed += () => { action(); }; return b;
    }
    VBoxContainer Panel(float width, string eyebrow, string heading, string detail)
    {
        var center = new CenterContainer(); center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); menuRoot.AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new(width, 0) };
        var edge = Box(new Color("102f39"), 16, new Color("b69a66"));
        edge.ShadowColor = new Color("061b26", .5f);
        edge.ShadowSize = 12;
        edge.ShadowOffset = new(0, 8);
        edge.ContentMarginLeft = edge.ContentMarginRight = 32;
        edge.ContentMarginTop = edge.ContentMarginBottom = 28;
        panel.AddThemeStyleboxOverride("panel", edge);
        center.AddChild(panel);
        panel.Draw += () =>
        {
            var gold = new Color("e9c780");
            foreach (float x in new[] { 14, panel.Size.X - 14 })
            foreach (float y in new[] { 14, panel.Size.Y - 14 })
                panel.DrawCircle(new(x, y), 2.5f, gold);
            var at = new Vector2(panel.Size.X - 60, 55);
            panel.DrawArc(at, 25, 0, Mathf.Tau, 48, new Color(gold, .45f), 1.2f, true);
            for (int i = 0; i < 8; i++)
            {
                var dir = Vector2.FromAngle(i * Mathf.Pi / 4);
                float length = i % 2 == 0 ? 31 : 18;
                panel.DrawColoredPolygon([at + dir * length, at + dir.Orthogonal() * 5, at], new Color(gold, .8f));
                panel.DrawColoredPolygon([at + dir * length, at - dir.Orthogonal() * 5, at], new Color(gold, .32f));
            }
        };
        var column = new VBoxContainer(); column.AddThemeConstantOverride("separation", 14); panel.AddChild(column);
        column.AddChild(Label(eyebrow.ToUpperInvariant(), 15, false, new Color("e7c381"))); column.AddChild(Label(heading, 32, true)); column.AddChild(Label(detail, 18));
        return column;
    }
    MenuButton MenuAction(string text, MenuGlyph glyph, Action action, bool primary = false)
    {
        var button = new MenuButton { Text = text, Glyph = glyph, Primary = primary };
        button.AddThemeFontOverride("font", bodyFont);
        button.Pressed += action;
        return button;
    }
    bool FocusFirst(Node root)
    {
        foreach (var child in root.GetChildren()) { if (child is Button { Disabled: false } b) { b.GrabFocus(); return true; } if (FocusFirst(child)) return true; }
        return false;
    }
    void TitleMenu()
    {
        var shade = new ColorRect { Color = new(0.021f, .071f, .089f, .27f), MouseFilter = Control.MouseFilterEnum.Ignore };
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); menuRoot.AddChild(shade);
        var center = new CenterContainer(); center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); menuRoot.AddChild(center);
        center.AnchorLeft = .15f;
        var col = new VBoxContainer { CustomMinimumSize = new(380, 0) }; col.AddThemeConstantOverride("separation", 12); center.AddChild(col);
        var logo = Label("BOATS ’n’\nBEASTS  II", 58, true); logo.HorizontalAlignment = HorizontalAlignment.Center;
        logo.AddThemeColorOverride("font_shadow_color", new Color("061c29")); logo.AddThemeConstantOverride("shadow_offset_y", 3);
        col.AddChild(logo);
        var rule = new Control { CustomMinimumSize = new(0, 21), MouseFilter = Control.MouseFilterEnum.Ignore };
        rule.Draw += () =>
        {
            var mid = rule.Size / 2;
            var sand = new Color("e8c477");
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var arm = Vector2.Right * sign;
                rule.DrawLine(mid + arm * 19, mid + arm * 141, sand, 1.4f, true);
                rule.DrawCircle(mid + arm * 148, 2, sand);
            }
            rule.DrawColoredPolygon([mid + Vector2.Up * 10, mid + Vector2.Right * 6, mid + Vector2.Down * 10, mid + Vector2.Left * 6], sand);
            rule.DrawCircle(mid, 2, NauticalPalette.Navy);
        };
        col.AddChild(rule);
        col.AddChild(MenuAction("New voyage", MenuGlyph.Sail, () => { choosingBoat = true; BuildMenu(); }, true));
        col.AddChild(MenuAction($"Harbor    ·    {captain.Silver} silver", MenuGlyph.Harbor, () => Open(PortPage.Harbor)));
        col.AddChild(MenuAction("Captain’s handbook", MenuGlyph.Book, () => { controls = true; BuildMenu(); }));
    }
    void BoatMenu()
    {
        var col = Panel(660, "New voyage", "Choose your boat", "One starting weapon. One open slot. Survive 16 minutes and defeat the Crownclaw.");
        var choices = new HBoxContainer();
        choices.AddThemeConstantOverride("separation", 10);
        col.AddChild(choices);
        foreach (var boat in Enum.GetValues<BoatKind>())
        {
            string name = BoatSpec.For(boat).Name;
            bool owned = captain.Owns(boat);
            var choice = Button(name + (owned ? "" : "   ·   Locked"), () =>
            {
                if (!owned) { Open(PortPage.Shipyard); return; }
                SelectBoat(boat);
                BuildMenu();
            }, selectedBoat == boat);
            choice.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            choices.AddChild(choice);
        }
        var spec = BoatSpec.For(selectedBoat);
        col.AddChild(Label($"{spec.Ability}    ·    {spec.Hull} hull    ·    {spec.Speed} speed", 22, true, NauticalPalette.Aqua));
        col.AddChild(Label(spec.Description, 19));
        if (captain.Quest != Contract.None) col.AddChild(Label("Contract    ·    " + Captain.TaskName(captain.Quest), 18));
        if (captain.Stores != Supply.None || captain.Rerolls > 0)
        {
            string pack = captain.Stores == Supply.None ? "" : $"Provision    ·    {captain.Stores}     /     ";
            col.AddChild(Label($"{pack}Rerolls    ·    {captain.Rerolls}", 18));
        }
        var launch = MenuAction("Set sail", MenuGlyph.Sail, Start, true);
        col.AddChild(launch);
        launch.GrabFocus();
        col.AddChild(Button("Back", () => { choosingBoat = false; BuildMenu(); }));
    }
    void UpgradeMenu()
    {
        string category = Run.UpgradeChoices.Count == 0 ? "All fitted"
            : Run.UpgradeChoices[0] < Run.Weapons.Length ? "Weapons" : "Boat upgrades";
        string hint = category == "Weapons" && Run.WeaponCount == 1
            ? "A new weapon fills your last slot for this voyage." : Run.Evolution != "" ? $"Active evolution    ·    {Run.Evolution}" : "Choose one fitting for this voyage.";
        var col = Panel(740, $"Level {Run.Level}    /    {Run.Spec.Name}", category, hint);
        foreach (int option in Run.UpgradeChoices) AddUpgradeRow(col, option);
        if (Run.CanReroll) col.AddChild(Button($"Reroll    ·    {Run.Rerolls} left", () => { Run.Reroll(); BuildMenu(); }));
        if (Run.UpgradeChoices.Count == 0) col.AddChild(Button("Restore 25 health", () => { Run.TakeUpgradeHeal(); BuildMenu(); }, true));
    }
    void AddUpgradeRow(VBoxContainer column, int option)
    {
        var button = Button("", () => { if (Run.Upgrade(option)) BuildMenu(); });
        string combo = Run.Rank(option) == 0 && option < 6 ? Run.Combo(option) : "";
        button.CustomMinimumSize = new(0, combo == "" ? 106 : 132);
        button.TooltipText = Voyage.UpgradeNames[option];
        // Child content stays readable while the entire row handles mouse and keyboard input.
        button.AddThemeStyleboxOverride("hover", Box(new Color("194454"), 9, NauticalPalette.Aqua));
        button.AddThemeStyleboxOverride("pressed", Box(new Color("205463"), 9, NauticalPalette.Aqua));
        column.AddChild(button);
        var row = new HBoxContainer();
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        row.OffsetLeft = row.OffsetTop = 16; row.OffsetRight = row.OffsetBottom = -16;
        row.AddThemeConstantOverride("separation", 18); button.AddChild(row);
        row.AddChild(new UpgradeSymbol { Kind = option, CustomMinimumSize = new(40, 40), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        text.AddThemeConstantOverride("separation", 6); row.AddChild(text);
        string rank = Run.Rank(option) == 0 ? "New" : $"Level {Run.Rank(option)} → {Run.Rank(option) + 1}";
        text.AddChild(Label($"{Voyage.UpgradeNames[option]} · {rank}", 23, true));
        text.AddChild(Label(Run.UpgradeBenefit(option), 18));
        if (combo != "") text.AddChild(Label(combo, 17, true, new Color("edc77e")));
        ReleaseMenuInput(row);
    }
    void BuildMenu()
    {
        if (menuRoot != null) { layer.RemoveChild(menuRoot); menuRoot.QueueFree(); }
        menuRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        menuRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(menuRoot);
        shownMode = Run.Mode;
        if (!title && Run.IsActive && !controls) return;
        if (!title || controls || choosingBoat || port != PortPage.None)
        {
            var shade = new ColorRect { Color = new(.01f, .065f, .12f, .61f), MouseFilter = Control.MouseFilterEnum.Stop };
            shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            menuRoot.AddChild(shade);
        }
        if (controls) Handbook();
        else if (port != PortPage.None) HarborMenu();
        else if (title && choosingBoat) BoatMenu();
        else if (title) TitleMenu();
        else if (Run.Mode == VoyageMode.Upgrade) UpgradeMenu();
        else if (Run.Mode == VoyageMode.Paused)
        {
            var col = Panel(600, "Paused", "At anchor", Run.BossSlain ? "Open seas  ·  the Crownclaw has fallen." :
                Run.BossSpawned ? "Defeat the Crownclaw. Dodge while its shell is closed." : "Survive until 16:00, then defeat the Crownclaw.");
            col.AddChild(MenuAction("Resume voyage", MenuGlyph.Sail, () => { Run.Mode = VoyageMode.Sailing; BuildMenu(); }, true));
            col.AddChild(MenuAction("Captain’s handbook", MenuGlyph.Book, () => { controls = true; BuildMenu(); }));
            col.AddChild(Button(muted ? "Sound off    ·    M" : "Sound on    ·    M", ToggleAudio));
            col.AddChild(MenuAction("End voyage and dock", MenuGlyph.Harbor, () => BackToTitle(PortPage.Harbor)));
        }
        else
        {
            Record();
            bool won = Run.BossSlain;
            var col = Panel(630, won ? "Voyage complete" : "Voyage ended", won ? "The sea is yours" : "Lost to the deep",
                $"{(int)Run.CombatTime / 60:00}:{(int)Run.CombatTime % 60:00}    ·    {Run.Kills} beasts    ·    Level {Run.Level}    ·    +{Run.SilverEarned + bounty} silver");
            col.AddChild(Label($"Islands visited    {Run.IslandsVisited}     /     Chests    {Run.TreasureCollected}     /     Leagues    {Run.Distance / 1000:0.0}", 18));
            if (won) col.AddChild(MenuAction("Keep exploring", MenuGlyph.Chart, () => { Run.Mode = VoyageMode.Sailing; BuildMenu(); }, true));
            else col.AddChild(MenuAction("Sail again", MenuGlyph.Sail, Start, true));
            col.AddChild(MenuAction("Return to harbor", MenuGlyph.Harbor, () => BackToTitle(PortPage.Harbor)));
            col.AddChild(Button("Back to title", () => BackToTitle()));
        }
        if (!choosingBoat || !title || controls) FocusFirst(menuRoot);
        menuRoot.Modulate = new Color(1, 1, 1, .65f);
        menuRoot.CreateTween().TweenProperty(menuRoot, "modulate:a", 1f, .14);
    }
    void Handbook()
    {
        var col = Panel(850, "Captain’s handbook", "A life on the water", "Survive 16 minutes. Defeat the Crownclaw to claim the sea.");
        void Entry(string title, string detail)
        {
            col.AddChild(Label(title, 22, true, NauticalPalette.Aqua));
            col.AddChild(Label(detail, 18));
        }
        Entry("At the helm", "WASD or arrows to steer. Click the water or chart to plot a course. Hold Space or Shift to boost, then release to refill. E or right-click uses your ability every 14 seconds. Esc pauses. M toggles sound.");
        Entry("Read the coast", "Approach beaches for treasure and visit landmarks for supplies. Ride turquoise currents, cross a whirlpool’s eye to warp, and collect marked barrels to repair 25 hull. Return to the dock and press H to end a voyage.");
        Entry("Build your boat", "Weapons fire automatically. Pair Cannon with Lightning, Whirlpool with Harpoon or Lightning, or Orbs with Mines to evolve. Boat upgrades and weapon choices alternate. Your fittings reset each voyage.");
        Entry("Bring it home", "Earn silver from beasts, special encounters and tavern contracts. Buy permanent licenses or pack supplies for one voyage in the Harbor.");
        col.AddChild(Button("Understood", () => { controls = false; BuildMenu(); }, true));
    }
}
