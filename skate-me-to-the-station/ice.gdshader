shader_type canvas_item;
uniform sampler2D village : source_color, filter_linear;
uniform float night;
uniform float tilt = 0.57;
float hash(vec2 p) {
	vec3 v = fract(p.xyx * vec3(.1031,.1030,.0973));
	v += dot(v, v.yzx+33.33);
	return fract((v.x+v.y)*v.z);
}
float noise(vec2 p){
	vec2 f = fract(p);
	f = f*f*(3.-2.*f);
	vec2 i = floor(p);
	return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+vec2(1,1)),f.x),f.y);
}
void fragment(){
	vec2 p = UV * vec2(3200.,1200.) - vec2(600.,200.);
	float d = p.y - 233.;
	if (d < 0.){
		COLOR = texture(village,(p+vec2(600.,200.))/vec2(3200.,436.));
	} else {
		float z = d/(720.*tilt);
		float drift = noise(p*vec2(.015,.17));
		float scratch = noise(p*vec2(.035,.89));
		float pool = noise(p*vec2(.002,.004));
		float x = p.x + drift*13.+scratch*6.-10.;
		float y = 227.-d*.85 + scratch*11.-drift*8.;
		vec3 mirror = texture(village,(vec2(x,y)+vec2(600.,200.))/vec2(3200.,436.)).rgb;
		vec3 base = mix(vec3(.17,.34,.49),vec3(.32,.60,.67),sin(clamp(z,0.,1.)*3.14)*.87+pool*.2);
		base = mix(base,base*vec3(.59,.65,.88),night);
		float sheen = pow(max(0.,mirror.r-.47),2.) * (1.-smoothstep(.1,.95,z));
		base = mix(base,mirror,.28*(1.-smoothstep(.0,.7,z)));
		base += sheen*vec3(1.,.68,.29)*(.6+drift);
		float beam = max(0.,1.-abs(x-1220.+(drift-.5)*z*140.)/(45.+z*90.));
		base += vec3(1.,.78,.62)*beam*beam*(scratch*.20+.08);
		base += (drift-.5)*.044+(pool-.5)*.09+(scratch-.5)*.032;
		COLOR = vec4(base,1.);
	}
}
