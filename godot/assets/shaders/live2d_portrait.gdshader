shader_type canvas_item;
render_mode blend_mix;

// Live2D-style 2.5D portrait deformation & PLATiNA :: LAB-inspired studio rim glow.
// Driven by CastPortrait using unified Live2D Cubism parameter semantics.

uniform float time_sec = 0.0;
uniform float breath = 0.0;          // 0.0 .. 1.0 (ParamBreath)
uniform float angle_x = 0.0;         // -1.0 .. 1.0 (normalized ParamAngleX)
uniform float angle_y = 0.0;         // -1.0 .. 1.0 (normalized ParamAngleY)
uniform float angle_z = 0.0;         // -1.0 .. 1.0 (normalized ParamAngleZ)
uniform float body_angle_x = 0.0;    // -1.0 .. 1.0 (normalized ParamBodyAngleX)
uniform float rhythm_sway = 0.0;     // -1.0 .. 1.0 (PLATiNA :: LAB rhythm groove)
uniform float hair_sway = 0.0;       // -1.0 .. 1.0 (secondary physics spring)
uniform float mouth_open = 0.0;      // 0.0 .. 1.0 (ParamMouthOpenY)
uniform float talk_bounce = 0.0;     // 0.0 .. 1.0 (speech energy pulse)
uniform float reaction_pulse = 0.0;  // 0.0 .. 1.0 (tap / emotion / awakening highlight)
uniform vec4 rim_color : source_color = vec4(0.886, 0.737, 1.0, 1.0);
uniform float rim_strength = 0.28;

// The expression and the portrait share one warped UV, even during blinks.
uniform sampler2D expression_sheet : source_color, filter_nearest, repeat_disable;
uniform int face_frame = -1;
// Texture pixels per art pixel. The warp moves whole art pixels, never fractions.
uniform float art_pixel = 4.0;
varying vec4 tint;

void vertex() {
	tint = COLOR; // Fragment COLOR already includes the unwarped texture in Godot 4.
}

vec2 compute_warp(vec2 full_uv) {
	// Anchor feet / lower hem at y = 1.0 so the portrait stays planted on the UI edge.
	float anchor = clamp(1.0 - full_uv.y, 0.0, 1.0);
	float upper_weight = smoothstep(0.18, 0.85, anchor);
	float head_weight = smoothstep(0.52, 0.88, anchor);
	float chest_mask = exp(-pow((full_uv.y - 0.56) / 0.24, 2.0));
	float side_hair_mask = smoothstep(0.10, 0.44, abs(full_uv.x - 0.50)) * smoothstep(0.08, 0.78, anchor);
	float lower_cloth_mask = smoothstep(0.42, 0.92, full_uv.y) * smoothstep(0.08, 0.42, abs(full_uv.x - 0.50));

	vec2 delta = vec2(0.0);

	// 1. Breathing: gentle upper-torso expansion + subtle shoulder lift
	delta.y += breath * (0.0055 * upper_weight + 0.0030 * chest_mask);
	delta.x -= (full_uv.x - 0.50) * breath * 0.010 * chest_mask;

	// 2. 2.5D Head & Body Look-at Parallax (ParamAngleX / Y / Z + ParamBodyAngleX)
	delta.x -= angle_x * (0.011 * head_weight + 0.0045 * upper_weight);
	delta.y -= angle_y * (0.0085 * head_weight + 0.003 * upper_weight);
	delta.x -= body_angle_x * 0.009 * anchor;

	// Subtle Z-tilt around neck/chest pivot (0.50, 0.58)
	vec2 pivot = full_uv - vec2(0.50, 0.58);
	float tilt = angle_z * 0.032 * upper_weight;
	delta.x += pivot.y * tilt;
	delta.y -= pivot.x * tilt * 0.65;

	// 3. PLATiNA :: LAB-style rhythm sway + damped hair/outfit secondary physics
	float wave_hair = sin(time_sec * 2.7 + full_uv.y * 5.2) * 0.0038 + hair_sway * 0.012;
	float wave_cloth = sin(time_sec * 2.1 + full_uv.y * 4.0 + 1.1) * 0.0032 + rhythm_sway * 0.0075;
	delta.x -= wave_hair * side_hair_mask;
	delta.x -= wave_cloth * lower_cloth_mask;
	delta.x -= rhythm_sway * 0.0055 * anchor;

	// 4. Speech lip-sync & energetic talk resonance around jaw/head
	vec2 jaw = (full_uv - vec2(0.38, 0.439)) / vec2(0.049, 0.032);
	delta.y -= mouth_open * 0.012 * jaw.y * exp(-dot(jaw, jaw));
	delta.y += talk_bounce * 0.0042 * head_weight;

	return delta;
}

void fragment() {
	vec2 dot_uv = TEXTURE_PIXEL_SIZE * art_pixel;
	vec2 full_uv = (floor(UV / dot_uv) + 0.5) * dot_uv;
	vec2 warped_uv = full_uv + round(compute_warp(full_uv) / dot_uv) * dot_uv;

	// Keep sampling cleanly inside texture bounds to avoid edge smearing.
	float in_bounds = step(0.0, warped_uv.x) * step(warped_uv.x, 1.0)
		* step(0.0, warped_uv.y) * step(warped_uv.y, 1.0);
	vec4 base = texture(TEXTURE, clamp(warped_uv, vec2(0.001), vec2(0.999))) * in_bounds;
	if (face_frame >= 0) {
		// 3x3 cropped faces from paint-oath.mjs, on the same pixel grid as the bust.
		vec2 local = warped_uv * vec2(900.0, 880.0) - vec2(176.0, 188.0);
		vec2 size = vec2(352.0, 240.0);
		vec2 edge = min(local, size - local);
		if (min(edge.x, edge.y) > 0.5) {
			vec2 cell = vec2(float(face_frame % 3), float(face_frame / 3));
			vec4 face = texture(expression_sheet, (cell + local / size) / 3.0);
			base = face;
		}
	}

	// PLATiNA :: LAB-style crisp silhouette rim-light & subtle sparkle sheen on reactions.
	if (base.a > 0.02 && rim_strength > 0.001) {
		vec2 px = dot_uv;
		float a_l = texture(TEXTURE, clamp(warped_uv + vec2(-px.x, 0.0), vec2(0.0), vec2(1.0))).a;
		float a_r = texture(TEXTURE, clamp(warped_uv + vec2(px.x, 0.0), vec2(0.0), vec2(1.0))).a;
		float a_u = texture(TEXTURE, clamp(warped_uv + vec2(0.0, -px.y), vec2(0.0), vec2(1.0))).a;
		float edge = clamp(1.0 - min(min(a_l, a_r), a_u), 0.0, 1.0);

		float glow_power = rim_strength * (0.55 + 0.45 * sin(time_sec * 2.4)) + reaction_pulse * 0.55;
		base.rgb = mix(base.rgb, base.rgb + rim_color.rgb * 0.85, edge * clamp(glow_power, 0.0, 0.85));

		// Subtle diagonal glossy sweep when tapped or awakened.
		if (reaction_pulse > 0.01) {
			float band = exp(-pow((full_uv.x * 0.8 + full_uv.y * 0.5 - (1.2 - reaction_pulse * 1.4)) / 0.14, 2.0));
			band = floor(band * 3.0 + 0.5) / 3.0;
			base.rgb += rim_color.rgb * band * reaction_pulse * 0.24;
		}
	}

	COLOR = base * tint;
}
