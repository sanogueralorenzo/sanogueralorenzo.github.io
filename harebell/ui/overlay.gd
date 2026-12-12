extends Control

const Glyphs := preload("res://ui/glyphs.gd")
const CREAM := Color("fff5d9")
const GOLD := Color("ffd357")
const INK := Color("201933")
const SHADE := Color("211939ec")
const MINT := Color("96ffe2")
const CORAL := Color("ff5461")
const VIOLET := Color("ad99ff")
const ACCENTS := [GOLD, MINT, VIOLET]
var game
var serif := FontVariation.new()
var sans := FontVariation.new()


func _ready():
	serif.base_font = preload("res://ui/fraunces.ttf")
	serif.variation_opentype = {0x77676874: 780, 0x534f4654: 60, 0x6f70737a: 86}
	sans.base_font = preload("res://ui/nunito.ttf")
	sans.variation_opentype = {0x77676874: 730}


func label(p: Vector2, value: String, px: int, color := CREAM, title := false, centered := true, outline := 0):
	var font := serif if title else sans
	if centered:
		p.x -= font.get_string_size(value, HORIZONTAL_ALIGNMENT_LEFT, -1, px).x * .5
	p.y += px * .34
	if outline > 0:
		draw_string_outline(font, p, value, HORIZONTAL_ALIGNMENT_LEFT, -1, px, outline, INK)
	draw_string(font, p, value, HORIZONTAL_ALIGNMENT_LEFT, -1, px, color)


func panel(center: Vector2, extent: Vector2, color := SHADE, border := Color.TRANSPARENT, radius := 22):
	var style := StyleBoxFlat.new()
	style.bg_color = color
	style.set_corner_radius_all(radius)
	if border.a > 0:
		style.border_color = border
		style.set_border_width_all(2)
	draw_style_box(style, Rect2(center - extent * .5, extent))


func diamond(p: Vector2, r: float, c: Color):
	draw_colored_polygon(
		PackedVector2Array(
			[p + Vector2(0, -r), p + Vector2(r * .76, 0), p + Vector2(0, r), p + Vector2(-r * .76, 0)]
		),
		c
	)


func emblem(p: Vector2, r: float, c: Color, count := 5):
	for j in count:
		var a := Vector2.from_angle(j * TAU / count - PI * .5)
		var v := a.orthogonal() * .31
		draw_colored_polygon(PackedVector2Array([p, p + (a * .58 + v) * r, p + a * r, p + (a * .58 - v) * r]), c)
	draw_circle(p, r * .28, INK)
	draw_circle(p, r * .15, CREAM)


func heart(p: Vector2, on: bool):
	var c := CORAL if on else Color("544568")
	draw_circle(p + Vector2(-6, -4), 8, c, true, -1, true)
	draw_circle(p + Vector2(6, -4), 8, c, true, -1, true)
	draw_colored_polygon(PackedVector2Array([p + Vector2(-13, -1), p + Vector2(0, 14), p + Vector2(13, -1)]), c)
	if on:
		draw_circle(p + Vector2(-6, -6), 2.7, CREAM)


func world(v: Vector2, h := .1) -> Vector2:
	return game.camera.unproject_position(Vector3(v.x, h, v.y))


func path(p: Vector2, q: Vector2, c: Color):
	draw_line(p, q, Color(INK, .52), 8, true)
	draw_line(p, q, c, 4, true)


func pointer(at: Vector2, danger: bool):
	var p := world(at, 1.8)
	var center := size * .5
	var diff := p - center
	var clamped := diff / maxf(1, maxf(absf(diff.x) / (center.x - 50), absf(diff.y) / (center.y - 135)))
	var edge := clamped.length() < diff.length() - .01
	if not edge and danger:
		return
	var dir := diff.normalized() if edge else Vector2.DOWN
	var tip := clamped + center if edge else p - Vector2(0, 59 + sin(game.elapsed * 5) * 6)
	var side := dir.orthogonal() * 12
	var c := CORAL if danger else GOLD
	draw_circle(tip, 23, INK)
	draw_colored_polygon(PackedVector2Array([tip + dir * 33, tip + side + dir * 16, tip - side + dir * 16]), c)
	if danger:
		label(tip, "!", 25, CORAL)
	else:
		emblem(tip, 18, c)


