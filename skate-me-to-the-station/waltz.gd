extends RefCounted

signal cue(event: String, chain: int)
signal flash(p: Vector2, text: String)
signal closed(ring: PackedVector2Array, success: bool, life: float)
signal change

enum { OPEN, LESSON, PLAY, REST, CHOOSE, LOST, RETURN, LEAVE, END, FREE, BOW, WELCOME }
const Skating = preload("res://skating.gd")
const NAMES = ["Pip", "Bram", "Sylvie", "Patch", "Mim", "Otto"]
const SONGS = ["Roll call", "Two by two", "The last reel"]
const GIFTS = {
	"Sweep": "Wider, slower circles",
	"Echo": "Loops linger for 3 seconds",
	"Fermata": "Slow the clock while carving",
	"Ribbon": "Longer trails and +3s to chain",
	"Chorus": "Pull in friends near the edge",
	"Postage": "Letters add 8s instead of 2s"
}
const MAIL = [
	"Put my good skates in your case. You’ll grow into them.   ·   Patch",
	"Your library books are due in May. So are you.   ·   Otto",
	"I’ve left the small key under the blue pot.   ·   Mim",
	"Keep the red scarf. I’ve got the whole winter to knit.   ·   Pip",
	"First snow here. You’d say it barely counts.   ·   Bram",
	"There’s a pond by the bakery. I measured. Plenty of room for two.   ·   Bram"
]
var skate
var mode := OPEN
var age := 0.0
var elapsed := 0.0
var song := 0
var first_gift := false
var left := 0.0
var score := 0
var bank := 0
var best := 0
var rush := 0
var wins := 0
var failures := 0
var choice := 0
var offers := []
var perks := []
var found := []
var collected := []
var letters := []
var guests := {}
var waiting := []
var train := []
var pairs := []
var echoes := []
var last_turn := 0
var bow_center := Vector2.ZERO
var targets := []
var bows := 0
var combo := 0
var chain_time := 0.0
var missed := 0
var note := ""
var note_time := 0.0
var muted := false
var record := false
var rng = RandomNumberGenerator.new()
var save = ConfigFile.new()


func _init():
	save.load("user://station.cfg")
	best = save.get_value("waltz", "best", 0)
	wins = save.get_value("waltz", "wins", 0)
	found = save.get_value("waltz", "letters", [])
	muted = save.get_value("waltz", "muted", false)
	stage(OPEN)


func store():
	save.set_value("waltz", "best", best)
	save.set_value("waltz", "wins", wins)
	save.set_value("waltz", "letters", found)
	save.set_value("waltz", "muted", muted)
	save.save("user://station.cfg")


func enter(next: int):
	mode = next
	age = 0.0
	change.emit()


func stage(next: int):
	if next in [OPEN, FREE]:
		failures = 0
		left = 0
		rush = 0
		song = 0
		bank = 0
		perks.clear()
	skate = Skating.new()
	skate.loop.connect(close)
	guests.clear()
	train.clear()
	pairs.clear()
	letters.clear()
	collected.clear()
	echoes.clear()
	missed = 0
	chain_time = 0
	elapsed = 0
	combo = 0
	bows = 0
	last_turn = 0
	targets.clear()
	note_time = 0
	score = bank
	waiting = [1]
	if next in [OPEN, LESSON]:
		guest(1, Vector2(997, 400))
	else:
		skate.pos = Vector2(990, 342)
		skate.facing = Vector2.RIGHT
		waiting = [2, 3, 4, 5]
		var pads = (
			[
				[Vector2(690, 245), Vector2(1160, 456), Vector2(1640, 263), Vector2(325, 470)],
				[Vector2(656, 314), Vector2(792, 339), Vector2(1410, 394), Vector2(1522, 330)],
				[Vector2(437, 305), Vector2(594, 365), Vector2(1145, 234), Vector2(1650, 440)]
			][song]
			. duplicate()
		)
		if rush:
			if song == 2:
				pads = [Vector2(290, 244), Vector2(470, 350), Vector2(1420, 401), Vector2(1550, 311)]
			var offset = rng.randf_range(-90, 90)
			for i in 4:
				pads[i].y += offset if i < 2 else -offset
				pads[i].x += rng.randf_range(-72, 72)
			if rng.randf() > 0.5:
				for i in 4:
					pads[i].x = 2000 - pads[i].x
			waiting.shuffle()
		for i in 4:
			guest(waiting[i], pads[i])
		if song >= 1:
			pairs.append(waiting.slice(0, 2))
		if song == 1 or (rush and song == 2):
			pairs.append(waiting.slice(2, 4))
		if (song == 2 and not rush) or next == FREE:
			waiting.append(1)
			guest(1, Vector2(918, 498))
		left = [38, 34, 33][song]
		if rush:
			left -= min(12, 6 + 2 * rush)
		left += mini(failures, 3) * 3
		for i in 2:
			var p = [
				Vector2(221, 325),
				Vector2(1780, 418),
				Vector2(352, 491),
				Vector2(1588, 195),
				Vector2(747, 175),
				Vector2(1770, 338)
			][song * 2 + i]
			letters.append({"p": p, "id": song * 2 + i})
	if next == FREE:
		left = 0
	enter(next)


