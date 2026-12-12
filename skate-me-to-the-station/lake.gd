extends Node2D

const Village = preload("res://village.gd")
const Tram = preload("res://tram.gd")
const tilt = 0.57
var tram = Tram.new()
var view = SubViewport.new()
var village = Village.new()
var lake = ColorRect.new()


func setup():
	view.size = Vector2i(3200, 436)
	view.disable_3d = true
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	add_child(view)
	view.add_child(village)
	village.position = Vector2(600, 200)
	lake.position = Vector2(-600, -200)
	lake.size = Vector2(3200, 1200)
	lake.material = ShaderMaterial.new()
	lake.material.shader = preload("res://ice.gdshader")
	lake.material.set_shader_parameter("village", view.get_texture())
	lake.material.set_shader_parameter("tilt", tilt)
	add_child(lake)
	lake.z_index = -2
	add_child(tram)
	tram.z_index = -1
	tram.position = Vector2(1055, 184)


func layer(node):
	var flat = SubViewport.new()
	flat.size = Vector2i(3200, 704)
	flat.disable_3d = true
	flat.transparent_bg = true
	flat.render_target_update_mode = SubViewport.UPDATE_ONCE
	add_child(flat)
	flat.add_child(node)
	node.position.x += 600
	var surface = Sprite2D.new()
	surface.texture = flat.get_texture()
	surface.centered = false
	surface.position.x = -600
	add_child(surface)


func dusk(value):
	village.night = value
	village.queue_redraw()
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	lake.material.set_shader_parameter("night", value)


func at(p: Vector2) -> Vector2:
	return p * Vector2(1, tilt) + Vector2(0, 233)
