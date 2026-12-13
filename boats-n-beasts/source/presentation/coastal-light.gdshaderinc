instance uniform float light_through_surface : hint_range(0.0, 1.0) = 0.0;
uniform float night;
uniform float squall;
varying vec3 pigment_position;
void light() {
    float facing=dot(NORMAL,LIGHT);
    float wrap=smoothstep(-.25,.62,facing);
    float transmission=light_through_surface;
    float sun=max(.74*wrap+.26*max(0.,facing),transmission);
    float shadow=mix(ATTENUATION,1.,transmission);
    vec3 daylight=LIGHT_COLOR/PI;
    vec3 sky=mix(vec3(.45,.48,.73),vec3(.18,.28,.61),night);
    vec3 occlusion=mix(vec3(.22,.23,.43),vec3(.12,.14,.30),night);
    vec3 light=mix(occlusion,mix(sky,daylight,sun),shadow);
    float rim=pow(1.-clamp(abs(dot(NORMAL,VIEW)),0.,1.),3.);
    vec3 sheen=mix(vec3(.72,.46,.19),vec3(.26,.56,.96),night);
    if (LIGHT_IS_DIRECTIONAL) {
        DIFFUSE_LIGHT+=light+sheen*rim*(.3+.9*sun*shadow);
    } else {
        DIFFUSE_LIGHT+=ATTENUATION*daylight*(.2+.8*max(facing,0.))*(.13+.75*night);
    }
}
