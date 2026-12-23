using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Sculpted building models (issue #481): a kind of building with a model in <c>game/models/buildings</c> (made in
/// Blender by <c>scripts/restyle/buildings.py</c>) is drawn as that model once it is finished and whole, in place of
/// its low-poly blocks: a fat thatch sagging along its ridge, bowed timbers, a leaning chimney, shutters in the
/// owner's colour. The blocks come back while it is a site, once a block of it is knocked out (so the damage shows
/// where it is) and while it is taken down.
///
/// A look only, as the dressing is (see <see cref="BuildingDressing"/>, which draws the model): the rules still see
/// the blocks. <see cref="BuildingStyles"/> marks the modelled buildings so the chunk meshers leave out their blocks.
///
/// MSHC: "MSHC", an int32 triangle count, then per corner three float32 (x, y up, z in blocks from the building's
/// corner at its base level) and four bytes R, G, B, A: A 255 a plain colour, A 0 the owner's colour (R its shade),
/// A 128 glass that lights up at night,
/// A 160 fire that always glows (a furnace's mouth, a forge). Corners go counter-clockwise seen from outside.
/// </summary>
public static class BuildingModels
{
    /// <summary>Draw the models (--models=off keeps every building in blocks).</summary>
    public static bool On = true;

    /// <summary>How far the owner's colour on a model is drawn toward grey.</summary>
    private const float TeamMute = 0.45f;

    private sealed record Model(Vector3[] Corners, Color[] Colours);

    private static readonly Dictionary<string, Model?> _models = new();
    private static readonly object _lock = new();

    /// <summary>
    /// Whether <paramref name="b"/> is drawn as its model: finished, whole, in its own shape (not one of the Deepfolk's
    /// hive mounds, unless it was a mound already, as a great work in the shape of a mound is), with a model.
    /// </summary>
    public static bool Shows(Simulation sim, Building b) =>
        On && BuildingDressing.On && BuildingStyles.On && LowPolyBuildings.On && ChunkRenderer.LowPoly && b.Active && (b.Lost == 0 || b.Def.Kind == BuildingKind.GreatWork) && !b.Salvaging
        && ReferenceEquals(b.Shape, b.Def) && ModelOf(sim, b) != null;

    /// <summary>
    /// The model <paramref name="b"/> is drawn as: its owner's faction's own (<c>ID.FACTION.msh.gz</c>, the Elves'
    /// house grown of living wood, the Dwarves' cut into stone) if there is one, else the kind's (<c>ID.msh.gz</c>).
    /// </summary>
    private static Model? ModelOf(Simulation sim, Building b)
    {
        string faction = b.Owner >= 0 ? sim.FactionOf(b.Owner).Id : "";
        return (faction.Length > 0 ? Get($"{b.Def.Id}.{faction}") : null) ?? Get(b.Def.Id);
    }

    /// <summary>Kinds of building with a model, for <c>print</c>.</summary>
    public static int Kinds
    {
        get
        {
            lock (_lock)
            {
                int n = 0;
                foreach (var m in _models.Values) if (m != null) n++;
                return n;
            }
        }
    }

    private static Model? Get(string id)
    {
        lock (_lock)
        {
            if (_models.TryGetValue(id, out var m)) return m;
            m = Load($"res://models/buildings/{id}.msh.gz");
            _models[id] = m;
            return m;
        }
    }

    private static Model? Load(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        var bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0) return null;
        byte[] data;
        using (var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
        using (var all = new MemoryStream())
        {
            gz.CopyTo(all);
            data = all.ToArray();
        }
        if (data.Length < 8 || data[0] != 'M' || data[1] != 'S' || data[2] != 'H' || data[3] != 'C')
        {
            GD.PrintErr($"Building model {path} is not an MSHC file");
            return null;
        }
        int n = BitConverter.ToInt32(data, 4) * 3;
        const int corner = 16;
        if (n <= 0 || data.Length < 8 + n * corner) return null;
        var corners = new Vector3[n];
        var colours = new Color[n];
        for (int i = 0; i < n; i++)
        {
            int o = 8 + i * corner;
            corners[i] = new Vector3(BitConverter.ToSingle(data, o), BitConverter.ToSingle(data, o + 4), BitConverter.ToSingle(data, o + 8));
            colours[i] = Color.Color8(data[o + 12], data[o + 13], data[o + 14], data[o + 15]);
        }
        return new Model(corners, colours);
    }

    /// <summary>Adds the model of <paramref name="building"/> (see <see cref="ModelOf"/>) to <paramref name="kit"/>, its owner's colour <paramref name="team"/>.</summary>
    public static void Draw(DressingKit kit, Simulation sim, Building building, Color team)
    {
        var m = ModelOf(sim, building);
        if (m == null) return;
        // The owner's colour a little toned down on the buildings, as the rest of their palette is (the converter's MUTE).
        team = team.Lerp(new Color(team.Luminance, team.Luminance, team.Luminance), TeamMute) * 0.85f;
        var c = m.Corners;
        for (int i = 0; i + 2 < c.Length; i += 3)
        {
            var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
            var outward = (b - a).Cross(d - a);
            var raw = m.Colours[i];
            var col = raw.A8 switch
            {
                0 => new Color(team.R * raw.R, team.G * raw.R, team.B * raw.R),
                128 => DressingKit.NightGlow(new Color(raw.R, raw.G, raw.B)),
                160 => DressingKit.Glow(new Color(raw.R, raw.G, raw.B)),
                _ => new Color(raw.R, raw.G, raw.B),
            };
            kit.Tri(a, b, d, outward, col);
        }
    }
}
