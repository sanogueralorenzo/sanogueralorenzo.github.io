extends Node3D

signal light_changed(stage: int)

const BONUS := 6
const Bound := preload("res://play/bound.gd")
const Night := preload("res://play/night.gd")
const Song := preload("res://play/song.gd")
const Impact := preload("res://play/impact.gd")
const Bloom := preload("res://play/bloom.gd")
const Effects := preload("res://play/effects.gd")
const START := Vector2(0, -10)
var song := Song.new()
var camera := Camera3D.new()
var audio := preload("res://sound/audio.gd").new()
var hud := preload("res://ui/overlay.gd").new()
var hero: Bound
var fx: Effects
var night: Night
var impact: Impact
var pip
var shadow
var marker
var flowers := []
var targets := []
var mode := "home"
var time := 0.0
var companion
var answered := false
var elapsed := 0.0
var rung := 0
var kills := 0
var charge := 0
var hp := 6
var max_hp := 6
var hard := false
var grace := 0.0
var wound := 0.0
var extra := false
var shake := 0.0
var freeze := 0.0
var best := 0
var picks := 0
var selected := 0
var curtain := 0.0
var delay := 0.0
var pressed := false
var reply := ""
var unlock := ""
var focus := START
var joy := false


func _ready():
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	add_child(camera)
	add_child(audio)
	AudioServer.set_bus_mute(0, song.muted)
	var layer := CanvasLayer.new()
	add_child(layer)
	layer.add_child(hud)
	hud.game = self
	hud.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	setup(false)


func setup(play: bool):
	if fx:
		fx.queue_free()
	fx = Effects.new()
	add_child(fx)
	fx.lights()
	light_changed.emit(0)
	answered = false
	night = Night.new(fx)
	hero = Bound.new()
	hero.pos = START
	focus = START
	pip = Night.Actor.new("pip")
	fx.add_child(pip)
	shadow = fx.shadow(.7)
	marker = fx.band(START, 1, fx.MILK, .042, 12)
	song.notes.clear()
	companion = null
	if song.tune == 4:
		companion = Night.Actor.new("owl")
		companion.scale = Vector3.ONE * .29
		fx.add_child(companion)
	elif song.tune > 0:
		song.notes.append(song.GIFTS[song.tune])
	impact = Impact.new(self)
	hard = song.tune == 3
	max_hp = 6 if song.tune == 0 else 5
	hp = max_hp
	time = 0
	rung = 0
	kills = 0
	charge = 0
	best = 0
	shake = 0
	freeze = 0
	grace = 0
	wound = 0
	pressed = false
	unlock = ""
	flowers.clear()
	targets.clear()
	for i in 3:
		var a := -PI / 2 + TAU * i / 3 + (randf_range(-.36, .36) if play else 0.)
		var p := Vector2.from_angle(a) * (randf_range(9, 13) if play else 8.)
		var f := Bloom.new(p)
		flowers.append(f)
		fx.add_child(f)
		targets.append(fx.band(p, 2.12, fx.MILK, .036, 8))
	mode = "play" if play else "home"
	if play:
		for p in [Vector2(-3, -6), Vector2(-4, -5), Vector2(3, -7), Vector2(4, -6), Vector2(1, -3)]:
			night.spawn("mite", p)
		audio.cue("jump")
		audio.set_stage(1)
	else:
		audio.set_stage(0)
	pose(1)


func need() -> int:
	return 8 + 14 * rung


func hurt():
	if grace > 0 or mode != "play":
		return
	hp -= 1
	hero.chain = 0
	wound = .32
	grace = 1.24
	shake = .36
	freeze = .075
	audio.cue("hurt")
	fx.burst(hero.pos, fx.FIRE, 18)
	if hp <= 0:
		finish(false)


func ring(f):
	extra = charge >= need() + BONUS
	picks = 2 if extra else 1
	f.wake()
	rung += 1
	charge = 0
	song.voices += 1
	for i in song.COST.size():
		if song.voices == song.COST[i]:
			unlock = song.TUNES[i]
	song.save()
	fx.burst(f.pos, fx.SUN, 32, 1.4)
	audio.cue("bell")
	hp = mini(hp + 1, max_hp)
	draft()


func draft():
	song.offer()
	mode = "draft"
	delay = .28
	selected = 0
	pressed = false


