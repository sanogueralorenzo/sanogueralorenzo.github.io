extends Node3D

const SUN := Color("ffce41")
const ICE := Color("79fff3")
const MILK := Color("fffbd7")
const FIRE := Color("ff5331")
const DARK := Color("2520438f")
var shapes := {}
var paint := {}
var sparks := []
var pollen := []
var waves := []
var motes := []
var glow := OmniLight3D.new()
var clock := 0.0


func lights():
	glow.light_color = SUN
	glow.omni_range = 5
	glow.light_energy = 0
	add_child(glow)
	for i in 90:
		var point := Vector2.from_angle(i * 2.4) * sqrt(i / 90.0) * 17.7
		var obj := grain(point, MILK if i % 2 else SUN)
		obj.scale = Vector3.ONE * .04
		motes.append(obj)


func xyz(p: Vector2, h := .06) -> Vector3:
	return Vector3(p.x, h, p.y)


func material(c: Color):
	if not paint.has(c):
		var mat := StandardMaterial3D.new()
		mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		mat.albedo_color = c
		mat.cull_mode = BaseMaterial3D.CULL_DISABLED
		if c.a < 1:
			mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		paint[c] = mat
	return paint[c]


func make(mesh: Mesh, c: Color, place: Vector3) -> MeshInstance3D:
	var obj := MeshInstance3D.new()
	obj.mesh = mesh
	obj.material_override = material(c)
	obj.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	obj.position = place
	add_child(obj)
	return obj


func band(p: Vector2, radius: float, c: Color, thickness := .06, parts := 1) -> MeshInstance3D:
	var key := Vector2(thickness, parts)
	if not shapes.has(key):
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		for i in 96:
			if parts > 1 and (i * parts) % 96 >= 70:
				continue
			var a := xyz(Vector2.from_angle(TAU * i / 96), 0)
			var b := xyz(Vector2.from_angle(TAU * (i + 1) / 96), 0)
			for point in [a, b, a * (1 - thickness), b, b * (1 - thickness), a * (1 - thickness)]:
				st.add_vertex(point)
		shapes[key] = st.commit()
	var obj := make(shapes[key], c, xyz(p))
	obj.scale = Vector3.ONE * radius
	return obj


func shadow(size: float):
	var obj := band(Vector2.ZERO, size, DARK, 1)
	obj.position.y = .025
	return obj


func grain(p: Vector2, c: Color, h := .6) -> MeshInstance3D:
	if not shapes.has("seed"):
		var seed := SphereMesh.new()
		seed.radius = 1
		seed.height = 2
		seed.radial_segments = 4
		seed.rings = 1
		shapes.seed = seed
	return make(shapes.seed, c, xyz(p, h))


func burst(p: Vector2, c: Color, count: int, force := 1.0, h := .4):
	for i in count:
		var a := Vector2.from_angle(TAU * (i + randf()) / count)
		var obj := grain(p, MILK if i % 4 == 0 else c, h)
		obj.rotation.y = -a.angle()
		var speed := randf_range(2, 6) * force
		sparks.append([obj, xyz(a * speed, randf_range(1, 6)), randf_range(.2, .56), speed * .053])


func ring(p: Vector2, r: float, c: Color, length := .31):
	var obj := band(p, .1, c, .037 if c == SUN else .023)
	if c == SUN:
		glow.position = xyz(p, 1.42)
		glow.light_energy = 2.25
	obj.position.y = .13
	waves.append([obj, r, length, length])


func tick(dt: float, hero: Vector2, stage: int):
	clock += dt
	glow.light_energy = maxf(0, glow.light_energy - dt * 9)
	for i in motes.size():
		var m = motes[i]
		var f := sin(clock * 1.9 + i * 8.17)
		m.position += Vector3(sin(clock + i), 0, cos(clock * .79 + i)) * dt * .44
		m.position.y = .26 + (.5 + .5 * f) * 1.5
		m.scale = Vector3(.056, .12, .056) * (.32 + .23 * stage) * maxf(.01, f)
	for item in pollen.duplicate():
		item[2] -= dt
		var f: float = 1 - item[2] / .52
		item[0].position = xyz(item[1].lerp(hero, f * f), .68 + 1.8 * sin(f * PI))
		item[0].rotation.z = f * PI * 2
		if f >= 1:
			item[0].queue_free()
			pollen.erase(item)
	for i in range(waves.size() - 1, -1, -1):
		var w = waves[i]
		w[2] -= dt
		if w[2] <= 0:
			w[0].queue_free()
			waves.remove_at(i)
		else:
			if w[2] / w[3] < .47:
				w[0].transparency = 1.0 - w[2] / w[3] / .47
			w[0].scale = Vector3.ONE * w[1] * (1.0 - pow(w[2] / w[3], 2))
	for i in range(sparks.size() - 1, -1, -1):
		var s = sparks[i]
		s[2] -= dt
		if s[2] <= 0 or s[0].position.y < 0:
			s[0].queue_free()
			sparks.remove_at(i)
		else:
			s[1].y -= dt * 16
			s[0].position += s[1] * dt
			s[0].scale = Vector3(s[3], .092, .075) * minf(1, s[2] * 5)


func harvest(p: Vector2):
	var obj := grain(p, SUN)
	obj.scale = Vector3(.13, .27, .13)
	pollen.append([obj, p, .52])
