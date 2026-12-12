extends "res://print.gd"

var game
var scene
var paused = false
var reading = false
var face = font(FACE, 850)
var script_face = font(TITLE, 740)
var flashes = []
var flakes = []


func setup(play, world):
	game = play
	scene = world
	game.flash.connect(func(p, text): flashes.append({"p": p, "text": text, "life": 1.4}))
	for i in 170:
		flakes.append(Vector3(rng.randf() * 1200, rng.randf() * 720, rng.randf_range(0.4, 1.9)))


func update(d):
	for a in flashes.duplicate():
		a.life -= d
		if a.life <= 0:
			flashes.erase(a)
	queue_redraw()


func label(text, x, y, size = 20, c = CREAM, style = false):
	var f = script_face if style else face
	var p = Vector2(x - f.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x / 2, y)
	draw_string_outline(f, p + Vector2(0, 2), text, HORIZONTAL_ALIGNMENT_LEFT, -1, size, 5, INK)
	draw_string(f, p, text, HORIZONTAL_ALIGNMENT_LEFT, -1, size, c)


func ribbon(text, y, size = 20):
	var width = face.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
	var x = 576 - width / 2
	if not paused and y > 550 and game.mode in [game.LESSON, game.PLAY, game.FREE, game.RETURN, game.WELCOME]:
		y = 624
	poly(
		[
			x - 31,
			y - size - 7,
			x + width + 30,
			y - size - 9,
			x + width + 23,
			y - 7,
			x + width + 31,
			y + 10,
			x - 32,
			y + 11,
			x - 24,
			y - 8
		],
		Color("23213eec")
	)
	words(text, 576, y, size, CREAM, face)


