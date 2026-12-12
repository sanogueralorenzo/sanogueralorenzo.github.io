extends Node2D

const Skater = preload("res://skater.gd")
var lake = preload("res://lake.gd").new()
var ice = preload("res://blades.gd").new()
var cast = Node2D.new()
var actors = []
var costumes = []
var mirrors = []
var game
var focus = Vector2(1000, 360)
var clock = 0.0


func setup(play):
	game = play
	add_child(lake)
	lake.setup()
	var frost = preload("res://frost.gd").new()
	frost.add_child(preload("res://banks.gd").new())
	lake.layer(frost)
	lake.add_child(ice)
	ice.setup(lake, game, actors)
	lake.add_child(cast)
	cast.y_sort_enabled = true
	var sheet = SubViewport.new()
	sheet.size = Vector2i(1344, 448)
	sheet.transparent_bg = true
	sheet.disable_3d = true
	add_child(sheet)
	for i in 6:
		var costume = Skater.new()
		var corner = Vector2(i % 3 * 448, i / 3 * 224)
		costume.position = corner + Vector2(224, 200)
		costume.scale = Vector2(2, 2)
		sheet.add_child(costume)
		costumes.append(costume)
		var actor = Sprite2D.new()
		actor.texture = sheet.get_texture()
		actor.region_enabled = true
		actor.region_rect = Rect2(corner, Vector2(448, 224))
		actor.offset.y = -88
		cast.add_child(actor)
		actors.append(actor)
		var reflection = actor.duplicate()
		lake.add_child(reflection)
		reflection.z_index = -1
		reflection.modulate = Color(0.62, 0.75, 0.88, 0.28)
		mirrors.append(reflection)
	var shore = preload("res://shore.gd").new()
	shore.position = lake.at(Vector2(0, 720))
	lake.layer(shore)
	game.change.connect(lighting)


func lighting():
	if game.mode in [game.PLAY, game.OPEN, game.FREE]:
		lake.dusk(0.92 - game.song * 0.46 if game.rush else game.song * 0.46)


func animate(d):
	clock += d
	var s = game.skate
	var leave = game.mode in [game.LEAVE, game.END]
	var elapsed = game.age if game.mode == game.LEAVE else (7 if leave else 0)
	lake.tram.ride(clock, game.mode == game.RETURN if game.rush else leave)
	if game.rush:
		lake.tram.visible = game.mode in [game.RETURN, game.WELCOME, game.LEAVE, game.END]
		lake.tram.position.x = 1055 - ((1 - smoothstep(0, 2.5, game.age)) * 1200 if game.mode == game.RETURN else 0)
	else:
		lake.tram.visible = true
		lake.tram.position.x = 1055 + maxf(0, elapsed - 1.8) ** 2 * 49
	for id in actors.size():
		var visible_now = id == 0 or (id in game.guests and (id != 1 or not leave or game.rush))
		costumes[id].visible = visible_now
		actors[id].visible = visible_now
		mirrors[id].visible = visible_now
		if not visible_now:
			continue
		var p = s.pos if id == 0 else game.guests[id].p
		var v = s.velocity if id == 0 else game.guests[id].v
		var joy = clampf(s.boost * 2, 0, 1) if id == 0 else game.guests[id].joy
		var lean = s.turning if id == 0 else 0.0
		if game.mode not in [game.LESSON, game.PLAY, game.RETURN, game.FREE, game.BOW, game.WELCOME]:
			v = Vector2.ZERO
			lean = 0
			joy = max(0, 1 - game.age * 1.35) if game.mode == game.REST else 0
			if leave:
				var stop = Vector2(950, 95) if id == 0 else Vector2(930 + id * 63, 150 + sin(id) * 50)
				if game.rush:
					stop = Vector2(920 + id * 68, 220 - 85 * sin(id * PI / 5))
				p = p.lerp(stop, smoothstep(0, 1.4, elapsed))
				joy = (sin(clock * 6 + id) * 0.45 + 0.5)
		if game.mode == game.WELCOME and id == 1:
			p = Vector2(1030, -63).lerp(p, smoothstep(0, 0.65, game.age))
		if game.mode == game.REST:
			var slot = game.train.size() * 0.5 - (game.train.find(id) + 1)
			var resting = Vector2(game.bow_center.x + slot * 89, 334 + 11 * slot * slot)
			p = p.lerp(resting, smoothstep(0, 0.5, game.age))
		var size = (1.14 if id == 0 else 1.0) * (0.96 + p.y * 0.00016)
		var actor = actors[id]
		var reflection = mirrors[id]
		actor.position = lake.at(p)
		actor.scale = Vector2.ONE * size * 0.5
		reflection.position = actor.position + Vector2(0, 2)
		reflection.scale = Vector2(size, -size * 0.65) * 0.5
		costumes[id].pose(id, v, clock + id * 0.71, lean, joy)
	var target = s.pos + s.velocity * 0.16
	if s.curl:
		target = s.center
	if game.mode in [game.BOW, game.REST]:
		target = game.bow_center
		if game.mode == game.REST:
			target.y += 160
	if leave:
		target = Vector2(1060, 230)
	if game.mode in [game.OPEN, game.CHOOSE, game.LOST]:
		target = Vector2(1000, 360)
	target.x = clampf(target.x, 240, 1760)
	focus = focus.lerp(target, 1 - exp(-d * 5.6))
	var zoom = 1.18 if leave else 0.965
	lake.scale = lake.scale.lerp(Vector2.ONE * zoom, 1 - exp(-d * 3))
	lake.position = Vector2(576, 0) - Vector2(focus.x * lake.scale.x, clampf((focus.y - 345) * 0.083, -23, 30))
	ice.update(d, clock)
