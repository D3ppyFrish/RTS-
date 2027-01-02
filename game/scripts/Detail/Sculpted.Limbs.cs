using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Imported models split into limbs (issue #352), so a soldier draws its bow, swings its sword or casts with its
/// arms rather than leaning its whole body. Each model comes as one solid piece of voxels (see
/// <see cref="Imported"/>); a humanoid one is cut, once as it loads, into legs, body, head and two arms, the
/// weapon, shield or staff in a hand going with its arm:
/// <list type="bullet">
/// <item>its middle (x) and the middle of its head (z), and its height up to the top of the head;</item>
/// <item>everything further to the side than the body is wide (<see cref="Limbs.Width"/> of its height), and not
/// behind the back, is an arm if it reaches up between the hands and the neck: grown from there along what
/// touches it, so a spear to the ground, a staff over the head or a shield goes with its hand;</item>
/// <item>legs standing apart are grown first, up from the feet to the hips, so a wide stance is not taken for arms;</item>
/// <item>above the neck the head, below the hips each leg, if the legs stand apart (a robe or a tail stays with
/// the body); the rest the body.</item>
/// </list>
/// The weapon arm (<see cref="Role.ArmB"/>) is the arm that reaches furthest from its shoulder: the bow, the spear
/// or the sword rather than the shield.
/// </summary>
public static partial class Sculpted
{
    /// <summary>How a humanoid model is cut into limbs, as fractions of its height: defaults that fit most.</summary>
    public sealed class Limbs
    {
        /// <summary>Half the body's width: anything further to the side is an arm.</summary>
        public float Width = 0.115f;
        public float Neck = 0.69f, Hip = 0.33f;
        /// <summary>The lowest the hands hang.</summary>
        public float Hand = 0.30f;
        /// <summary>How far behind the middle of the head the back is: what is further back (a quiver, a pack, a cape) stays with the body.</summary>
        public float Back = 0.11f;
        /// <summary>The weapon arm, when reach alone picks wrong (a big shield reaching as far as the sword): true for the arm on the file's low x side.</summary>
        public bool? WeaponLowX;
    }

    /// <summary>
    /// Models not cut into a person's limbs: beasts, riders on their mounts, fliers, machines; the treant, a tree. A
    /// beast with a rig of its own (<c>NAME.beast.gz</c>, see <see cref="Beast"/>) moves on its four legs, and one on
    /// many legs with one (<c>NAME.crawler.gz</c>, see <see cref="Crawler"/>) on all of them, and one on no legs with
    /// one (<c>NAME.serpent.gz</c>, see <see cref="Serpent"/>) winds along, and one that hangs in the air with one
    /// (<c>NAME.hoverer.gz</c>, see <see cref="Hoverer"/>) beats its wings, and a machine with one
    /// (<c>NAME.machine.gz</c>, see <see cref="Machine"/>) works; the rest are drawn as one piece.
    /// </summary>
    private static readonly HashSet<string> Unlimbed = new()
    {
        "rider", "lancer", "outrider", "horselord", "grave_rider", "dune_captain", "dune_lancer", "dune_outrider", "wolf_rider", "tusker", "orcs/rider", "raptor_rider", "wild_huntsman",
        "centaur_archer", "centaur_lancer", "skitterling", "spitter", "burrower", "brood_champion",
        "wolf", "boar", "deer", "shade_stalker", "blight_hound", "blight_brute", "blight_horror", "giant_spider", "giant_hornet", "cave_crawler", "giant_crab",
        "cave_wyrm", "catapult", "battering_ram", "siege_tower",
        "caravan", "pack_pony", "cart", "pack", "burden", "tools", "ox", "hydra", "basilisk", "war_mammoth", "brood_mother", "swamp_leviathan",
        "ship", "fishing_boat", "schooner", "bombard_ship", "pirate_sloop",
    };

    /// <summary>Models whose limbs need other measures than the usual ones: the broad troll.</summary>
    private static readonly Dictionary<string, Limbs> LimbsOf = new()
    {
        ["troll"] = new Limbs { Width = 0.16f },
        ["knight"] = new Limbs { WeaponLowX = true },
        ["elves/worker"] = new Limbs { WeaponLowX = true },
        ["reptilians/worker"] = new Limbs { WeaponLowX = true },
        ["enchanter"] = new Limbs { WeaponLowX = false },
    };

    /// <summary>Where an imported model comes from, kept so it can be cut into limbs once the rigs are made.</summary>
    internal sealed record ImportSource(string Path, (int X0, int Y0, int Z0, int X1, int Y1, int Z1, FineMaterial M)[]? Glows, Color[]? Lit, int Lift = 0);

    /// <summary>The part each voxel of a model belongs to (<see cref="NoPart"/> for empty), its parts' roles and pivots (sculpt units).</summary>
    internal sealed class Cut
    {
        public required sbyte[] Part;
        public required Role[] Roles;
        public required Vector3[] Pivots;
    }

    internal const sbyte NoPart = -1;

    /// <summary>Whether beasts with rigs of their own are given their bones (--beasts=off draws them in one piece, as they were).</summary>
    public static bool Beasts = true;

    /// <summary>Models cut into limbs as the rigs were made.</summary>
    public static int LimbedCount { get; private set; }

    /// <summary>
    /// The rigs with every humanoid imported model cut into limbs (see the class summary); the rest as they are.
    /// </summary>
    private static Dictionary<string, RigDef> Limbed(Dictionary<string, RigDef> rigs)
    {
        var names = new List<string>(rigs.Keys);
        foreach (var name in names)
        {
            var def = rigs[name];
            if (def.Source is not { } src) continue;
            if (Unlimbed.Contains(name))
            {
                // A beast on four legs with bones of its own (scripts/rig-beast.py): its legs, back, neck and tail move.
                if (Beasts && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } body && Beast(name, def, src, body) is { } beast)
                {
                    rigs[name] = beast;
                    continue;
                }
                // One on many legs with bones of its own (scripts/rig-crawler.py): every leg steps, its head and abdomen move.
                if (Crawlers && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } trunk && Crawler(name, def, src, trunk) is { } crawler)
                {
                    rigs[name] = crawler;
                    continue;
                }
                // One on no legs with bones of its own (scripts/rig-serpent.py): it winds along, its neck, head and jaw move.
                if (Serpents && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } length && Serpent(name, def, src, length) is { } serpent)
                {
                    rigs[name] = serpent;
                    continue;
                }
                // One that hangs in the air with bones of its own (scripts/rig-hoverer.py): its wings beat, its legs hang, its sting curls under.
                if (Hoverers && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } aloft && Hoverer(name, def, src, aloft) is { } hoverer)
                {
                    rigs[name] = hoverer;
                    continue;
                }
                // A machine with moving parts (scripts/restyle/machines.py): its wheels turn, its arm, log or storeys work.
                if (Machines && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } built && Machine(def, src, built) is { } machine)
                {
                    rigs[name] = machine;
                    continue;
                }
                // A low-poly beast or rider drawn as one piece.
                if (def.Mesh is { } whole && Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift) is { } one)
                    def.Meshes = step => step switch
                    {
                        1 => MeshParts(whole.Near, one, null, 1, 0),
                        2 => MeshParts(whole.Middle, one, null, 1, 0),
                        _ => null,
                    };
                continue;
            }
            var g = Prepared(src.Path, src.Glows, src.Lit, lift: src.Lift);
            if (g == null) continue;
            // A rigged low-poly unit: its bones come from its rig file, elbows, knees and all.
            if (Rigged(def, src, g) is { } rigged)
            {
                rigs[name] = rigged;
                continue;
            }
            if (CutLimbs(g, LimbsOf.GetValueOrDefault(name) ?? new Limbs()) is not { } cut) continue;
            rigs[name] = new RigDef
            {
                Roles = cut.Roles, Pivots = cut.Pivots, Build = step => Fill(g, step, cut.Part, cut.Roles.Length),
                Scenery = def.Scenery, StrideBlocks = def.StrideBlocks, Bob = def.Bob, Far = def.Far, Source = src,
                LegSwing = 0.65f, ArmSwing = 0.4f, Mesh = def.Mesh,
            };
            // A low-poly unit: its triangles cut along the same lines as its voxels, close up and further out.
            if (def.Mesh is { } files)
            {
                int body = Math.Max(0, Array.IndexOf(cut.Roles, Role.Body));
                rigs[name].Meshes = step => step switch
                {
                    1 => MeshParts(files.Near, g, cut.Part, cut.Roles.Length, body),
                    2 => MeshParts(files.Middle, g, cut.Part, cut.Roles.Length, body),
                    _ => null,
                };
            }
            LimbedCount++;
        }
        return rigs;
    }

    /// <summary>
    /// Cuts imported model <paramref name="g"/> into limbs (see the class summary): the part of each voxel, and the
    /// parts' roles and pivots, leaving out any part with no voxels. Null if it does not stand like a person.
    /// </summary>
    internal static Cut? CutLimbs(ImportedGrid g, Limbs m)
    {
        int nx = g.X, ny = g.Y, nz = g.Z;
        int lo = g.Lowest, top = -1;
        var xs = new List<int>();
        for (int z = 0; z < nz; z++)
        for (int y = 0; y < ny; y++)
        for (int x = 0; x < nx; x++)
            if (g.Cells[x + nx * (y + ny * z)] != 0) top = Math.Max(top, y);
        if (top < 0) return null;
        float all = top - lo + 1;
        // Its middle across, from the trunk (the middle third of its height): a weapon to one side tips it little.
        float cx = Median(g, v => v.y >= lo + 0.3f * all && v.y <= lo + 0.6f * all, v => v.x);
        // Its height, up to the top of its head: what is over its middle, not a spear or staff held up beside it.
        float middle = Math.Max(2f, 0.08f * all);
        int head = lo;
        Each(g, (x, y, z) => { if (MathF.Abs(x - cx) <= middle) head = Math.Max(head, y); });
        float h = head - lo + 1;
        if (h < 16) return null;
        // The middle of the head, across and front to back: the body's middle, whatever it carries on its back.
        bool InHead((int x, int y, int z) v, float half) => v.y >= lo + 0.74f * h && v.y <= lo + 0.88f * h && MathF.Abs(v.x - cx) <= half * h;
        float hx = Median(g, v => InHead(v, 0.15f), v => v.x);
        if (!float.IsNaN(hx)) cx = hx;
        float cz = Median(g, v => InHead(v, 0.1f), v => v.z);
        if (float.IsNaN(cz)) cz = Median(g, v => v.y >= lo + 0.3f * all && v.y <= lo + 0.6f * all, v => v.z);
        float width = m.Width * h, neck = lo + m.Neck * h, hip = lo + m.Hip * h, back = cz - m.Back * h, hand = lo + m.Hand * h;
        // Legs standing apart: some rows below the hips with a gap between them, near the middle.
        int gaps = 0, c0 = (int)MathF.Round(cx - 2.5f);
        for (int y = lo; y < (int)hip; y++)
        {
            bool gap = false;
            for (int x = Math.Max(0, c0); x < Math.Min(nx, c0 + 6) && !gap; x++)
            {
                bool any = false;
                for (int z = 0; z < nz && !any; z++) any = g.Cells[x + nx * (y + ny * z)] != 0;
                gap = !any;
            }
            if (gap) gaps++;
        }
        bool legs = gaps > 0.12f * h;

        const sbyte LegL = 0, LegR = 1, Body = 2, Head = 3, ArmL = 4, ArmR = 5;
        var part = new sbyte[g.Cells.Length];
        Array.Fill(part, NoPart);
        bool Side(int x, int z) => MathF.Abs(x - cx) > width && z >= back;
        var queue = new Queue<int>();
        // Legs standing wide are further to the side than the body is wide too: grown up from the feet to the hips
        // first, so an arm grown down through its hand stops at them rather than taking the leg with it.
        if (legs)
        {
            float spread = 1.8f * width;
            int ground = lo + Math.Max(2, (int)(0.04f * h));
            for (int z = 0; z < nz; z++)
            for (int y = lo; y <= ground && y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                int k = x + nx * (y + ny * z);
                if (g.Cells[k] == 0 || MathF.Abs(x - cx) > spread) continue;
                part[k] = x < cx ? LegL : LegR;
                queue.Enqueue(k);
            }
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                int x = k % nx, y = k / nx % ny, z = k / (nx * ny);
                for (int d = 0; d < 6; d++)
                {
                    int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                    if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz || ay >= hip) continue;
                    int j = ax + nx * (ay + ny * az);
                    if (part[j] != NoPart || g.Cells[j] == 0 || MathF.Abs(ax - cx) > spread || (ax < cx) != (x < cx)) continue;
                    part[j] = part[k];
                    queue.Enqueue(j);
                }
            }
        }
        // Arms: grown from what is to the side between the hands and the neck, along what touches it to the side.
        for (int z = 0; z < nz; z++)
        for (int y = (int)MathF.Ceiling(hand); y < neck && y < ny; y++)
        for (int x = 0; x < nx; x++)
        {
            int k = x + nx * (y + ny * z);
            if (g.Cells[k] == 0 || part[k] != NoPart || !Side(x, z)) continue;
            part[k] = x < cx ? ArmL : ArmR;
            queue.Enqueue(k);
        }
        while (queue.Count > 0)
        {
            int k = queue.Dequeue();
            int x = k % nx, y = k / nx % ny, z = k / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz) continue;
                int j = ax + nx * (ay + ny * az);
                if (part[j] != NoPart || g.Cells[j] == 0 || !Side(ax, az)) continue;
                part[j] = part[k];
                queue.Enqueue(j);
            }
        }
        var count = new int[6];
        for (int k = 0; k < part.Length; k++)
        {
            if (g.Cells[k] == 0) continue;
            if (part[k] == NoPart)
            {
                int x = k % nx, y = k / nx % ny, z = k / (nx * ny);
                part[k] = y >= neck && z >= back && MathF.Abs(x - cx) <= width + 0.06f * h ? Head
                    : legs && y < hip && z >= back ? (x < cx ? LegL : LegR)
                    : Body;
            }
            count[part[k]]++;
        }
        if (count[ArmL] + count[ArmR] == 0) return null;
        // The weapon arm reaches furthest from its shoulder.
        float shoulderY = neck - 0.04f * h;
        var reach = new float[6];
        Each(g, (x, y, z) =>
        {
            int p = part[x + nx * (y + ny * z)];
            if (p == ArmL || p == ArmR) reach[p] = MathF.Max(reach[p], new Vector2(y - shoulderY, z - cz).Length() + 0.25f * MathF.Abs(x - cx));
        });
        sbyte weapon = m.WeaponLowX is { } low ? (low ? ArmL : ArmR) : reach[ArmR] >= reach[ArmL] ? ArmR : ArmL, free = weapon == ArmR ? ArmL : ArmR;
        // Sculpt units: x and z from the middle of the file's grid, y from its lowest voxel (see Imported).
        float ox = nx / 2f, oz = nz / 2f;
        var roles = new List<Role>();
        var pivots = new List<Vector3>();
        var renumber = new sbyte[6];
        void Add(sbyte p, Role role, float px, float py)
        {
            renumber[p] = NoPart;
            if (count[p] == 0) return;
            renumber[p] = (sbyte)roles.Count;
            roles.Add(role);
            pivots.Add(new Vector3(px - ox, py - lo, cz - oz));
        }
        Add(LegL, Role.LegA, cx - width / 2, hip);
        Add(LegR, Role.LegB, cx + width / 2, hip);
        Add(Body, Role.Body, cx, hip);
        Add(Head, Role.Head, cx, neck);
        Add(free, Role.ArmA, free == ArmL ? cx - width : cx + width, shoulderY);
        Add(weapon, Role.ArmB, weapon == ArmL ? cx - width : cx + width, shoulderY);
        for (int k = 0; k < part.Length; k++)
            if (part[k] != NoPart) part[k] = renumber[part[k]];
        return new Cut { Part = part, Roles = roles.ToArray(), Pivots = pivots.ToArray() };
    }

    private static void Each(ImportedGrid g, Action<int, int, int> visit)
    {
        for (int z = 0; z < g.Z; z++)
        for (int y = 0; y < g.Y; y++)
        for (int x = 0; x < g.X; x++)
            if (g.Cells[x + g.X * (y + g.Y * z)] != 0) visit(x, y, z);
    }

    /// <summary>The median of <paramref name="of"/> over the voxels <paramref name="where"/> holds for; NaN if none.</summary>
    private static float Median(ImportedGrid g, Func<(int x, int y, int z), bool> where, Func<(int x, int y, int z), int> of)
    {
        var values = new List<int>();
        Each(g, (x, y, z) => { if (where((x, y, z))) values.Add(of((x, y, z))); });
        if (values.Count == 0) return float.NaN;
        values.Sort();
        return values[values.Count / 2];
    }
}
