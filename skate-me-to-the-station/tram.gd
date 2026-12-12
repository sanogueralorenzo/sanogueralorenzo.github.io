extends Node2D

const INK := Color("22233d")
const STEEL := Color("484460")
const TEAL := Color("32616b")
const RED := Color("d74836")
const SHADE := Color("8d3037")
const CREAM := Color("ffdfa5")
const SNOW := Color("f7f2ff")
const FROST := Color("c4c5e7")
const GOLD := Color("ffa72f")
const LIGHT := Color("ffdc8c")
const FUR := Color("63373c")
const GLASS := Color("ffba50")

var clock := 0.0
var leaving := false


func ride(time: float, departing: bool) -> void:
	clock = time
	leaving = departing
	queue_redraw()


func bar(x, y, w, h, color):
	draw_rect(Rect2(x, y, w, h), color)


func disc(x, y, r, color):
	draw_circle(Vector2(x, y), r, color, true, -1.0, true)


func line(x, y, to_x, to_y, color, width = 1.0):
	draw_line(Vector2(x, y), Vector2(to_x, to_y), color, width, true)


func shape(points, color):
	var poly := PackedVector2Array()
	for i in range(0, points.size(), 2):
		poly.append(Vector2(points[i], points[i + 1]))
	draw_colored_polygon(poly, color)


func _draw():
	for x in [-71, -49, 49, 71]:
		disc(x, -6, 6.5, INK)
		disc(x, -6, 4.8, STEEL)
		disc(x, -6, 3.2, INK)
		disc(x, -6, 1.7, FROST)
	for x in [-60, 60]:
		bar(x - 17, -11, 34, 5, INK)
		bar(x - 8, -9, 16, 2, STEEL)
		bar(x - 5, -8, 10, 4, INK)
	for x in [-89, 89]:
		bar(x - 10, -11, 20, 3, TEAL)
		bar(x - 12, -8, 24, 2, INK)
	bar(-30, -13, 47, 7, INK)
	bar(-27, -10, 25, 2, STEEL)
	bar(-106, -16, 212, 4, INK)
	bar(-109, -18, 4, 8, INK)
	shape([93, -9, 105, -9, 110, -2, 100, -2], SHADE)
	line(104, -9, 110, -2, FROST, 2)
	var hop := 0.5 * sin(clock * 20) if leaving else 0.0
	draw_polyline(
		PackedVector2Array(
			[Vector2(-36, -76), Vector2(-56, -91), Vector2(-37, -105), Vector2(-15, -91), Vector2(-36, -76)]
		),
		INK,
		2,
		true
	)
	line(-43, -79, -21, -91, INK)
	line(-21, -91, -40, -105, INK)
	line(-50, -105, -24, -105, INK, 3)
	draw_set_transform(Vector2(0, hop))
	shape([-99, -13, -102, -22, -100, -61, -93, -69, 92, -69, 100, -62, 103, -23, 99, -13, 90, -10, -90, -10], INK)
	shape([-99, -32, -98, -61, -92, -67, 91, -67, 98, -61, 100, -32], CREAM)
	shape([-100, -33, 101, -33, 101, -21, 98, -15, 92, -13, -92, -13, -98, -16], RED)
	bar(-98, -17, 196, 4, SHADE)
	bar(-100, -32, 201, 2, SHADE)
	bar(-98, -20, 197, 1, CREAM)
	bar(-99, -62, 198, 2, Color("db9162"))
	for x in [-96, -66, -32, 2, 36, 70]:
		var width := 26 if x == -96 or x == 70 else 30
		bar(x, -59, width, 25, INK)
		bar(x + 1, -57, width - 2, 22, GLASS)
		bar(x + 2, -53, width - 3, 18, LIGHT)
		bar(x + 2, -39, width - 3, 4, CREAM)
		line(x + 3, -56, x + 10, -56, CREAM)
		draw_set_transform(Vector2(x + width / 2.0, hop))
		match x:
			-96:
				bar(-1, -59, 2, 46, SHADE)
				bar(-13, -34, 1, 20, SHADE)
				bar(12, -34, 1, 20, SHADE)
				bar(-11, -30, 8, 10, SHADE)
				bar(3, -30, 8, 10, SHADE)
				bar(3, -32, 4, 1, CREAM)
			-66:
				shape([-13, -35, -11, -43, -12, -51, -7, -48, -1, -48, 4, -51, 3, -42, 8, -35], STEEL)
				disc(-2, -44, 2, CREAM)
				disc(-7, -44, 2, CREAM)
				disc(-1, -44, 1, INK)
				disc(-6, -44, 1, INK)
				shape([-9, -41, -1, -39, 9, -42, 8, -35, -8, -35], TEAL)
				line(0, -39, 8, -42, SNOW)
			-32:
				if leaving:
					bear()
			2:
				disc(7, -42, 6, TEAL)
				line(4, -44, 1, -54, TEAL, 4)
				line(8, -44, 9, -55, TEAL, 4)
				disc(4, -42, 1, INK)
				bar(0, -39, 13, 4, RED)
				line(-9, -57, -9, -35, Color("daa15b"))
			36:
				bar(-14, -39, 11, 4, FUR)
				bar(6, -39, 8, 4, FUR)
				line(3, -57, 3, -35, Color("daa15b"))
				shape([-13, -36, -13, -42, -7, -57, 0, -57, -8, -36], Color("ffffff55"))
			70:
				disc(-3, -45, 6, INK)
				disc(3, -44, 3, INK)
				shape([-11, -35, -8, -44, -2, -43, 5, -35], TEAL)
				shape([-10, -48, -11, -52, 2, -52, 4, -49, 7, -48], TEAL)
				bar(-9, -49, 10, 1, GOLD)
				line(0, -37, 9, -39, INK, 2)
				line(7, -41, 11, -36, INK, 2)
		draw_set_transform(Vector2(0, hop))
	bar(-99, -34, 199, 1, CREAM)
	for x in [-61, -55, -49, 49, 55, 61]:
		bar(x, -27, 3, 5, SHADE)
	for x in [-68, 68]:
		bar(x, -61, 1, 47, SHADE)
		bar(x, -31, 1, 14, GOLD)
	bar(-42, -25, 84, 1, GOLD)
	disc(0, -24.5, 7, SHADE)
	disc(0, -24.5, 6, CREAM)
	shape([-5, -23, 0, -29, 2, -26, 3, -27, 5, -23], TEAL)
	bar(-3, -22, 6, 1, RED)
	bar(-102, -27, 4, 6, INK)
	disc(-101, -24, 2, RED)
	bar(99, -28, 5, 8, INK)
	for r in [24, 16, 10, 6]:
		disc(105, -24, r, Color("ffc74f17"))
	disc(104, -24, 3.4, LIGHT)
	disc(105, -24, 2, SNOW)
	roof()


