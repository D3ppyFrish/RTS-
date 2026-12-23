using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// Each faction's touches on its town's life (see <see cref="TownLife"/>), and the hand-made low-poly models of the
/// animals and goods that are not units anywhere else: a hen, a dog, and a piece of each kind of good.
/// </summary>
public partial class TownLife
{
    /// <summary>
    /// How a faction's town lives: the share of its folk who stay out round the fires at night, whether all go in by
    /// dark anyway, the animals in its streets, and the cloth its folk wear (their side's colour, toned down to it so
    /// they read as townsfolk beside the side's own workers).
    /// </summary>
    private sealed record Look(float NightOwls, bool AllInAtNight, Beast[] Animals, Color[] Cloth, float TeamShare)
    {
        public Color Clothes(Color team, int id)
        {
            var cloth = Cloth[(int)((uint)id % (uint)Cloth.Length)];
            return team.Lerp(cloth, 1f - TeamShare);
        }
    }

    private static readonly Color Linen = new(0.82f, 0.76f, 0.62f), Russet = new(0.6f, 0.36f, 0.22f), Moss = new(0.44f, 0.5f, 0.3f),
        Slate = new(0.42f, 0.46f, 0.52f), Hides = new(0.5f, 0.38f, 0.26f), Ochre = new(0.72f, 0.56f, 0.26f), Plum = new(0.46f, 0.3f, 0.44f),
        Leaf = new(0.36f, 0.56f, 0.32f), Dusk = new(0.3f, 0.3f, 0.4f), Petal = new(0.8f, 0.62f, 0.78f);

    private static Look LookOf(string faction) => faction switch
    {
        // Orcs feast late round their fires; boars root about the huts and a hound runs with the young.
        "orcs" => new Look(0.5f, false, new[] { Beast.Boar, Beast.Dog, Beast.Boar }, new[] { Hides, Russet, Moss }, 0.35f),
        // Dwarves keep no hours under the hill; ponies stand by the storehouse, hens scratch by the doors.
        "dwarves" => new Look(0.45f, false, new[] { Beast.Pony, Beast.Hen, Beast.Hen, Beast.Hen }, new[] { Slate, Russet, Ochre }, 0.4f),
        // Deer graze at the edge of an Elf town; a few elves walk under the stars.
        "elves" => new Look(0.3f, false, new[] { Beast.Deer, Beast.Deer, Beast.Deer }, new[] { Leaf, Linen, Moss }, 0.35f),
        // Cold-blooded: every Reptilian is in by dark, and they keep no beasts in the streets.
        "reptilians" => new Look(0f, true, Array.Empty<Beast>(), new[] { Moss, Ochre, Hides }, 0.35f),
        // Clan Kage: quiet streets, all indoors by night; a few hens.
        "kage" => new Look(0f, true, new[] { Beast.Hen, Beast.Hen }, new[] { Dusk, Slate, Plum }, 0.35f),
        // The Fey revel under the moon, wisps drifting over their roofs.
        "fey" => new Look(0.6f, false, new[] { Beast.Wisp, Beast.Wisp, Beast.Wisp }, new[] { Petal, Leaf, Linen }, 0.35f),
        "deepfolk" => new Look(0.3f, false, Array.Empty<Beast>(), new[] { Hides, Slate, Ochre }, 0.45f),
        // Settlers (and anyone else): hens round the houses and a dog.
        _ => new Look(0.2f, false, new[] { Beast.Hen, Beast.Hen, Beast.Dog, Beast.Hen, Beast.Hen }, new[] { Linen, Russet, Moss, Ochre }, 0.4f),
    };

    private const string HenModel = "town_hen", DogModel = "town_dog";

