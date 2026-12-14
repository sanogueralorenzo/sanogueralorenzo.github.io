shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
uniform float clock;
uniform bool tide_song;

float stroke(float x, float width, float aa) {
    return 1.0-smoothstep(width-aa, width+aa, abs(x));
}

void fragment() {
    float age=clamp(UV2.x,0.,1.);
    float force=UV2.y;
    float rush=smoothstep(.75,1.45,force);
    float x=abs(UV.x);
    float d=UV.y;
    float phase=d*2.7-clock*4.2+sign(UV.x)*1.5;
    float taper=1.-smoothstep(.05,1.,age);
    float aa=clamp(fwidth(x)*.72,.006,.06);
    float swing=sin(phase)+.27*sin(phase*1.7+.6);
    float crest=1.+swing*(.009+.014*age);
    float w=(.084+.052*rush)*taper*(1.+.25*sin(phase+.6));
    float lip=stroke(x-crest,w,aa);
    float body=stroke(x-crest+w*1.34,w*2.36,aa);
    float echo=stroke(x-.62-.085*sin(phase*.73),w*.58,aa)*smoothstep(-.75,.6,sin(phase*.77));
    float slash=stroke(x-crest-.16-.07*sin(phase),w*.39,aa)*smoothstep(-.34,.6,cos(phase*.94));
    float glint=stroke(x-.31-.084*sin(phase*.6),w*.34,aa)*smoothstep(-.28,.62,sin(phase*1.3));
    float white=max(lip,max(slash,echo*.76));
    float mist=(.08+.09*rush)*smoothstep(.0,.74,x)*(1.-smoothstep(.8,1.16,x));
    vec3 base=mix(vec3(.018,.56,.79),vec3(.042,.94,1.),rush);
    if (tide_song) {
        float pearl=.5+.5*sin(d*1.7-clock*3.8);
        base=mix(vec3(.13,.89,.96),vec3(.5,.32,1.),pearl);
        mist+=.42*stroke(x-.32-.09*sin(phase),.17,aa)*(.52+.48*pearl);
    }
    ALBEDO=mix(base,vec3(.92,1.,1.),white);
    EMISSION=white*vec3(.11,.32,.4)*(.4+rush);
    ALPHA=max(max(white,body*.66),max(mist,glint*.53))*taper*smoothstep(.025,.57,force)*smoothstep(-.76,-.48,d);
}
