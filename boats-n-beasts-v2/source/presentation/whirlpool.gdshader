shader_type spatial;
render_mode unshaded, cull_disabled, depth_prepass_alpha;
#include "ocean.gdshaderinc"
instance uniform float spin;
varying vec2 position;

void vertex() {
    position=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;
}
const float current_twist = 7.0;
float hash(float p) { return fract(sin(p*127.1)*43758.5453); }
// Smooth, unequal bends establish the flow; finer facets remain inside each water mass.
float edge(float t, float seed) {
    float k=floor(t);
    float f=fract(t);
    return mix(hash(k+seed),hash(k+1.0+seed),mix(f,f*f*(3.0-2.0*f),.8));
}
void fragment() {
    float r=length(UV), angle=atan(UV.y,UV.x);
    float turn=angle-clock*spin;
    vec2 p=position+sea_origin;
    vec2 drift=vec2(.045,-.068)*clock;
    vec2 swell=sea_swell(p,drift);
    float cloud=field(p*.148+drift*.56+1.7);
    float shafts=field(vec2(p.x*.72+p.y*.39+drift.x*1.3,p.y*.047));
    float light=sea_light(cloud,sunbreak(p,clock),shafts);
    vec3 ocean=sea_depth(p,swell,cloud)*(light+.09);
    vec3 throat=mix(vec3(.018,.065,.19),ocean,.17);
    vec3 current=mix(vec3(.03,.82,.93),vec3(.07,.54,.82),night)*(.72+.28*light);
    vec3 froth=mix(vec3(.88,1.,1.),vec3(.49,.92,1.),night);
    float wall=smoothstep(.12,.55,r);
    vec3 color=mix(throat,ocean*.94,wall);
    float aa=max(fwidth(r),.003);
    float outer_coverage=0.0;
    float current_coverage=0.0;
    // Broad submerged facets share the spiral direction of the surface strokes.
    // Their slanted boundaries continue through the gaps instead of a flat dark backing.
    float flow=turn+r*current_twist;
    vec2 bed=vec2(cos(flow),sin(flow))*(2.0+r*4.0);
    vec2 bed_cell=floor(bed), bed_local=fract(bed);
    float bed_a=hash(bed_cell.x*13.1+bed_cell.y*27.7);
    float bed_b=hash((bed_cell.x+1.0)*13.1+bed_cell.y*27.7);
    float bed_c=hash(bed_cell.x*13.1+(bed_cell.y+1.0)*27.7);
    float tone=mix(mix(bed_a,bed_b,bed_local.x),bed_c,bed_local.y);
    color=mix(color,mix(ocean*.72,current,tone),smoothstep(.10,.35,r)*.35);
    float inner_wall=smoothstep(.075,.13,r)*(1.0-smoothstep(.22,.38,r));
    color=mix(color,mix(mix(throat,ocean,.55),current*.84,tone),inner_wall*.75);
    // Broad currents descend into the throat; shorter washes scatter across the outer shelf.
    // Dark troughs occupy the same flow as the bright crests, including down the bowl.
    for(int i=0;i<14;i++) {
        float lane=float(i);
        float seed=lane*19.7+4.0;
        float dominant=(i==0 || i==1 || i==4 || i==6) ? 1.0 : 0.0;
        float theta=mod(turn-lane*2.399963,6.2831853);
        bool scattered=i==2 || i==5 || i==7 || i>=8;
        float span=scattered ? .65+hash(seed)*1.15 : 2.2+hash(seed)*1.8;
        float t=theta/span;
        float envelope=clamp(min(t*8.0+.45,(1.0-t)*5.0+.40),0.0,1.0);
        float center=scattered ? .65+hash(seed+5.0)*.30 : .235+mod(lane*3.0,8.0)*.084;
        if(i==0) center=.16;
        center+=(.09+hash(seed+9.0)*.16)*(.5-t)+.09*(edge(theta*1.4,seed)-.5);
        float width=(scattered ? .018+hash(seed+2.0)*.035 : .058+hash(seed+2.0)*.050)*envelope;
        float near_edge=center-width*(.55+edge(theta*1.9,seed+8.0));
        float far_edge=center+width*(.55+edge(theta*1.5,seed+16.0));
        float active=smoothstep(0.0,.18,theta)*(1.0-smoothstep(span-.30,span,theta));
        float breakwater=smoothstep(.28,.38,t)*(1.0-smoothstep(.52,.64,t));
        active*=1.0-breakwater*smoothstep(.58,.78,center)*(scattered ? 0.0 : 1.0);
        float trough=(smoothstep(near_edge-width*.45-aa,near_edge-width*.45+aa,r)
                    -smoothstep(far_edge+aa,far_edge+aa*3.0,r))*active;
        vec3 dark=mix(throat,ocean*.75,hash(seed+6.0));
        color=mix(color,dark,trough*.35*(1.0-smoothstep(.53,.68,r)));
        float softness=width*.12+aa;
        float stroke=(smoothstep(near_edge-softness,near_edge+softness,r)
                     -smoothstep(far_edge-softness,far_edge+softness,r))*active;
        if(scattered) outer_coverage=max(outer_coverage,stroke);
        current_coverage=max(current_coverage,stroke);
        float facet=edge(theta*3.2,seed+31.0);
        vec3 crest_color=mix(current*.8,mix(current,froth,.46),hash(seed+3.0));
        // A shorter slanted light facet sits within the broad stroke; no outline rings.
        float ridge=center+width*(.2+.45*edge(theta*2.0,seed+44.0));
        float highlight=smoothstep(ridge-aa,ridge+aa,r)*smoothstep(.25,.65,facet);
        float core=1.0-smoothstep(.12,.85,abs(r-center)/max(width,.001));
        crest_color=mix(crest_color,mix(current,froth,.74),core*(.22+.40*dominant));
        crest_color=mix(crest_color,froth,highlight*.70);
        // Keep internal shadows gently uneven without sharp, high-contrast folds.
        float slash=center+width*(edge(theta*3.1,seed+55.0)*1.2-.8);
        float shade_softness=width*.18+aa;
        float shade=(1.0-smoothstep(slash-shade_softness,slash+shade_softness,r))*.32;
        crest_color=mix(crest_color,ocean*.8,shade);
        // A handful of slanted patches sit within each smoothly curved water body.
        vec2 tile=vec2(theta*2.2,(r-center)/max(width,.001)*1.2+theta*.55);
        vec2 cell=floor(tile), local=fract(tile);
        float a=hash(cell.x*13.7+cell.y*31.1+seed);
        float b=hash((cell.x+1.0)*13.7+cell.y*31.1+seed);
        float c=hash(cell.x*13.7+(cell.y+1.0)*31.1+seed);
        float d=hash((cell.x+1.0)*13.7+(cell.y+1.0)*31.1+seed);
        float piece=local.x+local.y<1.0 ? a+(b-a)*local.x+(c-a)*local.y
                    : d+(c-d)*(1.0-local.x)+(b-d)*(1.0-local.y);
        vec3 tint=mix(ocean*.69,current,smoothstep(.24,.68,piece));
        crest_color=mix(crest_color,tint,.26+.28*(1.0-smoothstep(.20,.50,piece)));
        float spark=(1.0-smoothstep(width*.045,width*.13,abs(r-ridge)))
                    *smoothstep(.60,.82,edge(theta*4.5,seed+72.0));
        crest_color=mix(crest_color,froth,spark*.68);
        float coverage=scattered ? .68 : 1.0-smoothstep(.67,1.0,r)*.82;
        // Break up the two supporting crests; keep the main mid-bowl crest (4) bright.
        if(i==1 || i==6) {
            float gap=smoothstep(.28,.68,edge(theta*1.65,seed+103.0))
                     *smoothstep(.28,.40,r)*(1.0-smoothstep(.64,.78,r));
            coverage*=1.0-gap*.52;
            crest_color=mix(crest_color,ocean*.85,gap*.25);
        }
        color=mix(color,crest_color,clamp(stroke*(.60+.36*facet+dominant*.10)*coverage,0.0,1.0));
    }
    // Carry a faint broken current through bare shelf patches without repainting existing crests.
    float shelf_band=smoothstep(.52,.64,r)*(1.0-smoothstep(.80,.87,r));
    float ripple=.5+.5*sin(turn*2.0+r*34.0+(tone-.5)*2.2);
    float broken=smoothstep(.22,.65,tone);
    float infill=shelf_band*(1.0-smoothstep(.05,.35,current_coverage))
                 *smoothstep(.38,.88,ripple)*(.32+.35*broken);
    color=mix(color,mix(ocean,current,tone),infill);
    color=mix(throat,color,smoothstep(.045,.11,r));
    color=mix(color,ocean,smoothstep(.56,.86,r)*(1.-outer_coverage));
    float reach=r+.018*sin(angle*5.0+sin(angle*3.0));
    // Remain opaque through Whirlpool3D.WaterCutout (.80); outer gaps reveal the ocean.
    float shelf=mix(1.0,.16+.84*outer_coverage,smoothstep(.80,.88,r));
    float water_alpha=(1.0-smoothstep(.87,1.0,reach))*shelf;
    // Compose the eight wisps around the water sweeps instead of scattering a ring.
    // Angle, length, radius, width: three loose groups beside the outer currents,
    // with short connecting accents and open water between them. All rotate with turn.
    const vec4 foam_layout[8] = vec4[8](
        vec4(.44, .60, .938, .007), vec4(1.04, .27, .917, .004),
        vec4(1.83, .24, .954, .004), vec4(2.69, .64, .938, .007),
        vec4(3.24, .26, .976, .004), vec4(4.22, .56, .944, .007),
        vec4(4.80, .25, .917, .004), vec4(5.67, .28, .950, .004)
    );
    float foam=0.0;
    if(r>.80 && r<1.08) for(int i=0;i<8;i++) {
        float lane=float(i), seed=lane*17.3+9.0;
        vec4 placement=foam_layout[i];
        float theta=mod(turn-placement.x,6.2831853);
        float span=placement.y, u=theta/span;
        // Follow the water's turn + radius * twist curves, with the same inward slope.
        // Including drift and soft edges, foam stays inside the .80–1.08 radius band.
        float arc=placement.z-(theta-span*.5)/current_twist
                 +.008*sin(theta*2.0+seed)+.006*sin(clock*.22+seed);
        float width=placement.w*(.65+.35*sin(clamp(u,0.0,1.0)*3.14159265));
        float stroke=(1.0-smoothstep(width*.15,width*1.35+aa,abs(r-arc)))
                    *smoothstep(0.0,.24,u)*(1.0-smoothstep(.65,1.0,u));
        // Keep the three leading arcs readable; only some shorter accents break.
        float gap_center=.25+.35*hash(seed+6.0);
        float gap=smoothstep(gap_center-.10,gap_center-.03,u)
                 *(1.0-smoothstep(gap_center+.03,gap_center+.11,u));
        stroke*=1.0-gap*(.65+.30*hash(seed+7.0))*step(.5,hash(seed+9.0))*(1.0-step(.5,span));
        float fade=.30+.70*smoothstep(-.6,.8,sin(clock*(.25+.16*hash(seed+8.0))+seed));
        foam=max(foam,stroke*fade*.39);
    }
    float alpha=water_alpha+foam*(1.0-water_alpha);
    vec3 foam_color=mix(current,froth,.52+smoothstep(.72,.93,tone)*.45);
    foam_color=mix(current,foam_color,smoothstep(.86,.99,r));
    color=mix(color,foam_color,foam/max(alpha,.0001));
    ALBEDO=pow(max(color,vec3(0.)),vec3(2.2));
    ALPHA=alpha;
}
