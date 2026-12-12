extends RefCounted

const LIGHT := Color("fff5d9")
const INK := Color("211939")


static func _shape(canvas: Control, color: Color, points: Array, angle := 0.0):
	var polygon := PackedVector2Array()
	for i in range(0, points.size(), 2):
		polygon.append(Vector2(points[i], points[i + 1]).rotated(angle))
	canvas.draw_colored_polygon(polygon, color)


static func _star(canvas: Control, color: Color, x: float, y: float, r: float):
	_shape(
		canvas,
		color,
		[
			x,
			y - r,
			x + r * .3,
			y - r * .28,
			x + r * .82,
			y,
			x + r * .3,
			y + r * .28,
			x,
			y + r,
			x - r * .3,
			y + r * .28,
			x - r * .82,
			y,
			x - r * .3,
			y - r * .28
		]
	)


static func paint(canvas: Control, key: String, p: Vector2, r: float, c: Color):
	canvas.draw_set_transform(p, 0, Vector2.ONE * r * .01)
	var shade := c.lerp(INK, .32)
	match key:
		"echo":
			for a in [0.0, PI]:
				for d in [70, 93]:
					canvas.draw_arc(Vector2.ZERO, d, a - .57, a + .57, 12, LIGHT if d == 70 else c, 10, true)
			canvas.draw_circle(Vector2(0, -61), 17, LIGHT)
			canvas.draw_circle(Vector2(0, 45), 22, LIGHT)
			_shape(canvas, c, [-57, 39, -38, 12, -34, -32, -21, -51, 0, -60, 21, -51, 34, -32, 38, 12, 57, 39])
			_shape(canvas, shade, [0, -60, 21, -51, 34, -32, 38, 12, 57, 39, 13, 39])
			_shape(canvas, LIGHT, [-57, 39, 57, 39, 57, 48, -57, 48])
			_star(canvas, LIGHT, -7, -11, 21)
		"seed":
			for a in [-1.15, 0.0, 1.15]:
				_shape(canvas, c, [0, -6, -16, -34, -13, -49, 0, -58, 13, -49, 16, -34], a)
				_shape(canvas, shade, [0, -6, 0, -58, 13, -49, 16, -34], a)
				_shape(canvas, LIGHT, [-11, -55, -32, -83, -8, -74, 0, -98, 8, -74, 32, -83, 11, -55, 0, -63], a)
			_shape(canvas, c, [0, 85, -18, 36, -73, 17, -49, 54])
			_shape(canvas, c, [0, 85, 18, 36, 73, 17, 49, 54])
			_star(canvas, LIGHT, 0, 25, 19)
		"storm":
			_shape(canvas, c, [-3, -90, 66, -90, 12, -21, 66, -24, -29, 98, -9, 21, -62, 30])
			_shape(canvas, shade, [66, -90, 12, -21, 66, -24, -29, 98, 14, 2, -24, 8])
			_shape(canvas, LIGHT, [0, -84, 27, -84, -31, 13, -50, 17])
			_shape(canvas, LIGHT, [3, 27, 36, 11, 27, 43, 76, 19, 8, 82, 16, 44, -19, 61])
			_star(canvas, LIGHT, -58, -54, 22)
			_star(canvas, c, -76, -21, 10)
		"drift":
			for i in 6:
				var a := TAU * i / 6
				_shape(
					canvas,
					c,
					[
						-8,
						-14,
						-8,
						-47,
						-35,
						-62,
						-35,
						-78,
						-8,
						-64,
						-8,
						-86,
						0,
						-99,
						8,
						-86,
						8,
						-64,
						35,
						-78,
						35,
						-62,
						8,
						-47,
						8,
						-14
					],
					a
				)
				_shape(canvas, LIGHT, [0, -56, -8, -86, 0, -99, 8, -86], a)
			canvas.draw_circle(Vector2.ZERO, 32, INK)
			_star(canvas, LIGHT, 0, 0, 33)
		"pull":
			for i in 3:
				var a := TAU * i / 3
				_shape(
					canvas,
					c,
					[
						-92,
						-14,
						-78,
						-55,
						-53,
						-81,
						-22,
						-92,
						8,
						-88,
						28,
						-72,
						35,
						-53,
						53,
						-62,
						36,
						-17,
						-12,
						-35,
						6,
						-43,
						-1,
						-57,
						-20,
						-64,
						-50,
						-57
					],
					a
				)
				_shape(canvas, shade, [-92, -14, -78, -55, -53, -81, -22, -92, 8, -88, -19, -80, -49, -67], a)
			_star(canvas, LIGHT, 0, 0, 29)
		"giant":
			_shape(canvas, c, [-48, -82, 31, -82, 19, 9, 61, 18, 84, 39, 84, 59, -46, 59, -55, 19, -36, -11])
			_shape(canvas, shade, [-35, -66, 23, -66, 9, 21, 51, 34, 77, 59, -33, 59, -14, -13])
			_shape(canvas, LIGHT, [-53, -83, 39, -83, 35, -62, -49, -62])
			_shape(canvas, c, [-48, 66, 85, 66, 76, 82, -48, 82])
			_shape(canvas, LIGHT, [-97, -41, -45, -32, -13, 8, -61, -7])
			_shape(canvas, LIGHT, [-81, -5, -44, 5, -22, 26, -58, 16])
			_star(canvas, LIGHT, 55, -22, 21)
		"heart":
			_shape(
				canvas, c, [0, -98, 54, -22, 70, 13, 62, 51, 36, 78, 0, 90, -36, 78, -62, 51, -70, 13, -54, -22]
			)
			_shape(canvas, shade, [0, -98, 54, -22, 70, 13, 62, 51, 36, 78, 0, 90, 30, 46, 35, 5])
			_shape(canvas, LIGHT, [0, 7, 16, -8, 33, -6, 44, 8, 41, 27, 0, 61, -41, 27, -44, 8, -33, -6, -16, -8])
			_star(canvas, LIGHT, -60, -51, 23)
			_star(canvas, c, 64, -36, 13)
		"shell":
			_shape(canvas, c, [-60, 68, 12, -78, 59, -60, -19, 88])
			_shape(canvas, shade, [-32, 76, 43, -67, 59, -60, -19, 88])
			_shape(canvas, LIGHT, [8, -73, 22, -90, 57, -79, 60, -61, 46, -52, 16, -62])
			_shape(canvas, INK, [20, -74, 27, -81, 49, -74, 49, -66, 40, -64])
			for i in 2:
				canvas.draw_circle(Vector2(7 - 16 * i, -19 + 31 * i), 8, INK)
			_shape(canvas, c, [-38, 32, -77, -7, -82, -58, -47, -23])
			_shape(canvas, LIGHT, [-26, 63, 29, 16, 83, 10, 41, 49])
			_star(canvas, LIGHT, 65, -28, 16)
		"crown":
			for i in range(-2, 3):
				_shape(canvas, LIGHT, [0, -100, -8, -76, 0, -64, 8, -76], i * .57)
			canvas.draw_circle(Vector2(0, -10), 42, c)
			_shape(canvas, INK, [-59, -19, -35, 4, 0, -43, 35, 4, 59, -19, 47, 54, -47, 54])
			_shape(canvas, c, [-94, -30, -36, 19, 0, -27, 36, 19, 94, -30, 65, 51, -65, 51])
			_shape(canvas, shade, [-94, -30, -32, 51, -65, 51])
			_shape(canvas, shade, [94, -30, 32, 51, 65, 51])
			_shape(canvas, LIGHT, [-64, 61, 64, 61, 58, 78, -58, 78])
			_star(canvas, LIGHT, 0, 22, 23)
		"flare":
			for i in 8:
				var a := TAU * i / 8
				var tip := -97 if i % 2 == 0 else -84
				_shape(
					canvas, c, [0, 0, -18, -29, -8, -53, -17, tip + 21, 0, tip, 17, tip + 21, 8, -53, 18, -29], a
				)
				_shape(canvas, shade, [0, 0, 0, tip, 17, tip + 21, 8, -53, 18, -29], a)
			canvas.draw_circle(Vector2.ZERO, 36, LIGHT)
			_star(canvas, INK, 0, 0, 26)
		"drum":
			for a in [-.68, .68]:
				canvas.draw_line(Vector2(0, -92).rotated(a), Vector2(0, 6).rotated(a), LIGHT, 10, true)
				canvas.draw_circle(Vector2(0, -92).rotated(a), 14, c)
			_shape(canvas, c, [-85, -16, -47, -33, 47, -33, 85, -16, 81, 59, 50, 76, -50, 76, -81, 59])
			_shape(canvas, shade, [-80, 1, -48, 10, 48, 10, 80, 1, 76, 52, 45, 66, -45, 66, -76, 52])
			_shape(canvas, LIGHT, [-78, -13, -44, -24, 44, -24, 78, -13, 44, -2, -44, -2])
			canvas.draw_polyline(
				PackedVector2Array(
					[Vector2(-76, 5), Vector2(-45, 63), Vector2(0, 13), Vector2(45, 63), Vector2(76, 5)]
				),
				c,
				12,
				true
			)
			_star(canvas, LIGHT, 0, -72, 17)
		"rush":
			_shape(canvas, c, [-89, -52, 0, -87, 89, -52, 71, 26, 0, 96, -71, 26])
			_shape(canvas, shade, [0, -87, 89, -52, 71, 26, 0, 96])
			_shape(canvas, INK, [-73, -44, 0, -70, 73, -44, 58, 17, 0, 72, -58, 17])
			_shape(canvas, LIGHT, [-51, -31, 0, 1, 51, -31, 42, 1, 0, 31, -42, 1])
			_shape(canvas, c, [-34, 18, 0, 40, 34, 18, 0, 57])
			_star(canvas, LIGHT, 0, -33, 19)
	canvas.draw_set_transform(Vector2.ZERO, 0, Vector2.ONE)
