shader_type canvas_item;

uniform vec4 tint_color : source_color = vec4(0.08, 0.05, 0.14, 0.42);
uniform vec4 warmth_color : source_color = vec4(1.0, 0.88, 0.72, 0.08);
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.58;
uniform float pulse_speed : hint_range(0.0, 4.0) = 0.7;

void fragment() {
    vec2 centered = UV - vec2(0.5);
    float dist = length(centered * vec2(1.18, 1.0));
    float vig = smoothstep(0.28, 0.82, dist) * vignette_strength;
    float breath = 0.92 + 0.08 * sin(TIME * pulse_speed);
    vec3 col = mix(warmth_color.rgb, tint_color.rgb, smoothstep(0.15, 0.75, dist));
    float alpha = clamp(vig * tint_color.a * breath + (1.0 - vig) * warmth_color.a, 0.0, 0.72);
    COLOR = vec4(col, alpha);
}
