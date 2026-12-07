shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;
uniform bool atmosphere = false;
uniform bool depth_of_field = false;
uniform vec2 focus = vec2(0.4921875, 0.4791667);
uniform vec2 pixel_scale = vec2(1.0);

void fragment() {
    vec2 uv = SCREEN_UV;
    // shortcut: 原地图没有高度/深度通道，先按屏幕纵向近似，真实多层地形再升级深度输入。
    float far_depth = smoothstep(0.07, 0.46, focus.y - UV.y);
    float near_depth = smoothstep(0.22, 0.55, UV.y - focus.y);
    float focus_distance = length((UV - focus) * vec2(1024.0 / 180.0, 768.0 / 125.0));
    float outside_focus = smoothstep(0.85, 1.5, focus_distance);
    vec3 colour = texture(screen_texture, uv).rgb;
    if (depth_of_field) {
        float blur = max(far_depth, near_depth * 0.5) * outside_focus;
        vec2 step_uv = SCREEN_PIXEL_SIZE * pixel_scale * (1.0 + 1.5 * blur);
        vec3 soft = colour * 0.25;
        soft += texture(screen_texture, uv + vec2(step_uv.x, 0.0)).rgb * 0.125;
        soft += texture(screen_texture, uv - vec2(step_uv.x, 0.0)).rgb * 0.125;
        soft += texture(screen_texture, uv + vec2(0.0, step_uv.y)).rgb * 0.125;
        soft += texture(screen_texture, uv - vec2(0.0, step_uv.y)).rgb * 0.125;
        soft += texture(screen_texture, uv + step_uv).rgb * 0.0625;
        soft += texture(screen_texture, uv - step_uv).rgb * 0.0625;
        soft += texture(screen_texture, uv + vec2(step_uv.x, -step_uv.y)).rgb * 0.0625;
        soft += texture(screen_texture, uv + vec2(-step_uv.x, step_uv.y)).rgb * 0.0625;
        colour = mix(colour, soft, blur * 0.85);
    }
    if (atmosphere) {
        float fog = far_depth * outside_focus;
        float luminance = dot(colour, vec3(0.299, 0.587, 0.114));
        colour = mix(colour, vec3(luminance), fog * 0.18);
        colour = mix(colour, vec3(0.45, 0.53, 0.60), fog * 0.16);
        colour *= mix(vec3(1.035, 1.01, 0.98), vec3(1.0), fog);
        float edge = smoothstep(0.35, 0.78, length((UV - vec2(0.5)) * vec2(1.0, 0.8)));
        colour *= 1.0 - edge * 0.10;
    }
    COLOR = vec4(clamp(colour, vec3(0.0), vec3(1.0)), 1.0);
}
