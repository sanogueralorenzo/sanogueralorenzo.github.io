extends "res://print.gd"

var night = 0.0


func _draw():
	rng.seed = 6044
	var dusk = Color("515389").lerp(Color("191d49"), night)
	var horizon = Color("ffac86").lerp(Color("b35b80"), night)
	for i in range(181):
		box(-680, i * 2 - 200, 3400, 2, dusk.lerp(horizon, pow(i / 180.0, 2.85)))
	for i in 210:
		dot(
			rng.randf_range(-600, 2640),
			rng.randf_range(-60, 100),
			rng.randf_range(0.4, 1.3),
			Color(CREAM, rng.randf_range(0.3, 1))
		)
	glow(1220, 46, 130, SNOW, 0.25)
	dot(1220, 46, 39, CREAM)
	for i in 47:
		var x = rng.randf_range(-600, 2600)
		var y = rng.randf_range(42, 114)
		var w = rng.randf_range(60, 300)
		poly([x, y, x + w * 0.4, y - rng.randf_range(1, 7), x + w, y - 3, x + w * 0.6, y + 2], Color(SNOW, 0.22))
	for data in [
		[-400, 28, 430],
		[120, 59, 265],
		[540, 7, 350],
		[688, 46, 300],
		[992, 87, 230],
		[1480, 22, 430],
		[1635, 8, 350],
		[1890, 68, 360],
		[2310, 30, 455]
	]:
		peak(data[0], data[1], data[2])
	for x in range(-635, 2600, 9):
		var height = 55 + 17 * sin(x * 0.016) + 13 * cos(x * 0.009)
		fir(x, 172, height + rng.randf_range(-6, 21), "514971", "756486")
	box(-640, 155, 3300, 75, "4a4160")
	for x in range(-590, 2635, 50):
		house(x, 157, rng.randi_range(27, 55), rng.randf_range(38, 70), true)
	for x in [-250, 174, 302, 408, 695, 927, 1038, 1355, 1626, 1801, 2029, 2240]:
		house(x, 180, rng.randi_range(48, 94), rng.randi_range(93, 143), false)
	for x in [-110, 11, 73, 105, 506, 550, 602, 742, 762, 1265, 1302, 1451, 1520, 1542, 1738, 1900, 2110, 2190]:
		fir(x, 187, rng.randi_range(78, 175), "27304c", "696790")
	station(873, 182)
	box(-620, 181, 3300, 42, "8984aa")
	box(-620, 184, 3300, 5, "363046")
	box(-620, 191, 3300, 7, SNOW)
	for x in range(-560, 2620, 340):
		line(x, 186, x, 64, "39314a", 4)
		line(x, 78, x + 170, 85, "413553", 1.6)
		line(x + 170, 85, x + 340, 78, "413553", 1.6)
		line(x, 98, x + 25, 79, INK, 2)
		box(x - 4, 66, 8, 5, SNOW)
	for x in range(-610, 2620, 68):
		box(x, 190, 5, 26, "443550")
		box(x - 2, 188, 10, 4, SNOW)
		line(x, 197, x + 68, 197, "382f48", 3)
		line(x, 207, x + 68, 207, "382f48", 2)
	for x in range(-632, 2600, 290):
		light(x, 214, 61)
		for i in 20:
			var u = i / 20.0
			var y = 143 + sin(u * PI) * 27
			line(x + u * 290, y, x + (u + 0.05) * 290, 143 + sin((u + 0.05) * PI) * 27, INK, 1.6)
			if i % 2:
				dot(x + u * 290, y + 3, 2.6, GOLD)
				glow(x + u * 290, y + 3, 13, GOLD, 0.55)
	for x in range(-600, 2600, 60):
		poly([x - 8, 220, x + 16, 207 + rng.randf_range(-4, 6), x + 62, 214, x + 90, 229, x, 233], BLUE)
		box(x, 221, 65, 15, "46476a")
		poly([x, 219, x + 25, 219, x + 56, 215, x + 65, 221, x + 54, 225, x - 5, 225], SNOW)
	if night:
		box(-620, -200, 3300, 443, Color(0.14, 0.15, 0.38, night * 0.22))


