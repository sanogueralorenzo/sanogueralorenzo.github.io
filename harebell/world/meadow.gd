extends Node3D

const UP := Vector3.UP
const TURF := Color("398b74")
const HEATHER := Color("28636b")
const LEAF := Color("98c75b")
const SLATE := Color("535275")
const BARK := Color("653543")
const GOLD := Color("ffc03d")
const BELL := Color("7565ef")
const FIRE := Color("f14221")

var rng := RandomNumberGenerator.new()
var noise := FastNoiseLite.new()
var brush := SurfaceTool.new()
var sun := DirectionalLight3D.new()
var sky := WorldEnvironment.new()
var light_tween: Tween
var dusk := 0.0


func _ready():
	rng.seed = 227
	noise.frequency = .17
	noise.fractal_octaves = 3
	_light()
	brush.begin(Mesh.PRIMITIVE_TRIANGLES)
	_rock()
	_turf()
	_finish(false, true)
	_border()
	_path()
	_garlands()
	_finish(true)
	_sky()
	_finish(false)


func _light():
	sky.environment = Environment.new()
	sky.environment.background_mode = Environment.BG_COLOR
	sky.environment.background_color = Color("b1a0de")
	sky.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	sky.environment.ambient_light_color = Color("bac0fc")
	sky.environment.ambient_light_energy = .82
	add_child(sky)
	sun.light_color = Color("fff0ca")
	sun.light_energy = 1.34
	sun.shadow_enabled = true
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_ORTHOGONAL
	sun.directional_shadow_max_distance = 55
	sun.shadow_bias = .083
	sun.shadow_blur = 0
	sun.shadow_normal_bias = 1.3
	add_child(sun)
	sun.look_at(Vector3(1, -1.45, .65))


func _finish(shadows: bool, field := false):
	var mesh := MeshInstance3D.new()
	mesh.mesh = brush.commit()
	var paint := ShaderMaterial.new()
	paint.shader = preload("res://world/wind.gdshader")
	paint.set_shader_parameter("field", field)
	paint.set_shader_parameter("sky", !field and !shadows)
	mesh.material_override = paint
	if !shadows:
		mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mesh)
	brush.clear()
	brush.begin(Mesh.PRIMITIVE_TRIANGLES)


func _f(low: float, high: float) -> float:
	return rng.randf_range(low, high)


func _rad(a: float) -> Vector3:
	return Vector3(cos(a), 0, sin(a))


func _scatter(r: float) -> Vector3:
	return _rad(_f(0, TAU)) * _f(0, r)


func _tri(a: Vector3, b: Vector3, c: Vector3, ink: Color):
	brush.set_color(ink)
	brush.set_normal((c - a).cross(b - a).normalized())
	brush.add_vertex(a)
	brush.add_vertex(b)
	brush.add_vertex(c)


func _ring(p: Vector3, r: Vector3, n: int, offset := 0., rough := 0.) -> PackedVector3Array:
	var pts := PackedVector3Array()
	for i in n:
		pts.append(p + _rad(i * TAU / n + offset) * r * _f(1 - rough, 1 + rough))
	return pts


func _side(bottom: PackedVector3Array, top: PackedVector3Array, ink: Color):
	for i in top.size():
		_tri(bottom[i - 1], bottom[i], top[i], ink)
		_tri(bottom[i - 1], top[i], top[i - 1], ink)


func _cap(top: PackedVector3Array, p: Vector3, ink: Color):
	for i in top.size():
		_tri(top[i - 1], top[i], p, ink)


func _stone(p: Vector3, r: Vector3, ink: Color, n := 6):
	var a := _f(0, TAU)
	var base := _ring(p - UP * r.y * .36, r, n, a, .18)
	var crown := _ring(p + UP * r.y * .64, r * .79, n, a + .33, .14)
	_side(base, crown, ink)
	_cap(crown, p + UP * r.y, ink.lightened(.085))
	for i in n:
		_tri(base[i], base[i - 1], p - UP * r.y, ink.darkened(.15))