func _draw():
	var t = scene.clock
	var g = game
	for f in flakes:
		var x = fposmod(f.x + t * f.z * 10 + sin(t + f.y) * 11 - scene.focus.x * f.z * 0.28, 1200) - 24
		var y = fposmod(f.y + t * f.z * 23, 720) - 36
		dot(x, y, f.z, Color(CREAM, 0.65))
	var lake = scene.lake
	if reading:
		letterbox()
		return
	if g.mode == g.PLAY:
		for i in 26:
			box(0, i * 4, 1152, 4, Color(INK, (1.0 - i / 26.0) * 0.56))
	if g.mode in [g.PLAY, g.LESSON, g.RETURN, g.FREE, g.BOW, g.WELCOME]:
		var pins = []
		for id in g.waiting:
			if not g.linked(id):
				pins.append(g.guests[id].p)
		for pair in g.pairs:
			pins.append((g.guests[pair[0]].p + g.guests[pair[1]].p) / 2)
		if g.mode == g.RETURN:
			pins.append(Vector2(1010, 89))
		var edges = {-1: [], 1: []}
		for target in pins:
			var point = lake.to_global(lake.at(target))
			if point.x < 0 or point.x > 1152:
				var dir = -1 if point.x < 0 else 1
				var p = Vector2(576 + dir * 548, point.y - 20)
				for other in edges[dir]:
					if absf(p.y - other) < 32:
						p.y = other + 33
				edges[dir].append(p.y)
				draw_set_transform(p, 0, Vector2(dir, 1))
				poly([-14, -14, 12, 0, -14, 14, -8, 0], INK)
				poly([-9, -10, 8, 0, -9, 10, -5, 0], GOLD)
				draw_set_transform(Vector2.ZERO)
		for a in flashes:
			var p = lake.to_global(lake.at(a.p))
			var x = clampf(p.x, 140, 1012)
			var y = p.y - 89 - (1.4 - a.life) * 24
			for actor in scene.actors:
				var foot = actor.global_position
				if actor.visible and absf(x - foot.x) < 145 and absf(foot.y - p.y) < 154:
					y = minf(y, foot.y - 94)
			label(a.text, x, maxf(113, y), 23, GOLD, true)
	if paused:
		box(0, 0, 1152, 648, Color("191838bf"))
		label("A moment off the ice", 576, 230, 47, CREAM, true)
		label("Arrows or WASD to skate    ·    Hold Space to curl    ·    Release to dash", 576, 289)
		label("Mouse    ·    Hold left to skate, right to curl", 576, 325)
		label("Reverse your turn on the next catch for double points and two extra seconds.", 576, 369, 18, GOLD)
		label(
			(
				"M   Sound "
				+ ("off" if g.muted else "on")
				+ "     ·     R   Retry song     ·     T   Title     ·     L   Letters"
			),
			576,
			425
		)
		if g.perks:
			label("Gifts    " + "   ·   ".join(g.perks), 576, 555, 18, GOLD)
		ribbon("Esc    Resume", 494)
		return
	match g.mode:
		g.OPEN:
			label("Skate Me to the Station", 576, 310, 65, CREAM, true)
			label("“My tram leaves at eight, Pip. One last dance?”", 576, 497, 24, CREAM, true)
			ribbon("Hold SPACE to circle Bram", 555)
			label("F   Free skate     ·     M   Sound     ·     L   Letters     ·     Esc   Controls", 576, 600, 16)
			if g.wins:
				ribbon("Enter   New dance      ·      E   Encore      ·      Best %d" % g.best, 48, 17)
		g.LESSON:
			ribbon("Loop around Bram    ·    Arrows to steer    ·    Hold Space to curl", 583)
		g.PLAY:
			label("Encore %d" % g.rush if g.rush else g.SONGS[g.song], 123, 45, 27, CREAM, true)
			label("%d / %d invited" % [g.train.size(), g.guests.size()], 124, 74, 18)
			label("%02d:%02d" % [ceili(g.left) / 60, ceili(g.left) % 60], 577, 51, 32, GOLD if g.left < 9 else CREAM)
			label(str(g.score), 1052, 48, 27, GOLD)
			if g.chain_time > 0:
				label("× %d   chain" % g.combo, 1052, 77, 17)
				line(998, 87, 998 + 108 * g.chain_time / (8.5 if "Ribbon" in g.perks else 5.5), 87, GOLD, 3)
			if g.note_time > 0:
				ribbon(g.note, 580, 17)
			elif g.song == 0 and g.train.size() == 1 and g.chain_time > 1:
				ribbon("Pass on the other side of the next friend to reverse for double points", 575, 17)
			elif g.age < 4 or (g.song == 0 and g.train.is_empty()):
				var instructions = [
					"Skate beside a friend    ·    Hold Space to circle    ·    Release to dash",
					"Circle both friends in each pair in one loop",
					"Invite everyone, then take Bram to the tram"
				]
				if g.rush:
					instructions = [
						"A winter later    ·    Gather the village to welcome Bram home",
						"Catch both friends in each loop",
						"Both pairs are waiting    ·    Bram’s almost here!"
					]
				ribbon(instructions[g.song], 575, 18)
		g.FREE:
			if g.note_time > 0:
				ribbon(g.note, 571, 17)
			elif g.age < 5 or not g.waiting:
				ribbon("Free skate    ·    Gather friends    ·    R to regroup    ·    T for title", 571, 17)
		g.BOW:
			pass
		g.RETURN:
			var stop = lake.to_global(lake.at(Vector2(1010, 89)))
			label("Station", clampf(stop.x, 68, 1084), stop.y - 50, 21, GOLD, true)
			ribbon(
				(
					g.note
					if g.note_time > 0
					else ("Meet Bram at the station!" if g.rush else "Skate to the gold circles by the station")
				),
				578,
				18
			)
		g.WELCOME:
			ribbon(g.note if g.note_time > 0 else "One last loop around Bram!", 578, 18)
		g.LEAVE:
			if g.age > 1:
				ribbon(
					(
						"“You’re early.”    “You kept my spot.”"
						if g.rush
						else "“Same time next winter?”    “I’ll be early.”"
					),
					525,
					23
				)
		_:
			interlude()