func guest(id: int, p: Vector2):
	guests[id] = {"p": p, "home": p, "v": Vector2.ZERO, "joy": 0.0}


func restart(hard: int):
	rush = hard
	song = 0
	failures = 0
	bank = 0
	perks.clear()
	record = false
	if rush:
		gifts(true)
	else:
		stage(PLAY)
	cue.emit("start", 0)


func gifts(first: bool):
	first_gift = first
	offers = GIFTS.keys().filter(func(k): return k not in perks)
	offers.shuffle()
	offers.resize(3)
	choice = 0
	enter(CHOOSE)


func advance():
	if age < 0.28:
		return
	match mode:
		REST:
			if train == [1]:
				restart(0)
			else:
				gifts(false)
		CHOOSE:
			perks.append(offers[choice])
			cue.emit("pick", 0)
			if not first_gift:
				song += 1
				bank = score
			failures = 0
			stage(PLAY)
		LOST:
			stage(PLAY)
			cue.emit("start", 0)
		END:
			restart(rush + 1)


func tick(d: float, aim: Vector2, carving: bool):
	age += d
	note_time -= d
	if mode == OPEN and (aim.length() > 0.1 or carving):
		enter(LESSON)
	if mode == BOW:
		var shift = Vector2.from_angle(age * 2.4) * 104
		var old = skate.pos
		skate.pos = skate.pos.lerp(bow_center + shift, 1 - exp(-d * 6))
		skate.velocity = (skate.pos - old) / d
		skate.turning = 1
		for i in train.size():
			var guest_data = guests[train[i]]
			old = guest_data.p
			guest_data.p = old.lerp(bow_center + shift.rotated(-TAU * (i + 1) / (train.size() + 1)), 1 - exp(-d * 6))
			guest_data.v = (guest_data.p - old) / d
			guest_data.joy = maxf(0, guest_data.joy - d)
		if age >= 2.15:
			enter(REST)
		return
	if mode == LEAVE:
		if age >= 6:
			enter(END)
		return
	if mode not in [LESSON, PLAY, RETURN, FREE, WELCOME]:
		return
	elapsed += d
	chain_time -= d
	if mode == PLAY:
		var previous = left
		left -= d * (0.52 if carving and "Fermata" in perks else 1.0)
		if previous > 8 and left <= 8:
			cue.emit("bell", 0)
		if left <= 0:
			left = 0
			failures += 1
			cue.emit("miss", 0)
			enter(LOST)
			return
	move_guests(d)
	targets.clear()
	for pair in pairs:
		targets.append((guests[pair[0]].p + guests[pair[1]].p) * 0.5)
	for id in waiting:
		if not linked(id):
			targets.append(guests[id].p)
	skate.length = (1950 if "Ribbon" in perks else 1050) + train.size() * 95
	skate.move(d, aim, carving, targets, perks)
	if mode == BOW:
		return
	for letter in letters.duplicate():
		if skate.pos.distance_to(letter.p) < 44:
			collect(letter)
	for echo in echoes.duplicate():
		echo.life -= d
		if echo.life <= 0:
			echoes.erase(echo)
		elif mode == PLAY:
			invite(echo.ring)
	if mode == RETURN and rush and age > 2.5:
		guest(1, Vector2(1010, 190))
		waiting.append(1)
		skate.trail.clear()
		skate.distance = 0
		enter(WELCOME)
	elif mode == RETURN and not rush and age > 0.5 and skate.pos.distance_to(Vector2(1010, 89)) < 87:
		finish()


func time_bonus():
	return maxi(0, ceili(left) - mini(failures, 3) * 3) * 5


func finish():
	score += time_bonus()
	record = score > best
	best = maxi(score, best)
	wins += 1
	store()
	enter(LEAVE)
	cue.emit("train", 0)


func linked(id):
	for pair in pairs:
		if id in pair:
			return true
	return false