func warnings():
	for seal in game.night.circles:
		label(world(seal[0]), "MOVE", 20, CREAM, false, true, 7)
	for e in game.night.enemies:
		if e.wind > 0:
			var p := world(e.p)
			var end := world(e.p + e.aim * (11 if e.kind == "owl" else 9))
			if e.kind != "moth":
				draw_line(p, end, Color("ed134245"), 64, true)
				draw_dashed_line(p, end, Color("ff695d"), 6, 14, true, true)
			else:
				for a in [-.24, 0, .24]:
					draw_dashed_line(p, world(e.p + e.aim.rotated(a) * 8), Color("ff9383ac"), 3, 10)
		if e.hp < e.max_hp and e.kind != "owl":
			var p := world(e.p, 1.85) - Vector2(21, 0)
			draw_rect(Rect2(p - Vector2(2, 2), Vector2(46, 9)), INK)
			draw_rect(Rect2(p, Vector2(42 * float(e.hp) / e.max_hp, 5)), CORAL)
	for b in game.impact.bolts:
		var p := world(b[0], .7)
		var q := world(b[1], .7)
		var mid := (p + q) * .5
		path(p, mid + Vector2(-10, 8), MINT)
		path(mid + Vector2(-10, 8), mid + Vector2(10, -8), MINT)
		path(mid + Vector2(10, -8), q, MINT)


func playing():
	var g = game
	warnings()
	if g.wound > 0:
		draw_rect(Rect2(Vector2.ZERO, size), Color(CORAL, g.wound * .56), false, 31)
	for b in g.night.pellets:
		if b.call_id:
			var pt := world(b.p, .56)
			draw_line(pt + Vector2(6, 0), pt + Vector2(6, -21), CREAM, 3, true)
			draw_line(pt + Vector2(5, -20), pt + Vector2(14, -16), CREAM, 4, true)
			draw_circle(pt, 6, CREAM)
	if g.rung < 3 and g.charge >= g.need():
		for flower in g.flowers:
			if not flower.awake:
				pointer(flower.pos, false)
	if g.night.boss:
		pointer(g.night.boss.p, true)
	var w: float = g.max_hp * 35 + 44
	panel(Vector2(32 + w * .5, 57), Vector2(w, 58))
	for i in g.max_hp:
		heart(Vector2(71 + 35 * i, 57), i < g.hp)
	if g.hero.chain >= 2:
		label(Vector2(44, 118), "%d × streak" % g.hero.chain, 28, GOLD, true, false, 8)
	if g.rung < 3:
		var pos := Vector2(size.x - 197, 80)
		panel(pos, Vector2(330, 106))
		for i in 3:
			emblem(pos + Vector2(58 + i * 35, -19), 16, GOLD if i < g.rung else VIOLET)
		var ready_now: bool = g.charge >= g.need()
		var title := "Land on a bell" if ready_now else "Sound   %d / %d" % [g.charge, g.need()]
		label(pos + Vector2(-142, -20), title, 24, GOLD if ready_now else CREAM, true, false)
		var text := "Thump the shadows"
		if ready_now:
			var left: int = g.need() + g.BONUS - g.charge
			text = "%d more for two gifts" % left if left > 0 else "Two gifts ready!"
		label(pos + Vector2(-142, 21), text, 20, MINT if ready_now else CREAM, false, false)
		draw_rect(Rect2(pos + Vector2(-142, 1), Vector2(284, 4)), Color("60567a"))
		draw_rect(Rect2(pos + Vector2(-142, 1), Vector2(284 * minf(1, float(g.charge) / g.need()), 4)), GOLD)
	else:
		var boss = g.night.boss
		var pos := Vector2(size.x * .5, 57)
		panel(pos, Vector2(440, 72))
		label(
			pos - Vector2(0, 11),
			"The Quiet   ·   Last light" if g.night.furious else "The Quiet   ·   Owl of the Fold",
			23,
			CREAM,
			true
		)
		draw_rect(Rect2(pos + Vector2(-194, 12), Vector2(388, 8)), Color("544568"))
		draw_rect(Rect2(pos + Vector2(-194, 12), Vector2(388 * maxf(0, float(boss.hp) / boss.max_hp), 8)), CORAL)
		var tally := Vector2(size.x - 157, 65)
		panel(tally, Vector2(250, 76))
		label(
			tally - Vector2(0, 15),
			"Answered!" if g.night.response > 0 else "Return three calls",
			20,
			MINT if g.night.response > 0 else CREAM
		)
		for i in 3:
			diamond(tally + Vector2(38 * (i - 1), 14), 12, MINT if g.night.replies > i else Color("bd80b3"))
		if g.night.replies == 0:
			panel(Vector2(size.x * .5, size.y - 54), Vector2(500, 55))
			label(Vector2(size.x * .5, size.y - 54), "Gold dive on pink notes to answer", 22, Color("ffb6e7"))
	if g.time < 11 and g.rung == 0 and g.charge < g.need():
		var p := Vector2(size.x * .5, size.y - 54)
		panel(p, Vector2(552, 55))
		var control := "Stick to move     ·     A" if g.joy else "WASD to move     ·     Space"
		label(p, control + " to dive on gold", 22, GOLD if g.hero.crest() else CREAM)
	if g.song.notes.size():
		for i in g.song.notes.size():
			var key = g.song.notes[i]
			var p := Vector2(55 + i * 49, size.y - 53)
			draw_circle(p, 22, INK)
			Glyphs.paint(self, key, p, 16, ACCENTS[g.song.CARDS.keys().find(key) % 3])


