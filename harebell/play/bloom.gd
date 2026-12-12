extends Node3D

var awake := false
var pos: Vector2
var head := Node3D.new()
var petals: Array[MeshInstance3D] = []
var gold := StandardMaterial3D.new()
var root := Node3D.new()


func piece(parent: Node3D, at: Vector3, size: Vector3, color: String, glow := 0.0) -> MeshInstance3D:
	var mesh := SphereMesh.new()
	mesh.radial_segments = 6
	mesh.rings = 2
	mesh.height = 2
	mesh.radius = 1
	var obj := MeshInstance3D.new()
	obj.mesh = mesh
	obj.position = at
	obj.scale = size
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(color)
	mat.emission_enabled = glow > 0
	mat.emission = Color(color)
	mat.emission_energy_multiplier = glow
	obj.material_override = mat
	parent.add_child(obj)
	return obj


func _init(at: Vector2):
	pos = at
	position = Vector3(at.x, 0, at.y)
	gold.albedo_color = Color("ffaf25")
	gold.emission_enabled = true
	gold.emission = Color("ff810b")
	gold.emission_energy_multiplier = 0.68
	add_child(root)
	for i in 9:
		var leaf := Node3D.new()
		root.add_child(leaf)
		leaf.rotation.y = TAU * i / 9
		var blade := piece(
			leaf, Vector3(0, 0.25, 0.62), Vector3(.32, .17, .8), ["129e8e", "48c881", "106766"][i % 3], .13
		)
		blade.rotation.x = -.28 if i % 2 else -.52
	piece(root, Vector3(-.16, .85, 0), Vector3(.115, 1.0, .115), "306452").rotation.z = .22
	piece(root, Vector3(-.08, 1.68, 0), Vector3(.13, .5, .13), "93d946").rotation.z = -1.02
	root.add_child(head)
	head.position = Vector3(.34, 1.99, 0)
	for i in 7:
		var socket := Node3D.new()
		head.add_child(socket)
		socket.rotation.y = TAU * i / 7
		var petal := piece(socket, Vector3(0, -.5, .33), Vector3(.32, .68, .21), ["6651ea", "8875fb"][i % 2], .37)
		petal.rotation.x = -.38
		petals.append(petal)
		var lip := piece(socket, Vector3(0, -.98, .58), Vector3(.32, .34, .15), "beaaff", .42)
		lip.rotation.x = -.95
	piece(head, Vector3.ZERO, Vector3(.26, .18, .26), "b5f150")
	piece(head, Vector3(0, -1.21, 0), Vector3(.23, .3, .23), "ffbb3a", .44)


func wake():
	awake = true
	for obj in petals:
		obj.material_override = gold


func sway(t: float, ready_to_ring: bool):
	head.rotation.x = -.56 + sin(t * 2.2 + pos.x) * .12
	head.rotation.z = .3 + sin(t * 3.0 + pos.y) * (.4 if ready_to_ring else .13)
	root.scale = Vector3.ONE * (.68 if awake else 1.1 if ready_to_ring else .9)
