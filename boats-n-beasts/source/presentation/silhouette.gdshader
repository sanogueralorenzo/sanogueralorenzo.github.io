shader_type spatial;
render_mode unshaded, depth_draw_never, depth_test_disabled, fog_disabled, cull_disabled;
uniform sampler2D depths : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec4 focus;
uniform bool hostile = false;
void fragment() {
    float depth = textureLod(depths,SCREEN_UV,0.).r;
    vec4 hit = INV_PROJECTION_MATRIX*vec4(SCREEN_UV*2.-1.,depth,1.);
    float front = hit.z/hit.w-(VIEW_MATRIX*vec4(focus.xyz,1.)).z;
    float covered = smoothstep(focus.w,focus.w+.28,front)*smoothstep(.12,.35,hit.z/hit.w-VERTEX.z);
    float stripe = smoothstep(.23,.37,fract((FRAGCOORD.x+FRAGCOORD.y)/9.));
    ALBEDO = mix(vec3(.77,.46,.13),vec3(1.,.76,.31),stripe);
    if (hostile) {
        float height = (INV_VIEW_MATRIX * hit).y / hit.w;
        covered = smoothstep(1.2,1.6,height)*smoothstep(1.3,1.8,hit.z/hit.w-VERTEX.z);
        ALBEDO = mix(vec3(.13,.013,.052),vec3(1.,.32,.19),stripe);
    } else if (focus.w < 1.) {
        ALBEDO = mix(vec3(.012,.025,.065),vec3(.22,1.,.88),stripe);
    }
    if (!hostile && focus.w >= 1. && COLOR.a < .3 && COLOR.g > COLOR.r) ALBEDO = vec3(.05,1.,.79);
    ALPHA = covered*.86;
}