func choose(idx: int):
	var key = song.options[idx]
	song.notes.append(key)
	if key == "heart":
		max_hp += 2
		hp = max_hp
	audio.cue("select")
	picks -= 1
	if picks > 0:
		draft()
		return
	mode = "play"
	light_changed.emit(rung)
	grace = 1.45
	if rung == 3:
		night.spawn("owl", night.arrive(hero.pos, 7.5), 105 if hard else 0)
		audio.cue("boss")
	audio.set_stage(3 if rung == 3 else 2)


func finish(won: bool):
	if mode != "play":
		return
	mode = "win" if won else "loss"
	curtain = 1.1 if won else .52
	marker.hide()
	if won:
		for enemy in night.enemies:
			if answered and enemy == night.boss:
				continue
			enemy.body.hide()
			enemy.shadow.hide()
			fx.burst(enemy.p, fx.SUN, 5)
		for b in night.pellets.duplicate():
			night.remove_ball(b)
		for circle in night.circles:
			circle[2].hide()
			circle[3].hide()
		fx.ring(hero.pos, 18, fx.SUN, 1.05)
		fx.ring(hero.pos, 13, fx.MILK, 1.07)
		fx.burst(hero.pos, fx.SUN, 36, 1.8)
	else:
		pip.hide()
		shadow.hide()
		fx.burst(hero.pos, fx.MILK, 30, 1.5, hero.height + .4)
	if answered:
		reply = "“All this time I thought I was the last one singing.”   — The Quiet"
		if not song.friend:
			song.friend = true
			unlock = "Duet"
	else:
		reply = song.letter(won, rung, kills)
	if won:
		light_changed.emit(0)
	song.attempts += 1
	song.wins += int(won)
	song.record = maxi(song.record, best)
	song.save()
	delay = curtain + .23
	audio.set_stage(0)
	audio.cue("win" if won else "lose")


func pause():
	mode = "pause" if mode == "play" else "play"
	pressed = false


func _notification(what):
	if what == NOTIFICATION_APPLICATION_FOCUS_OUT and mode == "play":
		pause()


func _input(event):
	if event is InputEventMouseMotion:
		if mode == "draft":
			var slot := hud.hover(event.position)
			if slot >= 0:
				selected = slot
		return
	if not event.is_pressed() or event.is_echo():
		return
	var key = 0
	if event is InputEventKey:
		key = event.keycode
		joy = false
	elif event is InputEventJoypadButton:
		joy = true
		key = (
			{
				JOY_BUTTON_A: KEY_SPACE,
				JOY_BUTTON_B: KEY_ESCAPE,
				JOY_BUTTON_START: KEY_ESCAPE,
				JOY_BUTTON_DPAD_LEFT: KEY_LEFT,
				JOY_BUTTON_DPAD_RIGHT: KEY_RIGHT
			}
			. get(event.button_index, 0)
		)
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if mode == "draft":
			var index := hud.hover(event.position)
			if index >= 0 and delay <= 0:
				choose(index)
			return
		if mode in ["home", "loss", "win"]:
			var point := Vector2(hud.size.x * .26, hud.size.y * .5) if mode == "home" else hud.size * .5
			var off: Vector2 = event.position - point
			if absf(off.x) > 175:
				return
			if absf(off.y - (47 if mode == "home" else 80)) <= 28 and song.voices > 0:
				song.cycle(1 if off.x >= 0 else -1)
				audio.cue("select")
				return
			if absf(off.y - (211 if mode == "home" else 246)) > 34:
				return
		key = KEY_SPACE
	else:
		return
	var accept: bool = key in [KEY_ENTER, KEY_SPACE]
	var by := int(key in [KEY_D, KEY_RIGHT]) - int(key in [KEY_A, KEY_LEFT])
	if key == KEY_M:
		song.muted = not song.muted
		AudioServer.set_bus_mute(0, song.muted)
		song.save()
	if key == KEY_ESCAPE and mode in ["play", "pause"]:
		pause()
	elif mode == "play":
		pressed = pressed or accept
	elif delay <= 0:
		match mode:
			"draft":
				selected = posmod(selected + by, 3)
				if accept:
					choose(selected)
				elif key >= KEY_1 and key <= KEY_3:
					choose(key - KEY_1)
			"home", "win", "loss":
				if by:
					song.cycle(by)
					audio.cue("select")
				if accept or key == KEY_R:
					setup(true)
			"pause":
				if accept:
					pause()
				elif key == KEY_R:
					setup(false)