    /// <summary>Builds the hen, the dog and the goods pieces and hands them to the unit renderer.</summary>
    private void MakeModels()
    {
        float s = ChunkMesher.BlockSize;
        // A hen, facing +z, feet at y = 0: a plump body, a tail tuft, a head with a red comb and a yellow beak.
        var hen = new LowPolyKit(11);
        var white = new Color(0.93f, 0.9f, 0.82f);
        hen.Blob(new Vector3(0, 0.2f, 0), new Vector3(0.17f, 0.13f, 0.22f), white, white, 7);
        hen.Blob(new Vector3(0, 0.29f, -0.18f), new Vector3(0.08f, 0.09f, 0.07f), new Color(0.82f, 0.78f, 0.7f), null, 5);
        hen.Blob(new Vector3(0, 0.36f, 0.17f), new Vector3(0.07f, 0.08f, 0.07f), white, null, 6);
        hen.Block(new Vector3(-0.015f, 0.42f, 0.13f), new Vector3(0.015f, 0.47f, 0.2f), new Color(0.82f, 0.16f, 0.12f), 0.3f);
        hen.Stick(new Vector3(0, 0.35f, 0.23f), new Vector3(0, 0.34f, 0.29f), 0.022f, 0.004f, new Color(0.92f, 0.7f, 0.2f), 4);
        hen.Stick(new Vector3(-0.05f, 0.09f, 0), new Vector3(-0.05f, 0f, 0.02f), 0.015f, 0.012f, new Color(0.9f, 0.68f, 0.25f), 4);
        hen.Stick(new Vector3(0.05f, 0.09f, 0), new Vector3(0.05f, 0f, 0.02f), 0.015f, 0.012f, new Color(0.9f, 0.68f, 0.25f), 4);
        _units.AddModel(HenModel, hen.ToMesh(s * 1.7f));

        // A dog, facing +z: a long body on four legs, head up, ears, a tail.
        var dog = new LowPolyKit(23);
        var coat = new Color(0.55f, 0.38f, 0.22f);
        var dark = new Color(0.32f, 0.22f, 0.14f);
        dog.Blob(new Vector3(0, 0.42f, 0), new Vector3(0.17f, 0.16f, 0.38f), coat, null, 7);
        foreach (var (x, z) in new[] { (-0.1f, 0.25f), (0.1f, 0.25f), (-0.1f, -0.25f), (0.1f, -0.25f) })
            dog.Stick(new Vector3(x, 0.38f, z), new Vector3(x, 0f, z + 0.02f), 0.05f, 0.04f, coat, 5, dark);
        dog.Blob(new Vector3(0, 0.62f, 0.42f), new Vector3(0.12f, 0.12f, 0.14f), coat, null, 6);
        dog.Blob(new Vector3(0, 0.57f, 0.55f), new Vector3(0.07f, 0.06f, 0.08f), dark, null, 5);
        dog.Stick(new Vector3(-0.08f, 0.7f, 0.38f), new Vector3(-0.1f, 0.8f, 0.36f), 0.04f, 0.01f, dark, 4);
        dog.Stick(new Vector3(0.08f, 0.7f, 0.38f), new Vector3(0.1f, 0.8f, 0.36f), 0.04f, 0.01f, dark, 4);
        dog.Stick(new Vector3(0, 0.5f, -0.36f), new Vector3(0, 0.68f, -0.52f), 0.035f, 0.015f, coat, 4);
        _units.AddModel(DogModel, dog.ToMesh(s * 1.15f));

        foreach (var g in Rts.Sim.Economy.Goods.All) _units.AddModel(PieceModel(g), Piece(g)?.ToMesh(s * PieceScale));
    }

    /// <summary>Goods pieces are drawn this much bigger than laid out, so a heap reads beside a building.</summary>
    private const float PieceScale = 1.8f;

    private static string PieceModel(Rts.Sim.Economy.Good g) => "town_goods_" + (int)g;

