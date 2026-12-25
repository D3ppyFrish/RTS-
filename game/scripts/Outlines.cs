using Godot;

namespace Rts.Game;

/// <summary>
/// Thin dark outlines where one thing stands in front of another: the edge of a leaf clump against the
/// ground behind it, a roof against the sky, a step down the hill. Drawn by a quad over the whole screen
/// that reads the depth of what is already drawn and darkens a pixel that is nearer than the pixels on
/// either side of it (so a flat surface, however steeply it is seen, gets no lines). The look of the
/// concept art: shapes read apart from each other without any extra detail in the models. The lines fade with
/// distance, sooner in haze.
/// </summary>
public partial class Outlines : MeshInstance3D
{
    private const string Code = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
uniform float strength = 0.5;
uniform float reach = 350.0;
void vertex() {
    POSITION = vec4(VERTEX.xy * 2.0, 0.0, 1.0);
}
float view_depth(vec2 uv, mat4 inv_projection) {
    float d = textureLod(depth_tex, uv, 0.0).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    d = d * 2.0 - 1.0;
#endif
    vec4 v = inv_projection * vec4(uv * 2.0 - 1.0, d, 1.0);
    return -v.z / v.w;
}
void fragment() {
    vec2 px = 1.0 / VIEWPORT_SIZE;
    float c = view_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
    float l = view_depth(SCREEN_UV - vec2(px.x, 0.0), INV_PROJECTION_MATRIX);
    float r = view_depth(SCREEN_UV + vec2(px.x, 0.0), INV_PROJECTION_MATRIX);
    float d = view_depth(SCREEN_UV - vec2(0.0, px.y), INV_PROJECTION_MATRIX);
    float u = view_depth(SCREEN_UV + vec2(0.0, px.y), INV_PROJECTION_MATRIX);
    // How far this pixel stands out in front of its neighbours, relative to its distance.
    float bulge = max(l + r - 2.0 * c, d + u - 2.0 * c) / c;
    float edge = smoothstep(0.06, 0.14, bulge);
    ALBEDO = vec3(0.0);
    // Fainter with distance, as the haze takes things: no hard lines round what has all but faded into it.
    ALPHA = strength * edge * exp(-c / reach);
}
";

    /// <summary>Before whatever else is drawn see-through, but after the clouds' shadows on the land (<see cref="Atmosphere"/>).</summary>
    private const int UnderTheRest = -50;

    private readonly ShaderMaterial _material;
    private float _reach = 350f;

    /// <summary>How far off (metres) the lines have faded to about a third: shorter in haze and mist (see <see cref="WorldLighting"/>).</summary>
    public float Reach
    {
        get => _reach;
        set
        {
            if (Mathf.IsEqualApprox(value, _reach)) return;
            _reach = value;
            _material.SetShaderParameter("reach", value);
        }
    }

    public Outlines()
    {
        // Drawn before the water and everything else that is seen through (smoke, rings, the glow of spells), which
        // are then drawn over the lines as they are over the things the lines are round: the lines of the sea's
        // bed lie under the water with the bed, clear in the shallows and gone in the deep, not on top of the waves.
        var material = _material = new ShaderMaterial { Shader = new Shader { Code = Code }, RenderPriority = UnderTheRest };
        Mesh = new QuadMesh { Size = Vector2.One, Material = material };
        CastShadow = ShadowCastingSetting.Off;
        // Never culled: the vertex shader puts it over the whole screen wherever the node is.
        ExtraCullMargin = 16384f;
    }
}
