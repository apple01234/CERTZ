shader_type canvas_item;
render_mode blend_mix, unshaded;

// Lightweight screen-space vignette + reaction tint wash.
// Zero extra SCREEN_TEXTURE samples so it stays fast on Mobile GLES3 as well as Desktop.

uniform float vignette_strength : hint_range(0.0, 1.0) = 0.24;
uniform float vignette_softness : hint_range(0.1, 1.0) = 0.55;
uniform float pulse_strength : hint_range(0.0, 1.0) = 0.0;
uniform vec4 pulse_color : source_color = vec4(0.886, 0.737, 1.0, 1.0);
uniform float ca_intensity : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	vec2 centered = UV - vec2(0.5);
	float dist = length(centered * vec2(1.18, 1.0));
	float vig = smoothstep(vignette_softness, 0.92, dist);

	// Subtle cool-indigo edge vignette + optional awakening/hurt chromatic edge tint
	vec3 vig_rgb = mix(vec3(0.03, 0.025, 0.08), pulse_color.rgb, clamp(pulse_strength * 0.65, 0.0, 0.85));
	float alpha = vig * vignette_strength + pulse_strength * vig * 0.32;

	// Desktop-only subtle red/cyan edge fringe during awakening or heavy hit pulses
	if (ca_intensity > 0.001) {
		float fringe = smoothstep(0.35, 0.88, dist) * ca_intensity;
		vec3 fringe_rgb = mix(vec3(1.0, 0.32, 0.48), vec3(0.45, 0.90, 1.0), smoothstep(-0.4, 0.4, centered.x));
		vig_rgb = mix(vig_rgb, fringe_rgb, clamp(fringe * 0.55, 0.0, 0.7));
		alpha = clamp(alpha + fringe * 0.14, 0.0, 0.72);
	}

	COLOR = vec4(vig_rgb, clamp(alpha, 0.0, 0.68));
}
