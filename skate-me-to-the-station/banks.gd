extends "res://print.gd"

const RED = Color("bc443b")
const CLAY = Color("863f44")
const PLANK = Color("a6604c")
const FIR = Color("303052")
const SHADE = Color("636490")
const DRIFT = Color("d6cadd")


func _draw():
	rng.seed = 679
	for side in [1, -1]:
		draw_set_transform(Vector2(0 if side == 1 else 2000, 0), 0, Vector2(side, 1))
		snow()
	draw_set_transform(Vector2.ZERO)
	trees(
		[
			[-544, 304, 181],
			[-463, 275, 142],
			[-371, 319, 207],
			[-323, 286, 131],
			[-259, 279, 102],
			[-28, 275, 87],
			[44, 284, 146],
			[85, 269, 82]
		]
	)
	tracks(-513, 350, 18, 6, 18)
	tracks(-340, 639, 11, -9, 21)
	tracks(-123, 431, 5, 7, 28)
	fence([-582, 331, -477, 326, -385, 342, -333, 362])
	fence([-33, 300, -13, 329, -12, 372])
	light(-44, 357, 84)
	draw_set_transform(Vector2(-173, 402))
	cocoa()
	customer(48, 65, "a34138", 0)
	customer(-17, 76, "367788", 1)
	customer(-54, 92, "b66e36", 2)
	draw_set_transform(Vector2.ZERO)
	fence([-475, 559, -378, 542, -288, 567, -202, 589])
	trees([[-479, 601, 173], [-409, 606, 97], [-354, 630, 128]])
	fence([-32, 501, -24, 545, 26, 580, 84, 616])
	trees(
		[
			[1967, 267, 105],
			[2066, 301, 143],
			[2101, 291, 102],
			[2170, 311, 168],
			[2203, 298, 119],
			[2310, 263, 74],
			[2372, 358, 212],
			[2420, 306, 194],
			[2502, 312, 170]
		]
	)
	fence([1991, 339, 2060, 307, 2149, 323, 2250, 339, 2346, 314])
	tracks(2160, 392, -12, 6, 12)
	tracks(2477, 364, -14, 7, 30)
	draw_set_transform(Vector2(2142, 424))
	dock()
	draw_set_transform(Vector2.ZERO)
	light(2023, 492, 100)
	fence([1921, 621, 1968, 587, 2022, 546, 2060, 517])
	fence([2215, 544, 2326, 520, 2411, 538, 2490, 524, 2606, 539])
	trees([[2254, 582, 104], [2336, 614, 170], [2391, 627, 123], [2497, 599, 142], [2553, 619, 195]])


func snow():
	for i in 26:
		var x = rng.randf_range(-620, -95)
		var y = rng.randf_range(241, 628)
		var w = rng.randi_range(35, 169)
		poly(
			[x - w, y, x - w * 0.4, y - 7, x, y - 9, x + w * 0.5, y - 5, x + min(76, w), y + 1, x, y + 6],
			Color(BLUE, 0.3)
		)
	for i in 170:
		var x = rng.randf_range(-617, -19)
		var y = rng.randf_range(237, 645)
		line(x, y, x + rng.randf_range(2, 18), y - 1, Color(BLUE, 0.55), rng.randf_range(1, 3))
	for i in 53:
		var a = PI * (i + 0.5) / 53.0
		var p = Vector2(360 - 355 * sin(a), 438 - 205 * cos(a))
		var along = Vector2(-355 * cos(a), 205 * sin(a)).normalized()
		var d = Vector2(-along.y, along.x)
		var w = rng.randf_range(13, 20)
		var depth = rng.randf_range(10, 22)
		draw_colored_polygon(
			[
				p - along * w,
				p - along * 0.5 * w + d * depth,
				p + d * (depth + 3),
				p + along * w + d * depth * .4,
				p + along * w
			],
			BLUE
		)
		draw_colored_polygon(
			[
				p - along * w,
				p - along * 0.5 * w + d * depth * .6,
				p + d * depth * .8,
				p + along * w + d * 3,
				p + along * w
			],
			DRIFT
		)
		draw_line(p - along * w, p + along * w, SNOW, 4, true)


