shader_type spatial;
render_mode specular_disabled;

uniform bool field;
uniform float dusk;
uniform bool sky;
varying vec3 at;

void vertex() {
	at = VERTEX;
	float wind = sin(TIME * 2.9 - at.x * 1.9 + at.z) * 0.42 + sin(TIME * 1.36 - at.x * 0.74 - at.z * 1.83) * 0.58;
	if(field){
		VERTEX.x += wind * max(at.y - 0.02, 0.) * 0.42;
	} else if(sky) {
		VERTEX.x += sin(TIME * 0.14 + at.z * 0.5) * 0.64;
	} else {
		VERTEX.x += smoothstep(1.25, 5., at.y) * sin(TIME * 1.81 + at.x * 0.3 + at.z * 0.51) * 0.083;
	}
}

void fragment() {
	vec3 paint = pow(COLOR.rgb, vec3(2.2));
	float day = sin(at.x * 0.51 + at.z * 0.65 - TIME * 0.37) + sin(at.z * 1.39 - at.x * 0.31 - TIME * 0.28) * 0.36;
	if(sky) {
		ALBEDO = vec3(0.);
		float light = clamp(dot(NORMAL,vec3(-.45, .76, .23)), 0., 1.);
		vec3 cloud = mix(vec3(.38,.32,.67), vec3(.84,.75,.98), light * 0.76 + at.y * 0.014);
		EMISSION = mix(vec3(.16,.15,.39) + paint * .34 + light * .08,cloud,smoothstep(.45,.7,COLOR.r)) * mix(vec3(1.), vec3(.23,.18,.47),dusk);
	} else {
		ALBEDO = paint * mix(vec3(.56,.68,.85),vec3(1.06,1.02,.98), smoothstep(-.28,.56,day));
		ALBEDO *= mix(vec3(1.),vec3(.42,.53,.94),dusk);
		EMISSION = paint * (1.0 - COLOR.a) + dusk * vec3(.012,.009,.036);
	}
}
