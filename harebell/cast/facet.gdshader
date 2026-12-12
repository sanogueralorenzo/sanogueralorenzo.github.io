shader_type spatial;
render_mode specular_disabled;

instance uniform float flash = 0.0;
instance uniform float charge = 0.0;

void fragment() {
	vec3 paint = COLOR.rgb;
	float hot = COLOR.a;
	float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	ALBEDO = paint * 0.81;
	EMISSION = paint * (hot + 0.14) + (0.05 + hot) * edge * vec3(0.76, 0.54, 0.86);
	EMISSION += vec3(1.0, 0.12, 0.025) * (edge + hot + 0.09) * charge;
	EMISSION += vec3(1.0, 0.85, 0.63) * flash;
}