func _rock():
	var rim := _ring(-UP * .028, Vector3.ONE * 17.85, 96, 0, .028)
	var ledge := _ring(-UP * .92, Vector3.ONE * 17.86, 96, 0, .044)
	var cliff := _ring(-UP * 3.84, Vector3.ONE * 17.28, 96, 0, .06)
	var root := _ring(-UP * 8, Vector3.ONE * 12.75, 96, 0, .15)
	_side(root, cliff, SLATE.darkened(.22))
	_side(cliff, ledge, SLATE)
	_side(ledge, rim, TURF.darkened(.15))
	_cap(rim, Vector3.ZERO, TURF)
	for i in rim.size():
		if rng.randf() > .26:
			_stone(rim[i] - UP * .48, Vector3(.52, .71, .64) * _f(.65, 1.18), SLATE.lerp(HEATHER, rng.randf()))


func _grass_color(p: Vector3) -> Color:
	var hue := noise.get_noise_2d(p.x * .65, p.z)
	var sun := noise.get_noise_2d(p.x * .32 + 51, p.z * .4)
	var tint := HEATHER.lerp(TURF, clampf(.64 + hue * .77, 0, 1))
	return tint.lerp(LEAF, smoothstep(-.1, .85, sun + hue * .4) * .73)


func _turf():
	var prev := _ring(Vector3.ZERO, Vector3.ONE * .3, 5)
	_cap(prev, Vector3.ZERO, _grass_color(Vector3.ZERO))
	for step in range(1, 30):
		var r := .30 + .58 * step
		var edge := _ring(
			Vector3.ZERO, Vector3.ONE * r, roundi(r * 6), (.5 * TAU / roundi(r * 6)) * (step % 2), .19 / r
		)
		var j := 0
		var k := 0
		while j < prev.size() or k < edge.size():
			var a := prev[j % prev.size()]
			var b := edge[k % edge.size()]
			var c: Vector3
			if (j + 1) * edge.size() < (k + 1) * prev.size():
				j += 1
				c = prev[j % prev.size()]
			else:
				k += 1
				c = edge[k % edge.size()]
			_tri(a + UP * .004, b + UP * .004, c + UP * .004, _grass_color((a + b + c) / 3))
		prev = edge
	for i in 1450:
		var p := _rad(_f(0, TAU)) * sqrt(rng.randf()) * 17.3
		var tint := _grass_color(p)
		if i % 5 == 0:
			for j in rng.randi_range(1, 5):
				var spot := p + _scatter(.42) + UP * .016
				_tri(
					spot,
					spot + Vector3(_f(.2, .84), 0, -.14),
					spot + Vector3(.14, 0, .08),
					tint.darkened(_f(.03, .17))
				)
		for j in rng.randi_range(1, 4):
			var q := p + _scatter(.21)
			var h := _f(.05, .26)
			_tri(
				q,
				q + UP * h + Vector3(h * .59, 0, -h * .81),
				q + Vector3(h * .54, 0, 0),
				tint.lerp(LEAF, _f(.06, .51))
			)
		if i % 16 == 0:
			for j in rng.randi_range(2, 7):
				var q := p + _scatter(.49) + UP * .055
				var s := _f(.032, .097)
				_cap(_ring(q, Vector3.ONE * s, 4), q + UP * s, [BELL, Color("b5e4d5"), GOLD][i % 3])


func _stem(p: Vector3, q: Vector3, a: float, b: float, ink: Color, n := 6):
	var normal := (q - p).normalized()
	var side := normal.cross(Vector3.FORWARD if absf(normal.z) < .95 else UP).normalized()
	var basis := Basis(side, normal, side.cross(normal))
	var start := _ring(Vector3.ZERO, Vector3.ONE * a, n)
	var end := _ring(Vector3.ZERO, Vector3.ONE * b, n)
	for i in n:
		start[i] = p + basis * start[i]
		end[i] = q + basis * end[i]
	_side(start, end, ink)
	_cap(end, q, ink)
	start.reverse()
	_cap(start, p, ink)


