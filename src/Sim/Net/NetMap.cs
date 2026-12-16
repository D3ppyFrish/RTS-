using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using Rts.Sim.Replay;
using Rts.Sim.World;

namespace Rts.Sim.Net;

/// <summary>
/// A handmade map on the wire (issue #429): the host of a networked match on a map from the map editor sends it to
/// every PC before the start message, as one line <c>map NAME HASH DATA</c>: the map's name (see
/// <see cref="CommandLog.IsMapName"/>), its <see cref="RegionMap.ComputeHash"/> in hex, and its map file
/// (<see cref="RegionMap.Save"/>) deflated and in base64. Nothing here touches a simulation.
/// </summary>
public static class NetMap
{
    /// <summary>The most a map file may unpack to: far above the largest map the editor makes.</summary>
    public const int MaxBytes = 256 << 20;

    /// <summary>The line that carries <paramref name="map"/> under <paramref name="name"/>.</summary>
    public static string Format(string name, RegionMap map)
    {
        if (!CommandLog.IsMapName(name)) throw new ArgumentException($"{name} is not a map's name", nameof(name));
        var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) map.Save(deflate);
        return string.Create(CultureInfo.InvariantCulture, $"map {name} {map.ComputeHash():x16} {Convert.ToBase64String(packed.ToArray())}");
    }

    /// <summary>True for a line made by <see cref="Format"/> (it may still turn out to be bad when read).</summary>
    public static bool IsMapLine(string line) => line.StartsWith("map ", StringComparison.Ordinal);

    /// <summary>
    /// Reads a line made by <see cref="Format"/>: the map's name and the map, freshly loaded. Throws
    /// <see cref="FormatException"/> if the line is bad or the map is not the one its hash names.
    /// </summary>
    public static (string Name, RegionMap Map) Read(string line)
    {
        var f = line.Split(' ', 4);
        if (f.Length != 4 || f[0] != "map") throw new FormatException("Not a map line");
        if (!CommandLog.IsMapName(f[1])) throw new FormatException($"map: bad map name {f[1]}");
        if (!ulong.TryParse(f[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hash))
            throw new FormatException($"map: bad hash {f[2]}");
        RegionMap map;
        try
        {
            var packed = new MemoryStream(Convert.FromBase64String(f[3]));
            using var deflate = new DeflateStream(packed, CompressionMode.Decompress);
            var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = deflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (bytes.Length + n > MaxBytes) throw new FormatException($"map: {f[1]} is too big");
                bytes.Write(buffer, 0, n);
            }
            bytes.Position = 0;
            map = RegionMap.Load(bytes);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException)
        {
            throw new FormatException($"map: {f[1]} could not be read: {e.Message}", e);
        }
        if (map.ComputeHash() != hash) throw new FormatException($"map: {f[1]} is not the map the host sent");
        return (f[1], map);
    }
}
