shader_type canvas_item;
render_mode unshaded;

uniform float samurai = 0.0;
uniform float echo_age = 4.0;
uniform vec2 echo_origin = vec2(0.5625, 0.895);

void fragment() {
    vec4 scene = texture(TEXTURE, UV);
    vec2 pixel = TEXTURE_PIXEL_SIZE * 2.0;
    vec3 right = texture(TEXTURE, UV + vec2(pixel.x, 0.0)).rgb;
    vec3 below = texture(TEXTURE, UV + vec2(0.0, pixel.y)).rgb;
    float edge = clamp(length(scene.rgb - right) + length(scene.rgb - below), 0.0, 1.0);
    float distance_px = length((UV - echo_origin) * vec2(960.0, 540.0));
    float radius = echo_age * 760.0;
    float front = 1.0 - smoothstep(7.0, 42.0, abs(distance_px - radius));
    float tail = smoothstep(radius - 180.0, radius, distance_px) * (1.0 - step(radius, distance_px));
    float envelope = (1.0 - smoothstep(0.9, 1.45, echo_age));
    vec3 dim = scene.rgb * 0.23;
    vec3 outline = vec3(0.24, 0.67, 0.63) * edge * (front * 1.35 + tail * 0.6) * envelope;
    COLOR = vec4(mix(scene.rgb, dim + outline, samurai), scene.a);
}
