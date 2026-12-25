using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Rts.Sim.Content;

namespace Rts.Sim.Economy;

/// <summary>One building of a <see cref="Blueprint"/>: its definition id and its footprint's corner, in columns from the blueprint's corner.</summary>
public readonly record struct BlueprintPiece(string Building, int X, int Z);

/// <summary>
/// A town blueprint: a named group of buildings in a set layout (a walled gate with towers, a row of farms), saved
/// from part of a town or ready-made in the data (<c>data/blueprints.json</c>), and placed again as plans with one
/// <see cref="BlueprintCommand"/>, turned a quarter at a time (see EconomySystem.Blueprints.cs). Plain data: what fits
/// and what is built is the economy's rule. Its pieces are kept with their corners from (0, 0), in the order given.
/// </summary>
public sealed class Blueprint : IEquatable<Blueprint>
{
    /// <summary>Most buildings in one blueprint.</summary>
    public const int MaxPieces = 160;
    /// <summary>Most columns a blueprint spans on a side.</summary>
    public const int MaxSide = 64;
    /// <summary>Longest name.</summary>
    public const int MaxName = 32;

    public string Name { get; }
    public IReadOnlyList<BlueprintPiece> Pieces { get; }

    public Blueprint(string name, IEnumerable<BlueprintPiece> pieces)
    {
        Name = CleanName(name);
        var list = new List<BlueprintPiece>(pieces);
        int x0 = int.MaxValue, z0 = int.MaxValue;
        foreach (var p in list) { x0 = Math.Min(x0, p.X); z0 = Math.Min(z0, p.Z); }
        for (int k = 0; k < list.Count; k++) list[k] = list[k] with { X = list[k].X - x0, Z = list[k].Z - z0 };
        Pieces = list;
    }

