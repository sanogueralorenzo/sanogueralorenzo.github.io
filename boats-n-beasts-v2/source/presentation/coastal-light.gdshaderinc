instance uniform float light_through_surface : hint_range(0.0, 1.0) = 0.0;
#include "sunbreak.gdshaderinc"
instance uniform float subject = 0.;
uniform float night;
uniform float squall;
varying vec3 pigment_position;
varying vec3 coast_position;
void light() {
    float facing=dot(NORMAL,LIGHT);
    float wrap=.67*smoothstep(.12,.28,facing)+.33*smoothstep(.49,.69,facing);
    float transmission=light_through_surface;
    float sun=max(.74*wrap+.26*max(0.,facing),transmission);
    float shadow=mix(ATTENUATION,1.,transmission);
    vec3 daylight=LIGHT_COLOR/PI;
    vec3 sky=mix(vec3(.31,.38,.68),vec3(.17,.25,.58),night);
    vec3 occlusion=mix(vec3(.19,.17,.41),vec3(.11,.09,.28),night);
    vec3 light=mix(occlusion,mix(sky,daylight,sun),shadow);
    float sunlit = mix(sunbreak(coast_position.xz+sea_origin, clock), 1., subject);
    light *= mix(vec3(.51,.63,.91),vec3(1.11,1.045,.97),sunlit);
    float rim=pow(1.-clamp(abs(dot(NORMAL,VIEW)),0.,1.),3.);
    vec3 sheen=mix(vec3(.72,.46,.19),vec3(.26,.56,.96),night);
    if (LIGHT_IS_DIRECTIONAL) {
        SPECULAR_LIGHT += subject * vec3(1.,.74,.37) * rim * .43;
        DIFFUSE_LIGHT+=light+sheen*rim*(.3+.9*sun*shadow);
    } else {
        DIFFUSE_LIGHT+=ATTENUATION*daylight*(.2+.8*max(facing,0.))*(.13+.75*night);
    }
}
