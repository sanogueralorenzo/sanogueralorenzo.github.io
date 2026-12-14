uniform vec2 sea_origin;
float sunbreak(vec2 position, float time) {
    vec2 p = position + vec2(.19, .07) * time;
    vec2 fold = p + .63*sin(p.yx*1.43 + sin(p*.81));
    float band = sin(dot(fold, vec2(.73,.42))) + .54*cos(dot(fold, vec2(-.43,.81)));
    return smoothstep(-.88,.39,band + .24*sin(2.4*fold.x + fold.y));
}
