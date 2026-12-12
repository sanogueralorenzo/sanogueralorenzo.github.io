extends RefCounted

signal loop(points: PackedVector2Array)

const START = Vector2(903, 400)
var pos := START
var velocity := Vector2.ZERO
var facing := Vector2.UP
var trail := PackedVector2Array()
var steps := PackedVector2Array()
var curl := 0.0
var turning := 0.0
var radius := 94.0
var boost := 0.0
var length := 1050.0
var distance := 0.0
var center := Vector2.ZERO
var arc := 0.0
var kick := 0.0


func inside(p: Vector2) -> Vector2:
	var axis = Vector2(clampf(p.x, 360, 1640), 360)
	return axis + (p - axis).limit_length(338)


func plan(targets: Array, wide: bool):
	var nearest := INF
	var relative := Vector2.ZERO
	for p in targets:
		var gap: Vector2 = p - pos
		var cost = gap.length() + absf(facing.dot(gap)) * 0.48
		if cost < nearest:
			relative = gap
			nearest = cost
	var reach = 133 if wide else 94
	var dir = facing
	var side = 1.0 if facing.cross(relative) >= 0 else -1.0
	if nearest > 215:
		side = 1.0 if facing.cross(Vector2(1000, 360) - pos) >= 0 else -1.0
	elif relative.length() > 42:
		var tangent = relative.normalized().rotated(-side * PI / 2)
		dir = facing.rotated(clampf(facing.angle_to(tangent), -0.65, 0.65))
	var proposed = pos + dir.rotated(side * PI / 2) * reach
	var axis = Vector2(clampf(proposed.x, 360, 1640), 360)
	var pivot = axis + (proposed - axis).limit_length(336 - reach)
	if pos.distance_to(pivot) < reach * 0.73:
		side = -side
		proposed = pos + dir.rotated(side * PI / 2) * reach
		axis.x = clampf(proposed.x, 360, 1640)
		pivot = axis + (proposed - axis).limit_length(336 - reach)
	return [pivot, side]


func begin(targets: Array, wide: bool):
	var route = plan(targets, wide)
	center = route[0]
	curl = route[1]
	var edge = pos - center
	if edge.length() > 30:
		facing = edge.normalized().rotated(curl * PI / 2)
		radius = edge.length()
	arc = 0


func move(d: float, aim: Vector2, carving: bool, targets: Array, perks: Array):
	var last = pos
	var before = facing
	boost = maxf(0, boost - d)
	kick = maxf(0, kick - d)
	if carving:
		if not curl:
			begin(targets, "Sweep" in perks)
		var angle = curl * d * minf(4.35, 345 / radius)
		arc += absf(angle)
		facing = facing.rotated(angle)
		pos = center + (pos - center).rotated(angle)
		turning = curl
	else:
		if curl and arc > 0.45:
			kick = 0.32
		curl = 0
		if aim.length() > 0.1:
			facing = facing.rotated(clampf(facing.angle_to(aim), -8.7 * d, 8.7 * d))
		var pace = 320.0 if aim.length() > 0.1 else 0.0
		if kick > 0 or boost > 0:
			pace = 435
		var speed = move_toward(velocity.length(), pace, d * (1060 if pace > 0 else 480))
		pos += facing * speed * d
		turning = lerpf(turning, clampf(before.angle_to(facing) / (5 * d), -1, 1), 1 - exp(-14 * d))
	pos = inside(pos)
	velocity = (pos - last) / d
	if last.distance_to(pos) < 0.01:
		return
	if steps.is_empty() or steps[0].distance_to(pos) >= 5:
		steps.insert(0, pos)
		if steps.size() > 225:
			steps.resize(225)
	if trail.is_empty() or trail[-1].distance_to(pos) >= 6:
		for i in range(trail.size() - 12):
			if trail[i].distance_to(pos) < 22:
				var ring = trail.slice(i)
				ring.append(pos)
				if absf(area(ring)) > 2750:
					trail.clear()
					distance = 0
					loop.emit(ring)
					break
		if trail.size():
			distance += trail[-1].distance_to(pos)
		trail.append(pos)
		while distance > length and trail.size() > 1:
			distance -= trail[0].distance_to(trail[1])
			trail.remove_at(0)


func area(ring: PackedVector2Array):
	var total = 0.0
	for i in ring.size():
		total += ring[i].cross(ring[i - 1])
	return total * 0.5