func _tree(p: Vector3, scale_factor: float, ink: Color):
	var v := UP * scale_factor
	_stone(p - UP * .7, Vector3(1.64, 1.04, 1.71), SLATE)
	var lean := p.normalized() * smoothstep(-9., 2., p.z) * 1.51
	var bend := p + v * 1.52 + _scatter(.63) + lean * .53
	var crown := bend + v * 1.62 + _scatter(.85) + lean
	_stem(p - v * .36, bend, .46 * scale_factor, .21 * scale_factor, BARK)
	_stem(bend, crown, .21 * scale_factor, .11 * scale_factor, BARK)
	for i in 4:
		_stem(
			p + _rad(i * 1.62) * .81 * scale_factor - v * .19, bend, .15 * scale_factor, .09 * scale_factor, BARK
		)
	var a := _f(0, PI)
	for i in 7:
		var twig := crown + (_rad(i * 2.4 + a) * _f(1.05, 1.86) + UP * _f(-.99, .9)) * scale_factor
		_stem(bend.lerp(crown, .42), twig, .145 * scale_factor, .069 * scale_factor, BARK)
		_stone(
			twig,
			Vector3(1.26, .82, 1.17) * scale_factor,
			ink.lerp(FIRE if ink == GOLD else Color("ff9a22"), _f(.03, .54)),
			7
		)
		for j in 2:
			_stone(twig + _scatter(1.33 * scale_factor) + v * .44, Vector3(.72, .5, .73) * scale_factor, ink, 5)
	_stone(crown + v * .96, Vector3(1.68, 1.13, 1.51) * scale_factor, ink.lightened(.12), 7)
	for j in 21:
		var q := p + _scatter(3.7) + UP * .047
		if q.length() < 17:
			_cap(_ring(q, Vector3.ONE * _f(.06, .19), 4), q + UP * .032, ink)


func _shrine(p: Vector3):
	var dir := -p.normalized()
	var across := dir.cross(UP)
	var pale := Color("98b8ac")
	_stone(p, Vector3(1.64, 1.6, 1.59), SLATE)
	_stone(p + UP * 1.25, Vector3(1.17, 1.4, 1.18), SLATE.lightened(.14))
	_stem(p + UP * 1.64, p + UP * 1.91, 1.28, 1.17, FIRE, 10)
	var head := p + UP * 2.73
	_stone(head, Vector3(1.31, 1.12, 1.25), pale, 9)
	for signum in [-1, 1]:
		var right: Vector3 = across * signum
		var ear := head + right * .46 + UP * .54
		var tip := ear + right * .54 + UP * 1.68
		_stem(ear, tip, .34, .24, pale)
		_stem(ear + dir * .29, tip + dir * .16, .18, .125, HEATHER)
		var eye := head + right * .55 + dir * 1.07
		_stem(eye + right * .2, eye - right * .185, .072, .072, BARK)
		_stone(head + right * .89 + UP * .63, Vector3(.55, .23, .45), LEAF)
	_stone(head + dir * 1.19 - UP * .08, Vector3(.17, .12, .13), BARK)
	var charm := p + dir * 1.26 + UP * 1.66
	_stone(charm, Vector3(.31, .33, .32), GOLD)
	_stem(charm, charm - UP * .78, .1, .19, FIRE)


