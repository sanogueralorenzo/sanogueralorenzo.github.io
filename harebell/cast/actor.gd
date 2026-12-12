extends Node3D

const Sculpt := preload("res://cast/sculpt.gd")
const Facet := preload("res://cast/facet.gdshader")
const INK := "241933"
const PLUM := "482b5e"
const LILAC := "755193"
const EMBER := "ff364c"
const GLOW := "ffac48"
const BONE := "ffdcaa"
const IVORY := "fffbeb"
const HONEY := "ffb01d"
const SILK := "ef2514"
const SIDES := [-1.0, 1.0]

static var meshes := {}
static var material: ShaderMaterial

var kind: String
var body: MeshInstance3D
var head: MeshInstance3D
var eyes: MeshInstance3D
var limbs: Array[MeshInstance3D]
var tails: Array[MeshInstance3D]
var pieces: Array[MeshInstance3D]
var phase := 0.0
var last_time := -1.0
var last_flash := 0.0
var last_charge := 0.0
var turn := 0.0
var trail := 0.0


func _part(parent: Node3D, shape: Callable, pivot := Vector3.ZERO) -> MeshInstance3D:
	var key := shape.get_method()
	if not meshes.has(key):
		var clay := Sculpt.new()
		shape.call(clay)
		var mesh := clay.finish()
		mesh.surface_set_material(0, material)
		meshes[key] = mesh
	var part := MeshInstance3D.new()
	part.mesh = meshes[key]
	part.position = pivot
	parent.add_child(part)
	pieces.append(part)
	return part


func _init(species: String):
	kind = species
	phase = fmod(float(get_instance_id()), TAU)
	if not material:
		material = ShaderMaterial.new()
		material.shader = Facet
	match kind:
		"pip":
			body = _part(self, _hare)
			head = _part(body, _face, Vector3(0, 0.97, 0.12))
			eyes = _part(head, _eyes)
			for s in SIDES:
				limbs.append(_part(head, _ear, Vector3(s * 0.21, 0.3, -0.11)))
			var knot := _part(body, _scarf, Vector3(0, 0.74, -0.27))
			tails.append(knot)
			tails.append(_part(knot, _scarf_tip, Vector3(0, 0, -0.72)))
		"mite":
			body = _part(self, _soot)
		"ram":
			body = _part(self, _ram)
			head = _part(body, _horns, Vector3(0, 0.74, 0.49))
		"moth":
			body = _part(self, _moth)
			for s in SIDES:
				limbs.append(_part(body, _silk_wing, Vector3(s * 0.12, 0, 0)))
		"owl":
			body = _part(self, _owl)
			head = _part(body, _mask, Vector3(0, 1.38, 0.54))
			for s in SIDES:
				limbs.append(_part(body, _plumes, Vector3(s * 0.74, 1.15, 0)))


