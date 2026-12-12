extends Node

const CUES = {
	"loop": preload("res://audio/loop.wav"),
	"invite": preload("res://audio/invite.wav"),
	"combo": preload("res://audio/combo.wav"),
	"pick": preload("res://audio/pick.wav"),
	"bell": preload("res://audio/bell.wav"),
	"miss": preload("res://audio/miss.wav"),
	"train": preload("res://audio/train.wav"),
	"win": preload("res://audio/win.wav"),
	"talk": preload("res://audio/talk.wav"),
	"start": preload("res://audio/start.wav")
}
const SCALE = [0, 2, 4, 7, 9, 12]

var trio: AudioStreamPlayer
var strings: AudioStreamPlayer
var weather: AudioStreamPlayer
var blades: AudioStreamPlayer
var edge: AudioStreamPlayer
var chimes: AudioStreamPlayer
var voices: AudioStreamPlaybackPolyphonic
var quiet := false
var duck := 0.0


func _ready() -> void:
	trio = _play(preload("res://audio/on_the_ice.ogg"))
	strings = _play(preload("res://audio/in_company.ogg"))
	weather = _play(preload("res://audio/weather.ogg"))
	blades = _play(preload("res://audio/blades.ogg"))
	edge = _play(preload("res://audio/edge.ogg"))
	chimes = _play(AudioStreamPolyphonic.new())
	voices = chimes.get_stream_playback()


func _play(stream: AudioStream) -> AudioStreamPlayer:
	var player := AudioStreamPlayer.new()
	player.stream = stream
	player.volume_linear = 0.0
	add_child(player)
	player.play()
	return player


func _fade(player: AudioStreamPlayer, gain: float, rate: float) -> void:
	var target := 0.0 if quiet else gain
	var speed := 32.0 if quiet else rate
	player.volume_linear = lerpf(player.volume_linear, target, 1.0 - exp(-speed * get_process_delta_time()))


func mix(intensity: float, speed: float, carve: float, muted: bool) -> void:
	quiet = muted
	duck = move_toward(duck, 0.0, get_process_delta_time() * 0.55)
	var music := (0.43 + 0.12 * intensity) * (1.0 - duck)
	_fade(trio, music, 3.5)
	_fade(strings, music * smoothstep(0.18, 1.0, intensity) * 0.69, 1.5)
	_fade(weather, 0.052 - intensity * 0.022, 1.7)
	_fade(blades, speed * 0.066, 11.0)
	_fade(edge, carve * speed * 0.086, 17.0)
	_fade(chimes, 0.39, 34.0)
	blades.pitch_scale = 0.67 + 0.53 * speed
	edge.pitch_scale = 0.78 + 0.23 * carve + 0.14 * speed


func cue(event: String, chain: int = 0) -> void:
	if quiet:
		return
	var pitch := 1.0
	var db := 0.0
	match event:
		"invite":
			pitch = pow(2.0, SCALE[clampi(chain - 1, 0, SCALE.size() - 1)] / 12.0)
		"combo", "loop":
			db = -4.0
		"train", "win":
			duck = 0.66
	voices.play_stream(CUES[event], db, pitch)
