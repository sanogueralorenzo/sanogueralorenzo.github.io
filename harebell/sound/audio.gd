extends Node

const TRACKS = [
	preload("res://sound/harebell.ogg"),
	preload("res://sound/hillstep.ogg"),
	preload("res://sound/brambles.ogg"),
	preload("res://sound/nightfall.ogg")
]
const MIX = [[0.39, 0.0, 0.0, 0.0], [0.50, 0.42, 0.0, 0.0], [0.44, 0.36, 0.34, 0.0], [0.24, 0.20, 0.33, 0.46]]
const GAINS = {
	"jump": -22,
	"thump": -11,
	"perfect": -9,
	"hurt": -11,
	"pop": -18,
	"bell": -11,
	"level": -12,
	"select": -15,
	"lose": -13,
	"win": -9,
	"warn": -19,
	"seed": -12,
	"boss": -10,
	"shot": -22
}
const COOLDOWNS = {"pop": 65, "warn": 280, "shot": 130, "seed": 90}
const SCALE = [0, 2, 5, 7, 10, 12]

var score := PackedInt64Array()
var mix := PackedFloat32Array()
var stage := 0
var effects: Dictionary[String, AudioStream] = {}
var ready_at := {}
var voices: AudioStreamPlaybackPolyphonic
var duck := 0.0
var rng := RandomNumberGenerator.new()


func _ready():
	if AudioServer.get_driver_name() == "Dummy" and not OS.has_feature("movie"):
		set_process(false)
		return
	process_mode = Node.PROCESS_MODE_ALWAYS
	var player := AudioStreamPlayer.new()
	var bank := AudioStreamPolyphonic.new()
	bank.polyphony = 24
	player.stream = bank
	add_child(player)
	get_tree().auto_accept_quit = false
	get_window().close_requested.connect(_close.bind(player), CONNECT_ONE_SHOT)
	player.play()
	voices = player.get_stream_playback()
	mix.resize(TRACKS.size())
	for layer in TRACKS:
		layer.loop = true
		score.append(voices.play_stream(layer, 0.0, -80))
	for event in GAINS:
		effects[event] = load("res://sound/%s.ogg" % event)


func set_stage(next: int):
	stage = next


func _process(delta: float):
	duck = maxf(0.0, duck - delta)
	for i in mix.size():
		var target: float = MIX[stage][i] * (1.0 - minf(0.85, duck * 2.0))
		mix[i] = lerpf(mix[i], target, 1.0 - exp(-delta * (12.0 if duck > 0.0 else 3.0)))
		voices.set_stream_volume(score[i], linear_to_db(maxf(0.0001, mix[i])))


func cue(event: String, chain: int = 0):
	if not voices:
		return
	var now := Time.get_ticks_msec()
	if now < ready_at.get(event, 0):
		return
	ready_at[event] = now + COOLDOWNS.get(event, 40)
	var pitch := 1.0
	match event:
		"jump", "thump", "shot":
			pitch = rng.randf_range(0.93, 1.07)
		"pop":
			pitch = rng.randf_range(0.86, 1.23)
		"seed", "perfect":
			pitch = pow(2.0, SCALE[clampi(chain - 1, 0, SCALE.size() - 1)] / 12.0)
		"win", "lose", "boss":
			duck = 2.1
		"level", "bell":
			duck = maxf(duck, 0.55)
	voices.play_stream(effects[event], 0.0, GAINS[event], pitch)


func _close(player: AudioStreamPlayer):
	set_process(false)
	player.stop()
	await get_tree().create_timer(.12).timeout
	get_tree().quit()


func _exit_tree():
	if voices:
		voices.stop()