func tracks(x, y, dx, dy, n):
	for i in n:
		var u = x + i * dx + 9 * sin(i * 0.35) + (i % 2) * 6
		var v = y + i * dy + 4 * sin(i * 0.5) - (i % 2) * 3
		line(u, v, u + dx * .35, v + dy * .35, SHADE, 3.2)
		dot(u + dx * .56, v + dy * .56, 1.7, SHADE)
		line(u - 1, v + 2, u + dx * .24, v + dy * .2 + 2, BLUE, 1.4)


func trees(group):
	for f in group:
		var x = f[0]
		var y = f[1]
		poly([x - 22, y, x - 12, y - 4, x + 14, y - 4, x + 53, y + 6, x + 11, y + 4], SHADE)
		fir(x, y, f[2], FIR, "73729c")
		poly([x - 12, y, x - 3, y - 3, x + 6, y - 1, x + 12, y + 2, x + 1, y + 1], DRIFT)


func fence(a):
	for i in range(0, a.size(), 2):
		var x = a[i]
		var y = a[i + 1]
		if i > 0:
			var u = a[i - 2]
			var v = a[i - 1]
			for h in [13, 25]:
				var c = Vector2((x + u) / 2., (y + v) / 2. - h + 7)
				draw_polyline([Vector2(u, v - h), c, Vector2(x, y - h)], FIR, 2.4, true)
				line(u, v - h - 1, c.x, c.y - 1, BLUE, 1.6)
		var k = rng.randi_range(-3, 3)
		line(x, y, x + 29, y + 4, SHADE, 3)
		line(x, y, x + k, y - 31, "5d404e", 7)
		line(x - 2, y, x + k - 2, y - 31, PLANK, 2)
		box(x + k - 6, y - 34, 12, 5, DRIFT)
		box(x + k - 4, y - 36, 8, 3, SNOW)
		poly([x - 14, y, x - 3, y - 4, x + 10, y - 2, x + 17, y + 2, x, y + 2], BLUE)


func cocoa():
	poly([-120, 1, -70, -47, 112, -39, 155, -3, 41, 12], SHADE)
	poly([-82, -2, 72, -3, 123, 71, 39, 93, -118, 80], Color(GOLD, 0.11))
	line(-92, -7, -124, -79, INK, 5)
	line(-92, -7, -124, -79, PLANK, 3)
	poly([-119, -66, -134, -78, -133, -90, -127, -91, -118, -80], INK)
	line(-133, -86, -126, -87, RED, 3)
	poly([-110, -31, -89, -40, -74, -6, -97, 1], INK)
	poly([-108, -28, -89, -36, -77, -7, -95, -2], RED)
	poly([-101, -118, -73, -144, 110, -133, 110, -12, 84, 0, -101, 0], INK)
	poly([84, -116, 108, -124, 108, -13, 84, -3], "6a3d46")
	for i in 4:
		line(87 + i * 6, -112, 87 + i * 6, -3 - i * 3, INK, 1.5)
	box(-94, -119, 173, 114, CLAY)
	box(-86, -99, 157, 60, GOLD)
	box(-84, -92, 152, 45, "e39456")
	for x in [-77, -55, -33, 31, 55]:
		box(x, -90, 4, 43, PLANK)
	for y in [-79, -59]:
		box(-84, y, 53, 3, CLAY)
		for x in [-79, -67, -54, -42]:
			box(x, y - 9, 7, 9, FIR if x % 3 else CLAY)
			box(x + 1, y - 12, 5, 4, CREAM)
			line(x + 1, y - 5, x + 6, y - 5, GOLD)
	box(21, -93, 41, 39, FIR)
	for y in [-84, -75, -66]:
		line(25, y, 44, y, DRIFT, 2)
		box(50, y - 2, 6, 3, GOLD)
	for x in [-18, 7]:
		dot(x, -74, 6, INK)
		dot(x, -74, 4, FIR)
	dot(-5, -66, 16, FIR)
	dot(-5, -63, 12, "c58460")
	for x in [-12, 2]:
		dot(x, -67, 3, INK)
		dot(x + 1, -68, 1, CREAM)
	dot(-5, -60, 6, CREAM)
	dot(-5, -63, 3, INK)
	box(-18, -54, 27, 12, FIR)
	box(-102, -50, 190, 10, INK)
	box(-102, -50, 190, 4, PLANK)
	for x in range(-86, 76, 13):
		box(x, -39, 11, 32, RED)
		line(x + 1, -35, x + 1, -9, PLANK, 2)
	for x in [15, 30]:
		dot(x + 10, -55, 4, INK)
		dot(x + 10, -55, 2, GOLD)
		box(x, -59, 9, 9, CREAM)
		box(x, -59, 9, 2, INK)
		draw_polyline(path([x + 4, -62, x, -67, x + 3, -71, x + 2, -75]), Color(CREAM, 0.65), 1.5, true)
	for x in range(-106, 89, 15):
		var c = RED if (x + 106) % 2 == 0 else CREAM
		var u = x * 0.84
		poly([u, -145, u + 13, -145, x + 15, -105, x, -105], c)
		dot(x + 7.5, -104, 7.5, CLAY if c == RED else DRIFT)
	poly(
		[
			-108,
			-108,
			-99,
			-113,
			-73,
			-115,
			-57,
			-111,
			-16,
			-114,
			0,
			-111,
			31,
			-113,
			49,
			-117,
			86,
			-111,
			92,
			-106,
			47,
			-108,
			21,
			-106,
			-35,
			-107
		],
		SNOW
	)
	box(-94, -149, 178, 7, SNOW)
	box(-66, -169, 117, 33, FIR)
	box(-63, -166, 111, 27, CLAY)
	words("CACAO", -8, -145, 20, CREAM, font(TITLE, 850))
	poly([-72, -168, -52, -174, -25, -172, 11, -175, 49, -173, 56, -168, 5, -166, -31, -169], SNOW)
	for x in [-88, 70]:
		line(x, -100, x, -88, INK, 2)
		dot(x, -87, 6, CREAM)
		glow(x, -87, 45, GOLD, 0.7)
	poly([-126, -1, -88, -11, -38, -10, -29, -1, -74, 4], DRIFT)
	poly([-109, -5, -83, -12, -48, -11, -33, -6, -77, -6], SNOW)


