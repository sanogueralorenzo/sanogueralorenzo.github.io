extends Node2D

const INK := Color("23213e")
const PAPER := Color("fff4db")
const ROSE := Color("f3917a")
const SHADOW := Color("38244946")
const COATS := [Color("e63730"), Color("e9a334"), Color("245271"), Color("719780"), Color("944570"), Color("ad4b35")]
const SCARVES := [Color("fc4933"), Color("215361"), Color("ffd074"), Color("e86c4a"), Color("ffbf6b"), Color("a3d4c0")]

var animal := 0
var t := 0.0
var delight := 0.0
var speed := 0.0
var turn := 0.0
var face := 1.0
var side := 0.0
var depth := 0.0
var stride := 0.0
var breeze := Vector2.ZERO
var hip := Vector2.ZERO
var tilt := 0.0
var width := 1.0
var coat: Color
var wool: Color


func pose(kind: int, velocity: Vector2, time: float, lean: float, joy: float) -> void:
	var dt := clampf(time - t, 0.0, 0.1)
	var first := t == 0.0
	animal = kind
	t = time
	delight = joy
	speed = minf(velocity.length() / 295.0, 1.0)
	if absf(velocity.x) > 10:
		face = signf(velocity.x)
	var dir := velocity.normalized() if velocity.length() > 7 else Vector2(face * 0.13, 0.99)
	side = absf(dir.x)
	depth = dir.y
	turn = lean * face
	stride += dt * (4.3 + 4.0 * speed)
	var gust := Vector2(face * (0.3 + speed * 0.7 * side), speed * depth)
	breeze = gust if first else breeze.lerp(gust, 1.0 - exp(-9 * dt))
	width = [1.0, 1.34, 0.95, 1.09, 0.86, 1.15][kind]
	coat = COATS[kind]
	wool = SCARVES[kind]
	queue_redraw()


func cut(c: Color, points: Array, rim := 0.0) -> void:
	var p := PackedVector2Array()
	for i in range(0, points.size(), 2):
		p.append(Vector2(points[i], points[i + 1]))
	if rim > 0:
		p.append(p[0])
		draw_polyline(p, INK, rim, true)
		p.resize(p.size() - 1)
	draw_colored_polygon(p, c)


func dot(x: float, y: float, r: float, c: Color) -> void:
	draw_circle(Vector2(x, y), r, c, true, -1, true)


func stroke(x: float, y: float, u: float, v: float, w: float, c: Color) -> void:
	draw_line(Vector2(x, y), Vector2(u, v), c, w, true)


func space(p: Vector2, angle := 0.0, sx := 1.0) -> void:
	draw_set_transform(p * Vector2(face, 1), angle * face, Vector2(face * sx, 1))


func _draw() -> void:
	var dip := absf(sin(stride)) * speed
	var hop := delight * (4.0 + 4.0 * sin(12 * t))
	hip = Vector2(2 * sin(stride) * speed + turn * 2, -17 + dip * 2.4 - hop + 0.6 * sin(t * 3))
	tilt = 0.23 * side * speed + turn * 0.24 + 0.03 * sin(2.4 * t)
	var neck := hip + Vector2(0, -19).rotated(tilt)
	var head := neck + Vector2(1, -12).rotated(tilt)
	space(Vector2.ZERO)
	scarf(neck)
	leg(1, hop)
	leg(-1, hop)
	space(hip, tilt, width)
	if depth >= -0.68:
		tail()
	arm(1)
	cut(coat, [-14, 0, -11, -12, -8, -19, 5, -20, 11, -16, 13, -3, 12, 2, 3, 4, -7, 3], 2.8)
	cut(SHADOW, [-14, 0, -11, -12, -6, -16, -6, -5, -2, 0, 11, 1, 12, 2, 3, 4, -7, 3])
	cut(wool, [-13, -3, 0, 0, 12, -2, 12, 0, 1, 2, -13, -1])
	if depth > -0.68:
		if animal in [0, 2, 3, 5]:
			for i in 2:
				var x := side * 7
				stroke(x - 2, -11 + i * 5, x + 2, -11 + i * 5, 1.8, PAPER)
				dot(x - 2, -11 + i * 5, 1.3, INK)
	else:
		cut(SHADOW, [-8, -16, 8, -17, 7, -12, 0, -8, -7, -11])
	if animal == 1 or animal == 4:
		for x in [-8, -4, 0, 4, 8]:
			cut(PAPER, [x, -4, x - 2, -7, x, -9, x + 2, -7])
	if depth < -0.68:
		tail()
	arm(-1)
	cut(wool, [-12, -21, -5, -24, 12, -22, 12, -17, 6, -15, -9, -16, -13, -18], 2.5)
	cut(SHADOW, [-12, -21, 3, -18, 12, -19, 12, -17, 6, -15, -9, -16, -13, -18])
	space(head, tilt * 0.55 - delight * 0.17 + 0.045 * sin(t * 3))
	match animal:
		0:
			hare()
		1:
			bear()
		2:
			fox()
		3:
			badger()
		4:
			mouse()
		5:
			owl()


