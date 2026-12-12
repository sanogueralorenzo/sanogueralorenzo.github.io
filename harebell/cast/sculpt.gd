extends RefCounted

var points := PackedVector3Array()
var normals := PackedVector3Array()
var colors := PackedColorArray()
var ink := Color.WHITE


func finish() -> ArrayMesh:
	var data := []
	data.resize(Mesh.ARRAY_MAX)
	data[Mesh.ARRAY_VERTEX] = points
	data[Mesh.ARRAY_NORMAL] = normals
	data[Mesh.ARRAY_COLOR] = colors
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, data)
	return mesh


func _color(hex: String, glow: float):
	ink = Color(hex).srgb_to_linear()
	ink.a = glow


func _triangle(a: Vector3, b: Vector3, c: Vector3, inside: Vector3):
	var normal := (c - a).cross(b - a).normalized()
	if normal.is_zero_approx():
		return
	points.push_back(a)
	if normal.dot(a - inside) < 0:
		normal = -normal
		points.push_back(c)
		points.push_back(b)
	else:
		points.push_back(b)
		points.push_back(c)
	for i in 3:
		normals.push_back(normal)
		colors.push_back(ink)


func _join(a: PackedVector3Array, b: PackedVector3Array, inside: Vector3):
	for i in a.size():
		_triangle(a[i - 1], a[i], b[i], inside)
		_triangle(b[i], b[i - 1], a[i - 1], inside)


func ball(p: Vector3, r: Vector3, hex: String, glow := 0.0, tilt := 0.0, sides := 8):
	_color(hex, glow)
	var previous := PackedVector3Array()
	for j in 6:
		var phi := PI * (float(j) / 5 - 0.5)
		var ring := PackedVector3Array()
		for i in sides:
			var theta := TAU * (i + 0.5) / sides
			var local := Vector3(sin(theta) * cos(phi), sin(phi), cos(theta) * cos(phi)) * r
			ring.push_back(p + local.rotated(Vector3.BACK, tilt))
		if j > 0:
			_join(previous, ring, p)
		previous = ring


func spike(a: Vector3, b: Vector3, base: float, tip: float, hex: String, glow := 0.0):
	_color(hex, glow)
	var axis := (b - a).normalized()
	var radius := axis.cross(Vector3.RIGHT if abs(axis.x) < 0.9 else Vector3.BACK).normalized()
	var start := PackedVector3Array()
	var end := PackedVector3Array()
	for i in 6:
		var dir := radius.rotated(axis, TAU * i / 6)
		start.push_back(a + dir * base)
		end.push_back(b + dir * tip)
	var center := (a + b) / 2
	_join(start, end, center)
	for i in 6:
		_triangle(start[i - 1], start[i], a, center)
		_triangle(end[i - 1], end[i], b, center)


func leaf(a: Vector3, b: Vector3, width: Vector3, depth: Vector3, hex: String, glow := 0.0, waist := 0.55):
	_color(hex, glow)
	var center := a.lerp(b, waist)
	var rim := [a, center + width, b, center - width]
	for i in 4:
		_triangle(rim[i - 1], rim[i], center + depth, center)
		_triangle(rim[i - 1], rim[i], center - depth, center)