func customer(x, y, c, k):
	line(x - 15, y, x + 28, y + 3, SHADE, 5)
	for dx in [-7, 6]:
		box(x + dx - 5, y - 12, 10, 12, INK)
	poly([x - 16, y - 8, x - 10, y - 32, x + 8, y - 33, x + 15, y - 9, x + 4, y - 5], INK)
	poly([x - 14, y - 9, x - 9, y - 31, x + 8, y - 30, x + 13, y - 10, x + 4, y - 7], c)
	box(x - 13, y - 27, 28, 6, GOLD)
	var fur = ["674053", "99543c", "d68e62"][k]
	if k == 0:
		for dx in [-12, 12]:
			dot(x + dx, y - 48, 8, INK)
			dot(x + dx, y - 48, 6, fur)
	else:
		poly([x - 14, y - 41, x - 16, y - 58, x - 3, y - 47, x + 4, y - 46, x + 13, y - 56, x + 15, y - 39], INK)
	dot(x, y - 39, 16, INK)
	dot(x, y - 39, 14, fur)
	if k == 0:
		dot(x + 5, y - 35, 10, "c88261")
		dot(x + 12, y - 34, 4, INK)
		dot(x + 7, y - 40, 2, INK)
		dot(x + 13, y - 20, 6, c)
		box(x + 9, y - 29, 10, 9, CREAM)
	else:
		poly([x - 15, y - 37, x - 7, y - 32, x + 7, y - 30, x + 16, y - 37, x + 11, y - 25, x - 10, y - 25], SNOW)
		dot(x - 10, y - 14, 6, CREAM)
		if k == 1:
			box(x - 17, y - 47, 34, 6, GOLD)
			dot(x, y - 54, 5, GOLD)


