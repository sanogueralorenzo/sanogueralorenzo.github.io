extends "res://print.gd"

const DRIFT = Color("e8d7de")
const DUSK = Color("67668f")
const WOOD = Color("803f40")
const PINE = Color("4b3d53")
const BARK = Color("b96a4e")
const SCARLET = Color("d74336")


func _draw():
	rng.seed = 401
	bank()
	for x in [-193, -101, -31, 39, 1930, 1965, 2041, 2144]:
		fir(x, 36, rng.randi_range(67, 167), INK, DUSK)
	for patch in [
		[110, 8, 34],
		[134, 10, 18],
		[381, 18, 24],
		[400, 18, 17],
		[513, 5, 16],
		[735, 8, 22],
		[1257, 10, 23],
		[1491, 13, 32],
		[1507, 8, 20],
		[1630, 10, 18],
		[1843, 8, 31],
		[1874, 7, 36]
	]:
		reeds(patch[0], patch[1], patch[2])
	for start in [262, 695, 1331, 1770]:
		for i in 9:
			var x = start + i * 6 + sin(i * 0.6) * 8
			var y = 1 + i * 4 + (i % 2) * 5
			line(x, y, x + 4, y + 1, DUSK, 2.5)
			dot(x + 6, y + 1, 1.3, DUSK)
	draw_set_transform(Vector2(618, 16))
	bench()
	draw_set_transform(Vector2(1393, 11))
	sled()
	draw_set_transform(Vector2(1721, 10), -0.2)
	mittens()
	draw_set_transform(Vector2(223, 8))
	bird()
	draw_set_transform(Vector2.ZERO)


func bank():
	var x = -620
	while x < 2600:
		var length = rng.randi_range(60, 175)
		var y = rng.randf_range(-7, -2)
		var w = length * 0.5
		poly([x - 19, -1, x + w * 0.8, y, x + length + 21, -2, x + length + 25, 13, x + w, 23, x - 22, 18], BLUE)
		poly(
			[
				x - 21,
				-1,
				x + w * 0.4,
				y,
				x + w * 1.4,
				y + 1,
				x + length + 18,
				-2,
				x + length + 16,
				6,
				x + w,
				12,
				x - 24,
				9
			],
			DRIFT
		)
		poly(
			[x - 23, 1, x + 9, y, x + w * 0.7, y - 1, x + w * 1.8, y + 1, x + length + 18, 2, x + w, 2, x + w * 0.8, 5],
			SNOW
		)
		for i in 6:
			var u = x + rng.randf_range(0, length)
			var v = rng.randf_range(12, 43)
			line(u, v, u + rng.randf_range(3, 21), v, DRIFT if v < 17 else BLUE, rng.randf_range(1, 3))
		x += length


func reeds(x, y, h):
	line(x - 12, y, x + 21, y, DUSK, 2)
	for i in 10:
		var dx = rng.randf_range(-15, 16)
		var top = y - h * rng.randf_range(0.35, 1)
		var end = x + dx * 1.6
		poly([x + dx * 0.4 - 2, y, end, top, x + dx * 0.4 + 1, y], PINE if i % 3 else DUSK)
		if i % 4 == 0:
			line(end, top, end - dx * 0.35, top + 5, WOOD, 3)
			dot(end - 0.5, top - 1, 1.5, SNOW)
	poly([x - 16, y + 1, x - 4, y - 3, x + 2, y - 2, x + 16, y + 2], DRIFT)