func tune(p: Vector2):
	var book = game.song
	var name_tag: String = book.TUNES[book.tune]
	if book.available() > 1:
		name_tag = "‹     " + name_tag + "     ›"
	label(p, name_tag, 29, GOLD, true)
	label(p + Vector2(0, 37), book.DETAILS[book.tune], 21, CREAM)
	var progress := "%d bells rung    /    Record ×%d" % [book.voices, book.record]
	if book.available() < book.COST.size():
		progress += "    /    Next voice at %d" % book.COST[book.available()]
	label(p + Vector2(0, 70), progress, 18, MINT)


func start_key(p: Vector2, again: bool):
	panel(p + Vector2(0, 5), Vector2(350, 64), Color("a34a34"))
	panel(p, Vector2(350, 64), GOLD)
	label(
		p, ("A" if game.joy else "SPACE") + "     " + ("Send another echo" if again else "Send an echo"), 22, INK
	)


func home():
	var x := size.x * .26
	var y := size.y * .5
	var a := size.x * .34
	var b := size.x * .72
	var shade := Color(INK, .89)
	draw_rect(Rect2(0, 0, a, size.y), shade)
	draw_polygon(
		[Vector2(a, 0), Vector2(b, 0), Vector2(b, size.y), Vector2(a, size.y)],
		[shade, Color(INK, 0), Color(INK, 0), shade]
	)
	emblem(Vector2(x, y - 306), 30, GOLD)
	label(Vector2(x, y - 207), "Harebell", 119, INK, true)
	label(Vector2(x, y - 214), "Harebell", 119, CREAM, true)
	label(Vector2(x, y - 111), "An owl stole the sound of morning.", 26, CREAM, true)
	label(Vector2(x, y - 69), "Each night, Pip sends her echo up the roots.", 23)
	label(Vector2(x, y - 34), "Ring three flowers. Wake the burrows.", 23)
	if game.song.voices > 0:
		tune(Vector2(x, y + 47))
	else:
		label(Vector2(x, y + 51), "Move with WASD or arrows", 21, MINT)
		label(Vector2(x, y + 87), "Dive with Space when the ring turns gold", 21, GOLD)
	start_key(Vector2(x, y + 211), false)
	label(
		Vector2(x, y + 297), "Esc   Pause      ·      M   " + ("Sound off" if game.song.muted else "Sound on"), 18
	)


