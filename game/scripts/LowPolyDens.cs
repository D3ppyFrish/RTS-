using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The monster dens (issue #307) in the low-poly look (<see cref="ChunkRenderer.LowPoly"/>): each kind of monster's
/// den drawn in flat-shaded, faceted shapes (<see cref="LowPolyKit"/>) rather than voxel boxes, laid out as its voxel
/// den is (<see cref="UnitModels"/>, UnitModels.Dens.cs): the same things in the same places, about two and a half
/// blocks across with the way in on the +Z side; the giant spiders', hornets', gnolls' and pirates' dens a ring round
/// their totem, keeping clear of the three blocks in the middle. In the dens' own units (an eighth of a block), the
/// lair's middle at the origin and the ground at y = 0.
/// </summary>
public static class LowPolyDens
{
    private static Color C(float r, float g, float b) => new(r, g, b);

    private static readonly Color Rock = C(0.44f, 0.37f, 0.29f), DarkRock = C(0.29f, 0.25f, 0.21f), Moss = C(0.34f, 0.46f, 0.24f);
    private static readonly Color Dark = C(0.08f, 0.07f, 0.07f), Bone = C(0.9f, 0.86f, 0.72f), Mud = C(0.36f, 0.27f, 0.18f);
    private static readonly Color MudWet = C(0.25f, 0.19f, 0.13f), Puddle = C(0.22f, 0.3f, 0.3f), Bark = C(0.4f, 0.28f, 0.17f);
    private static readonly Color BarkDark = C(0.26f, 0.18f, 0.11f), Wood = C(0.52f, 0.35f, 0.18f), Leaf = C(0.3f, 0.48f, 0.22f);
    private static readonly Color Bristle = C(0.17f, 0.13f, 0.1f), GiantStone = C(0.6f, 0.59f, 0.55f), GiantStoneDark = C(0.43f, 0.42f, 0.4f);
    private static readonly Color BogMud = C(0.3f, 0.27f, 0.21f), BogSlime = C(0.4f, 0.32f, 0.44f), BogPool = C(0.13f, 0.19f, 0.12f);
    private static readonly Color Reed = C(0.47f, 0.53f, 0.27f), Hide = C(0.42f, 0.31f, 0.22f), DeadWood = C(0.4f, 0.33f, 0.26f);
    private static readonly Color BogLight = C(0.6f, 1f, 0.5f), Sand = C(0.86f, 0.78f, 0.56f), SandDark = C(0.76f, 0.67f, 0.46f);
    private static readonly Color Kelp = C(0.22f, 0.38f, 0.23f), CrabShell = C(0.78f, 0.33f, 0.2f), CrabDark = C(0.52f, 0.19f, 0.12f);
    private static readonly Color CrabBelly = C(0.9f, 0.75f, 0.55f), Shell = C(0.93f, 0.82f, 0.74f), ShellPink = C(0.88f, 0.56f, 0.53f);
    private static readonly Color Chitin = C(0.8f, 0.78f, 0.7f), ChitinDark = C(0.55f, 0.52f, 0.47f), Husk = C(0.66f, 0.62f, 0.52f);
    private static readonly Color Obsidian = C(0.13f, 0.12f, 0.17f), Crystal = C(0.7f, 0.46f, 1f), CrystalPale = C(0.86f, 0.75f, 1f);
    private static readonly Color WyrmHide = C(0.32f, 0.31f, 0.37f), BlightStone = C(0.23f, 0.18f, 0.27f), BlightVein = C(0.66f, 0.24f, 0.9f);
    private static readonly Color ShadeEye = C(0.72f, 0.93f, 1f), Silk = C(0.9f, 0.9f, 0.86f), SpiderMark = C(0.86f, 0.78f, 0.55f);
    private static readonly Color SpiderHair = C(0.24f, 0.18f, 0.13f), HivePaper = C(0.84f, 0.78f, 0.64f), HivePaperDark = C(0.6f, 0.54f, 0.44f);
    private static readonly Color HornetAmber = C(0.93f, 0.66f, 0.12f), HornetBlack = C(0.12f, 0.09f, 0.07f), Leather = C(0.44f, 0.3f, 0.17f);
    private static readonly Color Fire = C(1f, 0.55f, 0.15f), FireCore = C(1f, 0.85f, 0.35f), Hull = C(0.44f, 0.29f, 0.15f);
    private static readonly Color HullDark = C(0.31f, 0.2f, 0.11f), Sailcloth = C(0.88f, 0.85f, 0.76f), Iron = C(0.4f, 0.4f, 0.42f);
    private static readonly Color Gold = C(0.95f, 0.76f, 0.26f), PirateRed = C(0.62f, 0.14f, 0.14f), BarrowGrass = C(0.38f, 0.49f, 0.27f);
    private static readonly Color HarpyFeather = C(0.4f, 0.44f, 0.51f), Droppings = C(0.88f, 0.87f, 0.82f);
    private static readonly Color BarrowGrassDark = C(0.29f, 0.39f, 0.21f), BarrowStone = C(0.57f, 0.56f, 0.52f), MerScale = C(0.2f, 0.55f, 0.55f);

    /// <summary>The kinds of den drawn here: "den" (the plain one) and each monster's.</summary>
    public static bool Has(string id) => id == "den" || Kinds.ContainsKey(id);

    private static readonly Dictionary<string, Action<LowPolyKit>> Kinds = new()
    {
        ["wolf"] = Wolf, ["boar"] = Boar, ["stone_giant"] = StoneGiant, ["bog_horror"] = BogHorror, ["giant_crab"] = GiantCrab,
        ["cave_crawler"] = CaveCrawler, ["cave_wyrm"] = CaveWyrm, ["shade_stalker"] = ShadeStalker, ["giant_spider"] = GiantSpider,
        ["giant_hornet"] = GiantHornet, ["gnoll"] = Gnoll, ["pirate"] = Pirate, ["werewolf"] = Werewolf, ["barrow_wight"] = Barrow,
        ["hydra"] = Hydra, ["dragon"] = Dragon, ["necromancer"] = Necromancer, ["harpy"] = Harpy, ["warlord"] = Warlord, ["rockmaw"] = Rockmaw, ["witch"] = Witch, ["great_ooze"] = Ooze, ["basilisk"] = Basilisk,
    };

    /// <summary>The den of <paramref name="id"/> ("den" for the plain one, else a monster's id) as a mesh; null if it has no low-poly look.</summary>
    public static ArrayMesh? Build(string id)
    {
        var k = new LowPolyKit((uint)id.GetHashCode() & 0xFFFF);
        if (id == "den") RockHeap(k, false);
        else if (Kinds.TryGetValue(id, out var make)) make(k);
        else return null;
        return k.ToMesh(UnitModels.VoxelSize);
    }

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    // ---- pieces ------------------------------------------------------------------------------------------------

    /// <summary>A bone from a to b, knobbed at both ends.</summary>
    private static void BoneAt(LowPolyKit k, Vector3 a, Vector3 b, float r = 0.35f)
    {
        k.Stick(a, b, r, r, Bone, 5);
        k.Blob(a, V(r * 1.7f, r * 1.4f, r * 1.7f), Bone, sides: 5);
        k.Blob(b, V(r * 1.7f, r * 1.4f, r * 1.7f), Bone, sides: 5);
    }

    /// <summary>A skull lying at <paramref name="at"/>, looking +Z.</summary>
    private static void Skull(LowPolyKit k, Vector3 at, float s = 1.4f)
    {
        k.Blob(at, V(s, s * 0.85f, s * 1.1f), Bone, sides: 7);
        k.Blob(at + V(0, -s * 0.25f, s * 0.95f), V(s * 0.6f, s * 0.45f, s * 0.6f), Bone, sides: 6);
        k.Disc(at + V(-s * 0.42f, s * 0.15f, s * 0.95f), V(0.2f, 0, 1), s * 0.26f, s * 0.3f, Dark, 6, 0.15f);
        k.Disc(at + V(s * 0.42f, s * 0.15f, s * 0.95f), V(-0.2f, 0, 1), s * 0.26f, s * 0.3f, Dark, 6, 0.15f);
    }

    /// <summary>A reed from its foot up to <paramref name="top"/>, a bulrush head on it if asked.</summary>
    private static void ReedAt(LowPolyKit k, float x, float y0, float z, float top, bool head = false)
    {
        var lean = V(k.Signed() * 0.8f, 0, k.Signed() * 0.8f);
        k.Stick(V(x, y0, z), V(x, top, z) + lean, 0.32f, 0.08f, Reed, 4);
        if (head) k.Stick(V(x, top - 2.2f, z) + lean * 0.85f, V(x, top - 0.4f, z) + lean * 0.97f, 0.42f, 0.42f, Hide, 5);
        k.Stick(V(x + 0.4f, y0, z + 0.2f), V(x + 1.4f, y0 + (top - y0) * 0.55f, z + 0.6f), 0.22f, 0.04f, Reed, 3);
    }

    /// <summary>A little fire: a ring of stones, logs and a flame.</summary>
    private static void FirePit(LowPolyKit k, Vector3 at, float r = 2.3f)
    {
        for (int i = 0; i < 7; i++)
        {
            float a = i / 7f * Mathf.Tau;
            k.Rock(at + V(Mathf.Cos(a) * r, 0.4f, Mathf.Sin(a) * r), V(0.75f, 0.55f, 0.75f), DarkRock, 0.25f);
        }
        k.Stick(at + V(-1.3f, 0.3f, -0.6f), at + V(1.3f, 0.5f, 0.6f), 0.35f, 0.35f, BarkDark, 5);
        k.Stick(at + V(-1.1f, 0.4f, 0.9f), at + V(1.1f, 0.5f, -0.9f), 0.35f, 0.35f, BarkDark, 5);
        k.Stick(at + V(0, 0.4f, 0), at + V(0.2f, 3.2f, 0.1f), 1f, 0f, Fire, 5);
        k.Stick(at + V(0, 0.4f, 0), at + V(-0.1f, 2f, 0f), 0.55f, 0f, FireCore, 5);
    }

    /// <summary>A crate from lo to hi, its edges darker.</summary>
    private static void Crate(LowPolyKit k, Vector3 lo, Vector3 hi)
    {
        k.Block(lo, hi, Wood, 0.15f);
        k.Block(lo + V(-0.08f, hi.Y - lo.Y - 0.35f, -0.08f), hi + V(0.08f, 0.05f, 0.08f), BarkDark, 0.15f);
    }

    /// <summary>The mouth of a den: a dark way in facing +Z with its foot at <paramref name="foot"/>.</summary>
    private static void WayIn(LowPolyKit k, Vector3 foot, float w, float h) =>
        k.Disc(foot + V(0, h * 0.5f, 0), V(0, 0, 1), w * 0.5f, h * 0.55f, Dark, 9, 0.6f);

    // ---- the dens ----------------------------------------------------------------------------------------------

    /// <summary>A heap of rocks with a dark way in at the front and bones before it (the plain den, the wolves').</summary>
    private static void RockHeap(LowPolyKit k, bool wolves)
    {
        k.Plate(V(0, 0, 0), 10.5f, 10.5f, 0.6f, DarkRock, 9, 0.15f);
        k.Rock(V(0, 4f, -2.5f), V(7.5f, 5f, 6f), Rock, 0.18f, Moss, 7);
        k.Rock(V(-5.8f, 2.8f, 4f), V(3.2f, 3f, 3.4f), Rock, 0.2f);
        k.Rock(V(5.8f, 2.8f, 4f), V(3.2f, 3f, 3.4f), Rock, 0.2f);
        k.Rock(V(0, 6.4f, 3.6f), V(4.8f, 1.6f, 2.6f), DarkRock, 0.15f, Moss);
        WayIn(k, V(0, 0.2f, 6.2f), 5.4f, 5f);
        k.Plate(V(0, 0.1f, 11.5f), 4.5f, 3.2f, 0.45f, Mud, 8);
        BoneAt(k, V(4, 0.9f, 11), V(7, 0.8f, 11.6f));
        BoneAt(k, V(-7, 0.9f, 12), V(-6.8f, 0.8f, 15));
        if (!wolves) return;
        k.Rock(V(7.5f, 4.2f, -7.5f), V(2.2f, 2.2f, 2.2f), DarkRock, 0.25f);
        k.Rock(V(-9f, 3f, -2f), V(1.8f, 1.8f, 2.6f), DarkRock, 0.25f);
        BoneAt(k, V(-8, 0.8f, 13), V(-6, 0.9f, 13.5f));
        BoneAt(k, V(-11, 0.8f, 6), V(-10.6f, 0.8f, 9));
        BoneAt(k, V(10, 0.8f, 3), V(12, 0.8f, 3.6f));
        Skull(k, V(6, 1.8f, 15.5f));
    }

    private static void Wolf(LowPolyKit k) => RockHeap(k, true);

    private static void Boar(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0.5f), 11.5f, 12f, 0.5f, Mud, 10);
        k.Plate(V(-0.5f, 0.1f, 7f), 7.5f, 4.5f, 0.6f, MudWet, 9);
        k.Plate(V(-1f, 0.2f, 7f), 4.5f, 2.6f, 0.75f, Puddle, 8, 0.15f);
        k.Mound(V(-0.5f, 0.3f, -7.5f), 9f, 1.7f, 1.8f, MudWet, sides: 9);
        k.Mound(V(-9f, 0.3f, 0.5f), 1.8f, 2.4f, 2.4f, Mud, sides: 7);
        k.Mound(V(9f, 0.3f, 2f), 1.8f, 2.4f, 2.8f, Mud, sides: 7);
        // The lean-to: a back log on props, brushwood laid against it and leaves on top.
        k.Stick(V(-9.5f, 2.2f, -4f), V(8.5f, 2.2f, -4f), 1.5f, 1.4f, BarkDark, 7);
        k.Stick(V(-8.5f, 0.3f, -0.5f), V(-8.5f, 7f, -2f), 0.8f, 0.6f, BarkDark, 5);
        k.Stick(V(7.5f, 0.3f, -0.5f), V(7.5f, 7f, -2f), 0.8f, 0.6f, BarkDark, 5);
        for (float x = -8f; x <= 7f; x += 1.6f)
            k.Stick(V(x + k.Signed() * 0.3f, 0.4f, 1.6f), V(x + k.Signed() * 0.6f, 8f, -3.2f), 0.5f, 0.35f, k.Rand() < 0.5f ? Bark : Wood, 4);
        k.Mound(V(-0.5f, 6.4f, -2f), 8f, 2.8f, 2.2f, Leaf, sides: 9, rough: 0.12f);
        // An upturned root.
        k.Rock(V(-10.2f, 2.6f, -9f), V(1.6f, 2.2f, 1.6f), BarkDark, 0.25f);
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * Mathf.Tau;
            k.Stick(V(-10.5f, 4.5f, -9.5f), V(-10.5f + Mathf.Cos(a) * 3f, 6.5f + k.Rand() * 1.5f, -9.5f + Mathf.Sin(a) * 3f), 0.5f, 0.1f, Bark, 4);
        }
        foreach (var (x, z) in new[] { (9f, 8.5f), (-2.5f, 11f), (2f, -10.5f) })
            k.Stick(V(x, 0.5f, z), V(x + 1.2f, 0.7f, z + 0.4f), 0.25f, 0.1f, Bristle, 3);
    }

    private static void StoneGiant(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 0.6f, GiantStoneDark, 9);
        k.Block(V(-7, 0.5f, -9), V(7, 5, -4.5f), GiantStone, 0.6f, 0.3f, rough: 0.25f);
        k.Block(V(-7, 4.5f, -9), V(7, 13, -7.5f), GiantStone, 0.5f, 0.25f, Moss, 0.25f);
        k.Pillar(V(-9, 0, -0.5f), 20f, 1.9f, 0.75f, GiantStone, V(-0.4f, 0, 0), 5, 0.12f, GiantStoneDark);
        k.Pillar(V(8, 0, -0.5f), 18f, 1.9f, 0.75f, GiantStone, V(0.5f, 0, 0.2f), 5, 0.12f, GiantStoneDark);
        k.Pillar(V(-9.5f, 0, -9.5f), 23.5f, 2.3f, 0.85f, GiantStone, default, 5, 0.1f);
        k.Pillar(V(8.5f, 0, -9.5f), 21.5f, 2.3f, 0.85f, GiantStone, default, 5, 0.1f);
        k.Block(V(-11.5f, 22.6f, -11.5f), V(11.5f, 25f, -7.5f), GiantStoneDark, 0.5f, 0.2f, Moss, 0.3f);
        k.Rock(V(-9f, 1.8f, 7.5f), V(3f, 1.6f, 2.2f), GiantStoneDark, 0.2f);
        k.Stick(V(9.5f, 1.2f, 6.5f), V(7.5f, 2.2f, 12.5f), 1.7f, 1.4f, GiantStone, 5, GiantStoneDark, 0.15f);
        k.Plate(V(8.6f, 2.6f, 9f), 1.2f, 2f, 0.4f, Moss, 6);
        BoneAt(k, V(-3, 0.8f, 7.5f), V(2, 0.8f, 8));
        BoneAt(k, V(-6, 0.8f, 11), V(-5, 0.8f, 13.5f));
        k.Rock(V(4.5f, 1.2f, 11f), V(1.4f, 1f, 1.4f), Bone, 0.25f);
    }

    private static readonly Color Statue = C(0.62f, 0.61f, 0.57f), StatueDark = C(0.47f, 0.46f, 0.43f), BasiliskGreen = C(0.47f, 1f, 0.43f);

    /// <summary>A stone soldier standing at <paramref name="at"/> facing +Z, his shield (if any) raised against the eyes, turned by <paramref name="turn"/>.</summary>
    private static void StoneSoldier(LowPolyKit k, Vector3 at, float turn, bool shield, bool kneel = false)
    {
        var f = V(Mathf.Sin(turn), 0, Mathf.Cos(turn));
        var side = V(f.Z, 0, -f.X);
        float hip = kneel ? 2.4f : 4.2f;
        if (kneel)
        {
            k.Stick(at + side * 0.7f, at + side * 0.7f + f * 1.6f + V(0, 1.2f, 0), 0.6f, 0.55f, Statue, 5);
            k.Stick(at - side * 0.7f - f * 0.8f, at - side * 0.7f + V(0, hip, 0), 0.6f, 0.55f, Statue, 5);
        }
        else
        {
            k.Stick(at + side * 0.7f, at + side * 0.6f + V(0, hip, 0), 0.62f, 0.58f, Statue, 5);
            k.Stick(at - side * 0.7f - f * 0.6f, at - side * 0.6f + V(0, hip, 0), 0.62f, 0.58f, Statue, 5);
        }
        var chest = at + V(0, hip + 2.0f, 0) - f * 0.3f;
        k.Blob(chest, V(1.6f, 2.3f, 1.1f), Statue, sides: 6, rough: 0.1f);
        k.Blob(chest + V(0, 2.6f, 0) - f * 0.2f, V(0.95f, 1.05f, 0.95f), Statue, sides: 6, rough: 0.1f);
        // one arm up across the face, shielding the eyes from what it saw last
        k.Stick(chest + side * 1.5f + V(0, 1.2f, 0), chest + side * 0.6f + f * 1.6f + V(0, 2.6f, 0), 0.45f, 0.4f, StatueDark, 5);
        if (shield) k.Disc(chest - side * 1.7f + f * 1.2f + V(0, 0.6f, 0), f, 1.7f, 2.1f, StatueDark, 7, 0.35f);
        else k.Stick(chest - side * 1.5f + V(0, 1.2f, 0), chest - side * 1.8f + f * 0.4f + V(0, -1.8f, 0), 0.45f, 0.4f, StatueDark, 5);
        k.Plate(at - V(0, 0.1f, 0), 1.9f, 1.9f, 0.5f, StatueDark, 6, 0.2f);
    }

    /// <summary>The basilisk's hollow in the hills: an overhang of rock over a crystal bed, its old statues round the front.</summary>
    private static void Basilisk(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 0.6f, DarkRock, 9, 0.18f);
        k.Rock(V(-1f, 4.5f, -6.5f), V(9.5f, 5f, 4.5f), Rock, 0.2f, Moss, 7);
        k.Rock(V(-7.5f, 3.4f, -1.5f), V(3.4f, 3.6f, 4.2f), Rock, 0.22f);
        k.Rock(V(6.5f, 3f, -2.5f), V(3.6f, 3.2f, 4f), Rock, 0.22f, Moss);
        k.Block(V(-6, 7.5f, -6), V(5.5f, 9.2f, 0.5f), DarkRock, 0.6f, 0.15f, Moss, 0.25f);   // the overhang
        k.Plate(V(-0.5f, 0.3f, -1.5f), 4.5f, 3.2f, 0.5f, Dark, 8);                             // shade under it
        foreach (var (x, z, h) in new[] { (-2.5f, -3f, 2.6f), (-0.8f, -3.8f, 3.6f), (1.2f, -3.2f, 2.4f), (2.4f, -2.2f, 1.8f), (-1.6f, -1.6f, 1.6f) })
            k.Stick(V(x, 0.5f, z), V(x + k.Signed() * 0.5f, 0.5f + h, z + k.Signed() * 0.4f), 0.55f, 0.05f, Crystal, 5);
        k.Plate(V(-0.5f, 0.1f, 6.5f), 8f, 4.5f, 0.35f, Statue, 9, 0.2f);                       // stone dust
        StoneSoldier(k, V(-6.5f, 0.3f, 6.5f), 0.4f, true);
        StoneSoldier(k, V(6f, 0.3f, 8f), -0.6f, false, kneel: true);
        StoneSoldier(k, V(1.5f, 0.3f, 11f), 3.1f, false);                                      // one that turned to run
        // one that toppled and broke
        k.Stick(V(-9.5f, 0.9f, 1.5f), V(-8.5f, 0.9f, 5.5f), 1.1f, 1f, Statue, 6, StatueDark, 0.12f);
        k.Blob(V(-7.2f, 0.8f, 7.6f), V(0.9f, 0.85f, 0.9f), Statue, sides: 6, rough: 0.12f);
        k.Rock(V(-10f, 0.6f, -0.5f), V(0.8f, 0.6f, 0.8f), StatueDark, 0.25f);
        k.Rock(V(9f, 0.6f, 4f), V(0.9f, 0.5f, 0.7f), StatueDark, 0.25f);
        BoneAt(k, V(3, 0.8f, 4.5f), V(5.5f, 0.8f, 5.2f));
        k.Stick(V(-3.5f, 0.6f, 9f), V(-1f, 0.7f, 10.5f), 0.18f, 0.15f, Iron, 4);               // a dropped sword
    }

    private static void BogHorror(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 1.2f, BogMud, 10);
        k.Mound(V(-0.5f, 1f, -3f), 9f, 4.4f, 7.5f, BogMud, BogSlime, 10, 0.1f);
        k.Mound(V(-0.5f, 4f, -3.5f), 5.5f, 2.2f, 4.5f, BogSlime, sides: 8, rough: 0.12f);
        k.Plate(V(-0.5f, 0.8f, 7f), 5.2f, 4.4f, 0.55f, BogPool, 9, 0.1f);
        k.Mound(V(-0.5f, 1f, 2.8f), 5.6f, 1.2f, 1.2f, Dark, sides: 7);
        foreach (var (x, z, top, head) in new[] { (-10f, -10f, 14f, true), (-9f, -6f, 14f, false), (-10f, 3f, 10f, false), (9f, -8f, 15f, true),
                     (8f, -2f, 11f, false), (9f, 6f, 9f, false), (-2f, -6f, 12f, false), (3f, -4f, 10f, false), (-7f, 8f, 9f, true) })
            ReedAt(k, x, 1.2f, z, top, head);
        // The crooked stick and the bog lantern hung from it.
        k.Path(new[] { V(5, 4f, -6), V(5.4f, 11f, -6.3f), V(5f, 17f, -6f), V(7f, 18.4f, -6f), V(9.2f, 18f, -6f) }, 0.6f, 0.35f, DeadWood, 5);
        k.Stick(V(9.2f, 18f, -6), V(9.2f, 13f, -6), 0.15f, 0.15f, Dark, 3);
        k.Block(V(8.1f, 10.2f, -7.1f), V(10.3f, 13f, -4.9f), Iron, 0.3f, 0.2f);
        k.Blob(V(9.2f, 11.6f, -6f), V(1.15f, 1.3f, 1.15f), BogLight, sides: 6);
    }

    private static void GiantCrab(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 1.2f, Sand, 10);
        k.Mound(V(-0.5f, 1f, -1.5f), 8.5f, 1.4f, 8f, SandDark, Sand, 9);
        // A molted shell, upside up, its open front to the light; another upturned beside it.
        k.Mound(V(-3.5f, 2.2f, -4.5f), 5f, 6f, 4f, CrabShell, CrabDark, 9, 0.08f);
        k.Disc(V(-3.5f, 4f, -0.8f), V(0, 0.2f, 1), 3.4f, 1.8f, CrabBelly, 8, 0.4f);
        k.Mound(V(5.5f, 2.2f, -3.5f), 3f, 2.6f, 3f, CrabDark, CrabShell, 8);
        k.Stick(V(-10f, 2.4f, 3.5f), V(2.2f, 2.8f, 4.2f), 0.9f, 0.6f, DeadWood, 6, BarkDark);
        k.Stick(V(3.6f, 2.2f, 1.8f), V(3.9f, 3.6f, 5.4f), 0.75f, 0.5f, DeadWood, 5);
        k.Plate(V(-10f, 1.4f, -8f), 1.6f, 2.4f, 0.35f, Kelp, 6, 0.3f);
        k.Plate(V(8f, 2.2f, 3.5f), 1.6f, 2.2f, 0.35f, Kelp, 6, 0.3f);
        k.Plate(V(-1.5f, 1.4f, 8.5f), 2.2f, 1.2f, 0.35f, Kelp, 6, 0.3f);
        k.Blob(V(5.5f, 2f, 8.5f), V(1.1f, 0.8f, 1.1f), Shell, ShellPink, 6);
        k.Blob(V(-6.5f, 1.8f, 7.5f), V(1f, 0.6f, 1f), ShellPink, sides: 6);
        k.Blob(V(8.5f, 2f, -9.5f), V(1.1f, 0.9f, 1.1f), Shell, sides: 6);
        // A claw left standing on the shell.
        k.Stick(V(-2.5f, 7.6f, -4.5f), V(-2f, 11.5f, -4.5f), 1.1f, 0.8f, CrabShell, 6);
        k.Stick(V(-2f, 11.3f, -4.5f), V(-3f, 14f, -4.3f), 0.7f, 0f, CrabDark, 5);
        k.Stick(V(-2f, 11.3f, -4.5f), V(-0.4f, 13.4f, -4.5f), 0.55f, 0f, CrabDark, 5);
    }

    private static void CaveCrawler(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 1.2f, DarkRock, 10);
        k.Mound(V(-0.5f, 1f, -1.5f), 8.5f, 3f, 8f, DarkRock, Rock, 9, 0.16f);
        foreach (var (p, s) in new[] { (V(-4, 6.2f, -5), V(2.6f, 3.1f, 2.6f)), (V(2, 5.6f, -6), V(2.5f, 2.6f, 2.5f)), (V(-1, 5f, 0), V(2.6f, 2f, 2.6f)),
                     (V(5, 4.6f, -0.5f), V(1.6f, 1.2f, 1.8f)), (V(-6.5f, 3.2f, 4.5f), V(2f, 1.6f, 2f)), (V(6.5f, 3.2f, 3.5f), V(2f, 1.6f, 2f)) })
            k.Blob(p, s, Chitin, ChitinDark, 8);
        foreach (var (x, y, z) in new[] { (0f, 1.3f, 8f), (-9.6f, 1.3f, -1f), (9.2f, 1.3f, -5f) })
            k.Plate(V(x, y, z), 1.3f, 1.5f, 0.15f, Dark, 7);
        foreach (var (x, z) in new[] { (-3f, 10f), (7f, 8.5f), (-10.5f, 7f) })
            k.Rock(V(x, 1.6f, z), V(1.3f, 0.5f, 1f), Husk, 0.35f);
    }

    private static void CaveWyrm(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 2.2f, Obsidian, 10, 0.15f);
        k.Mound(V(-0.5f, 2f, -1.5f), 9f, 3.6f, 7.5f, DarkRock, sides: 9, rough: 0.16f);
        k.Mound(V(-0.5f, 5f, -2.5f), 6f, 3.5f, 4.6f, DarkRock, Obsidian, 8, 0.16f);
        k.Crystal(V(-1f, 7.5f, -4f), V(-0.3f, 21f, 0.2f), 1.9f, Crystal, CrystalPale);
        k.Crystal(V(-6.5f, 5.5f, -5.5f), V(-1.6f, 13f, -0.4f), 1.2f, Crystal, CrystalPale);
        k.Crystal(V(4.5f, 5.5f, -5.5f), V(1.4f, 11f, -0.3f), 1.2f, Crystal, CrystalPale);
        k.Crystal(V(-8.5f, 3f, 2.5f), V(-2.4f, 6.5f, 0.8f), 1.1f, Crystal, CrystalPale);
        k.Crystal(V(7.5f, 3f, 3.5f), V(2.2f, 5.5f, 1f), 1f, Crystal, CrystalPale);
        k.Crystal(V(2.5f, 8.5f, -0.5f), V(0.8f, 5f, 0.8f), 0.9f, CrystalPale, CrystalPale);
        // A coil of its shed skin round the foot of the mound, and the way in.
        k.Path(new[] { V(-10.5f, 3.4f, -2.5f), V(-10.8f, 3.6f, 3f), V(-8.5f, 3.5f, 7.6f), V(-2f, 3.7f, 8.4f), V(4f, 3.5f, 8.3f),
            V(9f, 3.6f, 7f), V(10.3f, 3.4f, 2f), V(9.8f, 3.5f, -3.5f) }, 1.3f, 0.6f, WyrmHide, 6);
        WayIn(k, V(-0.5f, 2.6f, 5.6f), 5.6f, 3.6f);
        BoneAt(k, V(4, 2.9f, 11), V(7, 2.9f, 11.4f));
        BoneAt(k, V(-6, 2.9f, 10), V(-5.8f, 2.9f, 13));
    }

    private static void ShadeStalker(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, -0.5f), 11.5f, 11.5f, 1.2f, BlightStone, 10, 0.18f);
        k.Mound(V(-0.5f, 1f, -1.5f), 8.5f, 5.5f, 7.5f, BlightStone, sides: 8, rough: 0.2f);
        k.Pillar(V(-6.5f, 5f, -6.5f), 16f, 2.2f, 0f, BlightStone, V(-1f, 0, -0.5f), 5, 0.18f);
        k.Pillar(V(5.5f, 5f, -6.5f), 13.5f, 2.1f, 0f, BlightStone, V(1f, 0, -0.6f), 5, 0.18f);
        k.Pillar(V(-0.5f, 5.5f, -3.5f), 9.5f, 1.9f, 0f, BlightStone, V(0, 0, -0.5f), 5, 0.18f);
        k.Pillar(V(-8f, 1f, 5f), 9f, 1.5f, 0f, BlightStone, V(-1.2f, 0, 0.6f), 5, 0.2f);
        k.Pillar(V(8f, 1f, 4f), 8f, 1.5f, 0f, BlightStone, V(1.2f, 0, 0.6f), 5, 0.2f);
        // Cracks glowing with the dark power.
        k.Stick(V(-7.6f, 8f, -4.6f), V(-7.6f, 14f, -5f), 0.3f, 0.12f, BlightVein, 3);
        k.Stick(V(6.6f, 7f, -4.6f), V(6.8f, 11.5f, -5f), 0.3f, 0.12f, BlightVein, 3);
        k.Stick(V(-5f, 1.3f, 7.4f), V(-5.6f, 4.5f, 6.4f), 0.3f, 0.12f, BlightVein, 3);
        k.Stick(V(-0.5f, 1.3f, 7.4f), V(1.6f, 1.3f, 11f), 0.35f, 0.2f, BlightVein, 3);
        WayIn(k, V(-0.5f, 1.3f, 5.6f), 5.4f, 4f);
        k.Blob(V(-1.4f, 3.6f, 6.4f), V(0.35f, 0.3f, 0.2f), ShadeEye, sides: 5);
        k.Blob(V(0.4f, 3.6f, 6.4f), V(0.35f, 0.3f, 0.2f), ShadeEye, sides: 5);
        BoneAt(k, V(4, 1.6f, 10), V(6.5f, 1.6f, 10.4f));
        BoneAt(k, V(-8, 1.6f, 10), V(-7.8f, 1.6f, 12.5f));
    }

    private static void GiantSpider(LowPolyKit k)
    {
        // Silk-wrapped prey, and webs strung low between them.
        var prey = new[] { (V(-16, 2.2f, 14.5f), V(2f, 2.4f, 1.6f)), (V(15.5f, 3.6f, 15.5f), V(1.7f, 3.6f, 1.7f)),
            (V(16.5f, 2f, -15.5f), V(1.7f, 2f, 1.7f)), (V(-16.5f, 3f, -14.5f), V(1.7f, 3f, 1.7f)) };
        foreach (var (p, s) in prey)
        {
            k.Blob(p, s, Silk, sides: 7, rough: 0.12f);
            k.Stick(p + V(-s.X, s.Y * 0.2f, 0), p + V(s.X, s.Y * 0.35f, 0), 0.18f, 0.18f, Silk, 3);
        }
        k.Blob(V(-16, 4.9f, 14.5f), V(0.9f, 0.5f, 0.8f), SpiderMark, sides: 6);
        for (int i = 0; i < prey.Length; i++)
        {
            var a = prey[i].Item1; var b = prey[(i + 1) % prey.Length].Item1;
            var mid = (a + b) / 2f;
            k.Stick(V(a.X, 1.4f, a.Z), V(mid.X, 0.9f, mid.Z) + V(k.Signed(), 0, k.Signed()), 0.13f, 0.13f, Silk, 3);
            k.Stick(V(mid.X, 0.9f, mid.Z), V(b.X, 1.6f, b.Z), 0.13f, 0.13f, Silk, 3);
            k.Stick(V(a.X, 3f, a.Z), V(mid.X, 0.3f, mid.Z), 0.1f, 0.1f, Silk, 3);
        }
        k.Blob(V(-15, 1.6f, 17.5f), V(1.3f, 0.7f, 0.9f), SpiderHair, sides: 6, rough: 0.2f);
        BoneAt(k, V(13, 0.5f, 18), V(13.5f, 0.6f, 20.5f));
        BoneAt(k, V(-3, 0.4f, 18), V(2, 0.5f, 18.6f));
    }

    private static void GiantHornet(LowPolyKit k)
    {
        k.Pillar(V(-16, 0, -16), 7f, 2.6f, 0.85f, DeadWood, default, 7, 0.08f, BarkDark, 2);
        k.Pillar(V(15.5f, 0, 14.5f), 5.2f, 2.2f, 0.85f, DeadWood, default, 7, 0.08f, BarkDark, 2);
        k.Stick(V(-19.5f, 0.9f, 7.5f), V(-13.5f, 0.9f, 7.8f), 1f, 0.7f, DeadWood, 6, BarkDark);
        k.Stick(V(-15.5f, 1f, 7.6f), V(-14.2f, 2.8f, 9.4f), 0.4f, 0.1f, DeadWood, 4);
        foreach (var (p, s, c) in new[] { (V(15.5f, 1.2f, -14), V(1.8f, 1.2f, 1.3f), HivePaper), (V(-14.5f, 0.6f, 16), V(1.7f, 0.7f, 1.2f), HivePaperDark),
                     (V(-0.5f, 0.4f, 16), V(2f, 0.4f, 1.2f), HivePaper) })
            k.Rock(p, s, c, 0.3f, HivePaperDark);
        foreach (var p in new[] { V(10.8f, 0.6f, 18.5f), V(-10.8f, 0.6f, -17.5f) })
        {
            k.Blob(p, V(0.7f, 0.5f, 0.6f), HornetAmber, sides: 5);
            k.Blob(p + V(-1f, 0, 0.1f), V(0.5f, 0.45f, 0.5f), HornetBlack, sides: 5);
        }
    }

    /// <summary>
    /// The harpies' eyrie: grey crags split off round the nest, streaked white with droppings, cracked bones and what they
    /// dropped from a height (a torn sack, an ingot, a spade), and their grey feathers lying about.
    /// </summary>
    private static void Harpy(LowPolyKit k)
    {
        k.Rock(V(-16, 3.2f, -15.5f), V(3.2f, 3.4f, 2.8f), GiantStoneDark, 0.25f, GiantStone);
        k.Rock(V(-13.5f, 1.6f, -18), V(1.6f, 1.6f, 1.4f), GiantStone, 0.3f);
        k.Rock(V(15.5f, 2.3f, 14.5f), V(2.8f, 2.4f, 2.6f), GiantStoneDark, 0.25f, GiantStone);
        k.Rock(V(-16.5f, 1.2f, 12), V(2f, 1.3f, 2.2f), GiantStone, 0.3f);
        foreach (var (p, h) in new[] { (V(-15.6f, 0, -12.6f), 5.5f), (V(14.6f, 0, 17.1f), 4f), (V(17.8f, 0, 13.2f), 3.4f) })
            k.Stick(p + V(0, 0.4f, 0), p + V(0.1f, h, -0.2f), 0.35f, 0.2f, Droppings, 4);
        BoneAt(k, V(12, 0.4f, -13.5f), V(14, 0.5f, -12.2f));
        BoneAt(k, V(16, 0.4f, -18.5f), V(18.5f, 0.4f, -18));
        k.Blob(V(-2, 0.9f, 16.6f), V(1.9f, 0.9f, 1.4f), Hide, sides: 7, rough: 0.18f);
        k.Block(V(2, 0, 16), V(4.4f, 0.8f, 17.4f), Iron, 0.2f, 0.2f);
        k.Stick(V(6.4f, 0.35f, 15), V(6.6f, 0.35f, 19.4f), 0.25f, 0.25f, Wood, 4);
        k.Block(V(5.6f, 0, 19.2f), V(7.6f, 0.4f, 20.6f), Iron, 0.1f);
        foreach (var (a, b) in new[] { (V(-11, 0.15f, -18), V(-8.6f, 0.25f, -16.8f)), (V(9, 0.15f, 9), V(10.4f, 0.2f, 11.4f)),
                     (V(-6, 0.15f, 12.5f), V(-4.2f, 0.2f, 14.4f)) })
            k.Stick(a, b, 0.4f, 0.05f, HarpyFeather, 4);
    }

    // Rockmaws: spoil heaps of churned earth thrown up round their pit, broken rock, a fallen-in tunnel mouth and shed teeth.
    private static readonly Color MawDirt = C(0.36f, 0.25f, 0.15f), MawDirtDark = C(0.24f, 0.16f, 0.1f), MawTooth = C(0.86f, 0.82f, 0.68f);

    private static void Rockmaw(LowPolyKit k)
    {
        k.Blob(V(-16, 1.6f, -15.5f), V(3.6f, 2.2f, 3f), MawDirt, sides: 9, rough: 0.3f);
        k.Blob(V(-13.6f, 0.8f, -18.4f), V(1.8f, 1f, 1.5f), MawDirtDark, sides: 7, rough: 0.3f);
        k.Blob(V(15.5f, 1.4f, 14.5f), V(3.2f, 1.9f, 2.8f), MawDirt, sides: 9, rough: 0.3f);
        k.Blob(V(-16.4f, 0.5f, 12.4f), V(2.6f, 0.7f, 2.6f), MawDirtDark, sides: 8, rough: 0.2f);
        k.Blob(V(-16.4f, 0.55f, 12.4f), V(1.4f, 0.2f, 1.4f), Dark, sides: 7, rough: 0.1f); // the fallen-in mouth
        k.Rock(V(15, 1.6f, -15), V(2.2f, 1.8f, 1.9f), GiantStoneDark, 0.3f, GiantStone);
        k.Rock(V(17.6f, 0.8f, -12.6f), V(1.2f, 0.9f, 1f), GiantStone, 0.3f);
        foreach (var (a, b) in new[] { (V(4.2f, 0.2f, 16.2f), V(4.8f, 1.9f, 16.8f)), (V(-8.6f, 0.2f, -17.4f), V(-8.2f, 1.6f, -18.2f)),
                     (V(-1.6f, 0.2f, 15.4f), V(-0.8f, 1.2f, 16.6f)) })
            k.Stick(a, b, 0.35f, 0.05f, MawTooth, 4);
    }

    private static readonly Color OozeGreen = C(0.36f, 0.78f, 0.24f), OozeDeep = C(0.18f, 0.5f, 0.12f);

    // Oozes: slimed stones round the pool, the bones of what they ate (the slime itself is OozeRenderer's).
    private static void Ooze(LowPolyKit k)
    {
        k.Rock(V(15.5f, 1.4f, -14.5f), V(2f, 1.6f, 1.8f), GiantStoneDark, 0.3f, OozeGreen);
        k.Rock(V(-15.5f, 1f, 11.5f), V(1.8f, 1.2f, 1.6f), GiantStone, 0.3f, OozeDeep);
        BoneAt(k, V(-3.5f, 0.3f, 15.5f), V(-0.5f, 0.3f, 16.2f));
        BoneAt(k, V(-10f, 0.3f, -17.6f), V(-8f, 0.3f, -17f));
    }

    private static void Gnoll(LowPolyKit k)
    {
        k.Tent(V(-19.5f, 0, -18), V(-12.5f, 6.4f, -12.8f), Hide, Leather, Dark);
        k.Tent(V(12.5f, 0, 12), V(19.5f, 6.4f, 17.5f), Hide, Leather, Dark);
        k.Tent(V(-19.5f, 0, 10), V(-13.5f, 5f, 15.5f), Hide, Leather, Dark);
        FirePit(k, V(14.5f, 0, -15.5f));
        BoneAt(k, V(12, 0.4f, -12.5f), V(13.5f, 0.5f, -11.6f));
        BoneAt(k, V(16, 0.4f, -18.5f), V(18.5f, 0.4f, -18));
        k.Blob(V(-2.5f, 1.4f, 16.6f), V(1.7f, 1.5f, 1.6f), Leather, sides: 7);
        k.Blob(V(1f, 1.4f, 17f), V(1.6f, 1.4f, 1.5f), Leather, sides: 7);
        k.Blob(V(-0.6f, 3.4f, 16.8f), V(1.3f, 1f, 1.2f), Leather, sides: 7);
        for (int i = 0; i < 3; i++)
            k.Stick(V(4f, 0.6f + (i == 2 ? 1f : 0f), 16.4f + (i == 2 ? 0.8f : i * 1.6f)), V(9.2f, 0.6f + (i == 2 ? 1f : 0f), 16.6f + (i == 2 ? 0.8f : i * 1.6f)),
                0.65f, 0.6f, Wood, 6, BarkDark);
        k.Plate(V(-10.5f, 0, -17.5f), 2.2f, 2.2f, 0.3f, Mud, 7);
    }

    private static void Pirate(LowPolyKit k)
    {
        k.Plate(V(15f, 0, 12.5f), 3.8f, 6.2f, 0.3f, Sand, 8);
        k.Plate(V(-15.5f, 0, 12.5f), 4f, 5f, 0.3f, Sand, 8);
        k.Plate(V(1f, 0, 15.5f), 5.5f, 3f, 0.3f, Sand, 8);
        // The rowboat drawn up, keel up.
        k.Mound(V(14.5f, 0.3f, 12.5f), 3.2f, 3.2f, 5.6f, Hull, HullDark, 8, 0.03f);
        k.Stick(V(14.5f, 3.6f, 7.4f), V(14.5f, 3.6f, 17.6f), 0.4f, 0.4f, HullDark, 4);
        FirePit(k, V(-15.5f, 0.2f, 12.5f));
        k.Stick(V(-19.5f, 0.8f, 9f), V(-11.5f, 0.9f, 9.3f), 0.6f, 0.45f, DeadWood, 5);
        k.Stick(V(-19.5f, 0.8f, 16.2f), V(-11.5f, 0.8f, 15.8f), 0.6f, 0.45f, DeadWood, 5);
        // A sail rigged as a tent, on two oars.
        k.Stick(V(-19.2f, 0, -18.3f), V(-19.2f, 7.6f, -18.3f), 0.3f, 0.25f, Wood, 4);
        k.Stick(V(-12f, 0, -18.3f), V(-12f, 7.6f, -18.3f), 0.3f, 0.25f, Wood, 4);
        k.TwoSided(V(-19.5f, 7.4f, -18.3f), V(-11.7f, 7.4f, -18.3f), V(-11.7f, 0.3f, -11.5f), V(-19.5f, 0.3f, -11.5f), Sailcloth);
        k.TwoSided(V(-19.5f, 7.4f, -18.3f), V(-11.7f, 7.4f, -18.3f), V(-11.7f, 0.4f, -19f), V(-19.5f, 0.4f, -19f), Sailcloth);
        // Kegs, crates and a spill of gold.
        k.Keg(V(13.5f, 0, -16.5f), 1.6f, 4f, Wood, Iron);
        Crate(k, V(15.4f, 0, -14.5f), V(18.6f, 3.2f, -11.5f));
        k.Keg(V(12.2f, 0, -13f), 1.3f, 3.2f, Wood, Iron);
        k.Mound(V(-0.5f, 0.2f, 16f), 3f, 1.1f, 1.4f, Gold, sides: 7, rough: 0.2f);
        k.Mound(V(4.5f, 0.2f, 16.5f), 1.2f, 1.6f, 1.2f, Gold, sides: 6, rough: 0.2f);
    }

    private static void Werewolf(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0), 11.5f, 11.8f, 0.5f, Mud, 10);
        // The old oak stump, moss on its top.
        k.Pillar(V(-0.5f, 0, -3), 13.5f, 6.8f, 0.82f, Bark, default, 9, 0.06f, BarkDark, 3);
        k.Plate(V(-0.5f, 13.4f, -3f), 4.6f, 4.4f, 0.6f, Moss, 8, 0.2f);
        k.Mound(V(-0.5f, 13.2f, -3f), 3.6f, 1.2f, 3.4f, BarkDark, sides: 8);
        // Spreading roots, two of them round the way in.
        foreach (var (a, b) in new[] { (V(-5, 3.5f, -2), V(-11, 0.5f, -1.5f)), (V(4, 3.5f, -1), V(10, 0.5f, 0)), (V(-4, 3.5f, -7.5f), V(-8.5f, 0.5f, -11)),
                     (V(3.5f, 3.5f, -7.5f), V(7.5f, 0.5f, -11)), (V(-4.6f, 4f, 2f), V(-4.6f, 0.5f, 9.5f)), (V(3.6f, 4f, 2f), V(3.6f, 0.5f, 9.5f)) })
            k.Path(new[] { a, (a + b) / 2f + V(0, 0.8f, 0), b }, 1.6f, 0.6f, a.Z > 1 ? BarkDark : Bark, 6);
        WayIn(k, V(-0.5f, 0.3f, 3.5f), 5.4f, 6.2f);
        // Claw marks down the bark.
        foreach (float x in new[] { -5.3f, -4.4f, 4f })
        {
            float z = -3f + MathF.Sqrt(Math.Max(0f, 6.2f * 6.2f - (x + 0.5f) * (x + 0.5f))) + 0.15f;
            k.Stick(V(x, 10.8f, z), V(x + 0.2f, 6f, z + 0.2f), 0.22f, 0.12f, Dark, 3);
        }
        k.Blob(V(5.5f, 1.8f, 12f), V(1.9f, 1.5f, 1.4f), Leather, sides: 7);
        k.Stick(V(4.5f, 3f, 12f), V(6.8f, 3.4f, 12.3f), 0.25f, 0.25f, BarkDark, 3);
        BoneAt(k, V(-8, 0.8f, 12), V(-5, 0.8f, 12.3f));
        BoneAt(k, V(-7, 0.8f, 14), V(-6.8f, 0.8f, 16.5f));
        BoneAt(k, V(0, 0.8f, 13), V(2.5f, 0.8f, 13.2f));
        BoneAt(k, V(-10, 0.8f, 6), V(-9.8f, 0.8f, 9));
    }

    private static readonly Color GraveStone = C(0.62f, 0.62f, 0.64f), Candle = C(0.45f, 1f, 0.5f);

    private static void Necromancer(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0), 11.8f, 11.8f, 0.6f, BogMud, 10);
        k.Plate(V(-0.5f, 0.4f, 0), 6.5f, 6f, 0.3f, MudWet, 9);
        // The black altar slab, green candles at its corners and a skull on it.
        k.Block(V(-3.2f, 0.5f, -2.2f), V(2.2f, 2.8f, 1.2f), Dark, 0.2f, 0.05f, rough: 0.05f);
        k.Block(V(-4.2f, 2.8f, -3.2f), V(3.2f, 3.6f, 2.2f), Dark, 0.15f);
        foreach (var (x, z) in new[] { (-3.8f, -2.8f), (2.8f, -2.8f), (-3.8f, 1.8f), (2.8f, 1.8f) })
            k.Stick(V(x, 3.6f, z), V(x, 5.2f, z), 0.3f, 0.25f, Candle, 5);
        k.Blob(V(-0.5f, 4.3f, -0.5f), V(0.9f, 0.8f, 0.9f), Bone, sides: 7);
        // The ring of grave-stones, leaning every way.
        foreach (var (x, z, h, lx, lz) in new[] { (-10.5f, -3.5f, 6.5f, -0.5f, 0.2f), (9.5f, -4.5f, 5.5f, 0.6f, -0.1f), (-7.5f, -10.5f, 7f, -0.2f, -0.5f),
                     (5.5f, -10.5f, 6f, 0.3f, -0.4f), (-10.5f, 6.5f, 5f, -0.6f, 0.1f), (10.5f, 5.5f, 6.5f, 0.2f, 0.4f) })
            k.Pillar(V(x, 0, z), h, 1.1f, 0.8f, GraveStone, V(lx, 0, lz), 4, 0.1f, Moss);
        // The tallest, cross-headed.
        k.Block(V(-1.4f, 0, -11.9f), V(0.6f, 7.5f, -10.9f), GraveStone, 0.2f, rough: 0.08f);
        k.Block(V(-3f, 5f, -11.9f), V(2.2f, 6.2f, -10.9f), GraveStone, 0.2f, rough: 0.08f);
        // The dead tree hung with bones.
        k.Path(new[] { V(-9, 0, 8), V(-9.3f, 7f, 8.2f), V(-8.6f, 11f, 8f), V(-6f, 12.5f, 8f) }, 0.7f, 0.3f, DeadWood, 5);
        k.Stick(V(-9f, 9.5f, 8f), V(-12f, 12f, 8.2f), 0.35f, 0.2f, DeadWood, 4);
        BoneAt(k, V(-6f, 11.8f, 8f), V(-6f, 9f, 8.1f), 0.28f);
        foreach (var (x, z) in new[] { (-3f, 9f), (2f, 9f), (-3f, 12f), (2f, 12f) })
            k.Blob(V(x, 0.8f, z), V(0.7f, 0.6f, 0.7f), Bone, sides: 6);
        BoneAt(k, V(6, 0.7f, 9), V(8.5f, 0.7f, 9.3f));
        BoneAt(k, V(-6, 0.7f, 3), V(-5.8f, 0.7f, 5.5f));
    }

    private static readonly Color CauldronIron = C(0.16f, 0.16f, 0.18f), Brew = C(0.45f, 1f, 0.35f), Thatch = C(0.45f, 0.38f, 0.22f);
    private static readonly Color Charm = C(0.62f, 0.38f, 0.7f);

    // A witch coven: a black iron cauldron over embers in a trampled clearing, its brew glowing green, three crooked huts of
    // sticks and thatch leaning round it, and charms of bone and violet rag hung on stakes.
    private static void Witch(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0), 11.8f, 11.8f, 0.5f, MudWet, 10);
        k.Plate(V(-0.5f, 0.3f, 0.5f), 5f, 5f, 0.3f, Mud, 9);
        k.Plate(V(-0.5f, 0.5f, 0.5f), 2.8f, 2.8f, 0.5f, Dark, 7);
        k.Blob(V(-0.5f, 3.6f, 0.5f), V(3f, 2.6f, 3f), CauldronIron, sides: 9, rough: 0.02f);
        k.Plate(V(-0.5f, 5.6f, 0.5f), 2.3f, 2.3f, 0.6f, Brew, 9, 0.02f);
        k.Blob(V(-0.1f, 6.5f, 0.8f), V(0.8f, 0.7f, 0.8f), Brew, sides: 6);
        foreach (var (x, z, h, lx, lz) in new[] { (-8.5f, -8.5f, 9f, 0.8f, 0.6f), (8.5f, -8.5f, 8f, -0.7f, 0.7f), (-9f, 7f, 7f, 0.7f, -0.6f) })
        {
            k.Pillar(V(x, 0, z), 4.5f, 2.6f, 2.2f, BarkDark, V(lx * 0.3f, 0, lz * 0.3f), 6, 0.1f);
            k.Pillar(V(x + lx * 0.6f, 4.2f, z + lz * 0.6f), h - 4f, 3.1f, 0.3f, Thatch, V(lx, 0, lz), 6, 0.15f);
        }
        foreach (var (x, z) in new[] { (8.5f, 5f), (-4f, 10.5f), (3.5f, 10.5f) })
        {
            k.Stick(V(x, 0, z), V(x + 0.2f, 6.5f, z), 0.25f, 0.18f, DeadWood, 5);
            k.Blob(V(x + 0.2f, 6.7f, z), V(0.55f, 0.5f, 0.55f), Bone, sides: 6);
            k.Stick(V(x + 0.2f, 5.6f, z + 0.1f), V(x + 0.3f, 4.4f, z + 0.3f), 0.2f, 0.1f, Charm, 4);
        }
    }

    private static readonly Color WarRed = new(0.62f, 0.12f, 0.1f);

    // The warlord's war camp: hide tents round a fire pit, a rack of spare weapons, the shields of beaten foes on stakes.
    private static void Warlord(LowPolyKit k)
    {
        k.Tent(V(-19.5f, 0, -18.5f), V(-11.5f, 7f, -11.8f), Hide, WarRed, Dark);
        k.Tent(V(11.5f, 0, -18.5f), V(19.5f, 7f, -11.8f), Hide, Leather, Dark);
        k.Tent(V(-19.5f, 0, 10.5f), V(-12.5f, 5.6f, 17.5f), Hide, Leather, Dark);
        k.Tent(V(12.5f, 0, 10.5f), V(19.5f, 5.6f, 17.5f), Hide, WarRed, Dark);
        FirePit(k, V(-0.5f, 0, -15.5f));
        // The weapon rack: two posts and a bar, axes and pikes leant on it.
        k.Stick(V(6, 0, 14.5f), V(6, 6.5f, 14.5f), 0.4f, 0.35f, Wood, 5);
        k.Stick(V(10.5f, 0, 14.5f), V(10.5f, 6.5f, 14.5f), 0.4f, 0.35f, Wood, 5);
        k.Stick(V(5.6f, 5.8f, 14.5f), V(10.9f, 5.8f, 14.5f), 0.3f, 0.3f, Wood, 5);
        k.Stick(V(7.2f, 0, 15.4f), V(7.2f, 9.5f, 14.6f), 0.2f, 0.2f, Wood, 4);
        k.Blob(V(7.2f, 9.8f, 14.6f), V(0.3f, 0.8f, 0.3f), Gold, sides: 5);
        k.Stick(V(9.3f, 0, 15.4f), V(9.3f, 8f, 14.6f), 0.2f, 0.2f, Wood, 4);
        k.Blob(V(9.3f, 7.6f, 14.9f), V(0.2f, 0.9f, 0.9f), Dark, sides: 5);
        // The shields of beaten foes on stakes along the way in.
        foreach (var (x, z) in new[] { (-8f, 12.5f), (-4f, 16.5f), (3f, 17f) })
        {
            k.Stick(V(x, 0, z), V(x, 4.6f, z), 0.25f, 0.2f, Wood, 4);
            k.Blob(V(x, 4f, z + 0.4f), V(1.2f, 1.2f, 0.25f), Leather, sides: 8);
        }
        k.Plate(V(-10.5f, 0, -0.5f), 2.4f, 2.4f, 0.3f, Mud, 7);
    }

    private static void Barrow(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0), 11.5f, 11.8f, 0.4f, BarrowGrass, 10);
        k.Mound(V(-0.5f, 0.2f, -2f), 9.5f, 9.5f, 7f, BarrowGrass, BarrowGrassDark, 11, 0.05f);
        // The stone doorway: two uprights, a lintel and the dark way in between.
        k.Block(V(-3.4f, 0, 3.9f), V(-1.8f, 5.6f, 5.8f), BarrowStone, 0.25f, 0.1f, rough: 0.12f);
        k.Block(V(0.8f, 0, 3.9f), V(2.4f, 5.6f, 5.8f), BarrowStone, 0.25f, 0.1f, rough: 0.12f);
        k.Block(V(-4.4f, 5.5f, 3.6f), V(3.4f, 7f, 6.2f), BarrowStone, 0.35f, 0.15f, Moss, 0.15f);
        k.Block(V(-1.9f, 0, 3.4f), V(0.9f, 5.5f, 5.2f), Dark, 0f);
        k.Pillar(V(-7.5f, 0, 7.5f), 9.5f, 1.3f, 0.7f, BarrowStone, V(-0.3f, 0, 0.2f), 5, 0.12f, Moss);
        k.Pillar(V(6.5f, 0, 7.5f), 8.5f, 1.3f, 0.7f, BarrowStone, V(0.4f, 0, 0.1f), 5, 0.12f);
        foreach (var (x, z) in new[] { (-10.5f, -2.5f), (9.5f, -4.5f), (-5.5f, -10.5f), (4.5f, -10.5f), (-9.5f, 9.5f), (9.5f, 10.5f) })
            k.Rock(V(x, 1f, z), V(1.1f, 1f, 1.1f), BarrowStone, 0.22f, k.Rand() < 0.4f ? Moss : null);
        k.Blob(V(0, 1.4f, 9.6f), V(1.4f, 1.1f, 1.4f), Iron, sides: 7);
        k.Stick(V(-1.4f, 1f, 9.6f), V(1.4f, 1f, 9.6f), 0.2f, 0.2f, Iron, 3);
        BoneAt(k, V(2, 0.7f, 11), V(4.5f, 0.7f, 11.3f));
        BoneAt(k, V(-5, 0.7f, 12), V(-4.8f, 0.7f, 14.5f));
    }

    private static readonly Color Scorched = C(0.12f, 0.1f, 0.1f), Ember = C(1f, 0.42f, 0.1f);

    /// <summary>The dragon's lair: a scorched hollow ringed with blackened boulders, the hoard heaped in the middle with gems
    /// in it, embers glowing in the ash, the bones, a skull and the broken arms of those who came for it.</summary>
    private static void Dragon(LowPolyKit k)
    {
        k.Plate(V(0, 0, 0), 13f, 13f, 0.4f, DarkRock, 12);
        k.Plate(V(0, 0.05f, 0), 9.5f, 9f, 0.55f, Scorched, 11);
        foreach (var (x, z, r, h) in new[] { (-11.5f, -9f, 2.6f, 5f), (10.5f, -8.5f, 2.4f, 6f), (-11.5f, 6.5f, 2.2f, 4.5f),
                     (10.5f, 7.5f, 2.3f, 5f), (0f, -11.5f, 4.2f, 7f), (-5f, -11f, 2f, 3.5f), (5.5f, -10.5f, 2.1f, 4f) })
            k.Rock(V(x, h * 0.45f, z), V(r, h * 0.55f, r), DarkRock, 0.25f, Obsidian);
        // the hoard: a heap of coin, crowns and cups, gems in it
        k.Mound(V(0, 0.3f, -0.5f), 6f, 5f, 5f, Gold, sides: 11, rough: 0.16f);
        k.Mound(V(6.5f, 0.3f, 7f), 1.4f, 0.7f, 1.2f, Gold, sides: 6, rough: 0.2f);
        k.Mound(V(-7.5f, 0.3f, 6f), 1f, 0.5f, 1f, Gold, sides: 6, rough: 0.2f);
        k.Crystal(V(-1.8f, 4f, -1.5f), V(-0.4f, 2.4f, 0.2f), 0.5f, Crystal, CrystalPale);
        k.Crystal(V(2.5f, 2.6f, 2.5f), V(0.6f, 1.8f, 0.4f), 0.4f, C(0.3f, 0.85f, 0.5f), C(0.6f, 1f, 0.75f));
        k.Disc(V(3.2f, 3.4f, -2.5f), V(0.3f, 1, 0.4f), 1f, 1f, Gold, 8, 0.25f);    // a shield of gold on the heap
        // embers in the ash
        foreach (var (x, z) in new[] { (-6f, -4f), (7.5f, 2.5f), (-3.5f, 7.5f), (8f, -4.5f) })
            k.Crystal(V(x, 0.4f, z), V(0, 1, 0), 0.35f, Ember, Fire);
        // the bones and broken arms of those who came for it
        BoneAt(k, V(7, 0.9f, -3), V(7.2f, 0.9f, 1));
        BoneAt(k, V(-8, 0.9f, -2), V(-8.3f, 0.9f, 2));
        BoneAt(k, V(2, 0.9f, 8), V(5, 0.9f, 8.3f));
        k.Blob(V(-7f, 1.5f, -4f), V(0.9f, 0.8f, 1f), Bone, sides: 6);
        k.Stick(V(5f, 0.3f, -7f), V(5.2f, 6f, -7f), 0.25f, 0.2f, Iron, 4);         // a sword stood in the ground
        k.Stick(V(4f, 4.5f, -7f), V(6.3f, 4.5f, -7f), 0.25f, 0.25f, Iron, 4);
        k.Disc(V(-5f, 1.2f, 8f), V(-0.4f, 1, 0.2f), 1.3f, 1.3f, Iron, 8, 0.3f);      // a dented shield
    }

    private static void Hydra(LowPolyKit k)
    {
        k.Plate(V(-0.5f, 0, 0), 12.5f, 12.5f, 0.4f, BogMud, 11);
        k.Plate(V(-0.5f, 0.05f, 0), 8.5f, 8.5f, 0.55f, MudWet, 10);
        k.Plate(V(-0.5f, 0.1f, 0), 5.8f, 5.6f, 0.7f, BogPool, 9, 0.1f);
        k.Mound(V(-10.6f, 0.2f, 0), 2.2f, 2.6f, 12f, BogMud, sides: 9, rough: 0.12f);
        k.Mound(V(10f, 0.2f, 0), 2f, 2.6f, 12f, BogMud, sides: 9, rough: 0.12f);
        k.Mound(V(-0.5f, 0.2f, -11f), 11f, 2.6f, 1.8f, BogMud, sides: 9, rough: 0.12f);
        foreach (var (x, z, top, head) in new[] { (-12f, -11f, 13f, true), (-11f, -4f, 11f, false), (-12f, 6f, 12f, false), (11f, -10f, 15f, true),
                     (10f, 0f, 10f, false), (11f, 9f, 13f, false) })
            ReedAt(k, x, 2f, z, top, head);
        // The wreckage of the towns it walked through.
        k.Stick(V(5.6f, 3f, 11f), V(6.6f, 3f, 11f), 2.3f, 2.3f, BarkDark, 8);
        k.Stick(V(5.4f, 3f, 11f), V(6.8f, 3f, 11f), 0.6f, 0.6f, Wood, 6);
        k.Stick(V(-7f, 3.8f, 10f), V(-7f, 0.6f, 10.5f), 0.8f, 1.7f, Iron, 8);
        k.Blob(V(-7f, 4.1f, 9.95f), V(0.5f, 0.4f, 0.5f), Iron, sides: 5);
        k.Mound(V(-2f, 0.6f, 11f), 1.8f, 0.8f, 1.4f, Gold, sides: 6, rough: 0.2f);
        k.Mound(V(2.5f, 0.6f, 11.3f), 1f, 0.6f, 0.8f, Gold, sides: 6, rough: 0.2f);
        k.Disc(V(8.5f, 4f, -5f), V(1, 0.2f, 0.3f), 1.6f, 1.6f, C(0.75f, 0.3f, 0.18f), 8, 0.3f);
        k.Disc(V(-10.3f, 4f, 3f), V(-1, 0.2f, 0.2f), 1.5f, 1.5f, MerScale, 8, 0.3f);
        BoneAt(k, V(3, 0.9f, -9), V(6, 0.9f, -9.2f));
        BoneAt(k, V(-6, 0.9f, -8), V(-6.2f, 0.9f, -5.5f));
    }
}