func pose(t: float, dir: Vector2, height: float, vertical_speed: float, flash: float, windup: float):
	var delta := t - last_time
	if dir.length_squared() > 0.001:
		var yaw := atan2(dir.x, dir.y)
		if last_time < 0 or delta < 0:
			turn = yaw
			trail = yaw
		turn = lerp_angle(turn, yaw, 1.0 - exp(-clampf(delta, 0, 0.25) * 26.0))
		body.rotation.y = turn
	last_time = t
	if flash != last_flash or windup != last_charge:
		for part in pieces:
			part.set_instance_shader_parameter(&"flash", flash)
			part.set_instance_shader_parameter(&"charge", windup)
		last_charge = windup
		last_flash = flash
	match kind:
		"pip":
			var speed := clampf(vertical_speed / 13.0, -1, 1)
			var air := smoothstep(0.0, 1.4, height)
			var bob := sin(t * 5.0)
			var impact := (1.0 - smoothstep(0.0, 0.54, height)) * absf(speed)
			var squash := 1.0 + air * 0.05 + absf(speed) * 0.15 + bob * 0.025 - impact * 0.39
			body.scale = Vector3(1.0 / sqrt(squash), squash, 1.0 / sqrt(squash))
			body.rotation.x = 0.04 * air + 0.08 * speed
			head.rotation.x = -0.51 * maxf(0, cos(turn)) + 0.076 * bob
			for i in 2:
				limbs[i].rotation.x = -0.22 - 0.41 * cos(turn) - 0.18 * speed + 0.15 * sin(t * 9.0 + i)
				limbs[i].rotation.z = -SIDES[i] * (0.37 + 0.08 * air + 0.17 * impact + 0.1 * sin(t * 5.0 + i))
			eyes.scale.y = 0.1 + 0.9 * smoothstep(0.0, 0.075, absf(fmod(t, 3.73) - 2.91))
			trail = lerp_angle(trail, turn, 1.0 - exp(-maxf(delta, 0) * 12.0))
			var swing := clampf(angle_difference(turn, trail), -1, 1)
			tails[0].rotation.y = 0.72 + 0.21 * sin(t * 8.0) + 0.52 * swing
			tails[0].rotation.x = 0.04 - 0.38 * speed + 0.19 * sin(t * 10.0)
			tails[1].rotation.y = -0.18 + 0.37 * sin(t * 8.0 - 1.0) + 0.64 * swing
			tails[1].rotation.x = 0.24 + 0.33 * sin(t * 10.0 - 1.5)
		"mite":
			var hop := sin(14.0 * t + phase)
			body.position.y = 0.13 * absf(hop)
			body.rotation.z = hop * 0.2
			body.rotation.x = -0.39 + 0.07 * sin(t * 28.0 + phase)
		"ram":
			var gallop := sin(t * 11.0 + phase)
			body.position.y = 0.08 * absf(gallop)
			body.rotation.z = 0.07 * gallop
			head.rotation.x = -0.33 + 0.77 * windup + 0.09 * gallop
			body.scale.y = 1.0 - 0.2 * windup
		"moth":
			body.position.y = 0.88 + 0.15 * sin(6.0 * t + phase) + 0.35 * windup
			body.rotation.x = -0.34
			for i in 2:
				var flap := 0.21 + 0.61 * sin(19.0 * t + phase)
				limbs[i].basis = Basis(Vector3.BACK, lerpf(flap, 1.16, windup)).scaled(Vector3(SIDES[i], 1, 1))
		"owl":
			var beat := sin(t * 4.0)
			body.position.y = 0.34 + 0.21 * beat + windup * 0.3
			head.rotation.x = -0.53 + 0.28 * windup
			head.rotation.z = 0.09 * sin(t * 2.0)
			for i in 2:
				limbs[i].basis = Basis(Vector3.BACK, 0.06 + 0.26 * beat + 0.73 * windup).scaled(
					Vector3(SIDES[i], 1, 1)
				)


func _hare(m: Sculpt):
	m.ball(Vector3(0, 0.46, 0), Vector3(0.43, 0.44, 0.43), "d3691c")
	m.ball(Vector3(0, 0.43, 0.19), Vector3(0.36, 0.34, 0.29), IVORY)
	m.ball(Vector3(0, 0.42, -0.41), Vector3.ONE * 0.24, IVORY)
	for s in SIDES:
		m.ball(Vector3(0.32 * s, 0.27, -0.13), Vector3(0.23, 0.27, 0.25), BONE)
		m.ball(Vector3(0.31 * s, 0.12, 0.08), Vector3(0.2, 0.13, 0.34), IVORY)
		m.ball(Vector3(0.42 * s, 0.48, 0.11), Vector3(0.15, 0.24, 0.16), IVORY, 0, 0.53 * s)
	m.ball(Vector3(0, 0.65, 0), Vector3(0.63, 0.22, 0.57), SILK, 0.27)
	m.ball(Vector3(0, 0.72, 0), Vector3(0.62, 0.18, 0.56), "ff4a12", 0.15, 0.15)
	m.ball(Vector3(0, 0.56, 0.53), Vector3.ONE * 0.2, HONEY, 0.55)
	m.spike(Vector3(0, 0.52, 0.53), Vector3(0, 0.47, 0.53), 0.19, 0.22, "f59413", 0.6)
	m.ball(Vector3(0, 0.49, 0.714), Vector3(0.042, 0.06, 0.028), INK)


