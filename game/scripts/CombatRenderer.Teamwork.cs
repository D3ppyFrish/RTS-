using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What soldiers teaming up on combo moves look like (the core's CombatSystem.Combos.cs). Each combo throws its own
/// burst of light and a word over the fight, rising and fading, so a mixed army working together is easy to see:
/// <list type="bullet">
/// <item>Shield cover: a soldier covering an archer stands in a soft pool of its side's colour joined to the archer by a
/// thread of light on the ground; a shot it catches bursts in blue-white sparks off its shield ("Covered!").</item>
/// <item>Spear check: a white-hot flash at the spear's point with a shock ring over the ground ("Checked!"); each
/// soldier riding in to finish the rider leaves a gold streak towards it and a flare over its head ("Counter-charge!").</item>
/// <item>Pincer: two streaks of the side's colour driving into the foe, from the one it fights and the one behind it ("Pincer!").</item>
/// <item>Reeling: gold stars circling over the head of a foe set up and wide open.</item>
/// <item>Finisher: a crimson and gold slash of light, a halo and a ring thrown over the ground, brighter if it kills ("Finisher!").</item>
/// </list>
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color TeamCover = new(0.62f, 0.85f, 1f, 1f);
    private static readonly Color TeamSpark = new(1f, 0.96f, 0.85f, 1f);
    private static readonly Color TeamGold = new(1f, 0.8f, 0.32f, 1f);
    private static readonly Color TeamCrimson = new(0.95f, 0.16f, 0.12f, 1f);

    // The words over the fight: a pool of labels, and when each unit last had a word for each kind (so a cover catching
    // shot after shot says it once in a while, not every shot).
    private readonly List<Label3D> _teamWords = new();
    private readonly Dictionary<(int Id, ComboKind Kind), long> _teamSaid = new();
    private const int MostWords = 10;

    private Vector3 TeamAt(int k, float lift)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        return new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + lift, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
    }

    private void DrawTeamwork(double now)
    {
        var combat = _sim.Combat;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float t = (float)now;
        // Standing cover: a pool under the guard and a thread of light back to its archer.
        // Reeling: gold stars circling over the head.
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !_fog.Shows(i)) continue;
            if (u.Covering[i] != 0 && u.IndexOf(u.Covering[i]) is var a && a >= 0)
            {
                float beat = 0.5f + 0.5f * Mathf.Sin(t * 0.4f + u.Id[i]);
                var team = UnitRenderer.TeamColors[u.Owner[i] & 7];
                var foot = TeamAt(i, 0.08f);
                Pool(foot, 1.0f * bs, With(team.Lerp(TeamCover, 0.5f), 0.3f + 0.15f * beat), hot: 0.2f, falloff: 1.5f, body: 0.6f);
                Streak(TeamAt(a, 0.1f), foot, 0.05f * bs, With(TeamCover, 0.25f + 0.2f * beat), hot: 0.5f);
            }
            if (u.Reeling[i] > 0)
            {
                var head = TeamAt(i, 2.6f);
                float left = Math.Clamp(u.Reeling[i] / (float)CombatSystem.ReelTicks, 0f, 1f);
                for (int s = 0; s < 3; s++)
                {
                    float ang = t * 0.55f + s * Mathf.Tau / 3f + u.Id[i];
                    var p = head + new Vector3(Mathf.Cos(ang) * 0.55f, 0.12f * Mathf.Sin(ang * 2f), Mathf.Sin(ang) * 0.55f) * bs;
                    Glint(p, 0.22f * bs, With(TeamGold, 0.95f * Mathf.Sqrt(left)), turn: ang);
                }
            }
        }
        int words = 0;
        foreach (var c in combat.Combos)
        {
            float age = t - c.Tick;
            if (age < 0 || age > CombatSystem.ComboShownTicks || !_fog.Sees(c.X.FloorToInt(), c.Z.FloorToInt())) continue;
            float f = age / CombatSystem.ComboShownTicks;
            float fade = 1f - f;
            var at = new Vector3(c.X.ToFloat(), c.Y + 1.3f, c.Z.ToFloat()) * bs;
            var ground = new Vector3(at.X, (c.Y + 0.1f) * bs, at.Z);
            int by = u.IndexOf(c.By), foe = u.IndexOf(c.Target), partner = c.Partner != 0 ? u.IndexOf(c.Partner) : -1;
            var team = by >= 0 ? UnitRenderer.TeamColors[u.Owner[by] & 7] : TeamGold;
            switch (c.Kind)
            {
                case ComboKind.ShieldCover:
                {
                    // Off the shield, the side the shot came from.
                    var p = at;
                    if (foe >= 0)
                    {
                        var to = TeamAt(foe, 1.3f) - at;
                        to.Y = 0;
                        if (to.LengthSquared() > 1e-4f) p += to.Normalized() * (0.45f * bs);
                    }
                    if (age < 6)
                    {
                        float g = 1f - age / 6f;
                        Glint(p, (0.4f + 0.5f * (1 - g)) * bs, With(TeamSpark, g), turn: c.Tick * 0.9f);
                        Halo(p, (0.3f + 0.8f * (1 - g)) * bs, With(TeamCover, 0.85f * g), band: 0.18f);
                        if (age < 3) Lamp(p, TeamCover, 1.2f * g, 4f * bs);
                        if (foe >= 0) Sparks(TeamAt(foe, 1.3f), p, age, (uint)(c.Tick * 17 + c.By));
                    }
                    break;
                }
                case ComboKind.SpearCheck:
                {
                    var p = foe >= 0 ? at.Lerp(TeamAt(foe, 1.3f), 0.45f) : at;
                    if (age < 4) Lamp(p, TeamSpark, 3f * (1 - age / 4f), 8f * bs);
                    Glint(p, (0.6f + 0.8f * f) * bs, With(TeamSpark, fade), turn: c.Tick * 0.5f);
                    Glow(p, (0.5f + 1.2f * f) * bs, With(TeamGold, 0.8f * fade), hot: 0.8f, body: 0.3f);
                    Ring(new Vector3(p.X, ground.Y, p.Z), (0.5f + 3.5f * f) * bs, With(TeamSpark, 0.9f * fade), band: 0.08f, hot: 0.6f, body: 0.5f);
                    DustRing(new Vector3(p.X, ground.Y, p.Z), (0.4f + 2.5f * f) * bs, With(DuelAsh, 0.6f * fade * fade), band: 0.35f);
                    if (foe >= 0) Sparks(at, p, age, (uint)(c.Tick * 23 + c.By));
                    break;
                }
                case ComboKind.CounterCharge:
                {
                    if (by < 0) break;
                    var head = TeamAt(by, 2.9f);
                    Glint(head, (0.5f + 0.2f * Mathf.Sin(age * 0.8f)) * bs, With(TeamGold, fade), turn: age * 0.2f);
                    if (foe >= 0)
                    {
                        var from = TeamAt(by, 1.0f);
                        var to = TeamAt(foe, 1.0f);
                        Streak(from, from.Lerp(to, Math.Min(1f, 0.25f + f)), 0.12f * bs, With(TeamGold.Lerp(team, 0.3f), 0.7f * fade), hot: 0.7f);
                    }
                    Ring(TeamAt(by, 0.1f), (0.5f + 1.5f * f) * bs, With(TeamGold, 0.7f * fade), band: 0.12f, hot: 0.5f);
                    break;
                }
                case ComboKind.Pincer:
                {
                    var p = foe >= 0 ? TeamAt(foe, 1.3f) : at;
                    if (age < 4) Lamp(p, team.Lerp(TeamSpark, 0.5f), 2f * (1 - age / 4f), 6f * bs);
                    float reach = Math.Min(1f, age / 3f);
                    if (by >= 0) Streak(TeamAt(by, 1.3f), TeamAt(by, 1.3f).Lerp(p, reach), 0.14f * bs, With(team.Lerp(TeamSpark, 0.4f), 0.85f * fade), hot: 0.8f);
                    if (partner >= 0) Streak(TeamAt(partner, 1.3f), TeamAt(partner, 1.3f).Lerp(p, reach), 0.14f * bs, With(team.Lerp(TeamSpark, 0.4f), 0.85f * fade), hot: 0.8f);
                    Halo(p, (0.4f + 1.4f * f) * bs, With(TeamSpark, 0.9f * fade), band: 0.12f);
                    Glow(p, (0.4f + 0.8f * f) * bs, With(team, 0.6f * fade), hot: 0.7f);
                    break;
                }
                case ComboKind.Finisher:
                {
                    var p = at;
                    float big = c.Killed ? 1.4f : 1f;
                    if (age < 5) Lamp(p, TeamCrimson.Lerp(TeamGold, 0.45f), 3.5f * big * (1 - age / 5f), 9f * bs);
                    Glow(p, (0.7f + 1.6f * f) * big * bs, With(TeamGold.Lerp(TeamCrimson, f), 0.95f * fade), hot: 0.8f, body: 0.3f);
                    Halo(p, (0.4f + 2.4f * f) * big * bs, With(TeamSpark, 0.9f * fade), band: 0.1f);
                    Ring(ground, (0.5f + 3.5f * f) * big * bs, With(TeamCrimson, 0.85f * fade), band: 0.08f, hot: 0.6f, body: 0.5f);
                    // The slash: a long blade of light across the foe, tilted along the striker's swing.
                    float ang = c.Target * 0.61f;
                    var across = new Vector3(Mathf.Cos(ang), 0.55f, Mathf.Sin(ang)) * ((0.8f + 0.6f * Math.Min(1f, age / 2f)) * big * bs);
                    Streak(p - across, p + across, 0.1f * big * bs, With(TeamSpark.Lerp(TeamGold, f), fade), hot: 0.9f);
                    int n = N(c.Killed ? 10 : 6);
                    for (int j = 0; j < n; j++)
                    {
                        float a2 = j * Mathf.Tau / n + c.Target * 0.37f;
                        float dd = (0.4f + 1.8f * f) * big * bs;
                        Streak(p + new Vector3(Mathf.Cos(a2), 0.2f, Mathf.Sin(a2)) * (dd * 0.5f), p + new Vector3(Mathf.Cos(a2), 0.35f, Mathf.Sin(a2)) * dd,
                            0.05f * bs, With(TeamGold, 0.9f * fade), hot: 0.8f);
                    }
                    break;
                }
            }
            if (words < MostWords && Say(c, at, age, words)) words++;
        }
        for (int k = words; k < _teamWords.Count; k++) _teamWords[k].Visible = false;
    }

    /// <summary>The word over combo c, rising and fading; false if this one gets none (a cover said its word lately, or it is far off).</summary>
    private bool Say(in CombatSystem.ComboMove c, Vector3 at, float age, int slot)
    {
        var key = (c.By, c.Kind);
        if (_teamSaid.Count > 512) _teamSaid.Clear();
        if (!_teamSaid.TryGetValue(key, out long said) || c.Tick - said >= 3 * Simulation.TicksPerSecond || c.Tick < said)
            _teamSaid[key] = said = c.Tick;
        if (said != c.Tick) return false;
        if (_eye.DistanceSquaredTo(at) > 70f * 70f) return false;
        string text = c.Kind switch
        {
            ComboKind.ShieldCover => "Covered!",
            ComboKind.SpearCheck => "Checked!",
            ComboKind.CounterCharge => "Counter-charge!",
            ComboKind.Pincer => "Pincer!",
            _ => c.Killed ? "Finished!" : "Finisher!",
        };
        var colour = c.Kind switch
        {
            ComboKind.ShieldCover => TeamCover,
            ComboKind.SpearCheck => TeamSpark,
            ComboKind.CounterCharge => TeamGold,
            ComboKind.Pincer => new Color(1f, 0.62f, 0.3f),
            _ => new Color(1f, 0.35f, 0.25f),
        };
        if (slot == _teamWords.Count)
        {
            var made = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.009f * ChunkMesher.BlockSize,
                FontSize = 44,
                OutlineSize = 12,
                NoDepthTest = true,
                OutlineModulate = new Color(0.08f, 0.05f, 0.03f, 0.9f),
            };
            AddChild(made);
            _teamWords.Add(made);
        }
        float f = Math.Clamp(age / CombatSystem.ComboShownTicks, 0f, 1f);
        // Pops up big, settles, then rises and fades.
        float pop = age < 3 ? 1.35f - 0.35f * (age / 3f) : 1f;
        var label = _teamWords[slot];
        label.Visible = true;
        label.Text = text;
        label.Scale = Vector3.One * pop * (c.Kind == ComboKind.Finisher ? 1.2f : 1f);
        label.Modulate = With(colour, 1f - f * f);
        label.OutlineModulate = new Color(0.08f, 0.05f, 0.03f, 0.9f * (1f - f * f));
        label.Position = at + Vector3.Up * ((1.9f + 1.2f * f) * ChunkMesher.BlockSize);
        return true;
    }
}
