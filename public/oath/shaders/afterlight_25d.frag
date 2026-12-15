#version 120
// ============================================================================
// SERTZ — Afterlight 2.5D Custom GLSL Shader (User-Editable!)
// Features: Multi-Bounce Diffuse GI Tint, Dynamic Point Lighting,
//           Volumetric God Rays, HDR Bloom & ACES Filmic Tone Mapping.
// Edit this file and press [F2 -> R] in SERTZ-Oath.exe to hot-reload live!
// ============================================================================
uniform sampler2D uScene;
uniform vec2  uResolution;
uniform vec2  uHeroUV;      // Normalized [0..1] screen position of Hero / Light
uniform float uTime;
uniform float uOriginBoost; // 0..1 intensity during 6th-Job Origin burst
uniform float uBuffBoost;   // 0..1 intensity during Sequence Buff
uniform vec3  uGiColor;     // C++ computed zone Diffuse GI bounce color
uniform vec3  uLightColor;  // Dynamic hero/skill accent light color

vec3 acesToneMap(vec3 x) {
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

void main() {
    vec2 uv = gl_TexCoord[0].xy;
    vec3 base = texture2D(uScene, uv).rgb;
    vec2 texel = 1.0 / uResolution;

    // 1. HDR Selective Bloom (9-tap crisp highlight gather)
    vec3 bloom = vec3(0.0);
    for (int dx = -1; dx <= 1; ++dx) {
        for (int dy = -1; dy <= 1; ++dy) {
            vec3 s = texture2D(uScene, uv + vec2(float(dx), float(dy)) * texel * 2.5).rgb;
            float lum = dot(s, vec3(0.299, 0.587, 0.114));
            bloom += s * smoothstep(0.62, 1.0, lum);
        }
    }
    bloom /= 9.0;

    // 2. Volumetric Light Shafts (Screen-Space God Rays from Hero / Origin focal point)
    vec2 delta = (uv - uHeroUV) * (0.045 / 8.0);
    vec2 sampleUV = uv;
    vec3 godRays = vec3(0.0);
    float decay = 1.0;
    for (int i = 0; i < 8; ++i) {
        sampleUV -= delta;
        vec3 s = texture2D(uScene, clamp(sampleUV, 0.0, 1.0)).rgb;
        float l = dot(s, vec3(0.299, 0.587, 0.114));
        godRays += s * smoothstep(0.58, 1.0, l) * decay;
        decay *= 0.84;
    }
    godRays *= (0.09 + uOriginBoost * 0.22 + uBuffBoost * 0.08);

    // 3. Multi-Bounce Diffuse GI + Dynamic 2.5D Point Light
    vec2 aspect = vec2(uResolution.x / uResolution.y, 1.0);
    float dist = length((uv - uHeroUV) * aspect);
    float pointFalloff = 1.0 / (1.0 + dist * dist * (3.6 - uOriginBoost * 1.6));
    float pulse = 0.94 + 0.06 * sin(uTime * 3.2);
    vec3 dynLight = uLightColor * pointFalloff * (0.32 + uBuffBoost * 0.25 + uOriginBoost * 0.65) * pulse;
    vec3 giBounce = mix(vec3(1.0), uGiColor, 0.28 + 0.12 * (1.0 - uv.y));

    // 4. Combine in Linear HDR & ACES Filmic Tone Map
    vec3 hdr = base * giBounce + base * dynLight + bloom * (0.48 + uOriginBoost * 0.65) + godRays * uLightColor;
    // Gentle atmospheric vignette
    float vig = 1.0 - smoothstep(0.55, 1.35, length((uv - 0.5) * vec2(1.15, 1.0))) * 0.26;
    vec3 mapped = acesToneMap(hdr * 1.08) * vig;

    gl_FragColor = vec4(mapped, 1.0);
}