func _burrow(p: Vector3):
	var dir := -p.normalized()
	var across := dir.cross(UP)
	var mound := Vector3(2.7, 2.06, 2.61)
	_stone(p, mound, BARK, 11)
	_stone(p + UP * .38, mound * .97, HEATHER, 9)
	_stone(p + UP, Vector3(2.27, 1.72, 2.06), TURF, 10)
	_stone(p + UP * 1.84, Vector3(1.83, 1.32, 1.7), LEAF, 9)
	var door := p + dir * 2.41 + UP * .93
	_stem(door - dir * .84, door, 1.53, 1.27, Color("b2693f"), 16)
	_stem(door, door + dir * .18, 1.13, 1.12, BARK, 16)
	_stem(door, door + dir * .2, .99, .97, Color("2a1838"), 16)
	_stem(door, door + dir * .24, .95, .93, Color("16938a"), 16)
	_stem(door, door + dir * .27, .45, .44, Color("ffbe5066"), 10)
	_stone(door + dir * .29 + across * .64 - UP * .14, Vector3.ONE * .099, GOLD)
	for i in [-1, 1]:
		var ear: Vector3 = door + dir * .22 + UP * .92 + across * i * .17
		var tip: Vector3 = ear + UP * .61 + across * i * .24
		_stem(ear, tip, .13, .09, GOLD)
	for axis in [UP, across]:
		_stem(door + dir * .29 + axis * .46, door + dir * .29 - axis * .46, .049, .049, BARK)
	for i in [-1, 1]:
		var q: Vector3 = door + across * i * 1.63 - dir * .7
		_stem(q - UP * 1.12, q + UP * .48, .09, .09, BARK)
		_stem(q, q + UP * .48, .21, .18, Color("ffc45555"))
		_stem(q + UP * .48, q + UP * .68, .29, .03, FIRE)
	var stack := p + across * 1.33
	_stem(stack, stack + UP * 3.01, .52, .36, SLATE)
	_stem(stack + UP * 2.87, stack + UP * 3.22, .49, .56, BARK)
	_stem(stack + UP * 3.22, stack + UP * 3.23, .38, .38, Color("281c3c"))
	_chimney(stack + UP * 3.4)


func _chimney(origin: Vector3):
	var smoke := CPUParticles3D.new()
	smoke.amount = 7
	smoke.lifetime = 3.
	smoke.preprocess = 3.
	smoke.position = origin
	smoke.direction = Vector3(.26, 1., 0)
	smoke.gravity = Vector3(.72, 0, 0)
	smoke.spread = 14.
	smoke.initial_velocity_min = 1.
	smoke.initial_velocity_max = 1.6
	smoke.scale_amount_min = .4
	smoke.scale_amount_max = .87
	smoke.color_ramp = Gradient.new()
	smoke.color_ramp.colors = PackedColorArray([Color("fff1d4dd"), Color("ffd5ed00")])
	var mist := SphereMesh.new()
	mist.rings = 3
	mist.radial_segments = 7
	var paint := StandardMaterial3D.new()
	paint.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	paint.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	paint.vertex_color_use_as_albedo = true
	mist.material = paint
	smoke.mesh = mist
	smoke.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(smoke)


func _path():
	for a in [-PI / 2, -2.4, -.39]:
		var dir := _rad(a)
		var side := dir.cross(UP)
		for i in 9:
			var p := dir * (16.56 - i * .71) + side * sin(i * .91) * .39
			var h := _f(.42, .87) * (1. - i * .052) if a == -PI / 2 else _f(.33, .44)
			var tint := _grass_color(p).lerp(Color("aab494"), .62 - i * .038)
			var crest := _ring(p + UP * .023, Vector3(h, 0, .31), 7, .05, .22)
			_side(_ring(p, Vector3(h + .07, 0, .37), 7), crest, tint.darkened(.31))
			_cap(crest, p + UP * .034, tint)
			for j in 3:
				var pebble := p + _scatter(.98)
				_cap(
					_ring(pebble + UP * .014, Vector3.ONE * _f(.071, .23), 5),
					pebble + UP * .037,
					tint.darkened(.1)
				)