func tail() -> void:
	if animal == 0:
		var x := -14 * side
		if depth < -0.68 or side > 0.65:
			dot(x, -2, 6.3, INK)
			dot(x, -2, 5.2, PAPER)
			dot(x - 2, -2, 2.9, SHADOW)
	elif animal == 2:
		var h := sin(t * 5) * 3
		cut(
			Color("df5a26"),
			[-8, -1, -19, 2, -28, 1 + h, -35, -5 + h, -36, -13 + h, -25, -10 + h, -20, -6, -10, -8],
			2.5
		)
		cut(PAPER, [-28, 1 + h, -35, -5 + h, -36, -13 + h, -25, -10 + h, -30, -7 + h, -26, -5 + h, -29, -4 + h])


func scarf(neck: Vector2) -> void:
	var length := 50.0 + 28.0 * speed if animal == 0 else 18.0 + 14.0 * speed
	var end := Vector2(-length * breeze.x * face, 19 * (1 - speed) - breeze.y * length * 0.54)
	var curl := (1.0 - absf(breeze.x)) * 13
	var axis := end.normalized()
	var across := axis.orthogonal()
	var cloth := PackedVector2Array()
	var hem := PackedVector2Array()
	for i in 17:
		var q := i / 16.0
		var p := neck + end * q
		p.x -= sin(q * PI) * curl
		p += across * sin(9 * q - 8 * t) * q * (2 + 5 * speed)
		p.y -= sin(PI * q) * 7 * absf(breeze.x)
		cloth.append(p)
		hem.append(p + across * 2.5)
	draw_polyline(cloth, INK, 9, true)
	draw_polyline(cloth, wool, 7, true)
	draw_polyline(hem, SHADOW, 2, true)
	for i in [12, 14]:
		draw_line(cloth[i] - across * 3, cloth[i] + across * 3, PAPER, 1.6, true)
	for i in [-1, 0, 1]:
		var tassel: Vector2 = cloth[-1] + across * 2.7 * i
		draw_line(tassel, tassel + axis * 5 + across * (1 + i), wool, 1.8, true)


func leg(s: int, hop: float) -> void:
	var kick := maxf(0.0, sin(stride) * s) * speed
	space(Vector2.ZERO)
	var push := speed * side
	var ankle := Vector2(
		s * (6 * width + 5 * kick) * (1.0 - 0.73 * push) + push * 4 - side * kick * 22, -5 - hop - kick * 7.5
	)
	var thigh := hip + Vector2(s * 4, 0)
	var knee := (thigh + ankle) * 0.5 + Vector2(speed * 6, -1)
	draw_line(thigh, knee, INK, 6, true)
	draw_line(knee, ankle, INK, 5, true)
	space(ankle, kick * 0.35, (0.74 + side * 0.23) * (-1.0 if side < 0.35 and s < 0 else 1.0))
	cut(INK, [-5, -6, 2, -6, 3, -3, 8, -1, 9, 2, -5, 2])
	stroke(-4, -5, 2, -5, 1.9, wool)
	stroke(-6, 4, 9, 4, 2.2, INK)
	stroke(-6, 3.7, 8, 3.7, 1, PAPER)
	stroke(8, 4, 10, 2, 1.3, PAPER)