func dock():
	poly([-124, 9, -110, -34, 131, -34, 201, 2, 88, 21, -103, 20], SHADE)
	box(-125, -9, 260, 21, INK)
	for i in 16:
		var x = -125 + i * 16
		poly([x, -9, x + 22, -58, x + 37, -58, x + 15, -9], PLANK if i % 4 else CLAY)
		poly([x + 22, -58, x + 37, -58, x + 24, -29, x + 15, -31], BLUE)
		line(x + 1, -6, x + 15, -6, PLANK, 5)
		dot(x + 5, -6, 1, INK)
	for x in [-113, -44, 53, 124]:
		box(x - 6, -17, 12, 35, "67414b")
		box(x - 6, -17, 4, 32, PLANK)
		box(x - 8, -18, 16, 5, DRIFT)
		box(x - 5, -21, 11, 4, SNOW)
	poly([-108, -78, -54, -54, 9, -47, 77, -47, 125, -59, 104, -14, 44, -10, -52, -15, -85, -35], INK)
	poly([-103, -72, -54, -51, 8, -44, 72, -43, 121, -55, 103, -18, 44, -14, -52, -18, -82, -36], "2a6575")
	poly([-99, -68, -54, -48, 6, -42, 73, -41, 117, -51, 114, -44, 73, -35, 4, -36, -52, -41, -94, -58], SNOW)
	draw_polyline(path([-87, -45, -54, -30, -1, -24, 77, -25, 107, -34]), FIR, 3, true)
	poly(
		[
			-112,
			-76,
			-90,
			-79,
			-56,
			-75,
			-39,
			-77,
			-4,
			-70,
			28,
			-72,
			45,
			-68,
			97,
			-69,
			127,
			-59,
			77,
			-47,
			10,
			-46,
			-49,
			-52
		],
		BLUE
	)
	poly(
		[
			-110,
			-76,
			-94,
			-81,
			-32,
			-81,
			-15,
			-78,
			15,
			-81,
			70,
			-75,
			103,
			-76,
			127,
			-62,
			71,
			-61,
			32,
			-63,
			-2,
			-61,
			-52,
			-66
		],
		DRIFT
	)
	poly(
		[
			-112,
			-76,
			-95,
			-83,
			-45,
			-83,
			-20,
			-80,
			18,
			-84,
			79,
			-77,
			113,
			-77,
			126,
			-66,
			91,
			-72,
			59,
			-70,
			11,
			-75,
			-39,
			-71,
			-61,
			-76
		],
		SNOW
	)
	words("JUIN", 45, -23, 11, CREAM, font(FACE, 900))
	for x in [-82, -70]:
		line(x, -16, x + 91, -86, INK, 6)
		line(x, -16, x + 91, -86, PLANK, 4)
		poly([x + 71, -77, x + 90, -96, x + 99, -85, x + 77, -74], RED)
		line(x + 82, -87, x + 89, -79, CREAM, 4)
	for i in 6:
		draw_arc(Vector2(96 + i * 0.6, -32 + i * 3), 13, -0.85, 4.5, 26, GOLD, 2.3, true)
	draw_polyline(path([103, -13, 114, -10, 112, 2, 119, 10, 142, 10, 151, 13, 149, 16, 132, 16]), GOLD, 2, true)
	poly([-140, 15, -116, 6, -67, 13, -30, 11, -23, 16, -47, 20, -90, 17], DRIFT)
	draw_set_transform(Vector2(2154, 510), -0.1)
	box(-40, -35, 87, 34, CLAY)
	for x in range(-36, 46, 11):
		box(x, -33, 9, 31, PLANK)
	box(-44, -36, 95, 6, INK)
	box(-44, -8, 95, 5, INK)
	for x in [-26, -19]:
		line(x, -36, x - 16, -102, INK, 5)
		line(x - 16, -102, x - 12, -108, RED, 5)
		line(x - 8, -70, x - 12, -91, RED, 4)
	poly([-6, -37, 3, -50, 25, -51, 38, -45, 40, -37], BLUE)
	dot(27, -32, 24, INK)
	dot(27, -33, 22, RED)
	for a in 4:
		draw_arc(Vector2(27, -33), 16, PI * a / 2.0 - 0.23, PI * a / 2.0 + 0.23, 10, CREAM, 11, true)
	dot(27, -33, 11, INK)
	dot(27, -33, 8, PLANK)
	poly([-57, 1, -33, -6, -20, -5, -1, -8, 9, -1, 29, 0, 46, -3, 59, 3, -17, 5], DRIFT)
