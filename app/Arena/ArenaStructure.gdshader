shader_type spatial;
render_mode unshaded;

varying vec3 face_color;

void vertex() {
    float shade = 0.91 + 0.16 * max(NORMAL.y, 0.0) - 0.21 * max(-NORMAL.y, 0.0)
        - 0.08 * abs(NORMAL.x);
    face_color = COLOR.rgb * shade;
}

void fragment() {
    ALBEDO = face_color;
}