func _face(m: Sculpt):
	m.ball(Vector3.ZERO, Vector3(0.58, 0.51, 0.51), IVORY, 0.1, 0, 10)
	for s in SIDES:
		m.ball(Vector3(0.335 * s, -0.075, 0.37), Vector3(0.09, 0.047, 0.035), "ff7953")
		m.ball(Vector3(0.096 * s, -0.104, 0.446), Vector3(0.136, 0.12, 0.093), IVORY, 0.1)
	m.spike(Vector3(0, -0.033, 0.546), Vector3(0, -0.111, 0.551), 0.064, 0.01, "813947")


func _eyes(m: Sculpt):
	for s in SIDES:
		m.ball(Vector3(0.22 * s, 0.04, 0.432), Vector3(0.067, 0.116, 0.053), INK)
		m.ball(Vector3(0.217 * s, 0.09, 0.48), Vector3.ONE * 0.025, IVORY, 1)


func _ear(m: Sculpt):
	m.ball(Vector3(0, 0.55, 0), Vector3(0.218, 0.806, 0.16), IVORY, 0.09)
	m.ball(Vector3(0, 0.57, 0.075), Vector3(0.137, 0.621, 0.117), "ff6e66", 0.16)
	m.leaf(
		Vector3(0, 0.19, -0.139),
		Vector3(0, 1.17, -0.108),
		Vector3.RIGHT * 0.115,
		Vector3.BACK * 0.063,
		"fc8660",
		0.14
	)


func _scarf(m: Sculpt):
	m.spike(Vector3.ZERO, Vector3(0, 0, -0.77), 0.23, 0.186, SILK, 0.31)


func _scarf_tip(m: Sculpt):
	m.spike(Vector3.ZERO, Vector3(0, 0, -0.45), 0.185, 0.158, "ff4316", 0.28)
	m.spike(Vector3(0, 0, -0.45), Vector3(0, 0, -0.54), 0.16, 0.16, HONEY, 0.37)
	for s in SIDES:
		m.spike(Vector3(0.072 * s, 0, -0.52), Vector3(0.19 * s, 0, -1.11), 0.109, 0.01, SILK, 0.36)


func _soot(m: Sculpt):
	m.ball(Vector3(0, 0.42, 0), Vector3(0.52, 0.45, 0.52), INK)
	for s in SIDES:
		m.spike(Vector3(0.24 * s, 0.59, 0), Vector3(0.46 * s, 0.94, -0.33), 0.213, 0.0, PLUM)
		m.spike(Vector3(0.32 * s, 0.42, 0), Vector3(0.69 * s, 0.55, -0.18), 0.183, 0.0, INK)
		m.ball(Vector3(0.24 * s, 0.1, 0.23), Vector3(0.16, 0.12, 0.18), PLUM, 0, 0, 6)
		m.ball(Vector3(0.176 * s, 0.47, 0.444), Vector3(0.149, 0.085, 0.07), EMBER, 1, 0.49 * s, 6)
		m.ball(Vector3(0.152 * s, 0.452, 0.507), Vector3.ONE * 0.051, GLOW, 1, 0, 6)
	m.spike(Vector3(0, 0.63, -0.17), Vector3(0, 0.79, -0.78), 0.22, 0.0, PLUM)
	m.spike(Vector3(0, 0.7, -0.51), Vector3(0, 0.79, -0.78), 0.12, 0.0, EMBER, 1)
	m.leaf(Vector3(0, 0.862, 0), Vector3(0, 0.847, -0.55), Vector3.RIGHT * 0.113, Vector3.UP * 0.10, EMBER, 0.6)


