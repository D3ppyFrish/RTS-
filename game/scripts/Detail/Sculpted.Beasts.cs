using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The bones of a beast on four legs (see <see cref="BeastSkeleton"/>). A leg's side is where it is on the model:
/// <c>L</c> towards -x, <c>R</c> towards +x (the model faces +z). One that goes on its hind legs alone (the raptor)
/// has the same bones: its forelegs are its arms.
/// </summary>
public enum BeastBone
{
    /// <summary>The hindquarters: the root, carrying the hind legs and the tail.</summary>
    Hind,
    /// <summary>The forequarters, turning about the waist: the forelegs and the neck.</summary>
    Fore,
    Neck, Head, Tail,
    ForeUpL, ForeLoL, ForeUpR, ForeLoR,
    HindUpL, HindLoL, HindUpR, HindLoR,
    /// <summary>The rider on its back, where it has one: body, arms and all it holds, turning where it sits on the forequarters. Its legs are the beast's.</summary>
    Rider,
    /// <summary>The rider's head, on its body.</summary>
    RiderHead,
    /// <summary>
    /// A beast with more heads than one (the hydra): each neck is two bones, so it bends in the middle as a snake's
    /// does. This is the upper half of <see cref="Neck"/>, which <see cref="Head"/> is then on.
    /// </summary>
    NeckUp,
    /// <summary>Its neck on the -x side, lower and upper, and the head on it.</summary>
    Neck2, Neck2Up, Head2,
    /// <summary>Its neck on the +x side, lower and upper, and the head on it.</summary>
    Neck3, Neck3Up, Head3,
    /// <summary>A rider's own tail (a lizard's), on its body where it sits: it trails along its mount's back.</summary>
    RiderTail,
    /// <summary>A rider's weapon arm: its upper arm on its body, its forearm on that, and its fist with what it holds on that.</summary>
    RiderArm, RiderFore, RiderWeapon,
    /// <summary>Its other arm: its upper arm on its body, and its forearm with its hand on that, and its shield where it has one.</summary>
    RiderOff, RiderOffFore,
}

/// <summary>How a beast strikes: what its blows look like (<see cref="DetailedUnits"/>).</summary>
public enum BeastBlow
{
    /// <summary>Crouches and springs at its foe's throat: wolves and hounds.</summary>
    Bite,
    /// <summary>Lowers its head, drives in and throws it up: tusks and antlers.</summary>
    Gore,
    /// <summary>Rears and strikes with its forefeet.</summary>
    Rear,
    /// <summary>A horse under a rider who does the striking: gathers itself and surges in under the blow.</summary>
    Ridden,
    /// <summary>A centaur with a lance: its own body drawn back and turned, then thrown forward behind the point.</summary>
    Thrust,
    /// <summary>A centaur with a bow: turned side on and leaning back as it draws, rocked as it looses.</summary>
    Loose,
    /// <summary>
    /// One with more heads than one (the hydra): it stands its ground and its heads do the striking, each drawn back
    /// on its neck and thrown down at its own foe, one after the other.
    /// </summary>
    Heads,
    /// <summary>
    /// One on two legs under a rider (the raptor): sinks on its haunches with its neck coiled back, then throws itself
    /// in low, jaws first, under its rider's spear, its tail flung up behind to balance it.
    /// </summary>
    Snap,
}

/// <summary>How the rider on a beast strikes (<see cref="DetailedUnits"/>): with its whole body, and with the arm its weapon is in where that is on bones of its own.</summary>
public enum RiderBlow
{
    /// <summary>Nobody on its back.</summary>
    None,
    /// <summary>Sits back, then leans far in behind a lance or a spear as its mount surges.</summary>
    Lance,
    /// <summary>Turns and leans back to one side, then cuts down across its mount's neck.</summary>
    Slash,
}