func arm(s: int) -> void:
	var stretch := speed * (0.73 + 0.27 * side)
	var hand := Vector2(
		s * (14 + stretch * 9 + delight * 4),
		-6 - stretch * 6 - delight * 16 + sin(t * 4 + s) * 1.2 + s * turn * 5 + sin(stride * 0.5) * stretch * 4 * s
	)
	var start := Vector2(7 * s, -15)
	draw_line(start, hand, INK, 10, true)
	draw_line(start, hand, coat, 7.7, true)
	draw_line(hand.lerp(start, 0.24), hand.lerp(start, 0.4), PAPER, 7, true)
	dot(hand.x, hand.y, 5, INK)
	dot(hand.x - 0.5, hand.y - 0.4, 3.8, wool)
	dot(hand.x + 1, hand.y - 3, 2, wool)


func eyes(span: float, y: float, light := false) -> void:
	var blink := fposmod(t + animal * 0.39 + 0.6, 3.38) < 0.12
	for s in [-1, 1]:
		if side > 0.64 and s == 1:
			continue
		var x: float = side * 9 + span * s
		var c := PAPER if light else INK
		if delight > 0.45:
			stroke(x - 2, y, x, y - 2, 1.7, c)
			stroke(x, y - 2, x + 2, y, 1.7, c)
		elif blink:
			stroke(x - 2, y, x + 2, y, 1.6, c)
		else:
			dot(x, y, 2.15, c)
			dot(x + 0.55, y - 0.7, 0.75, INK if light else PAPER)
		if animal != 3:
			dot(x + (-2.0 if s < 0 else 0.5), y + 3.6, 2, ROSE)


func hare() -> void:
	for s in [-1, 1]:
		var angle: float = s * 0.29 - speed * side * 0.78 + 0.11 * sin(t * 5 + s) + s * delight * 0.17
		var root_pos := Vector2(5 * s, -7)
		var tip := root_pos + Vector2(0, -22 + s * 2).rotated(angle)
		draw_line(root_pos, tip, INK, 11, true)
		dot(tip.x, tip.y, 5.55, INK)
		draw_line(root_pos, tip, PAPER, 8.8, true)
		dot(tip.x, tip.y, 4.5, PAPER)
		var center := root_pos.lerp(tip, 0.83)
		if depth > -0.68:
			draw_line(root_pos, center, ROSE, 4, true)
			dot(center.x, center.y, 2, ROSE)
		else:
			draw_line(root_pos, center, SHADOW, 3, true)
	cut(PAPER, [-16, 1, -12, -7, -6, -12, 6, -12, 13, -6, 15, 0, 18, 4, 15, 9, 6, 11, -5, 11, -12, 9, -17, 5], 3)
	cut(SHADOW, [-16, 1, -11, -8, -11, 1, -7, 7, 4, 11, -5, 11, -12, 9, -17, 5])
	if depth < -0.68:
		return
	eyes(6, -1.8)
	var n := side * 13
	cut(INK, [n - 2, 2, n + 2, 2, n, 5])
	stroke(n, 4, n + 1, 6, 1.2, INK)
	stroke(n, 4, n - 2, 6, 1.2, INK)
	stroke(n + 1, 6, n + 3, 5, 1.1, INK)
	stroke(-11, 3, -19, 1, 1, INK)
	stroke(-10, 5, -19, 6, 1, INK)


