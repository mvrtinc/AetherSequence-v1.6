shader_type canvas_item;

// Радиальный градиент для источников света.
//
// В старой версии свет считался в маске 160x90, размывался гауссом
// 1-2-1 и накладывался альфой. Отсюда квадратный свет и отсутствие
// теней вообще. Тут свет - обычная текстура на PointLight2D, а тени
// считает сам Godot по LightOccluder2D.
//
// Текстура света должна быть белой с альфой, затухающей к краю.
// Радиальная форма, мягкое падение, лёгкое уплотнение в центре:
// иначе пятно выглядит как вырезанный из бумаги круг.

uniform float softness : hint_range(0.0, 1.0) = 0.45;
uniform float core : hint_range(0.0, 1.0) = 0.25;
uniform float power : hint_range(0.5, 4.0) = 1.6;

void fragment() {
    // От центра текстуры в координатах 0..1.
    vec2 centered = UV - vec2(0.5);
    float d = length(centered) * 2.0;

    if (d > 1.0) {
        discard;
    }

    // Плавное затухание к краю плюс уплотнение в центре.
    float falloff = pow(clamp(1.0 - d, 0.0, 1.0), power);
    falloff = mix(falloff, 1.0 - d, softness);
    falloff = clamp(falloff + core * pow(clamp(1.0 - d * 2.0, 0.0, 1.0), 2.0), 0.0, 1.0);

    COLOR = vec4(1.0, 1.0, 1.0, falloff);
}