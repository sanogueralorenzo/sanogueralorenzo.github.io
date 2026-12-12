shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
float hash(vec2 v){
	vec3 t = fract(v.xyx*.1031);
	t += dot(t,t.yzx+33.33);
	return fract((t.x+t.y)*t.z);
}
void fragment(){
	vec2 p = SCREEN_UV / SCREEN_PIXEL_SIZE;
	vec2 uv = SCREEN_UV + SCREEN_PIXEL_SIZE * (vec2(hash(floor(p*.55)),hash(floor(p*.6)))-.5)*.9;
	vec3 c = texture(screen,uv).rgb;
	c += (hash(floor(p))-.5)*.065 + (hash(floor(p*.45))-.5)*.026;
	c *= 1.025 - .24 * dot(SCREEN_UV-.5,SCREEN_UV-.5);
	COLOR = vec4(c,1.);
}
