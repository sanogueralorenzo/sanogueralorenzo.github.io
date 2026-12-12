shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
#include "coastal-light.gdshaderinc"
uniform float clock=0.0;
instance uniform int creature_kind=0;
instance uniform float creature_scale=1.0;
instance uniform float phase=0.0;
instance uniform float movement_rate=1.0;
instance uniform int tint=0;
instance uniform float flash=0.0;
instance uniform float swelling=0.0;
instance uniform bool sail_motion=false;
vec3 linear_color(vec3 srgb) { return mix(srgb/12.92,pow((srgb+vec3(.055))/1.055,vec3(2.4)),step(vec3(.04045),srgb)); }
float sail_offset(vec2 p) {
    float v=clamp((p.y-.68)/.72,0.0,1.0);
    float width=mix(.60,.72,v)+.16*sin(v*3.14159265);
    float weight=sin(v*3.14159265)*max(0.0,cos(p.x/width*3.14159265));
    return weight*(.018*sin(clock*1.6)+.004*sin(clock*2.7+p.x*12.0-v*3.0));
}
void vertex() {
    pigment_position = VERTEX;
    if(sail_motion) {
        float motion=sail_offset(VERTEX.xy);
        float dx=(sail_offset(VERTEX.xy+vec2(.001,0))-motion)/.001;
        float dy=(sail_offset(VERTEX.xy+vec2(0,.001))-motion)/.001;
        VERTEX.z+=motion;
        NORMAL=normalize(vec3(NORMAL.x-NORMAL.z*dx,NORMAL.y-NORMAL.z*dy,NORMAL.z));
    }
    vec3 p=VERTEX/creature_scale;
    float t=clock*movement_rate+phase;
    if(creature_kind==1) {
        float leg=smoothstep(.21,.34,abs(p.x))*(1.0-smoothstep(.20,.26,p.y));
        VERTEX.z+=sin(t*8.0+p.z*27.0+sign(p.x)*1.7)*.022*leg*creature_scale;
        VERTEX.y+=sin(t*8.0+p.z*27.0)*.011*leg*creature_scale;
    } else if(creature_kind==2) {
        VERTEX.z+=sin(t*7.0+p.x*9.0)*smoothstep(.18,.3,abs(p.x))*.024;
    } else if(creature_kind==3) {
        VERTEX.x+=sin(t*3.5+p.z*8.0)*smoothstep(.0,.65,p.z)*.045;
    } else if(creature_kind==4) {
        VERTEX.y+=sin(t*3.8+abs(p.x)*5.0)*smoothstep(.15,.47,abs(p.x))*.055;
    }
}
float sail_ink(vec2 point) {
    vec2 p = (point - vec2(0.0, .925)) / vec2(.174, .165);
    float head = (length((p - vec2(0.0, .28)) / vec2(.53, .48)) - 1.0) * .48;
    float jaw = max(abs(p.x) - .31, abs(p.y + .02) - .24);
    float eyes = (length((vec2(abs(p.x), p.y) - vec2(.22, .26)) / vec2(.125, .145)) - 1.0) * .125;
    float nose = length((p - vec2(0.0, .09)) * vec2(1.0, .85)) - .065;
    float skull = max(min(head, jaw), -min(eyes, nose));
    vec2 bones = vec2(abs(p.x), abs(p.y + .43));
    float shaft = max(abs(bones.y - .57 * bones.x) - .075, bones.x - .75);
    float ends = length((bones - vec2(.77, .43)) * vec2(1.0, .85)) - .145;
    float mark = min(skull, min(shaft, ends));
    float edge = max(fwidth(mark) * .62, .008);
    return 1.0 - smoothstep(-edge, edge, mark);
}
void fragment() {
    vec3 shell=mix(COLOR.rgb,vec3(.94,.25,.14),swelling*.8);
    if (sail_motion) {
        if (tint == 5) {
            float trim = step(.25, abs(pigment_position.x));
            shell = mix(vec3(.11,.19,.29), vec3(.99,.72,.22), max(trim, sail_ink(pigment_position.xy)));
        } else {
            shell = mix(shell, vec3(.10,.17,.19), sail_ink(pigment_position.xy));
        }
    }
    if (tint == 1) shell = mix(shell,vec3(1.0,.74,.14),.78);
    if (tint == 2) shell = mix(shell,vec3(.30,.98,.92),.55);
    if (tint == 3) shell = mix(shell,vec3(.39,.55,.72),.85);
    if (tint == 4) shell *= vec3(1.2,.60,.52);
    shell = mix(shell,vec3(1.0,.95,.80),flash*.65);
    vec3 p = pigment_position;
    float grain = sin(dot(p, vec3(5.4,7.1,3.7)) + 1.3*sin(dot(p,vec3(6.9,-2.1,4.4))));
    float dry = smoothstep(.13,.78,grain) * (.51 + .49*sin(dot(p,vec3(11.0,16.1,-3.2))));
    ALBEDO = linear_color(shell * mix(vec3(.985,.975,.982),vec3(1.024,1.018,1.008),dry));
    ROUGHNESS=1.0; SPECULAR=0.0;
}
