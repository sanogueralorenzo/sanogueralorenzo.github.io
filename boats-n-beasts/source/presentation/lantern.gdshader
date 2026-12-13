shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, shadows_disabled;
uniform float clock;
uniform float night;
instance uniform bool sweep = false;
instance uniform vec3 tint = vec3(1.,.41,.088);
instance uniform float phase = 0.;
void vertex() {
    if (sweep) {
        float t=clock*.54+phase;
        vec2 d=mat2(vec2(cos(t),sin(t)),vec2(-sin(t),cos(t)))*VERTEX.xz;
        VERTEX.xz=d;
    } else {
        MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(INV_VIEW_MATRIX[0].xyz*length(MODEL_MATRIX[0].xyz),0.),vec4(INV_VIEW_MATRIX[1].xyz*length(MODEL_MATRIX[1].xyz),0.),INV_VIEW_MATRIX[2],MODEL_MATRIX[3]);
    }
}
void fragment() {
    float a;
    if (sweep) {
        a=(1.-smoothstep(.05,.53,abs(UV.y-.5)))*(1.-smoothstep(.0,1.,UV.x));
        a*=.06+.36*night;
    } else {
        vec2 p=UV*2.-1.;
        float d=length(p);
        a=pow(max(0.,1.-d),3.)*.89+pow(max(0.,1.-d),12.)*2.;
        a*=(.49+.65*night)*(.88+.12*sin(clock*3.+phase));
    }
    ALBEDO=tint;
    ALPHA=a;
}
