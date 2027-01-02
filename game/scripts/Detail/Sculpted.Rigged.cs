using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The bones of a rigged unit (see <see cref="Skeleton"/>). An arm or a leg's side is where it is on the model:
/// <c>L</c> towards -x, <c>R</c> towards +x (the model faces +z, so <c>R</c> is its own left hand).
/// </summary>
public enum RigBone
{
    Pelvis, Chest, Head,
    UpperArmL, ForearmL, HandL,
    UpperArmR, ForearmR, HandR,
    ThighL, ShinL, ThighR, ShinR,
    /// <summary>Wings on the back (a fairy's), each side's turning about where it grows from the back.</summary>
    WingL, WingR,
    /// <summary>
    /// One that sits astride its neck (the giant rider's orc): its body with its legs, turning on the chest about where
    /// it sits; its head; and its weapon arm with what that holds, turning about its shoulder.
    /// </summary>
    Rider, RiderHead, RiderArm,
    /// <summary>A tail, from its root on the hips to its tip, each piece turning on the one before it (see <c>DetailedUnits.Tails.cs</c>).</summary>
    Tail1, Tail2, Tail3, Tail4, Tail5,
}

/// <summary>What a rigged unit has in a hand or on an arm.</summary>
public enum Held
{
    Nothing,
    /// <summary>A weapon, tool, staff or bow gripped in the fist: a part of its own with the hand, turned at the wrist.</summary>
    Rod,
    /// <summary>A shield on the forearm: one part with it.</summary>
    Shield,
}

/// <summary>
/// A rigged low-poly unit's bones (<c>game/models/lowpoly/*.rig.gz</c>, made offline by <c>scripts/rig-lowpoly.py</c>
/// from the unit's triangles): hips, chest and head, each arm as upper arm, forearm and (holding something) hand,
/// each leg as thigh and shin, with the joints they turn about. With joints in the right places the arms and legs
/// bend, so a hand or a foot can be put where a motion wants it (<see cref="DetailedUnits"/>), and the tool also
/// says how far each corner of each triangle follows the bone above its own, so the skin bends at a joint rather
/// than opening. One with wings on its back (the Fey's) has a bone for each side's too, which the chest carries
/// (<see cref="WingRoot"/>). One with a rider astride its neck (the giant rider) has three more for the rider, which
/// the chest carries too (<see cref="Seat"/>): the tool takes the rider off first, and rigs what is left as a person.
/// One with a tail (lizardfolk, ratfolk, kobolds, gargoyles, the dragon) has it as a chain of five on its hips
/// (<see cref="TailJoint"/>).
/// </summary>
public sealed class Skeleton
{
    public const int Bones = 23, TailPieces = 5;

    /// <summary>The part each bone is drawn from, -1 for none (a hand with nothing in it is part of its forearm; a robe hides the thighs).</summary>
    public int[] Part = new int[Bones];
    /// <summary>The bone of each part.</summary>
    public RigBone[] BoneOf = Array.Empty<RigBone>();

    // Joints as the model stands (sculpt units, x and z from its middle, y from its feet); sides -x then +x.
    public Vector3 Waist, Neck;
    public Vector3[] Shoulder = new Vector3[2], Elbow = new Vector3[2], Wrist = new Vector3[2], Tip = new Vector3[2];
    public Vector3[] Hip = new Vector3[2], Knee = new Vector3[2], Ankle = new Vector3[2];
    public bool[] HasArm = new bool[2], HasLeg = new bool[2];
    /// <summary>Where each side's wings grow from the back, for one that has them (<see cref="HasWing"/>).</summary>
    public Vector3[] WingRoot = new Vector3[2];
    public bool[] HasWing = new bool[2];
    /// <summary>
    /// For one with a rider astride its neck (<see cref="HasRider"/>): where the rider turns on the chest, where its
    /// head turns on it, and where its weapon arm does (each only if it has that part of its own).
    /// </summary>
    public Vector3 Seat, RiderNeck, RiderShoulder;
    public bool HasRider, HasRiderHead, HasRiderArm;
    /// <summary>For one with a tail (<see cref="HasTail"/>): where each piece of it starts, and its tip; and how thick it is (half across, on the whole).</summary>
    public Vector3[] TailJoint = new Vector3[TailPieces + 1];
    public bool HasTail;
    public float TailThick;

