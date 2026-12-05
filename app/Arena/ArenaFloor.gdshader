shader_type spatial;
render_mode unshaded;

varying vec2 court_position;

float hash_cell(vec2 cell) {
    return fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453);
}

void vertex() {
    court_position = VERTEX.xz;
}

void fragment() {
    vec2 p = court_position + vec2(0.0, 1.15);
    vec2 board = p / vec2(0.16, 1.85);
    board.y += mod(floor(board.x), 5.0) * 0.21;
    vec2 grain = fract(board);
    float variation = hash_cell(floor(board));
    float detail = 1.0 - smoothstep(0.06, 0.65, fwidth(board.x));
    float seam = min(min(grain.x, 1.0 - grain.x), min(grain.y, 1.0 - grain.y));
    float joint = 1.0 - smoothstep(0.009, 0.025 + fwidth(board.x), seam);
    float fiber = sin(p.x * 540.0 + sin(p.y * 1.6) * 1.3);
    vec3 maple = mix(vec3(0.61, 0.37, 0.20), vec3(0.83, 0.58, 0.34), variation);
    maple += (fiber * 0.012 - joint * 0.08) * detail;

    // Regulation-size lines on the floor, measured to the outside edge.
    float width = abs(p.x);
    float depth = abs(p.y);
    float aa = clamp(max(fwidth(p.x), fwidth(p.y)) * 0.6, 0.002, 0.08);
    float edge = max(width - 4.5, depth - 9.0);
    float inside = 1.0 - smoothstep(-aa, aa, edge);
    float boundary = inside * smoothstep(-0.05 - aa, -0.05 + aa, edge);
    float attacks = 1.0 - smoothstep(0.025 - aa, 0.025 + aa, abs(depth - 2.975));
    float center = 1.0 - smoothstep(0.025 - aa, 0.025 + aa, depth);
    float marking = max(boundary, max(attacks, center) * inside);
    float extension = width - 4.5;
    float dash_center = abs(mod(extension, 0.35) - 0.275);
    float attack_dashes = 1.0 - smoothstep(-aa, aa,
        max(dash_center - 0.075, max(-extension, extension - 1.75)));
    float service = 1.0 - smoothstep(-aa, aa,
        max(abs(width - 4.475) - 0.025, abs(depth - 9.275) - 0.075));
    marking = max(marking, max(attacks * attack_dashes, service));

    float runout = 1.0 - smoothstep(-aa, aa, max(width - 7.5, depth - 12.0));
    vec3 apron = mix(vec3(0.07, 0.10, 0.15), vec3(0.085, 0.205, 0.29), runout);
    vec3 floor_color = mix(apron, maple, inside);
    float wall_shade = 1.0 - smoothstep(6.5, 14.0, width) * 0.23;
    float wash = exp(-width * width * 0.052) * (0.73 + 0.27 * cos(p.y * 0.66));
    float lights = 0.89 + 0.23 * wash;
    float side_light = (1.0 - inside) * exp(-abs(width - 7.18) * 3.5) * (1.0 - smoothstep(11.5, 12.0, depth));
    float apron_pinstripe = 1.0 - smoothstep(0.017, 0.017 + aa, abs(max(width - 7.18, depth - 11.85)));
    floor_color += vec3(0.02, 0.28, 0.37) * (side_light * 0.38 + apron_pinstripe * 0.52);
    ALBEDO = mix(floor_color * wall_shade * lights, vec3(0.98, 0.96, 0.91), marking);
}