/// <summary>
/// A beast's bones (<c>game/models/lowpoly/*.beast.gz</c>, made offline by <c>scripts/rig-beast.py</c> from its
/// triangles): hindquarters and forequarters, which turn about the waist so the back bends, a neck, a head and a
/// tail, and each leg as an upper and a lower bone with a joint between them, so a foot can be put where the
/// ground is and the leg folds to reach it. As for a rigged person (<see cref="Skeleton"/>), the tool also says how
/// far each corner of each triangle follows the bone above its own, so the skin bends at a joint.
///
/// A beast that is ridden (a horse and its lancer, a wolf and its orc) is one model: the tool tells the rider from
/// its mount, and the rider is two more bones, its body and its head, a third where it has a tail of its own
/// (<see cref="BeastBone.RiderTail"/>), and five for its two arms and its weapon (<see cref="BeastBone.RiderArm"/> to
/// <see cref="BeastBone.RiderOffFore"/>; see <c>DetailedUnits.Saddle.cs</c>). A centaur has the bones of a beast and no more: its own body from the waist
/// up is its neck, and its head its head.
///
/// A beast on two legs (the raptor) has the same bones: the tool follows its arms up from their claws as it does a
/// leg from its foot, and the game finds that they end in the air (<see cref="DetailedUnits"/>).
///
/// A beast with three heads (the hydra) has three necks on its forequarters, each of two bones
/// (<see cref="BeastBone.Neck"/> and <see cref="BeastBone.NeckUp"/>, and so on) with its head on the upper one.
/// </summary>
public sealed class BeastSkeleton
{
    public const int Bones = 28;

    /// <summary>The bones of each neck of a beast with more heads than one: lower, upper, head. The one in the middle first.</summary>
    public static readonly (BeastBone Lower, BeastBone Upper, BeastBone Head)[] Necks =
    {
        (BeastBone.Neck, BeastBone.NeckUp, BeastBone.Head), (BeastBone.Neck2, BeastBone.Neck2Up, BeastBone.Head2),
        (BeastBone.Neck3, BeastBone.Neck3Up, BeastBone.Head3),
    };

    /// <summary>The part each bone is drawn from, -1 for none (a beast with no tail).</summary>
    public int[] Part = new int[Bones];
    /// <summary>The bone of each part.</summary>
    public BeastBone[] BoneOf = Array.Empty<BeastBone>();
    /// <summary>The joint each bone turns about and its far end, as the model stands (sculpt units, x and z from its middle, y from its feet).</summary>
    public Vector3[] Joint = new Vector3[Bones], End = new Vector3[Bones];
    /// <summary>Half the width of its trunk (sculpt units): how high its back lies when it is down on its side.</summary>
    public float Flank;
    /// <summary>The top of its forequarters with what they carry: a howdah's crew (sculpt units).</summary>
    public Vector3 Perch;
    /// <summary>The top of its back over its waist, where a pack is roped on (sculpt units, as the model stands).</summary>
    public Vector3 Back;
    /// <summary>How far out to a side of its middle its rider reaches (sculpt units; 0 with no rider): an axe held out at arm's length.</summary>
    public float RiderReach;
    public BeastBlow Blow;
    /// <summary>It puts its head down to the ground now and then while it stands: grazing, rooting.</summary>
    public bool Grazes;
    /// <summary>How the rider on its back strikes, if it has one.</summary>
    public RiderBlow Rider;
    /// <summary>The way its rider's shield faces as the model stands (length 1); none (zero) without one.</summary>
    public Vector3 Shield;
    /// <summary>Its neck is a body that stands upright on its shoulders: a centaur.</summary>
    public bool Upright;

    /// <summary>Whether it has more heads than one, each on a neck of two bones.</summary>
    public bool ManyHeaded => Part[(int)BeastBone.NeckUp] >= 0;

    /// <summary>The bone above <paramref name="b"/> in this beast (its head is on the upper half of its neck where the neck has two).</summary>
    public BeastBone Parent(BeastBone b) => b switch
    {
        BeastBone.Hind or BeastBone.Fore or BeastBone.Tail or BeastBone.HindUpL or BeastBone.HindUpR => BeastBone.Hind,
        BeastBone.Neck or BeastBone.Neck2 or BeastBone.Neck3 or BeastBone.ForeUpL or BeastBone.ForeUpR or BeastBone.Rider => BeastBone.Fore,
        BeastBone.Head => ManyHeaded ? BeastBone.NeckUp : BeastBone.Neck,
        BeastBone.NeckUp => BeastBone.Neck,
        BeastBone.Neck2Up => BeastBone.Neck2, BeastBone.Head2 => BeastBone.Neck2Up,
        BeastBone.Neck3Up => BeastBone.Neck3, BeastBone.Head3 => BeastBone.Neck3Up,
        BeastBone.RiderHead or BeastBone.RiderTail or BeastBone.RiderArm or BeastBone.RiderOff => BeastBone.Rider,
        BeastBone.RiderFore => BeastBone.RiderArm, BeastBone.RiderWeapon => BeastBone.RiderFore,
        BeastBone.RiderOffFore => BeastBone.RiderOff,
        BeastBone.ForeLoL => BeastBone.ForeUpL, BeastBone.ForeLoR => BeastBone.ForeUpR,
        BeastBone.HindLoL => BeastBone.HindUpL,
        _ => BeastBone.HindUpR,
    };
}

