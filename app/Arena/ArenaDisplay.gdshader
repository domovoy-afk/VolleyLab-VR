shader_type spatial;
render_mode unshaded;

void fragment() {
    vec2 p = UV - 0.5;
    float streak = p.x + p.y * 0.60;
    float margin = min(0.5 - abs(p.x), 0.5 - abs(p.y));
    float border = 1.0 - smoothstep(0.008, 0.020, margin);
    vec3 cyan = vec3(0.14, 0.79, 0.87);
    vec3 gold = vec3(1.0, 0.66, 0.29);
    vec3 color = mix(vec3(0.025, 0.06, 0.13), vec3(0.03, 0.24, 0.31),
        exp(-dot(p * vec2(1.9, 0.85), p * vec2(1.9, 0.85)) * 4.0));
    float ribbon = 1.0 - smoothstep(0.026, 0.040, abs(abs(streak) - 0.36));
    float echo = 1.0 - smoothstep(0.005, 0.014, abs(abs(streak) - 0.445));
    float veil = exp(-abs(abs(streak) - 0.36) * 13.0);
    vec3 accent = mix(cyan, gold, smoothstep(-0.02, 0.02, streak));
    ALBEDO = color + accent * (0.28 * ribbon + 0.14 * echo + 0.12 * veil)
        + cyan * 0.32 * border;
}