func bench():
	poly([-60, -2, 24, -4, 86, 3, 24, 6, -49, 3], DUSK)
	for x in [-41, 34]:
		line(x, -23, x - 4, 1, INK, 4)
		line(x, -14, x + 6, 0, INK, 4)
		line(x - 5, -1, x + 8, -1, INK, 2)
		line(x - 7, 0, x - 3, 0, DRIFT, 2)
	box(-49, -28, 98, 9, WOOD)
	box(-49, -28, 98, 5, BARK)
	poly([-51, -27, -48, -30, -25, -31, -11, -29, 22, -30, 26, -28, 48, -30, 51, -27, 5, -26, -4, -27, -18, -26], SNOW)
	for x in [-41, 34]:
		dot(x, -24, 1, INK)
	box(-52, -15, 104, 5, PINE)
	box(-52, -15, 104, 3, BARK)
	poly([-51, -15, -48, -18, 48, -18, 52, -15], WOOD)
	line(-50, -15, -31, -15, SNOW, 2)
	line(14, -15, 28, -15, SNOW, 2)
	for x in [-28, -13]:
		poly([x, -30, x + 8, -30, x + 8, -22, x + 14, -19, x + 15, -15, x, -15], INK)
		box(x, -31, 9, 3, CREAM)
		line(x + 1, -25, x + 7, -25, GOLD)
		line(x + 2, -22, x + 8, -22, GOLD)
		line(x, -16, x + 14, -16, WOOD, 2)
	box(29, -36, 10, 21, INK)
	box(30, -32, 8, 15, SCARLET)
	box(30, -26, 8, 3, CREAM)
	box(30, -35, 8, 2, BLUE)
	line(31, -30, 31, -27, SNOW)
	dot(21, -19, 3, PINE)
	dot(21, -19, 1.5, DRIFT)
	box(14, -22, 7, 7, PINE)
	box(14, -21, 6, 5, GOLD)
	line(14, -22, 21, -22, CREAM, 1.5)
	draw_polyline(path([17, -24, 20, -28, 16, -31, 16, -34, 21, -38, 21, -42, 18, -44]), Color(CREAM, 0.7), 1.7, true)
	draw_polyline(path([13, -28, 11, -32, 15, -37, 13, -41]), Color(CREAM, 0.5), 1.2, true)


func sled():
	poly([-44, 1, 12, -4, 68, 1, 23, 4, -37, 3], DUSK)
	draw_polyline(path([-36, -12, -49, 2, -69, 5, -86, 3, -89, 5, -77, 7, -62, 4]), PINE, 1.6, true)
	for y in [-5, 0]:
		draw_polyline(path([-44, y - 11, -44, y - 6, -39, y, 36, y]), INK, 3, true)
		line(-38, y, 31, y, BLUE)
		for x in [-27, 19]:
			line(x, y, x + 4, y - 12, WOOD, 4)
	box(-38, -16, 75, 5, WOOD)
	box(-38, -16, 75, 3, SCARLET)
	poly([-38, -16, -29, -21, 37, -21, 37, -16], BARK)
	line(-30, -19, 37, -19, WOOD)
	for x in [-24, 24]:
		dot(x, -14, 1, INK)
	poly([9, -16, 12, -24, 26, -27, 31, -22, 35, -17], PINE)
	line(10, -19, 31, -22, SCARLET, 4)
	dot(26, -27, 3, SNOW)
	poly([-21, -17, -16, -23, -7, -23, 6, -17, 3, -2, -6, -3, -7, -15], GOLD)
	for y in [-12, -7]:
		line(-6, y - 1, 4, y, WOOD, 2)
	for x in [-5, -2, 1]:
		line(x, -3, x - 1, 1, GOLD, 1.5)


func mittens():
	draw_polyline(path([-11, 0, -15, -8, -10, -12, -3, -6, 3, -1, 13, -2, 19, 2, 11, 6]), PINE, 1.5, true)
	for x in [-11, 11]:
		dot(x, 4, 6, WOOD)
		dot(x, 3, 5, SCARLET)
		dot(x + sign(x) * 5, 0, 3, SCARLET)
		box(x - 5, -4, 10, 3, CREAM)
		dot(x, 2, 1, GOLD)


func bird():
	line(-23, 2, 22, 2, DUSK, 2)
	line(-1, -5, 0, 1, INK)
	line(4, -5, 6, 1, INK)
	poly([-5, -11, -18, -13, -5, -5], INK)
	dot(0, -9, 8, PINE)
	dot(3, -8, 6, SCARLET)
	dot(6, -14, 5, INK)
	dot(8, -15, 1, SNOW)
	poly([10, -15, 15, -13, 10, -12], GOLD)
	poly([-13, -9, -4, -13, 1, -12, 0, -8], DUSK)
	line(-7, -10, -3, -11, BLUE, 2)
