extends RefCounted

const Actor := preload("res://cast/actor.gd")
const LIFE := {"mite": 1, "ram": 5, "moth": 3, "owl": 202}
const SIZE := {"mite": .49, "ram": .76, "moth": .62, "owl": 1.42}
var enemies := []
var pellets := []
var boss
var wave := 0
var spawn_in := 1.6
var fx
var owl_angle := 0.0
var calls := 0
var replies := 0
var last_reply := 0
var response := 0.0
var perch := Vector2.ZERO
var still := 0.0
var omen := 3.2
var circles := []
var furious := false
var flight := 0.0
var away := Vector2.ZERO


func _init(effects):
	fx = effects


func spawn(kind: String, p: Vector2, extra := 0):
	var obj := Actor.new(kind)
	fx.add_child(obj)
	var hp: int = LIFE[kind] + extra
	var e := {
		"kind": kind,
		"p": p.limit_length(16.55),
		"body": obj,
		"shadow": fx.shadow(SIZE[kind]),
		"hp": hp,
		"max_hp": hp,
		"r": SIZE[kind],
		"flash": 0.0,
		"delay": randf_range(.9, 2.4),
		"wind": 0.0,
		"dash": 0.0,
		"aim": Vector2.ZERO,
		"kick": Vector2.ZERO,
		"slow": 0.0,
		"dir": Vector2.DOWN,
		"age": 0.0,
		"speed": randf_range(.89, 1.16)
	}
	enemies.append(e)
	if kind == "owl":
		boss = e
	return e


func arrive(player: Vector2, radius: float) -> Vector2:
	var start := randf() * TAU
	for i in 14:
		var p := player + Vector2.from_angle(start + 2.4 * i) * radius
		if p.length() <= 16.4:
			return p
	return Vector2.ZERO


func populate(g, dt: float):
	spawn_in -= dt
	if spawn_in > 0 or enemies.size() >= 52:
		return
	var stage: int = g.rung
	var hard: int = int(g.hard)
	wave += 1
	var center := arrive(g.hero.pos, 12)
	var count := (3 + stage + hard) if stage < 3 else 3
	for i in count:
		var key := "mite"
		if i == 0 and (wave % 3 == 0 or stage >= 1):
			key = "ram" if wave % 2 == 1 or stage == 0 else "moth"
		if i == 1 and stage == 2 and wave % 3 == 0:
			key = "moth"
		spawn(key, center + Vector2.from_angle(i * 2.4) * sqrt(i) * 1.24, hard if key != "mite" else 0)
	spawn_in = (2.65 if stage == 3 else maxf(.94, 2.0 - stage * .29 - g.time * .006)) - hard * .25


func answer(g, b) -> bool:
	if last_reply >= b.call_id or g.mode != "play":
		return false
	replies += 1
	last_reply = b.call_id
	response = .83
	fx.burst(b.p, fx.ICE, 16)
	g.audio.cue("bell", replies)
	if replies == 3:
		g.answered = true
		g.finish(true)
	return true


func fire(p: Vector2, v: Vector2, call_id := 0):
	var ball = fx.grain(p, Color("ff69cf") if call_id else Color("fa153f"))
	ball.scale = Vector3(.23, .23, .37)
	ball.rotation.y = atan2(v.x, v.y)
	var rim = fx.band(p, .38, Color("ff9d89"), .22)
	if call_id:
		rim.material_override = fx.material(Color("ffb1ea"))
		ball.scale *= 1.28
	pellets.append({"call_id": call_id, "p": p, "v": v, "obj": ball, "rim": rim, "life": 4.5})


func remove_ball(b):
	b.obj.queue_free()
	b.rim.queue_free()
	pellets.erase(b)


func mark(g, p: Vector2):
	circles.append([p, 1.08, fx.band(p, 2.65, fx.FIRE, .058), fx.band(p, .01, Color("c9154b88"), 1)])
	g.audio.cue("warn")


func break_away(g, e):
	furious = true
	flight = 1.12
	e.dash = 0
	e.wind = 0
	e.delay = .48
	away = arrive(g.hero.pos, 9)
	mark(g, g.hero.pos)
	g.audio.cue("boss")
	fx.burst(e.p, fx.FIRE, 28, 1.5)