public static partial class Sculpted
{
    /// <summary>How each beast strikes (a bite without), those that graze, and how the rider on it strikes.</summary>
    private static readonly Dictionary<string, (BeastBlow Blow, bool Grazes, RiderBlow Rider)> BeastWays = new()
    {
        ["boar"] = (BeastBlow.Gore, true, RiderBlow.None),
        ["deer"] = (BeastBlow.Gore, true, RiderBlow.None),
        ["pack_pony"] = (BeastBlow.Rear, true, RiderBlow.None),
        ["caravan"] = (BeastBlow.Rear, true, RiderBlow.None),
        ["ox"] = (BeastBlow.Gore, false, RiderBlow.None),
        // The blight brute walks on its knuckles and rears to hammer down with them.
        ["blight_brute"] = (BeastBlow.Rear, false, RiderBlow.None),
        // Horses carry the blow in; a wolf, a boar and a stag strike with their riders.
        ["rider"] = (BeastBlow.Ridden, false, RiderBlow.Lance),
        ["lancer"] = (BeastBlow.Ridden, false, RiderBlow.Lance),
        ["dune_lancer"] = (BeastBlow.Ridden, false, RiderBlow.Lance),
        ["grave_rider"] = (BeastBlow.Ridden, false, RiderBlow.Lance),
        ["horselord"] = (BeastBlow.Ridden, false, RiderBlow.Slash),
        ["dune_captain"] = (BeastBlow.Ridden, false, RiderBlow.Slash),
        ["outrider"] = (BeastBlow.Ridden, false, RiderBlow.Slash),
        ["dune_outrider"] = (BeastBlow.Ridden, false, RiderBlow.Slash),
        ["wolf_rider"] = (BeastBlow.Bite, false, RiderBlow.Lance),
        ["tusker"] = (BeastBlow.Gore, false, RiderBlow.Slash),
        ["orcs/rider"] = (BeastBlow.Gore, false, RiderBlow.Slash),
        ["wild_huntsman"] = (BeastBlow.Gore, false, RiderBlow.Lance),
        ["centaur_lancer"] = (BeastBlow.Thrust, false, RiderBlow.None),
        ["centaur_archer"] = (BeastBlow.Loose, false, RiderBlow.None),
        // The war mammoth throws its tusks up under what is in front of it; the swamp leviathan bites, as most do.
        ["war_mammoth"] = (BeastBlow.Gore, false, RiderBlow.None),
        // The hydra's three heads bite one after the other.
        ["hydra"] = (BeastBlow.Heads, false, RiderBlow.None),
        // The basilisk bites, low and sideways.
        ["basilisk"] = (BeastBlow.Bite, false, RiderBlow.None),
        // The raptor bites under its rider's spear.
        ["raptor_rider"] = (BeastBlow.Snap, false, RiderBlow.Lance),
    };

    /// <summary>The riders with a shield on their other arm, and the way it faces as they are modelled: held before the chest, or hung at the side.</summary>
    private static readonly Dictionary<string, Vector3> RiderShields = new()
    {
        ["rider"] = new(0f, 0f, 1f), ["lancer"] = new(1f, 0f, 0f), ["dune_lancer"] = new(1f, 0f, 0f),
    };

    /// <summary>Low-poly beasts given bones as the rigs were made (see <see cref="Limbed"/>).</summary>
    public static int BeastCount { get; private set; }

    /// <summary>A beast's rig file as read (see <see cref="BeastSkeleton"/>): parts are numbered from 1 in the order of <see cref="BeastBone"/>, 0 for none.</summary>
    private sealed class BeastFile
    {
        public bool[] Has = new bool[BeastSkeleton.Bones];
        public Vector3[] Joint = new Vector3[BeastSkeleton.Bones], End = new Vector3[BeastSkeleton.Bones];
        public int X, Y, Z;
        public byte[] Part = Array.Empty<byte>();
        public byte[][] TrianglePart = new byte[2][], Weight = new byte[2][];
    }

