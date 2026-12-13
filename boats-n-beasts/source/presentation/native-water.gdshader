shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
#include "sunbreak.gdshaderinc"
uniform float clock;
uniform float night;
uniform float squall;
uniform int whirlpool_count = 0;
uniform vec4 whirlpools[32];
instance uniform bool reef = false;
varying vec2 position;

float hash(vec2 p) {
    vec3 t=fract(p.xyx*vec3(.1031,.1030,.0973));
    t+=dot(t,t.yzx+33.33);
    return fract((t.x+t.y)*t.z);
}
float field(vec2 p) {
    vec2 i=floor(p), f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+vec2(1)),f.x),f.y);
}
float lace(vec2 p) {
    vec2 i=floor(p), f=fract(p);
    vec2 m=vec2(3);
    for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++) {
        vec2 cell=vec2(float(x),float(y));
        vec2 wobble=vec2(hash(i+cell),hash(i+cell+66.1));
        vec2 d=cell+.5+.37*sin(wobble*6.28+clock*.73)-f;
        float r=dot(d,d);
        m=vec2(min(m.x,r),min(m.y,max(m.x,r)));
    }
    return 1.-smoothstep(.003,.075,m.y-m.x);
}
void vertex() {
    position=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;
}
void fragment() {
    for(int i=0;i<whirlpool_count;i++) {
        if(distance(position,whirlpools[i].xy)<whirlpools[i].z)discard;
    }
    vec2 p=position;
    float t=clock;
    vec2 flow = vec2(.045,-.068)*t;
    vec2 swell=vec2(field(p*.58+flow),field(p*.77-flow));
    vec2 wind=p+(.15+ .07*squall)*swell;
    float cloud=field(p*.148+flow*.56+1.7);
    float depth=field(p*.22+swell*.32+8.3);
    float shoal=smoothstep(.01,.97,.63*depth+.37*cloud);
    float distance_out = reef ? UV.x : 1.;
    float wash = reef ? (1.-smoothstep(.02,.90,distance_out+.18*(swell.x-.5))) : 0.;
    vec2 brush=vec2(wind.x-.6*wind.y,wind.y+.24*wind.x);
    float streak=field(brush*vec2(1.2,7.3)+flow*2.);
    float wave=field(brush*vec2(.56,2.83)-flow);
    float shafts = field(vec2(p.x*.72+p.y*.39+flow.x*1.3,p.y*.047));
    float sunlit = sunbreak(p,t);
    float daylight=.66+.18*cloud+.19*sunlit+.08*smoothstep(.56,.87,shafts)*(1.-night);
    vec3 deep=mix(vec3(.038,.26,.47),vec3(.015,.595,.67),shoal);
    vec3 middle=vec3(.05,.83,.76);
    vec3 rim=vec3(.70,1.,.79);
    deep=mix(deep,mix(vec3(.076,.083,.265),vec3(.106,.37,.60),shoal),night);
    middle=mix(middle,vec3(.08,.73,.82),night);
    rim=mix(rim,vec3(.49,1.,.98),night);
    deep=mix(deep,mix(vec3(.088,.102,.236),vec3(.20,.29,.47),shoal),squall);
    middle=mix(middle,vec3(.39,.50,.78),squall);
    vec3 sea=mix(deep,middle,smoothstep(.0,.78,wash));
    sea=mix(sea,rim,smoothstep(.65,1.,wash)*.76);
    sea*=daylight+.06*streak+.115*wave;
    float sheet = field(brush * vec2(.39, 1.24) - flow * .74 + swell * .53);
    float facet = smoothstep(.43,.46, sheet + streak*.24) + .62*smoothstep(.66,.69,sheet + wave*.18);
    sea *= .9 + .09*facet;
    vec3 sky = mix(vec3(.1,.65,.72),vec3(.46,.24,.61),night);
    float reflection = smoothstep(.52,.98,shafts) * smoothstep(.35,.71,cloud);
    sea = mix(sea,sky,reflection*.37);
    float light=0.;
    if (reef) {
        float cells=lace(p*2.5+swell*1.38);
        float shelf=field(p*3.4+swell*.42);
        float reef_shadow=smoothstep(.53,.67,shelf*.61+field(p*1.3)*.39);
        sea*=1.-.23*reef_shadow*sin(3.14*wash);
        light+=cells*wash*(.11+.095*wave);
        float d=UV.y+.047*sin(p.x*6.+p.y*5.+clock)+.11*(streak-.5)+.1*(swell.x-.5);
        float foam=1.-smoothstep(.008,.055,abs(d-.072-.049*sin(t*2.+swell.y*5.)));
        float breaking=1.-smoothstep(.01,.039,abs(d-.31-.1*sin(t*1.4+swell.x*7.)));
        light+=wash*(foam+breaking*smoothstep(.25,.65,wave)+.52*cells*(1.-smoothstep(.03,.28,d)));
    }
    float crest=smoothstep(.734,.78,streak*.64+wave*.36);
    float edge = abs(fract(brush.y*1.69+.86*wave+t*.22)-.5);
    float chop=(1.-smoothstep(.004,.043,edge))*smoothstep(.59,.79,streak);
    if (PROJECTION_MATRIX[3][3]==0.) chop*=1.-smoothstep(17.,38.,-VERTEX.z);
    light+=crest*(.105+.13*squall)+chop*(.21+.31*squall);
    float whitecap = smoothstep(.49,.70,wave)*smoothstep(.58,.84,streak);
    light+=squall*whitecap*.19;
    vec2 tile=vec2(wind.x*1.42,wind.y*3.5);
    vec2 cell=floor(tile);
    float seed=hash(cell);
    vec2 q=fract(tile)-.5;
    q.y+=.12*sin(q.x*5.+10.*seed+t);
    float spark=pow(max(0.,sin(t*2.8+seed*99.)),6.);
    float shine=(1.-smoothstep(.015,.07,abs(q.y)+abs(q.x)*.19))*(.04+spark)*smoothstep(.62,.97,seed);
    vec3 gleam=mix(vec3(1.,.97,.70),vec3(.45,.84,1.),night);
    float glint = smoothstep(.68,.76,streak)*smoothstep(.57,.76,wave);
    shine += glint * (reflection+.052) * (.42+.20*sin(t*2.7+wind.x*4.));
    light*=1.-.26*squall;
    sea=mix(sea,mix(vec3(.98,1.,.91),vec3(.68,1.,1.),night),clamp(light,0.,1.));
    if (PROJECTION_MATRIX[3][3]==0.) {
        float reach=smoothstep(22.,59.,-VERTEX.z);
        float mist=smoothstep(32.,66.,-VERTEX.z);
        vec3 air=mix(vec3(.58,.87,.89),vec3(.52,.43,.74),night);
        vec3 dawn=mix(vec3(1.,.83,.52),vec3(.75,.68,1.),night);
        float ripple=field(vec2(VERTEX.x*.67,-VERTEX.z*2.18)+vec2(wave,t*.58));
        float lane=1.-smoothstep(.0,.23,abs(SCREEN_UV.x-.27+(ripple-.5)*.10));
        sea=mix(sea,air,reach*(.22+.54*mist));
        shine*=1.-smoothstep(17.,38.,-VERTEX.z);
        sea=mix(sea,dawn,lane*reach*(.18+.63*smoothstep(.48,.79,ripple)));
    } else {
        float survey = 1.-smoothstep(.032,.055,abs(PROJECTION_MATRIX[1][1]));
        if (survey>0.) {
            float tide=field(p*.046+flow*.24+swell*.025);
            vec3 ink=mix(vec3(.035,.31,.43),vec3(.061,.116,.27),night);
            vec3 current=mix(vec3(.07,.57,.63),vec3(.11,.33,.51),night);
            float bank=smoothstep(.17,.83,tide+.08*(cloud-.5));
            sea=mix(sea,mix(ink,current,bank),survey*.78*(1.-wash));
            shine*=1.-survey*.94;
        }
    }
    ALBEDO=pow(max(sea,vec3(.0)),vec3(2.2));
    EMISSION=gleam*shine*(.18+cloud*1.12)*(.25+.75*sunlit)+.07*night*light*middle;
}
void light() {
    if (LIGHT_IS_DIRECTIONAL) {
        DIFFUSE_LIGHT+=mix(vec3(.37,.55,.69),vec3(1.),ATTENUATION);
    } else {
        float flecks=field(position*vec2(4.,26.)+clock*.57);
        SPECULAR_LIGHT+=ATTENUATION*LIGHT_COLOR*(.013+.12*night)*smoothstep(.17,.81,flecks);
    }
}