func _ram(m: Sculpt):
	m.ball(Vector3(0, 0.64, -0.09), Vector3(0.74, 0.63, 0.91), PLUM)
	for s in SIDES:
		for j in SIDES:
			m.spike(Vector3(s * 0.4, 0.73, 0.43 * j), Vector3(s * 0.48, 0, 0.5 * j), 0.31, 0.15, INK)
	for i in 3:
		var p := Vector3(0, 1.05 - 0.09 * i, 0.15 - 0.4 * i)
		m.spike(p, p + Vector3(0, 0.41, -0.6), 0.266, 0, EMBER, 0.72)


func _horns(m: Sculpt):
	m.ball(Vector3.ZERO, Vector3(0.61, 0.59, 0.55), INK)
	m.ball(Vector3(0, -0.195, 0.32), Vector3(0.34, 0.31, 0.31), PLUM)
	for s in SIDES:
		var a := Vector3(0.41 * s, 0.19, -0.065)
		var b := Vector3(0.82 * s, 0.37, -0.23)
		var c := Vector3(0.88 * s, 0.15, 0.23)
		m.spike(a, b, 0.27, 0.23, BONE)
		m.ball(b, Vector3.ONE * 0.24, BONE)
		m.spike(b, c, 0.226, 0.175, "ff8b49")
		m.spike(c, Vector3(0.66 * s, 0.31, 0.76), 0.19, 0, EMBER, 0.93)
		m.ball(Vector3(0.26 * s, 0.08, 0.482), Vector3(0.18, 0.079, 0.073), EMBER, 1, 0.43 * s)
	m.leaf(Vector3(0, 0.07, 0.557), Vector3(0, 0.74, 0.26), Vector3.RIGHT * 0.154, Vector3.BACK * 0.14, GLOW, 1)


func _moth(m: Sculpt):
	m.ball(Vector3(0, 0, -0.24), Vector3(0.23, 0.28, 0.52), PLUM)
	m.ball(Vector3(0, 0, 0.16), Vector3(0.34, 0.33, 0.34), INK)
	for s in SIDES:
		m.ball(Vector3(0.15 * s, 0.03, 0.433), Vector3(0.099, 0.14, 0.066), "ff65bf", 1)
		m.spike(Vector3(0.11 * s, 0.2, 0.25), Vector3(0.33 * s, 0.57, 0.45), 0.03, 0.02, BONE)
		m.ball(Vector3(0.33 * s, 0.57, 0.45), Vector3.ONE * 0.069, GLOW, 1)


func _silk_wing(m: Sculpt):
	m.leaf(Vector3.ZERO, Vector3(1.1, 0.11, 0.53), Vector3(0.02, 0, -0.525), Vector3.UP * 0.18, PLUM, 0.22)
	m.leaf(Vector3.ZERO, Vector3(0.78, 0.11, -0.96), Vector3(0.29, 0, 0.11), Vector3.UP * 0.14, "aa328b", 0.32)
	m.leaf(
		Vector3(0.11, 0.07, 0.04),
		Vector3(0.99, 0.17, 0.448),
		Vector3(0.02, 0, -0.346),
		Vector3.UP * 0.15,
		"ed458d",
		0.62
	)
	m.ball(Vector3(0.59, 0.25, 0.244), Vector3(0.158, 0.07, 0.181), INK)
	m.ball(Vector3(0.59, 0.31, 0.244), Vector3(0.078, 0.04, 0.096), BONE, 1)


func _owl(m: Sculpt):
	m.ball(Vector3(0, 1.08, 0), Vector3(1.16, 1.03, 1.22), PLUM, 0, 0, 10)
	for s in SIDES:
		m.ball(Vector3(s * 0.49, 0.32, 0.35), Vector3(0.39, 0.35, 0.45), INK)
		for i in 3:
			var p := Vector3(s * (0.29 + i * 0.21), 0.27, 0.51)
			m.spike(p, p + Vector3(0, -0.22, 0.45), 0.144, 0, HONEY)
	for i in range(-3, 4):
		var p := Vector3(i * 0.224, 1.42, -0.35)
		m.leaf(p, p + Vector3(i * 0.2, -0.93, -1.9 + absi(i) * 0.22), Vector3.RIGHT * 0.39, Vector3.UP * 0.26, INK)


