shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
uniform float clock=0.0;
uniform vec3 vessel;
#include "coastal-light.gdshaderinc"
instance uniform float hit = 0.;
instance uniform bool sail_motion=false;
instance uniform float mend_start=-2.;
instance uniform vec2 canvas_wind=vec2(0.);
instance uniform bool ink_trail=false;
instance uniform bool rotor=false;
instance uniform float swimmer=0.;
instance uniform bool kraken=false;
vec3 linear_color(vec3 srgb) { return mix(srgb/12.92,pow((srgb+vec3(.055))/1.055,vec3(2.4)),step(vec3(.04045),srgb)); }
float sail_offset(vec2 p) {
    float v=clamp((p.y-.68)/.72,0.0,1.0);
    float width=mix(.60,.72,v)+.16*sin(v*3.14159265);
    float weight=sin(v*3.14159265)*max(0.0,cos(p.x/width*3.14159265));
    float breeze=.018*sin(clock*1.6)+.004*sin(clock*2.7+p.x*12.0-v*3.0);
    return weight*(breeze-canvas_wind.x*.046-canvas_wind.y*.05);
}
void vertex() {
    if (kraken) {
        float wave=clock*6.+VERTEX.y*1.9+atan(VERTEX.z,VERTEX.x+.0001)*3.;
        float curl=smoothstep(1.36,2.5,length(VERTEX.xz));
        VERTEX.xz+=vec2(sin(wave),cos(wave))*.17*curl;
        VERTEX.y+=sin(wave)*.18*curl;
    }
    if (swimmer>0. && VERTEX.z>0.) {
        float phase=clock*13.+MODEL_MATRIX[0].z*4.-VERTEX.z*5.;
        VERTEX.x+=min(VERTEX.z,.92)*.21*sin(phase);
        if(swimmer>1.) VERTEX.y+=.11*VERTEX.z*cos(phase);
    }
    if (ink_trail) {
        float wave = clock * 5.0 - VERTEX.z * 9.0;
        VERTEX.x += .11 * sin(wave) * VERTEX.z;
        VERTEX.y += .036 * cos(wave) * VERTEX.z;
    }
    if (rotor) {
        float t = clock * (.57+.49*squall);
        mat2 turn = mat2(vec2(cos(t),sin(t)),vec2(-sin(t),cos(t)));
        VERTEX.xy = turn * VERTEX.xy;
        NORMAL.xy = turn * NORMAL.xy;
    }
    pigment_position = VERTEX;
    coast_position = (MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
    vec2 wind_position=coast_position.xz+sea_origin;
    if(COLOR.a>.42 && COLOR.a<.7){
        float gust=sin(clock*1.8+wind_position.x*1.5+wind_position.y*.6)+.28*sin(3.7*clock+VERTEX.y*4.);
        VERTEX.x+=gust*(.021+.025*squall);
        VERTEX.y+=.011*sin(clock*2.1+wind_position.x*3.);
    }
    if (COLOR.a > .73 && COLOR.a < .83 && COLOR.b > .7) {
        float t=fract(clock*1.38+COLOR.r);
        float arc=4.*t*(1.-t);
        if (COLOR.b>.9) {
            VERTEX.y+=COLOR.g*((.36+.32*COLOR.r)*arc-.12);
            VERTEX.z+=COLOR.g*.45*t;
        } else {
            VERTEX.y+=COLOR.g*.052*sin(6.283*t);
        }
    }
    if (COLOR.a > .85 && COLOR.a < .91) {
        float phase_offset = dot(MODEL_MATRIX[3].xz+sea_origin,vec2(4.1,8.)) + floor(VERTEX.y*8.);
        float drift = fract(clock*(.18+squall*.21)+phase_offset+.37*floor(VERTEX.y*8.));
        VERTEX.x += drift*.58;
        VERTEX.y += .21 - drift*.94 + .076*sin(phase_offset+clock*2.);
        VERTEX.z += sin(clock*1.36+phase_offset)*.13;
    }
    if(sail_motion && VERTEX.y>1.45) {
        float reach=VERTEX.x;
        float flutter=clock*6.1-reach*16.+canvas_wind.y*3.;
        VERTEX.y+=reach*(.07*sin(flutter)+.06*sin(clock*2.7));
        VERTEX.z+=reach*(.19*cos(flutter)+.17*canvas_wind.x+.32*canvas_wind.y);
    } else if(sail_motion) {
        float motion=sail_offset(VERTEX.xy);
        float dx=(sail_offset(VERTEX.xy+vec2(.001,0))-motion)/.001;
        float dy=(sail_offset(VERTEX.xy+vec2(0,.001))-motion)/.001;
        VERTEX.z+=motion;
        NORMAL=normalize(vec3(NORMAL.x-NORMAL.z*dx,NORMAL.y-NORMAL.z*dy,NORMAL.z));
    }
}
float sail_ink(vec2 point) {
    vec2 p = (point - vec2(0.0, 1.008)) / vec2(.239, .225);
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
    if(vessel.z>0. && (subject<.5 || kraken) && coast_position.y>(kraken?.05:.23) && abs(INV_VIEW_MATRIX[2].x)<.01) {
        vec2 delta=coast_position.xz-vessel.xy;
        if(delta.y>(kraken?-.22:.48) && abs(delta.x)<1.22) {
            float up=coast_position.y*.704-delta.y*.71;
            float gap=length(vec2(delta.x,1.38*(up-clamp(up,-.04,1.13))));
            float screen=fract(52.982*fract(dot(FRAGCOORD.xy,vec2(.06711,.00584))));
            if(screen>smoothstep(.77,1.22,gap)) discard;
        }
    }
    vec3 shell=COLOR.rgb;
    if (sail_motion) {
        float ink = sail_ink(pigment_position.xy);
        if(canvas_wind.y>0. && shell.g>.61 && shell.b>.48) {
            vec2 cloth = vec2(abs(pigment_position.x),pigment_position.y-.68);
            float hem = 1.-smoothstep(.0,.26,cloth.y-.97*cloth.x);
            float braid = 1.-smoothstep(.008,.028,abs(cloth.y-1.18*cloth.x-.11));
            float lamp = canvas_wind.y*(1.-ink);
            shell = mix(shell,vec3(1.,.57,.09),hem*lamp*.91);
            EMISSION = vec3(1.,.48,.055)*lamp*(.14+.38*hem+.75*braid);
        }
        shell = mix(shell, vec3(.10,.17,.19), ink);
        float age=clock-mend_start;
        if(age<1.) {
            float glow=smoothstep(0.,.16,age)*(1.-smoothstep(.34,1.,age));
            float crest=max(ink,step(1.45,pigment_position.y));
            shell=mix(shell,vec3(.04,.31,.44),glow);
            EMISSION+=glow*mix(vec3(.005,.15,.19),vec3(.17,1.,.81),crest);
        }
    }
    vec3 p = pigment_position;
    vec3 stroke = p + .19*sin(p.zxy*3.6 + sin(p.yzx*5.1));
    float grain = sin(dot(stroke, vec3(5.4,7.1,3.7)) + 1.3*sin(dot(stroke,vec3(6.9,-2.1,4.4))));
    float dry = smoothstep(.13,.78,grain) * (.51 + .49*sin(dot(stroke,vec3(11.0,16.1,-3.2))));
    ALBEDO = linear_color(shell * mix(vec3(.968,.96,.983),vec3(1.053,1.036,1.019),dry));
    if(COLOR.a>.42 && COLOR.a<.7) {
        vec2 leaf=vec2(p.x+.43*p.z,p.z-p.y*.74)*13.;
        vec2 site=fract(leaf)-.5;
        float ridge=1.-smoothstep(.14,.29,abs(site.x*.7+site.y)+.31*abs(site.x));
        float mottling=.5+.5*sin(floor(leaf.x)*2.65+floor(leaf.y)*9.72);
        ALBEDO*=.9+.19*mottling;
        ALBEDO+=vec3(.19,.14,.021)*ridge*step(.61,mottling);
    }
    if (COLOR.a > .73 && COLOR.a < .83) {
        if (COLOR.b>.7) {
            ALBEDO=mix(vec3(.3,.78,.88),vec3(.93,1.,.94),COLOR.r);
        } else if (COLOR.b>.6) {
            vec2 pool=COLOR.rg*2.-1.;
            float distance_from_fall=length((pool+vec2(.39,.04))*vec2(2.1,1.));
            float ripple=sin(14.*distance_from_fall-4.5*clock+.46*sin(19.*pool.y+clock));
            float edge=smoothstep(.71,.98,length(pool)+.04*ripple);
            ALBEDO=mix(vec3(.009,.105,.22),vec3(.024,.74,.68),.23+.072*ripple+.54*edge);
            ALBEDO+=vec3(.31,.48,.42)*smoothstep(.84,.99,ripple)*(1.-smoothstep(.5,2.3,distance_from_fall));
        } else {
            float v=COLOR.g;
            float fall=v-clock*(1.21-COLOR.b);
            float u=COLOR.r+.015*sin(13.*fall+COLOR.r*14.)+.014*sin(6.*v-clock*1.9);
            float flute=sin(25.*u+sin(9.*u))+.5*sin(55.*u-3.*v);
            float streak=sin(18.*fall+3.*sin(29.*u))+flute;
            float foam=max(abs(u-.5)*2.,v)+.03*sin(31.*fall+12.*u);
            float crest=1.-smoothstep(.025,.13,abs(v-.185+.035*flute));
            ALBEDO=mix(vec3(.016,.20,.49),vec3(.09,.73,.78),.18+.62*smoothstep(-.6,.55,flute)+.17*crest);
            float white=max(smoothstep(.89,.98,foam),smoothstep(1.36,1.67,streak));
            ALBEDO=mix(ALBEDO,vec3(.81,1.,.93),max(white,.62*crest));
            ALBEDO=mix(vec3(.014,.38,.43),ALBEDO,smoothstep(.0,.135,v));
        }
        EMISSION=ALBEDO*.31;
    }
    if (COLOR.a > .85 && COLOR.a < .91) EMISSION = linear_color(shell)*(.26+2.3*night);
    if(COLOR.a<.35) EMISSION=linear_color(shell)*(.94+2.6*night);
    if (COLOR.a>.31 && COLOR.a<.35 && COLOR.g>COLOR.r && COLOR.b>COLOR.r) {
        float tide=.5+.5*sin(coast_position.y*1.6-clock*1.3+.55*(coast_position.x+sea_origin.x));
        vec3 prism=mix(vec3(.06,.89,.76),vec3(.57,.27,.95),tide);
        EMISSION=prism*(.36+1.25*pow(tide,4.)+.32*abs(NORMAL.x));
    }
    EMISSION += vec3(1.,.65,.40)*hit;
    ROUGHNESS=1.0; SPECULAR=0.0;
}
