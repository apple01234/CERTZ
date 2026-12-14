shader_type canvas_item;

// Grade only the foliage of the original atlas. Preserve its pixel edges and alpha.
void fragment() {
    vec3 ink = COLOR.rgb;
    float leaf = max(0.0, ink.g - max(ink.r, ink.b));
    ink += leaf * vec3(0.42, -0.08, 0.13);
    COLOR.rgb = ink;
}
