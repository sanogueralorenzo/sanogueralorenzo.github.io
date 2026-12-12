extends "res://print.gd"

var lake
var game
var cast
var time := 0.0
var rings := []
var sparks := []
var marks := PackedVector2Array()
var previous := Vector2.ZERO


func setup(world, play, actors):
	cast = actors
	lake = world
	game = play
	game.closed.connect(etch)
	game.change.connect(reset)


func reset():
	if game.mode in [game.PLAY, game.OPEN, game.FREE]:
		marks.clear()
		rings.clear()
		sparks.clear()
		previous = Vector2.ZERO


func etch(ring, success, life):
	rings.append({"points": ring, "life": life, "success": success})
	if success:
		for i in range(0, ring.size(), 3):
			var v = Vector2.from_angle(rng.randf_range(0, TAU)) * rng.randf_range(15, 78)
			sparks.append({"p": lake.at(ring[i]), "v": v - Vector2(0, 50), "life": 0.8, "gold": true})


func update(d, t):
	time = t
	for a in rings.duplicate():
		a.life -= d
		if a.life <= 0:
			rings.erase(a)
	for a in sparks.duplicate():
		a.life -= d
		a.p += a.v * d
		a.v.y += 92 * d
		if a.life <= 0:
			sparks.erase(a)
	var s = game.skate
	if previous.distance_to(s.pos) > 6:
		if previous != Vector2.ZERO and previous.distance_to(s.pos) < 35:
			marks.append(previous)
			marks.append(s.pos)
			if marks.size() > 1960:
				marks = marks.slice(2)
		previous = s.pos
		var v = -s.velocity.rotated(rng.randf_range(-1.1, 1.1)) * rng.randf_range(0.06, 0.4)
		sparks.append({"p": lake.at(s.pos), "v": v, "life": 0.35, "gold": false})
	queue_redraw()


func star(p, r, c):
	if r < 0.8:
		return
	var pts = PackedVector2Array()
	for i in 8:
		pts.append(p + Vector2.from_angle(PI * i / 4) * r * (0.3 if i % 2 else 1.0))
	draw_colored_polygon(pts, c)


func _draw():
	var s = game.skate
	draw_set_transform(Vector2(0, 233), 0, Vector2(1, lake.tilt))
	if marks.size():
		draw_multiline(marks, Color(CREAM, 0.28), 1.6, true)
	for a in rings:
		var fade = minf(1, a.life * 1.8)
		var tone = GOLD if a.success else CREAM
		if not Geometry2D.triangulate_polygon(a.points).is_empty():
			draw_colored_polygon(a.points, Color(tone, fade * 0.22))
		draw_polyline(a.points, Color(tone, fade * 0.8), 4, true)
	for pair in game.pairs:
		var p = game.guests[pair[0]].p
		var q = game.guests[pair[1]].p
		var mid = (p + q) * 0.5
		draw_circle(mid, 98, Color("ffcb6825"))
		draw_arc(mid, 98, 0, TAU, 72, Color("81415e"), 6, true)
		draw_arc(mid, 98, 0, TAU, 72, GOLD, 3.8, true)
		draw_dashed_line(p, q, CREAM, 3, 8, true, true)
	if not s.curl and game.mode in [game.PLAY, game.FREE, game.LESSON, game.WELCOME] and game.waiting:
		var plan = s.plan(game.targets, "Sweep" in game.perks)
		var origin = plan[0]
		var edge = s.pos - origin
		for i in 10:
			draw_circle(origin + edge.rotated(plan[1] * (0.24 + i * 0.18)), 3, Color(CREAM, 0.75))
	if s.curl and s.arc < TAU:
		draw_arc(
			s.center,
			s.radius,
			(s.pos - s.center).angle(),
			(s.pos - s.center).angle() + s.curl * (TAU - s.arc),
			88,
			Color(CREAM, 0.48),
			2.5,
			true
		)
	if game.mode == game.RETURN and not game.rush:
		for i in 3:
			draw_arc(Vector2(1010, 89), 64 + fmod(time * 42 + i * 16, 48), 0, TAU, 80, GOLD, 3, true)
	if s.trail.size() > 1 and game.mode not in [game.LEAVE, game.END]:
		draw_polyline(s.trail, Color("24406377"), 9, true)
		draw_polyline(s.trail, Color("f5704d"), 6, true)
		draw_polyline(s.trail, CREAM, 3.5, true)
		for i in range(0, s.trail.size(), 9):
			draw_circle(s.trail[i], 4.5, CREAM)
	for id in game.waiting:
		var g = game.guests[id]
		var r = 16 if game.linked(id) else 32 + sin(time * 4 + id) * 3
		draw_circle(g.p, r, Color("ffee982b"))
		draw_arc(g.p, r, 0, TAU, 44, Color("5e4152"), 5, true)
		draw_arc(g.p, r, 0, TAU, 44, GOLD, 3.5, true)
	for actor in cast:
		if actor.visible:
			draw_circle((actor.position - Vector2(0, 233)) / Vector2(1, lake.tilt), 22, Color("23213e60"))
	draw_set_transform(Vector2.ZERO)
	for a in sparks:
		if a.gold:
			star(a.p, 8 * a.life, GOLD)
		else:
			draw_circle(a.p, 6 * a.life, CREAM)
	if game.mode in [game.END, game.LEAVE, game.REST, game.BOW]:
		return
	for letter in game.letters:
		var p = lake.at(letter.p)
		glow(p.x, p.y, 35, GOLD, 0.72)
		star(p + Vector2(13, -17), 5 + sin(time * 4), CREAM)
		draw_set_transform(p + Vector2(0, sin(time * 3) * 4), -0.18)
		box(-16, -10, 32, 21, INK)
		box(-14, -8, 28, 17, CREAM)
		line(-14, -8, 0, 2, "c48866", 1.5)
		line(0, 2, 14, -8, "c48866", 1.5)
		dot(0, 2, 3, "de4841")