func _mask(m: Sculpt):
	m.ball(Vector3(0, 0, -0.24), Vector3(1.25, 1.17, 1.1), INK, 0, 0, 10)
	m.leaf(Vector3(0, 1.21, 0), Vector3(0, 0.67, -1.35), Vector3.RIGHT * 0.4, Vector3.UP * 0.41, EMBER, 0.76)
	m.leaf(Vector3(0, 1.29, -0.18), Vector3(0, 0.86, -1.09), Vector3.RIGHT * 0.17, Vector3.UP * 0.41, GLOW, 0.74)
	for s in SIDES:
		m.leaf(
			Vector3(0, 0.52, -1.32), Vector3(s * 1.16, 1.19, -0.47), Vector3(0, 0, 0.21), Vector3.UP * 0.34, LILAC
		)
		m.leaf(
			Vector3(0, 0.53, -1.34), Vector3(s * 1.16, 1.19, -0.5), Vector3(0, 0, 0.09), Vector3.UP * 0.38, BONE
		)
		m.spike(Vector3(s * 0.62, 0.49, -0.14), Vector3(s * 1.53, 1.63, -0.61), 0.518, 0, PLUM)
		m.spike(Vector3(s * 0.81, 0.58, -0.18), Vector3(s * 1.6, 1.19, -0.11), 0.32, 0, EMBER, 0.7)
		m.ball(Vector3(0.44 * s, 0.11, 0.47), Vector3(0.742, 0.764, 0.436), BONE)
		m.leaf(
			Vector3(0, -0.24, 0.94),
			Vector3(s * 1.29, 1.12, 0.53),
			Vector3(-s * 0.39, 0.38, 0),
			Vector3.BACK * 0.16,
			IVORY
		)
		m.ball(Vector3(0.467 * s, 0.035, 0.816), Vector3(0.421, 0.376, 0.182), INK, 0, 0.43 * s)
		m.ball(Vector3(0.454 * s, 0, 0.968), Vector3(0.263, 0.205, 0.057), EMBER, 1, 0.45 * s)
		m.ball(Vector3(0.445 * s, 0, 1.021), Vector3(0.082, 0.17, 0.03), GLOW, 1)
		m.spike(Vector3(s * 0.41, 0.185, 1.009), Vector3(s * 1.29, 0.672, 0.99), 0.14, 0, BONE)
		m.leaf(
			Vector3(0.33 * s, -0.17, 0.69),
			Vector3(0.74 * s, -0.978, 0.52),
			Vector3.RIGHT * 0.33,
			Vector3.BACK * 0.138,
			BONE
		)
	m.leaf(Vector3(0, 0.17, 0.97), Vector3(0, 1.18, 0.46), Vector3.RIGHT * 0.26, Vector3.BACK * 0.24, HONEY, 0.74)
	m.spike(Vector3(0, -0.16, 0.96), Vector3(0, -0.74, 1.17), 0.266, 0, HONEY, 0.26)


func _plumes(m: Sculpt):
	m.ball(Vector3(0.27, 0.16, -0.22), Vector3(0.78, 0.53, 0.79), INK)
	for j in 6:
		var root := Vector3(0.25, 0.17, 0.39 - 0.17 * j)
		var end := Vector3(2.1 - 0.13 * j, -0.17 - 0.08 * j, 0.64 - 0.48 * j)
		m.leaf(root, end, Vector3(0.14, 0, -0.427), Vector3.UP * 0.266, PLUM if j % 2 else LILAC)
		m.leaf(root.lerp(end, 0.5), end, Vector3(0.11, 0, -0.268), Vector3.UP * 0.155, EMBER, 0.67)
		m.leaf(
			root + Vector3.UP * 0.24,
			root.lerp(end, 0.78) + Vector3.UP * 0.17,
			Vector3(0.097, 0, -0.29),
			Vector3.UP * 0.132,
			INK
		)
