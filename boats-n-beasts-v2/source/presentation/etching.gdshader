shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform sampler2D depths : hint_depth_texture, repeat_disable, filter_nearest;
uniform sampler2D facets : hint_normal_roughness_texture, repeat_disable, filter_nearest;
void vertex() {
    POSITION = vec4(VERTEX.xy, 1., 1.);
}
void fragment() {
    vec2 uv = SCREEN_UV;
    vec2 px = vec2(1.) / VIEWPORT_SIZE;
    float center = textureLod(depths, uv, 0.).r;
    vec3 normal = textureLod(facets, uv, 0.).xyz * 2. - 1.;
    vec4 view = INV_PROJECTION_MATRIX * vec4(uv * 2. - 1., center, 1.);
    float outline = 0.;
    float bevel = 0.;
    for (int i = 0; i < 4; i++) {
        vec2 dir = i < 2 ? vec2(i == 0 ? 1. : -1., 0.) : vec2(0., i == 2 ? 1. : -1.);
        vec2 at = uv + dir * px;
        vec4 sample_view = INV_PROJECTION_MATRIX * vec4(at * 2. - 1., textureLod(depths, at, 0.).r, 1.);
        float dz = view.z / view.w - sample_view.z / sample_view.w;
        vec3 adjacent = textureLod(facets, at, 0.).xyz * 2. - 1.;
        float bend = dot(normal.xy - adjacent.xy, vec2(-dir.x,dir.y));
        outline = max(outline, smoothstep(.068, .26, dz));
        bevel = max(bevel, smoothstep(.37, .87, bend) * (1. - smoothstep(.02, .085, abs(dz))));
    }
    float height = (INV_VIEW_MATRIX * vec4(view.xyz / view.w, 1.)).y;
    float dry = smoothstep(.035, .105, height);
    vec2 q = uv * (1. - uv);
    float shade = 1. - smoothstep(.0, .05, q.x * q.y);
    float ink = .5 * outline * dry + .23 * shade;
    float key = .08 * bevel * dry * smoothstep(-.06, .79, normal.y - normal.x);
    ALBEDO = mix(vec3(.009, .005, .032), vec3(1., .78, .39), key / max(ink + key, .001));
    ALPHA = ink + key;
}
