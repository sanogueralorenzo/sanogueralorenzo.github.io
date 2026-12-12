extends "res://print.gd"


func _draw():
	rng.seed = 3288
	draw_set_transform(Vector2(0, 233), 0, Vector2(1, 0.57))
	for i in 190:
		var point = Vector2(rng.randf_range(0, 2000), rng.randf_range(0, 720))
		var r = rng.randf_range(39, 235)
		var a = rng.randf_range(-PI, PI)
		var b = a + rng.randf_range(0.26, 2.8)
		var tone = Color(CREAM if i % 4 else INK, rng.randf_range(0.05, 0.18))
		draw_arc(point, r, a, b, 50, tone, 1.1, true)
		if i % 3:
			draw_arc(point, r + 5, a, b, 50, tone, 1, true)
	for i in 490:
		var x = rng.randf_range(0, 2000)
		var y = rng.randf_range(0, 720)
		line(x, y, x + rng.randf_range(1, 23), y, Color(CREAM, 0.19), 1.5)
	for side in [0, 1]:
		var bank = PackedVector2Array()
		for i in 65:
			var theta = PI * i / 64.
			bank.append(
				Vector2(360 - 355 * sin(theta) if side == 0 else 1640 + 355 * sin(theta), 360 - 360 * cos(theta))
			)
		var edge = -600 if side == 0 else 2600
		bank.append(Vector2(edge, 720))
		bank.append(Vector2(edge, 0))
		draw_colored_polygon(bank, "878bb4")
		draw_polyline(bank, INK, 12, true)
		draw_polyline(bank, SNOW, 5, true)
	box(-600, 720, 3200, 500, "8e8eb5")