    /// <summary>
    /// The beast rig file at <paramref name="path"/>: "RIGB", version 1, the height and the length (file voxels), its
    /// bones (a kind, the kind above it, its joint and its far end), a part for every voxel of the voxel copy, and
    /// for the triangles close up and further out, in their files' order, a part each and a weight a corner. Null
    /// if there is none.
    /// </summary>
    private static BeastFile? ReadBeast(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        var d = Unzipped(path);
        if (d == null || d.Length < 32 || d[0] != 'R' || d[1] != 'I' || d[2] != 'G' || d[3] != 'B' || BitConverter.ToInt32(d, 4) != 1)
        {
            GD.PrintErr($"Beast rig {path} is not a RIGB file of version 1");
            return null;
        }
        int o = 16; // past the height and the length: the joints say as much
        float F() { float v = BitConverter.ToSingle(d, o); o += 4; return v; }
        int I() { int v = BitConverter.ToInt32(d, o); o += 4; return v; }
        Vector3 V() => new(F(), F(), F());
        var r = new BeastFile();
        int bones = I();
        if (bones < 0 || o + bones * 32 + 12 > d.Length) return null;
        for (int k = 0; k < bones; k++)
        {
            int kind = I();
            I(); // the bone above it: BeastSkeleton.Parent has it
            var (joint, end) = (V(), V());
            if (kind < 0 || kind >= BeastSkeleton.Bones) continue;
            (r.Has[kind], r.Joint[kind], r.End[kind]) = (true, joint, end);
        }
        r.X = I(); r.Y = I(); r.Z = I();
        int cells = r.X * r.Y * r.Z;
        if (cells <= 0 || o + cells > d.Length) return null;
        r.Part = d.AsSpan(o, cells).ToArray();
        o += cells;
        for (int m = 0; m < 2; m++)
        {
            if (o + 4 > d.Length) return null;
            int n = I();
            if (n < 0 || o + 4 * n > d.Length) return null;
            r.TrianglePart[m] = d.AsSpan(o, n).ToArray();
            r.Weight[m] = d.AsSpan(o + n, 3 * n).ToArray();
            o += 4 * n;
        }
        return r;
    }

    /// <summary>
    /// Under a rider, a slice across the trunk counts towards its flank only if it holds at least one part in this
    /// many of what the fullest slice holds: the rider's legs out to the side are thin beside the trunk itself.
    /// </summary>
    private const int FlankShare = 5;

