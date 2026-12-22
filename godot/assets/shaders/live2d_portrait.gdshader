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

// Optional sub-rect mapping so the blink overlay (312x154 at 195,207 on 900x880)
// receives the exact same UV displacement as the full body illustration.
uniform vec2 canvas_uv_offset = vec2(0.0, 0.0);
uniform vec2 canvas_uv_scale = vec2(1.0, 1.0);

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
	float jaw_mask = exp(-pow((full_uv.y - 0.34) / 0.10, 2.0)) * exp(-pow((full_uv.x - 0.50) / 0.16, 2.0));
	delta.y -= mouth_open * 0.0048 * jaw_mask;
	delta.y += talk_bounce * 0.0042 * head_weight;

	return delta;
}

void fragment() {
	vec2 full_uv = canvas_uv_offset + UV * canvas_uv_scale;
	vec2 warp = compute_warp(full_uv);
	vec2 warped_uv = UV + warp / max(canvas_uv_scale, vec2(0.0001));

	// Keep sampling cleanly inside texture bounds to avoid edge smearing.
	float in_bounds = step(0.0, warped_uv.x) * step(warped_uv.x, 1.0)
		* step(0.0, warped_uv.y) * step(warped_uv.y, 1.0);
	vec4 base = texture(TEXTURE, clamp(warped_uv, vec2(0.001), vec2(0.999))) * in_bounds;

	// PLATiNA :: LAB-style crisp silhouette rim-light & subtle sparkle sheen on reactions.
	if (base.a > 0.02 && rim_strength > 0.001) {
		vec2 px = TEXTURE_PIXEL_SIZE * 2.2;
		float a_l = texture(TEXTURE, clamp(warped_uv + vec2(-px.x, 0.0), vec2(0.0), vec2(1.0))).a;
		float a_r = texture(TEXTURE, clamp(warped_uv + vec2(px.x, 0.0), vec2(0.0), vec2(1.0))).a;
		float a_u = texture(TEXTURE, clamp(warped_uv + vec2(0.0, -px.y), vec2(0.0), vec2(1.0))).a;
		float edge = clamp(1.0 - min(min(a_l, a_r), a_u), 0.0, 1.0);

		float glow_power = rim_strength * (0.55 + 0.45 * sin(time_sec * 2.4)) + reaction_pulse * 0.55;
		base.rgb = mix(base.rgb, base.rgb + rim_color.rgb * 0.85, edge * clamp(glow_power, 0.0, 0.85));

		// Subtle diagonal glossy sweep when tapped or awakened.
		if (reaction_pulse > 0.01) {
			float band = exp(-pow((full_uv.x * 0.8 + full_uv.y * 0.5 - (1.2 - reaction_pulse * 1.4)) / 0.14, 2.0));
			base.rgb += rim_color.rgb * band * reaction_pulse * 0.24;
		}
	}

	COLOR = base * COLOR;
}