func move_guests(d):
	for id in guests:
		var g = guests[id]
		g.joy = maxf(0, g.joy - d)
		var dest = g.home
		if id in train:
			var n = train.find(id)
			if skate.steps.size() > 2:
				dest = skate.steps[mini(skate.steps.size() - 1, (n + 1) * 13)]
				dest += Vector2.from_angle(elapsed * 3 + n) * 10
		elif mode not in [LESSON, WELCOME]:
			var phase = elapsed * (0.63 + song * 0.23 + rush * 0.06) + id
			var amp = 0.48 + song * 0.34 if mode != FREE else 1.0
			if rush:
				amp += 0.42
			dest += Vector2(cos(phase) * 85, sin(phase * 1.6) * 68) * amp
			if linked(id):
				var pair = pairs[0] if id in pairs[0] else pairs[1]
				var mid = (guests[pair[0]].home + guests[pair[1]].home) / 2
				phase = elapsed * (0.94 + 0.21 * song + minf(0.38, rush * 0.11)) + pair[0]
				dest = mid + Vector2(sin(phase) * 89, cos(phase * 1.4) * 75)
				if skate.curl:
					var pull = 1.0 - smoothstep(86, 178, skate.center.distance_to(dest))
					dest = dest.lerp(skate.center, pull * 0.46)
				dest += Vector2.from_angle(phase * 1.5) * (67 if id == pair[0] else -67)
		var old = g.p
		g.p = old.lerp(skate.inside(dest), 1 - exp(-d * (10 if id in train else 4)))
		g.v = (g.p - old) / d


func contains(ring: PackedVector2Array, p: Vector2, grace: float):
	if Geometry2D.is_point_in_polygon(p, ring):
		return true
	for v in ring:
		if p.distance_squared_to(v) < grace * grace:
			return true
	return false


func collect(letter):
	letters.erase(letter)
	collected.append(letter.id)
	if letter.id not in found:
		found.append(letter.id)
		store()
	if mode == PLAY:
		var gain = 8 if "Postage" in perks else 2
		left += gain
		score += 120
		flash.emit(letter.p, "+%ds" % gain)
	elif mode in [RETURN, WELCOME]:
		score += 120
		flash.emit(letter.p, "+120")
	note = letter_text(letter.id)
	note_time = 4.2
	cue.emit("pick", 0)


func letter_text(id):
	if id >= 4 and wins == 0:
		return "A stamped envelope for Bram. You’ll hear back after the trip."
	return MAIL[id]


func close(ring: PackedVector2Array):
	cue.emit("loop", 0)
	var echo = "Echo" in perks and mode == PLAY
	if echo:
		echoes.append({"ring": ring, "life": 3.0})
	for letter in letters.duplicate():
		if contains(ring, letter.p, 25):
			collect(letter)
	var count = invite(ring)
	closed.emit(ring, count > 0, 3.0 if echo else 0.85)
	if count == 0:
		missed += 1
		if mode == PLAY and missed >= 2 and pairs.size() > 0:
			note = "Hold the turn until both friends skate inside."
			note_time = 2.8


func invite(ring):
	var caught = []
	for id in waiting:
		if contains(ring, guests[id].p, 58 if "Chorus" in perks else 24):
			caught.append(id)
	for pair in pairs.duplicate():
		if pair[0] in caught and pair[1] in caught:
			pairs.erase(pair)
		else:
			for id in pair:
				caught.erase(id)
	if caught.is_empty():
		return 0
	missed = 0
	combo = combo + 1 if chain_time > 0 else 1
	chain_time = 8.5 if "Ribbon" in perks else 5.5
	var turn = signi(int(skate.area(ring)))
	var switch = combo > 1 and turn != last_turn
	last_turn = turn
	for id in caught:
		waiting.erase(id)
		train.append(id)
		guests[id].joy = 1.0
	var points = 100 * caught.size() * caught.size() * combo
	if mode == PLAY:
		if switch:
			bows += 1
			points *= 2
			left += 2
		if rush:
			points += 75 * rush * caught.size()
		score += points
	var message = NAMES[caught[0]] + "!" if caught.size() == 1 else "Together!"
	if mode == PLAY:
		if switch:
			message = "Reversal!  +2s"
		message += "  +%d" % points
	flash.emit(guests[caught[0]].p, message)
	cue.emit("combo" if caught.size() > 1 else "invite", train.size())
	skate.boost = 0.42
	if mode == WELCOME:
		finish()
	elif waiting.is_empty() and mode in [LESSON, PLAY]:
		cue.emit("win", 0)
		if song == 2:
			enter(RETURN)
			if rush:
				cue.emit("train", 0)
		else:
			score += time_bonus()
			bow_center = Vector2(clampf(skate.pos.x, 265, 1735), clampf(skate.pos.y, 194, 495))
			skate.trail.clear()
			skate.curl = 0
			enter(BOW)
	return caught.size()
