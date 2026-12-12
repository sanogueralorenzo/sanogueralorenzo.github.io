extends Node3D


func _ready():
	var meadow := preload("res://world/meadow.gd").new()
	var run := preload("res://play/run.gd").new()
	add_child(meadow)
	run.light_changed.connect(meadow.light)
	add_child(run)