    /// <summary>
    /// Low-poly beast <paramref name="def"/> (<paramref name="name"/>), whose voxel copy is <paramref name="g"/>, with
    /// the bones of its beast rig file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Beast(string name, RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".beast.gz";
        if (ReadBeast(path) is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Beast rig {path} is for a model of another size: make it again with scripts/rig-beast.py");
            return null;
        }
        // Everything but a tail, a rider and more heads than one it must have; a rider's head with its body (and its
        // tail and its arms, both of them whole, only with those), and more heads all together, every neck of them whole.
        for (int b = 0; b <= (int)BeastBone.HindLoR; b++)
            if (!file.Has[b] && (BeastBone)b != BeastBone.Tail) return null;
        if (file.Has[(int)BeastBone.Rider] != file.Has[(int)BeastBone.RiderHead]) return null;
        if (file.Has[(int)BeastBone.RiderTail] && !file.Has[(int)BeastBone.Rider]) return null;
        for (int b = (int)BeastBone.RiderArm; b <= (int)BeastBone.RiderOffFore; b++)
            if (file.Has[b] != file.Has[(int)BeastBone.RiderArm] || file.Has[b] && !file.Has[(int)BeastBone.Rider]) return null;
        for (int b = (int)BeastBone.Neck2; b <= (int)BeastBone.Head3; b++)
            if (file.Has[b] != file.Has[(int)BeastBone.NeckUp]) return null;
        // What a people rides is its own, if it has its own here.
        string kind = BeastWays.ContainsKey(name) ? name : name[(name.LastIndexOf('/') + 1)..];
        var ways = BeastWays.GetValueOrDefault(kind);
        var sk = new BeastSkeleton
        {
            Blow = ways.Blow, Grazes = ways.Grazes, Upright = ways.Blow is BeastBlow.Thrust or BeastBlow.Loose,
            // A rider nobody has said anything about leans in behind whatever it holds.
            Rider = !file.Has[(int)BeastBone.Rider] ? RiderBlow.None : ways.Rider == RiderBlow.None ? RiderBlow.Lance : ways.Rider,
            Shield = file.Has[(int)BeastBone.RiderArm] ? RiderShields.GetValueOrDefault(kind) : Vector3.Zero,
        };
        float ox = g.X / 2f, oz = g.Z / 2f;
        var bones = new List<BeastBone>();
        for (int b = 0; b < BeastSkeleton.Bones; b++)
        {
            sk.Part[b] = file.Has[b] ? bones.Count : -1;
            if (!file.Has[b]) continue;
            bones.Add((BeastBone)b);
            sk.Joint[b] = new Vector3(file.Joint[b].X - ox, file.Joint[b].Y - g.Lowest, file.Joint[b].Z - oz);
            sk.End[b] = new Vector3(file.End[b].X - ox, file.End[b].Y - g.Lowest, file.End[b].Z - oz);
        }
        sk.BoneOf = bones.ToArray();
        // The file's parts as ours: what is of a bone it does not have goes with the hindquarters.
        var partOf = new sbyte[BeastSkeleton.Bones + 1];
        var own = new bool[BeastSkeleton.Bones + 1];
        partOf[0] = NoPart;
        for (int b = 0; b < BeastSkeleton.Bones; b++)
        {
            partOf[b + 1] = (sbyte)(sk.Part[b] >= 0 ? sk.Part[b] : 0);
            own[b + 1] = sk.Part[b] >= 0;
        }
        var part = new sbyte[file.Part.Length];
        int lowX = g.X, highX = -1;
        var across = new int[g.X];
        int top = -1, forePart = sk.Part[(int)BeastBone.Fore];
        for (int k = 0; k < part.Length; k++)
        {
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], BeastSkeleton.Bones)] is var p && p >= 0 ? p : (sbyte)0;
            if (part[k] != sk.Part[(int)BeastBone.Hind] && part[k] != sk.Part[(int)BeastBone.Fore]) continue;
            int x = k % g.X;
            (lowX, highX) = (Math.Min(lowX, x), Math.Max(highX, x));
            across[x]++;
            if (part[k] == forePart) top = Math.Max(top, k / g.X % g.Y);
        }
        // Its perch is the middle of whatever is in the topmost seventh of that.
        var perch = Vector3.Zero;
        int perched = 0, from = top - (top - g.Lowest) / 7;
        for (int k = 0; k < part.Length; k++)
            if (part[k] == forePart && k / g.X % g.Y >= from) (perch, perched) = (perch + new Vector3(k % g.X + 0.5f - ox, k / g.X % g.Y - g.Lowest, k / (g.X * g.Y) + 0.5f - oz), perched + 1);
        sk.Perch = perched > 0 ? perch / perched : sk.Joint[(int)BeastBone.Fore];
        // The top of its back in the middle, where a pack lies: over the waist, along its spine.
        int spineX = g.X / 2, spineZ = Math.Clamp((int)(sk.Joint[(int)BeastBone.Fore].Z + oz), 1, g.Z - 2), spineY = g.Lowest;
        for (int x = spineX - 1; x <= spineX; x++)
            for (int z = spineZ - 1; z <= spineZ + 1; z++)
                for (int y = g.Y - 1; y > spineY; y--)
                    if (part[x + g.X * (y + g.Y * z)] >= 0) { spineY = y; break; }
        sk.Back = new Vector3(0f, spineY + 1 - g.Lowest, spineZ + 0.5f - oz);
        int riderPart = sk.Part[(int)BeastBone.Rider];
        if (riderPart >= 0)
            for (int k = 0; k < part.Length; k++)
                if (part[k] == riderPart || part[k] >= 0 && bones[part[k]] >= BeastBone.RiderArm) sk.RiderReach = Math.Max(sk.RiderReach, MathF.Abs(k % g.X + 0.5f - ox));
        if (file.Has[(int)BeastBone.Rider] && highX >= lowX)
        {
            // Its rider's legs are its own (they grip its sides) and stand out from them, feet and stirrups furthest:
            // its flank is where its trunk itself ends, not what it would lie propped up on.
            int most = 0;
            for (int x = lowX; x <= highX; x++) most = Math.Max(most, across[x]);
            while (lowX < highX && across[lowX] * FlankShare < most) lowX++;
            while (highX > lowX && across[highX] * FlankShare < most) highX--;
        }
        sk.Flank = Math.Max(0f, (highX - lowX + 1) / 2f);
        int parts = bones.Count;
        var pivots = new Vector3[parts];
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++)
        {
            pivots[p] = sk.Joint[(int)bones[p]];
            roles[p] = bones[p] == BeastBone.Hind ? Role.Body : Role.Fixed;
        }
        var rig = new RigDef
        {
            Roles = roles, Pivots = pivots, Build = step => Fill(g, step, part, parts),
            Scenery = def.Scenery, StrideBlocks = def.StrideBlocks, Bob = def.Bob, Far = def.Far, Source = src,
            Mesh = files, Beast = sk, Man = def.Man, Floor = g.Lowest,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots, own),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots, own),
            _ => null,
        };
        BeastCount++;
        return rig;
    }
}
