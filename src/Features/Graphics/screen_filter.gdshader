shader_type canvas_item;
render_mode unshaded, blend_disabled;

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_nearest;
uniform int mode : hint_enum("None", "Game Boy Color", "LCD", "Game Boy");
const int GAME_BOY_COLOR = 1;
const int LCD = 2;
const int GAME_BOY = 3;

// model the reflective panel's overlapping color filters in linear light.
vec3 reflective_color(vec3 rgb) {
    vec3 light = rgb * rgb;
    vec3 transmitted = vec3(
        dot(light, vec3(0.82, 0.13, 0.05)),
        dot(light, vec3(0.08, 0.74, 0.18)),
        dot(light, vec3(0.06, 0.20, 0.74)));
    vec3 paper = vec3(0.94, 0.95, 0.84);
    vec3 ink = vec3(0.12, 0.14, 0.18);
    return mix(ink, paper, sqrt(transmitted));
}

vec3 green_palette(vec3 rgb) {
    float luma = dot(rgb, vec3(0.299, 0.587, 0.114));
    if (luma < 0.22) return vec3(15, 56, 15) / 255.0;
    if (luma < 0.48) return vec3(48, 98, 48) / 255.0;
    if (luma < 0.74) return vec3(139, 172, 15) / 255.0;
    return vec3(155, 188, 15) / 255.0;
}

void fragment() {
    vec3 rgb = texture(screen, SCREEN_UV).rgb;
    // UV follows the native panel through scaling and letterboxing. Fade
    // fine details out before the output pixels can no longer resolve them.
    vec2 cell = UV * vec2(160.0, 144.0);
    vec2 footprint = fwidth(cell);
    vec2 scale = 1.0 / footprint;
    vec2 edge = smoothstep(vec2(0.83) - footprint * 0.5,
                           vec2(0.83) + footprint * 0.5, fract(cell));
    edge *= smoothstep(vec2(1.5), vec2(3.5), scale);
    float seam = max(edge.x, edge.y);

    if (mode == GAME_BOY) {
        rgb = green_palette(rgb) * (1.0 - 0.16 * seam);
    } else if (mode == GAME_BOY_COLOR || mode == LCD) {
        bool reflective = mode == GAME_BOY_COLOR;
        if (reflective) {
            vec2 offset = UV - vec2(0.45, 0.38);
            rgb = reflective_color(rgb) * (1.0 - 0.09 * dot(offset, offset));
        }
        // the three subpixel apertures peak at 1/6, 3/6 and 5/6 of a dot.
        vec3 stripes = cos(TAU * (cell.x - vec3(1.0, 3.0, 5.0) / 6.0));
        float strength = (reflective ? 0.055 : 0.12) * smoothstep(2.0, 4.0, scale.x);
        rgb *= (1.0 + strength * stripes) * (1.0 - (reflective ? 0.14 : 0.26) * seam);
    }
    COLOR = vec4(rgb, 1.0);
}