func _garlands():
	for a in [1.1, 1.92]:
		var left := _rad(a - .168) * 18.32
		var right := _rad(a + .168) * 18.32
		for base in [left, right]:
			_stem(base - UP * .42, base + UP * 1.42, .11, .08, BARK)
			_stone(base + UP * 1.42, Vector3(.21, .26, .21), GOLD)
			_stem(base + UP * .78, base + UP * .95, .14, .14, FIRE)
		var prev := left + UP * 1.37
		for i in range(1, 13):
			var t := i / 12.
			var next := left.lerp(right, t) + UP * (1.37 - sin(t * PI) * .39)
			_stem(prev, next, .035, .035, BARK, 4)
			var bot := (prev + next) * .514 - UP * .53
			_tri(next, prev, bot, [Color("ffda6a"), FIRE, Color("fff0c0"), BELL][i % 4])
			prev = next


func _border():
	_burrow(Vector3(0, 0, -19.75))
	_shrine(_rad(-2.4) * 18.36)
	_shrine(_rad(-.39) * 18.36)
	for a in [-3.14, -2.81, -2.69, -2.02, -1.86, -1.27, -.84, -.68, -.13, .27, 2.87]:
		_tree(_rad(a) * 18.73, _f(.89, 1.26), GOLD if a in [-2.81, -1.86, -.84, .27] else FIRE)
	for i in 146:
		var p := _rad(i * TAU / 146) * _f(17.66, 18.19)
		if p.z < 0 and absf(p.x) < 1.9:
			continue
		var h := _f(.27, .94) if p.z > 3 else _f(.44, 1.8)
		_stone(p - UP * .21, Vector3(_f(.64, 1.21), h, _f(.57, 1.08)), SLATE.lerp(HEATHER, rng.randf()))
		var shrub: Color = [Color("db4326"), GOLD, TURF, LEAF, HEATHER][rng.randi_range(0, 4)]
		if i % 2 == 0:
			for j in 4:
				_stone(p + _scatter(.73) + UP * h * .54, Vector3(.52, .44, .52) * _f(.53, 1.13), shrub, 5)
		if i % 3 == 0:
			for j in 5:
				var foot := p * .935 + _scatter(.51)
				var stem := foot + UP * _f(.36, .91)
				var tip := stem + _scatter(.24)
				_stem(foot, stem, .041, .022, LEAF, 4)
				_stem(stem, tip, .023, .02, LEAF, 4)
				_stem(tip, tip - UP * .2, .06, .15, BELL.lightened(_f(.05, .36)), 6)
				_stone(tip - UP * .21, Vector3.ONE * .05, GOLD, 4)


func _sky():
	for i in 7:
		var p := _rad(TAU * i / 7 + .24) * _f(23., 25.) - UP * 4.4
		_stone(p, Vector3(2.31, 2, 1.86), SLATE, 7)
		_stone(p + UP * 1.23, Vector3(2.15, .92, 1.75), HEATHER, 7)
		for j in 5:
			var base := p + UP * 1.35 + _scatter(1.58)
			var scale_factor := _f(.55, 1.24)
			for k in 3:
				var pos := base + UP * scale_factor * .61 * k
				_stem(pos, pos + UP * scale_factor * 1.88, (.91 - k * .17) * scale_factor, .025, TURF, 5)
	for i in 98:
		var p := _rad(i * TAU / 98) * _f(16, 36) - UP * _f(6, 16)
		_stone(p, Vector3(_f(3, 9), _f(1.4, 4), _f(3, 8)), Color("c4b4f0"), 8)


func light(stage: int):
	if light_tween:
		light_tween.kill()
	light_tween = create_tween()
	light_tween.tween_method(_dusk, dusk, [0.0, .28, .59, 1.0][stage], 1.5)


func _dusk(amount: float):
	dusk = amount
	sun.light_color = Color("fff0ca").lerp(Color("ffa48d"), amount)
	sun.light_energy = lerpf(1.34, .62, amount)
	sky.environment.ambient_light_color = Color("bac0fc").lerp(Color("9887f2"), amount)
	for mesh in get_children():
		if mesh is MeshInstance3D:
			mesh.material_override.set_shader_parameter("dusk", amount)
