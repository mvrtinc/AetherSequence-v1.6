shader_type canvas_item;
render_mode unshaded;

uniform float menu_time = 0.0;

void fragment() {
    vec2 uv = UV;
    // Дыхание растягивает верх фигуры, но не двигает опору ног на UV.y=0.875.
    float upper = clamp((0.875 - uv.y) / 0.68, 0.0, 1.0);
    uv.y += sin(menu_time * 1.65) * TEXTURE_PIXEL_SIZE.y * 0.9 * upper;
    float cloth = smoothstep(0.28, 0.48, uv.y) * (1.0 - smoothstep(0.73, 0.86, uv.y));
    uv.x += sin(menu_time * 1.4 + uv.y * 17.0) * TEXTURE_PIXEL_SIZE.x * 0.7 * cloth;
    COLOR = texture(TEXTURE, uv);
}