func interlude():
	var g = game
	if g.mode != g.REST:
		box(0, 0, 1152, 648, Color("19183a9f"))
	match g.mode:
		g.REST:
			var intro = g.train == [1]
			box(0, 493, 1152, 155, Color("23213ef5"))
			label("One last dance" if intro else g.SONGS[g.song], 576, 90, 52, CREAM, true)
			var line1 = "Bram    “You still stick your tongue out on the turns.”"
			var line2 = "Pip    “Let’s get the others. You can’t leave without a proper send-off.”"
			if not intro:
				line1 = [
					"Mim    “He taught me to skate with two soup spoons tied to my boots.”",
					"Patch    “I put his suitcase on the tram. He’d have left it.”"
				][g.song]
				line2 = ["Pip    “Those were my spoons.”", "Bram    “Might’ve been on purpose.”"][g.song]
				if g.rush:
					line1 = [
						"Mim    “First one to spot him rings the bell.”",
						"Otto    “He sent back all his books. Except one.”"
					][g.song]
					line2 = ["Pip    “You’re standing on the bell.”", "Pip    “How to Find Your Way Home?”"][g.song]
				elif g.failures:
					line1 = "Otto    “We heard you practising from the library.”"
					line2 = "Pip    “Sorry.”      Otto    “No, we opened the windows.”"
			label(line1, 576, 529, 22)
			label(line2, 576, 562, 21)
			if not intro:
				var letters = "1 letter" if g.collected.size() == 1 else "%d letters" % g.collected.size()
				var reversals = "1 reversal" if g.bows == 1 else "%d reversals" % g.bows
				label("%d points    ·    %s    ·    %s" % [g.score, letters, reversals], 576, 128, 19, GOLD)
			label("Enter    Invite the village" if intro else "Enter    Choose a gift", 576, 616, 20, GOLD)
		g.CHOOSE:
			label("Bram’s coming home" if g.first_gift else "A gift for the next dance", 576, 203, 42, CREAM, true)
			if g.first_gift:
				label("Pick a head start for the faster encore.", 576, 244, 20, GOLD)
			for i in 3:
				var key = g.offers[i]
				var y = 310 + i * 65
				if g.choice == i:
					poly([246, y - 38, 912, y - 40, 898, y + 17, 251, y + 15], GOLD)
				var c = INK if i == g.choice else CREAM
				words(key, 415, y, 30, c, script_face)
				words(g.GIFTS[key], 536, y - 2, 20, c, face, HORIZONTAL_ALIGNMENT_LEFT)
			label("↑ ↓    Choose      ·      Enter    Take gift", 576, 548)
		g.LOST:
			label("The record skips", 576, 268, 51, CREAM, true)
			label(
				(
					"Mim    “False alarm. That was the milk truck.”"
					if g.rush
					else "Bram    “I’ve been lifting the needle. We can do that one again.”"
				),
				576,
				338,
				23
			)
			label(
				(
					"Try curling a skate’s length to the side of a friend."
					if g.pairs.is_empty()
					else "Start beside the middle of the pair and hold Space."
				),
				576,
				402,
				20,
				GOLD
			)
			ribbon("Enter    Retry with %d extra seconds" % (mini(g.failures, 3) * 3), 503)
		g.END:
			postcard()
			label("Room for two" if g.rush else "Until the next frost", 576, 316, 46, CREAM, true)
			label(
				(
					"This time we kept skating until the sun came up."
					if g.rush
					else "Bram sent a picture of two tracks on a new pond."
				),
				576,
				357,
				22
			)
			label(
				"%d points     ·     Best %d     ·     Letters %d / 6" % [g.score, g.best, g.found.size()],
				576,
				415,
				21,
				GOLD
			)
			label("New record!" if g.record else "Dance %d" % g.wins, 576, 453, 24, CREAM, true)
			ribbon("Enter    Faster encore     ·     R    Normal     ·     L    Letters", 531, 18)


func letterbox():
	box(0, 0, 1152, 648, Color("20203af7"))
	words("The letterbox", 576, 100, 46, CREAM, script_face)
	for i in game.MAIL.size():
		var y = 172 + i * 61
		var collected = i in game.found
		var text = (
			game.letter_text(i)
			if collected
			else "Look on the " + ("west" if i % 2 == 0 else "east") + " side during " + game.SONGS[i / 2]
		)
		words(text, 576, y, 21, CREAM if collected else BLUE, face)
		line(206, y + 19, 946, y + 19, Color(SNOW, 0.16))
	words("L    Close", 576, 581, 21, GOLD, face)


func postcard():
	draw_set_transform(Vector2(576, 145), -0.05)
	box(-170, -103, 340, 206, CREAM)
	box(-161, -94, 322, 187, "7d7396")
	dot(80, -53, 26, GOLD)
	poly([-161, 5, -125, -28, -96, -24, -35, -79, 31, -15, 63, -28, 161, 22, 161, 61, -161, 52], INK)
	poly([-96, -24, -35, -79, 31, -15, -18, -47, -31, -44, -42, -61], SNOW)
	box(-161, 12, 322, 81, BLUE)
	rng.seed = 8
	for x in [-143, -124, 122, 134]:
		fir(x, 36, rng.randf_range(45, 93), INK, SNOW)
	for i in 2:
		draw_arc(Vector2(-51 + i * 77, 47), 33, 0, TAU, 60, CREAM, 2, true)
		draw_arc(Vector2(-51 + i * 77, 47), 29, 0, TAU, 60, CREAM, 1, true)
	line(-23, 32, 0, 61, CREAM, 2)
	line(-23, 62, 0, 32, CREAM, 2)
	draw_set_transform(Vector2.ZERO)
