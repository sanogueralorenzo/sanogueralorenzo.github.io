#include "sunbreak.gdshaderinc"
uniform float clock;
uniform float night;
uniform float squall;

float water_hash(vec2 p) {
    vec3 t=fract(p.xyx*vec3(.1031,.1030,.0973));
    t+=dot(t,t.yzx+33.33);
    return fract((t.x+t.y)*t.z);
}
float field(vec2 p) {
    vec2 i=floor(p), f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(water_hash(i),water_hash(i+vec2(1,0)),f.x),mix(water_hash(i+vec2(0,1)),water_hash(i+vec2(1)),f.x),f.y);
}
vec2 sea_swell(vec2 p,vec2 flow) {
    return vec2(field(p*.58+flow),field(p*.77-flow));
}
vec3 sea_depth(vec2 p,vec2 swell,float cloud) {
    float depth=field(p*.22+swell*.32+8.3);
    float shoal=smoothstep(.01,.97,.63*depth+.37*cloud);
    vec3 deep=mix(vec3(.038,.26,.47),vec3(.015,.595,.67),shoal);
    deep=mix(deep,mix(vec3(.076,.083,.265),vec3(.106,.37,.60),shoal),night);
    return mix(deep,mix(vec3(.088,.102,.236),vec3(.20,.29,.47),shoal),squall);
}
float sea_light(float cloud,float sunlit,float shafts) {
    return .66+.18*cloud+.19*sunlit+.08*smoothstep(.56,.87,shafts)*(1.-night);
}