func peak(x, y, w):
	var h = 178 - y
	var points = [x - w, 182]
	for p in [
		[-0.78, 0.63],
		[-0.71, 0.65],
		[-0.44, 0.24],
		[-0.39, 0.31],
		[-0.26, 0.32],
		[-0.08, 0.05],
		[0, 0],
		[0.26, 0.37],
		[0.32, 0.34],
		[0.56, 0.69],
		[0.64, 0.61],
		[1, 1]
	]:
		points.append_array([x + p[0] * w, y + h * p[1]])
	poly(points, "76638a")
	poly(
		[
			x,
			y,
			x + 0.26 * w,
			y + h * 0.37,
			x + 0.32 * w,
			y + h * 0.34,
			x + 0.56 * w,
			y + h * 0.69,
			x + 0.51 * w,
			y + h * 0.67,
			x + 0.32 * w,
			y + h * 0.43,
			x + 0.28 * w,
			y + h * 0.55,
			x + 0.16 * w,
			y + h * 0.32,
			x + 0.12 * w,
			y + h * 0.34
		],
		"ec9d95"
	)
	poly(
		[
			x,
			y,
			x - w * 0.08,
			y + h * 0.05,
			x - w * 0.26,
			y + h * 0.32,
			x - w * 0.39,
			y + h * 0.31,
			x - w * 0.44,
			y + h * 0.24,
			x - w * 0.57,
			y + h * 0.44,
			x - w * 0.43,
			y + h * 0.32,
			x - w * 0.21,
			y + h * 0.62,
			x - w * 0.14,
			y + h * 0.26,
			x - w * 0.05,
			y + h * 0.17,
			x - w * 0.09,
			y + h * 0.44
		],
		"aa84a0"
	)


func house(x, y, h, w, far):
	var wall = (
		["534366", "584969", "454264", "6f536e"][rng.randi() % 4]
		if far
		else ["a45757", "604764", "455472", "c06c53", "70506b"][rng.randi() % 5]
	)
	var top = y - h
	var side = x + w * 0.2
	box(x - w * 0.5, top, w, h, wall)
	box(side, top, w * 0.31, h, "353450")
	box(x - w * 0.34, top - 27, 9, 27, "473850")
	box(x - w * 0.36, top - 30, 12, 5, BLUE)
	poly([x - w * 0.59, top + 6, x - w * 0.41, top - w * 0.22, x + w * 0.3, top - w * 0.22, side + 3, top + 5], BLUE)
	poly([side - 6, top + 5, x + w * 0.3, top - w * 0.22, x + w * 0.56, top + 4], INK)
	line(x - w * 0.41, top - w * 0.22, x + w * 0.3, top - w * 0.22, SNOW, 4)
	box(x - w * 0.56, top + 3, w * 0.8, 5, "49374e")
	for j in range(0, int(h) - 15, 14 if far else 26):
		for i in range(0, int(w * 0.61), 11 if far else 19):
			var a = x - w * 0.43 + i
			var b = top + 12 + j
			var lit = rng.randf() > 0.32
			if far:
				box(a, b, 4, 6, "e29876" if lit else INK)
			else:
				box(a - 2, b - 2, 14, 19, "473650")
				box(a, b, 10, 14, GOLD if lit else "695572")
				line(a + 5, b, a + 5, b + 14, "513a54")
				box(a - 3, b + 14, 16, 3, BLUE)


func station(x, y):
	box(x - 103, y - 62, 248, 64, "773e4b")
	for i in range(10):
		box(x - 96 + i * 24, y - 42, 17, 42, INK)
		box(x - 94 + i * 24, y - 40, 13, 32, GOLD)
		box(x - 94 + i * 24, y - 32, 13, 2, INK)
		box(x - 88 + i * 24, y - 40, 2, 33, INK)
	poly([x - 121, y - 51, x - 99, y - 84, x + 142, y - 84, x + 165, y - 51], INK)
	poly([x - 120, y - 57, x - 101, y - 85, x + 141, y - 85, x + 160, y - 57], "76719b")
	line(x - 99, y - 84, x + 141, y - 84, SNOW, 5)
	box(x - 120, y - 58, 282, 5, BLUE)
	box(x - 20, y - 112, 49, 112, "af5c50")
	box(x + 19, y - 113, 12, 113, "603850")
	poly([x - 31, y - 111, x + 4, y - 161, x + 41, y - 111], INK)
	poly([x - 28, y - 115, x + 4, y - 161, x + 15, y - 115], "707499")
	line(x + 4, y - 159, x + 4, y - 175, INK, 2)
	dot(x + 4, y - 171, 3, GOLD)
	box(x - 29, y - 115, 68, 5, SNOW)
	dot(x + 3, y - 88, 19, INK)
	dot(x + 3, y - 88, 15, CREAM)
	line(x + 3, y - 88, x + 3, y - 100, INK, 2)
	line(x + 3, y - 88, x - 5, y - 85, INK, 2)
	box(x - 42, y - 64, 99, 22, INK)
	words("BELLENEIGE", x + 7, y - 49, 12, CREAM, font(FACE, 900))