    /// <summary>The side (0 for -x, 1 for +x) of the arm with the weapon.</summary>
    public int Weapon;
    public Held[] Item = new Held[2];
    /// <summary>A rod's line from the grip to its far end; a shield's face, out from the arm.</summary>
    public Vector3[] ItemAxis = new Vector3[2];
    /// <summary>The front of its face and the middle of its breast.</summary>
    public Vector3 Snout, Breast;
    /// <summary>
    /// Where goods it carries rest on it (see <c>DetailedUnits.Burdens.cs</c>): the top of each shoulder, how far back its
    /// back is and how far out its belly (z), and how far out to each side its head is.
    /// </summary>
    public Vector3[] ShoulderTop = new Vector3[2];
    public float BackZ, BellyZ;
    /// <summary>What it lies on, on its face and on its back: how far forward its front is and how far back its back, most of its body's height no further out.</summary>
    public float FrontZ, RearZ;
    public float[] HeadSide = new float[2];
    /// <summary>See <see cref="RigDef.Basket"/>.</summary>
    public Vector4 Basket;
    /// <summary>How far a rod reaches from the grip (sculpt units).</summary>
    public float[] ItemReach = new float[2];
    /// <summary>The top of the head (sculpt units).</summary>
    public float Height;

    public static RigBone Parent(RigBone b) => b switch
    {
        RigBone.Pelvis => RigBone.Pelvis,
        RigBone.Head or RigBone.UpperArmL or RigBone.UpperArmR or RigBone.WingL or RigBone.WingR or RigBone.Rider => RigBone.Chest,
        RigBone.RiderHead or RigBone.RiderArm => RigBone.Rider,
        RigBone.ForearmL => RigBone.UpperArmL, RigBone.ForearmR => RigBone.UpperArmR,
        RigBone.HandL => RigBone.ForearmL, RigBone.HandR => RigBone.ForearmR,
        RigBone.ShinL => RigBone.ThighL, RigBone.ShinR => RigBone.ThighR,
        > RigBone.Tail1 => b - 1,
        _ => RigBone.Pelvis,
    };

    /// <summary>The joint a bone turns about (sculpt units).</summary>
    public Vector3 Joint(RigBone b) => b switch
    {
        RigBone.Pelvis => (Hip[0] + Hip[1]) / 2f,
        RigBone.Chest => Waist,
        RigBone.Head => Neck,
        RigBone.UpperArmL => Shoulder[0], RigBone.ForearmL => Elbow[0], RigBone.HandL => Wrist[0],
        RigBone.UpperArmR => Shoulder[1], RigBone.ForearmR => Elbow[1], RigBone.HandR => Wrist[1],
        RigBone.ThighL => Hip[0], RigBone.ThighR => Hip[1],
        RigBone.WingL => WingRoot[0], RigBone.WingR => WingRoot[1],
        RigBone.Rider => Seat, RigBone.RiderHead => RiderNeck, RigBone.RiderArm => RiderShoulder,
        >= RigBone.Tail1 => TailJoint[b - RigBone.Tail1],
        // Boots under a robe have no thighs: they swing from the hips.
        RigBone.ShinL => Part[(int)RigBone.ThighL] >= 0 ? Knee[0] : Hip[0],
        _ => Part[(int)RigBone.ThighR] >= 0 ? Knee[1] : Hip[1],
    };
}

public static partial class Sculpted
{
    /// <summary>A rig file as read (see <see cref="Skeleton"/>): parts are numbered as in the file, 1 to 23 in the order of <see cref="RigBone"/>, 0 for none.</summary>
    internal sealed class RigFile
    {
        public float Height;
        public int Weapon;
        /// <summary>
        /// Joints in the file's voxels, NaN for none: waist, neck, then shoulder, elbow, wrist and hand's end of each
        /// arm, hip, knee and ankle of each leg, (a file of version 2 or more) where each side's wings grow from the back,
        /// (version 3 or more) where a rider astride its neck sits, where its head turns and where its weapon arm does, and
        /// (version 4) where each piece of its tail starts, and its tip.
        /// </summary>
        public Vector3[] Joints = new Vector3[JointCount];
        public const int JointCount = 27, WingJoint = 16, RiderJoint = 18, TailJoint = 21;
        public (int Kind, Vector3 Axis, float Reach)[] Items = new (int, Vector3, float)[2];
        public int X, Y, Z;
        public byte[] Part = Array.Empty<byte>();
        public byte[][] TrianglePart = new byte[2][], Weight = new byte[2][];
    }

