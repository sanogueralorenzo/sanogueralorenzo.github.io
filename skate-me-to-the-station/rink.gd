extends Node2D

var game = preload("res://waltz.gd").new()
var scene = preload("res://scene.gd").new()
var sound = preload("res://sound.gd").new()
var hud = preload("res://captions.gd").new()


func _ready():
	get_tree().auto_accept_quit = false
	get_window().close_requested.connect(close, CONNECT_ONE_SHOT)
	add_child(sound)
	add_child(scene)
	scene.setup(game)
	add_child(hud)
	hud.setup(game, scene)
	game.cue.connect(sound.cue)
	var paper = ColorRect.new()
	paper.size = Vector2(1152, 648)
	paper.material = ShaderMaterial.new()
	paper.material.shader = preload("res://paper.gdshader")
	add_child(paper)


func _input(event):
	if not event is InputEventKey or not event.pressed or event.echo:
		return
	if event.keycode == KEY_L or (event.keycode == KEY_ESCAPE and hud.reading):
		hud.reading = not hud.reading
		hud.queue_redraw()
		return
	if hud.reading:
		return
	match event.keycode:
		KEY_M:
			game.muted = not game.muted
			game.store()
		KEY_ESCAPE:
			hud.paused = not hud.paused
			hud.queue_redraw()
		KEY_T:
			if not hud.paused and game.mode not in [game.FREE, game.END]:
				return
			hud.paused = false
			game.stage(game.OPEN)
		KEY_E:
			if game.mode == game.OPEN and game.wins and not hud.paused:
				game.restart(1)
		KEY_F:
			if game.mode in [game.OPEN, game.END] and not hud.paused:
				game.stage(game.FREE)
		KEY_R:
			hud.paused = false
			if game.mode == game.END:
				game.restart(0)
			elif game.mode in [game.PLAY, game.RETURN, game.WELCOME, game.LOST, game.FREE, game.LESSON]:
				game.stage(game.mode if game.mode in [game.FREE, game.LESSON] else game.PLAY)
		KEY_ENTER, KEY_KP_ENTER:
			if not hud.paused:
				if game.mode == game.OPEN and game.wins:
					game.restart(0)
				else:
					game.advance()
		KEY_UP, KEY_DOWN, KEY_W, KEY_S:
			if game.mode == game.CHOOSE and not hud.paused:
				game.choice = posmod(game.choice + (-1 if event.keycode in [KEY_UP, KEY_W] else 1), 3)
				sound.cue("talk")


func axis(a, b):
	return float(Input.is_key_pressed(a) or Input.is_key_pressed(b))


func _physics_process(d):
	if hud.paused or hud.reading:
		return
	var aim = Vector2(axis(KEY_D, KEY_RIGHT) - axis(KEY_A, KEY_LEFT), axis(KEY_S, KEY_DOWN) - axis(KEY_W, KEY_UP))
	if Input.is_mouse_button_pressed(MOUSE_BUTTON_LEFT):
		var delta_pos = (
			(scene.lake.get_local_mouse_position() - scene.lake.at(game.skate.pos)) / Vector2(1, scene.lake.tilt)
		)
		aim = delta_pos.normalized() if delta_pos.length() > 33 else Vector2.ZERO
	game.tick(d, aim, Input.is_key_pressed(KEY_SPACE) or Input.is_mouse_button_pressed(MOUSE_BUTTON_RIGHT))


func _process(d):
	if not hud.paused and not hud.reading:
		scene.animate(d)
		hud.update(d)
	var skating = (
		not (hud.paused or hud.reading)
		and game.mode in [game.PLAY, game.LESSON, game.RETURN, game.FREE, game.BOW, game.WELCOME]
	)
	var intensity = 0.35 + 0.12 * game.train.size() if skating else 0.0
	sound.mix(
		intensity, minf(1, game.skate.velocity.length() / 435) if skating else 0, absf(game.skate.turning), game.muted
	)


func close():
	process_mode = Node.PROCESS_MODE_DISABLED
	sound.queue_free()
	await get_tree().create_timer(0.2).timeout
	get_tree().quit()
