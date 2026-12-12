extends Node2D

const INK = Color("26243f")
const SNOW = Color("ffe3cd")
const GOLD = Color("ffcf77")
const BLUE = Color("aaa9ce")
const CREAM = Color("fff4d8")
const FACE = preload("res://fonts/Nunito.ttf")
const TITLE = preload("res://fonts/Fraunces.ttf")
var rng = RandomNumberGenerator.new()


func tint(hex) -> Color:
	return Color(hex) if hex is String else hex


func path(a: Array) -> PackedVector2Array:
	var points = PackedVector2Array()
	for i in range(0, a.size(), 2):
		points.append(Vector2(a[i], a[i + 1]))
	return points


func poly(a: Array, c):
	draw_colored_polygon(path(a), tint(c))


func box(x, y, w, h, c):
	draw_rect(Rect2(x, y, w, h), tint(c))


func line(x, y, u, v, c, w = 1.0):
	draw_line(Vector2(x, y), Vector2(u, v), tint(c), w, true)


func dot(x, y, r, c):
	draw_circle(Vector2(x, y), r, tint(c), true, -1, true)


func glow(x, y, r, c, weight = 0.35):
	for i in range(10):
		dot(x, y, r * (1.0 - 0.095 * i), Color(tint(c), weight * (i + 1) / 55.0))


func font(base: Font, weight: int) -> FontVariation:
	var f = FontVariation.new()
	f.base_font = base
	f.variation_opentype = {0x77676874: weight}
	return f


func words(text: String, x, y, size: int, color, face: Font = FACE, align = HORIZONTAL_ALIGNMENT_CENTER):
	var width = face.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
	if align == HORIZONTAL_ALIGNMENT_CENTER:
		x -= width / 2
	if align == HORIZONTAL_ALIGNMENT_RIGHT:
		x -= width
	draw_string(face, Vector2(x, y), text, HORIZONTAL_ALIGNMENT_LEFT, -1, size, tint(color))


func fir(x, y, h, c, snow):
	var w = h * rng.randf_range(0.17, 0.31)
	var drift = rng.randf_range(-0.07, 0.07) * h
	line(x, y, x + drift, y - h, c, max(1, h * 0.043))
	for i in range(3, -1, -1):
		var cy = y - h * (0.65 - i * 0.18)
		var cx = x + drift * (0.8 - i * 0.21)
		var b = w * (0.46 + i * 0.19)
		poly(
			[
				cx + drift * 0.22,
				cy - h * 0.35,
				cx + b,
				cy,
				cx + 0.36 * b,
				cy - 0.02 * h,
				cx + 0.24 * b,
				cy + 0.035 * h,
				cx - b,
				cy + 0.01 * h
			],
			c
		)
		poly(
			[
				cx + drift * 0.22,
				cy - h * 0.35,
				cx + 0.63 * b,
				cy - h * 0.073,
				cx,
				cy - h * 0.13,
				cx - b * 0.18,
				cy - h * 0.08,
				cx - b * 0.8,
				cy - h * 0.05
			],
			snow
		)


func light(x, y, h):
	line(x, y, x, y - h, INK, 4)
	box(x - 5, y - 11, 10, 11, INK)
	poly([x - 6, y - h, x + 6, y - h, x + 10, y - h - 21, x - 10, y - h - 21], INK)
	poly([x - 4, y - h - 3, x + 4, y - h - 3, x + 6, y - h - 18, x - 6, y - h - 18], GOLD)
	poly([x - 13, y - h - 19, x + 13, y - h - 19, x, y - h - 29], SNOW)
	glow(x, y - h - 9, 44, GOLD, 0.45)
	dot(x, y - h - 11, 4, CREAM)
