using Godot;

namespace Rts.Game;

/// <summary>
/// The sky, drawn twice over by one shader. What you see when the camera tilts down to the horizon: a deep top,
/// a band of colour along the horizon, and a wide glow around where the sun or the moon stands, strongest when it
/// is low. And what lights the world: the sky as the traced lighting and the reflections read it (the engine draws
/// it into a small cube map for them), which is not the picture but the light the time of day calls for
/// (<see cref="DayCycle.Light.Ambient"/>), so a moonlit night stays light enough to play in under a near-black sky.
/// </summary>
public partial class WorldLighting
{
    private const string SkyCode = @"
shader_type sky;
// What is seen.
uniform vec3 top : source_color = vec3(0.28, 0.5, 0.86);
uniform vec3 horizon : source_color = vec3(0.74, 0.84, 0.94);
uniform vec3 ground : source_color = vec3(0.3, 0.3, 0.3);
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform vec3 glow_tint : source_color = vec3(1.0, 0.8, 0.6);
uniform float glow = 0.0;
// What lights the world.
uniform vec3 light_top : source_color = vec3(0.68, 0.76, 0.88);
uniform vec3 light_horizon : source_color = vec3(0.68, 0.76, 0.88);
uniform vec3 light_ground : source_color = vec3(0.2, 0.2, 0.2);
uniform float light_energy = 1.0;
void sky() {
    float y = EYEDIR.y;
    if (AT_CUBEMAP_PASS) {
        vec3 c = y >= 0.0
            ? mix(light_horizon, light_top, pow(y, 0.5))
            : mix(light_horizon, light_ground, smoothstep(0.0, 0.25, -y));
        COLOR = c * light_energy;
    } else {
        vec3 c = y >= 0.0
            ? mix(horizon, top, 1.0 - pow(1.0 - y, 4.0))
            : mix(horizon * 0.8, ground, 1.0 - pow(1.0 + y, 12.0));
        // The glow around the sun or the moon: a wide soft one and a tighter bright one, both hugging the horizon.
        float toward = max(dot(normalize(EYEDIR), sun_dir), 0.0);
        float low = 1.0 - smoothstep(0.0, 0.55, abs(y));
        c += glow_tint * glow * (0.35 * pow(toward, 6.0) * (0.4 + 0.6 * low) + 0.65 * pow(toward, 48.0));
        COLOR = c;
    }
}
";

    private ShaderMaterial _skyMaterial = null!;

    private Sky MakeSky()
    {
        _skyMaterial = new ShaderMaterial { Shader = new Shader { Code = SkyCode } };
        return new Sky { SkyMaterial = _skyMaterial, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Quality };
    }

    /// <summary>The sky for <paramref name="light"/>, with the sun or moon toward <paramref name="towardLight"/>.</summary>
    private void SetSky(DayCycle.Light light, Vector3 towardLight)
    {
        bool night = DayCycle.IsNight(Hour);
        _skyMaterial.SetShaderParameter("top", light.SkyTop);
        _skyMaterial.SetShaderParameter("horizon", light.SkyHorizon);
        _skyMaterial.SetShaderParameter("ground", light.SkyTop.Darkened(0.5f));
        _skyMaterial.SetShaderParameter("sun_dir", towardLight);
        // The lower the sun, the wider and warmer its glow; the moon's is faint and cold. None behind thick cloud.
        float lowSun = 1f - Mathf.Clamp(towardLight.Y / 0.6f, 0f, 1f);
        float glow = (night ? 0.12f : 0.25f + 0.55f * lowSun) * Mathf.Clamp(light.SunEnergy * 1.5f, 0f, 1f) * (1f - Look.Cloud) * (1f - Eclipse);
        _skyMaterial.SetShaderParameter("glow_tint", night ? new Color(0.6f, 0.7f, 1f) : light.Sun);
        _skyMaterial.SetShaderParameter("glow", glow);
        // The light of the sky: the ambient colour overhead, drawn toward the haze at the horizon, and a dim
        // earth below for what little comes up from under the horizon.
        _skyMaterial.SetShaderParameter("light_top", light.Ambient);
        _skyMaterial.SetShaderParameter("light_horizon", light.Ambient.Lerp(light.Haze, 0.35f));
        _skyMaterial.SetShaderParameter("light_ground", light.Ambient.Lerp(new Color(0.3f, 0.26f, 0.2f), 0.6f).Darkened(0.55f));
        _skyMaterial.SetShaderParameter("light_energy", light.AmbientEnergy * T("sky", Mathf.Lerp(0.6f, 0.85f, light.Lanterns)));
    }

    /// <summary>
    /// How bright the sky's light is drawn for the traced lighting, against the flat ambient light it stands in for:
    /// set so that open ground is lit as brightly either way.
    /// </summary>
    private const float SkyLightScale = 1f;
}
