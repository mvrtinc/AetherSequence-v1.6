shader_type canvas_item;

// Пыль в воздухе.
//
// В старой версии это были рисованные точки, которые GDI+ обновляла
// каждый кадр. Тут то же самое, но целиком на видеокарте: сетка из
// ячеек, в каждой одна пылинка на псевдослучайном месте, и она сама
// ползёт вверх, оборачиваясь по высоте.
//
// Пыль видна только там, где есть свет. Иначе в тёмной пещере она
// светилась бы сама по себе и выдавала неосвещённые участки.

render_mode blend_add;

uniform float density : hint_range(2.0, 40.0) = 7.0;
uniform float speed : hint_range(0.0, 0.5) = 0.04;
uniform float light_radius : hint_range(0.05, 1.5) = 0.34;
uniform float intensity : hint_range(0.0, 1.0) = 0.3;
uniform vec2 player_uv = vec2(0.5, 0.5);
uniform vec4 tint : source_color = vec4(1.0, 0.94, 0.82, 1.0);

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	float aspect = SCREEN_PIXEL_SIZE.x / SCREEN_PIXEL_SIZE.y;
	vec2 uv = vec2(UV.x * aspect, UV.y);
	vec2 grid = uv * density;

	// Соседние ячейки нужны, чтобы пылинка на границе сетки не
	// обрезалась: иначе у краёв кадра видны ровные пустые полосы.
	//
	// Яркость накапливается из девяти ячеек, поэтому каждая даёт
	// немного: иначе в местах, где сетка сгущается, поле превращается
	// в ровную сыпь и читается не как воздух, а как битый кадр.
	float a = 0.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 cell = floor(grid) + vec2(float(x), float(y));
			float h = hash(cell);
			float h2 = hash(cell + vec2(17.0, 43.0));

			// Пылинка ползёт вверх и оборачивается, поэтому сверху
			// всегда есть новые, а не вылезают старые. По горизонтали
			// она чуть покачивается - иначе пыль выглядит неподвижной.
			vec2 pos = cell + vec2(
				h + 0.06 * sin(TIME * 0.6 + h2 * 6.28),
				fract(h2 - TIME * speed * (0.4 + h2)));
			float d = length(grid - pos);

			a += smoothstep(0.055, 0.0, d) * (0.25 + 0.75 * h) * 0.12;
		}
	}

	a = clamp(a, 0.0, 1.0);

	float lit = smoothstep(light_radius, light_radius * 0.2,
		length((UV - player_uv) * vec2(aspect, 1.0)));

	COLOR = vec4(tint.rgb, a * lit * intensity);
}