func card_rect(i: int) -> Rect2:
	return Rect2(size * .5 + Vector2((i - 1) * 376 - 172, -138), Vector2(344, 336))


func hover(p: Vector2) -> int:
	for i in 3:
		if card_rect(i).has_point(p):
			return i
	return -1


func draft():
	var p := size * .5
	label(p - Vector2(0, 285), game.song.message(game.rung), 32, CREAM, true)
	label(
		p - Vector2(0, 208), "Gift %d of 2" % (3 - game.picks) if game.extra else "Choose a gift", 54, GOLD, true
	)
	for i in 3:
		var key = game.song.options[i]
		var entry = game.song.CARDS[key]
		var rect := card_rect(i)
		var c := rect.get_center()
		var idx: int = game.song.CARDS.keys().find(key)
		var color: Color = ACCENTS[idx % 3]
		panel(
			c,
			rect.size,
			Color("35284b") if game.selected == i else SHADE,
			color if game.selected == i else Color("725d82")
		)
		Glyphs.paint(self, key, c - Vector2(0, 96), 45, color)
		label(c - Vector2(0, 15), entry[0], 32, color, true)
		draw_multiline_string(
			sans, c + Vector2(-143, 43), entry[1], HORIZONTAL_ALIGNMENT_CENTER, 286, 21, -1, CREAM
		)
		label(c - Vector2(134, 132), str(i + 1), 19, color)
	label(p + Vector2(0, 268), "Left / right     ·     " + ("A" if game.joy else "Enter") + " to choose", 21)


func result():
	var p := size * .5
	panel(p, Vector2(935, 682), SHADE)
	emblem(p - Vector2(0, 277), 28, GOLD)
	var title := "Morning answers" if game.mode == "win" else "An echo fades"
	if game.answered:
		title = "A fourth voice"
	label(p - Vector2(0, 193), title, 67, CREAM, true)
	label(p - Vector2(0, 106), game.reply, 21, GOLD)
	label(
		p - Vector2(0, 40),
		(
			"%d / 3 bells       %d shadows       %d best streak       %d:%02d"
			% [game.rung, game.kills, game.best, int(game.time) / 60, int(game.time) % 60]
		),
		21
	)
	if game.unlock:
		label(p + Vector2(0, 14), game.unlock + " voice unlocked", 20, MINT)
	tune(p + Vector2(0, 80))
	start_key(p + Vector2(0, 246), true)


func _draw():
	if not game or game.curtain > 0:
		return
	if game.mode == "home":
		home()
		return
	if game.mode == "play":
		playing()
		return
	draw_rect(Rect2(Vector2.ZERO, size), Color("181026ac"))
	match game.mode:
		"pause":
			var c := size * .5
			panel(c, Vector2(760, 560))
			label(c - Vector2(0, 184), "A held breath", 56, GOLD, true)
			var list := PackedStringArray()
			for key in game.song.notes:
				list.append(game.song.CARDS[key][0])
			draw_multiline_string(
				sans, c - Vector2(320, 85), "   ·   ".join(list), HORIZONTAL_ALIGNMENT_CENTER, 640, 22, -1, MINT
			)
			label(c + Vector2(0, 56), "Dive on gold. Bring sound to a flower by landing on it.", 22)
			label(
				c + Vector2(0, 108),
				(
					"Gold dive on three calls to befriend the owl."
					if game.rung == 3
					else "Six extra shadows earn a second gift."
				),
				22
			)
			label(c + Vector2(0, 192), "Esc   Resume      ·      M   Sound      ·      R   Return home", 21, GOLD)
		"draft":
			draft()
		"loss", "win":
			result()