    /// <summary>One piece of a pile of a good, about half a block across, its foot at y = 0.</summary>
    private static LowPolyKit? Piece(Rts.Sim.Economy.Good g)
    {
        var k = new LowPolyKit(31 + (uint)g);
        switch (g)
        {
            case Rts.Sim.Economy.Good.Wood:
                // Three logs, two below and one on top, their cut ends pale.
                var bark = new Color(0.42f, 0.28f, 0.16f);
                var end = new Color(0.78f, 0.62f, 0.4f);
                k.Stick(new Vector3(-0.24f, 0.08f, -0.09f), new Vector3(0.24f, 0.08f, -0.09f), 0.08f, 0.075f, bark, 6, end);
                k.Stick(new Vector3(-0.24f, 0.08f, 0.09f), new Vector3(0.24f, 0.08f, 0.09f), 0.08f, 0.08f, bark, 6, end);
                k.Stick(new Vector3(-0.22f, 0.22f, 0f), new Vector3(0.22f, 0.22f, 0f), 0.075f, 0.07f, bark, 6, end);
                break;
            case Rts.Sim.Economy.Good.Planks:
                for (int i = 0; i < 4; i++)
                    k.Block(new Vector3(-0.24f, i * 0.05f, -0.16f + (i & 1) * 0.02f), new Vector3(0.24f, i * 0.05f + 0.045f, 0.16f + (i & 1) * 0.02f),
                        new Color(0.74f, 0.56f, 0.34f) * (0.92f + 0.08f * (i & 1)), 0.1f);
                break;
            case Rts.Sim.Economy.Good.Stone:
                k.Rock(new Vector3(-0.08f, 0.1f, 0.02f), new Vector3(0.16f, 0.11f, 0.15f), new Color(0.6f, 0.6f, 0.62f), 0.25f);
                k.Rock(new Vector3(0.12f, 0.08f, -0.05f), new Vector3(0.12f, 0.09f, 0.12f), new Color(0.54f, 0.54f, 0.57f), 0.25f);
                k.Rock(new Vector3(0.02f, 0.2f, 0.0f), new Vector3(0.1f, 0.08f, 0.1f), new Color(0.66f, 0.65f, 0.66f), 0.25f);
                break;
            case Rts.Sim.Economy.Good.CutStone:
                k.Block(new Vector3(-0.22f, 0, -0.15f), new Vector3(0f, 0.16f, 0.15f), new Color(0.72f, 0.7f, 0.66f), 0.12f);
                k.Block(new Vector3(0.02f, 0, -0.15f), new Vector3(0.24f, 0.16f, 0.15f), new Color(0.68f, 0.66f, 0.62f), 0.12f);
                k.Block(new Vector3(-0.11f, 0.16f, -0.13f), new Vector3(0.12f, 0.31f, 0.13f), new Color(0.75f, 0.73f, 0.69f), 0.12f);
                break;
            case Rts.Sim.Economy.Good.IronOre:
                k.Rock(new Vector3(0, 0.1f, 0), new Vector3(0.18f, 0.11f, 0.16f), new Color(0.56f, 0.36f, 0.26f), 0.3f);
                k.Rock(new Vector3(0.1f, 0.18f, 0.05f), new Vector3(0.09f, 0.07f, 0.09f), new Color(0.66f, 0.4f, 0.28f), 0.3f);
                break;
            case Rts.Sim.Economy.Good.Coal:
                k.Rock(new Vector3(0, 0.08f, 0), new Vector3(0.2f, 0.09f, 0.18f), new Color(0.12f, 0.12f, 0.14f), 0.35f);
                k.Rock(new Vector3(-0.06f, 0.16f, 0.04f), new Vector3(0.1f, 0.07f, 0.1f), new Color(0.16f, 0.16f, 0.18f), 0.35f);
                break;
            case Rts.Sim.Economy.Good.Iron:
                for (int i = 0; i < 3; i++)
                    k.Block(new Vector3(-0.2f + i * 0.14f, 0, -0.14f), new Vector3(-0.08f + i * 0.14f, 0.07f, 0.14f), new Color(0.46f, 0.48f, 0.52f), 0.02f, taper: 0.015f);
                k.Block(new Vector3(-0.14f, 0.07f, -0.06f), new Vector3(0.14f, 0.14f, 0.06f), new Color(0.52f, 0.54f, 0.58f), 0.02f, taper: 0.015f);
                break;
            case Rts.Sim.Economy.Good.Gold:
                for (int i = 0; i < 2; i++)
                    k.Block(new Vector3(-0.14f + i * 0.15f, 0, -0.1f), new Vector3(-0.02f + i * 0.15f, 0.07f, 0.1f), new Color(0.95f, 0.76f, 0.26f), 0.02f, taper: 0.015f);
                break;
            case Rts.Sim.Economy.Good.Crystal:
                k.Crystal(new Vector3(0, 0, 0), new Vector3(0.1f, 1f, 0.05f).Normalized() * 0.36f, 0.07f, new Color(0.55f, 0.75f, 0.95f), new Color(0.85f, 0.95f, 1f));
                k.Crystal(new Vector3(0.08f, 0, 0.04f), new Vector3(0.5f, 1f, 0.2f).Normalized() * 0.24f, 0.05f, new Color(0.6f, 0.7f, 0.95f), new Color(0.85f, 0.95f, 1f));
                break;
            case Rts.Sim.Economy.Good.Herbs:
                k.Blob(new Vector3(-0.08f, 0.08f, 0), new Vector3(0.1f, 0.08f, 0.14f), new Color(0.36f, 0.56f, 0.28f), null, 6);
                k.Blob(new Vector3(0.1f, 0.07f, 0.04f), new Vector3(0.09f, 0.07f, 0.12f), new Color(0.46f, 0.62f, 0.3f), null, 6);
                break;
            default:
                // Food: a sack or two and a basket of apples.
                var sack = new Color(0.78f, 0.68f, 0.48f);
                k.Blob(new Vector3(-0.1f, 0.14f, 0), new Vector3(0.12f, 0.14f, 0.11f), sack, sack * 0.9f, 7);
                k.Stick(new Vector3(-0.1f, 0.27f, 0), new Vector3(-0.1f, 0.32f, 0), 0.04f, 0.025f, sack * 0.8f, 5);
                k.Plate(new Vector3(0.14f, 0, 0.02f), 0.1f, 0.1f, 0.09f, new Color(0.56f, 0.4f, 0.22f), 7);
                k.Blob(new Vector3(0.14f, 0.1f, 0.02f), new Vector3(0.08f, 0.04f, 0.08f), new Color(0.8f, 0.18f, 0.15f), null, 6);
                break;
        }
        return k;
    }
}