    /// <summary>Rigged low-poly units made as the rigs were (see <see cref="Limbed"/>).</summary>
    public static int RiggedCount { get; private set; }

    /// <summary>
    /// The rig file at <paramref name="path"/>: "RIGC", version 1 to 4, the height and the ground (file voxels), the
    /// weapon's side, 16 joints (18 in version 2: the last two are where the wings on the back grow from; 21 in
    /// version 3: the last three are a rider's seat, neck and shoulder; 27 in version 4: the last six are a tail's, root to
    /// tip), what each hand holds, a part for every voxel of the voxel copy, and for the triangles close up and further
    /// out, in their files' order, a part each and a weight a corner. Null if there is none.
    /// </summary>
    internal static RigFile? ReadRig(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        var d = Unzipped(path);
        if (d == null || d.Length < 24 || d[0] != 'R' || d[1] != 'I' || d[2] != 'G' || d[3] != 'C' || BitConverter.ToInt32(d, 4) is not (>= 1 and <= 4))
        {
            GD.PrintErr($"Rig {path} is not a RIGC file of version 1 to 4");
            return null;
        }
        // Version 1 ends before the wings' joints, version 2 before the rider's, version 3 before the tail's.
        int joints = BitConverter.ToInt32(d, 4) switch { 4 => RigFile.JointCount, 3 => RigFile.TailJoint, 2 => RigFile.RiderJoint, _ => RigFile.WingJoint };
        int o = 8;
        float F() { float v = BitConverter.ToSingle(d, o); o += 4; return v; }
        int I() { int v = BitConverter.ToInt32(d, o); o += 4; return v; }
        Vector3 V() => new(F(), F(), F());
        var r = new RigFile { Height = F() };
        F(); // the ground: the voxel copy's own lowest voxel is used instead
        r.Weapon = I();
        Array.Fill(r.Joints, new Vector3(float.NaN, float.NaN, float.NaN));
        for (int j = 0; j < joints; j++) r.Joints[j] = V();
        for (int s = 0; s < 2; s++)
        {
            int kind = I();
            var axis = V();
            float reach = F();
            V();
            r.Items[s] = (kind, axis, reach);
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
    /// The rigged version of low-poly unit <paramref name="def"/>, whose voxel copy is <paramref name="g"/>, from its rig
    /// file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Rigged(RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".rig.gz";
        if (ReadRig(path) is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Rig {path} is for a model of another size: make it again with scripts/rig-lowpoly.py");
            return null;
        }
        float ox = g.X / 2f, oz = g.Z / 2f;
        Vector3 At(int j) => new(file.Joints[j].X - ox, file.Joints[j].Y - g.Lowest, file.Joints[j].Z - oz);
        bool Has(int j) => !float.IsNaN(file.Joints[j].X);
        if (!Has(0) || !Has(1)) return null;
        var sk = new Skeleton { Waist = At(0), Neck = At(1), Height = file.Height, Weapon = file.Weapon > 0 ? 1 : 0 };
        // Which parts it has: those with any voxel.
        var seen = new bool[Skeleton.Bones + 1];
        for (int k = 0; k < file.Part.Length; k++)
            if (g.Cells[k] != 0 && file.Part[k] <= Skeleton.Bones) seen[file.Part[k]] = true;
        for (int s = 0; s < 2; s++)
        {
            int a = 2 + 4 * s, l = 10 + 3 * s;
            int upper = (int)RigBone.UpperArmL + 3 * s, thigh = (int)RigBone.ThighL + 2 * s;
            sk.HasArm[s] = Has(a) && Has(a + 1) && Has(a + 2) && seen[upper + 1] && seen[upper + 2];
            if (sk.HasArm[s])
            {
                (sk.Shoulder[s], sk.Elbow[s], sk.Wrist[s]) = (At(a), At(a + 1), At(a + 2));
                sk.Tip[s] = Has(a + 3) ? At(a + 3) : sk.Wrist[s];
            }
            sk.HasLeg[s] = Has(l) && Has(l + 1) && Has(l + 2) && seen[thigh + 2];
            if (sk.HasLeg[s]) (sk.Hip[s], sk.Knee[s], sk.Ankle[s]) = (At(l), At(l + 1), At(l + 2));
            var (kind, axis, reach) = file.Items[s];
            bool hand = seen[upper + 3];
            sk.Item[s] = !sk.HasArm[s] ? Held.Nothing : kind == 2 ? Held.Shield : kind == 1 && hand ? Held.Rod : Held.Nothing;
            sk.ItemAxis[s] = axis.LengthSquared() > 0.01f ? axis.Normalized() : Vector3.Down;
            sk.ItemReach[s] = reach;
            sk.HasWing[s] = Has(RigFile.WingJoint + s) && seen[(int)RigBone.WingL + s + 1];
            if (sk.HasWing[s]) sk.WingRoot[s] = At(RigFile.WingJoint + s);
        }
        // One astride its neck: its body, and its head and weapon arm if they are parts of their own.
        sk.HasRider = Has(RigFile.RiderJoint) && seen[(int)RigBone.Rider + 1];
        if (sk.HasRider)
        {
            sk.Seat = At(RigFile.RiderJoint);
            sk.HasRiderHead = Has(RigFile.RiderJoint + 1) && seen[(int)RigBone.RiderHead + 1];
            sk.HasRiderArm = Has(RigFile.RiderJoint + 2) && seen[(int)RigBone.RiderArm + 1];
            if (sk.HasRiderHead) sk.RiderNeck = At(RigFile.RiderJoint + 1);
            if (sk.HasRiderArm) sk.RiderShoulder = At(RigFile.RiderJoint + 2);
        }
        // A tail: all of its pieces, or it stays on the hips.
        sk.HasTail = true;
        for (int k = 0; k < Skeleton.TailPieces; k++) sk.HasTail &= Has(RigFile.TailJoint + k) && seen[(int)RigBone.Tail1 + k + 1];
        if (sk.HasTail)
        {
            float length = 0f;
            for (int k = 0; k <= Skeleton.TailPieces; k++)
            {
                sk.TailJoint[k] = At(RigFile.TailJoint + k);
                if (k > 0) length += (sk.TailJoint[k] - sk.TailJoint[k - 1]).Length();
            }
            int cells = 0;
            for (int k = 0; k < file.Part.Length; k++)
                if (g.Cells[k] != 0 && file.Part[k] > (int)RigBone.Tail1) cells++;
            sk.TailThick = MathF.Sqrt(cells / (MathF.PI * Math.Max(1f, length)));
        }
        if (!sk.HasLeg[0] || !sk.HasLeg[1])
        {
            // No legs of its own to stand on: its hips are under its waist.
            sk.HasLeg[0] = sk.HasLeg[1] = false;
            sk.Hip[0] = sk.Hip[1] = new Vector3(sk.Waist.X, sk.Waist.Y * 0.8f, sk.Waist.Z);
        }
        // Parts in the order of the bones, leaving out those it does not have; a voxel or a triangle of a part left
        // out goes with the bone above it.
        var partOf = new sbyte[Skeleton.Bones + 1];
        var bones = new System.Collections.Generic.List<RigBone>();
        for (int b = 0; b < Skeleton.Bones; b++)
        {
            bool has = seen[b + 1] && (RigBone)b switch
            {
                RigBone.Pelvis or RigBone.Chest or RigBone.Head => true,
                >= RigBone.UpperArmL and <= RigBone.HandL => sk.HasArm[0],
                >= RigBone.UpperArmR and <= RigBone.HandR => sk.HasArm[1],
                RigBone.ThighL or RigBone.ShinL => sk.HasLeg[0],
                RigBone.WingL => sk.HasWing[0],
                RigBone.WingR => sk.HasWing[1],
                RigBone.Rider => sk.HasRider,
                RigBone.RiderHead => sk.HasRiderHead,
                RigBone.RiderArm => sk.HasRiderArm,
                >= RigBone.Tail1 => sk.HasTail,
                _ => sk.HasLeg[1],
            };
            if ((RigBone)b is RigBone.HandL && sk.Item[0] != Held.Rod || (RigBone)b is RigBone.HandR && sk.Item[1] != Held.Rod) has = false;
            if ((RigBone)b == RigBone.Pelvis) has = true;
            sk.Part[b] = has ? bones.Count : -1;
            if (has) bones.Add((RigBone)b);
        }
        sk.BoneOf = bones.ToArray();
        for (int b = 0; b < Skeleton.Bones; b++)
        {
            int up = b;
            while (sk.Part[up] < 0) up = (int)Skeleton.Parent((RigBone)up);
            partOf[b + 1] = (sbyte)sk.Part[up];
        }
        partOf[0] = NoPart;
        FindFront(sk, g, file.Part);
        FindRests(sk, g, file.Part);
        sk.Basket = def.Basket;
        var part = new sbyte[file.Part.Length];
        for (int k = 0; k < part.Length; k++)
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], Skeleton.Bones)] is var p && p >= 0 ? p : (sbyte)0;
        int parts = bones.Count;
        var pivots = new Vector3[parts];
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++)
        {
            pivots[p] = sk.Joint(bones[p]);
            roles[p] = bones[p] == RigBone.Pelvis ? Role.Body : Role.Fixed;
        }
        var rig = new RigDef
        {
            Roles = roles, Pivots = pivots, Build = step => Fill(g, step, part, parts),
            Scenery = def.Scenery, StrideBlocks = def.StrideBlocks, Bob = def.Bob, Far = def.Far, Source = src,
            Mesh = files, Bones = sk, Fours = def.Fours, Tail = def.Tail, Shambles = def.Shambles, Basket = def.Basket,
            OnBeast = def.OnBeast, Floor = g.Lowest,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots),
            _ => null,
        };
        RiggedCount++;
        return rig;
    }

    /// <summary>
    /// Finds the front of its face, for what it breathes to come out of (the middle of the foremost voxels of its head:
    /// the end of a dragon's snout), and the middle of its breast.
    /// </summary>
    private static void FindFront(Skeleton sk, ImportedGrid g, byte[] part)
    {
        (sk.Snout, sk.Breast) = (sk.Neck, (sk.Waist + sk.Neck) / 2f);
        float ox = g.X / 2f, oz = g.Z / 2f, mid = (sk.Waist.Y + sk.Neck.Y) / 2f + g.Lowest;
        int face = -1, breast = -1;
        for (int k = 0; k < part.Length; k++)
        {
            if (g.Cells[k] == 0) continue;
            int x = k % g.X, y = k / g.X % g.Y, z = k / g.X / g.Y;
            if (part[k] == (int)RigBone.Head + 1) face = Math.Max(face, z);
            else if (part[k] == (int)RigBone.Chest + 1 && Math.Abs(x - ox) < 3f && Math.Abs(y - mid) < 3f) breast = Math.Max(breast, z);
        }
        if (breast >= 0) sk.Breast = new Vector3(sk.Breast.X, sk.Breast.Y, breast + 1f - oz);
        if (face < 0) return;
        var sum = Vector3.Zero;
        int n = 0;
        for (int k = 0; k < part.Length; k++)
        {
            int z = k / g.X / g.Y;
            if (g.Cells[k] == 0 || part[k] != (int)RigBone.Head + 1 || z < face - 2) continue;
            sum += new Vector3(k % g.X + 0.5f - ox, k / g.X % g.Y + 0.5f - g.Lowest, z + 1f - oz);
            n++;
        }
        sk.Snout = sum / n;
    }

    /// <summary>
    /// Finds where goods <paramref name="sk"/> carries rest on it (<see cref="Skeleton.ShoulderTop"/> and those after it):
    /// from its chest's, upper arms', hips' and head's voxels, leaving out the odd one that sticks out furthest.
    /// </summary>
    private static void FindRests(Skeleton sk, ImportedGrid g, byte[] part)
    {
        float ox = g.X / 2f, oz = g.Z / 2f, high = (sk.Waist.Y + sk.Neck.Y) / 2f;
        var back = new System.Collections.Generic.List<float>();
        var belly = new System.Collections.Generic.List<float>();
        var head = new[] { new System.Collections.Generic.List<float>(), new System.Collections.Generic.List<float>() };
        var rows = new System.Collections.Generic.List<float>?[g.Y];
        for (int s = 0; s < 2; s++) sk.ShoulderTop[s] = sk.Shoulder[s];
        for (int k = 0; k < part.Length; k++)
        {
            if (g.Cells[k] == 0) continue;
            float x = k % g.X + 0.5f - ox, y = k / g.X % g.Y + 0.5f - g.Lowest, z = k / g.X / g.Y + 0.5f - oz;
            int bone = part[k] - 1;
            if (bone == (int)RigBone.Head) head[x < sk.Neck.X ? 0 : 1].Add(Math.Abs(x - sk.Neck.X) + 0.5f);
            if (bone is (int)RigBone.Chest or (int)RigBone.Pelvis && Math.Abs(x - sk.Waist.X) < 7f && y > sk.Waist.Y - 3f)
            {
                if (y < sk.Neck.Y) (rows[k / g.X % g.Y] ??= new()).Add(z + 0.5f);
                if (y > high) back.Add(z - 0.5f);
                if (y < high) belly.Add(z + 0.5f);
            }
            for (int s = 0; s < 2; s++)
                if (bone is (int)RigBone.Chest || bone == (int)RigBone.UpperArmL + 3 * s)
                    if (Math.Abs(x - sk.Shoulder[s].X) < 3f && y + 0.5f > sk.ShoulderTop[s].Y && y < sk.Neck.Y + 6f)
                        sk.ShoulderTop[s] = new Vector3(sk.Shoulder[s].X, y + 0.5f, sk.Shoulder[s].Z);
        }
        static float At(System.Collections.Generic.List<float> of, float share, float none)
        {
            if (of.Count == 0) return none;
            of.Sort();
            return of[(int)(share * (of.Count - 1))];
        }
        sk.BackZ = At(back, 0.02f, sk.Waist.Z - 7f);
        sk.BellyZ = At(belly, 0.98f, sk.Waist.Z + 6f);
        // Row by row from its hips to its neck, leaving out a buckle or a strap standing out from the row.
        var (fronts, rears) = (new System.Collections.Generic.List<float>(), new System.Collections.Generic.List<float>());
        foreach (var row in rows)
            if (row is { Count: > 3 }) { row.Sort(); fronts.Add(row[^4]); rears.Add(row[3] - 1f); }
        (sk.FrontZ, sk.RearZ) = (At(fronts, 0.75f, sk.BellyZ), At(rears, 0.25f, sk.BackZ));
        for (int s = 0; s < 2; s++) sk.HeadSide[s] = At(head[s], 0.95f, 6f);
    }

    /// <summary>
    /// The triangles at <paramref name="path"/> as one mesh per part of a rigged unit, each about its own joint
    /// (<paramref name="pivots"/>, sculpt units) rather than the model's feet: triangle t is of the file's part
    /// <paramref name="triPart"/>[t], and its corners follow the bone above that part's as far as
    /// <paramref name="weight"/> says (three a triangle, 255 the whole way). The corner's colour goes in CUSTOM0 (floats) and
    /// its weight, plus 1, in UV.y, for the skinned <see cref="DetailShader"/>; COLOR is left to the instance.
    /// <paramref name="own"/> says which of the file's parts are drawn as parts of their own (a beast's, see
    /// <see cref="Beast"/>); without it they are a person's bones.
    /// </summary>
    internal static (ArrayMesh[] Parts, int Triangles)? SkinnedParts(string path, ImportedGrid g, byte[] triPart, byte[] weight,
        sbyte[] partOf, Vector3[] pivots, bool[]? own = null)
    {
        var data = Unzipped(path);
        if (data == null || data.Length < 8 || data[0] != 'M' || data[1] != 'S' || data[2] != 'H' || data[3] != 'C') return null;
        int n = BitConverter.ToInt32(data, 4);
        const int corner = 16;
        if (data.Length < 8 + n * 3 * corner || triPart.Length != n)
        {
            GD.PrintErr($"Low-poly model {path} does not fit its rig: make the rig again with scripts/{(own == null ? "rig-lowpoly.py" : "rig-beast.py")}");
            return null;
        }
        int parts = pivots.Length;
        float hx = g.X / 2f, hz = g.Z / 2f;
        var verts = new System.Collections.Generic.List<Vector3>[parts];
        var normals = new System.Collections.Generic.List<Vector3>[parts];
        var uvs = new System.Collections.Generic.List<Vector2>[parts];
        var colours = new System.Collections.Generic.List<float>[parts];
        for (int p = 0; p < parts; p++) { verts[p] = new(); normals[p] = new(); uvs[p] = new(); colours[p] = new(); }
        var at = new Vector3[3];
        var rgba = new Color[3];
        for (int t = 0; t < n; t++)
        {
            for (int k = 0; k < 3; k++)
            {
                int o = 8 + (t * 3 + k) * corner;
                at[k] = new Vector3(BitConverter.ToSingle(data, o), BitConverter.ToSingle(data, o + 4), BitConverter.ToSingle(data, o + 8));
                rgba[k] = Color.Color8(data[o + 12], data[o + 13], data[o + 14], data[o + 15]);
            }
            int filePart = Math.Min((int)triPart[t], partOf.Length - 1);
            int p = partOf[filePart];
            if (p < 0 || p >= parts) p = 0;
            // A part that stands in for one the unit does not have (a hand with its forearm) is stiff where that one would bend.
            bool bends = own != null ? own[filePart] : partOf[filePart] == p && filePart > 0 && SameBone((RigBone)(filePart - 1), partOf);
            var nrm = (at[1] - at[0]).Cross(at[2] - at[0]);
            if (nrm.LengthSquared() < 1e-12f) continue;
            nrm = nrm.Normalized();
            float s = ShadeOf(nrm);
            float mat = Lit(rgba[0]) ? (int)Surface.Glow : 0;
            for (int i = 0; i < 3; i++)
            {
                int k = i == 0 ? 0 : 3 - i;
                var c = rgba[k];
                verts[p].Add((new Vector3(at[k].X - hx, at[k].Y - g.Lowest, at[k].Z - hz) - pivots[p]) * Sculpt.UnitSize);
                normals[p].Add(nrm);
                float w = bends ? weight[t * 3 + k] / 255f : 0f;
                uvs[p].Add(new Vector2(mat, 1f + w));
                bool team = c.A < 0.5f;
                colours[p].Add(c.R * s);
                colours[p].Add(team ? 0f : c.G * s);
                colours[p].Add(team ? 0f : c.B * s);
                colours[p].Add(team ? 0f : 1f);
            }
        }
        var meshes = new ArrayMesh[parts];
        int total = 0;
        // Four floats a corner: the Compatibility renderer reads only the first of a custom array's four bytes.
        const Mesh.ArrayFormat format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        for (int p = 0; p < parts; p++)
        {
            meshes[p] = new ArrayMesh();
            if (verts[p].Count == 0) continue;
            var white = new Color[verts[p].Count];
            Array.Fill(white, Colors.White);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts[p].ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals[p].ToArray();
            arrays[(int)Mesh.ArrayType.Color] = white;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs[p].ToArray();
            arrays[(int)Mesh.ArrayType.Custom0] = colours[p].ToArray();
            meshes[p].AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, format);
            total += verts[p].Count / 3;
        }
        return (meshes, total);
    }

    /// <summary>Whether the file's part for bone <paramref name="b"/> is drawn as a part of its own.</summary>
    private static bool SameBone(RigBone b, sbyte[] partOf)
    {
        int up = (int)Skeleton.Parent(b);
        return b == RigBone.Pelvis || partOf[(int)b + 1] != partOf[up + 1];
    }
}
