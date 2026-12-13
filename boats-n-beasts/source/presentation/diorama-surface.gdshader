shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
#include "coastal-light.gdshaderinc"
uniform float clock=0.0;
instance uniform int creature_kind=0;
instance uniform float creature_scale=1.0;
instance uniform float phase=0.0;
instance uniform float movement_rate=1.0;
instance uniform float swelling=0.0;
instance uniform bool sail_motion=false;
instance uniform bool rotor=false;
vec3 linear_color(vec3 srgb) { return mix(srgb/12.92,pow((srgb+vec3(.055))/1.055,vec3(2.4)),step(vec3(.04045),srgb)); }
float sail_offset(vec2 p) {
    float v=clamp((p.y-.68)/.72,0.0,1.0);
    float width=mix(.60,.72,v)+.16*sin(v*3.14159265);
    float weight=sin(v*3.14159265)*max(0.0,cos(p.x/width*3.14159265));
    return weight*(.018*sin(clock*1.6)+.004*sin(clock*2.7+p.x*12.0-v*3.0));
}
void vertex() {
    if (rotor) {
        float t = clock * (.57+.49*squall);
        mat2 turn = mat2(vec2(cos(t),sin(t)),vec2(-sin(t),cos(t)));
        VERTEX.xy = turn * VERTEX.xy;
        NORMAL.xy = turn * NORMAL.xy;
    }
    pigment_position = VERTEX;
    if(COLOR.a>.42 && COLOR.a<.7){
        vec3 world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
        float gust=sin(clock*1.8+world.x*1.5+world.z*.6)+.28*sin(3.7*clock+VERTEX.y*4.);
        VERTEX.x+=gust*(.021+.025*squall);
        VERTEX.y+=.011*sin(clock*2.1+world.x*3.);
    }
    if (COLOR.a > .85 && COLOR.a < .91) {
        float phase_offset = MODEL_MATRIX[3].x*4.1 + MODEL_MATRIX[3].z*8. + floor(VERTEX.y*8.);
        float drift = fract(clock*(.18+squall*.21)+phase_offset+.37*floor(VERTEX.y*8.));
        VERTEX.x += drift*.58;
        VERTEX.y += .21 - drift*.94 + .076*sin(phase_offset+clock*2.);
        VERTEX.z += sin(clock*1.36+phase_offset)*.13;
    }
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
        shell = mix(shell, vec3(.10,.17,.19), sail_ink(pigment_position.xy));
    }
    vec3 p = pigment_position;
    float grain = sin(dot(p, vec3(5.4,7.1,3.7)) + 1.3*sin(dot(p,vec3(6.9,-2.1,4.4))));
    float dry = smoothstep(.13,.78,grain) * (.51 + .49*sin(dot(p,vec3(11.0,16.1,-3.2))));
    ALBEDO = linear_color(shell * mix(vec3(.985,.975,.982),vec3(1.024,1.018,1.008),dry));
    if(COLOR.a>.42 && COLOR.a<.7) {
        vec2 leaf=vec2(p.x+.43*p.z,p.z-p.y*.74)*13.;
        vec2 site=fract(leaf)-.5;
        float ridge=1.-smoothstep(.14,.29,abs(site.x*.7+site.y)+.31*abs(site.x));
        float mottling=.5+.5*sin(floor(leaf.x)*2.65+floor(leaf.y)*9.72);
        ALBEDO*=.9+.19*mottling;
        ALBEDO+=vec3(.19,.14,.021)*ridge*step(.61,mottling);
    }
    if (COLOR.a > .73 && COLOR.a < .83) {
        float stream = sin(p.y*11.0 + clock*8.0 + sin((p.x+.58*p.z)*28.)*4.);
        ALBEDO += vec3(.34,.52,.62)*smoothstep(.48,.96,stream);
        EMISSION = ALBEDO*.29;
    }
    if (COLOR.a > .85 && COLOR.a < .91) EMISSION = linear_color(shell)*(.26+2.3*night);
    if(COLOR.a<.35) EMISSION=linear_color(shell)*(.94+2.6*night);
    ROUGHNESS=1.0; SPECULAR=0.0;
}
