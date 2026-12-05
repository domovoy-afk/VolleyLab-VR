shader_type spatial;
render_mode unshaded;

varying vec2 mesh_position;

void vertex() {
    mesh_position = VERTEX.xy;
}

void fragment() {
    vec2 grid = mesh_position / 0.095;
    vec2 thread = abs(fract(grid + 0.5) - 0.5);
    vec2 antialias = clamp(fwidth(grid), vec2(0.012), vec2(0.25));
    vec2 strands = 1.0 - smoothstep(vec2(0.013), vec2(0.013) + antialias, thread);
    ALBEDO = vec3(0.50, 0.66, 0.76);
    ALPHA = 0.44 * max(strands.x, strands.y);
}
