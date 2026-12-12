extends RefCounted

const PERIOD = 0.84
const DIVE_TIME = 0.095
const EDGE = 16.7
const CREST_START = 0.26
const CREST_END = 0.60
var pos := Vector2.ZERO
var velocity := Vector2.ZERO
var facing := Vector2.DOWN
var phase := 0.0
var height := 0.0
var speed_y := 0.0
var dive := 0.0
var chain := 0
var power := 0
var launch := 0.0
var buffered := false


func crest() -> bool:
	return phase >= CREST_START and phase <= CREST_END


func target() -> Vector2:
	var remaining := dive if dive > 0 else DIVE_TIME
	return (pos + velocity * remaining).limit_length(EDGE) if crest() else pos


func tick(dt: float, stick: Vector2, pressed: bool) -> int:
	velocity = velocity.move_toward(
		stick * (8.0 + minf(chain * 0.42, 2.5)), dt * (57 if stick.is_zero_approx() else 76)
	)
	if stick.length_squared() > 0.02:
		facing = stick.normalized()
	pos = (pos + velocity * dt).limit_length(EDGE)
	if pressed and dive <= 0:
		buffered = true
	if buffered and phase > 0.14 and dive <= 0:
		buffered = false
		power = 2 if crest() else 1
		launch = height
		dive = DIVE_TIME
	var last := height
	if dive > 0:
		dive = maxf(0, dive - dt)
		height = launch * dive / DIVE_TIME
	else:
		phase += dt
		height = 2.25 * 4.0 * (phase / PERIOD) * (1.0 - phase / PERIOD)
	speed_y = (height - last) / dt
	if height <= 0:
		phase = 0
		height = 0
		var result := power
		power = 0
		return result
	return -1