    /// <summary>
    /// A name as it is kept: letters, digits, spaces and a little punctuation, single spaces, at most
    /// <see cref="MaxName"/> long; "Blueprint" if nothing is left.
    /// </summary>
    public static string CleanName(string? name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name ?? "")
        {
            char c = char.IsWhiteSpace(ch) ? ' ' : ch;
            if (!(char.IsLetterOrDigit(c) || c is ' ' or '\'' or '-' or '&' or '.' or '(' or ')') || c > 0x7e) continue;
            if (c == ' ' && (sb.Length == 0 || sb[^1] == ' ')) continue;
            sb.Append(c);
            if (sb.Length >= MaxName) break;
        }
        var s = sb.ToString().TrimEnd();
        return s.Length == 0 ? "Blueprint" : s;
    }

    /// <summary>The pieces as one field of text, <c>id:x:z,id:x:z</c> (the command log's and the saved file's form).</summary>
    public string PiecesText()
    {
        var sb = new StringBuilder();
        foreach (var p in Pieces)
        {
            if (sb.Length > 0) sb.Append(',');
            sb.Append(p.Building).Append(':').Append(p.X.ToString(CultureInfo.InvariantCulture)).Append(':').Append(p.Z.ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>Reads the pieces written by <see cref="PiecesText"/>; throws <see cref="FormatException"/> if they are not that.</summary>
    public static Blueprint Parse(string name, string pieces)
    {
        var list = new List<BlueprintPiece>();
        foreach (var part in pieces.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(':');
            if (f.Length != 3 || f[0].Length == 0) throw new FormatException($"blueprint piece '{part}' should be id:x:z");
            foreach (char ch in f[0])
                if (!char.IsAsciiLetterOrDigit(ch) && ch != '_') throw new FormatException($"bad building id '{f[0]}'");
            if (!int.TryParse(f[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x)
                || !int.TryParse(f[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int z)
                || Math.Abs(x) > 4 * MaxSide || Math.Abs(z) > 4 * MaxSide)
                throw new FormatException($"blueprint piece '{part}' has a bad corner");
            list.Add(new BlueprintPiece(f[0], x, z));
            if (list.Count > MaxPieces) throw new FormatException($"a blueprint has at most {MaxPieces} buildings");
        }
        if (list.Count == 0) throw new FormatException("a blueprint needs a building");
        return new Blueprint(name, list);
    }

    /// <summary>
    /// A blueprint of the player's buildings in the list (finished, sites and plans alike), everyone's building in
    /// place of a faction's own (so it suits any faction: placed, each is the placer's own again) and the first
    /// tier in place of an upgrade, centred where the upgrade stands. Bridges, totems, great works, den buildings
    /// and facings are left out. Null if nothing is left.
    /// </summary>
    public static Blueprint? Of(string name, IEnumerable<Building> buildings, ContentDb content)
    {
        var pieces = new List<(int Id, BlueprintPiece Piece)>();
        foreach (var b in buildings)
        {
            var def = Root(b.Def, content);
            if (def == null) continue;
            int cx2 = 2 * b.X + b.Def.SizeX - 1, cz2 = 2 * b.Z + b.Def.SizeZ - 1; // its middle, in half columns
            pieces.Add((b.Id, new BlueprintPiece(def.Id, FloorDiv(cx2 - def.SizeX + 1, 2), FloorDiv(cz2 - def.SizeZ + 1, 2))));
        }
        if (pieces.Count == 0) return null;
        pieces.Sort((a, b) => a.Id.CompareTo(b.Id));
        if (pieces.Count > MaxPieces) pieces.RemoveRange(MaxPieces, pieces.Count - MaxPieces);
        return new Blueprint(name, pieces.ConvertAll(p => p.Piece));
    }

    /// <summary>What a building is kept as in a blueprint: its first tier, everyone's in place of a faction's own; null if it is left out.</summary>
    public static BuildingDef? Root(BuildingDef def, ContentDb content)
    {
        if (def.FacingOf != null || def.IsBridge || def.FromDen || def.Kind is BuildingKind.Totem or BuildingKind.GreatWork) return null;
        while (def.UpgradeOf != null) def = def.UpgradeOf;
        foreach (var f in content.Factions)
            foreach (var (from, to) in f.BuildingReplacements)
                if (to == def) return from;
        return def;
    }

    /// <summary>The columns the blueprint spans (x, z), unturned, given each piece's size; pieces of unknown buildings count as one column.</summary>
    public (int W, int D) Size(ContentDb content)
    {
        int w = 1, d = 1;
        foreach (var p in Pieces)
        {
            var (sx, sz) = content.TryGetBuilding(p.Building, out var def) ? (def.SizeX, def.SizeZ) : (1, 1);
            w = Math.Max(w, p.X + sx);
            d = Math.Max(d, p.Z + sz);
        }
        return (w, d);
    }

    /// <summary>
    /// The corner of a piece of size (sx, sz) with its corner at (x, z) in a blueprint of (w, d) columns, the
    /// blueprint's middle put on column (cx, cz) and turned a quarter clockwise (seen from above) <paramref name="turns"/>
    /// times. A building does not turn (its door stays on the +z side): its middle goes where the turn takes it.
    /// </summary>
    public static (int X, int Z) Turn(int x, int z, int sx, int sz, int w, int d, int cx, int cz, int turns)
    {
        // Middles in half columns, from the blueprint's middle.
        long rx = 2L * x + sx - w, rz = 2L * z + sz - d;
        for (int t = 0; t < (turns & 3); t++) (rx, rz) = (-rz, rx);
        // The blueprint's middle lands on column (cx, cz): its half-column middle, rounded the same way for every piece.
        long mx = 2L * cx + 1, mz = 2L * cz + 1;
        if (((turns & 1) == 0 ? w : d) % 2 == 0) mx--;
        if (((turns & 1) == 0 ? d : w) % 2 == 0) mz--;
        return ((int)FloorDiv(mx + rx - sx + 1, 2), (int)FloorDiv(mz + rz - sz + 1, 2));
    }

    private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    private static int FloorDiv(int a, int b) => (int)FloorDiv((long)a, b);

    public bool Equals(Blueprint? other)
    {
        if (other is null || other.Name != Name || other.Pieces.Count != Pieces.Count) return false;
        for (int k = 0; k < Pieces.Count; k++)
            if (Pieces[k] != other.Pieces[k]) return false;
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as Blueprint);
    public override int GetHashCode() => HashCode.Combine(Name, Pieces.Count);
}