func direction() -> Vector2:
	var x := (
		int(Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT))
		- int(Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT))
	)
	var y := (
		int(Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN))
		- int(Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP))
	)
	var pad := Vector2(Input.get_joy_axis(0, JOY_AXIS_LEFT_X), Input.get_joy_axis(0, JOY_AXIS_LEFT_Y))
	return pad.limit_length() if pad.length() > .2 else Vector2(x, y).normalized()


func ending(dt: float):
	curtain = maxf(0, curtain - dt)
	fx.tick(dt, hero.pos, 0)
	if mode == "win":
		var f := 1.0 - curtain / 1.1
		pip.position.y = lerpf(hero.height, 0, smoothstep(0, .48, f))
		pip.pose(time + 1.1 - curtain, Vector2.DOWN, pip.position.y, 0, 0, 0)
		camera.size = lerpf(17.2, 10, smoothstep(0, 1, f))
		focus = focus.lerp(hero.pos, dt * 7)
		camera.position = fx.xyz(focus, 0) + Vector3(0, 23, 17)
		if answered:
			var owl = night.boss
			var dst := hero.pos + Vector2(1.7, .13)
			var p: Vector2 = owl.p.lerp(dst, smoothstep(0, .9, f))
			owl.body.position = fx.xyz(p, 1.25 * sin(PI * f))
			owl.body.scale = Vector3.ONE * lerpf(1, .37, f)
			owl.shadow.position = fx.xyz(p, .027)
			owl.shadow.scale = Vector3.ONE * lerpf(1.42, .54, f)
			owl.body.pose(time + 1.1 - curtain, Vector2(-.67, 1), 0, 0, 0, 0)


func _process(delta: float):
	elapsed += delta
	delay = maxf(delay - delta, 0)
	hud.queue_redraw()
	var dt := minf(delta, .04)
	if curtain > 0:
		ending(dt)
		return
	if mode == "home":
		fx.tick(dt, hero.pos, 0)
		pose(dt)
		return
	if mode != "play":
		return
	if freeze > 0:
		freeze -= dt
		return
	time += dt
	grace = maxf(0, grace - dt)
	wound = maxf(0, wound - dt)
	shake = maxf(0, shake - dt * 1.2)
	var power := hero.tick(dt, direction(), pressed)
	pressed = false
	if power >= 0:
		impact.land(power)
	if mode == "play":
		impact.tick(dt)
	if mode == "play":
		night.tick(self, dt)
	if curtain <= 0:
		fx.tick(dt, hero.pos, rung)
		pose(dt)


func pose(dt: float):
	var home := mode == "home"
	var t := elapsed if home else time
	for i in flowers.size():
		var ready_now: bool = charge >= need() and not flowers[i].awake
		flowers[i].sway(t, ready_now)
		targets[i].visible = ready_now
		if ready_now:
			targets[i].rotation.y = -t
	pip.position = fx.xyz(hero.pos, hero.height)
	pip.pose(t, hero.facing, hero.height, hero.speed_y, wound * 3, 0)
	shadow.position = fx.xyz(hero.pos, .027)
	marker.visible = not home
	marker.position = fx.xyz(hero.target(), .105)
	if companion:
		companion.position = fx.xyz(impact.orbit(t), 1.35 + .2 * sin(t * 7))
		companion.pose(t, Vector2.from_angle(t * 3 + PI * .5), 0, 0, 0, 0)
	marker.rotation.y = t * 1.25
	marker.scale = Vector3.ONE * (impact.radius(2) if hero.crest() else 1.08)
	marker.material_override = fx.material(fx.SUN if hero.crest() else fx.MILK)
	var look := hero.pos + hero.velocity * .12
	if night.boss:
		look += (night.boss.p - hero.pos).limit_length(7) * .28
	if home:
		look = START + Vector2(-3.2, -1.35)
	focus = focus.lerp(look, 1 - exp(-dt * 6))
	camera.size = 10.0 if home else lerpf(camera.size, 17.2 if night.boss else 15.5, minf(1, dt * 4))
	var offset := Vector2(cos(t * 145), sin(t * 99)) * shake
	camera.position = fx.xyz(focus + offset, 0) + Vector3(0, 23, 17)
	camera.look_at(fx.xyz(focus + offset, 0))
