shader_type canvas_item;
render_mode blend_mix, unshaded;

// Real Godot 4 gl_compatibility-safe 2D screen-space post-processing shader.
// Reads the rendered framebuffer via hint_screen_texture so Bloom, ACES Filmic
// Tonemapping, Color Grading, Radial RGB Chromatic Aberration, and Vignette
// all visibly execute on both Windows Desktop (EXE) and Android GLES3 (APK).

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;

// Glow, vignette and aberration step in dots this wide (screen pixels). The art itself is never resampled.
uniform float dot_size = 3.0;
uniform int quality_mode = 1; // 0 = Low (single-fetch mobile), 1 = High (full desktop bloom + CA)
uniform float bloom_intensity : hint_range(0.0, 1.5) = 0.38;
uniform float bloom_threshold : hint_range(0.2, 1.2) = 0.76;
uniform float tonemap_blend : hint_range(0.0, 1.0) = 0.65;
uniform float exposure : hint_range(0.5, 1.8) = 1.04;
uniform float contrast : hint_range(0.7, 1.4) = 1.06;
uniform float saturation : hint_range(0.5, 1.5) = 1.08;
uniform float warmth : hint_range(-0.2, 0.2) = 0.03;
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.24;
uniform float vignette_softness : hint_range(0.1, 1.0) = 0.56;

// Dynamic combat / awakening pulse
uniform float pulse_strength : hint_range(0.0, 1.0) = 0.0;
uniform vec4 pulse_color : source_color = vec4(0.886, 0.737, 1.0, 1.0);
uniform float ca_offset : hint_range(0.0, 0.02) = 0.0;

vec3 aces_filmic(vec3 x) {
	const float a = 2.51;
	const float b = 0.03;
	const float c = 2.43;
	const float d = 0.59;
	const float e = 0.14;
	return clamp((x * (a * x + b)) / (x * (c * x + d) + e), vec3(0.0), vec3(1.0));
}

vec3 extract_bright(vec3 col, float threshold) {
	float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
	float knee = 0.18;
	float weight = smoothstep(threshold - knee, threshold + knee, luma);
	return col * weight;
}

void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 cell = SCREEN_PIXEL_SIZE * dot_size;
	vec2 dot_uv = (floor(uv / cell) + 0.5) * cell;
	vec2 centered = dot_uv - vec2(0.5);
	float dist = length(centered * vec2(1.16, 1.0));

	// 1. Base sample (+ true radial RGB chromatic aberration on Desktop impact/awakening pulses)
	vec3 col;
	if (quality_mode >= 1 && ca_offset > 0.0001) {
		vec2 dir = normalize(centered + vec2(0.0001)) * ca_offset * smoothstep(0.12, 0.85, dist);
		dir = round(dir / cell) * cell;
		float r = texture(screen_texture, clamp(uv + dir, vec2(0.001), vec2(0.999))).r;
		float g = texture(screen_texture, uv).g;
		float b = texture(screen_texture, clamp(uv - dir, vec2(0.001), vec2(0.999))).b;
		col = vec3(r, g, b);
	} else {
		col = texture(screen_texture, uv).rgb;
	}

	// 2. True 9-tap dual-ring soft-knee Bloom / Glow (Desktop High mode only)
	if (quality_mode >= 1 && bloom_intensity > 0.001) {
		vec2 px = cell;
		vec3 glow = vec3(0.0);
		// Inner cardinal ring
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(px.x, 0.0), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.16;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(-px.x, 0.0), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.16;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(0.0, px.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.16;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(0.0, -px.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.16;
		// Outer diagonal ring (2x radius for soft cinematic halo)
		vec2 px2 = px * 2.0;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(px2.x, px2.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.09;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(-px2.x, px2.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.09;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(px2.x, -px2.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.09;
		glow += extract_bright(texture(screen_texture, clamp(dot_uv + vec2(-px2.x, -px2.y), vec2(0.001), vec2(0.999))).rgb, bloom_threshold) * 0.09;

		glow = floor(glow * 6.0 + 0.5) / 6.0;

		// Screen blend prevents clipping bright UI/FX into harsh flat white
		vec3 bloom_add = glow * bloom_intensity;
		col = 1.0 - (1.0 - clamp(col, vec3(0.0), vec3(1.0))) * (1.0 - clamp(bloom_add, vec3(0.0), vec3(1.0)));
	}

	// 3. ACES Filmic Tonemapping (blended with linear so pixel-art clarity stays intact)
	vec3 exposed = col * exposure;
	if (tonemap_blend > 0.001) {
		vec3 mapped = aces_filmic(exposed);
		col = mix(clamp(exposed, vec3(0.0), vec3(1.0)), mapped, tonemap_blend);
	} else {
		col = clamp(exposed, vec3(0.0), vec3(1.0));
	}

	// 4. Filmic Color Grading (contrast + luminance-preserving saturation + subtle split-tone)
	col = clamp((col - vec3(0.5)) * contrast + vec3(0.5), vec3(0.0), vec3(1.0));
	float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
	col = clamp(mix(vec3(luma), col, saturation), vec3(0.0), vec3(1.0));
	if (abs(warmth) > 0.001) {
		// Warm highlights, subtle cool shadows
		col += vec3(warmth * luma, warmth * 0.25 * luma, -warmth * (1.0 - luma) * 0.65);
		col = clamp(col, vec3(0.0), vec3(1.0));
	}

	// 5. Cinematic Vignette + Combat / Awakening Edge Wash
	float vig = floor(smoothstep(vignette_softness, 0.94, dist) * 8.0 + 0.5) / 8.0;
	col = mix(col, col * vec3(0.18, 0.16, 0.28), vig * vignette_strength);
	if (pulse_strength > 0.001) {
		col = mix(col, clamp(col + pulse_color.rgb * 0.42, vec3(0.0), vec3(1.0)), vig * pulse_strength * 0.55);
	}

	COLOR = vec4(col, 1.0);
}