func bear():
	var bob := sin(4 * clock) * 0.6
	disc(-9, -51 + bob, 3.3, FUR)
	disc(3, -51 + bob, 3.3, FUR)
	disc(-9, -51 + bob, 1.7, Color("ba6952"))
	disc(3, -51 + bob, 1.7, Color("ba6952"))
	disc(-3, -46 + bob, 8, FUR)
	bar(-11, -41, 16, 6, FUR)
	disc(-3, -44 + bob, 3.8, CREAM)
	disc(-3, -45 + bob, 1.6, INK)
	disc(-7, -48 + bob, 1.1, INK)
	disc(1, -48 + bob, 1.1, INK)
	line(-11, -40, 5, -40, GOLD, 4)
	line(1, -39, 3, -35, GOLD, 4)
	var paw := 8 + sin(clock * 9) * 2 if leaving else 9.0
	var height := -48 + cos(clock * 18) if leaving else -38.0
	line(4, -37, 9, -38, FUR, 5)
	line(9, -38, paw, height, FUR, 5)
	disc(paw, height, 3.4, FUR)
	if leaving:
		disc(paw - 2.6, height + 1, 1.6, FUR)
		disc(paw, height, 1.6, Color("ba6952"))


func roof():
	shape([-104, -64, -98, -70, -77, -74, 78, -74, 99, -70, 104, -64], INK)
	shape([-99, -66, -93, -70, -76, -73, 82, -72, 97, -69, 99, -66], TEAL)
	bar(-103, -65, 206, 2, INK)
	bar(-56, -80, 36, 7, INK)
	bar(-48, -82, 21, 3, STEEL)
	bar(11, -78, 29, 6, TEAL)
	bar(13, -79, 26, 2, SNOW)
	disc(78, -75, 5, SHADE)
	bar(72, -75, 12, 2, GOLD)
	shape(
		[
			-103,
			-68,
			-98,
			-72,
			-75,
			-75,
			-56,
			-75,
			-49,
			-73,
			-25,
			-74,
			-16,
			-76,
			9,
			-76,
			27,
			-75,
			60,
			-76,
			72,
			-74,
			87,
			-74,
			100,
			-70,
			102,
			-67,
			84,
			-69,
			76,
			-68,
			73,
			-67,
			65,
			-70,
			34,
			-71,
			15,
			-69,
			10,
			-68,
			-10,
			-71,
			-58,
			-70,
			-69,
			-69,
			-73,
			-66,
			-81,
			-68
		],
		FROST
	)
	shape(
		[
			-103,
			-69,
			-98,
			-73,
			-76,
			-76,
			-56,
			-76,
			-48,
			-75,
			-26,
			-76,
			-19,
			-77,
			10,
			-77,
			29,
			-76,
			61,
			-77,
			71,
			-75,
			87,
			-75,
			99,
			-72,
			102,
			-68,
			88,
			-71,
			72,
			-70,
			67,
			-72,
			31,
			-73,
			12,
			-70,
			-5,
			-73,
			-58,
			-72,
			-72,
			-69,
			-87,
			-71
		],
		SNOW
	)
