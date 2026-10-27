shader_type canvas_item;

// Виньетка: затемняет углы кадра.
//
// В старой версии это была готовая картинка в bitmap, которую GDI+
// накладывала каждый кадр. Тут то же самое, но считается на видеокарте
// и потому стоит ноль: это один треугольник на весь экран.
//
// Углы уходят в почти чёрный, центр остаётся нетронутым - глаз
// автоматически уводится в центр кадра, и туда же смотрит прицел.

uniform float strength : hint_range(0.0, 1.0) = 0.85;
uniform float inner : hint_range(0.0, 2.0) = 0.55;
uniform float falloff : hint_range(0.5, 4.0) = 2.2;
uniform vec4 color : source_color = vec4(0.02, 0.02, 0.05, 1.0);

void fragment() {
    // Расстояние от центра кадра, приведённое к полуразмеру.
    vec2 centered = UV - vec2(0.5);
    // correct_aspect не даёт виньетке вытянуться на широком мониторе.
    float d = length(centered * vec2(1.0, SCREEN_PIXEL_SIZE.x / SCREEN_PIXEL_SIZE.y));

    float v = smoothstep(inner, inner + falloff, d) * strength;

    COLOR = vec4(color.rgb, clamp(v, 0.0, 1.0) * color.a);
}