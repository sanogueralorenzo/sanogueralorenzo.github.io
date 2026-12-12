using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    public partial class Hud : Node2D
    {
        StyleBoxFlat plate = null!, labelPlate = null!, gearPlate = null!, tipPlate = null!;
        public override void _Ready()
        {
            plate = Game.Box(new Color(NauticalPalette.Navy, .55f), 8);
            labelPlate = Game.Box(new Color(NauticalPalette.Navy, .86f), 7);
            gearPlate = Game.Box(new Color(NauticalPalette.Navy, .65f), 6);
            tipPlate = Game.Box(new Color(NauticalPalette.Navy, .95f), 8);
        }
        public Game Game = null!; public Font TitleFont = null!, BodyFont = null!;
        void Text(Vector2 p, string text, int size = 22, bool heading = false, Color? color = null) => DrawString(heading ? TitleFont : BodyFont, p, text, HorizontalAlignment.Left, -1, size, color ?? NauticalPalette.Cream);
        void Bar(Vector2 p, Vector2 size, float value, Color color)
        {
            DrawRect(new(p, size), new Color(NauticalPalette.Navy, .92f));
            float width = (size.X - 2) * Math.Clamp(value, 0, 1);
            if (width > 0) DrawRect(new(p + Vector2.One, new Vector2(width, size.Y - 2)), color);
        }
        Rect2 EquipmentBounds(int slot, int count)
        {
            var size = GetViewportRect().Size;
            float rowWidth = count * 56 - 8;
            return new(new Vector2((size.X - rowWidth) / 2 + slot * 56, size.Y - 62), new Vector2(48, 48));
        }
        public int EquipmentAt(Vector2 pointer)
        {
            var equipped = Enumerable.Range(0, Voyage.UpgradeNames.Length).Where(i => Game.Run.Rank(i) > 0).ToArray();
            for (int slot = 0; slot < equipped.Length; slot++)
                if (EquipmentBounds(slot, equipped.Length).HasPoint(pointer)) return equipped[slot];
            return -1;
        }
        public override void _Draw()
        {
            if (Game.title) return; var r = Game.Run; var size = GetViewportRect().Size;
            Conditions(r, size);
            string level = $"LVL {r.Level}    ·    {r.Xp}/{r.NextXp} XP";
            var levelPosition = new Vector2(size.X - 14 - TitleFont.GetStringSize(level, fontSize: 20).X, 30);
            Text(levelPosition, level, 20, true, NauticalPalette.Cream);
            int seconds = (int)r.CombatTime;
            string[] counters = [$"{seconds / 60:00}:{seconds % 60:00}", Game.captain.Silver.ToString(), r.Kills.ToString()];
            float countersWidth = counters.Sum(value => BodyFont.GetStringSize(value, fontSize: 21).X + 48) + 12;
            DrawStyleBox(plate, new Rect2(14, 16, countersWidth, 44));
            float counterX = 38;
            for (int i = 0; i < counters.Length; i++)
            {
                CounterIcon(new(counterX, 38), i);
                Text(new(counterX + 20, 45), counters[i], 21);
                counterX += BodyFont.GetStringSize(counters[i], fontSize: 21).X + 48;
            }
            var healthPosition = Game.ocean.ElevatedScreen(r.Position, ActorArt3D.BoatHudHeight) + new Vector2(-34, -13);
            DrawRect(new(healthPosition - Vector2.One, new(70, 10)), NauticalPalette.Cream);
            Bar(healthPosition, new(68, 8), r.Health / r.MaxHealth, r.Health < .25f * r.MaxHealth ? new Color("ffba55") : new Color("42dfbd"));
            DrawStatus(r, size);
            foreach (var enemy in r.Enemies.Where(e => e.Health < e.MaxHealth && e.Kind != EnemyKind.Leviathan))
            {
                var at = Game.ocean.ElevatedScreen(enemy.Position, enemy.Kind == EnemyKind.Serpent ? 1.1f : .55f) + new Vector2(-17, -8);
                Bar(at, new(34, 4), enemy.Health / enemy.MaxHealth, NauticalPalette.Coral);
            }
            if (Game.lootNoticeTime > 0 && r.IsActive)
            {
                float alpha = Math.Min(1, Game.lootNoticeTime / .4f);
                float width = BodyFont.GetStringSize(Game.lootNotice, fontSize: 21).X;
                var at = Game.ocean.Screen(Game.lootNoticePosition) + new Vector2(-width / 2, -35 - (1.2f - Game.lootNoticeTime) * 24);
                Text(at + Vector2.One, Game.lootNotice, 21, true, new Color(NauticalPalette.Navy, alpha));
                Text(at, Game.lootNotice, 21, true, new Color(NauticalPalette.Cream, alpha));
            }
            if (r.IsBoosting || r.Boost < 100)
            {
                var boostAt = Game.ocean.Screen(r.Position) + new Vector2(0, 36);
                DrawArc(boostAt, 16, .15f, Mathf.Pi - .15f, 24, r.BoostExhausted ? new Color(NauticalPalette.Coral, .7f) : new Color(NauticalPalette.Navy, .9f), 5, true);
                DrawArc(boostAt, 16, .15f, .15f + (Mathf.Pi - .3f) * Math.Max(.015f, r.Boost / 100), 24, r.BoostExhausted ? NauticalPalette.Coral : NauticalPalette.Aqua, 3, true);
                if (r.BoostExhausted)
                {
                    DrawStyleBox(labelPlate, new(boostAt + new Vector2(-55, 20), new Vector2(110, 23)));
                    Text(boostAt + new Vector2(-46, 36), "Release boost", 13);
                }
            }
            var equipped = Enumerable.Range(0, Voyage.UpgradeNames.Length).Where(i => r.Rank(i) > 0).ToArray();
            for (int slot = 0; slot < equipped.Length; slot++)
            {
                int item = equipped[slot];
                var bounds = EquipmentBounds(slot, equipped.Length);
                var p = bounds.Position;
                DrawStyleBox(gearPlate, bounds);
                DrawSetTransform(p + new Vector2(4, 2));
                UpgradeSymbol.DrawSymbol(this, item, NauticalPalette.Aqua);
                DrawSetTransform(Vector2.Zero);
                DrawCircle(p + new Vector2(42, 40), 10, NauticalPalette.Navy);
                Text(p + new Vector2(38, 45), r.Rank(item).ToString(), 13, true);
                if (bounds.HasPoint(Game.uiPointer))
                {
                    string name = $"{Voyage.UpgradeNames[item]} · Rank {r.Rank(item)}";
                    string detail = Voyage.UpgradeDescriptions[item];
                    float width = Math.Max(BodyFont.GetStringSize(detail, fontSize: 16).X, 220) + 28;
                    var at = new Vector2(Math.Clamp(p.X + 24 - width / 2, 12, size.X - width - 12), p.Y - 75);
                    DrawStyleBox(tipPlate, new(at, new Vector2(width, 64)));
                    Text(at + new Vector2(14, 24), name, 17, true);
                    Text(at + new Vector2(14, 48), detail, 16);
                }
            }
            Bar(Vector2.Zero, new(size.X, 8), r.Xp / (float)r.NextXp, NauticalPalette.Aqua);
            DrawCompass(size);
            if (Game.toastTime > 0 && r.IsActive) Tag(new(size.X / 2, 146), Game.toast, NauticalPalette.Cream, 19);
            var boss = r.Enemies.FirstOrDefault(e => e.Kind == EnemyKind.Leviathan && e.Health > 0);
            if (boss != null)
            {
                Tag(new(size.X / 2, 55), boss.Shell > 0 ? "CROWNCLAW    /    SHIELDED" : "THE CROWNCLAW", NauticalPalette.Cream);
                Bar(new(size.X / 2 - 200, 80), new(400, 9), boss.Health / boss.MaxHealth, boss.Shell > 0 ? NauticalPalette.Aqua : NauticalPalette.Coral);
            }
        }
        void Tag(Vector2 center, string value, Color color, int fontSize = 17)
        {
            float width = BodyFont.GetStringSize(value, fontSize: fontSize).X;
            var origin = center - new Vector2(width / 2, 0);
            DrawStyleBox(labelPlate, new(origin - new Vector2(12, 15), new Vector2(width + 24, 31)));
            Text(origin + new Vector2(0, 6), value, fontSize, false, color);
        }
        void DrawStatus(Voyage r, Vector2 size)
        {
            var gold = new Color("ffd78f");
            if (!r.BossSpawned)
            {
                int left = (int)Math.Ceiling(SpawnDirector.BossArrivalSeconds - r.CombatTime);
                Tag(new(size.X / 2, 38), $"Crownclaw   ·   {left / 60:00}:{left % 60:00}", NauticalPalette.Cream);
            }
            if (r.Weather != SeaEvent.Calm) Tag(new(size.X / 2, 78), $"{r.EventTitle}   ·   {Math.Ceiling(r.EventLeft)}s", gold);
            if (Game.captain.Quest != Contract.None)
                Tag(new(144, 85), $"{Captain.TaskName(Game.captain.Quest)}   ·   {Game.captain.Progress(r)}/{Game.captain.Target}", gold, 15);
            string ability = r.AbilityCooldown <= 0 ? "Ready" : $"{Math.Ceiling(r.AbilityCooldown)}s";
            Tag(new(125, size.Y - 34), $"E    {r.Spec.Ability}    ·    {ability}", r.AbilityCooldown <= 0 ? NauticalPalette.Aqua : NauticalPalette.Cream);
            Bar(new(36, size.Y - 15), new(178, 4), 1 - r.AbilityCooldown / Voyage.AbilityInterval, NauticalPalette.Aqua);
            if (r.Ward > 0 || r.Overdrive > 0)
                DrawArc(Game.ocean.Screen(r.Position), 62, 0, Mathf.Tau * Math.Max(r.Ward, r.Overdrive) / 4, 52, r.Ward > 0 ? NauticalPalette.Aqua : gold, 3, true);
            if (r.Evolution != "") Tag(new(size.X - 125, size.Y - 34), r.Evolution, gold);
            if (r.AtDock) Tag(new(size.X / 2, size.Y - 103), "H   ·   End voyage and dock", gold);
            else if (r.CombatTime < 10 && Game.captain.Voyages == 0 && r.Level == 1)
                Tag(new(size.X / 2, size.Y - 103), "WASD or click to sail     ·     Space to boost     ·     Weapons aim automatically", NauticalPalette.Cream);
            else if (r.CombatTime < 24 && r.Level > 1 && r.IslandsVisited == 1 && Game.captain.Voyages == 0 && Game.toastTime <= 0)
                Tag(new(size.X / 2, size.Y - 103), "Sail southeast to the lighthouse to reveal more of the chart", gold);
            float y = 122;
            foreach (var (label, duration) in new[] { ("Wide chart", r.ChartTime), ("Free boost", r.Tailwind), ("Rapid fire", r.Rally) })
                if (duration > 0) { Tag(new(106, y), $"{label}   ·   {Math.Ceiling(duration)}s", NauticalPalette.Aqua, 15); y += 35; }
            foreach (var p in r.World.Places)
            {
                if (!r.Fresh(p) || (p.Kind == PlaceKind.Whirlpool && (r.FightingBoss || r.Weather == SeaEvent.Admiral))) continue;
                bool first = p.Id == StartingArea.FirstChest.Id;
                var at = Game.ocean.Screen(p.Position);
                if (first && r.CombatTime < 22 && r.Level == 1 && at.X > 0 && at.X < size.X && at.Y > 0 && at.Y < size.Y)
                {
                    var point = (at + Vector2.Up * 56).Clamp(new(110, 110), size - new Vector2(110, 160));
                    Tag(point, "Beach chest   ·   Level up", gold);
                    DrawColoredPolygon([point + new Vector2(-6, 20), point + new Vector2(6, 20), point + new Vector2(0, 28)], gold);
                }
                else if (p.Kind is PlaceKind.Island or PlaceKind.Whirlpool && r.Charted(p) && Voyage.Service(p) != "" &&
                    at.X > 124 && at.X < size.X - 124 && at.Y > 160 && at.Y < size.Y - 50)
                    Tag(at + Vector2.Up * 55, Voyage.Service(p), gold, 15);
            }
            foreach (var enemy in r.Enemies)
            {
                string name = enemy.Role switch { Role.Admiral => "Red Admiral", Role.Guard => "Guardian", Role.Golden => "Golden quarry", _ => "" };
                if (name != "") Tag(Game.ocean.Screen(enemy.Position) + Vector2.Up * 82, name, gold, 15);
            }
        }
        void Conditions(Voyage r, Vector2 size)
        {
            float time = Game.ocean.Clock;
            if (r.Weather == SeaEvent.Ghosts)
                DrawRect(new(Vector2.Zero, size), new Color(.08f, .03f, .28f, .28f));
            if (r.Weather == SeaEvent.Storm)
            {
                DrawRect(new(Vector2.Zero, size), new Color(.06f, .11f, .22f, .34f));
                for (int i = 0; i < 170; i++)
                {
                    var drop = new Vector2(Mathf.PosMod(i * 319 - time * 235, size.X), (i * 177 + time * (670 + i % 23 * 7)) % size.Y);
                    DrawLine(drop, drop + new Vector2(-5, 17), new Color(.75f, .9f, 1, .26f), 1.4f);
                }
            }
            if (Game.ocean.Impact > 0) DrawRect(new(Vector2.Zero, size), new Color(NauticalPalette.Coral, Game.ocean.Impact * .23f));
        }
        void CounterIcon(Vector2 center, int kind)
        {
            var ink = NauticalPalette.Navy;
            if (kind == 0)
            {
                DrawCircle(center, 11, NauticalPalette.Cream, false, 2, true);
                DrawLine(center, center + new Vector2(0, -7), NauticalPalette.Cream, 2, true);
                DrawLine(center, center + new Vector2(5, 3), NauticalPalette.Cream, 2, true);
                DrawCircle(center, 2, NauticalPalette.Cream);
            }
            else if (kind == 1)
            {
                Color metal = new("c5d4e2");
                Vector2[] rim = Enumerable.Range(0, 6).Select(i => center + Vector2.FromAngle(i * Mathf.Tau / 6) * 12).ToArray();
                DrawColoredPolygon(rim, metal);
                DrawCircle(center, 8, metal.Darkened(.3f), false, 1.5f, true);
                DrawColoredPolygon([center + new Vector2(0, -5), center + new Vector2(3, 0), center + new Vector2(0, 5), center + new Vector2(-3, 0)], ink);
                DrawArc(center, 10, Mathf.Pi, Mathf.Pi * 1.5f, 8, metal.Lightened(.3f), 1.5f, true);
            }
            else
            {
                DrawCircle(center + new Vector2(0, -2), 10, NauticalPalette.Cream);
                DrawRect(new Rect2(center + new Vector2(-6, 4), new Vector2(12, 7)), NauticalPalette.Cream);
                DrawCircle(center + new Vector2(-4, -2), 3, ink);
                DrawCircle(center + new Vector2(4, -2), 3, ink);
                DrawColoredPolygon([center + new Vector2(0, 1), center + new Vector2(-2, 5), center + new Vector2(2, 5)], ink);
                for (int x = -2; x <= 2; x += 4) DrawLine(center + new Vector2(x, 8), center + new Vector2(x, 11), ink, 1.5f);
            }
        }
        void DrawCompass(Vector2 size)
        {
            var r = Game.Run;
            var center = new Vector2(size.X - 100, 140);
            Color paper = new("e1d1a5"), ink = new("526963"), coast = new("a8ad7e");
            DrawCircle(center + new Vector2(0, 3), 82, new Color(NauticalPalette.Navy, .3f));
            DrawCircle(center, 80, paper);
            DrawArc(center, 77, 0, Mathf.Tau, 64, ink, 1.5f, true);
            DrawArc(center, 63, 0, Mathf.Tau, 64, new Color(ink, .22f), 1, true);
            for (int i = 0; i < 8; i++)
            {
                var direction = Vector2.FromAngle(i * Mathf.Tau / 8);
                DrawLine(center + direction * 12, center + direction * 59, new Color(ink, .15f), 1, true);
                DrawLine(center + direction * 71, center + direction * 75, ink, 1, true);
            }
            Text(center + new Vector2(-5, -64), "N", 13, true, ink);
            foreach (var place in r.World.Places)
            {
                if (!r.Charted(place) && place.Id != StartingArea.FirstChest.Id && place.Id != "home:light") continue;
                if (place.Kind is PlaceKind.Barrel or PlaceKind.Treasure or PlaceKind.Whirlpool && !r.Fresh(place)) continue;
                var offset = NauticalPalette.G(place.Position - r.Position) / r.ChartScale;
                if (offset.Length() > 56)
                {
                    if (place.Id == "home:light" && r.Fresh(place) && r.CombatTime < 24 && r.Level > 1)
                    {
                        var beacon = center + offset.Normalized() * 57;
                        DrawCircle(beacon, 6, ink);
                        DrawCircle(beacon, 4, new Color("ffe386"));
                    }
                    continue;
                }
                var at = center + offset;
                if (place.Kind == PlaceKind.Harbor) ChartAnchor(at, ink);
                else if (place.Kind == PlaceKind.Barrel)
                {
                    if (r.Health >= r.MaxHealth) continue;
                    DrawLine(at + Vector2.Left * 4, at + Vector2.Right * 4, new Color("107960"), 3);
                    DrawLine(at + Vector2.Up * 4, at + Vector2.Down * 4, new Color("107960"), 3);
                }
                else if (place.Kind == PlaceKind.Whirlpool) DrawArc(at, 4, 0, 5.5f, 18, new Color("535491"), 2);
                else if (place.Kind == PlaceKind.Treasure)
                {
                    DrawLine(at - new Vector2(4,4), at + new Vector2(4,4), new Color("993934"), 2.5f);
                    DrawLine(at - new Vector2(4,-4), at + new Vector2(4,-4), new Color("993934"), 2.5f);
                }
                else if (place.Kind == PlaceKind.Current) { var d=NauticalPalette.G(OceanWorld.FlowDirection(place)); DrawLine(at-d*5,at+d*5,ink,1.5f); DrawLine(at+d*5,at+d.Orthogonal()*3,ink,1.5f); }
                else
                {
                    float radius = Math.Clamp(place.Radius / r.ChartScale, 3, 11);
                    var outline = place.Shape is { } shape
                        ? shape.Shore.Select(p => at + NauticalPalette.G(p) / place.Radius * radius).ToArray()
                        : Enumerable.Range(0, 7).Select(i => at + Vector2.FromAngle(i * Mathf.Tau / 7) * radius * (i % 2 == 0 ? 1 : .8f)).ToArray();
                    DrawColoredPolygon(outline, coast);
                    DrawPolyline(outline.Append(outline[0]).ToArray(), ink, 1, true);
                    if (r.Fresh(place) && place.Landmark != LandmarkKind.None)
                    {
                        DrawCircle(at, 4, ink);
                        DrawCircle(at, 2.5f, new Color("ffe386"));
                    }
                }
            }
            var boss = r.Enemies.FirstOrDefault(e => e.Kind == EnemyKind.Leviathan && e.Health > 0);
            if (boss != null)
            {
                var d = NauticalPalette.G(boss.Position - r.Position) / r.ChartScale;
                if (d.Length() > 59) d = d.Normalized() * 59;
                DrawCircle(center + d, 4, new Color("b45143"));
            }
            foreach (var target in r.Fleet.Select(p => p.Position).Concat(r.Enemies.Where(e => e.Role is Role.Admiral or Role.Guard or Role.Golden).Select(e => e.Position)))
            {
                var d = NauticalPalette.G(target - r.Position) / r.ChartScale;
                var marker = center + d.LimitLength(58);
                DrawCircle(marker, 5, ink);
                DrawCircle(marker, 3.5f, new Color("ffc345"));
            }
            Vector2[] pointer = [new(0, -8), new(-5, 6), new(0, 3), new(5, 6)];
            DrawColoredPolygon(pointer.Select(p => center + p.Rotated(r.Heading)).ToArray(), NauticalPalette.Navy);
        }
        void ChartAnchor(Vector2 at, Color ink)
        {
            DrawCircle(at + new Vector2(0, -5), 2, ink, false, 1.5f, true);
            DrawLine(at + new Vector2(0, -3), at + new Vector2(0, 6), ink, 1.5f, true);
            DrawLine(at + new Vector2(-3, -1), at + new Vector2(3, -1), ink, 1.5f, true);
            DrawArc(at + new Vector2(0, 1), 5, 0, Mathf.Pi, 12, ink, 1.5f, true);
        }
    }
}
