using System;
using Godot;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Mines under walls (<see cref="Gallery"/>), looks only: spoil thrown up out of the mouth while the sappers dig; once the
/// props are fired, fire glowing down the mouth, thick smoke pouring out of it and seeping up along both feet of the wall
/// over the gallery, thickening as the props burn through, and dust and grit trickling off the wall in its last seconds.
/// The wall coming down is <see cref="DrawCollapses"/>'s, as for any other fall.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color Spoil = new(0.40f, 0.31f, 0.22f), MineSmoke = new(0.16f, 0.145f, 0.13f);
    private int _galleryDust, _gallerySmoke, _galleryFlames;

    /// <summary>For scripted tests: frames of a gallery's spoil, its smoke and its fire that were drawn.</summary>
    public string DescribeGalleries() =>
        $"galleries={_sim.Economy.Galleries.Count} galleries_brought={_sim.Economy.GalleriesBrought} gallery_dust={_galleryDust} gallery_smoke={_gallerySmoke} gallery_flames={_galleryFlames}";

    private void DrawGalleries()
    {
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        foreach (var g in _sim.Economy.Galleries)
        {
            bool mouthSeen = _fog.Sees(g.MouthX, g.MouthZ);
            var mouth = new Vector3(g.MouthX + 0.5f, g.MouthY + 0.05f, g.MouthZ + 0.5f) * bs;
            uint seed = (uint)g.Id * 2246822519u + 13u;
            _detail = _eye.DistanceSquaredTo(mouth) > 50f * 50f ? 0.5f : 1f;
            if (g.Stage == GalleryStage.Digging)
            {
                // Spoil thrown out of the hole as they dig: a basket's worth now and then, falling back by the mouth.
                if (!mouthSeen || _sim.Tick - g.WorkedAt > 3) continue;
                _galleryDust++;
                for (int k = 0; k < N(5); k++)
                {
                    float life = _time * 0.7f + k / 5f;
                    int turn = (int)MathF.Floor(life);
                    float u = life - turn, r = Rand(seed, k + 31 * turn), turnA = (k + r) * Mathf.Tau / 5f;
                    var p = mouth + new Vector3(Mathf.Cos(turnA), 0f, Mathf.Sin(turnA)) * (0.25f + 0.6f * u) * bs
                        + Vector3.Up * (0.1f + 0.5f * u * (1f - 0.6f * u)) * bs + _wind * (0.2f * u);
                    Puff(p, 0.3f + 0.6f * u, With(Spoil.Lerp(DustTan, u), 0.65f * Math.Min(1f, u * 6f) * (1f - u)), r * 5f);
                }
                continue;
            }

            // Burning: how far the props have got, 0 just fired to 1 as they give way.
            float span = Math.Max(1f, g.BurnsAt - g.FiredAt), burnt = Math.Clamp((now - g.FiredAt) / span, 0f, 1f);
            float flick = 0.8f + 0.2f * MathF.Sin(_time * 21f + g.Id) * MathF.Sin(_time * 12.3f + g.Id * 3f);
            if (mouthSeen)
            {
                // The fire seen down the hole, and the smoke rolling up out of it.
                _galleryFlames++;
                Glow(mouth + Vector3.Up * 0.1f * bs, 0.5f + 0.35f * burnt, With(Ember, (0.35f + 0.3f * burnt) * flick), 0.3f, 1.8f, 0.3f);
                for (int k = 0; k < N(4); k++)
                {
                    float lasts = 0.3f + 0.2f * Rand(seed, k + 7), life = _time / lasts + Rand(seed, k + 9);
                    float u = life - MathF.Floor(life);
                    float high = (0.25f + 0.35f * burnt) * bs * MathF.Sin(MathF.PI * u);
                    var at = mouth + new Vector3(Rand(seed, k + 11) - 0.5f, 0f, Rand(seed, k + 13) - 0.5f) * 0.5f * bs;
                    Tongue(at, high, 0.1f, _wind * 0.2f * high, 0.8f);
                }
                _gallerySmoke++;
                Smoke(mouth, 1.1f + 1.6f * burnt, 0.95f, g.Id * 0.137f, _detail < 1f, fire: true, spread: 0.35f);
            }
            // Seeping up along the wall's feet over every prop, more as they burn through.
            int s = 0;
            foreach (var st in g.Steps)
            {
                if (!st.Under || !_fog.Sees(st.X, st.Z)) continue;
                if (((s++) & 1) == 1 && burnt < 0.5f) continue;
                var foot = new Vector3(st.X + 0.5f, st.Prop + 1.05f, st.Z + 0.5f) * bs;
                // The smoke finds its way out where the wall meets the ground, on whichever side of this column is open.
                for (int e = -1; e <= 1; e += 2)
                {
                    int ox = st.X + e * g.DirX, oz = st.Z + e * g.DirZ;
                    if (_sim.Buildings.AtColumn(ox, oz) != null || !_fog.Sees(ox, oz)) continue;
                    _gallerySmoke++;
                    var at = foot + new Vector3(g.DirX, 0f, g.DirZ) * (e * 0.65f * bs);
                    Smoke(at, 0.45f + 1.0f * burnt, 0.8f, (st.X * 31 + st.Z * 17 + e) * 0.0131f, _detail < 1f, fire: false, spread: 0.25f);
                }
                // Grit and dust shaken off the wall over it in the last of it.
                if (burnt > 0.75f)
                {
                    float shake = (burnt - 0.75f) / 0.25f;
                    for (int k = 0; k < N(3); k++)
                    {
                        float life = _time * 1.6f + k / 3f + Rand(seed, st.X * 5 + st.Z + k);
                        float u = life - MathF.Floor(life);
                        var p = foot + Vector3.Up * (2.5f - 2.4f * u) * bs + new Vector3(Rand(seed, k + st.X) - 0.5f, 0f, Rand(seed, k + st.Z) - 0.5f) * bs;
                        Puff(p, 0.14f, With(DustTan, 0.35f * shake * (1f - u)), u * 3f);
                    }
                }
            }
        }
        _detail = 1f;
    }
}