func bear() -> void:
	var fur := Color("965439")
	for s in [-1, 1]:
		dot(13 * s, -8, 6.8, INK)
		dot(13 * s, -8, 5.6, fur)
		dot(13 * s, -8, 3.1, Color("5b3333"))
	cut(fur, [-18, -1, -15, -8, -8, -13, 4, -14, 13, -11, 17, -6, 19, 4, 15, 10, 2, 13, -12, 11, -18, 7], 3)
	cut(SHADOW, [-18, -1, -15, -8, -13, 4, -6, 10, 2, 13, -12, 11, -18, 7])
	cut(wool, [-15, -9, -13, -17, -7, -22, 2, -23, 10, -19, 14, -11, 13, -8, -4, -6], 2.7)
	cut(coat, [-14, -13, 0, -12, 13, -15, 15, -9, 2, -6, -15, -8], 1.7)
	for x in [-11, -6, -1, 4, 9]:
		stroke(x, -12, x + 1, -9, 1.5, SHADOW)
	dot(-4, -24, 5.6, INK)
	dot(-4, -24, 4.5, PAPER)
	if depth < -0.68:
		return
	var n := 12 * side
	dot(n, 5, 7, Color("f3ba79"))
	eyes(8, -2)
	cut(INK, [n - 4, 1, n + 4, 1, n + 3, 4, n, 6, n - 4, 4])
	stroke(n, 5, n, 9, 1.5, INK)
	stroke(n - 2, 8, n + 2, 8, 1.4, INK)


func fox() -> void:
	cut(Color("df5a26"), [-17, 0, -15, -20, -5, -11, 5, -11, 15, -19, 16, -2, 21, 4, 12, 10, 2, 13, -13, 9, -20, 4], 3)
	cut(INK, [-15, -20, -8, -14, -15, -12])
	cut(INK, [15, -19, 15, -11, 8, -14])
	if depth < -0.68:
		return
	var n := side * 15
	cut(PAPER, [-19, 4, -11, 0, n, 4, 15, 0, 20, 4, n, 13, -12, 9])
	eyes(6, -1)
	cut(INK, [n - 4, 4, n + 4, 4, n, 8])


func badger() -> void:
	cut(
		INK,
		[-17, 0, -15, -11, -11, -14, -7, -11, 6, -12, 11, -15, 16, -13, 16, -5, 19, 3, 11, 10, 2, 13, -10, 10, -16, 6],
		3
	)
	cut(PAPER, [-7, -11, 6, -12, 8, -11, 5, 8, 11, 10, 2, 13, -10, 10, -10, 8, 2, 7])
	if depth < -0.68:
		return
	var n := side * 10
	for s in [-1, 1]:
		if side > 0.64 and s == 1:
			continue
		dot(n + 6 * s, -1, 6.1, Color("ecbd7d"))
		dot(n + 6 * s, -1, 5, INK)
	eyes(6, -1, true)
	cut(INK, [n - 4, 6, n + 4, 6, n, 10])


func mouse() -> void:
	var fur := Color("b4816c")
	for s in [-1, 1]:
		dot(12 * s, -10, 10, INK)
		dot(12 * s, -10, 8.7, fur)
		dot(12 * s, -10, 6, ROSE)
	cut(fur, [-13, -2, -8, -10, 3, -11, 11, -7, 14, 2, 11, 8, 5, 11, -8, 10, -14, 5], 3)
	cut(coat, [-11, -11, -9, -16, 6, -21, 12, -19, 13, -15, 1, -10, -9, -8], 2.2)
	dot(1, -20, 2, wool)
	if depth < -0.68:
		return
	var n := side * 12
	eyes(5, -1)
	dot(n, 4, 2.8, INK)
	stroke(-7, 3, -18, 1, 1, INK)
	stroke(-7, 5, -17, 7, 1, INK)


func owl() -> void:
	cut(Color("644549"), [-17, -16, -8, -11, 7, -11, 16, -17, 16, -5, 18, 2, 13, 10, 1, 13, -13, 10, -18, 3], 3)
	if depth < -0.68:
		return
	for s in [-1, 1]:
		var x: float = s * 7 + side * 4
		dot(x, 0, 8, PAPER)
		if delight > 0.5 or fposmod(t + 0.21, 3.13) < 0.16:
			stroke(x - 4, 0, x, -2, 2, INK)
			stroke(x, -2, x + 4, 0, 2, INK)
		else:
			dot(x, 0, 5, Color("f9b749"))
			dot(x, 0, 3, INK)
			dot(x + 1, -1, 1, PAPER)
	var n := side * 5
	cut(Color("f6a735"), [n, 1, n + 4, 5, n, 10, n - 4, 5], 1.6)