func haunt(g, dt: float):
	if g.hero.pos.distance_to(perch) > 2.5:
		perch = g.hero.pos
		still = 0
	still += dt
	if boss:
		omen -= dt
	if still > 2.0 or omen <= 0:
		mark(g, g.hero.pos)
		still = 0
		omen = 1.92 if furious else 3.2
	for circle in circles.duplicate():
		circle[1] -= dt
		circle[3].scale = Vector3.ONE * maxf(.01, 2.65 * (1 - circle[1] / 1.08))
		if circle[1] <= 0:
			if g.hero.pos.distance_to(circle[0]) < 2.65:
				g.hurt()
			fx.burst(circle[0], fx.FIRE, 28, 1.2)
			fx.ring(circle[0], 2.75, fx.FIRE)
			for i in [2, 3]:
				circle[i].queue_free()
			circles.erase(circle)


func tick(g, dt: float):
	response = maxf(0, response - dt)
	haunt(g, dt)
	populate(g, dt)
	for e in enemies:
		move(g, e, dt)
	for b in pellets.duplicate():
		b.life -= dt
		b.p += b.v * dt
		b.obj.position = fx.xyz(b.p, .55)
		b.rim.position = fx.xyz(b.p, .14)
		if (
			b.p.distance_squared_to(g.hero.pos) < .6
			and g.hero.height < 1.2
			and not (b.call_id > 0 and g.hero.power == 2)
		):
			g.hurt()
			remove_ball(b)
		elif b.p.length() > 17.5 or b.life < 0:
			remove_ball(b)


func move(g, e, dt: float):
	var goal: Vector2 = g.hero.pos - e.p
	var d := goal.length()
	var dir := goal.normalized()
	e.age += dt
	e.flash = maxf(0, e.flash - dt * 7.0)
	e.slow = maxf(0, e.slow - dt)
	var step := dt * (.42 if e.slow > 0 else 1.0)
	var walk: Vector2 = dir * (2.3 + .38 * g.rung + minf(1.6, g.time * .016) + int(g.hard) * .55) * e.speed
	var wind := 0.0
	var owl: bool = e.kind == "owl"
	if owl and flight > 0:
		flight = maxf(0, flight - dt)
		var h := 3.2 * sin(PI * flight / 1.12)
		e.p = e.p.lerp(away, clampf(dt / maxf(.01, flight), 0, 1))
		e.shadow.position = fx.xyz(e.p, .027)
		e.body.position = fx.xyz(e.p, h)
		e.body.pose(g.time, dir, h, 0, e.flash, 1)
		return
	var charging: bool = e.kind == "ram" or owl
	if e.kind != "mite":
		e.delay -= step
		if e.dash > 0:
			e.dash -= step
			walk = e.aim * (17.0 if owl else 19.0)
			dir = e.aim
		elif e.wind > 0:
			e.wind -= step
			wind = clampf(1.0 - e.wind / .83, 0, 1)
			walk = Vector2.ZERO
			dir = e.aim
			if e.wind <= 0:
				e.delay = (1.05 if e.hp < e.max_hp * .5 else 1.65) if owl else 2.3
				if charging:
					e.dash = .62 if owl else .46
					if owl:
						calls += 1
						var count := 15 if furious else 11
						for i in count:
							fire(e.p, Vector2.from_angle(i * TAU / count + owl_angle) * 5.9, calls)
						owl_angle += .72
						fx.ring(e.p, 4, fx.FIRE)
				else:
					for i in [-1, 0, 1]:
						fire(e.p, dir.rotated(i * .24) * 7.0)
					g.audio.cue("shot")
		else:
			if e.kind == "moth":
				walk = dir * clampf(d - 6, -2, 2) + dir.orthogonal() * 1.2
			elif owl:
				walk = dir * clampf((d - 2.65) * 2, -3.2, 4.2)
			if e.delay <= 0 and d < 11.5:
				e.wind = .83
				e.aim = dir
				g.audio.cue("warn")
	if e.dash <= 0 and not owl:
		for other in enemies:
			if e == other:
				continue
			var separation: Vector2 = e.p - other.p
			var space: float = (e.r + other.r) * .95
			if separation.length_squared() < space * space:
				walk += separation.normalized() * (space - separation.length()) * 8
	e.p = (e.p + walk * step + e.kick * dt).limit_length(16.8)
	e.kick = e.kick.move_toward(Vector2.ZERO, dt * 44)
	e.dir = dir
	e.shadow.position = fx.xyz(e.p, .027)
	e.body.position = fx.xyz(e.p, 0)
	e.body.scale = Vector3.ONE * clampf(e.age * 4, .01, 1)
	e.body.pose(g.time, dir, 0, 0, e.flash, wind)
	if (
		g.hero.power != 2
		and e.p.distance_to(g.hero.pos) < e.r + .48
		and g.hero.height < (1.75 if owl or e.dash > 0 else .85)
		and e.age > .32
	):
		g.hurt()
