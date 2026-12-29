using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// Placeholder unit models built from voxels an eighth of a terrain block across (6.25 cm), so units
/// look finer than the 0.5 m terrain. Models face +Z. Voxels marked as team colour are tinted per player
/// in the shader (their vertex colour alpha is 0 and red holds the shade). The forms units evolve into
/// look like the unit they come from with something added, and wear a gold belt. Monsters wear a collar in
/// their owner's colour (the wild's, until a player tames them). "den" is a lair's den and "banner" the flag
/// at a city-state's market, in its ally's colour; neither is a unit.
/// </summary>
public static partial class UnitModels
{
    public const float VoxelSize = ChunkMesher.BlockSize / 8f;

    private static readonly Color Skin = new(0.86f, 0.66f, 0.5f);
    private static readonly Color Hair = new(0.35f, 0.22f, 0.12f);
    private static readonly Color Pants = new(0.32f, 0.24f, 0.16f);
    private static readonly Color Wood = new(0.5f, 0.33f, 0.16f);
    private static readonly Color Steel = new(0.72f, 0.74f, 0.78f);
    private static readonly Color Dark = new(0.12f, 0.1f, 0.1f);
    private static readonly Color Horse = new(0.45f, 0.3f, 0.18f);
    private static readonly Color PaleHorse = new(0.72f, 0.62f, 0.48f);
    private static readonly Color Leather = new(0.42f, 0.28f, 0.15f);
    private static readonly Color Cloth = new(0.9f, 0.88f, 0.82f);
    private static readonly Color Leaf = new(0.26f, 0.45f, 0.2f);
    private static readonly Color Gold = new(0.95f, 0.75f, 0.25f);
    private static readonly Color Fire = new(1f, 0.5f, 0.12f);
    private static readonly Color Glow = new(0.4f, 0.9f, 1f);
    private static readonly Color Lamp = new(1f, 0.95f, 0.6f);
    private static readonly Color Fur = new(0.46f, 0.44f, 0.41f);
    private static readonly Color PaleFur = new(0.72f, 0.69f, 0.63f);
    private static readonly Color DarkFur = new(0.3f, 0.28f, 0.26f);
    private static readonly Color Rock = new(0.4f, 0.33f, 0.25f);
    private static readonly Color DarkRock = new(0.25f, 0.21f, 0.17f);
    private static readonly Color GiantStone = new(0.58f, 0.57f, 0.54f);    // a ridden giant's grey stone hide
    private static readonly Color GiantStoneDark = new(0.4f, 0.39f, 0.37f);
    private static readonly Color Moss = new(0.3f, 0.4f, 0.22f);
    private static readonly Color Mule = new(0.48f, 0.4f, 0.33f);
    private static readonly Color GoblinSkin = new(0.42f, 0.62f, 0.25f);
    private static readonly Color GoblinEye = new(1f, 0.85f, 0.2f);
    private static readonly Color KoboldScale = new(0.66f, 0.32f, 0.2f);
    private static readonly Color KoboldBelly = new(0.82f, 0.58f, 0.36f);
    private static readonly Color OgreSkin = new(0.62f, 0.55f, 0.4f);
    private static readonly Color OgreSkinDark = new(0.48f, 0.42f, 0.3f);
    private static readonly Color TrollSkin = new(0.42f, 0.5f, 0.42f);
    private static readonly Color TrollSkinDark = new(0.3f, 0.37f, 0.31f);
    private static readonly Color OrcSkin = new(0.36f, 0.5f, 0.24f);
    private static readonly Color OrcEye = new(0.95f, 0.25f, 0.12f);
    private static readonly Color Bone = new(0.92f, 0.88f, 0.74f);
    private static readonly Color Silk = new(0.88f, 0.88f, 0.84f);
    private static readonly Color Hide = new(0.36f, 0.27f, 0.2f);
    private static readonly Color TowerHide = new(0.6f, 0.47f, 0.33f); // the siege tower's facing of hides, sun-bleached
    private static readonly Color Boar = new(0.3f, 0.22f, 0.17f);
    private static readonly Color DeerCoat = new(0.62f, 0.42f, 0.29f);
    private static readonly Color DeerMane = new(0.45f, 0.32f, 0.23f);
    private static readonly Color DeerBelly = new(0.9f, 0.82f, 0.66f);
    private static readonly Color Antler = new(0.78f, 0.7f, 0.55f);
    private static readonly Color BogMud = new(0.27f, 0.25f, 0.2f);
    private static readonly Color BogSlime = new(0.38f, 0.3f, 0.42f);
    private static readonly Color Reed = new(0.45f, 0.5f, 0.25f);
    private static readonly Color BogLight = new(0.55f, 1f, 0.45f);
    private static readonly Color CrabShell = new(0.75f, 0.3f, 0.18f);
    private static readonly Color CrabDark = new(0.5f, 0.17f, 0.1f);
    private static readonly Color CrabBelly = new(0.9f, 0.75f, 0.55f);
    private static readonly Color MerScale = new(0.2f, 0.55f, 0.55f);
    private static readonly Color MerScaleDark = new(0.12f, 0.36f, 0.4f);
    private static readonly Color MerSkin = new(0.55f, 0.75f, 0.72f);
    private static readonly Color MerFin = new(0.35f, 0.72f, 0.8f);
    private static readonly Color Shell = new(0.93f, 0.8f, 0.72f);
    private static readonly Color ShellPink = new(0.88f, 0.55f, 0.52f);
    private static readonly Color Pearl = new(0.95f, 0.95f, 0.9f);
    // The dark power's corrupted beasts: black hide and stone veined with violet, and ember eyes.
    private static readonly Color BlightHide = new(0.12f, 0.09f, 0.14f);
    private static readonly Color BlightStone = new(0.2f, 0.16f, 0.24f);
    private static readonly Color BlightVein = new(0.62f, 0.2f, 0.85f);
    private static readonly Color BlightEye = new(1f, 0.32f, 0.1f);
    // The shadowed wilds' shade stalkers: blue-black fur, a paler grey-blue under it, and cold pale eyes.
    private static readonly Color ShadeFur = new(0.14f, 0.17f, 0.25f);
    private static readonly Color ShadePale = new(0.38f, 0.44f, 0.55f);
    private static readonly Color ShadeEye = new(0.7f, 0.92f, 1f);
    private static readonly Color Bristle = new(0.17f, 0.13f, 0.1f);
    private static readonly Color Iron = new(0.38f, 0.38f, 0.4f);
    private static readonly Color Toxic = new(0.55f, 1f, 0.3f);
    private static readonly Color DuskBark = new(0.34f, 0.33f, 0.39f);
    private static readonly Color DuskBarkDark = new(0.18f, 0.17f, 0.22f);
    private static readonly Color DuskVein = new(0.3f, 0.9f, 0.95f);
    private static readonly Color DuskLeaf = new(0.55f, 0.33f, 0.7f);
    private static readonly Color SpiderHair = new(0.24f, 0.18f, 0.13f);
    private static readonly Color SpiderDark = new(0.1f, 0.08f, 0.07f);
    private static readonly Color SpiderMark = new(0.86f, 0.78f, 0.55f);
    private static readonly Color SpiderEye = new(0.95f, 0.18f, 0.1f);
    private static readonly Color HornetAmber = new(0.93f, 0.66f, 0.12f);
    private static readonly Color HornetBlack = new(0.11f, 0.08f, 0.06f);
    private static readonly Color HornetWing = new(0.8f, 0.86f, 0.9f);
    private static readonly Color HarpyFeather = new(0.38f, 0.42f, 0.49f);
    private static readonly Color SkinGrey = new(0.6f, 0.58f, 0.55f), SkinFold = new(0.45f, 0.42f, 0.41f);
    private static readonly Color SkinEye = new(0.82f, 0.9f, 0.62f), SkinWorn = new(0.73f, 0.58f, 0.46f), SkinApron = new(0.55f, 0.43f, 0.28f);
    private static readonly Color MawShell = new(0.42f, 0.41f, 0.38f), MawShellDark = new(0.27f, 0.26f, 0.25f);
    private static readonly Color MimicWood = new(0.46f, 0.28f, 0.14f), MimicLid = new(0.56f, 0.36f, 0.18f), MimicIron = new(0.2f, 0.2f, 0.23f),
        MimicGold = new(0.96f, 0.74f, 0.22f), MimicMaw = new(0.32f, 0.03f, 0.06f), MimicTooth = new(0.95f, 0.92f, 0.8f), MimicTongue = new(0.86f, 0.3f, 0.38f),
        MimicEye = new(1f, 0.82f, 0.18f);
    private static readonly Color OozeGreen = new(0.36f, 0.78f, 0.24f), OozeDeep = new(0.18f, 0.5f, 0.12f), OozeLight = new(0.62f, 0.94f, 0.42f), OozeYellow = new(0.66f, 0.86f, 0.24f);
    private static readonly Color MawFlesh = new(0.66f, 0.5f, 0.42f), MawGullet = new(0.32f, 0.08f, 0.08f);
    private static readonly Color MawTooth = new(0.86f, 0.82f, 0.68f), MawDirt = new(0.36f, 0.25f, 0.15f), MawDirtDark = new(0.24f, 0.16f, 0.1f);
    private static readonly Color HarpyFeatherDark = new(0.21f, 0.22f, 0.27f);
    private static readonly Color HarpyLeg = new(0.84f, 0.67f, 0.26f);
    private static readonly Color GargoyleHide = new(0.27f, 0.29f, 0.34f);
    private static readonly Color GargoyleDark = new(0.17f, 0.18f, 0.22f);
    private static readonly Color GargoyleEye = new(1f, 0.48f, 0.12f);
    private static readonly Color StoneFace = new(0.62f, 0.62f, 0.6f);
    private static readonly Color StoneShade = new(0.47f, 0.48f, 0.46f);
    private static readonly Color StoneLichen = new(0.5f, 0.56f, 0.4f);
    private static readonly Color HarpyHair = new(0.18f, 0.16f, 0.2f);
    private static readonly Color HivePaper = new(0.84f, 0.78f, 0.64f);
    private static readonly Color HivePaperDark = new(0.6f, 0.54f, 0.44f);
    private static readonly Color DeadWood = new(0.36f, 0.3f, 0.24f);
    private static readonly Color GnollFur = new(0.9f, 0.74f, 0.48f);
    private static readonly Color GnollSpot = new(0.5f, 0.35f, 0.2f);
    private static readonly Color GnollMane = new(0.24f, 0.17f, 0.12f);
    private static readonly Color GnollEye = new(1f, 0.78f, 0.2f);
    private static readonly Color WereFur = new(0.5f, 0.5f, 0.52f);
    private static readonly Color WereFurDark = new(0.3f, 0.3f, 0.33f);
    private static readonly Color WereFurPale = new(0.72f, 0.72f, 0.74f);
    private static readonly Color WereEye = new(0.82f, 0.92f, 1f);
    private static readonly Color WightRust = new(0.42f, 0.27f, 0.17f);
    private static readonly Color WightCloth = new(0.24f, 0.3f, 0.24f);
    private static readonly Color BanditGreen = new(0.24f, 0.35f, 0.2f);
    private static readonly Color BanditGreenDark = new(0.16f, 0.24f, 0.14f);
    private static readonly Color BanditScarf = new(0.2f, 0.16f, 0.13f);
    private static readonly Color WightEye = new(0.6f, 0.86f, 1f);
    private static readonly Color WarRed = new(0.62f, 0.12f, 0.1f);
    private static readonly Color WarRedDark = new(0.4f, 0.07f, 0.06f);
    private static readonly Color WarIron = new(0.2f, 0.2f, 0.23f);
    private static readonly Color WarSteel = new(0.55f, 0.56f, 0.6f);
    private static readonly Color WarSkin = new(0.66f, 0.47f, 0.36f);
    private static readonly Color WarHide = new(0.45f, 0.34f, 0.24f);
    private static readonly Color WarEye = new(1f, 0.55f, 0.15f);
    private static readonly Color NecroRobe = new(0.17f, 0.13f, 0.22f);
    private static readonly Color NecroRobeLight = new(0.32f, 0.24f, 0.4f);
    private static readonly Color NecroSkin = new(0.66f, 0.68f, 0.6f);
    private static readonly Color NecroGreen = new(0.45f, 1f, 0.5f);
    private static readonly Color WitchDress = new(0.16f, 0.22f, 0.17f);
    private static readonly Color WitchShawl = new(0.42f, 0.22f, 0.5f);
    private static readonly Color WitchShawlLight = new(0.6f, 0.36f, 0.68f);
    private static readonly Color WitchSkin = new(0.66f, 0.72f, 0.58f);
    private static readonly Color WitchHat = new(0.12f, 0.1f, 0.14f);
    private static readonly Color WitchFire = new(0.55f, 1f, 0.35f);
    private static readonly Color BoneDark = new(0.72f, 0.68f, 0.55f);
    /// <summary>The violet soul-fire that holds the Gravebound's dead together.</summary>
    private static readonly Color SoulFire = new(0.72f, 0.45f, 1f);
    private static readonly Color RisenFlesh = new(0.64f, 0.68f, 0.55f);
    private static readonly Color RisenRag = new(0.52f, 0.44f, 0.32f);
    private static readonly Color BasiliskScale = new(0.38f, 0.47f, 0.33f);
    private static readonly Color BasiliskDark = new(0.24f, 0.31f, 0.22f);
    private static readonly Color BasiliskBelly = new(0.78f, 0.74f, 0.5f);
    private static readonly Color BasiliskCrown = new(0.85f, 0.75f, 0.44f);
    private static readonly Color BasiliskFrill = new(0.69f, 0.24f, 0.2f);
    private static readonly Color BasiliskEye = new(0.47f, 1f, 0.43f);
    private static readonly Color HydraScale = new(0.22f, 0.42f, 0.26f);
    private static readonly Color KrakenSkin = new(0.42f, 0.13f, 0.30f);
    private static readonly Color KrakenDark = new(0.26f, 0.07f, 0.19f);
    private static readonly Color KrakenSucker = new(0.86f, 0.66f, 0.62f);
    private static readonly Color HydraDark = new(0.13f, 0.27f, 0.17f);
    private static readonly Color HydraBelly = new(0.78f, 0.7f, 0.38f);
    private static readonly Color HydraFin = new(0.62f, 0.5f, 0.18f);
    private static readonly Color HydraMouth = new(0.55f, 0.16f, 0.14f);
    private static readonly Color HydraEye = new(1f, 0.86f, 0.2f);
    private static readonly Color DragonScale = new(0.6f, 0.15f, 0.12f);
    private static readonly Color DragonDark = new(0.38f, 0.09f, 0.08f);
    private static readonly Color DragonBelly = new(0.81f, 0.6f, 0.29f);
    private static readonly Color DragonHide = new(0.46f, 0.13f, 0.13f);
    private static readonly Color DragonEye = new(1f, 0.77f, 0.21f);
    private static readonly Color DragonFire = new(1f, 0.44f, 0.11f);
    private static readonly Color Bark = new(0.37f, 0.26f, 0.16f);
    private static readonly Color BarkDark = new(0.24f, 0.16f, 0.1f);
    private static readonly Color TreantEye = new(0.85f, 1f, 0.45f);
    private static readonly Color Chitin = new(0.78f, 0.76f, 0.7f);
    private static readonly Color ChitinDark = new(0.5f, 0.48f, 0.44f);
    private static readonly Color HiveChitin = new(0.27f, 0.22f, 0.2f);
    private static readonly Color HiveChitinDark = new(0.16f, 0.13f, 0.12f);
    private static readonly Color HiveEye = new(1f, 0.7f, 0.15f);
    private static readonly Color HiveAcidSac = new(0.45f, 0.55f, 0.18f);
    private static readonly Color HiveAcid = new(0.7f, 1f, 0.25f);
    private static readonly Color WyrmHide = new(0.3f, 0.29f, 0.34f);
    private static readonly Color WyrmBelly = new(0.55f, 0.52f, 0.5f);
    private static readonly Color Crystal = new(0.7f, 0.45f, 1f);
    private static readonly Color Hull = new(0.42f, 0.27f, 0.14f);
    private static readonly Color HullDark = new(0.3f, 0.19f, 0.1f);
    private static readonly Color Deck = new(0.62f, 0.47f, 0.28f);
    private static readonly Color Sailcloth = new(0.88f, 0.86f, 0.78f);
    // The pirates: their red headscarves and stripes, their sloop's tarred hull and black sail.
    private static readonly Color PirateRed = new(0.66f, 0.12f, 0.13f);
    private static readonly Color PirateStripe = new(0.92f, 0.9f, 0.84f);
    private static readonly Color PirateHull = new(0.24f, 0.19f, 0.16f);
    private static readonly Color PirateSail = new(0.16f, 0.15f, 0.16f);
    private static readonly Color Rope = new(0.66f, 0.55f, 0.36f);
    private static readonly Color ElfSkin = new(0.93f, 0.82f, 0.7f);
    private static readonly Color ElfHair = new(0.88f, 0.8f, 0.52f);
    private static readonly Color ElfGreen = new(0.24f, 0.4f, 0.22f);
    private static readonly Color ElfGreenDark = new(0.16f, 0.28f, 0.15f);
    private static readonly Color Yew = new(0.42f, 0.24f, 0.12f);
    private static readonly Color DwarfBeard = new(0.66f, 0.32f, 0.13f);
    private static readonly Color DwarfBeardDark = new(0.48f, 0.22f, 0.09f);
    private static readonly Color LizardScale = new(0.3f, 0.48f, 0.26f);
    private static readonly Color LizardScaleDark = new(0.2f, 0.34f, 0.18f);
    private static readonly Color LizardBelly = new(0.72f, 0.7f, 0.42f);
    private static readonly Color LizardEye = new(1f, 0.78f, 0.15f);
    private static readonly Color RaptorHide = new(0.42f, 0.42f, 0.2f);
    private static readonly Color RaptorStripe = new(0.24f, 0.22f, 0.12f);
    // The vault sentinels' black stone and old bronze.
    private static readonly Color SentinelStone = new(0.2f, 0.2f, 0.24f), SentinelDark = new(0.13f, 0.13f, 0.16f), Bronze = new(0.66f, 0.45f, 0.2f);
    private static readonly Color Obsidian = new(0.1f, 0.09f, 0.13f);
    private static readonly Color RatFur = new(0.5f, 0.45f, 0.4f);
    private static readonly Color RatFurDark = new(0.36f, 0.32f, 0.29f);
    private static readonly Color RatGrey = new(0.68f, 0.68f, 0.7f);   // the master ninja's old grey fur
    private static readonly Color RatPink = new(0.88f, 0.6f, 0.6f);
    private static readonly Color RatEye = new(0.95f, 0.2f, 0.15f);
    private static readonly Color NinjaCloth = new(0.13f, 0.13f, 0.17f);
    private static readonly Color NinjaClothLight = new(0.22f, 0.22f, 0.28f);
    private static readonly Color FeySkin = new(0.8f, 0.9f, 0.84f);
    private static readonly Color FeyHair = new(0.86f, 0.8f, 0.96f);
    private static readonly Color FeyMoss = new(0.34f, 0.5f, 0.34f);
    private static readonly Color FeyEye = new(0.55f, 1f, 0.85f);
    private static readonly Color FeyWing = new(0.78f, 0.95f, 0.92f);
    private static readonly Color StagWhite = new(0.9f, 0.9f, 0.86f);
    private static readonly Color WispGlow = new(0.85f, 1f, 0.7f);
    private static readonly Color WispCore = new(1f, 1f, 0.85f);
    private static readonly Color Team = new(1f, 0f, 0f, 0f);      // full-strength team colour
    private static readonly Color TeamDark = new(0.7f, 0f, 0f, 0f); // shaded team colour

    private sealed partial class Builder
    {
        public readonly Dictionary<Vector3I, Color> Voxels = new();
        /// <summary>The boxes laid down, in order, for the low-poly look (<see cref="LowPoly"/>); and whether any was cut into.</summary>
        public readonly List<(Vector3I Lo, Vector3I Hi, Color C)> Boxes = new();
        public bool Cut;

        public Builder Box(int x0, int y0, int z0, int x1, int y1, int z1, Color c)
        {
            Boxes.Add((new Vector3I(x0, y0, z0), new Vector3I(x1, y1, z1), c));
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                Voxels[new Vector3I(x, y, z)] = c;
            return this;
        }

        /// <summary>Paints every voxel of one colour another.</summary>
        public Builder Recolor(Color from, Color to)
        {
            for (int i = 0; i < Boxes.Count; i++) if (Boxes[i].C == from) Boxes[i] = (Boxes[i].Lo, Boxes[i].Hi, to);
            foreach (var key in new List<Vector3I>(Voxels.Keys))
                if (Voxels[key] == from) Voxels[key] = to;
            return this;
        }

        /// <summary>Removes the voxels in a box.</summary>
        public Builder Clear(int x0, int y0, int z0, int x1, int y1, int z1)
        {
            Cut = true;
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                Voxels.Remove(new Vector3I(x, y, z));
            return this;
        }

        /// <summary>
        /// A wolf facing +Z, with a collar in its owner's colour; <paramref name="big"/> makes one large enough
        /// to ride, its back one voxel higher at 8 (a rider sits at lift 5).
        /// </summary>
        public Builder Wolf(Color coat, Color belly, bool big = false)
        {
            int k = big ? 1 : 0;
            int top = 6 + 2 * k, legs = 2 + k, front = 3 + k, back = -5 - k, head = top - 1;
            return Box(-2, legs + 1, back, 1, top, front, coat)                                       // body
                .Box(-2, legs + 1, back + 1, 1, legs + 1, front - 1, belly)
                .Box(-2, 0, back, -1, legs, back + 1, coat).Box(0, 0, back, 1, legs, back + 1, coat)  // hind legs
                .Box(-2, 0, front - 2, -1, legs, front - 1, coat).Box(0, 0, front - 2, 1, legs, front - 1, coat)
                .Box(-2, head, front, 1, head + 3, front + 3, coat)                                   // head
                .Box(-1, head, front + 4, 0, head + 1, front + 6, coat)                               // snout
                .Box(-1, head + 1, front + 6, 0, head + 1, front + 6, Dark)                           // nose
                .Box(-2, head + 2, front + 3, -2, head + 2, front + 3, Dark).Box(1, head + 2, front + 3, 1, head + 2, front + 3, Dark)
                .Box(-2, head + 4, front + 1, -2, head + 5, front + 2, coat).Box(1, head + 4, front + 1, 1, head + 5, front + 2, coat) // ears
                .Box(-1, top - 1, back - 3, 0, top, back - 1, coat)                                   // tail
                .Box(-2, head, front, 1, head + 2, front, Team);                                      // collar
        }

        /// <summary>
        /// A swamp raptor of the Reptilians facing +Z, big enough to ride: long hind legs with heavy thighs, a body held
        /// level with its back at 7 (a rider sits at lift 5), a neck reaching up and forward to a long toothed head, a
        /// stiff tail straight out behind, dark stripes down its olive hide and a halter of its owner's colour.
        /// </summary>
        public Builder Raptor() =>
            Box(-2, 0, -1, -1, 4, 0, RaptorStripe).Box(1, 0, -1, 2, 4, 0, RaptorStripe)                // shanks
            .Box(-2, 0, 1, -1, 0, 2, Bone).Box(1, 0, 1, 2, 0, 2, Bone)                                   // claws
            .Box(-3, 5, -2, -1, 6, 1, RaptorHide).Box(1, 5, -2, 3, 6, 1, RaptorHide)                     // thighs
            .Box(-2, 5, -4, 2, 7, 3, RaptorHide).Box(-1, 5, -3, 1, 5, 2, LizardBelly)                   // body, pale belly
            .Box(-2, 7, -3, -2, 7, 2, RaptorStripe).Box(2, 7, -3, 2, 7, 2, RaptorStripe)                 // stripes
            .Box(-1, 7, 3, 1, 10, 4, RaptorHide)                                                         // neck
            .Box(-1, 10, 4, 1, 12, 7, RaptorHide).Box(-1, 10, 8, 1, 11, 9, RaptorHide)                   // head and long snout
            .Box(-1, 10, 6, 1, 10, 9, Bone)                                                              // teeth along the jaw
            .Box(-2, 12, 6, -2, 12, 6, LizardEye).Box(2, 12, 6, 2, 12, 6, LizardEye)                     // eyes
            .Box(-1, 13, 4, 1, 13, 5, RaptorStripe)                                                      // crest
            .Box(-2, 9, 4, 2, 9, 4, Team)                                                                // halter
            .Box(-1, 6, -7, 1, 7, -5, RaptorHide).Box(0, 6, -10, 0, 7, -8, RaptorStripe)                 // tail
            .Box(-3, 1, 1, -3, 1, 1, Bone).Box(3, 1, 1, 3, 1, 1, Bone);                                  // sickle claws

        public Builder Humanoid(int lift = 0, bool legs = true)
        {
            if (legs)
            {
                Box(-2, lift, -1, -1, lift + 4, 0, Pants);
                Box(0, lift, -1, 1, lift + 4, 0, Pants);
            }
            Box(-2, lift + 5, -1, 1, lift + 9, 0, Team);
            Box(-2, lift + 5, -1, 1, lift + 5, 0, Dark);              // belt
            Box(-3, lift + 6, -1, -3, lift + 9, 0, TeamDark);         // arms
            Box(2, lift + 6, -1, 2, lift + 9, 0, TeamDark);
            Box(-3, lift + 5, -1, -3, lift + 5, 0, Skin);             // hands
            Box(2, lift + 5, -1, 2, lift + 5, 0, Skin);
            Box(-2, lift + 10, -2, 1, lift + 13, 1, Skin);            // head
            Box(-2, lift + 13, -2, 1, lift + 13, 1, Hair);
            Box(-2, lift + 11, -2, 1, lift + 12, -2, Hair);
            Box(-1, lift + 11, 1, -1, lift + 11, 1, Dark);            // eyes
            Box(0, lift + 11, 1, 0, lift + 11, 1, Dark);
            return this;
        }

        /// <summary>
        /// One of the Gravebound's dead: bare bone (thin limbs, a skull with dark sockets lit violet), its owner's colour on a
        /// ragged tabard, violet soul-fire in the ribs.
        /// </summary>
        public Builder Skeleton(int lift = 0, bool legs = true)
        {
            if (legs)
            {
                Box(-2, lift, -1, -2, lift + 4, -1, Bone);
                Box(1, lift, -1, 1, lift + 4, -1, Bone);
                Box(-2, lift, -1, -1, lift, 0, Bone).Box(0, lift, -1, 1, lift, 0, Bone);  // feet
            }
            Box(-1, lift + 5, -1, 0, lift + 5, 0, Bone);                                  // pelvis
            Box(-2, lift + 6, -1, 1, lift + 9, 0, Bone);                                  // ribs
            Box(-1, lift + 7, 0, 0, lift + 8, 0, SoulFire);                               // the soul-fire in them
            Box(-2, lift + 6, 1, 1, lift + 7, 1, Team).Box(-1, lift + 8, 1, 0, lift + 9, 1, TeamDark); // tabard
            Box(-3, lift + 6, -1, -3, lift + 9, -1, Bone).Box(2, lift + 6, -1, 2, lift + 9, -1, Bone); // arms
            Box(-3, lift + 5, -1, -3, lift + 5, 0, Bone).Box(2, lift + 5, -1, 2, lift + 5, 0, Bone);   // hands
            Box(-2, lift + 10, -2, 1, lift + 13, 1, Bone);                                // skull
            Box(-1, lift + 10, 1, 0, lift + 10, 2, BoneDark);                             // jaw
            Box(-1, lift + 12, 1, -1, lift + 12, 1, SoulFire).Box(0, lift + 12, 1, 0, lift + 12, 1, SoulFire); // eyes
            return this;
        }

        /// <summary>A goblin: a head shorter than a person, green, with long ears and yellow eyes, in rags of its owner's colour.</summary>
        public Builder Goblin() =>
            Box(-2, 0, -1, -1, 3, 0, Pants).Box(0, 0, -1, 1, 3, 0, Pants)                // legs
            .Box(-2, 4, -1, 1, 7, 0, Team).Box(-2, 4, -1, 1, 4, 0, Dark)                 // body and belt
            .Box(-3, 5, -1, -3, 7, 0, TeamDark).Box(2, 5, -1, 2, 7, 0, TeamDark)         // arms
            .Box(-3, 4, -1, -3, 4, 0, GoblinSkin).Box(2, 4, -1, 2, 4, 0, GoblinSkin)     // hands
            .Box(-2, 8, -2, 1, 11, 1, GoblinSkin)                                        // head
            .Box(-4, 10, -1, -3, 11, -1, GoblinSkin).Box(2, 10, -1, 3, 11, -1, GoblinSkin) // ears
            .Box(-1, 10, 1, -1, 10, 1, GoblinEye).Box(0, 10, 1, 0, 10, 1, GoblinEye)     // eyes
            .Box(-1, 9, 2, 0, 9, 2, GoblinSkin);                                         // nose

        /// <summary>
        /// A kobold: smaller than a goblin, rust-scaled, with a dog's snout, little bone horns, glowing yellow eyes and a
        /// tail, in a loincloth and vest of its owner's colour.
        /// </summary>
        public Builder Kobold() =>
            Box(-2, 0, -1, -1, 2, 0, KoboldScale).Box(0, 0, -1, 1, 2, 0, KoboldScale)    // legs
            .Box(-2, 0, 1, -1, 0, 1, KoboldScale).Box(0, 0, 1, 1, 0, 1, KoboldScale)     // clawed feet
            .Box(-2, 3, -1, 1, 6, 0, Team).Box(-1, 4, 1, 0, 6, 1, KoboldBelly)           // vest and scaly front
            .Box(-2, 3, -1, 1, 3, 0, Leather)                                            // belt
            .Box(-3, 4, -1, -3, 6, 0, KoboldScale).Box(2, 4, -1, 2, 6, 0, KoboldScale)   // arms
            .Box(-2, 7, -2, 1, 9, 1, KoboldScale)                                        // head
            .Box(-1, 7, 2, 0, 8, 3, KoboldScale).Box(-1, 7, 3, 0, 7, 3, KoboldBelly)     // snout and jaw
            .Box(-1, 8, 4, 0, 8, 4, Dark)                                                // nose
            .Box(-2, 9, 1, -2, 9, 1, GoblinEye).Box(1, 9, 1, 1, 9, 1, GoblinEye)         // eyes
            .Box(-2, 10, -2, -2, 11, -2, Bone).Box(1, 10, -2, 1, 11, -2, Bone)           // horns
            .Box(-1, 2, -2, 0, 3, -2, KoboldScale).Box(-1, 1, -3, 0, 1, -4, KoboldScale) // tail
            .Box(0, 0, -5, 0, 0, -5, KoboldScale);

        /// <summary>
        /// An ogre: half again a person's height and twice as broad, sallow and pot-bellied, with a small head
        /// thrust forward, tusks, long arms and a loincloth and shoulder pad in its owner's colour.
        /// </summary>
        public Builder Ogre() =>
            Box(-4, 0, -2, -1, 7, 1, OgreSkinDark).Box(1, 0, -2, 4, 7, 1, OgreSkinDark)  // legs
            .Box(-5, 0, -2, -1, 1, 2, Leather).Box(1, 0, -2, 5, 1, 2, Leather)          // wrapped feet
            .Box(-5, 8, -3, 5, 17, 2, OgreSkin)                                         // body
            .Box(-4, 9, 3, 4, 14, 3, OgreSkin)                                          // pot belly
            .Box(-5, 6, -3, 5, 9, 3, Team).Box(-5, 9, -3, 5, 9, 3, Leather)             // loincloth and belt
            .Box(-2, 4, 2, 2, 6, 2, TeamDark)                                           // its front flap
            .Box(-8, 7, -2, -6, 17, 1, OgreSkin).Box(6, 7, -2, 8, 17, 1, OgreSkin)      // long arms
            .Box(-8, 5, -2, -6, 6, 1, OgreSkinDark).Box(6, 5, -2, 8, 6, 1, OgreSkinDark) // fists
            .Box(-8, 16, -3, -4, 19, 2, TeamDark).Box(-8, 19, -2, -5, 19, 1, Iron)      // shoulder pad
            .Box(-3, 16, -1, 2, 21, 4, OgreSkin)                                        // head, low and forward
            .Box(-3, 20, 4, 2, 20, 4, OgreSkinDark)                                     // heavy brow
            .Box(-2, 19, 4, -2, 19, 4, Dark).Box(1, 19, 4, 1, 19, 4, Dark)              // eyes
            .Box(-2, 16, 5, -2, 17, 5, Bone).Box(1, 16, 5, 1, 17, 5, Bone)              // tusks
            .Box(-1, 17, 5, 0, 18, 5, OgreSkinDark)                                     // nose
            .Box(-1, 22, 0, 0, 22, 2, Hair);                                            // a tuft of hair

        /// <summary>
        /// A troll: as tall as an ogre but lean and hunched, grey-green with a stony, mossy back, a long drooping nose,
        /// a jutting jaw with tusks, small pale eyes, long arms with big hands and a hide kilt in its owner's colour.
        /// </summary>
        public Builder Troll() =>
            Box(-4, 0, -2, -2, 8, 0, TrollSkinDark).Box(1, 0, -2, 3, 8, 0, TrollSkinDark)   // long legs
            .Box(-5, 0, -2, -2, 0, 2, TrollSkinDark).Box(1, 0, -2, 4, 0, 2, TrollSkinDark)  // broad bare feet
            .Box(-4, 7, -2, 3, 10, 1, Team).Box(-4, 10, -2, 3, 10, 1, Hide)                 // kilt and belt
            .Box(-4, 11, -3, 3, 18, 1, TrollSkin)                                          // body, bent forward
            .Box(-4, 15, -4, 3, 19, -4, DarkRock).Box(-3, 16, -5, 2, 18, -5, Rock)          // stony back
            .Box(-2, 19, -4, 1, 19, -3, Moss).Box(-4, 14, -4, -3, 14, -4, Moss)             // moss on it
            .Box(-7, 8, -1, -5, 18, 1, TrollSkin).Box(5, 8, -1, 7, 18, 1, TrollSkin)        // long arms
            .Box(-8, 5, -1, -5, 7, 2, TrollSkinDark).Box(5, 5, -1, 8, 7, 2, TrollSkinDark)  // big hands
            .Box(-3, 17, 1, 2, 21, 4, TrollSkin)                                           // head, thrust forward
            .Box(-3, 21, 1, 2, 21, 3, TrollSkinDark)                                       // heavy brow
            .Box(-2, 20, 4, -2, 20, 4, Lamp).Box(1, 20, 4, 1, 20, 4, Lamp)                 // small pale eyes
            .Box(-1, 17, 5, 0, 20, 6, TrollSkinDark).Box(-1, 16, 6, 0, 16, 6, TrollSkinDark) // long drooping nose
            .Box(-3, 16, 2, 2, 16, 4, TrollSkinDark)                                       // jutting jaw
            .Box(-3, 17, 5, -3, 18, 5, Bone).Box(2, 17, 5, 2, 18, 5, Bone)                 // tusks
            .Box(-1, 22, 0, 0, 23, 2, Moss);                                               // a mossy tuft

        /// <summary>
        /// A centaur facing +Z: a horse's body and legs with a person's upper body rising from its front instead of a
        /// neck, bare-armed, with a sash in its owner's colour and a mane of hair down its back.
        /// </summary>
        public Builder Centaur(Color coat) =>
            Box(-2, 5, -6, 1, 9, 3, coat)                                                // horse body
            .Box(-2, 0, -6, -1, 4, -5, coat).Box(0, 0, -6, 1, 4, -5, coat)              // hind legs
            .Box(-2, 0, 2, -1, 4, 3, coat).Box(0, 0, 2, 1, 4, 3, coat)                  // forelegs
            .Box(-2, 0, 3, -1, 0, 3, Dark).Box(0, 0, 3, 1, 0, 3, Dark)                  // hooves
            .Box(-1, 6, -7, 0, 9, -7, Hair).Box(-1, 4, -8, 0, 6, -8, Hair)              // tail
            .Box(-2, 10, 1, 1, 14, 3, Skin)                                             // upper body
            .Box(-2, 10, 1, 1, 10, 3, coat)                                             // where it meets the horse
            .Box(-2, 12, 1, 1, 13, 3, Team).Box(-2, 11, 2, -1, 14, 2, TeamDark)         // sash
            .Box(-3, 11, 2, -3, 14, 2, Skin).Box(2, 11, 2, 2, 14, 2, Skin)              // bare arms
            .Box(-2, 15, 0, 1, 18, 3, Skin)                                             // head
            .Box(-2, 18, 0, 1, 18, 3, Hair).Box(-2, 16, 0, 1, 17, 0, Hair)              // hair
            .Box(-1, 12, 0, 0, 16, 0, Hair)                                             // mane down the back
            .Box(-1, 16, 3, -1, 16, 3, Dark).Box(0, 16, 3, 0, 16, 3, Dark);             // eyes

        /// <summary>
        /// A merfolk facing +Z: a pale sea-green person whose body runs down into a scaled fish tail instead of legs,
        /// coiled under it to stand on with its fluke curled up behind, a fin crest on the head, and a sash of its
        /// owner's colour over a scaled front.
        /// </summary>
        public Builder Merfolk() =>
            Box(-2, 0, -3, 1, 1, 2, MerScale)                                            // the tail coiled under it
            .Box(-2, 2, -1, 1, 4, 1, MerScale).Box(-1, 2, 2, 0, 4, 2, MerScaleDark)      // rising into the body
            .Box(-1, 1, -4, 0, 2, -5, MerScale).Box(-1, 3, -6, 0, 4, -6, MerScale)       // the tail's end curling up behind
            .Box(-2, 5, -7, 1, 6, -7, MerFin)                                            // its fluke
            .Box(-2, 5, -1, 1, 9, 0, MerSkin).Box(-1, 5, 1, 0, 8, 1, MerScale)           // body and scaled front
            .Box(-2, 6, -1, 1, 7, 0, Team).Box(-2, 5, -1, -1, 9, -1, TeamDark)           // sash
            .Box(-3, 6, -1, -3, 9, 0, MerSkin).Box(2, 6, -1, 2, 9, 0, MerSkin)           // arms
            .Box(-2, 10, -2, 1, 13, 1, MerSkin)                                          // head
            .Box(-1, 13, -2, 0, 15, 0, MerFin).Box(-3, 11, -1, -3, 12, 0, MerFin).Box(2, 11, -1, 2, 12, 0, MerFin) // fin crest and ear fins
            .Box(-2, 10, -2, 1, 12, -2, MerScaleDark)                                    // dark hair like weed down the back
            .Box(-1, 11, 1, -1, 11, 1, Dark).Box(0, 11, 1, 0, 11, 1, Dark);              // eyes

        /// <summary>The gold belt every form wears.</summary>
        public Builder Rank(int lift = 0) => Box(-2, lift + 5, -1, 1, lift + 5, 0, Gold);

        /// <summary>A horse, for riders to sit on at lift 6.</summary>
        public Builder Mount(Color coat) =>
            Box(-2, 5, -6, 1, 9, 5, coat)                                                // body
            .Box(-2, 0, -6, -1, 4, -5, coat).Box(0, 0, -6, 1, 4, -5, coat)
            .Box(-2, 0, 3, -1, 4, 4, coat).Box(0, 0, 3, 1, 4, 4, coat)
            .Box(-1, 8, 5, 0, 12, 6, coat).Box(-1, 11, 7, 0, 12, 9, coat)
            .Box(-1, 6, -7, 0, 8, -7, Dark);                                              // tail

        public Builder Bow(int bottom, int top, int x = -4, Color? wood = null) =>
            Box(x, bottom + 1, 1, x, top - 1, 1, wood ?? Wood).Box(x, bottom, 0, x, bottom, 0, wood ?? Wood).Box(x, top, 0, x, top, 0, wood ?? Wood);

        /// <summary>A cape in its owner's colour hanging down the back from the shoulders, so the team shows from behind and above.</summary>
        public Builder Cape(int lift = 0, int bottom = 2) =>
            Box(-3, lift + bottom, -2, 2, lift + 10, -2, TeamDark).Box(-3, lift + 10, -2, 2, lift + 10, -1, Team);

        /// <summary>
        /// An orc: a head taller and a voxel broader than a person, hunched, with a heavy jaw, tusks and red
        /// eyes, bare green arms, and a body wrapped in its owner's colour from the shoulders to the knees.
        /// Its hands are at x = -4 and 3, at lift + 5; its head reaches lift + 15.
        /// </summary>
        public Builder Orc(int lift = 0, bool legs = true)
        {
            if (legs)
            {
                Box(-3, lift, -1, -2, lift + 4, 0, Hide);
                Box(1, lift, -1, 2, lift + 4, 0, Hide);
                Box(-3, lift + 3, -1, 2, lift + 4, 1, TeamDark);                        // kilt
            }
            Box(-3, lift + 5, -1, 2, lift + 10, 1, Team);                               // broad body
            Box(-3, lift + 5, -1, 2, lift + 5, 1, Leather);                             // belt
            Box(-1, lift + 5, 2, 0, lift + 5, 2, Bone);                                 // buckle
            Box(-4, lift + 6, -1, -4, lift + 9, 0, OrcSkin);                            // bare arms
            Box(3, lift + 6, -1, 3, lift + 9, 0, OrcSkin);
            Box(-4, lift + 5, -1, -4, lift + 5, 0, OrcSkin);                            // hands
            Box(3, lift + 5, -1, 3, lift + 5, 0, OrcSkin);
            Box(-4, lift + 10, -2, -3, lift + 11, 1, TeamDark);                         // shoulder pads
            Box(2, lift + 10, -2, 3, lift + 11, 1, TeamDark);
            Box(-2, lift + 11, -1, 1, lift + 14, 2, OrcSkin);                           // head, thrust forward
            Box(-2, lift + 10, 1, 1, lift + 10, 3, OrcSkin);                            // heavy jaw
            Box(-2, lift + 11, 3, -2, lift + 12, 3, Bone).Box(1, lift + 11, 3, 1, lift + 12, 3, Bone); // tusks
            Box(-2, lift + 14, 2, 1, lift + 14, 2, Dark);                               // brow
            Box(-1, lift + 13, 2, -1, lift + 13, 2, OrcEye).Box(0, lift + 13, 2, 0, lift + 13, 2, OrcEye);
            Box(-3, lift + 12, 0, -3, lift + 13, 0, OrcSkin).Box(2, lift + 12, 0, 2, lift + 13, 0, OrcSkin); // ears
            return this;
        }

        /// <summary>A war boar, for orc riders to sit on at lift 7: low, broad and bristly, with tusks.</summary>
        public Builder WarBoar() =>
            Box(-3, 3, -6, 2, 8, 4, Boar)                                                // body
            .Box(-1, 9, -5, 0, 9, 3, Bristle)                                            // bristles along the back
            .Box(-3, 0, -5, -2, 2, -4, Boar).Box(1, 0, -5, 2, 2, -4, Boar)               // hind legs
            .Box(-3, 0, 2, -2, 2, 3, Boar).Box(1, 0, 2, 2, 2, 3, Boar)                   // forelegs
            .Box(-2, 3, 5, 1, 7, 8, Boar)                                                // head
            .Box(-1, 3, 9, 0, 5, 9, Hide).Box(-1, 4, 10, 0, 4, 10, Dark)                 // snout
            .Box(-3, 4, 8, -3, 6, 10, Bone).Box(2, 4, 8, 2, 6, 10, Bone)                 // tusks
            .Box(-2, 6, 8, -2, 6, 8, Dark).Box(1, 6, 8, 1, 6, 8, Dark)                   // eyes
            .Box(-3, 7, 5, -3, 8, 6, Boar).Box(2, 7, 5, 2, 8, 6, Boar)                   // ears
            .Box(-1, 6, -7, 0, 7, -7, Bristle);                                          // tail

        /// <summary>
        /// An elf: a person's height, slimmer in the leg, pale, with long fair hair down the back and pointed ears
        /// sweeping up past the head, in leaf-green leggings and a tunic of its owner's colour. Hands at x = -3 and 2.
        /// </summary>
        public Builder Elf(bool legs = true)
        {
            if (legs)
            {
                Box(-2, 0, -1, -2, 4, 0, ElfGreen);
                Box(1, 0, -1, 1, 4, 0, ElfGreen);
                Box(-2, 0, 0, -2, 0, 1, Leather).Box(1, 0, 0, 1, 0, 1, Leather);      // soft boots
            }
            Box(-2, 5, -1, 1, 9, 0, Team);
            Box(-2, 5, -1, 1, 5, 0, ElfGreenDark);                               // belt
            Box(-2, 6, 1, 1, 6, 1, TeamDark).Box(-1, 7, 1, 0, 8, 1, ElfGreen);   // a leaf clasp on the tunic
            Box(-3, 6, -1, -3, 9, 0, TeamDark);                                  // arms
            Box(2, 6, -1, 2, 9, 0, TeamDark);
            Box(-3, 5, -1, -3, 5, 0, ElfSkin);                                   // hands
            Box(2, 5, -1, 2, 5, 0, ElfSkin);
            Box(-2, 10, -2, 1, 13, 1, ElfSkin);                                  // head
            Box(-2, 13, -2, 1, 13, 1, ElfHair);
            Box(-2, 9, -2, 1, 12, -2, ElfHair);                                  // long hair down the back
            Box(-3, 11, -1, -3, 13, -1, ElfSkin).Box(2, 11, -1, 2, 13, -1, ElfSkin); // pointed ears
            Box(-3, 14, -1, -3, 14, -1, ElfSkin).Box(2, 14, -1, 2, 14, -1, ElfSkin);
            Box(-1, 11, 1, -1, 11, 1, ElfGreenDark);                             // green eyes
            Box(0, 11, 1, 0, 11, 1, ElfGreenDark);
            return this;
        }

        /// <summary>
        /// A fey: slight and pale green-white, with silvery-lilac hair, long pointed ears, glowing sea-green eyes and a
        /// pair of dragonfly wings off its back, pale with their inner panes in its owner's colour; moss-green leggings
        /// and a tunic of its owner's colour. Hands at x = -3 and 2, at y = lift + 5.
        /// </summary>
        public Builder Fey(bool legs = true, bool wings = true, int lift = 0)
        {
            if (legs)
            {
                Box(-2, lift, -1, -2, lift + 4, 0, FeyMoss);
                Box(1, lift, -1, 1, lift + 4, 0, FeyMoss);
            }
            Box(-2, lift + 5, -1, 1, lift + 9, 0, Team);
            Box(-2, lift + 5, -1, 1, lift + 5, 0, FeyMoss);                                    // girdle of moss
            Box(-3, lift + 6, -1, -3, lift + 9, 0, FeySkin).Box(2, lift + 6, -1, 2, lift + 9, 0, FeySkin);   // bare arms
            Box(-3, lift + 5, -1, -3, lift + 5, 0, FeySkin).Box(2, lift + 5, -1, 2, lift + 5, 0, FeySkin);   // hands
            Box(-2, lift + 10, -2, 1, lift + 13, 1, FeySkin);                                  // head
            Box(-2, lift + 13, -2, 1, lift + 14, 1, FeyHair).Box(-2, lift + 10, -2, 1, lift + 12, -2, FeyHair); // wild hair, down the back
            Box(-3, lift + 11, -1, -3, lift + 14, -1, FeySkin).Box(2, lift + 11, -1, 2, lift + 14, -1, FeySkin); // long pointed ears
            Box(-1, lift + 11, 1, -1, lift + 11, 1, FeyEye).Box(0, lift + 11, 1, 0, lift + 11, 1, FeyEye);   // glowing eyes
            if (wings)
            {
                Box(-6, lift + 7, -2, -1, lift + 12, -2, FeyWing).Box(0, lift + 7, -2, 5, lift + 12, -2, FeyWing);     // dragonfly wings
                Box(-5, lift + 8, -2, -2, lift + 11, -2, Team).Box(1, lift + 8, -2, 4, lift + 11, -2, Team);           // their inner panes
            }
            return this;
        }

        /// <summary>
        /// A dwarf: two thirds of a person's height and broader, stout in the leg, with a great ginger beard down over the
        /// chest and a belt with a gold buckle, in a tunic of its owner's colour. Hands at x = -4 and 3, at y = 3.
        /// </summary>
        public Builder Dwarf(bool legs = true)
        {
            if (legs)
            {
                Box(-2, 0, -1, -1, 2, 0, Pants);
                Box(0, 0, -1, 1, 2, 0, Pants);
                Box(-2, 0, 1, -1, 0, 1, Leather).Box(0, 0, 1, 1, 0, 1, Leather);      // heavy boots
            }
            Box(-3, 3, -1, 2, 7, 1, Team);                                        // broad body
            Box(-3, 3, -1, 2, 3, 1, Leather).Box(-1, 3, 2, 0, 3, 2, Gold);        // belt and buckle
            Box(-4, 4, -1, -4, 7, 0, TeamDark);                                   // arms
            Box(3, 4, -1, 3, 7, 0, TeamDark);
            Box(-4, 3, -1, -4, 3, 0, Skin);                                       // hands
            Box(3, 3, -1, 3, 3, 0, Skin);
            Box(-2, 8, -2, 1, 11, 1, Skin);                                       // head
            Box(-2, 11, -2, 1, 11, 1, Hair);
            Box(-2, 9, -2, 1, 10, -2, Hair);
            Box(-1, 10, 1, -1, 10, 1, Dark).Box(0, 10, 1, 0, 10, 1, Dark);        // eyes
            Box(-2, 8, 1, 1, 9, 1, DwarfBeard);                                   // the beard over the mouth and cheeks,
            Box(-2, 5, 2, 1, 9, 2, DwarfBeard).Box(-1, 3, 2, 0, 4, 2, DwarfBeard); // down over the chest to a point,
            Box(-1, 6, 2, -1, 8, 2, DwarfBeardDark).Box(0, 4, 2, 0, 5, 2, DwarfBeardDark); // braided
            Box(-1, 9, 2, 0, 9, 2, Skin);                                         // a big nose
            return this;
        }

        /// <summary>
        /// A lizardfolk of the Reptilians: green-scaled, as tall as a person, with a long snout and yellow eyes, a crest
        /// down the back of the head, a pale belly, a long tail behind, and a sash and loincloth of its owner's colour.
        /// Hands at x = -3 and 2, at y = lift + 5.
        /// </summary>
        public Builder Lizard(bool legs = true, int lift = 0)
        {
            if (legs)
            {
                Box(-2, lift, -1, -1, lift + 4, 0, LizardScale);
                Box(0, lift, -1, 1, lift + 4, 0, LizardScale);
                Box(-2, lift, 1, -1, lift, 1, LizardScaleDark).Box(0, lift, 1, 1, lift, 1, LizardScaleDark); // clawed feet
            }
            Box(-2, lift + 5, -1, 1, lift + 9, 0, LizardScale);                                  // body
            Box(-1, lift + 5, 1, 0, lift + 8, 1, LizardBelly);                                   // pale belly
            Box(-2, lift + 4, -1, 1, lift + 5, 0, Team).Box(-2, lift + 9, -1, -1, lift + 9, 0, TeamDark);      // loincloth and sash
            Box(-3, lift + 6, -1, -3, lift + 9, 0, LizardScaleDark);                             // arms
            Box(2, lift + 6, -1, 2, lift + 9, 0, LizardScaleDark);
            Box(-3, lift + 5, -1, -3, lift + 5, 0, LizardScaleDark).Box(2, lift + 5, -1, 2, lift + 5, 0, LizardScaleDark); // hands
            Box(-2, lift + 10, -2, 1, lift + 12, 1, LizardScale);                                // head
            Box(-1, lift + 10, 2, 0, lift + 11, 3, LizardScale).Box(-1, lift + 10, 3, 0, lift + 10, 3, LizardBelly); // snout and jaw
            Box(-2, lift + 12, 1, -2, lift + 12, 1, LizardEye).Box(1, lift + 12, 1, 1, lift + 12, 1, LizardEye);     // eyes either side
            Box(-1, lift + 13, -1, 0, lift + 13, 0, TeamDark).Box(-1, lift + 12, -2, 0, lift + 12, -3, TeamDark);   // crest
            Box(-1, lift + 4, -2, 0, lift + 5, -3, LizardScale).Box(-1, lift + 3, -4, 0, lift + 3, -5, LizardScaleDark).Box(-1, lift + 2, -6, 0, lift + 2, -7, LizardScaleDark); // tail
            return this;
        }

        /// <summary>
        /// A ratfolk of Clan Kage: grey-brown fur, a little shorter than a person, with big round pink-lined ears, a long
        /// snout with a pink nose and red eyes, a long bare tail, and dark ninja wrappings with a sash and headband of its
        /// owner's colour. Hands at x = -3 and 2, at y = 5.
        /// </summary>
        public Builder Rat(bool legs = true)
        {
            if (legs)
            {
                Box(-2, 0, -1, -1, 4, 0, NinjaCloth);
                Box(0, 0, -1, 1, 4, 0, NinjaCloth);
                Box(-2, 0, 1, -1, 0, 1, RatPink).Box(0, 0, 1, 1, 0, 1, RatPink); // bare feet
            }
            Box(-2, 5, -1, 1, 9, 0, NinjaCloth);                                   // wrapped body
            Box(-1, 6, 1, 0, 8, 1, NinjaClothLight);                               // crossed front of the jacket
            Box(-2, 5, -1, 1, 5, 0, Team).Box(1, 6, -1, 1, 9, 0, TeamDark);        // sash and its tail
            Box(-3, 6, -1, -3, 9, 0, NinjaCloth);                                  // arms
            Box(2, 6, -1, 2, 9, 0, NinjaCloth);
            Box(-3, 5, -1, -3, 5, 0, RatPink).Box(2, 5, -1, 2, 5, 0, RatPink);     // hands
            Box(-2, 10, -2, 1, 12, 1, RatFur);                                     // head
            Box(-1, 10, 2, 0, 11, 3, RatFur).Box(-1, 11, 4, 0, 11, 4, RatPink);    // snout and nose
            Box(-2, 12, 1, -2, 12, 1, RatEye).Box(1, 12, 1, 1, 12, 1, RatEye);     // eyes either side
            Box(-2, 12, -2, 1, 12, 0, Team);                                       // headband
            Box(-3, 13, -1, -2, 14, -1, RatFurDark).Box(1, 13, -1, 2, 14, -1, RatFurDark); // round ears
            Box(-3, 13, 0, -2, 13, 0, RatPink).Box(1, 13, 0, 2, 13, 0, RatPink);
            Box(-1, 4, -2, 0, 4, -3, RatPink).Box(-1, 3, -4, -1, 3, -6, RatPink).Box(-1, 2, -7, -1, 2, -8, RatPink); // bare tail
            return this;
        }

        /// <summary>The mage's robe and pointed hat.</summary>
        public Builder Robe() => Humanoid(legs: false).Box(-2, 0, -1, 1, 4, 0, TeamDark);
    }

    /// <summary>
    /// The model a faction's units of a type are drawn with: the faction's own version ("orcs/spearman")
    /// where there is one, else the shared one.
    /// </summary>
    public static string ForFaction(string model, string faction) =>
        Has($"{faction}/{model}") ? $"{faction}/{model}" : model;

    public static bool Has(string model) => Make(model) != null;

    /// <summary>How high (voxels) the siege tower's bridge lies when let down: the renderer stretches the tower to the wall it reaches.</summary>
    public const float TowerBridgeVoxels = 32f;

    /// <summary>The siege tower, its drawbridge up or let down forward (+Z) at the platform's height (see "siege_tower").</summary>
    /// <summary>The body every one of the warlord's marauders shares; each adds his own gear.</summary>
    private static Builder Marauder() => new Builder()
        .Box(-2, 0, -1, -1, 5, 0, Leather).Box(1, 0, -1, 2, 5, 0, Leather)                      // legs wrapped in hide
        .Box(-2, 0, -1, -1, 0, 1, Dark).Box(1, 0, -1, 2, 0, 1, Dark)                            // boots
        .Box(-3, 5, -1, 2, 11, 1, WarRed).Box(-3, 5, -1, 2, 5, 1, Leather)                      // rust-red rags, a belt
        .Box(-3, 9, -1, 2, 11, 1, WarHide).Box(-2, 6, 2, 1, 7, 2, WarRedDark)                   // a hide vest, a ragged hem
        .Box(-4, 6, -1, -4, 10, 0, WarHide).Box(3, 6, -1, 3, 10, 0, WarHide)                    // arms
        .Box(-4, 5, 0, -4, 5, 0, WarSkin).Box(3, 5, 0, 3, 5, 0, WarSkin)                        // hands
        .Box(-2, 12, -1, 1, 15, 1, WarSkin)                                                     // the head
        .Box(-2, 14, 2, 1, 14, 2, WarRed)                                                       // a stripe of war paint
        .Box(-1, 13, 2, -1, 13, 2, Dark).Box(0, 13, 2, 0, 13, 2, Dark)                          // eyes
        .Box(-2, 16, -1, 1, 16, 1, Iron).Box(-3, 16, 0, -3, 18, 0, Bone).Box(2, 16, 0, 2, 18, 0, Bone) // the horned cap
        .Box(-3, 9, -1, 2, 9, 0, TeamDark);                                                     // a band, once it is someone's

    private static Builder SiegeTower(bool down)
    {
        var b = new Builder()
            .Box(-6, 1, -6, -5, 2, 5, Wood).Box(4, 1, -6, 5, 2, 5, Wood)                 // the bed it stands on
            .Box(-4, 1, -6, 3, 2, -5, Wood).Box(-4, 1, 4, 3, 2, 5, Wood)
            .Box(-7, 0, -5, -7, 3, -2, Dark).Box(6, 0, -5, 6, 3, -2, Dark)               // hind wheels
            .Box(-7, 0, 1, -7, 3, 4, Dark).Box(6, 0, 1, 6, 3, 4, Dark)                   // front wheels
            .Box(-7, 1, -4, -7, 2, -3, Iron).Box(6, 1, -4, 6, 2, -3, Iron)               // hubs
            .Box(-7, 1, 2, -7, 2, 3, Iron).Box(6, 1, 2, 6, 2, 3, Iron)
            .Box(-6, 3, -6, -5, 34, -5, Wood).Box(4, 3, -6, 5, 34, -5, Wood)             // corner posts
            .Box(-6, 3, 4, -5, 34, 5, Wood).Box(4, 3, 4, 5, 34, 5, Wood)
            .Box(-6, 4, -4, -6, 31, 3, TowerHide).Box(5, 4, -4, 5, 31, 3, TowerHide)               // hides on its sides
            .Box(-4, 4, -6, 3, 31, -6, TowerHide)                                             // and back
            .Box(-6, 11, -4, -6, 11, 3, Wood).Box(5, 11, -4, 5, 11, 3, Wood)             // cross battens
            .Box(-6, 21, -4, -6, 21, 3, Wood).Box(5, 21, -4, 5, 21, 3, Wood)
            .Box(-2, 3, 4, -2, 31, 4, Wood).Box(1, 3, 4, 1, 31, 4, Wood)                 // the ladder up its open front
            .Box(-1, 6, 4, 0, 6, 4, Wood).Box(-1, 12, 4, 0, 12, 4, Wood).Box(-1, 18, 4, 0, 18, 4, Wood).Box(-1, 24, 4, 0, 24, 4, Wood)
            .Box(-6, 31, -6, 5, 31, 5, Wood)                                             // the platform
            .Box(-6, 32, -6, 5, 34, -6, Wood).Box(-6, 32, -5, -6, 34, 5, Wood).Box(5, 32, -5, 5, 34, 5, Wood) // its parapet
            .Box(-6, 35, -6, 5, 35, -6, Team).Box(-6, 35, -5, -6, 35, 5, Team).Box(5, 35, -5, 5, 35, 5, Team)
            .Box(-6, 35, -6, -6, 41, -6, Wood).Box(-5, 38, -6, -3, 41, -6, Team)         // a banner on a pole
            .Box(-5, 14, -7, 4, 18, -7, TeamDark);                                       // and its colour on the back
        return down
            ? b.Box(-4, 31, 6, 3, 31, 13, Wood).Box(-4, 32, 6, -4, 32, 13, Dark).Box(3, 32, 6, 3, 32, 13, Dark) // the bridge let down
                .Box(-4, 32, 5, -4, 35, 5, Iron).Box(3, 32, 5, 3, 35, 5, Iron)          // and its chains
            : b.Box(-4, 31, 6, 3, 39, 6, Wood).Box(-4, 34, 7, 3, 34, 7, Dark).Box(-4, 37, 7, 3, 37, 7, Dark) // the bridge drawn up
                .Box(-4, 39, 5, -4, 40, 5, Iron).Box(3, 39, 5, 3, 40, 5, Iron);         // on its chains
    }

    public static ArrayMesh Build(string model)
    {
        var b = Make(model) ?? new Builder().Humanoid();
        return IsBoat(model) ? Mesh(b, BoatScaleOf(model), BoatLift) : Mesh(b);
    }

    /// <summary>
    /// How many times its voxels' size a boat of this model is drawn: <see cref="BoatScale"/>, but the deep-draft siege
    /// ship, which keeps to the open sea and never comes up the rivers past the docks, is drawn bigger still
    /// (<see cref="SiegeShipScale"/>).
    /// </summary>
    public static float BoatScaleOf(string model) =>
        (model.Contains('/') ? model[(model.LastIndexOf('/') + 1)..] : model) == "bombard_ship" ? SiegeShipScale : BoatScale;

    /// <summary>The deep-draft bombard ship's drawn size (see <see cref="BoatScaleOf"/>).</summary>
    public const float SiegeShipScale = 4f;

    /// <summary>
    /// Where the mouth of the bombard ship's gun is as drawn (see its model in <c>Make</c>): blocks ahead of the
    /// ship's middle, over its bow, and blocks above the water it floats on.
    /// </summary>
    public static (float Ahead, float Up) BombardMouth => (13.5f * SiegeShipScale / 8f, (3.5f + BoatLift) * SiegeShipScale / 8f);

    /// <summary>
    /// Boats are drawn this many times the size of their voxels, so a ship dwarfs the units it carries and reads as a
    /// ship from far out. Only the look is scaled: the boat is still one unit in the simulation, at its middle.
    /// </summary>
    public const float BoatScale = 2.5f;

    /// <summary>
    /// How far (voxels, before <see cref="BoatScale"/>) a boat's hull is raised: a boat floats with its feet on the
    /// water's surface, and its deck was built at the feet, so without this the water was drawn over the deck.
    /// </summary>
    private const int BoatLift = 2;

    /// <summary>The top of the deck those aboard stand on, in voxels before lifting and scaling, by boat model.</summary>
    private static int? BoatDeck(string model) => (model.Contains('/') ? model[(model.LastIndexOf('/') + 1)..] : model) switch
    {
        "ship" or "bombard_ship" or "schooner" or "pirate_sloop" => 0,
        "fishing_boat" => -1,
        _ => null,
    };

    /// <summary>Whether a model is a boat's (drawn scaled up and riding high, see <see cref="BoatScale"/>).</summary>
    public static bool IsBoat(string model) => BoatDeck(model) != null;

    /// <summary>How high (blocks) over the water the deck of a boat drawn with this model is: where those aboard stand.</summary>
    public static float DeckHeight(string model) =>
        BoatDeck(model) is { } deck ? (deck + BoatLift) * BoatScaleOf(model) * VoxelSize / ChunkMesher.BlockSize : 0f;

    private static Builder? Make(string model) => model switch
    {
        // The mercenary companies' soldiers: in the voxel look, the Settlers they are repainted from (see scripts/restyle/companies.py).
        "raven_captain" => Make("marshal"),
        "raven_shield" => Make("knight"),
        "raven_crossbow" => Make("crossbowman"),
        "sash_captain" => Make("wolfheart"),
        "sash_blade" => Make("pathfinder"),
        "sash_archer" => Make("ranger"),
        "dune_captain" => Make("horselord"),
        "dune_lancer" => Make("lancer"),
        "dune_outrider" => Make("outrider"),
        "cowl_captain" => Make("bowmaster"),
        "cowl_longbow" => Make("longbowman"),
        "cowl_spear" => Make("spearman"),
        "oath_captain" => Make("battle_priest"),
        "oath_knight" => Make("knight"),
        "oath_sister" => Make("healer"),
        "worker" => new Builder().Humanoid()
            .Box(3, 3, 0, 3, 11, 0, Wood).Box(2, 11, -1, 4, 11, 1, Steel),               // pickaxe
        "spearman" => new Builder().Humanoid().Cape(bottom: 3)
            .Box(-2, 13, -2, 1, 14, 1, Steel).Box(-1, 15, -2, 0, 15, 1, Team)            // helmet and crest
            .Box(3, 1, 1, 3, 17, 1, Wood).Box(3, 18, 1, 3, 20, 1, Steel)                 // spear
            .Box(-4, 5, -2, -4, 10, 1, TeamDark),                                        // shield
        "archer" => new Builder().Humanoid()
            .Box(-2, 13, -3, 1, 14, 1, TeamDark)                                         // hood
            .Bow(4, 14)
            .Box(0, 6, -2, 1, 11, -2, Wood),                                             // quiver
        "sapper" => new Builder().Humanoid()
            .Box(-2, 13, -2, 1, 14, 1, Steel).Box(-2, 13, -2, 1, 13, 1, Team)           // helmet with a band
            .Box(3, 4, 0, 3, 11, 0, Wood).Box(3, 1, -1, 3, 3, 1, Steel),                 // shovel
        "mage" => new Builder().Robe()
            .Box(-2, 14, -2, 1, 14, 1, TeamDark).Box(-1, 15, -1, 0, 16, 0, TeamDark).Box(-1, 17, -1, -1, 18, -1, Team)
            .Box(3, 0, 1, 3, 15, 1, Wood).Box(3, 16, 1, 3, 16, 1, Glow),
        "healer" => new Builder().Robe()
            .Box(-2, 13, -3, 1, 14, 1, Cloth).Box(-2, 10, -3, 1, 12, -3, Cloth)          // white hood
            .Box(-2, 6, 1, 1, 9, 1, Cloth).Box(-1, 6, 1, 0, 9, 1, Team).Box(-2, 8, 1, 1, 8, 1, Team) // apron with a cross
            .Box(-4, 4, -1, -4, 6, 0, Leather).Box(-4, 7, -1, -4, 7, 0, Leaf)            // satchel of herbs
            .Box(3, 0, 1, 3, 13, 1, Wood).Box(3, 14, 0, 3, 14, 2, Leaf).Box(3, 15, 1, 3, 15, 1, Lamp), // staff tied with leaves
        // The Elves' own: slim, fair-haired, in leaf green with their owner's colour.
        // A glade warden: a leaf-bladed sword and a leaf-shaped shield, a green cloak.
        "glade_warden" => new Builder().Elf().Cape(bottom: 3)
            .Box(-2, 14, -2, 1, 14, 1, Steel).Box(-2, 13, -2, -2, 13, 1, Steel).Box(1, 13, -2, 1, 13, 1, Steel) // circlet helm
            .Box(2, 4, 1, 2, 5, 1, Gold).Box(2, 6, 1, 2, 12, 1, Steel).Box(2, 13, 1, 2, 13, 1, Steel)            // leaf blade
            .Box(-4, 5, -1, -4, 10, 1, ElfGreen).Box(-4, 6, 2, -4, 9, 2, ElfGreen).Box(-4, 7, -1, -4, 8, 1, Team), // leaf shield
        // An elf archer: a hood, a longbow as tall as she is, a quiver.
        "elf_archer" => new Builder().Elf()
            .Box(-2, 13, -3, 1, 14, 1, ElfGreenDark).Box(-1, 15, -2, 0, 15, -1, ElfGreenDark)                  // pointed hood
            .Bow(1, 16, x: -4, wood: Yew)
            .Box(0, 6, -2, 1, 12, -2, Leather).Box(0, 13, -2, 1, 13, -2, Cloth),                                 // quiver and fletchings
        // The wildwood queen (a hero): an elf archer's longbow of heartwood, a green cape, and a crown of antlers budding with
        // leaves round a glowing green stone.
        "wildwood_queen" => new Builder().Elf().Cape(bottom: 2)
            .Box(-2, 14, -2, 1, 14, 1, Gold).Box(-1, 14, 2, 0, 14, 2, Lamp)                                      // circlet, green stone
            .Box(-3, 15, 0, -3, 17, 0, Antler).Box(-4, 17, 0, -4, 18, 0, Antler).Box(2, 15, 0, 2, 17, 0, Antler).Box(3, 17, 0, 3, 18, 0, Antler) // antlers
            .Box(-5, 18, 0, -5, 18, 0, Leaf).Box(4, 18, 0, 4, 18, 0, Leaf)                                       // budding leaves
            .Bow(1, 16, x: -4, wood: Bark)
            .Box(0, 6, -2, 1, 12, -2, Leather).Box(0, 13, -2, 1, 13, -2, Gold),                                  // quiver, golden fletchings
        // A druid: a long robe, a crown of leaves, and a crooked staff with green growing from its head.
        "druid" => new Builder().Elf(legs: false).Box(-2, 0, -1, 1, 4, 0, TeamDark).Box(-2, 0, 1, 1, 1, 1, TeamDark)
            .Box(-2, 9, 1, 1, 9, 1, ElfGreenDark)                                                             // mantle
            .Box(-2, 14, -2, 1, 14, 1, Leaf).Box(-2, 15, -2, -2, 15, -2, Leaf).Box(1, 15, 1, 1, 15, 1, Leaf)   // crown of leaves
            .Box(3, 0, 1, 3, 14, 1, Wood).Box(4, 14, 1, 4, 16, 1, Wood)                                       // crooked staff
            .Box(3, 16, 0, 5, 17, 2, Leaf).Box(4, 18, 1, 4, 18, 1, Lamp),
        // A treant (Wake the wood): a walking tree half again as tall as an elf, root legs and branch arms, eyes glowing in
        // the bark under a crown of leaves, a sash of moss and its owner's colour round the trunk.
        "treant" => new Builder()
            .Box(-4, 0, -1, -2, 7, 1, Bark).Box(1, 0, -1, 3, 7, 1, Bark)                                        // root legs
            .Box(-5, 0, 2, -3, 0, 3, BarkDark).Box(2, 0, 2, 4, 0, 3, BarkDark)                                 // root toes
            .Box(-5, 0, -2, -5, 0, -1, BarkDark).Box(4, 0, -2, 4, 0, -1, BarkDark)
            .Box(-4, 8, -2, 3, 18, 2, Bark)                                                                    // the trunk
            .Box(-2, 9, 3, -2, 16, 3, BarkDark).Box(1, 8, 3, 1, 13, 3, BarkDark).Box(-4, 12, -3, 3, 12, -3, BarkDark) // grooves
            .Box(-4, 10, -2, 3, 11, 2, Team).Box(-4, 10, 3, 3, 10, 3, Moss).Box(-1, 11, 3, 0, 11, 3, TeamDark)   // sash
            .Box(-2, 15, 3, -2, 15, 3, TreantEye).Box(1, 15, 3, 1, 15, 3, TreantEye)                           // glowing eyes
            .Box(-3, 16, 3, -1, 16, 3, BarkDark).Box(0, 16, 3, 2, 16, 3, BarkDark)                             // heavy brows
            .Box(-1, 13, 3, 0, 13, 3, Dark)                                                                     // a knot of a mouth
            .Box(-6, 9, -1, -5, 16, 0, Bark).Box(4, 9, -1, 5, 16, 0, Bark)                                     // branch arms
            .Box(-7, 7, -1, -7, 9, 0, BarkDark).Box(6, 7, -1, 6, 9, 0, BarkDark)                               // twig fingers
            .Box(-7, 16, -1, -7, 18, -1, Bark).Box(6, 16, -1, 6, 18, -1, Bark)                                 // shoots off the arms
            .Box(-8, 18, -2, -6, 19, 0, Leaf).Box(5, 18, -2, 7, 19, 0, Leaf)
            .Box(-5, 19, -3, 4, 23, 3, Leaf).Box(-4, 24, -2, 3, 25, 2, Leaf)                                    // crown of leaves
            .Box(-5, 21, 3, -3, 22, 3, Moss).Box(2, 22, -3, 4, 23, -3, Moss).Box(-1, 25, -1, 0, 25, 0, Moss)
            .Box(-2, 23, 3, -2, 23, 3, Team).Box(1, 20, 3, 1, 20, 3, Team).Box(3, 24, 0, 3, 24, 0, Team),        // leaves in its owner's colour
        // The Dwarves' own: short, broad and bearded, in iron and their owner's colour.
        // An ironshield: plate and a crested helm, a great iron-rimmed shield and a war hammer.
        "ironshield" => new Builder().Dwarf()
            .Box(-2, 11, -2, 1, 12, 1, Steel).Box(-1, 13, -1, 0, 13, 0, Team).Box(-1, 9, 2, -1, 11, 2, Steel)   // helm, crest, nasal
            .Box(-4, 7, -1, -4, 7, 1, Steel).Box(3, 7, -1, 3, 7, 1, Steel)                                    // shoulder plates
            .Box(-5, 1, -2, -5, 8, 2, Iron).Box(-5, 2, -1, -5, 7, 1, TeamDark).Box(-6, 4, 0, -6, 5, 0, Steel)   // shield and boss
            .Box(3, 2, 1, 3, 10, 1, Wood).Box(2, 10, 0, 4, 12, 2, Iron),                                      // war hammer
        // A crossbowman: a steel cap, a heavy crossbow held level before him, a case of bolts on his back.
        "crossbowman" => new Builder().Dwarf()
            .Box(-2, 11, -2, 1, 12, 1, Steel).Box(-3, 11, -2, 2, 11, 1, Steel)                                // kettle helm
            .Box(0, 6, 3, 0, 6, 7, Wood).Box(-3, 6, 7, 3, 6, 7, Steel).Box(0, 7, 6, 0, 7, 7, Steel)            // crossbow
            .Box(0, 4, -2, 1, 8, -2, Leather).Box(0, 9, -2, 1, 9, -2, Steel),                                // bolt case
        // A runesmith: a long apron over a robe, a gold circlet with a glowing rune, a stone-headed rune hammer.
        "runesmith" => new Builder().Dwarf(legs: false).Box(-3, 0, -1, 2, 2, 1, TeamDark)
            .Box(-2, 0, 2, 1, 2, 2, Leather)                                                                 // apron below the beard
            .Box(-2, 11, -2, 1, 11, 1, Gold).Box(0, 11, 2, 0, 11, 2, Glow)                                    // circlet and rune
            .Box(3, 0, 1, 3, 11, 1, Wood).Box(2, 11, 0, 4, 13, 2, Rock).Box(3, 12, 3, 3, 12, 3, Glow),         // rune hammer
        // The Reptilians' own: lizardfolk of the swamp, green-scaled with long tails, in their owner's colour.
        // A scale guard: a bone-rimmed shield of hide and a club set with obsidian teeth.
        "scale_guard" => new Builder().Lizard()
            .Box(-2, 7, -1, 1, 8, 0, LizardScaleDark).Box(-3, 9, -1, -3, 9, 0, Bone).Box(2, 9, -1, 2, 9, 0, Bone)  // thick scales, bone pauldrons
            .Box(-4, 4, -1, -4, 9, 1, Hide).Box(-4, 4, -1, -4, 4, 1, Bone).Box(-4, 9, -1, -4, 9, 1, Bone)         // hide shield rimmed with bone
            .Box(2, 4, 1, 2, 11, 1, Wood).Box(3, 8, 1, 3, 11, 1, Obsidian).Box(1, 9, 1, 1, 11, 1, Obsidian),       // club with obsidian teeth
        // The swamp king (a hero): an old bull of a scale guard, crowned in bone, with an obsidian-toothed maul.
        "swamp_king" => new Builder().Lizard()
            .Box(-2, 7, -1, 1, 8, 0, LizardScaleDark).Box(-3, 9, -1, -3, 9, 0, Bone).Box(2, 9, -1, 2, 9, 0, Bone)  // thick scales, bone pauldrons
            .Box(-2, 13, -2, 1, 13, 1, Bone).Box(-2, 14, -2, -2, 14, -2, Bone).Box(1, 14, -2, 1, 14, -2, Bone)    // bone crown
            .Box(-1, 14, 1, 0, 15, 1, Bone)
            .Box(-4, 4, -1, -4, 9, 1, Hide).Box(-4, 4, -1, -4, 4, 1, Bone).Box(-4, 9, -1, -4, 9, 1, Bone)         // hide shield rimmed with bone
            .Box(2, 4, 1, 2, 12, 1, Wood).Box(2, 9, 0, 3, 12, 2, Obsidian),                                     // great maul
        // A blowpiper: a long reed blowpipe held to the snout, a pouch of darts.
        "blowpiper" => new Builder().Lizard()
            .Box(0, 11, 4, 0, 11, 10, Reed).Box(0, 11, 10, 0, 11, 10, Toxic)                                     // blowpipe, a venom-green dart
            .Box(1, 6, 1, 1, 7, 1, Leather).Box(-2, 7, -2, -1, 9, -2, Leather),                                  // dart pouch, quiver
        // A raptor rider: a lizard warrior on a swamp raptor, a bone-headed spear couched under its arm.
        "raptor_rider" => new Builder().Raptor()
            .Box(-3, 7, -3, 2, 8, 2, TeamDark)                                                                   // saddle cloth down the flanks
            .Lizard(legs: false, lift: 4)
            .Box(-2, 11, -1, 1, 12, 0, LizardScaleDark)                                                          // thick scales
            .Box(2, 8, 1, 2, 22, 1, Wood).Box(2, 23, 1, 2, 25, 1, Bone),                                         // bone-headed spear
        // A marsh shaman: a reed cloak, a frog-skull necklace and a crooked staff hung with a glowing bog light.
        "marsh_shaman" => new Builder().Lizard(legs: false).Box(-2, 0, -1, 1, 4, 0, Reed).Box(-2, 0, -1, 1, 0, 0, LizardScaleDark)
            .Box(-2, 6, -2, 1, 9, -2, Reed).Box(-1, 9, 1, 0, 9, 1, Bone)                                         // reed cloak, skull necklace
            .Box(3, 0, 1, 3, 13, 1, Wood).Box(4, 13, 1, 4, 14, 1, Wood).Box(4, 15, 1, 4, 15, 1, BogLight),        // staff and bog light
        // The Reptilians' versions of everyone's: a fisher with a net and a reed basket, a digger with a bone shovel.
        "reptilians/worker" => new Builder().Lizard()
            .Box(2, 3, 0, 2, 11, 0, Wood).Box(1, 11, -1, 3, 11, 1, Bone)                                         // bone hoe
            .Box(-2, 6, -3, 1, 9, -2, Reed),                                                                     // reed basket on the back
        "reptilians/sapper" => new Builder().Lizard()
            .Box(-2, 12, -2, 1, 12, 1, Hide)                                                                     // hide cap
            .Box(2, 2, 0, 2, 9, 0, Wood).Box(2, 0, -1, 2, 1, 1, Bone),                                           // bone shovel
        // Clan Kage's own: ratfolk ninja in dark wrappings, with their owner's colour on sash and headband.
        // A kunoichi: a mask over the snout and two short blades.
        "kunoichi" => new Builder().Rat()
            .Box(-1, 10, 2, 0, 10, 3, NinjaCloth)                                                                // mask over the jaw
            .Box(-3, 4, 1, -3, 8, 1, Steel).Box(-3, 4, 0, -3, 4, 0, Dark)                                       // blade in the left hand
            .Box(2, 4, 1, 2, 8, 1, Steel).Box(2, 4, 0, 2, 4, 0, Dark),                                          // and the right
        // A shinobi: a hood, a short sword across the back and a grappling hook coiled at the hip.
        "shinobi" => new Builder().Rat()
            .Box(-2, 13, -2, 1, 13, 1, NinjaCloth)                                                               // hood
            .Box(-2, 7, -2, 1, 11, -2, Dark).Box(1, 11, -2, 2, 11, -2, Steel)                                    // sword on the back
            .Box(-3, 6, 0, -3, 7, 1, Iron).Box(-4, 7, 1, -4, 7, 1, Iron),                                        // grappling hook
        // A shuriken thrower: a bandolier of throwing stars and one ready in the hand.
        "shuriken_thrower" => new Builder().Rat()
            .Box(-2, 9, 1, -2, 9, 1, Steel).Box(-1, 8, 1, -1, 8, 1, Steel).Box(0, 7, 1, 0, 7, 1, Steel).Box(1, 6, 1, 1, 6, 1, Steel) // bandolier
            .Box(2, 6, 1, 3, 7, 1, Steel).Box(3, 6, 2, 3, 6, 2, Steel),                                          // a star in the hand
        // A shadow caster: a long hooded robe and a crooked staff topped with a violet shadow flame.
        "shadow_caster" => new Builder().Rat(legs: false).Box(-2, 0, -1, 1, 4, 0, NinjaCloth).Box(-2, 0, -1, 1, 0, 0, TeamDark)
            .Box(-2, 13, -2, 1, 13, 1, NinjaClothLight).Box(-1, 14, -2, 0, 14, -1, NinjaClothLight)               // hood
            .Box(3, 0, 1, 3, 14, 1, DeadWood).Box(4, 14, 1, 4, 14, 1, DeadWood).Box(4, 15, 1, 4, 16, 1, BlightVein), // staff and shadow flame
        // The master ninja (a hero, trained for clan honour): an old grey rat with a white beard, a cape of its owner's
        // colour down the back and a long sword with a gold guard held up in the right hand.
        "master_ninja" => new Builder().Rat()
            .Box(-2, 10, -2, 1, 12, 1, RatGrey).Box(-1, 10, 2, 0, 11, 3, RatGrey).Box(-1, 11, 4, 0, 11, 4, RatPink) // grey head
            .Box(-2, 12, 1, -2, 12, 1, RatEye).Box(1, 12, 1, 1, 12, 1, RatEye).Box(-2, 12, -2, 1, 12, 0, Team)    // eyes, headband
            .Box(-1, 9, 2, 0, 9, 3, Bone).Box(0, 8, 3, 0, 8, 3, Bone)                                            // white beard
            .Box(-2, 5, -2, 1, 10, -2, TeamDark)                                                                 // cape
            .Box(2, 2, 1, 2, 3, 1, Dark).Box(2, 4, 0, 2, 4, 2, Gold).Box(2, 5, 1, 2, 15, 1, Steel),              // long sword
        // Clan Kage's versions of everyone's: a worker with a basket and sickle, a sapper with a pick and a mask.
        "kage/worker" => new Builder().Rat()
            .Box(2, 3, 1, 2, 8, 1, Wood).Box(2, 8, 2, 2, 8, 3, Steel)                                            // sickle
            .Box(-2, 6, -3, 1, 9, -2, Reed),                                                                     // basket on the back
        "kage/sapper" => new Builder().Rat()
            .Box(-1, 10, 2, 0, 10, 3, Leather)                                                                   // dust mask
            .Box(2, 2, 0, 2, 10, 0, Wood).Box(1, 10, -1, 3, 10, 1, Iron),                                        // pick
        // The Fey's own: slight winged tricksters with their owner's colour on tunic and wings.
        // A sprite: a long thorn for a spear and a crown of little leaves.
        "sprite" => new Builder().Fey()
            .Box(-2, 15, -2, 1, 15, 1, Leaf)                                                                     // leaf crown
            .Box(2, 2, 1, 2, 14, 1, Wood).Box(2, 15, 1, 2, 16, 1, Antler),                                       // thorn spear
        // A wisp: a ball of witchfire floating at head height, a tiny fey at its heart, trailing sparks below.
        "wisp" => new Builder()
            .Box(-3, 7, -3, 2, 12, 2, WispGlow).Box(-2, 6, -2, 1, 13, 1, WispGlow)                               // the glow
            .Box(-1, 8, 3, 0, 11, 3, WispCore).Box(-1, 9, 3, 0, 10, 3, Team)                                     // its bright heart
            .Box(-4, 9, -1, -4, 11, 0, Team).Box(3, 9, -1, 3, 11, 0, Team)                                       // little wings
            .Box(-1, 4, 0, 0, 5, 0, WispGlow).Box(0, 2, -1, 0, 2, -1, WispGlow).Box(-1, 0, 0, -1, 0, 0, WispCore), // trail of sparks
        // An enchanter: a long cloak of leaves, a crown of antlers and a staff topped with a glowing orb.
        "enchanter" => new Builder().Fey(legs: false).Box(-2, 0, -1, 1, 4, 0, Leaf).Box(-2, 0, 1, 1, 1, 1, TeamDark)
            .Box(-3, 2, -2, 2, 9, -2, Leaf)                                                                      // cloak of leaves
            .Box(-3, 15, 0, -3, 17, 0, Antler).Box(-4, 17, 0, -4, 18, 0, Antler).Box(2, 15, 0, 2, 17, 0, Antler).Box(3, 17, 0, 3, 18, 0, Antler) // antlers
            .Box(3, 0, 1, 3, 14, 1, Wood).Box(3, 15, 0, 4, 16, 2, WispGlow).Box(3, 15, 1, 3, 15, 1, WispCore),   // staff and orb
        // A wild huntsman: a fey lord of the Wild Hunt on a white stag crowned with antlers, wings folded, a long spear
        // tipped with glowing elf-struck stone and a hunting horn at its side.
        "wild_huntsman" => new Builder().Mount(StagWhite)
            .Box(-2, 13, 8, -2, 15, 8, Antler).Box(-3, 15, 7, -3, 17, 7, Antler).Box(-4, 17, 7, -4, 18, 6, Antler)   // antlers
            .Box(1, 13, 8, 1, 15, 8, Antler).Box(2, 15, 7, 2, 17, 7, Antler).Box(3, 17, 7, 3, 18, 6, Antler)
            .Box(-2, 16, 8, -2, 16, 9, Antler).Box(1, 16, 8, 1, 16, 9, Antler)
            .Box(-2, 12, 8, -2, 12, 8, FeyEye).Box(1, 12, 8, 1, 12, 8, FeyEye)                                   // glowing eyes
            .Box(-3, 6, -4, 2, 9, 1, TeamDark)                                                                   // caparison down the flanks
            .Fey(legs: false, wings: false, lift: 6)
            .Box(-5, 14, -2, -1, 17, -2, FeyWing).Box(0, 14, -2, 4, 17, -2, FeyWing)                             // wings folded up
            .Box(-2, 21, -2, 1, 21, 1, Leaf)                                                                     // leaf crown
            .Box(-4, 10, 0, -4, 11, 1, Antler)                                                                   // hunting horn
            .Box(2, 12, 1, 2, 24, 1, Wood).Box(2, 25, 1, 2, 26, 1, WispGlow),                                    // elf-struck spear
        // The Fey's versions of everyone's: a worker with a basket of mushrooms, a sapper with a digging stick, a healer with a dewdrop.
        "fey/worker" => new Builder().Fey()
            .Box(2, 3, 1, 2, 8, 1, Wood).Box(2, 8, 2, 2, 8, 3, Steel)                                            // sickle
            .Box(-2, 5, 2, 1, 7, 3, Reed).Box(-1, 8, 2, 0, 8, 3, Fire),                                          // basket with a red cap in it
        "fey/sapper" => new Builder().Fey(wings: false)
            .Box(-6, 9, -2, -1, 12, -2, FeyWing).Box(0, 9, -2, 5, 12, -2, FeyWing)                               // short wings, folded up
            .Box(2, 2, 0, 2, 10, 0, Wood).Box(1, 10, -1, 3, 10, 1, Antler),                                      // antler pick
        "fey/healer" => new Builder().Fey(legs: false).Box(-2, 0, -1, 1, 4, 0, Cloth).Box(-2, 0, 1, 1, 1, 1, Team)
            .Box(3, 0, 1, 3, 13, 1, Wood).Box(3, 14, 1, 3, 15, 1, Glow),                                         // staff with a dewdrop
        "rider" => new Builder().Mount(Horse)
            .Box(-3, 5, -4, 2, 9, 1, TeamDark)                                           // caparison down the flanks
            .Humanoid(lift: 6, legs: false)
            .Box(3, 12, 1, 3, 24, 1, Wood).Box(3, 25, 1, 3, 26, 1, Steel),               // lance

        // The Orcs' versions of the trained types: bigger, green, tusked, with crude bone and iron gear.
        // The Elves' versions of everyone's: a woodsman with an axe and a green hat, a sapper in a moss-green coat.
        "elves/worker" => new Builder().Elf()
            .Box(-2, 13, -2, 1, 14, 1, ElfGreenDark)                                                         // green hat
            .Box(3, 3, 0, 3, 12, 0, Wood).Box(3, 11, 1, 3, 12, 2, Steel),                                     // axe
        "elves/sapper" => new Builder().Elf()
            .Box(-2, 14, -2, 1, 14, 1, Steel).Box(-2, 13, -2, 1, 13, 1, ElfGreen)                            // helm with a band
            .Box(3, 4, 0, 3, 11, 0, Wood).Box(3, 1, -1, 3, 3, 1, Steel),                                      // shovel
        // The Dwarves' versions of everyone's: a miner with a pick and a lamp on his cap, a sapper with a powder keg.
        "dwarves/worker" => new Builder().Dwarf()
            .Box(-2, 11, -2, 1, 12, 1, Leather).Box(-1, 12, 2, -1, 12, 2, Lamp)                               // cap and lamp
            .Box(3, 2, 0, 3, 10, 0, Wood).Box(2, 10, -1, 4, 10, 1, Steel),                                    // pick
        "dwarves/sapper" => new Builder().Dwarf()
            .Box(-2, 11, -2, 1, 12, 1, Steel).Box(-2, 11, -2, 1, 11, 1, Team)                                 // helm with a band
            .Box(3, 2, 0, 3, 9, 0, Wood).Box(3, 0, -1, 3, 1, 1, Steel)                                        // shovel
            .Box(-2, 4, -3, 1, 7, -2, Wood).Box(-2, 5, -3, 1, 5, -2, Iron).Box(-1, 8, -3, -1, 8, -3, Fire),     // powder keg and fuse
        "orcs/worker" => new Builder().Orc()
            .Box(3, 3, 0, 3, 12, 0, Wood).Box(2, 12, -1, 4, 13, 1, Rock)                 // stone pick
            .Box(-2, 6, -3, 1, 10, -2, Hide),                                            // hide sack on the back
        "orcs/spearman" => new Builder().Orc()
            .Box(-2, 15, -1, 1, 15, 2, Iron)                                             // horned helm
            .Box(-3, 15, 0, -3, 17, 0, Bone).Box(2, 15, 0, 2, 17, 0, Bone)
            .Box(3, 1, 1, 3, 20, 1, Wood).Box(3, 21, 1, 3, 23, 1, Bone)                  // bone-tipped spear
            .Box(-5, 4, -2, -5, 11, 2, TeamDark).Box(-6, 7, 0, -6, 8, 0, Bone),          // round shield with a boss
        "orcs/archer" => new Builder().Orc()
            .Box(-2, 15, -1, 1, 15, 2, Team).Box(1, 16, -1, 1, 18, -1, Bone)             // headband and a bone
            .Bow(2, 17, -5, Bone)                                                        // big horn bow
            .Box(0, 7, -2, 2, 13, -2, Hide),                                             // quiver
        "orcs/rider" => new Builder().WarBoar()
            .Box(-4, 4, -4, 3, 9, 1, TeamDark)                                           // hide cloth down the flanks
            .Orc(lift: 5, legs: false)
            .Box(-2, 20, -1, 1, 20, 2, Iron).Box(-3, 20, 0, -3, 22, 0, Bone).Box(2, 20, 0, 2, 22, 0, Bone)
            .Box(3, 8, 1, 3, 22, 1, Wood).Box(3, 19, 2, 3, 23, 4, Steel),                // war axe
        "orcs/sapper" => new Builder().Orc()
            .Box(-2, 15, -1, 1, 15, 2, Leather).Box(-2, 14, 2, 1, 14, 2, Lamp)           // cap and goggles
            .Box(3, 4, 0, 3, 13, 0, Wood).Box(3, 0, -1, 3, 3, 1, Iron)                   // big shovel
            .Box(-3, 6, -4, 2, 11, -2, Leather).Box(-1, 12, -3, -1, 13, -3, Fire),       // powder sack with a fuse
        "orcs/mage" => new Builder().Orc(legs: false)
            .Box(-3, 0, -1, 2, 4, 1, TeamDark)                                           // long hide skirt
            .Box(-2, 11, 2, 1, 14, 2, Bone).Box(-1, 13, 2, -1, 13, 2, Toxic).Box(0, 13, 2, 0, 13, 2, Toxic) // skull mask
            .Box(-3, 15, -1, 2, 15, 2, Team).Box(-3, 16, -1, -3, 18, -1, Team).Box(2, 16, -1, 2, 18, -1, Team).Box(-1, 16, -1, 0, 19, -1, Team) // feathered crown
            .Box(3, 0, 1, 3, 17, 1, Bone).Box(2, 18, 0, 4, 20, 2, Bone).Box(3, 19, 3, 3, 19, 3, Toxic), // bone staff with a skull
        "orcs/healer" => new Builder().Orc(legs: false)
            .Box(-3, 0, -1, 2, 4, 1, TeamDark)                                           // long hide skirt
            .Box(-2, 15, -1, 1, 15, 2, Moss).Box(-2, 16, 0, 1, 16, 1, Leaf)              // moss cap
            .Box(-4, 6, -1, -4, 9, 1, Hide).Box(-4, 10, 0, -4, 10, 0, Leaf)              // pouch of herbs
            .Box(3, 0, 1, 3, 16, 1, Wood).Box(2, 17, 0, 4, 18, 2, Leaf).Box(3, 19, 1, 3, 19, 1, Toxic), // branch staff

        // The Orcs' war drummer (War drums): a great hide drum slung on its belly, bone sticks raised, a crest of feathers.
        "war_drummer" => new Builder().Orc()
            .Box(-2, 15, -1, 1, 15, 2, TeamDark).Box(-1, 16, 0, 0, 18, 0, Team)           // band and feathers
            .Box(-3, 4, 3, 2, 10, 6, Wood).Box(-3, 5, 7, 2, 9, 7, Cloth)                // drum shell and its head
            .Box(-3, 4, 3, 2, 4, 6, Bone).Box(-3, 10, 3, 2, 10, 6, Bone)                // bone hoops
            .Box(-4, 6, 0, -4, 12, 0, Bone).Box(3, 6, 0, 3, 12, 0, Bone)                // drumsticks
            .Box(-4, 13, 0, -4, 13, 0, Hide).Box(3, 13, 0, 3, 13, 0, Hide),

        // The glider (Gliding): a scout in a leather cap and goggles, its wings of cream canvas on cane spars behind its arms.
        "glider" => new Builder().Humanoid()
            .Box(-2, 13, -2, 1, 14, 1, Leather).Box(-2, 13, 2, 1, 13, 2, Iron)            // cap and goggles
            .Box(-4, 4, -3, -4, 10, -1, Cloth).Box(3, 4, -3, 3, 10, -1, Cloth)            // the canvas wings
            .Box(-4, 10, -1, -4, 10, -1, Team).Box(3, 10, -1, 3, 10, -1, Team)            // the owner's stripe
            .Box(-4, 3, -3, -4, 10, -3, Wood).Box(3, 3, -3, 3, 10, -3, Wood),             // cane spars
        // The Orcs' skyreaver (Skyreavers): a big orc on bat wings of dark hide over bone spars, an iron cleaver in its fist.
        "skyreaver" => new Builder().Orc()
            .Box(-4, 3, -3, -4, 11, -1, Hide).Box(3, 3, -3, 3, 11, -1, Hide)              // the hide wings
            .Box(-4, 11, -3, -4, 11, -1, Bone).Box(3, 11, -3, 3, 11, -1, Bone)            // bone spars
            .Box(-4, 2, -2, -4, 2, -2, Hide).Box(3, 2, -2, 3, 2, -2, Hide)
            .Box(3, 3, 1, 3, 6, 2, Iron),                                                 // cleaver

        // The delver (Cave guides): a hooded guide with a lamp on its brow, a pack with a coil of rope and a crystal-tipped staff.
        "delver" => new Builder().Humanoid()
            .Box(-2, 13, -3, 1, 14, 1, DarkRock).Box(-2, 15, -2, 1, 15, 0, DarkRock)      // a dark hood
            .Box(-1, 14, 2, 0, 14, 2, Lamp)                                              // a lamp on its brow
            .Box(-2, 6, 1, 1, 9, 1, TeamDark)                                            // jerkin
            .Box(-2, 5, -3, 1, 10, -3, Leather).Box(-2, 8, -4, 1, 9, -4, Rock)           // pack with a coil of rope
            .Box(3, 1, 1, 3, 15, 1, Wood).Box(3, 16, 0, 3, 17, 2, Crystal),              // staff tipped with crystal

        // Settler forms.
        "foreman" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 14, 1, Leather).Box(-2, 13, 2, 1, 13, 2, Leather)        // cap with a brim
            .Box(-2, 6, 1, 1, 9, 1, Leather)                                             // apron
            .Box(3, 3, 0, 3, 10, 0, Wood).Box(3, 10, -1, 3, 12, 2, Steel),               // hammer
        // A hero: a foreman in a gold-banded master's cap, a sash in its owner's colour, a builder's square and a
        // rolled plan on its back, and a gilded mallet, so its workers see whom to follow.
        "master_builder" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 14, 1, Leather).Box(-3, 13, 2, 2, 13, 3, Leather)        // cap with a wide brim
            .Box(-2, 13, -2, 1, 13, 1, Gold).Box(-1, 15, -1, 0, 15, 0, Team)             // gold band, a tuft in its colour
            .Box(-2, 6, 1, 1, 9, 1, Leather).Box(-2, 9, -1, 1, 9, 1, Team)               // apron and sash
            .Box(-4, 9, -1, -3, 10, 1, Gold).Box(2, 9, -1, 3, 10, 1, Gold)               // gilded shoulder pieces
            .Box(-3, 5, -3, -3, 13, -3, Gold).Box(-3, 5, -3, 1, 5, -3, Gold)             // builder's square on its back
            .Box(-1, 8, -4, 2, 9, -3, Cloth).Box(2, 8, -4, 2, 9, -3, Team)               // rolled plan, ribbon in its colour
            .Box(3, 3, 0, 3, 10, 0, Wood).Box(3, 10, -1, 3, 12, 2, Gold),                // gilded mallet
        "militia" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 13, 1, Leather)                                          // leather cap
            .Box(3, 1, 1, 3, 15, 1, Wood).Box(3, 16, 1, 3, 17, 1, Steel),                // short spear
        "knight" => new Builder().Humanoid().Rank().Cape(bottom: 1)
            .Box(-2, 10, -2, 1, 14, 1, Steel).Box(-2, 11, 1, 1, 11, 1, Dark)             // great helm and visor
            .Box(-1, 15, -2, 0, 17, 1, Team)                                             // plume
            .Box(-2, 7, 1, 1, 9, 1, Steel)                                               // breastplate
            .Box(-4, 9, -2, -3, 10, 1, Steel).Box(2, 9, -2, 3, 10, 1, Steel)             // broad pauldrons
            .Box(3, 4, 1, 3, 5, 1, Dark).Box(3, 6, 0, 3, 6, 2, Steel).Box(3, 7, 1, 3, 15, 1, Steel) // longsword
            .Box(-4, 4, -2, -4, 11, 2, TeamDark),                                        // big shield
        // A hero: a knight in gilded armour with a crown on the helm and a tall banner on its back, so the
        // army sees where it stands.
        "marshal" => new Builder().Humanoid().Rank().Cape(bottom: 1)
            .Box(-2, 10, -2, 1, 14, 1, Steel).Box(-2, 11, 1, 1, 11, 1, Dark)             // great helm and visor
            .Box(-2, 15, -2, 1, 15, 1, Gold)                                             // crown band
            .Box(-2, 16, -2, -2, 16, -2, Gold).Box(1, 16, -2, 1, 16, -2, Gold)
            .Box(-2, 16, 1, -2, 16, 1, Gold).Box(1, 16, 1, 1, 16, 1, Gold)               // crown points
            .Box(-2, 7, 1, 1, 9, 1, Steel).Box(-1, 8, 1, 0, 8, 1, Gold)                  // breastplate with a gold boss
            .Box(-4, 9, -2, -3, 10, 1, Gold).Box(2, 9, -2, 3, 10, 1, Gold)               // gilded pauldrons
            .Box(3, 4, 1, 3, 5, 1, Dark).Box(3, 6, 0, 3, 6, 2, Gold).Box(3, 7, 1, 3, 15, 1, Steel) // longsword
            .Box(-4, 4, -2, -4, 11, 2, TeamDark)                                         // big shield
            .Box(0, 4, -3, 0, 26, -3, Wood).Box(0, 27, -3, 0, 27, -3, Gold)              // banner pole on the back
            .Box(1, 19, -3, 6, 25, -3, Team).Box(1, 25, -3, 6, 25, -3, Gold)             // the banner
            .Box(3, 21, -3, 4, 23, -3, Gold),                                            // its device
        "pathfinder" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 13, 1, Leaf).Box(-2, 13, 2, 1, 13, 2, Leaf)              // cap with a brim
            .Box(1, 14, -2, 1, 16, -2, Team)                                             // feather
            .Box(-2, 5, -2, 1, 10, -2, TeamDark)                                         // short cloak
            .Box(3, 1, 1, 3, 17, 1, Wood).Box(3, 18, 1, 3, 19, 1, Steel),                // spear
        "wolfheart" => new Builder().Humanoid().Rank()
            .Box(-2, 12, -3, 1, 14, 1, Fur).Box(-2, 14, 1, 1, 14, 2, Fur)               // wolf's head worn as a hood, snout over the brow
            .Box(-2, 15, -2, -2, 16, -2, DarkFur).Box(1, 15, -2, 1, 16, -2, DarkFur)    // ears
            .Box(-1, 13, 2, -1, 13, 2, Glow).Box(0, 13, 2, 0, 13, 2, Glow)              // the pelt's pale eyes
            .Box(-3, 4, -2, 2, 11, -2, Fur).Box(-3, 4, -3, 2, 6, -3, PaleFur)           // pelt down the back
            .Box(-3, 9, -2, 2, 9, 1, DarkFur)                                           // ruff over the shoulders
            .Box(3, 1, 1, 3, 17, 1, Wood).Box(3, 18, 1, 3, 20, 1, Steel).Box(3, 15, 0, 3, 15, 2, PaleFur), // spear with a fur tassel
        "battle_priest" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -3, 1, 14, 1, Cloth)                                            // white hood
            .Box(-2, 6, 1, 1, 9, 1, Cloth).Box(-1, 6, 1, 0, 9, 1, Team).Box(-2, 8, 1, 1, 8, 1, Team) // tabard and cross
            .Box(3, 4, 1, 3, 10, 1, Wood).Box(3, 11, 0, 3, 13, 2, Steel),                // mace
        "siege_engineer" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 13, 1, Leather)                                          // leather cap
            .Box(-2, 5, -5, 1, 10, -2, Wood).Box(-2, 7, -5, 1, 7, -2, Dark)              // crate of fire pots
            .Box(-1, 11, -4, -1, 11, -4, Fire).Box(0, 11, -3, 0, 11, -3, Fire)
            .Box(3, 3, -1, 4, 5, 0, Dark).Box(3, 6, -1, 3, 6, -1, Fire),                 // a lit pot in hand
        "longbowman" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -3, 1, 14, 1, TeamDark)                                         // hood
            .Bow(1, 17)                                                                  // tall bow
            .Box(0, 6, -2, 1, 12, -2, Wood),                                             // quiver
        // A hero: a longbowman in a gilded hood with a gold circlet, a great bow, a full quiver and a short
        // pennant in its owner's colour on its back, so its archers see where to gather.
        "bowmaster" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -3, 1, 14, 1, TeamDark).Box(-2, 13, 2, 1, 13, 2, Gold)          // hood with a gold rim
            .Box(-2, 15, -2, 1, 15, 1, Gold).Box(-1, 16, 1, 0, 16, 1, Gold)              // circlet and its peak
            .Box(-2, 7, 1, 1, 9, 1, Leather).Box(-1, 8, 1, 0, 8, 1, Gold)                // jerkin with a gold clasp
            .Bow(1, 18, wood: Gold)                                                      // great gilded bow
            .Box(0, 6, -2, 1, 12, -2, Wood).Box(0, 13, -2, 1, 13, -2, Steel)             // full quiver
            .Box(-2, 4, -3, -2, 20, -3, Wood).Box(-2, 21, -3, -2, 21, -3, Gold)          // pennant pole
            .Box(-1, 16, -3, 2, 20, -3, Team).Box(0, 18, -3, 1, 18, -3, Gold),           // the pennant
        "ranger" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -3, 1, 14, 1, Leaf).Box(-2, 5, -2, 1, 12, -2, Leaf)             // green hood and cloak
            .Bow(4, 14)
            .Box(0, 6, -3, 1, 11, -3, Wood),                                             // quiver over the cloak
        "lancer" => new Builder().Mount(Horse)
            .Box(-3, 5, 2, 2, 9, 5, Steel).Box(-1, 11, 7, 0, 12, 9, Steel)               // barding and chanfron
            .Box(-3, 4, -6, 2, 9, 1, TeamDark)                                           // long caparison
            .Humanoid(lift: 6, legs: false).Rank(6).Cape(6, 4)
            .Box(-2, 16, -2, 1, 20, 1, Steel).Box(-2, 17, 1, 1, 17, 1, Dark)             // helm and visor
            .Box(3, 12, 1, 3, 28, 1, Wood).Box(3, 29, 1, 3, 31, 1, Steel).Box(3, 12, 0, 3, 13, 2, Steel), // heavy lance
        // A hero: a lancer on a barded horse with gilded trim, a crested gold helm, a long cape and a
        // gilded lance flying a pennon in its owner's colour, so its riders see whom to follow.
        "horselord" => new Builder().Mount(Horse)
            .Box(-3, 5, 2, 2, 9, 5, Steel).Box(-3, 9, 2, 2, 9, 5, Gold)                  // barding with a gold rim
            .Box(-1, 11, 7, 0, 12, 9, Steel).Box(-1, 13, 8, 0, 13, 8, Gold)              // chanfron and its spike
            .Box(-3, 4, -6, 2, 9, 1, Team).Box(-3, 4, -6, 2, 4, 1, Gold)                 // caparison with a gold hem
            .Humanoid(lift: 6, legs: false).Rank(6).Cape(6, 5)
            .Box(-2, 16, -2, 1, 20, 1, Gold).Box(-2, 17, 1, 1, 17, 1, Dark)              // gold helm and visor
            .Box(-1, 21, -2, 0, 23, 1, Team)                                             // crest
            .Box(3, 12, 1, 3, 29, 1, Gold).Box(3, 30, 1, 3, 32, 1, Steel).Box(3, 12, 0, 3, 13, 2, Steel) // gilded lance
            .Box(3, 25, -3, 3, 28, 0, Team),                                             // pennon
        "outrider" => new Builder().Mount(PaleHorse)
            .Box(-2, 8, -1, 1, 9, 0, TeamDark)                                           // light saddle cloth
            .Humanoid(lift: 6, legs: false).Rank(6)
            .Box(-2, 19, -2, 1, 19, 1, Leather)                                          // leather cap
            .Box(3, 12, 1, 3, 24, 1, Wood).Box(3, 25, 1, 3, 26, 1, Steel)
            .Box(3, 21, 2, 3, 23, 4, Team),                                              // pennant
        "tunneller" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 14, 1, Steel).Box(-1, 13, 2, 0, 13, 2, Lamp)             // helmet with a lamp
            .Box(3, 3, 0, 3, 11, 0, Wood).Box(2, 11, -1, 4, 11, 1, Steel)                // pick
            .Box(-1, 4, -2, -1, 12, -2, Wood).Box(-2, 1, -2, 0, 3, -2, Steel),           // shovel on the back
        "demolisher" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 14, 1, Steel)
            .Box(-2, 5, -5, 1, 10, -2, Dark).Box(-2, 6, -5, 1, 6, -2, Wood).Box(-2, 9, -5, 1, 9, -2, Wood) // powder keg
            .Box(-1, 11, -4, -1, 12, -4, Fire)                                           // fuse
            .Box(3, 4, 0, 3, 11, 0, Wood).Box(3, 1, -1, 3, 3, 1, Steel),                 // shovel
        // A hero: a demolisher with a gold-banded helm and a lamp at its brow, a great powder keg bound in gold
        // on its back flying a pennant in its owner's colour, and a gilded war pick, so its sappers see whom to follow.
        "breachmaster" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -2, 1, 14, 1, Steel).Box(-2, 13, -2, 1, 13, 1, Gold)            // helm with a gold band
            .Box(-1, 14, 2, 0, 14, 2, Lamp)                                              // lamp at the brow
            .Box(-2, 6, 1, 1, 9, 1, Leather).Box(-2, 9, -1, 1, 9, 1, Team)               // apron and sash
            .Box(-4, 9, -2, -3, 10, 1, Gold).Box(2, 9, -2, 3, 10, 1, Gold)               // gilded pauldrons
            .Box(-3, 4, -6, 2, 11, -2, Dark).Box(-3, 5, -6, 2, 5, -2, Gold).Box(-3, 10, -6, 2, 10, -2, Gold) // keg, gold hoops
            .Box(-1, 12, -5, -1, 13, -5, Fire)                                           // fuse
            .Box(1, 12, -5, 1, 20, -5, Wood).Box(1, 21, -5, 1, 21, -5, Gold)             // pennant pole
            .Box(2, 17, -5, 4, 20, -5, Team)                                             // the pennant
            .Box(3, 4, 1, 3, 13, 1, Wood).Box(3, 13, -1, 3, 13, 3, Gold).Box(3, 12, 3, 3, 12, 3, Gold), // gilded war pick
        "battle_mage" => new Builder().Robe().Rank()
            .Box(-3, 14, -3, 2, 14, 2, TeamDark).Box(-2, 15, -2, 1, 16, 1, TeamDark)     // wide hat
            .Box(-1, 17, -1, 0, 18, 0, Team).Box(0, 19, 0, 0, 20, 0, Team)
            .Box(-3, 9, -1, -3, 9, 0, Steel).Box(2, 9, -1, 2, 9, 0, Steel)               // pauldrons
            .Box(3, 0, 1, 3, 15, 1, Wood).Box(2, 16, 0, 4, 18, 2, Fire),                 // staff with a fire orb
        // A hero: a battle mage in a tall hat banded in gold, gilded mantle and a mantle-clasp in its owner's colour,
        // with a gold-shod staff crowned by a ring of gold round a shining crystal, so its casters see whom to follow.
        "archmage" => new Builder().Robe().Rank()
            .Box(-3, 14, -3, 2, 14, 2, TeamDark).Box(-2, 15, -2, 1, 17, 1, TeamDark)     // wide, tall hat
            .Box(-2, 15, -2, 1, 15, 1, Gold)                                             // gold hat band
            .Box(-1, 18, -1, 0, 19, 0, Team).Box(0, 20, 0, 0, 22, 0, Team).Box(0, 23, 0, 0, 23, 0, Gold)
            .Box(-3, 9, -2, 2, 10, -2, Team)                                             // mantle in its colour
            .Box(-4, 9, -1, -3, 10, 1, Gold).Box(2, 9, -1, 3, 10, 1, Gold)               // gilded pauldrons
            .Box(-1, 9, 1, 0, 9, 1, Glow)                                                // mantle clasp
            .Box(3, 0, 1, 3, 17, 1, Wood).Box(3, 0, 1, 3, 1, 1, Gold)                    // gold-shod staff
            .Box(2, 18, 0, 4, 18, 2, Gold).Box(2, 21, 0, 4, 21, 2, Gold)                 // gold ring
            .Box(3, 19, 1, 3, 20, 1, Glow).Box(2, 19, 1, 2, 20, 1, Fire).Box(4, 19, 1, 4, 20, 1, Fire), // crystal and flame
        "seer" => new Builder().Robe().Rank()
            .Box(-2, 13, -3, 1, 14, 1, TeamDark).Box(-2, 10, -3, 1, 12, -3, TeamDark)    // deep hood
            .Box(-1, 11, 1, 0, 11, 1, Glow)                                              // shining eyes
            .Box(3, 0, 1, 3, 17, 1, Wood).Box(2, 18, 0, 4, 20, 2, Glow),                 // tall staff with a crystal

        // Monsters, and what taming them gives.
        "wolf" => new Builder().Wolf(Fur, PaleFur),
        // A red deer: a long, slim russet body on tall thin legs, a darker maned neck reaching forward, a small head
        // with ears out to the sides, the pale rump patch and short tail, and a stag's wide branching antlers.
        "deer" => new Builder()
            .Box(-2, 7, -6, 1, 10, 4, DeerCoat)                                          // body
            .Box(-2, 7, -5, 1, 7, 3, DeerBelly)                                          // belly
            .Box(-1, 8, -7, 0, 10, -7, DeerBelly).Box(-1, 10, -8, 0, 10, -8, DeerCoat)   // rump patch and tail
            .Box(-2, 1, -5, -2, 6, -5, DeerCoat).Box(1, 1, -5, 1, 6, -5, DeerCoat)       // hind legs
            .Box(-2, 1, 3, -2, 6, 3, DeerCoat).Box(1, 1, 3, 1, 6, 3, DeerCoat)           // forelegs
            .Box(-2, 0, -5, -2, 0, -5, Dark).Box(1, 0, -5, 1, 0, -5, Dark)               // hooves
            .Box(-2, 0, 3, -2, 0, 3, Dark).Box(1, 0, 3, 1, 0, 3, Dark)
            .Box(-1, 10, 4, 0, 12, 5, DeerMane).Box(-1, 12, 5, 0, 13, 6, DeerMane)        // neck, reaching forward
            .Box(-1, 13, 6, 0, 14, 8, DeerCoat).Box(-1, 13, 9, 0, 13, 9, Dark)           // head, nose
            .Box(-2, 14, 7, -2, 14, 7, Dark).Box(1, 14, 7, 1, 14, 7, Dark)               // eyes
            .Box(-3, 15, 6, -2, 15, 6, DeerCoat).Box(1, 15, 6, 2, 15, 6, DeerCoat)       // ears, out to the sides
            .Box(-1, 15, 6, -1, 16, 6, Antler).Box(0, 15, 6, 0, 16, 6, Antler)           // antlers: beams
            .Box(-3, 17, 6, -2, 17, 6, Antler).Box(1, 17, 6, 2, 17, 6, Antler)
            .Box(-4, 18, 5, -4, 21, 5, Antler).Box(3, 18, 5, 3, 21, 5, Antler)
            .Box(-4, 19, 6, -4, 19, 7, Antler).Box(3, 19, 6, 3, 19, 7, Antler)           // brow tines
            .Box(-5, 22, 4, -3, 22, 5, Antler).Box(2, 22, 4, 4, 22, 5, Antler),          // crowns
        // A wild boar: the orcs' war boar, with a collar in its owner's colour once it is someone's.
        "boar" => new Builder().WarBoar().Box(-2, 6, 4, 1, 7, 4, Team),
        // A stone giant: a hunched hulk of rock half again as tall as a house's door, moss on its shoulders,
        // glowing eyes and fists like boulders. The golem's sculpt (Detail/Sculpted) shows instead unless
        // detailed units are off.
        "stone_giant" => new Builder()
            .Box(-7, 0, -3, -3, 14, 3, Rock).Box(2, 0, -3, 6, 14, 3, Rock)                      // legs
            .Box(-8, 0, -3, -2, 2, 4, DarkRock).Box(1, 0, -3, 7, 2, 4, DarkRock)                // feet
            .Box(-8, 14, -5, 7, 20, 5, Rock)                                                    // hips
            .Box(-10, 21, -6, 9, 33, 7, Rock)                                                   // a barrel of a chest
            .Box(-11, 30, -8, 10, 35, 3, DarkRock)                                              // hunched back
            .Box(-7, 20, -6, 6, 21, 6, TeamDark)                                                // a sash, once it is someone's
            .Box(-12, 34, -5, -6, 37, 3, Leaf).Box(5, 34, -5, 11, 37, 3, Leaf)                  // moss on the shoulders
            .Box(-15, 18, -3, -11, 34, 3, Rock).Box(10, 18, -3, 14, 34, 3, Rock)                // arms
            .Box(-16, 10, -4, -10, 17, 4, DarkRock).Box(9, 10, -4, 15, 17, 4, DarkRock)         // fists
            .Box(-4, 33, 2, 3, 40, 9, Rock)                                                     // head, thrust forward
            .Box(-4, 38, 9, 3, 39, 9, DarkRock)                                                 // brow
            .Box(-3, 36, 10, -2, 36, 10, Fire).Box(1, 36, 10, 2, 36, 10, Fire),                 // eyes
        // A bog horror: a hunched heap of mud and violet slime taller than a man, reeds growing from its back,
        // long dragging arms with hooked claws, and a cold green lure of light hanging before its face.
        "bog_horror" => new Builder()
            .Box(-4, 0, -2, -2, 6, 1, BogMud).Box(1, 0, -2, 3, 6, 1, BogMud)                    // stumpy legs
            .Box(-5, 6, -4, 4, 15, 3, BogMud)                                                   // a heap of a body
            .Box(-4, 8, 3, 3, 13, 3, BogSlime).Box(-5, 14, -5, 4, 17, 1, BogSlime)              // slime on the front, a hunched back
            .Box(-6, 2, -1, -6, 14, 1, BogMud).Box(5, 2, -1, 5, 14, 1, BogMud)                  // long arms
            .Box(-7, 1, 0, -6, 2, 3, Dark).Box(5, 1, 0, 6, 2, 3, Dark)                          // hooked claws
            .Box(-3, 14, 1, 2, 18, 5, BogMud).Box(-3, 14, 5, 2, 14, 6, BogSlime)                // head, thrust forward, and a dripping jaw
            .Box(-2, 17, 5, -2, 17, 5, BogLight).Box(1, 17, 5, 1, 17, 5, BogLight)              // eyes
            .Box(-1, 19, 4, 0, 19, 7, Reed).Box(0, 15, 8, 0, 18, 8, Reed).Box(0, 14, 8, 0, 14, 8, BogLight) // the lure
            .Box(-4, 18, -4, -4, 23, -4, Reed).Box(-1, 18, -5, -1, 24, -5, Reed).Box(3, 18, -3, 3, 22, -3, Reed) // reeds
            .Box(-2, 7, -4, 1, 8, -4, TeamDark),                                                // a band, once it is someone's
        // A giant crab: a wide, low shell as big as a cart, red above and pale below, two great claws held up
        // in front and eyes on stalks.
        "giant_crab" => new Builder()
            .Box(-8, 4, -6, 7, 8, 5, CrabShell).Box(-6, 9, -5, 5, 10, 4, CrabShell)             // the shell
            .Box(-7, 3, -5, 6, 3, 4, CrabBelly)                                                 // its pale underside
            .Box(-5, 10, -3, -4, 10, 2, CrabDark).Box(3, 10, -3, 4, 10, 2, CrabDark)            // ridges
            .Box(-11, 0, -4, -9, 4, -3, CrabDark).Box(-11, 0, 0, -9, 4, 1, CrabDark)            // legs
            .Box(8, 0, -4, 10, 4, -3, CrabDark).Box(8, 0, 0, 10, 4, 1, CrabDark)
            .Box(-10, 0, 3, -9, 3, 3, CrabDark).Box(8, 0, 3, 9, 3, 3, CrabDark)
            .Box(-8, 5, 6, -6, 7, 9, CrabShell).Box(-9, 5, 10, -5, 9, 13, CrabShell)            // claws
            .Box(-9, 10, 12, -8, 11, 14, CrabDark)
            .Box(5, 5, 6, 7, 7, 9, CrabShell).Box(4, 5, 10, 8, 9, 13, CrabShell)
            .Box(7, 10, 12, 8, 11, 14, CrabDark)
            .Box(-3, 9, 5, -3, 12, 5, CrabDark).Box(2, 9, 5, 2, 12, 5, CrabDark)               // eye stalks
            .Box(-3, 13, 5, -3, 13, 5, Dark).Box(2, 13, 5, 2, 13, 5, Dark)
            .Box(-6, 8, -6, 5, 8, -6, TeamDark),                                                // a band, once it is someone's
        // A giant spider: a hairy brown body as big as a pony, a bulging abdomen with a pale cross on it, eight long
        // arched legs, pale fangs and a cluster of red eyes.
        "giant_spider" => new Builder()
            .Box(-5, 4, -12, 4, 11, -3, SpiderHair)                                             // abdomen
            .Box(-1, 12, -10, 0, 12, -5, SpiderMark).Box(-3, 12, -8, 2, 12, -7, SpiderMark)     // the pale cross on its back
            .Box(-1, 5, -3, 0, 6, -2, SpiderDark)                                               // waist
            .Box(-4, 4, -2, 3, 8, 4, SpiderHair)                                                // forebody
            .Box(-3, 5, 5, 2, 7, 5, SpiderDark)                                                 // face
            .Box(-2, 7, 6, -2, 7, 6, SpiderEye).Box(1, 7, 6, 1, 7, 6, SpiderEye)                // eyes
            .Box(-1, 8, 5, -1, 8, 5, SpiderEye).Box(0, 8, 5, 0, 8, 5, SpiderEye)
            .Box(-2, 2, 6, -1, 4, 7, SpiderMark).Box(0, 2, 6, 1, 4, 7, SpiderMark)              // fangs
            // eight legs, arched up and out from the forebody
            .Box(-10, 8, 3, -5, 9, 3, SpiderDark).Box(-12, 9, 3, -10, 10, 7, SpiderDark).Box(-13, 0, 7, -12, 9, 7, SpiderDark)
            .Box(4, 8, 3, 9, 9, 3, SpiderDark).Box(9, 9, 3, 11, 10, 7, SpiderDark).Box(11, 0, 7, 12, 9, 7, SpiderDark)
            .Box(-10, 8, 1, -5, 9, 1, SpiderDark).Box(-12, 9, 1, -10, 10, 3, SpiderDark).Box(-13, 0, 3, -12, 9, 3, SpiderDark)
            .Box(4, 8, 1, 9, 9, 1, SpiderDark).Box(9, 9, 1, 11, 10, 3, SpiderDark).Box(11, 0, 3, 12, 9, 3, SpiderDark)
            .Box(-10, 8, -1, -5, 9, -1, SpiderDark).Box(-12, 9, -1, -10, 10, -1, SpiderDark).Box(-13, 0, -1, -12, 9, -1, SpiderDark)
            .Box(4, 8, -1, 9, 9, -1, SpiderDark).Box(9, 9, -1, 11, 10, -1, SpiderDark).Box(11, 0, -1, 12, 9, -1, SpiderDark)
            .Box(-10, 8, -2, -5, 9, -2, SpiderDark).Box(-12, 9, -5, -10, 10, -2, SpiderDark).Box(-13, 0, -5, -12, 9, -5, SpiderDark)
            .Box(4, 8, -2, 9, 9, -2, SpiderDark).Box(9, 9, -5, 11, 10, -2, SpiderDark).Box(11, 0, -5, 12, 9, -5, SpiderDark)
            .Box(-4, 8, 0, 3, 8, 1, TeamDark),                                                  // a band, once it is someone's
        // A giant hornet: hovering off the ground, a black and amber banded abdomen ending in a sting, a narrow waist,
        // an amber thorax, a black head with big dark eyes and mandibles, legs dangling, and four pale wings spread wide.
        "giant_hornet" => new Builder()
            .Box(-1, 6, -6, 0, 8, -5, HornetAmber).Box(-1, 6, -4, 0, 8, -4, HornetBlack)        // abdomen, banded
            .Box(-1, 6, -3, 0, 8, -3, HornetAmber).Box(-1, 6, -7, 0, 7, -7, HornetBlack)
            .Box(0, 5, -8, 0, 5, -8, HornetBlack)                                               // the sting
            .Box(-1, 7, -2, 0, 9, 0, HornetAmber)                                               // thorax
            .Box(-1, 7, 1, 0, 8, 2, HornetBlack)                                                // head
            .Box(-2, 8, 2, -2, 8, 2, SpiderDark).Box(1, 8, 2, 1, 8, 2, SpiderDark)              // eyes
            .Box(-1, 6, 3, -1, 6, 3, HornetAmber).Box(0, 6, 3, 0, 6, 3, HornetAmber)            // mandibles
            .Box(-1, 9, 2, -1, 10, 3, HornetBlack).Box(0, 9, 2, 0, 10, 3, HornetBlack)          // feelers
            .Box(-2, 4, -1, -2, 6, -1, HornetBlack).Box(1, 4, -1, 1, 6, -1, HornetBlack)        // legs, dangling
            .Box(-2, 5, 0, -2, 6, 0, HornetBlack).Box(1, 5, 0, 1, 6, 0, HornetBlack)
            .Box(-6, 10, -2, -2, 10, 0, HornetWing).Box(1, 10, -2, 5, 10, 0, HornetWing)        // wings
            .Box(-5, 10, -4, -2, 10, -3, HornetWing).Box(1, 10, -4, 4, 10, -3, HornetWing)
            .Box(-1, 9, -1, 0, 9, -1, TeamDark),                                                // a mark, once it is someone's
        // The oozes (drawn in play as wobbling jelly by OozeRenderer.cs; these are their icons and their look where jelly is
        // not drawn): a great ooze, a low dome of green with a dark heart and bubbles in it; an ooze, smaller; an oozeling, a
        // yellow-green drop.
        // A mimic (drawn in play by MimicRenderer.cs; this is its icon and its look where that is not drawn): an iron-bound
        // chest on stubby legs, its lid up on a red maw ringed with fangs, yellow eyes inside the lid and a tongue lolling out.
        "mimic" => new Builder()
            .Box(-4, 0, -2, -3, 1, -1, MimicWood).Box(2, 0, -2, 3, 1, -1, MimicWood).Box(-4, 0, 2, -3, 1, 3, MimicWood).Box(2, 0, 2, 3, 1, 3, MimicWood) // legs
            .Box(-5, 2, -3, 4, 5, 3, MimicWood)                                                    // the body
            .Box(-5, 2, -3, -5, 5, 3, MimicIron).Box(4, 2, -3, 4, 5, 3, MimicIron)                 // iron bands
            .Box(-4, 5, -2, 3, 5, 2, MimicMaw)                                                     // the maw
            .Box(-4, 6, 3, -4, 6, 3, MimicTooth).Box(-2, 6, 3, -2, 6, 3, MimicTooth).Box(0, 6, 3, 0, 6, 3, MimicTooth).Box(2, 6, 3, 2, 6, 3, MimicTooth)
            .Box(-1, 5, 3, 0, 5, 5, MimicTongue).Box(-1, 3, 5, 0, 4, 5, MimicTongue)               // the tongue
            .Box(-5, 6, -4, 4, 10, -3, MimicLid)                                                   // the lid, thrown back
            .Box(-5, 6, -4, -5, 10, -3, MimicIron).Box(4, 6, -4, 4, 10, -3, MimicIron)
            .Box(-3, 8, -2, -2, 8, -2, MimicEye).Box(1, 8, -2, 2, 8, -2, MimicEye)                 // eyes inside the lid
            .Box(-1, 10, -3, 0, 11, -3, MimicGold)                                                 // the lock plate
            .Box(-4, 7, -2, 3, 7, -2, MimicTooth),                                                 // fangs under the lid
        "great_ooze" => new Builder()
            .Box(-7, 0, -7, 6, 4, 6, OozeGreen).Box(-6, 5, -6, 5, 8, 5, OozeGreen).Box(-4, 9, -4, 3, 10, 3, OozeLight)
            .Box(-8, 0, -5, 7, 2, 4, OozeDeep).Box(-5, 0, -8, 4, 2, 7, OozeDeep)
            .Box(-2, 3, -2, 1, 5, 1, OozeDeep).Box(3, 6, 1, 3, 6, 1, OozeLight).Box(-3, 7, -2, -3, 7, -2, OozeLight)
            .Box(-1, 10, -1, 0, 10, 0, TeamDark),
        "ooze" => new Builder()
            .Box(-5, 0, -5, 4, 3, 4, OozeGreen).Box(-4, 4, -4, 3, 6, 3, OozeGreen).Box(-2, 7, -2, 1, 7, 1, OozeLight)
            .Box(-6, 0, -3, 5, 1, 2, OozeDeep).Box(-1, 2, -1, 0, 3, 0, OozeDeep).Box(2, 5, 1, 2, 5, 1, OozeLight)
            .Box(-1, 7, -1, 0, 7, 0, TeamDark),
        "oozeling" => new Builder()
            .Box(-3, 0, -3, 2, 2, 2, OozeYellow).Box(-2, 3, -2, 1, 4, 1, OozeYellow).Box(-1, 5, -1, 0, 5, 0, OozeLight)
            .Box(-4, 0, -2, 3, 0, 1, OozeGreen),
        // A rockmaw: a burrowing grub as long as a cart, low and heavy, its back armoured in overlapping plates of grey
        // shell that narrow to the tail, soft pale flesh showing between them and underneath, stubby digging legs, and at the
        // front no face but a round mouth ringed with grinding teeth round a red gullet, earth caked on its plates.
        "rockmaw" => new Builder()
            .Box(-4, 0, -14, 3, 4, -10, MawFlesh).Box(-3, 1, -17, 2, 3, -15, MawFlesh)              // tail, tapering
            .Box(-5, 3, -14, 4, 5, -10, MawShell).Box(-4, 3, -17, 3, 4, -15, MawShellDark)
            .Box(-6, 0, -9, 5, 6, 9, MawFlesh)                                                       // the long body
            .Box(-7, 4, -9, 6, 7, -5, MawShell).Box(-7, 4, -4, 6, 8, 0, MawShell)                  // plates, front ones higher
            .Box(-7, 5, 1, 6, 9, 5, MawShell).Box(-6, 5, 6, 5, 9, 9, MawShellDark)
            .Box(-7, 7, -5, 6, 7, -5, MawShellDark).Box(-7, 8, 0, 6, 8, 0, MawShellDark).Box(-7, 9, 5, 6, 9, 5, MawShellDark) // plate edges
            .Box(-6, 8, -3, -5, 8, -2, MawDirt).Box(3, 9, 2, 5, 9, 3, MawDirt).Box(-2, 7, -8, 0, 7, -7, MawDirt) // earth caked on
            .Box(-6, 1, 10, 5, 8, 12, MawShell)                                                      // the head ring
            .Clear(-3, 2, 12, 2, 7, 12).Box(-3, 2, 11, 2, 7, 11, MawGullet)                         // the mouth
            .Box(-4, 2, 12, -4, 7, 12, MawTooth).Box(3, 2, 12, 3, 7, 12, MawTooth)                  // teeth all round it
            .Box(-3, 8, 12, 2, 8, 12, MawTooth).Box(-3, 1, 12, 2, 1, 12, MawTooth)
            .Box(-2, 3, 13, -2, 3, 13, MawTooth).Box(1, 6, 13, 1, 6, 13, MawTooth).Box(-1, 7, 13, 0, 7, 13, MawTooth)
            .Box(-8, 0, 6, -7, 2, 8, MawShellDark).Box(6, 0, 6, 7, 2, 8, MawShellDark)            // digging legs
            .Box(-8, 0, 0, -7, 2, 2, MawShellDark).Box(6, 0, 0, 7, 2, 2, MawShellDark)
            .Box(-8, 0, -6, -7, 2, -4, MawShellDark).Box(6, 0, -6, 7, 2, -4, MawShellDark)
            .Box(-1, 9, -1, 0, 9, 1, TeamDark),                                                     // a mark, once it is someone's
        // A harpy: a lean bird-woman, pale, wild dark hair, a band of grey feathers over the breast, feathered thighs over
        // yellow bird shanks and talons, and her arms her wings: grey feathers hanging behind each arm to below the knee.
        "harpy" => new Builder()
            .Box(-2, 0, 0, -2, 0, 2, Dark).Box(1, 0, 0, 1, 0, 2, Dark)                         // talons
            .Box(-2, 1, 0, -2, 4, 0, HarpyLeg).Box(1, 1, 0, 1, 4, 0, HarpyLeg)                 // bird shanks
            .Box(-3, 5, -1, 2, 7, 1, HarpyFeather)                                             // feathered thighs and hips
            .Box(-1, 5, -3, 0, 6, -2, HarpyFeatherDark)                                        // tail feathers
            .Box(-2, 8, -1, 1, 9, 0, Skin).Box(-2, 10, -1, 1, 11, 0, HarpyFeather)             // waist, breast band
            .Box(-2, 12, -1, 1, 12, 0, Skin).Box(-1, 13, -1, 0, 13, 0, Skin)                   // shoulders, neck
            .Box(-2, 14, -1, 1, 16, 1, Skin)                                                    // head
            .Box(-2, 15, 2, -2, 15, 2, Dark).Box(1, 15, 2, 1, 15, 2, Dark)                     // eyes
            .Box(-2, 16, -2, 1, 17, 0, HarpyHair).Box(-1, 13, -3, 0, 15, -2, HarpyHair)        // wild hair streaming back
            .Box(-3, 7, -1, -3, 12, 0, Skin).Box(2, 7, -1, 2, 12, 0, Skin)                     // arms
            .Box(-4, 3, -3, -4, 12, -1, HarpyFeather).Box(3, 3, -3, 3, 12, -1, HarpyFeather)   // the wings behind them
            .Box(-4, 2, -3, -4, 4, -2, HarpyFeatherDark).Box(3, 2, -3, 3, 4, -2, HarpyFeatherDark)
            .Box(-1, 9, -2, 0, 9, -2, TeamDark),                                                // a mark, once it is someone's
        // A gargoyle awake: a squat horned figure of dark living stone, ember eyes, stone wings behind its arms, a barbed tail.
        "gargoyle" => Gargoyle(GargoyleHide, GargoyleDark, GargoyleEye),
        // A gargoyle by day: the same figure crouched as a weathered statue, pale with lichen, its eyes dead.
        "gargoyle_stone" => Gargoyle(StoneFace, StoneShade, StoneLichen, crouched: true),
        // A gnoll: a lean, hunched raider taller than a person, with a hyena's head (a long dark muzzle, round ears pricked
        // up, amber eyes), a spotted tan hide, a bristling black mane down its neck and back, a hide kilt, a barbed flail of
        // iron on a bone haft in its right hand and an empty loot sack slung at its hip.
        // A skinchanger in its own shape: tall and gaunt, grey skin hanging loose in folds, arms down past its knees ending
        // in long fingers, a smooth face with no features but two pale eyes, and over its shoulder the worn skin of the
        // last worker it was, face and apron and all, hung like a coat.
        "skinchanger" => new Builder()
            .Box(-3, 0, -1, -2, 7, 0, SkinGrey).Box(1, 0, -1, 2, 7, 0, SkinGrey)               // long thin legs
            .Box(-3, 0, 0, -2, 0, 2, SkinFold).Box(1, 0, 0, 2, 0, 2, SkinFold)                 // long feet
            .Box(-3, 8, -2, 2, 14, 1, SkinGrey)                                                // the narrow body
            .Box(-3, 9, 1, 2, 9, 1, SkinFold).Box(-3, 11, 1, 2, 11, 1, SkinFold)               // loose folds of skin
            .Box(-3, 13, 1, 2, 13, 1, SkinFold).Box(-3, 8, -2, 2, 8, 1, SkinFold)
            .Box(-5, 4, -1, -4, 14, 0, SkinGrey).Box(3, 4, -1, 4, 14, 0, SkinGrey)             // arms down past the knees
            .Box(-5, 1, 0, -5, 3, 1, SkinFold).Box(-4, 1, 0, -4, 2, 1, SkinFold)               // long fingers
            .Box(4, 1, 0, 4, 3, 1, SkinFold).Box(3, 1, 0, 3, 2, 1, SkinFold)
            .Box(-2, 15, -1, 1, 19, 2, SkinGrey).Box(-1, 20, 0, 0, 20, 1, SkinGrey)            // the long smooth head
            .Box(-2, 17, 3, -2, 17, 3, SkinEye).Box(1, 17, 3, 1, 17, 3, SkinEye)               // two pale eyes, nothing else
            .Box(-2, 15, 3, 1, 15, 3, SkinFold)                                                // a slit where a mouth would be
            .Box(2, 9, -3, 3, 14, -2, SkinWorn).Box(3, 13, -3, 4, 15, -1, SkinWorn)            // a worker's skin over its shoulder
            .Box(2, 8, -3, 3, 11, -3, SkinApron).Box(3, 15, -2, 3, 15, -2, Dark)               // its apron, its empty eye
            .Box(-3, 12, -2, 2, 12, 1, TeamDark),                                              // a band, once it is someone's
        "gnoll" => new Builder()
            .Box(-3, 0, -1, -2, 5, 0, GnollFur).Box(1, 0, -1, 2, 5, 0, GnollFur)              // legs, digitigrade
            .Box(-3, 0, 0, -2, 1, 1, GnollSpot).Box(1, 0, 0, 2, 1, 1, GnollSpot)              // paws
            .Box(-3, 5, -2, 2, 6, 1, Hide).Box(-3, 7, -2, 2, 7, 1, Leather)                   // hide kilt and belt
            .Box(-3, 8, -2, 2, 12, 1, GnollFur).Box(-2, 9, 2, 1, 11, 2, GnollFur)             // lean body, hunched forward
            .Box(-3, 10, -2, -3, 10, -2, GnollSpot).Box(2, 9, 0, 2, 9, 0, GnollSpot)          // spots
            .Box(-1, 11, 1, -1, 11, 1, GnollSpot).Box(1, 8, -2, 1, 8, -2, GnollSpot)
            .Box(-1, 10, -3, 0, 15, -2, GnollMane)                                            // the mane down its back
            .Box(-4, 6, -1, -4, 11, 0, GnollFur).Box(3, 6, -1, 3, 11, 0, GnollFur)            // long arms
            .Box(-4, 5, -1, -4, 5, 0, GnollSpot).Box(3, 5, -1, 3, 5, 0, GnollSpot)            // claws
            .Box(-2, 12, 0, 1, 15, 3, GnollFur)                                               // head, low and forward
            .Box(-1, 12, 4, 0, 13, 6, GnollSpot).Box(-1, 13, 6, 0, 13, 6, Dark)               // the long dark muzzle, its nose
            .Box(-1, 12, 5, 0, 12, 5, Bone)                                                   // teeth
            .Box(-2, 14, 3, -2, 14, 3, GnollEye).Box(1, 14, 3, 1, 14, 3, GnollEye)            // eyes
            .Box(-3, 15, 0, -2, 17, 1, GnollSpot).Box(1, 15, 0, 2, 17, 1, GnollSpot)          // round ears, pricked up
            .Box(-1, 16, -1, 0, 16, 1, GnollMane)                                             // crest
            .Box(3, 3, 1, 3, 9, 1, Bone).Box(3, 1, 2, 4, 2, 3, Iron).Box(4, 3, 2, 4, 3, 2, Dark) // the flail: haft, chain, barbed head
            .Box(-5, 4, -2, -4, 7, 0, Leather)                                                // a loot sack at its hip
            .Box(-3, 8, -2, 2, 8, 1, TeamDark),                                               // a band, once it is someone's
        // A pirate: a cutthroat in a red headscarf knotted at the back, an eyepatch and a gold earring, a shirt striped red
        // on white, and a curved cutlass with a gold guard held up in its right hand.
        "pirate" => new Builder().Humanoid()
            .Box(-2, 6, -1, 1, 6, 0, PirateRed).Box(-2, 8, -1, 1, 8, 0, PirateRed)        // the stripes
            .Box(-3, 7, -1, -3, 7, 0, PirateRed).Box(2, 7, -1, 2, 7, 0, PirateRed)
            .Box(-2, 13, -2, 1, 14, 1, PirateRed).Box(-1, 11, -3, 0, 13, -3, PirateRed)   // the headscarf and its knot
            .Box(-2, 11, 1, -1, 12, 1, Dark).Box(-2, 13, 1, 1, 13, 1, Dark)               // the eyepatch and its strap
            .Box(-3, 11, 0, -3, 11, 0, Gold)                                              // a gold earring
            .Box(2, 6, 0, 2, 6, 1, Gold).Box(2, 7, 1, 2, 13, 1, Steel).Box(2, 13, 2, 2, 14, 2, Steel) // the cutlass
            .Box(-2, 5, -1, 1, 5, 0, Leather),                                            // a broad belt
        // A werewolf: a hulking wolf that walks like a man, a head taller than a gnoll, hunched with its shoulders
        // humped; grey fur, darker down the back and paler on the chest and muzzle, a shaggy ruff, a long wolf's head
        // thrust forward with silver eyes and bared fangs, long arms ending in black claws, and torn breeches, all that is
        // left of the man.
        "werewolf" => new Builder()
            .Box(-4, 0, -1, -2, 6, 1, WereFur).Box(1, 0, -1, 3, 6, 1, WereFur)                 // legs, digitigrade
            .Box(-4, 0, 1, -2, 1, 3, WereFurDark).Box(1, 0, 1, 3, 1, 3, WereFurDark)           // big paws
            .Box(-4, 0, 3, -4, 0, 3, Dark).Box(-2, 0, 3, -2, 0, 3, Dark)                       // toe claws
            .Box(1, 0, 3, 1, 0, 3, Dark).Box(3, 0, 3, 3, 0, 3, Dark)
            .Box(-4, 6, -2, 3, 8, 1, Leather).Box(-4, 5, -2, -3, 5, 1, Leather)                // torn breeches
            .Box(-4, 9, -3, 3, 15, 2, WereFur)                                                 // the barrel chest
            .Box(-3, 10, 3, 2, 14, 3, WereFurPale)                                             // pale chest
            .Box(-5, 14, -4, 4, 17, 2, WereFurDark)                                            // humped shoulders
            .Box(-2, 12, -4, 1, 16, -4, WereFurDark)                                           // dark down the back
            .Box(-4, 17, -2, 3, 18, 2, WereFurPale).Box(-3, 18, -3, 2, 18, -1, WereFurDark)     // shaggy ruff
            .Box(-7, 8, -1, -6, 16, 1, WereFur).Box(5, 8, -1, 6, 16, 1, WereFur)               // long arms
            .Box(-7, 6, 0, -6, 7, 2, WereFurDark).Box(5, 6, 0, 6, 7, 2, WereFurDark)           // hands
            .Box(-7, 5, 2, -7, 6, 3, Dark).Box(-6, 5, 2, -6, 5, 3, Dark)                       // black claws
            .Box(5, 5, 2, 5, 5, 3, Dark).Box(6, 5, 2, 6, 6, 3, Dark)
            .Box(-2, 16, 1, 1, 20, 4, WereFur)                                                 // head, thrust forward
            .Box(-1, 16, 5, 0, 18, 8, WereFurPale).Box(-1, 18, 8, 0, 18, 8, Dark)              // the long muzzle, its nose
            .Box(-1, 16, 8, -1, 16, 8, Bone).Box(0, 16, 8, 0, 16, 8, Bone)                     // bared fangs
            .Box(-1, 15, 6, 0, 15, 7, WereFurDark)                                             // lower jaw, open
            .Box(-2, 19, 4, -2, 19, 4, WereEye).Box(1, 19, 4, 1, 19, 4, WereEye)                // silver eyes
            .Box(-2, 21, 1, -2, 23, 2, WereFurDark).Box(1, 21, 1, 1, 23, 2, WereFurDark)        // tall pointed ears
            .Box(-1, 20, -1, 0, 21, 0, WereFurDark)                                            // mane over the crown
            .Box(-4, 8, -2, 3, 8, 1, TeamDark),                                                // a band, once it is someone's
        // A barrow wight: a dead knight risen from its mound, rusted mail over bare bone, a rag of green grave cloth for a
        // cloak, a notched sword, a dented helm and cold blue eyes burning in its dark.
        "barrow_wight" => new Builder()
            .Box(-2, 0, -1, -1, 5, 0, Iron).Box(1, 0, -1, 2, 5, 0, Iron)                       // legs in rusted greaves
            .Box(-2, 1, 0, -1, 2, 0, WightRust).Box(1, 3, 0, 2, 3, 0, WightRust)
            .Box(-3, 6, -1, 2, 11, 1, Iron).Box(-2, 7, 1, 1, 9, 1, WightRust)                  // the mail, rust breaking through
            .Box(-2, 10, 1, 1, 10, 1, Bone)                                                    // bare ribs at the neck
            .Box(-3, 2, -2, 2, 11, -2, WightCloth).Box(-2, 1, -2, 1, 1, -2, WightCloth)        // the grave cloth cloak
            .Box(-4, 6, -1, -4, 10, 0, Iron).Box(3, 6, -1, 3, 10, 0, Iron)                     // arms
            .Box(-4, 5, 0, -4, 5, 0, Bone).Box(3, 5, 0, 3, 5, 0, Bone)                         // bony hands
            .Box(3, 5, 1, 3, 11, 1, Steel).Box(3, 8, 1, 3, 8, 1, WightRust)                    // the notched sword
            .Box(-2, 12, -1, 1, 14, 1, Iron).Box(-2, 15, -1, 1, 15, 0, WightRust)              // the dented helm
            .Box(-1, 13, 2, 0, 13, 2, Dark).Box(-1, 13, 2, -1, 13, 2, WightEye).Box(0, 13, 2, 0, 13, 2, WightEye)
            .Box(-3, 11, -1, 2, 11, 0, TeamDark),                                              // a band, once it is someone's
        // A necromancer: a gaunt sorcerer in a tattered black robe trailing to the ground, a deep hood over a grey, sunken
        // face with green witch-light for eyes, a bone necklace, and a tall blackened staff crowned with a skull whose eyes
        // burn green.
        // The warlord: a big raider chief in black iron plate, a skull on his breastplate, spiked pauldrons, a red cloak, a
        // horned helm crowned with iron spikes and a slit his eyes burn orange through, a great cleaver in his right fist, and a
        // tall war banner on his back, red with a white skull, so he is known across the field.
        "warlord" => new Builder()
            .Box(-3, 0, -1, -1, 6, 1, WarIron).Box(1, 0, -1, 3, 6, 1, WarIron)                 // armoured legs
            .Box(-3, 0, -1, -1, 1, 2, Dark).Box(1, 0, -1, 3, 1, 2, Dark)                       // boots
            .Box(-4, 5, -2, 4, 8, 2, WarRed).Box(-4, 5, 3, -3, 6, 3, WarRedDark).Box(2, 5, 3, 3, 6, 3, WarRedDark) // the war-kilt
            .Box(-5, 3, -3, 5, 15, -3, WarRed).Box(-5, 2, -3, -4, 2, -3, WarRedDark).Box(3, 2, -3, 4, 2, -3, WarRedDark) // the cloak
            .Box(-4, 8, -2, 4, 15, 2, WarIron).Box(-4, 8, -2, 4, 8, 2, Leather).Box(0, 8, 3, 0, 8, 3, Gold) // plate, belt, buckle
            .Box(-3, 10, 3, 3, 14, 3, WarSteel).Box(-1, 11, 4, 1, 13, 4, Bone)                 // breastplate, its skull
            .Box(-1, 12, 4, -1, 12, 4, Dark).Box(1, 12, 4, 1, 12, 4, Dark)
            .Box(-6, 14, -2, -5, 16, 2, WarIron).Box(5, 14, -2, 6, 16, 2, WarIron)             // spiked pauldrons
            .Box(-6, 17, 0, -6, 18, 0, Bone).Box(6, 17, 0, 6, 18, 0, Bone)
            .Box(-6, 8, -1, -5, 13, 1, WarIron).Box(5, 8, -1, 6, 13, 1, WarIron)               // arms
            .Box(-6, 7, 0, -5, 7, 1, WarSkin).Box(5, 7, 0, 6, 7, 1, WarSkin)                   // fists
            .Box(-2, 16, -2, 2, 19, 2, WarIron).Box(-2, 17, 3, 2, 17, 3, Dark)                 // the helm and its slit
            .Box(-1, 17, 3, -1, 17, 3, WarEye).Box(1, 17, 3, 1, 17, 3, WarEye)                 // eyes burning through it
            .Box(-4, 19, 0, -3, 20, 0, Bone).Box(-5, 21, 0, -5, 23, 0, Bone)                   // horns
            .Box(3, 19, 0, 4, 20, 0, Bone).Box(5, 21, 0, 5, 23, 0, Bone)
            .Box(-2, 20, -2, 2, 20, 2, WarIron).Box(-2, 21, 0, -2, 21, 0, WarIron)             // the crown of spikes
            .Box(0, 21, 1, 0, 22, 1, WarIron).Box(2, 21, 0, 2, 21, 0, WarIron)
            .Box(6, 4, 1, 6, 9, 1, Wood).Box(6, 9, 2, 6, 16, 4, WarSteel).Box(6, 9, 5, 6, 15, 5, Steel) // the great cleaver
            .Box(0, 10, -4, 0, 34, -4, Wood).Box(-5, 33, -4, 5, 33, -4, Wood)                  // the banner pole on his back
            .Box(-5, 24, -4, 5, 32, -4, WarRed).Box(-5, 23, -4, -4, 23, -4, WarRed).Box(4, 22, -4, 5, 23, -4, WarRed)
            .Box(-2, 28, -5, 2, 30, -5, Bone).Box(-1, 26, -5, 1, 27, -5, Bone)                 // its white skull, both sides
            .Box(-1, 29, -5, -1, 29, -5, Dark).Box(1, 29, -5, 1, 29, -5, Dark)
            .Box(-2, 28, -3, 2, 30, -3, Bone).Box(-1, 26, -3, 1, 27, -3, Bone)
            .Box(-1, 29, -3, -1, 29, -3, Dark).Box(1, 29, -3, 1, 29, -3, Dark)
            .Box(-4, 9, -2, 4, 9, 2, TeamDark),                                                // a band, once it is someone's
        // The warlord's marauders: rust-red rags over hide, an iron cap with two short horns, a red stripe of war paint, and
        // each the gear of what he is: a broad axe; a great round shield and a club; a long pike; a horn bow and a quiver.
        "marauder" => Marauder()
            .Box(3, 4, 1, 3, 11, 1, Wood).Box(3, 10, 2, 3, 12, 3, Steel).Box(3, 10, 4, 3, 11, 4, WarSteel),
        "marauder_shield" => Marauder()
            .Box(-6, 3, 2, -1, 12, 2, WarHide).Box(-6, 3, 2, -1, 3, 2, Iron).Box(-6, 12, 2, -1, 12, 2, Iron)
            .Box(-6, 4, 2, -6, 11, 2, Iron).Box(-1, 4, 2, -1, 11, 2, Iron).Box(-4, 7, 3, -3, 8, 3, Iron)
            .Box(-5, 9, 3, -2, 9, 3, WarRed)
            .Box(3, 4, 1, 3, 9, 1, Wood).Box(3, 9, 1, 3, 10, 2, Iron),
        "marauder_pike" => Marauder()
            .Box(3, 1, 1, 3, 22, 1, Wood).Box(3, 23, 1, 3, 25, 1, Steel).Box(3, 21, 1, 3, 21, 2, WarRed),
        "marauder_bow" => Marauder()
            .Box(3, 4, 2, 3, 13, 2, Wood).Box(3, 5, 3, 3, 12, 3, Rope).Box(3, 3, 3, 3, 4, 3, Bone).Box(3, 13, 3, 3, 14, 3, Bone)
            .Box(-1, 8, -2, 0, 14, -2, Leather).Box(-1, 15, -2, 0, 15, -2, Bone),
        "necromancer" => new Builder()
            .Box(-3, 0, -2, 2, 9, 1, NecroRobe).Box(-2, 0, 2, 1, 1, 2, NecroRobe)              // the robe to the ground
            .Box(-3, 0, -2, -3, 1, -2, NecroRobeLight).Box(2, 0, 1, 2, 2, 1, NecroRobeLight)    // tattered hem
            .Box(-1, 2, 2, 0, 8, 2, NecroRobeLight)                                            // a paler stripe down the front
            .Box(-3, 10, -1, 2, 11, 1, NecroRobe)                                              // shoulders
            .Box(-2, 9, 2, 1, 9, 2, Bone).Box(-1, 8, 2, 0, 8, 2, Bone)                         // the bone necklace
            .Box(-4, 6, -1, -4, 10, 0, NecroRobe).Box(3, 6, -1, 3, 10, 0, NecroRobe)           // sleeves
            .Box(-4, 5, 0, -4, 5, 0, NecroSkin).Box(3, 5, 1, 3, 5, 1, NecroSkin)               // bony hands
            .Box(-2, 12, -1, 1, 14, 1, NecroSkin)                                              // the sunken face
            .Box(-1, 13, 2, -1, 13, 2, NecroGreen).Box(0, 13, 2, 0, 13, 2, NecroGreen)         // green eyes
            .Box(-3, 12, -2, 2, 15, -2, NecroRobe).Box(-3, 15, -1, 2, 16, 1, NecroRobe)        // the deep hood
            .Box(-3, 12, -1, -3, 15, 1, NecroRobe).Box(2, 12, -1, 2, 15, 1, NecroRobe)
            .Box(-1, 16, -2, 0, 17, -1, NecroRobe)                                             // its point
            .Box(4, 0, 1, 4, 16, 1, Dark)                                                      // the blackened staff
            .Box(3, 17, 0, 5, 19, 2, Bone).Box(3, 18, 2, 3, 18, 2, NecroGreen).Box(5, 18, 2, 5, 18, 2, NecroGreen) // its skull
            .Box(-3, 9, -1, 2, 9, 0, TeamDark),                                                // a band, once it is someone's
        // A witch of the forest covens: a dark green dress to the ground under a patched violet shawl, a grey-green face with a
        // long crooked nose and green witch-fire for eyes, grey hair straggling out from under a tall black hat with a wide brim
        // and a bent tip, and a gnarled staff hung with charms, a green flame burning in its crook.
        "witch" => new Builder()
            .Box(-3, 0, -2, 2, 7, 1, WitchDress).Box(-2, 0, 2, 1, 1, 2, WitchDress)            // the dress to the ground
            .Box(-3, 0, 2, -3, 0, 2, Dark).Box(2, 0, 2, 2, 0, 2, Dark)                         // pointed shoes peeping out
            .Box(-3, 7, -2, 2, 11, 1, WitchShawl).Box(-2, 6, 2, 1, 10, 2, WitchShawl)          // the shawl over her shoulders
            .Box(-2, 8, 2, -2, 8, 2, WitchShawlLight).Box(1, 10, 2, 1, 10, 2, WitchShawlLight) // its patches
            .Box(-3, 9, -2, -3, 9, -2, WitchShawlLight)
            .Box(-4, 6, -1, -4, 10, 0, WitchShawl).Box(3, 6, -1, 3, 10, 0, WitchShawl)         // sleeves
            .Box(-4, 5, 0, -4, 5, 0, WitchSkin).Box(3, 5, 1, 3, 5, 1, WitchSkin)               // knobbly hands
            .Box(-2, 12, -1, 1, 14, 1, WitchSkin)                                              // the face
            .Box(-1, 13, 2, 0, 13, 2, WitchSkin).Box(0, 12, 3, 0, 12, 3, WitchSkin)            // the long crooked nose
            .Box(-2, 14, 2, -2, 14, 2, WitchFire).Box(1, 14, 2, 1, 14, 2, WitchFire)           // green eyes
            .Box(-3, 11, -2, -3, 14, 0, Bone).Box(2, 11, -2, 2, 14, 0, Bone)                   // grey hair straggling down
            .Box(-2, 11, -2, 1, 14, -2, Bone)
            .Box(-5, 15, -3, 4, 15, 2, WitchHat)                                               // the hat's wide brim
            .Box(-3, 16, -2, 2, 18, 1, WitchHat).Box(-3, 16, 2, 2, 16, 2, WitchShawl)          // its crown and band
            .Box(-2, 19, -2, 1, 21, 0, WitchHat).Box(-1, 22, -3, 0, 23, -2, WitchHat)          // tapering, bent back at the tip
            .Box(-1, 24, -4, -1, 24, -4, WitchHat)
            .Box(4, 0, 1, 4, 15, 1, BarkDark).Box(5, 15, 1, 5, 17, 1, BarkDark)                // the gnarled staff and its crook
            .Box(4, 17, 1, 4, 17, 1, BarkDark).Box(4, 16, 1, 4, 16, 1, WitchFire)              // a green flame in the crook
            .Box(5, 12, 1, 5, 12, 1, Bone).Box(5, 10, 2, 5, 10, 2, WitchShawlLight)            // charms hung on it
            .Box(-3, 7, -1, 2, 7, 0, TeamDark),                                                // a band, once it is someone's
        // The risen dead: a shambling corpse off an old battlefield, grey flesh and bare bone in rags and a rusted helm, one
        // arm reaching out ahead of it, the other trailing a broken blade, faint green in its eye sockets.
        "risen_dead" => new Builder()
            .Box(-2, 0, -1, -1, 5, 0, RisenFlesh).Box(1, 0, -1, 2, 4, 0, Bone)                 // legs, one bare bone
            .Box(-2, 3, 0, -1, 3, 0, Bone)
            .Box(-3, 6, -1, 2, 10, 1, RisenRag).Box(-2, 7, 1, 1, 9, 1, Bone)                   // rags over bare ribs
            .Box(-1, 8, 1, 0, 8, 1, RisenRag)
            .Box(-4, 9, 0, -4, 9, 3, RisenFlesh).Box(-4, 9, 4, -4, 9, 4, Bone)                 // the arm reaching out
            .Box(3, 5, -1, 3, 10, 0, RisenFlesh).Box(3, 4, 0, 3, 4, 0, Bone)                   // the other trailing
            .Box(3, 1, 1, 3, 4, 1, Iron)                                                       // a broken blade
            .Box(-2, 11, 0, 1, 14, 2, RisenFlesh).Box(-2, 11, 2, 1, 12, 2, Bone)               // the head hung forward, jaw bared
            .Box(-1, 13, 3, -1, 13, 3, NecroGreen).Box(0, 13, 3, 0, 13, 3, Dark)               // one eye lit, one dark
            .Box(-2, 15, 0, 1, 15, 2, WightRust).Box(-3, 14, 0, -3, 14, 1, WightRust)          // a rusted helm, askew
            .Box(-3, 10, -1, 2, 10, 0, TeamDark),                                              // a band, once it is someone's
        // The Gravebound's own (see "replaces" in factions.json): the dead raised to serve, bare bone held together by a
        // violet soul-fire burning in the ribs and the eye sockets, in rags and rusted iron with their owner's colour on a
        // tabard. A skeleton: a round rusted shield and a short sword.
        "skeleton" => new Builder().Skeleton()
            .Box(-4, 4, 1, -4, 9, 1, Iron).Box(-5, 5, 1, -5, 8, 1, WightRust)                   // round rusted shield
            .Box(3, 5, 1, 3, 11, 1, Steel).Box(3, 5, 0, 3, 5, 2, Dark),                         // short sword
        // A bone archer: a hood of grave cloth and a bow of black yew, a quiver on its back.
        "bone_archer" => new Builder().Skeleton()
            .Box(-2, 15, -2, 1, 15, 1, WightCloth).Box(-2, 12, -2, 1, 14, -2, WightCloth)       // hood
            .Box(3, 4, 2, 3, 13, 2, Dark).Box(3, 5, 3, 3, 12, 3, Rope)                          // black yew bow
            .Box(-1, 8, -2, 0, 14, -2, Leather),                                                // quiver
        // A grave rider: a skeleton on the bones of a warhorse, soul-fire in the horse's skull, a long rusted lance.
        "grave_rider" => new Builder().Mount(Bone)
            .Box(-2, 6, -5, 1, 8, 4, Dark).Box(-1, 7, -4, 0, 7, 3, SoulFire)                    // the horse's hollow ribs, lit
            .Box(-3, 5, -4, 2, 9, 1, TeamDark)                                                  // a torn caparison
            .Skeleton(lift: 6, legs: false)
            .Box(3, 12, 1, 3, 24, 1, Wood).Box(3, 25, 1, 3, 26, 1, WightRust),                  // rusted lance
        // A gravecaller: a robe the colour of grave earth, a skull mask, and a staff hung with finger bones and a lantern of
        // soul-fire.
        "gravecaller" => new Builder().Skeleton(legs: false)
            .Box(-2, 0, -1, 1, 5, 0, NecroRobe).Box(-2, 0, 1, 1, 1, 1, TeamDark)                // robe to the ground
            .Box(-3, 6, -2, 2, 11, -2, NecroRobe).Box(-2, 15, -2, 1, 15, 1, NecroRobe)          // cloak and cowl
            .Box(3, 0, 1, 3, 14, 1, Dark).Box(4, 14, 1, 4, 14, 1, Dark)                         // staff
            .Box(4, 12, 0, 4, 13, 2, Bone).Box(4, 11, 1, 4, 11, 1, SoulFire),                   // finger bones and the lantern
        // The lich: a crowned skeleton in long rotted robes of its owner's colour, its soul-fire burning bright, a tall staff
        // topped with a skull.
        "lich" => new Builder().Skeleton(legs: false)
            .Box(-3, 0, -2, 2, 5, 1, NecroRobe).Box(-2, 0, 2, 1, 2, 2, TeamDark)                // long robes
            .Box(-3, 6, -2, 2, 11, -2, TeamDark).Box(-3, 11, -1, 2, 11, 1, NecroRobe)           // cloak and mantle
            .Box(-2, 14, -2, 1, 14, 1, Gold).Box(-2, 15, -2, -2, 16, -2, Gold).Box(1, 15, -2, 1, 16, -2, Gold) // the crown
            .Box(-2, 15, 1, -2, 16, 1, Gold).Box(1, 15, 1, 1, 16, 1, Gold)
            .Box(-1, 6, 1, 0, 9, 1, SoulFire)                                                   // soul-fire burning through
            .Box(4, 0, 1, 4, 17, 1, Dark).Box(3, 18, 0, 5, 20, 2, Bone).Box(4, 19, 2, 4, 19, 2, SoulFire), // staff and skull
        // A bandit: a hooded outlaw in a patched green cloak, a dark scarf drawn up over the face so only the eyes show,
        // leather-wrapped legs and wrists, and a long knife held low in the right hand.
        "bandit" => new Builder().Humanoid()
            .Box(-3, 2, -2, 2, 11, -2, BanditGreen).Box(-2, 1, -2, 1, 1, -2, BanditGreenDark)   // the cloak behind
            .Box(-3, 6, -1, 2, 11, 1, BanditGreen).Box(-2, 8, 1, -1, 9, 1, BanditGreenDark)     // the cloak over the body
            .Box(-2, 0, -1, -1, 5, 0, Leather).Box(1, 0, -1, 2, 5, 0, Leather)                  // leather-wrapped legs
            .Box(-2, 12, -2, 1, 15, 1, BanditGreen).Box(-1, 15, -2, 0, 16, -1, BanditGreenDark) // the hood
            .Box(-2, 12, 2, 1, 12, 2, BanditScarf).Box(-1, 13, 2, 0, 13, 2, Skin)               // the scarf, the eyes above it
            .Box(-1, 13, 2, -1, 13, 2, Dark).Box(0, 13, 2, 0, 13, 2, Dark)
            .Box(3, 4, 1, 3, 4, 1, Leather).Box(3, 3, 1, 3, 3, 3, Steel)                        // the long knife
            .Box(-3, 5, -1, 2, 5, 0, Leather),                                                  // a belt
        // The hydra, the map's roaming boss: a squat swamp serpent the size of a house on four stubby clawed legs, scaled
        // green with a pale gold belly, a ridge of gold fins down its back to a long tapering tail, and three long necks
        // rising off its shoulders, the middle one tallest and the other two fanning out, each with a wedge of a head,
        // gaping red jaws, white fangs and glowing yellow eyes. A band round the middle neck once it is someone's.
        // The dragon: a wyvern on all fours, as the close-up model goes on the ground (DetailedUnits.Wyvern.cs): blood-red
        // scales, a plated gold belly, its body long and level over crouched hind legs, a long tail sweeping down behind,
        // a long neck rising forward to a horned head with a long snout, its forelimbs its wings: planted in front as
        // forelegs and the dark red hide of each mantled out from the shoulders, a bone finger along its top. Amber eyes
        // and the fire in its throat. (Close up it is the sculpted scripts/restyle/dragon.py.)
        "dragon" => new Builder()
            .Box(-7, 0, -4, -4, 1, 0, Dark).Box(3, 0, -4, 6, 1, 0, Dark)                       // hind talons
            .Box(-7, 1, -6, -5, 5, -4, DragonScale).Box(4, 1, -6, 6, 5, -4, DragonScale)       // shanks
            .Box(-8, 6, -8, -4, 13, -1, DragonScale).Box(3, 6, -8, 7, 13, -1, DragonScale)     // crouched thighs
            .Box(-8, 0, 8, -6, 0, 11, Dark).Box(5, 0, 8, 7, 0, 11, Dark)                       // fore talons
            .Box(-8, 1, 7, -6, 11, 9, DragonScale).Box(5, 1, 7, 7, 11, 9, DragonScale)         // forelegs, the wings' wrists
            .Box(-6, 9, -7, 5, 16, 9, DragonScale).Box(-4, 8, -5, 3, 8, 8, DragonBelly)         // body, gold belly plates
            .Box(-5, 17, -6, 4, 17, 8, DragonDark)                                             // dark back
            .Box(-1, 18, -4, 0, 18, -3, Bone).Box(-1, 18, 0, 0, 18, 1, Bone).Box(-1, 18, 4, 0, 18, 5, Bone) // spines
            .Box(-2, 10, -13, 1, 14, -8, DragonScale).Box(-1, 7, -19, 0, 11, -14, DragonScale) // the tail, sweeping down
            .Box(-1, 4, -24, 0, 7, -20, DragonDark).Box(-1, 3, -27, 1, 4, -25, Bone)
            .Box(-2, 15, 9, 1, 21, 12, DragonScale).Box(-2, 20, 12, 1, 24, 14, DragonScale)     // neck rising forward
            .Box(-1, 15, 13, 0, 19, 13, DragonFire)                                            // the fire in its throat
            .Box(-3, 24, 12, 2, 27, 16, DragonScale).Box(-2, 24, 17, 1, 26, 21, DragonScale)    // skull, long snout
            .Box(-2, 23, 14, 1, 23, 20, DragonBelly)                                           // jaw
            .Box(-3, 26, 16, -3, 26, 16, DragonEye).Box(2, 26, 16, 2, 26, 16, DragonEye)       // eyes
            .Box(-3, 28, 10, -2, 29, 12, Bone).Box(1, 28, 10, 2, 29, 12, Bone)                 // horns sweeping back
            .Box(-3, 30, 8, -3, 30, 9, Bone).Box(2, 30, 8, 2, 30, 9, Bone)
            .Box(-12, 17, -6, -7, 17, 7, DragonHide).Box(6, 17, -6, 11, 17, 7, DragonHide)     // the wings mantled out
            .Box(-17, 19, -4, -13, 19, 6, DragonHide).Box(12, 19, -4, 16, 19, 6, DragonHide)
            .Box(-12, 18, 7, -7, 18, 8, Bone).Box(6, 18, 7, 11, 18, 8, Bone)                   // the bone along each
            .Box(-17, 20, 6, -13, 20, 7, Bone).Box(12, 20, 6, 16, 20, 7, Bone)
            .Box(-17, 19, -6, -13, 19, -5, DragonDark).Box(12, 19, -6, 16, 19, -5, DragonDark), // ragged trailing edge
        // The kraken in blocks, for its picture on panels (in the world KrakenRenderer.cs draws it, alive and dead): a great
        // mottled purple dome of a mantle, two yellow eyes low on its front, and eight arms splayed out round it.
        "kraken" => new Builder()
            .Box(-7, 0, -7, 6, 3, 6, KrakenSkin).Box(-5, 4, -6, 4, 7, 4, KrakenSkin).Box(-3, 8, -5, 2, 9, 2, KrakenDark)
            .Box(-4, 4, 5, -2, 6, 5, HydraEye).Box(1, 4, 5, 3, 6, 5, HydraEye)
            .Box(-3, 5, 6, -3, 5, 6, Dark).Box(2, 5, 6, 2, 5, 6, Dark)
            .Box(-1, 0, 7, 0, 1, 20, KrakenSkin).Box(-1, 0, -20, 0, 1, -8, KrakenSkin)
            .Box(7, 0, -1, 20, 1, 0, KrakenSkin).Box(-20, 0, -1, -8, 1, 0, KrakenDark)
            .Box(6, 0, 6, 14, 1, 7, KrakenDark).Box(-14, 0, 6, -7, 1, 7, KrakenSkin)
            .Box(6, 0, -8, 14, 1, -7, KrakenSkin).Box(-14, 0, -8, -7, 1, -7, KrakenDark)
            .Box(-1, 2, 9, 0, 2, 18, KrakenSucker).Box(9, 2, -1, 18, 2, 0, KrakenSucker),
        // The basilisk: a great grey-green lizard low on four splayed legs, a pale belly, a ridge of dark spines down
        // its back and long tail, a crown of bone spines round its skull, a red frill fanned round its throat and eyes
        // of green fire (lit). Close up: the low-poly model of scripts/restyle/basilisk.py.
        "basilisk" => new Builder()
            .Box(-13, 0, 6, -10, 2, 10, BasiliskDark).Box(9, 0, 6, 12, 2, 10, BasiliskDark)       // feet, splayed out
            .Box(-13, 0, -9, -10, 2, -5, BasiliskDark).Box(9, 0, -9, 12, 2, -5, BasiliskDark)
            .Box(-12, 3, 6, -7, 6, 9, BasiliskScale).Box(6, 3, 6, 11, 6, 9, BasiliskScale)       // elbows and knees high
            .Box(-12, 3, -9, -7, 6, -6, BasiliskScale).Box(6, 3, -9, 11, 6, -6, BasiliskScale)
            .Box(-13, 0, 11, -13, 0, 11, Dark).Box(12, 0, 11, 12, 0, 11, Dark)                    // claws
            .Box(-7, 2, -12, 6, 9, 12, BasiliskScale)                                            // the long barrel
            .Box(-6, 1, -10, 5, 1, 10, BasiliskBelly)                                            // its pale belly
            .Box(-1, 10, -12, 0, 11, 12, BasiliskDark)                                           // the ridge of its back
            .Box(-1, 12, -8, 0, 12, -8, BasiliskDark).Box(-1, 12, -3, 0, 13, -3, BasiliskDark)    // spines on it
            .Box(-1, 12, 2, 0, 13, 2, BasiliskDark).Box(-1, 12, 7, 0, 12, 7, BasiliskDark)
            .Box(-4, 3, -19, 3, 7, -13, BasiliskScale).Box(-3, 2, -26, 2, 5, -20, BasiliskScale)  // the tail, tapering
            .Box(-2, 1, -32, 1, 3, -27, BasiliskDark).Box(-1, 1, -36, 0, 1, -33, BasiliskDark)
            .Box(-4, 5, 13, 3, 10, 16, BasiliskScale)                                            // the neck
            .Box(-3, 5, 13, 2, 6, 16, BasiliskBelly)
            .Box(-11, 3, 15, 10, 14, 15, BasiliskFrill)                                          // the frill round its throat
            .Box(-11, 3, 15, -11, 14, 15, Dark).Box(10, 3, 15, 10, 14, 15, Dark).Box(-11, 14, 15, 10, 14, 15, Dark)
            .Box(-4, 7, 16, 3, 12, 21, BasiliskScale)                                            // the skull
            .Box(-3, 7, 22, 2, 10, 26, BasiliskScale).Box(-3, 6, 16, 2, 6, 25, BasiliskBelly)    // snout and jaw
            .Box(-3, 7, 24, -3, 7, 26, Bone).Box(2, 7, 24, 2, 7, 26, Bone)                        // teeth
            .Box(-5, 10, 19, -5, 11, 20, BasiliskEye).Box(4, 10, 19, 4, 11, 20, BasiliskEye)      // eyes of green fire
            .Box(-4, 13, 16, -4, 15, 16, BasiliskCrown).Box(-2, 13, 16, -2, 17, 15, BasiliskCrown) // the crown of spines
            .Box(1, 13, 16, 1, 17, 15, BasiliskCrown).Box(3, 13, 16, 3, 15, 16, BasiliskCrown)
            .Box(-4, 13, 17, 3, 13, 18, BasiliskCrown)
            .Box(-6, 9, -8, 5, 9, -6, TeamDark),                                                 // a band, once it is someone's
        "hydra" => new Builder()
            .Box(-10, 0, 3, -6, 6, 7, HydraDark).Box(5, 0, 3, 9, 6, 7, HydraDark)              // front legs
            .Box(-10, 0, -9, -6, 6, -5, HydraDark).Box(5, 0, -9, 9, 6, -5, HydraDark)          // hind legs
            .Box(-10, 0, 8, -10, 0, 8, Bone).Box(-7, 0, 8, -7, 0, 8, Bone)                     // claws
            .Box(6, 0, 8, 6, 0, 8, Bone).Box(9, 0, 8, 9, 0, 8, Bone)
            .Box(-10, 6, -12, 9, 14, 9, HydraScale)                                            // the great body
            .Box(-8, 5, -10, 7, 5, 7, HydraBelly).Box(-9, 6, 9, 8, 10, 10, HydraBelly)          // pale belly and chest
            .Box(-11, 8, -10, -11, 12, 7, HydraDark).Box(10, 8, -10, 10, 12, 7, HydraDark)      // darker flanks
            .Box(-7, 15, -11, 6, 15, 8, HydraDark)                                             // the ridge of its back
            .Box(-1, 16, -10, 0, 18, -9, HydraFin).Box(-1, 16, -6, 0, 18, -5, HydraFin)          // gold fins down the back
            .Box(-1, 16, -2, 0, 18, -1, HydraFin).Box(-1, 16, 2, 0, 17, 3, HydraFin)
            .Box(-4, 7, -17, 3, 12, -13, HydraScale).Box(-3, 7, -22, 2, 10, -18, HydraScale)    // the tail, tapering
            .Box(-2, 7, -27, 1, 8, -23, HydraDark).Box(-1, 7, -30, 0, 7, -28, HydraDark)
            .Box(-1, 11, -20, 0, 12, -19, HydraFin).Box(-1, 9, -25, 0, 10, -24, HydraFin)
            // The middle neck and head: tallest, thrust forward.
            .Box(-3, 14, 5, 2, 21, 9, HydraScale).Box(-2, 21, 7, 1, 29, 11, HydraScale)
            .Box(-2, 14, 10, 1, 26, 10, HydraBelly)                                            // pale throat
            .Box(-4, 29, 8, 3, 33, 15, HydraScale).Box(-3, 34, 8, 2, 34, 12, HydraDark)          // the head
            .Box(-3, 28, 11, 2, 28, 17, HydraScale).Box(-3, 29, 15, 2, 30, 17, HydraMouth)      // gaping jaws, red inside
            .Box(-3, 30, 17, -3, 30, 17, Bone).Box(2, 30, 17, 2, 30, 17, Bone).Box(-1, 29, 17, 0, 29, 17, Bone)
            .Box(-4, 32, 13, -4, 32, 13, HydraEye).Box(3, 32, 13, 3, 32, 13, HydraEye)           // glowing eyes
            .Box(-3, 35, 9, -3, 36, 10, HydraFin).Box(2, 35, 9, 2, 36, 10, HydraFin)            // horns
            .Box(-3, 18, 6, 2, 19, 10, TeamDark)                                               // a band, once it is someone's
            // The left neck and head, fanning out.
            .Box(-10, 13, 3, -6, 18, 7, HydraScale).Box(-13, 18, 5, -9, 23, 9, HydraScale)
            .Box(-15, 23, 7, -12, 26, 10, HydraScale)
            .Box(-18, 26, 8, -12, 29, 14, HydraScale).Box(-17, 30, 8, -13, 30, 11, HydraDark)
            .Box(-17, 25, 11, -13, 25, 16, HydraScale).Box(-17, 26, 14, -13, 26, 16, HydraMouth)
            .Box(-17, 27, 16, -17, 27, 16, Bone).Box(-13, 27, 16, -13, 27, 16, Bone)
            .Box(-18, 28, 12, -18, 28, 12, HydraEye).Box(-12, 28, 12, -12, 28, 12, HydraEye)
            // The right neck and head.
            .Box(5, 13, 3, 9, 18, 7, HydraScale).Box(8, 18, 5, 12, 23, 9, HydraScale)
            .Box(11, 23, 7, 14, 26, 10, HydraScale)
            .Box(11, 26, 8, 17, 29, 14, HydraScale).Box(12, 30, 8, 16, 30, 11, HydraDark)
            .Box(12, 25, 11, 16, 25, 16, HydraScale).Box(12, 26, 14, 16, 26, 16, HydraMouth)
            .Box(12, 27, 16, 12, 27, 16, Bone).Box(16, 27, 16, 16, 27, 16, Bone)
            .Box(11, 28, 12, 11, 28, 12, HydraEye).Box(17, 28, 12, 17, 28, 12, HydraEye),
        // A cave crawler: a pale, segmented thing the size of a dog, low to the ground on six legs, with
        // feelers, pincer jaws and small glowing eyes.
        "cave_crawler" => new Builder()
            .Box(-3, 2, -6, 2, 4, -2, Chitin).Box(-3, 2, -1, 2, 5, 3, Chitin)                   // two body segments
            .Box(-2, 5, -5, 1, 5, -3, ChitinDark).Box(-2, 6, 0, 1, 6, 2, ChitinDark)            // plates on the back
            .Box(-2, 2, 4, 1, 4, 6, Chitin)                                                     // head
            .Box(-2, 1, 7, -2, 2, 8, ChitinDark).Box(1, 1, 7, 1, 2, 8, ChitinDark)              // pincer jaws
            .Box(-2, 4, 7, -2, 4, 7, Glow).Box(1, 4, 7, 1, 4, 7, Glow)                          // eyes
            .Box(-3, 5, 6, -3, 5, 9, ChitinDark).Box(2, 5, 6, 2, 5, 9, ChitinDark)              // feelers
            .Box(-5, 0, -5, -4, 3, -5, ChitinDark).Box(3, 0, -5, 4, 3, -5, ChitinDark)          // six legs
            .Box(-5, 0, -1, -4, 3, -1, ChitinDark).Box(3, 0, -1, 4, 3, -1, ChitinDark)
            .Box(-5, 0, 3, -4, 3, 3, ChitinDark).Box(3, 0, 3, 4, 3, 3, ChitinDark)
            .Box(-1, 2, -7, 0, 3, -7, ChitinDark)                                               // tail stub
            .Box(-3, 3, -2, 2, 3, -2, TeamDark),                                                // a band, once it is someone's
        // The Deepfolk's hive insects: dark chitin with plates in their owner's colour, amber eyes.
        // A skitterling: a lean, low insect the size of a dog on six legs, with a pair of sickle claws held up in front.
        "skitterling" => new Builder()
            .Box(-2, 2, -6, 1, 4, -3, HiveChitin).Box(-2, 2, -2, 1, 4, 1, HiveChitin)           // abdomen and thorax
            .Box(-2, 5, -5, 1, 5, -4, Team).Box(-1, 5, -1, 0, 5, 0, TeamDark)                    // plates in its owner's colour
            .Box(-2, 2, 2, 1, 4, 4, HiveChitinDark)                                              // head
            .Box(-2, 4, 4, -2, 4, 4, HiveEye).Box(1, 4, 4, 1, 4, 4, HiveEye)                    // eyes
            .Box(-3, 4, 3, -3, 6, 5, HiveChitinDark).Box(2, 4, 3, 2, 6, 5, HiveChitinDark)       // sickle claws, raised
            .Box(-3, 6, 6, -3, 6, 7, Bone).Box(2, 6, 6, 2, 6, 7, Bone)
            .Box(-1, 5, 5, -1, 6, 7, HiveChitinDark).Box(0, 5, 5, 0, 6, 7, HiveChitinDark)       // feelers
            .Box(-4, 0, -4, -3, 2, -4, HiveChitinDark).Box(2, 0, -4, 3, 2, -4, HiveChitinDark)   // six legs
            .Box(-4, 0, -1, -3, 2, -1, HiveChitinDark).Box(2, 0, -1, 3, 2, -1, HiveChitinDark)
            .Box(-4, 0, 1, -3, 2, 1, HiveChitinDark).Box(2, 0, 1, 3, 2, 1, HiveChitinDark),
        // A spitter: a hive insect with a swollen, glowing acid sac for an abdomen, rearing up to spit.
        "spitter" => new Builder()
            .Box(-3, 2, -8, 2, 7, -3, HiveAcidSac).Box(-2, 3, -9, 1, 6, -9, HiveAcidSac)         // the swollen sac
            .Box(-3, 6, -7, 2, 7, -4, Team).Box(-3, 2, -3, 2, 2, -3, TeamDark)                   // plates in its owner's colour
            .Box(-2, 3, -2, 1, 6, 1, HiveChitin)                                                 // thorax, rearing
            .Box(-2, 6, 1, 1, 9, 3, HiveChitinDark)                                              // head, held high
            .Box(-2, 8, 3, -2, 8, 3, HiveEye).Box(1, 8, 3, 1, 8, 3, HiveEye)                    // eyes
            .Box(-1, 6, 4, 0, 7, 5, HiveAcid)                                                    // the spitting mouth
            .Box(-4, 0, -6, -3, 3, -6, HiveChitinDark).Box(2, 0, -6, 3, 3, -6, HiveChitinDark)   // six legs
            .Box(-4, 0, -2, -3, 3, -2, HiveChitinDark).Box(2, 0, -2, 3, 3, -2, HiveChitinDark)
            .Box(-4, 0, 1, -3, 4, 1, HiveChitinDark).Box(2, 0, 1, 3, 4, 1, HiveChitinDark),
        // A burrower: a broad, heavy digging insect, low and armoured, with two great shovel claws and a horned head.
        "burrower" => new Builder()
            .Box(-4, 2, -6, 3, 5, -1, HiveChitin).Box(-3, 2, 0, 2, 5, 2, HiveChitin)            // broad body
            .Box(-4, 6, -5, 3, 6, -2, Team).Box(-3, 6, 0, 2, 6, 1, TeamDark)                    // armour plates in its owner's colour
            .Box(-3, 1, 3, 2, 4, 5, HiveChitinDark)                                              // head, low
            .Box(-1, 5, 4, 0, 7, 5, Bone)                                                        // horn
            .Box(-3, 3, 6, -3, 3, 6, HiveEye).Box(2, 3, 6, 2, 3, 6, HiveEye)                    // eyes
            .Box(-6, 0, 3, -4, 2, 6, HiveChitinDark).Box(3, 0, 3, 5, 2, 6, HiveChitinDark)       // shovel claws
            .Box(-6, 0, 7, -4, 0, 7, Bone).Box(3, 0, 7, 5, 0, 7, Bone)
            .Box(-5, 0, -5, -4, 2, -5, HiveChitinDark).Box(3, 0, -5, 4, 2, -5, HiveChitinDark)   // hind legs
            .Box(-5, 0, -2, -4, 2, -2, HiveChitinDark).Box(3, 0, -2, 4, 2, -2, HiveChitinDark),
        // A vault sentinel: a hulking guardian of black stone banded with old bronze, as tall as a door and a half, with great
        // fists, a bronze breastplate round a glowing crystal heart, a crystal slit for eyes and a shard of crystal on its brow.
        "vault_sentinel" => new Builder()
            .Box(-5, 0, -2, -2, 8, 2, SentinelStone).Box(1, 0, -2, 4, 8, 2, SentinelStone)      // legs
            .Box(-6, 0, -3, -2, 1, 3, SentinelDark).Box(1, 0, -3, 5, 1, 3, SentinelDark)        // feet
            .Box(-6, 8, -3, 5, 9, 3, Bronze)                                                    // belt
            .Box(-6, 10, -3, 5, 19, 3, SentinelStone)                                           // body
            .Box(-4, 12, 4, 3, 17, 4, Bronze)                                                   // breastplate
            .Box(-1, 14, 5, 0, 15, 5, Crystal)                                                  // the crystal heart
            .Box(-6, 18, -3, 5, 18, 3, TeamDark)                                                // a band, once it is someone's
            .Box(-10, 17, -3, -6, 20, 3, Bronze).Box(5, 17, -3, 9, 20, 3, Bronze)               // shoulders
            .Box(-9, 8, -2, -7, 16, 2, SentinelStone).Box(6, 8, -2, 8, 16, 2, SentinelStone)    // arms
            .Box(-11, 2, -3, -6, 7, 3, SentinelDark).Box(5, 2, -3, 10, 7, 3, SentinelDark)      // fists
            .Box(-3, 20, -2, 2, 24, 3, SentinelStone)                                           // head
            .Box(-3, 24, -2, 2, 25, 3, Bronze)                                                  // brow
            .Box(-2, 22, 4, 1, 22, 4, Crystal)                                                  // the eye slit
            .Box(-1, 26, 0, 0, 28, 1, Crystal),                                                 // a shard on its brow
        // A cave wyrm: a long, blind serpent as big as a house, grey hide with crystals growing out of its back,
        // a wedge of a head with a jaw full of teeth and a crystal set in its skull.
        "cave_wyrm" => new Builder()
            .Box(-2, 0, -26, 1, 3, -21, WyrmHide)                                               // tail
            .Box(-4, 0, -21, 3, 6, -14, WyrmHide).Box(-5, 0, -14, 4, 9, -5, WyrmHide)           // coils, thickening
            .Box(-6, 0, -5, 5, 11, 5, WyrmHide)                                                 // the thickest part
            .Box(-5, 2, 5, 4, 12, 11, WyrmHide)                                                 // neck, rearing up
            .Box(-5, 0, -14, 4, 1, 11, WyrmBelly)                                               // pale belly
            .Box(-5, 9, 10, 4, 16, 18, WyrmHide)                                                // head
            .Box(-4, 8, 14, 3, 9, 19, WyrmBelly)                                                // lower jaw
            .Box(-4, 10, 18, -4, 11, 18, Bone).Box(-1, 10, 19, 0, 11, 19, Bone).Box(3, 10, 18, 3, 11, 18, Bone) // teeth
            .Box(-1, 17, 12, 0, 18, 14, Crystal)                                                // the crystal in its skull
            .Box(-1, 12, 0, 0, 15, 2, Crystal).Box(-3, 10, -6, -2, 13, -4, Crystal)             // crystals down its back
            .Box(1, 9, -10, 2, 12, -8, Crystal).Box(-1, 7, -17, 0, 9, -16, Crystal)
            .Box(-6, 6, -2, 5, 6, 2, TeamDark),                                                 // a band, once it is someone's
        // A shade stalker: a big, gaunt blue-black wolf of the wilds, with a ragged mane of grey-blue down its back,
        // long fangs and cold pale eyes.
        "shade_stalker" => new Builder().Wolf(ShadeFur, ShadePale, big: true)
            .Box(-1, 9, -4, 0, 9, 3, ShadePale).Box(-1, 10, -1, 0, 10, 2, ShadePale)            // ragged mane
            .Box(-2, 9, 7, -2, 9, 7, ShadeEye).Box(1, 9, 7, 1, 9, 7, ShadeEye)                  // pale eyes
            .Box(-1, 6, 10, -1, 7, 10, Bone).Box(0, 6, 10, 0, 7, 10, Bone),                      // long fangs
        // A blight hound: a big, lean black wolf with violet veins down its flanks, a ridge of spines and ember eyes.
        "blight_hound" => new Builder().Wolf(BlightHide, BlightStone, big: true)
            .Box(-2, 5, -4, -2, 5, 2, BlightVein).Box(1, 5, -4, 1, 5, 2, BlightVein)            // veins down the flanks
            .Box(-1, 9, -5, 0, 9, -5, BlightVein).Box(-1, 9, -2, 0, 10, -2, BlightVein)         // spines down the back
            .Box(-1, 9, 1, 0, 10, 1, BlightVein)
            .Box(-2, 9, 7, -2, 9, 7, BlightEye).Box(1, 9, 7, 1, 9, 7, BlightEye)                // ember eyes
            .Box(-1, 7, 10, 0, 7, 10, Bone),                                                     // bared fangs
        // A blight brute: a hunched hulk of black stone as tall as a door, split with glowing violet cracks, its
        // fists dragging, a shard of corrupt crystal through its back and ember eyes under a heavy brow.
        "blight_brute" => new Builder()
            .Box(-5, 0, -2, -2, 9, 2, BlightStone).Box(1, 0, -2, 4, 9, 2, BlightStone)           // legs
            .Box(-6, 9, -4, 5, 21, 4, BlightStone)                                               // body
            .Box(-7, 18, -5, 6, 22, 2, BlightHide)                                               // hunched back
            .Box(-5, 12, 4, -5, 19, 4, BlightVein).Box(1, 10, 4, 1, 16, 4, BlightVein)           // cracks
            .Box(-3, 15, 4, 3, 15, 4, BlightVein)
            .Box(-10, 6, -2, -7, 20, 2, BlightStone).Box(6, 6, -2, 9, 20, 2, BlightStone)        // long arms
            .Box(-11, 1, -3, -6, 6, 3, BlightHide).Box(5, 1, -3, 10, 6, 3, BlightHide)           // dragging fists
            .Box(-3, 20, 2, 2, 25, 7, BlightStone).Box(-3, 24, 7, 2, 25, 8, BlightHide)          // head and brow
            .Box(-2, 23, 8, -2, 23, 8, BlightEye).Box(1, 23, 8, 1, 23, 8, BlightEye)             // eyes
            .Box(-1, 22, -6, 0, 29, -5, BlightVein).Box(-3, 21, -6, -3, 25, -6, BlightVein),     // crystal shards
        // A blight horror: the dark power's own spawn, a towering thing of black stone and hide twice a man's
        // height on four thick legs, with a crown of violet crystal, a gaping maw of bone and a burning heart.
        "blight_horror" => new Builder()
            .Box(-9, 0, -9, -5, 12, -5, BlightStone).Box(4, 0, -9, 8, 12, -5, BlightStone)       // hind legs
            .Box(-9, 0, 4, -5, 14, 8, BlightStone).Box(4, 0, 4, 8, 14, 8, BlightStone)           // fore legs
            .Box(-10, 12, -11, 9, 28, 10, BlightHide)                                            // a vast body
            .Box(-8, 13, 10, 7, 26, 11, BlightStone)                                             // breast plates
            .Box(-2, 17, 11, 1, 22, 12, BlightEye)                                               // the burning heart
            .Box(-10, 20, -6, -10, 26, 6, BlightVein).Box(9, 20, -6, 9, 26, 6, BlightVein)       // veins down the flanks
            .Box(-6, 24, 10, 5, 34, 18, BlightStone)                                             // head
            .Box(-5, 22, 14, 4, 24, 19, Bone)                                                    // lower jaw
            .Box(-5, 25, 19, -4, 27, 19, Bone).Box(-1, 25, 19, 0, 27, 19, Bone).Box(3, 25, 19, 4, 27, 19, Bone) // fangs
            .Box(-4, 31, 18, -3, 32, 18, BlightEye).Box(2, 31, 18, 3, 32, 18, BlightEye)         // eyes
            .Box(-5, 35, 12, -4, 41, 13, BlightVein).Box(-1, 35, 13, 0, 43, 14, BlightVein)      // a crown of crystal
            .Box(3, 35, 12, 4, 41, 13, BlightVein)
            .Box(-6, 29, -8, -5, 36, -6, BlightVein).Box(4, 29, -4, 5, 37, -2, BlightVein)       // shards down its back
            .Box(-1, 29, 2, 0, 38, 4, BlightVein)
            .Box(-10, 13, -2, 9, 14, 2, TeamDark),                                               // a band, once it is someone's
        // The Orcs' beast mounts. A tusker: an orc on a wild boar it beat, the boar's tusks grown long and curved
        // forward, a bone plate over its brow for the charge, and its rider's spear couched low ahead of it.
        "tusker" => new Builder().WarBoar()
            .Box(-3, 2, 9, -3, 6, 11, Bone).Box(2, 2, 9, 2, 6, 11, Bone)                 // long tusks
            .Box(-3, 7, 11, -3, 8, 12, Bone).Box(2, 7, 11, 2, 8, 12, Bone)               // curving up at the tips
            .Box(-2, 8, 6, 1, 8, 8, Bone)                                                // a bone plate over the brow
            .Box(-4, 4, -4, 3, 9, 1, TeamDark)                                           // hide cloth down the flanks
            .Box(-4, 9, -3, -4, 10, -3, Bone).Box(3, 9, -3, 3, 10, -3, Bone)             // bone spikes on the cloth
            .Orc(lift: 5, legs: false)
            .Box(-2, 20, -1, 1, 20, 2, Iron).Box(-3, 20, 0, -3, 22, 0, Bone).Box(2, 20, 0, 2, 22, 0, Bone)
            .Box(3, 10, -4, 3, 10, 12, Wood).Box(3, 10, 13, 3, 10, 14, Bone),            // spear couched for the charge
        // A giant rider: an orc perched on the hunched shoulders of a stone giant it beat, goading it with a spear.
        "giant_rider" => Make("stone_giant")!.Recolor(Rock, GiantStone).Recolor(DarkRock, GiantStoneDark)
            .Box(-4, 34, -6, 3, 35, 1, TeamDark)                                         // a hide saddle cloth on its back
            .Orc(lift: 31, legs: false)
            .Box(-2, 46, -1, 1, 46, 2, Iron).Box(-3, 46, 0, -3, 48, 0, Bone).Box(2, 46, 0, 2, 48, 0, Bone) // horned helm
            .Box(3, 36, 1, 3, 50, 1, Wood).Box(3, 51, 1, 3, 53, 1, Steel),              // and goad spear
        // The colossi (see "Colossi" in docs/rules.md); their low-poly sculpts (scripts/restyle/colossi.py) show instead
        // unless detailed units are off. The iron colossus: the stone giant's frame in riveted iron, a furnace in its chest.
        "iron_colossus" => Make("stone_giant")!.Recolor(Rock, Iron).Recolor(DarkRock, Dark).Recolor(Leaf, Steel)
            .Box(-3, 26, 7, 2, 30, 8, Fire)                                              // the furnace grille
            .Box(-2, 8, 5, 1, 20, 6, Team)                                               // the tabard
            .Box(-3, 37, 10, 2, 37, 10, Fire)                                            // the helm's slit
            .Box(12, 0, -1, 12, 12, 1, Wood).Box(10, 0, -3, 14, 3, 3, Iron),             // the hammer
        // The war mammoth: a shaggy beast with long tusks and a timber tower on its back.
        "war_mammoth" => new Builder()
            .Box(-8, 0, -12, -4, 10, -8, DarkFur).Box(3, 0, -12, 7, 10, -8, DarkFur)    // hind legs
            .Box(-8, 0, 6, -4, 10, 10, DarkFur).Box(3, 0, 6, 7, 10, 10, DarkFur)        // forelegs
            .Box(-9, 8, -15, 8, 24, 13, Rock)                                            // the body
            .Box(-10, 14, -8, 9, 22, 6, TeamDark)                                        // the saddle cloth
            .Box(-6, 14, 13, 5, 24, 19, DarkRock)                                        // the head
            .Box(-2, 2, 19, 1, 14, 21, DarkRock)                                         // the trunk
            .Box(-5, 6, 19, -4, 12, 24, Bone).Box(3, 6, 19, 4, 12, 24, Bone)             // tusks
            .Box(-5, 12, 24, -4, 15, 25, Bone).Box(3, 12, 24, 4, 15, 25, Bone)
            .Box(-6, 25, -8, 5, 31, 6, Wood).Box(-6, 32, -8, -6, 36, -8, Team).Box(5, 32, 6, 5, 36, 6, Team) // the tower and banners
            .Box(-3, 30, -3, -2, 32, -2, OrcSkin).Box(1, 30, 1, 2, 32, 2, OrcSkin),      // its crew
        // The bone colossus: the stone giant's frame in bone, soul-fire in its chest and eyes.
        "bone_colossus" => Make("stone_giant")!.Recolor(Rock, Bone).Recolor(DarkRock, Bone).Recolor(Leaf, Bone).Recolor(Fire, SoulFire)
            .Box(-3, 25, 7, 2, 29, 8, SoulFire)                                          // the core through the ribs
            .Box(-3, 40, 2, 2, 41, 9, Iron),                                             // its iron crown
        // The elder treant: the stone giant's frame in bark, a crown of leaves, sap glowing in its eyes.
        "elder_treant" => Make("stone_giant")!.Recolor(Rock, Bark).Recolor(DarkRock, Bark).Recolor(Fire, Leaf)
            .Box(-8, 40, -6, 7, 46, 6, Leaf)                                             // the crown of leaves
            .Box(-3, 18, 6, 2, 19, 7, Team),                                             // the girdle
        // The rune golem: the stone giant's frame in grey granite, runes glowing gold.
        "rune_golem" => Make("stone_giant")!.Recolor(Rock, Iron).Recolor(DarkRock, Dark).Recolor(Leaf, Iron)
            .Box(-1, 27, 7, 0, 29, 8, Fire)                                              // the rune-heart
            .Box(-2, 18, 6, 1, 24, 7, Team),                                             // the banner
        // The brood mother: a vast hive insect, six legs, a swollen abdomen behind.
        "brood_mother" => new Builder()
            .Box(-12, 0, -8, -10, 12, -6, Dark).Box(9, 0, -8, 11, 12, -6, Dark)
            .Box(-12, 0, 2, -10, 12, 4, Dark).Box(9, 0, 2, 11, 12, 4, Dark)
            .Box(-12, 0, 10, -10, 12, 12, Dark).Box(9, 0, 10, 11, 12, 12, Dark)         // six legs
            .Box(-7, 6, -2, 6, 16, 14, Iron)                                             // the thorax
            .Box(-10, 4, -22, 9, 18, -2, Rock)                                           // the abdomen
            .Box(-5, 6, 14, 4, 15, 21, Dark).Box(-1, 4, 21, 0, 6, 22, Leaf)              // the head, dripping acid
            .Box(0, 18, -12, 0, 22, -4, Team),                                           // the banner
        // The swamp leviathan: a long low river-beast, four splayed legs, a reed howdah on its back.
        "swamp_leviathan" => new Builder()
            .Box(-12, 0, -10, -9, 6, -6, Dark).Box(8, 0, -10, 11, 6, -6, Dark)
            .Box(-12, 0, 8, -9, 6, 12, Dark).Box(8, 0, 8, 11, 6, 12, Dark)             // four legs
            .Box(-9, 4, -20, 8, 13, 16, Leaf)                                            // the body
            .Box(-4, 4, -36, 3, 9, -20, Leaf)                                            // the tail
            .Box(-5, 5, 16, 4, 11, 30, Leaf).Box(-3, 11, 17, -2, 12, 18, Fire).Box(1, 11, 17, 2, 12, 18, Fire) // the head and its eyes
            .Box(-6, 13, -6, 5, 18, 5, Wood).Box(-7, 22, -7, 6, 23, 6, Team),           // the howdah and its canopy
        // The shadow oni: the stone giant's frame in smoke and red lacquer, violet eyes.
        "shadow_oni" => Make("stone_giant")!.Recolor(Rock, Dark).Recolor(DarkRock, Dark).Recolor(Leaf, Dark).Recolor(Fire, Team)
            .Box(-3, 18, 6, 2, 19, 7, Team),                                             // the sash
        // The Erlking: the stone giant's frame in leaves, antlers above.
        "erlking" => Make("stone_giant")!.Recolor(Rock, Leaf).Recolor(DarkRock, Leaf).Recolor(Fire, Bone)
            .Box(-9, 44, -1, 8, 46, 0, Bone)                                             // the antlers
            .Box(-3, 18, 6, 2, 19, 7, Team),                                             // the belt
        // The champions (sculpted close up by scripts/restyle/champions.py): in the blocky look, their faction's soldier
        // repainted, as the colossi are the stone giant's.
        "orc_warchief" => Make("orcs/spearman")!.Recolor(Steel, Dark).Recolor(Iron, Dark),
        "dwarf_thane" => Make("ironshield")!.Recolor(Steel, Gold),
        "brood_champion" => Make("skitterling"),
        "elf_blademaster" => Make("glade_warden"),
        "thorn_knight" => Make("sprite"),
        "death_knight" => Make("skeleton")!.Recolor(Bone, Dark),
        "wolf_rider" => new Builder().Wolf(DarkFur, Fur, big: true)
            .Box(-3, 6, -4, 2, 9, 1, TeamDark)                                           // saddle cloth down the flanks
            .Orc(lift: 4, legs: false)
            .Box(-2, 19, -1, 1, 19, 2, Iron).Box(-3, 19, 0, -3, 21, 0, Bone).Box(2, 19, 0, 2, 21, 0, Bone) // horned helm
            .Box(3, 7, 1, 3, 24, 1, Wood).Box(3, 25, 1, 3, 27, 1, Bone),                 // and bone-tipped spear

        // The dusk tree's guardian: a hulking husk of grey bark taller than a house's door, cyan light in its
        // cracks, a glowing heart behind bone ribs, a stag's skull for a face under branching antlers, and long
        // claws of root. Drawn here at the size of its sculpt (scripts/restyle/monsters.py), which is what shows
        // unless detailed units are off.
        "dusk_warden" => new Builder()
            .Box(-8, 0, -2, -5, 17, 2, DuskBark).Box(4, 0, -2, 7, 17, 2, DuskBark)                // legs
            .Box(-9, 0, -2, -4, 3, 3, DuskBark).Box(3, 0, -2, 8, 3, 3, DuskBark)                  // stumps
            .Box(-8, 0, 4, -6, 0, 7, DuskBarkDark).Box(5, 0, 4, 7, 0, 7, DuskBarkDark)            // root toes
            .Box(-11, 0, 0, -10, 0, 1, DuskBarkDark).Box(9, 0, 0, 10, 0, 1, DuskBarkDark)
            .Box(-7, 0, -6, -6, 0, -3, DuskBarkDark).Box(5, 0, -6, 6, 0, -3, DuskBarkDark)
            .Box(-7, 10, 3, -7, 13, 3, DuskVein).Box(6, 6, 3, 6, 9, 3, DuskVein)                  // cracks in the legs
            .Box(-7, 16, -5, 6, 23, 5, DuskBark)                                                  // hips
            .Box(-8, 24, -6, 7, 33, 7, DuskBark)                                                  // a barrel of a body
            .Box(-9, 30, -8, 8, 37, 4, DuskBark).Box(-6, 33, -9, 5, 37, -9, DuskBarkDark)         // hunched back
            .Box(-3, 25, 7, 2, 31, 7, DuskBarkDark).Box(-1, 27, 7, 0, 29, 7, DuskVein)            // the wound and its heart
            .Box(-3, 26, 8, 2, 26, 8, Bone).Box(-3, 28, 8, -2, 28, 8, Bone).Box(1, 28, 8, 2, 28, 8, Bone)
            .Box(-3, 30, 8, 2, 30, 8, Bone)                                                       // ribs
            .Box(-5, 32, 7, -4, 34, 7, DuskVein).Box(3, 21, 6, 3, 24, 6, DuskVein)
            .Box(-2, 31, -10, -2, 35, -10, DuskVein)
            .Box(-7, 21, -6, 6, 22, 6, TeamDark)                                                  // a sash, once it is someone's
            .Box(-11, 35, -4, -6, 38, 3, DuskLeaf).Box(5, 35, -4, 10, 38, 3, DuskLeaf)            // violet moss on the shoulders
            .Box(-10, 29, 2, -10, 34, 2, DuskLeaf).Box(9, 28, 2, 9, 34, 2, DuskLeaf)              // and vines
            .Box(-14, 22, -3, -11, 36, 3, DuskBark).Box(10, 22, -3, 13, 36, 3, DuskBark)          // upper arms
            .Box(-15, 12, -1, -12, 23, 5, DuskBark).Box(11, 12, -1, 14, 23, 5, DuskBark)          // forearms
            .Box(-15, 6, 2, -15, 11, 6, DuskBarkDark).Box(-13, 6, 2, -13, 11, 6, DuskBarkDark)     // claws
            .Box(14, 6, 2, 14, 11, 6, DuskBarkDark).Box(12, 6, 2, 12, 11, 6, DuskBarkDark)
            .Box(-15, 5, 6, -12, 5, 7, Bone).Box(11, 5, 6, 14, 5, 7, Bone)
            .Box(-4, 35, 3, 3, 42, 8, DuskBark)                                                   // hood
            .Box(-3, 36, 8, 2, 42, 11, Bone).Box(-2, 34, 10, 1, 37, 14, Bone)                     // skull and snout
            .Box(-2, 39, 11, -2, 39, 11, DuskVein).Box(1, 39, 11, 1, 39, 11, DuskVein)            // eyes
            .Box(-1, 35, 14, 0, 35, 14, Dark)
            .Box(-3, 43, 6, -3, 46, 6, DuskBarkDark).Box(-7, 46, 5, -4, 47, 5, DuskBarkDark)      // antlers
            .Box(-8, 48, 4, -8, 51, 4, DuskBarkDark).Box(-5, 48, 7, -5, 50, 8, DuskBarkDark)
            .Box(2, 43, 6, 2, 46, 6, DuskBarkDark).Box(3, 46, 5, 6, 47, 5, DuskBarkDark)
            .Box(7, 48, 4, 7, 51, 4, DuskBarkDark).Box(4, 48, 7, 4, 50, 8, DuskBarkDark)
            .Box(-9, 52, 3, -8, 53, 4, DuskLeaf).Box(7, 52, 3, 8, 53, 4, DuskLeaf)
            .Box(-6, 51, 8, -5, 51, 9, DuskLeaf).Box(4, 51, 8, 5, 51, 9, DuskLeaf),
        // A battle priest who healed the dusk tree: the Dusk Staff in hand, a gnarled grey staff crowned with
        // violet leaves round a cyan light, instead of the mace.
        "dusk_staff_bearer" => new Builder().Humanoid().Rank()
            .Box(-2, 13, -3, 1, 14, 1, Cloth)                                            // white hood
            .Box(-2, 6, 1, 1, 9, 1, Cloth).Box(-1, 6, 1, 0, 9, 1, Team).Box(-2, 8, 1, 1, 8, 1, Team) // tabard and cross
            .Box(-2, 6, -2, 1, 9, -2, DuskLeaf)                                          // a violet mantle
            .Box(3, 0, 1, 3, 17, 1, DuskBark).Box(3, 4, 1, 3, 5, 1, DuskVein).Box(3, 10, 1, 3, 11, 1, DuskVein) // a grey staff veined in cyan
            .Box(4, 15, 1, 4, 16, 1, DuskBarkDark).Box(2, 13, 1, 2, 14, 1, DuskBarkDark)
            .Box(1, 18, -1, 5, 21, 3, DuskLeaf)                                          // a violet bloom on top
            .Box(2, 19, -1, 4, 20, 3, DuskVein).Box(1, 19, 0, 5, 20, 2, DuskVein).Box(3, 22, 1, 3, 23, 1, DuskVein), // round a cyan light

        // Siege: a wooden catapult on four wheels, its throwing arm drawn back with a stone in the bucket, its sides
        // in its owner's colour.
        "catapult" => new Builder()
            .Box(-4, 2, -6, -3, 3, 6, Wood).Box(2, 2, -6, 3, 3, 6, Wood)                 // side beams
            .Box(-2, 2, -6, 1, 3, -5, Wood).Box(-2, 2, 5, 1, 3, 6, Wood)                 // cross beams
            .Box(-5, 0, -5, -5, 3, -3, Dark).Box(4, 0, -5, 4, 3, -3, Dark)               // hind wheels
            .Box(-5, 0, 3, -5, 3, 5, Dark).Box(4, 0, 3, 4, 3, 5, Dark)                   // front wheels
            .Box(-5, 1, -4, -5, 2, -4, Iron).Box(4, 1, -4, 4, 2, -4, Iron)               // hubs
            .Box(-5, 1, 4, -5, 2, 4, Iron).Box(4, 1, 4, 4, 2, 4, Iron)
            .Box(-3, 4, 1, -3, 10, 2, Wood).Box(2, 4, 1, 2, 10, 2, Wood)                 // uprights
            .Box(-3, 11, 1, 2, 11, 2, Wood)                                              // the bar the arm strikes
            .Box(-1, 4, -1, 0, 4, 1, Iron)                                               // the twisted rope it pivots on
            .Box(-1, 5, -8, 0, 5, -1, Wood)                                              // the arm, drawn back
            .Box(-2, 5, -10, 1, 6, -8, Leather).Box(-1, 7, -10, 0, 7, -9, Rock)          // the bucket and its stone
            .Box(-4, 4, -5, -4, 5, 4, Team).Box(3, 4, -5, 3, 5, 4, Team)                 // sides in its owner's colour
            .Box(-2, 4, 4, 1, 5, 5, TeamDark),                                           // and a front board

        // Siege: a battering ram, an iron-headed log slung on chains under a pitched roof of hides on four wheels, the
        // ridge and eaves in its owner's colour.
        "battering_ram" => new Builder()
            .Box(-4, 2, -7, -4, 3, 6, Wood).Box(3, 2, -7, 3, 3, 6, Wood)                 // side beams
            .Box(-5, 0, -5, -5, 3, -3, Dark).Box(4, 0, -5, 4, 3, -3, Dark)               // hind wheels
            .Box(-5, 0, 3, -5, 3, 5, Dark).Box(4, 0, 3, 4, 3, 5, Dark)                   // front wheels
            .Box(-5, 1, -4, -5, 2, -4, Iron).Box(4, 1, -4, 4, 2, -4, Iron)               // hubs
            .Box(-5, 1, 4, -5, 2, 4, Iron).Box(4, 1, 4, 4, 2, 4, Iron)
            .Box(-4, 4, -7, -4, 8, -7, Wood).Box(3, 4, -7, 3, 8, -7, Wood)               // corner posts
            .Box(-4, 4, 6, -4, 8, 6, Wood).Box(3, 4, 6, 3, 8, 6, Wood)
            .Box(-5, 9, -8, -4, 9, 7, Hide).Box(-3, 10, -8, -2, 10, 7, Hide)             // the roof of hides
            .Box(1, 10, -8, 2, 10, 7, Hide).Box(3, 9, -8, 4, 9, 7, Hide)
            .Box(-1, 11, -8, 0, 11, 7, Team)                                             // its ridge
            .Box(-5, 8, -8, -5, 8, 7, TeamDark).Box(4, 8, -8, 4, 8, 7, TeamDark)         // and eaves
            .Box(-1, 7, -4, 0, 10, -4, Iron).Box(-1, 7, 3, 0, 10, 3, Iron)               // the chains
            .Box(-1, 5, -9, 0, 6, 6, Wood)                                               // the log
            .Box(-2, 4, 7, 1, 7, 9, Iron),                                               // and its iron head

        // Siege: a siege tower, a tall timber frame on four wheels faced with hides on its sides and back, a ladder up its
        // open front to a fighting platform four blocks up behind a parapet, and a drawbridge hinged at the platform's
        // front edge: drawn up while it rolls ("siege_tower"), let down forward onto the wall once it stands against one
        // ("siege_tower_down", see UnitRenderer). Banners and the parapet's rail in its owner's colour.
        "siege_tower" => SiegeTower(down: false),
        "siege_tower_down" => SiegeTower(down: true),

        // A ship (the harbor concept art's; drawn BoatScale times larger and raised by BoatLift, see Build): a planked hull sitting low in the water with a pointed bow (+Z) and a square
        // stern, a deck those aboard stand on, and two masts with square sails banded in its owner's colour, high
        // enough to clear the heads of those on deck; a pennant at each masthead.
        "ship" => new Builder()
            .Box(-5, -5, -10, 4, -1, 10, Hull)                                           // the hull, under the deck
            .Box(-4, -6, -10, 3, -6, 9, HullDark)                                        // the keel side, mostly under water
            .Box(-4, -5, 11, 3, -1, 12, Hull).Box(-3, -4, 13, 2, -1, 14, Hull)           // the bow narrowing
            .Box(-2, -3, 15, 1, 0, 16, Hull).Box(-1, -1, 17, 0, 1, 18, HullDark)         // to a point and a short bowsprit
            .Box(-1, 1, 19, 0, 1, 21, Wood)
            .Box(-5, -5, -12, 4, 1, -11, HullDark)                                       // the stern, a little raised
            .Box(-4, -1, -10, 3, -1, 12, Deck).Box(-3, -1, 13, 2, -1, 14, Deck)          // the deck
            .Box(-5, 0, -10, -5, 1, 12, Team).Box(4, 0, -10, 4, 1, 12, Team)             // gunwales in its owner's colour
            .Box(-4, 0, 13, -4, 0, 14, TeamDark).Box(3, 0, 13, 3, 0, 14, TeamDark)
            .Box(-1, 0, -12, 0, 6, -12, Wood).Box(-1, 5, -14, 0, 5, -12, Wood)           // the rudder post and tiller
            .Box(-1, 0, -13, 0, 0, -13, Wood)
            .Box(0, 0, 6, 0, 34, 6, Wood).Box(0, 0, -6, 0, 30, -6, Wood)                 // fore and main masts (between the rows of seats)
            .Box(-7, 30, 6, 7, 30, 6, Wood).Box(-7, 18, 6, 7, 18, 6, Wood)               // yards
            .Box(-6, 19, 7, 6, 29, 7, Sailcloth).Box(-6, 23, 7, 6, 24, 7, Team)          // the foresail, banded
            .Box(-7, 26, -6, 7, 26, -6, Wood).Box(-7, 16, -6, 7, 16, -6, Wood)
            .Box(-6, 17, -5, 6, 25, -5, Sailcloth).Box(-6, 20, -5, 6, 21, -5, Team)      // the mainsail, banded
            .Box(0, 35, 6, 0, 35, 9, Team).Box(0, 31, -6, 0, 31, -3, Team)               // pennants
            .Box(-5, -3, 8, -5, -2, 9, Dark).Box(4, -3, 8, 4, -2, 9, Dark),              // hawse holes

        // A fishing boat (the harbor moodboard's boats off the beach): a small open hull with a pointed bow (+Z), one
        // short mast with a square sail banded in its owner's colour, a fisherman at the stern, a net hung over the
        // side and a basket of silver fish amidships.
        "fishing_boat" => new Builder()
            .Box(-3, -4, -6, 2, -1, 6, Hull)                                             // the hull
            .Box(-2, -5, -6, 1, -5, 5, HullDark)                                         // the keel side, under water
            .Box(-2, -4, 7, 1, -1, 8, Hull).Box(-1, -3, 9, 0, 0, 10, Hull)               // the bow narrowing to a stem
            .Box(-3, -4, -8, 2, 0, -7, HullDark)                                         // the stern
            .Box(-2, -2, -6, 1, -2, 8, Deck)                                             // the bottom boards
            .Box(-3, -1, -6, -3, 0, 8, Team).Box(2, -1, -6, 2, 0, 8, Team)               // gunwales in its owner's colour
            .Box(-1, -1, 3, 0, 18, 3, Wood)                                              // the mast
            .Box(-5, 16, 3, 4, 16, 3, Wood).Box(-5, 7, 3, 4, 7, 3, Wood)                 // yards
            .Box(-4, 8, 4, 3, 15, 4, Sailcloth).Box(-4, 11, 4, 3, 12, 4, Team)           // the sail, banded
            .Box(-2, -1, -1, 1, 1, 1, Leather).Box(-1, 2, 0, 0, 2, 0, Steel)              // the basket, fish on top
            .Box(-1, -1, -6, 0, 2, -5, Pants).Box(-1, 3, -6, 0, 6, -5, Cloth)            // the fisherman: legs, smock
            .Box(-1, 7, -6, 0, 8, -5, Skin).Box(-1, 9, -6, 0, 9, -5, Hair)               // head and hat
            .Box(3, -3, -4, 3, 0, 2, Reed).Box(3, -4, -3, 3, -4, 1, Reed),               // the net over the side

        // A schooner (the small half of the two-tier navy): a long, narrow, low hull with a sharp bow (+Z), two raked masts
        // with fore-and-aft sails banded in its owner's colour, a crossbow on a post at the bow, and its cargo, crates
        // and sacks under a cloth, amidships between the seats.
        "schooner" => new Builder()
            .Box(-3, -4, -9, 2, -1, 9, Hull)                                             // the hull, under the deck
            .Box(-2, -5, -9, 1, -5, 8, HullDark)                                         // the keel side, under water
            .Box(-2, -4, 10, 1, -1, 12, Hull).Box(-1, -3, 13, 0, 0, 15, Hull)            // the long sharp bow
            .Box(0, 0, 16, 0, 0, 19, Wood)                                               // the bowsprit
            .Box(-3, -4, -11, 2, 0, -10, HullDark)                                       // the stern
            .Box(-2, -1, -9, 1, -1, 12, Deck)                                            // the deck
            .Box(-3, 0, -9, -3, 0, 11, Team).Box(2, 0, -9, 2, 0, 11, Team)               // gunwales in its owner's colour
            .Box(-1, 0, -11, 0, 4, -11, Wood)                                            // the rudder post
            .Box(0, 0, 5, 0, 26, 5, Wood).Box(0, 0, -5, 0, 30, -5, Wood)                 // fore and main masts
            .Box(0, 6, 6, 0, 24, 13, Sailcloth).Box(0, 14, 6, 0, 15, 13, Team)           // the foresail, fore and aft
            .Box(0, 5, -4, 0, 28, 3, Sailcloth).Box(0, 15, -4, 0, 16, 3, Team)           // the mainsail, fore and aft
            .Box(0, 5, -9, 0, 5, 3, Wood)                                                // the main boom
            .Box(0, 31, -5, 0, 31, -2, Team)                                             // pennant
            .Box(-2, 0, -2, 1, 2, 2, Leather).Box(-2, 3, -2, 1, 3, 2, Sailcloth)         // the cargo under a cloth
            .Box(-1, 0, 11, 0, 3, 11, Wood).Box(-2, 4, 10, 1, 4, 13, Wood)               // the crossbow on its post
            .Box(-3, 4, 12, 2, 4, 12, Steel),                                            // and its bow

        // The pirates' sloop: a schooner's long, low hull tarred black with a red wale, one tall raked mast under a black
        // fore-and-aft sail with a bone-white skull, a black flag at the masthead, a swivel gun on the bow and kegs on deck.
        "pirate_sloop" => new Builder()
            .Box(-3, -4, -9, 2, -1, 9, PirateHull)                                       // the hull, under the deck
            .Box(-2, -5, -9, 1, -5, 8, Dark)                                             // the keel side, under water
            .Box(-2, -4, 10, 1, -1, 12, PirateHull).Box(-1, -3, 13, 0, 0, 14, PirateHull) // the sharp bow
            .Box(0, 0, 15, 0, 1, 18, Wood)                                               // the bowsprit
            .Box(-3, -4, -11, 2, 0, -10, Dark)                                           // the stern
            .Box(-2, -1, -9, 1, -1, 12, Deck)                                            // the deck
            .Box(-3, 0, -9, -3, 0, 11, PirateRed).Box(2, 0, -9, 2, 0, 11, PirateRed)     // the red wale
            .Box(-1, 0, -11, 0, 4, -11, Wood)                                            // the rudder post
            .Box(0, 0, 1, 0, 30, 1, Wood)                                                // the mast
            .Box(0, 5, -9, 0, 28, 0, PirateSail).Box(0, 5, -9, 0, 5, 0, Wood)            // the black mainsail and its boom
            .Box(0, 17, -6, 0, 21, -3, Bone).Box(0, 18, -5, 0, 18, -5, PirateSail)       // the skull on it, its eyes
            .Box(0, 18, -4, 0, 18, -4, PirateSail).Box(0, 15, -7, 0, 15, -2, Bone)       // and crossed bones
            .Box(0, 8, 2, 0, 22, 9, PirateSail)                                          // the black jib
            .Box(0, 28, 0, 0, 30, -4, PirateSail).Box(0, 29, -2, 0, 29, -2, Bone)        // the black flag at the masthead
            .Box(0, 31, 1, 0, 31, 3, Team)                                               // a streamer
            .Box(-1, 0, 10, 0, 2, 10, Wood).Box(-1, 3, 9, 0, 3, 13, Iron)                // the swivel gun on its post
            .Box(-2, 0, -6, -1, 2, -5, Wood).Box(1, 0, 4, 2, 2, 5, Wood),                // kegs

        // A bombard ship: the ship's hull, broader and lower, with one mast and a square sail banded in its owner's
        // colour, and on the foredeck a squat iron bombard on a timber bed, its mouth over the bow.
        "bombard_ship" => new Builder()
            .Box(-6, -5, -10, 5, -1, 10, Hull)                                           // the hull, under the deck
            .Box(-5, -6, -10, 4, -6, 9, HullDark)                                        // the keel side, mostly under water
            .Box(-5, -5, 11, 4, -1, 12, Hull).Box(-4, -4, 13, 3, -1, 14, Hull)           // the bow narrowing
            .Box(-2, -3, 15, 1, 0, 16, Hull)
            .Box(-6, -5, -12, 5, 2, -11, HullDark)                                       // a raised stern castle
            .Box(-5, -1, -10, 4, -1, 12, Deck).Box(-4, -1, 13, 3, -1, 14, Deck)          // the deck
            .Box(-6, 0, -10, -6, 1, 12, Team).Box(5, 0, -10, 5, 1, 12, Team)             // gunwales in its owner's colour
            .Box(-1, 0, -12, 0, 6, -12, Wood).Box(-1, 5, -14, 0, 5, -12, Wood)           // the rudder post and tiller
            .Box(0, 0, -4, 0, 28, -4, Wood)                                              // the mast
            .Box(-8, 26, -4, 8, 26, -4, Wood).Box(-8, 14, -4, 8, 14, -4, Wood)           // yards
            .Box(-7, 15, -3, 7, 25, -3, Sailcloth).Box(-7, 19, -3, 7, 20, -3, Team)      // the sail, banded
            .Box(0, 29, -4, 0, 29, -1, Team)                                             // pennant
            .Box(-3, 0, 3, 2, 1, 10, Wood)                                               // the bombard's bed
            .Box(-2, 2, 4, 1, 4, 13, Iron).Box(-3, 2, 4, 2, 5, 6, Iron)                  // the barrel and its breech
            .Box(-1, 3, 13, 0, 3, 13, Dark),                                             // its mouth

        // Trade with the city-states: a pack mule with saddlebags in its owner's colour (what it carries goes on
        // its back), and the goblins' mercenaries.
        "caravan" => new Builder()
            .Box(-2, 4, -5, 1, 7, 3, Mule)                                               // body
            .Box(-2, 0, -5, -1, 3, -4, Mule).Box(0, 0, -5, 1, 3, -4, Mule)               // hind legs
            .Box(-2, 0, 2, -1, 3, 3, Mule).Box(0, 0, 2, 1, 3, 3, Mule)                   // forelegs
            .Box(-1, 6, 4, 0, 9, 5, Mule).Box(-1, 8, 6, 0, 9, 8, Mule)                   // neck and head
            .Box(-1, 8, 8, 0, 8, 8, Dark)                                                // nose
            .Box(-1, 10, 5, -1, 12, 5, Mule).Box(0, 10, 5, 0, 12, 5, Mule)               // long ears
            .Box(-1, 5, -6, 0, 6, -6, Dark)                                              // tail
            .Box(-2, 8, -3, 1, 8, 1, Leather)                                            // pack saddle
            .Box(-4, 4, -3, -3, 7, 1, TeamDark).Box(2, 4, -3, 3, 7, 1, TeamDark),        // saddlebags
        // A cart for hauling between storage: an ox pulling a plank cart on two big wheels, its sides in
        // its owner's colour.
        "cart" => new Builder()
            .Box(-3, 5, 3, 2, 10, 13, Mule)                                              // the ox's body
            .Box(-3, 0, 3, -2, 4, 4, Mule).Box(1, 0, 3, 2, 4, 4, Mule)                   // hind legs
            .Box(-3, 0, 11, -2, 4, 12, Mule).Box(1, 0, 11, 2, 4, 12, Mule)               // forelegs
            .Box(-1, 8, 14, 0, 11, 16, Mule).Box(-1, 8, 17, 0, 9, 17, Dark)              // head and muzzle
            .Box(-4, 12, 14, -2, 12, 14, Bone).Box(1, 12, 14, 3, 12, 14, Bone)           // horns
            .Box(-4, 11, 10, 3, 11, 10, Wood)                                            // the yoke
            .Box(-4, 6, -2, -4, 6, 3, Wood).Box(3, 6, -2, 3, 6, 3, Wood)                 // the shafts, rising to it
            .Box(-4, 8, 4, -4, 8, 7, Wood).Box(3, 8, 4, 3, 8, 7, Wood)
            .Box(-4, 10, 8, -4, 10, 10, Wood).Box(3, 10, 8, 3, 10, 10, Wood)
            .Box(-4, 5, -16, 3, 5, -3, Wood)                                             // the cart's bed
            .Box(-4, 6, -16, -4, 7, -3, Team).Box(3, 6, -16, 3, 7, -3, Team)             // its sides
            .Box(-4, 6, -16, 3, 7, -16, Wood).Box(-4, 6, -3, 3, 7, -3, Wood)             // front and tail boards
            .Box(-6, 0, -11, -6, 7, -7, Dark).Box(5, 0, -11, 5, 7, -7, Dark)             // the wheels
            .Box(-6, 2, -13, -6, 5, -5, Dark).Box(5, 2, -13, 5, 5, -5, Dark),
        // A pack pony (Handcarts): small and quick, with a mane, panniers on both flanks and a cloth in its owner's colour.
        "pack_pony" => new Builder()
            .Box(-2, 4, -4, 1, 6, 3, Horse)                                              // body
            .Box(-2, 0, -4, -1, 3, -3, Horse).Box(0, 0, -4, 1, 3, -3, Horse)             // hind legs
            .Box(-2, 0, 2, -1, 3, 3, Horse).Box(0, 0, 2, 1, 3, 3, Horse)                 // forelegs
            .Box(-1, 6, 3, 0, 9, 4, Horse).Box(-1, 8, 5, 0, 9, 7, Horse)                 // neck and head
            .Box(-1, 8, 7, 0, 8, 7, Dark)                                                // nose
            .Box(-1, 10, 3, 0, 10, 4, Dark).Box(-1, 7, 2, 0, 9, 2, Dark)                 // mane
            .Box(-1, 3, -5, 0, 5, -5, Dark)                                              // tail
            .Box(-2, 7, -2, 1, 7, 1, Team)                                               // saddle cloth
            .Box(-4, 3, -3, -3, 6, 1, Leather).Box(2, 3, -3, 3, 6, 1, Leather)           // panniers
            .Box(-4, 6, -2, -3, 6, 0, Wood).Box(2, 6, -2, 3, 6, 0, Rock),                // planks and stone in them
        "goblin_cutthroat" => new Builder().Goblin()
            .Box(-2, 11, -2, 1, 11, 1, Dark)                                             // bandana
            .Box(3, 3, 1, 3, 4, 1, Dark).Box(3, 5, 1, 3, 8, 1, Steel)                    // long knife
            .Box(-4, 3, 0, -4, 6, 0, Steel),                                             // and a short one
        "goblin_slinger" => new Builder().Goblin()
            .Box(-2, 11, -2, 1, 12, 1, Leather)                                          // leather cap
            .Box(3, 4, 0, 3, 9, 0, Leather).Box(3, 10, -1, 3, 10, 1, Rock)               // sling and stone
            .Box(-2, 5, 1, -1, 6, 1, Leather),                                           // pouch of stones
        "goblin_bomber" => new Builder().Goblin()
            .Box(-2, 11, -2, 1, 11, 1, Leather).Box(-1, 12, -1, 0, 12, 0, Leather)      // leather cap
            .Box(-3, 4, -4, 2, 10, -2, Wood).Box(-3, 5, -4, 2, 5, -2, Iron)             // the keg on its back, iron hoops
            .Box(-3, 9, -4, 2, 9, -2, Iron).Box(-1, 11, -3, -1, 12, -3, Dark)           // and its fuse
            .Box(-1, 13, -3, -1, 13, -3, Fire)                                          // lit
            .Box(3, 4, 0, 3, 6, 0, Wood).Box(3, 7, 0, 3, 7, 0, Fire),                   // a torch to light it

        "kobold_digger" => new Builder().Kobold()
            .Box(-2, 10, -2, 1, 10, 1, Iron).Box(-1, 11, 0, 0, 11, 0, Lamp)              // helmet with a candle
            .Box(3, 3, 1, 3, 9, 1, Wood).Box(2, 9, 0, 4, 9, 2, Iron)                    // pick
            .Box(-3, 3, -3, 0, 6, -2, Leather).Box(-2, 6, -3, -1, 6, -3, Crystal),      // a sack with a crystal in it
        "kobold_spear" => new Builder().Kobold()
            .Box(3, 1, 1, 3, 12, 1, Wood).Box(3, 13, 1, 3, 14, 1, Steel)                // long spear
            .Box(-4, 3, -1, -4, 7, 2, Hide).Box(-4, 5, 0, -4, 5, 1, Team),              // hide shield

        "merfolk_trident" => new Builder().Merfolk()
            .Box(3, 1, 1, 3, 15, 1, Wood).Box(3, 16, 1, 3, 18, 1, Steel)                // the trident's shaft and middle tine
            .Box(2, 16, 1, 4, 16, 1, Steel).Box(2, 17, 1, 2, 18, 1, Steel).Box(4, 17, 1, 4, 18, 1, Steel) // its side tines
            .Box(-4, 4, -1, -4, 9, 2, Shell).Box(-4, 6, 0, -4, 7, 1, ShellPink)         // a shield of shell
            .Box(-2, 13, -2, 1, 13, 1, Shell),                                          // a shell cap
        "merfolk_harpooner" => new Builder().Merfolk()
            .Box(3, 8, -3, 3, 8, 8, Wood).Box(3, 8, 9, 3, 8, 10, Steel).Box(3, 7, 9, 3, 7, 9, Steel) // a barbed harpoon held ready
            .Box(-4, 5, -1, -3, 7, 1, Hair).Box(-4, 8, 0, -4, 8, 0, Hair)               // a coil of line at its side
            .Box(0, 9, -1, 1, 9, -1, Pearl),                                            // a string of pearls

        "centaur_archer" => new Builder().Centaur(Horse)
            .Box(-4, 11, 4, -4, 17, 4, Wood).Box(-4, 10, 3, -4, 10, 3, Wood).Box(-4, 18, 3, -4, 18, 3, Wood) // short horse bow
            .Box(-3, 12, 3, -3, 12, 3, Leather)                                         // its grip
            .Box(0, 10, -4, 1, 13, -3, Leather).Box(0, 14, -4, 1, 14, -3, Cloth)        // a quiver on its back, fletched
            .Box(-3, 7, -3, 2, 8, 0, TeamDark),                                         // a saddle cloth
        "centaur_lancer" => new Builder().Centaur(PaleHorse)
            .Box(3, 10, 4, 3, 24, 4, Wood).Box(3, 25, 4, 3, 27, 4, Steel)               // long lance
            .Box(-4, 10, 1, -4, 14, 4, Hide).Box(-4, 12, 1, -4, 12, 4, Team)            // hide shield with a stripe
            .Box(-2, 18, 0, 1, 19, 3, Iron)                                             // an iron cap
            .Box(-3, 7, -3, 2, 8, 0, TeamDark),                                         // a saddle cloth

        "troll" => new Builder().Troll()
            .Box(7, 4, 0, 7, 18, 0, Wood).Box(6, 15, -2, 9, 20, 2, Rock)                // a maul of stone on a pole
            .Box(6, 17, -2, 9, 17, 2, Hide)                                            // lashed on
            .Box(-8, 18, -2, -4, 20, 1, Hide).Box(-8, 20, -1, -6, 20, 0, Bone),         // a hide shoulder wrap and a bone

        "ogre_brute" => new Builder().Ogre()
            .Box(7, 3, 2, 8, 16, 3, Wood)                                                // a tree-trunk club
            .Box(6, 16, 1, 9, 23, 4, Wood).Box(6, 19, 1, 9, 19, 4, Leather)             // its knotted head
            .Box(5, 22, 2, 5, 22, 2, Iron).Box(10, 18, 3, 10, 18, 3, Iron),             // and nails in it
        "ogre_hurler" => new Builder().Ogre()
            .Box(-3, 9, 4, 2, 14, 8, Rock).Box(-2, 10, 9, 1, 13, 9, DarkRock)           // a boulder held to its belly
            .Box(-4, 9, -6, 3, 16, -4, Leather)                                         // a sack on its back
            .Box(-3, 16, -6, -1, 18, -4, Rock).Box(1, 16, -6, 2, 17, -5, DarkRock),     // full of more rocks

        // A city-state's banner, at its market: a pole on a stone foot with a flag in its ally's colour.
        // A city-state's totem, drawn over the pole of its totem building a block at a time (see
        // UnitRenderer): carved bands with a stripe of the holder's colour, and on top a goblin head with
        // yellow eyes, a toothy mouth, long ears painted in the holder's colour and bone horns.
        "goblin_totem_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Wood).Box(-5, 3, -5, 4, 4, 4, Team)
            .Box(-5, 1, -5, 4, 1, 4, Leather).Box(-5, 6, -5, 4, 6, 4, Leather),
        "goblin_totem_head" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Wood).Box(-5, 0, -5, 4, 0, 4, Leather)
            .Box(-3, 4, 5, -2, 5, 5, GoblinEye).Box(1, 4, 5, 2, 5, 5, GoblinEye).Box(-1, 3, 5, 0, 4, 5, Leather)   // eyes, nose
            .Box(-3, 1, 5, 2, 2, 5, Dark).Box(-3, 2, 5, -3, 2, 5, Bone).Box(-1, 2, 5, -1, 2, 5, Bone).Box(1, 2, 5, 1, 2, 5, Bone)
            .Box(-3, 4, -6, -2, 5, -6, GoblinEye).Box(1, 4, -6, 2, 5, -6, GoblinEye).Box(-3, 1, -6, 2, 2, -6, Dark)  // the back face
            .Box(-9, 4, -1, -6, 6, 0, Team).Box(-8, 6, -1, -7, 7, 0, TeamDark)                                    // ears
            .Box(5, 4, -1, 8, 6, 0, Team).Box(6, 6, -1, 7, 7, 0, TeamDark)
            .Box(-4, 8, -1, -3, 10, 0, Bone).Box(2, 8, -1, 3, 10, 0, Bone).Box(-4, 11, -1, -4, 11, 0, Bone).Box(3, 11, -1, 3, 11, 0, Bone),

        // The giant spiders' totem at the bottom of their hill caves: a pole wound thick in grey-white silk, a wrapped bundle
        // (some catch) bound to it here and there, and on top a carved spider's head with eight red eyes, fangs and pale
        // egg sacs hung from its jaw.
        "spider_totem_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Wood).Box(-6, 0, -6, 5, 2, 5, Silk).Box(-6, 5, -6, 5, 6, 5, Silk)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(4, 1, -2, 7, 5, 1, Silk).Box(-8, 3, 0, -5, 6, 3, Silk),
        "spider_totem_head" => new Builder()
            .Box(-6, 0, -6, 5, 7, 5, SpiderHair).Box(-6, 0, -6, 5, 1, 5, Silk)
            .Box(-4, 6, -3, 3, 8, 2, SpiderDark).Box(-1, 9, -2, 0, 9, 1, SpiderMark)                              // crown, mark
            .Box(-4, 5, 6, -3, 6, 6, SpiderEye).Box(2, 5, 6, 3, 6, 6, SpiderEye)                                   // eyes
            .Box(-2, 6, 6, -2, 6, 6, SpiderEye).Box(1, 6, 6, 1, 6, 6, SpiderEye)
            .Box(-5, 3, 6, -5, 3, 6, SpiderEye).Box(4, 3, 6, 4, 3, 6, SpiderEye).Box(-1, 4, 6, 0, 4, 6, SpiderEye)
            .Box(-3, -3, 6, -2, 2, 7, SpiderMark).Box(1, -3, 6, 2, 2, 7, SpiderMark)                              // fangs
            .Box(-9, -4, 2, -7, -1, 4, Silk).Box(6, -3, -3, 8, 0, -1, Silk)                                         // egg sacs
            .Box(-4, 5, -7, -3, 6, -7, SpiderEye).Box(2, 5, -7, 3, 6, -7, SpiderEye),                             // the back face

        // The giant hornets' hive: a great grey-tan paper nest wrapped round a dead stump, layered like scales, with a dark
        // way in low on its front and hornets crawling at it; the stump's top pokes out of the domed crown.
        "hornet_hive_band" => new Builder()
            .Box(-7, 0, -7, 6, 7, 6, HivePaper).Box(-8, 1, -6, 7, 6, 5, HivePaper).Box(-6, 1, -8, 5, 6, 7, HivePaper)
            .Box(-8, 3, -6, 7, 3, 5, HivePaperDark).Box(-6, 3, -8, 5, 3, 7, HivePaperDark)
            .Box(-7, 7, -7, 6, 7, 6, HivePaperDark)
            .Box(-2, 1, 8, 1, 4, 8, HornetBlack)                                                 // the way in
            .Box(-4, 5, 8, -3, 5, 8, HornetAmber).Box(3, 2, 8, 4, 2, 8, HornetAmber)             // hornets at it
            .Box(-5, 6, -5, 4, 6, 4, Team),
        "hornet_hive_head" => new Builder()
            .Box(-7, 0, -7, 6, 3, 6, HivePaper).Box(-6, 4, -6, 5, 6, 5, HivePaper).Box(-6, 2, -6, 5, 2, 5, HivePaperDark)
            .Box(-4, 7, -4, 3, 8, 3, HivePaper).Box(-4, 5, -4, 3, 5, 3, HivePaperDark)
            .Box(-1, 9, -1, 0, 12, 0, DeadWood).Box(0, 11, 0, 2, 11, 0, DeadWood)                // the stump's top
            .Box(5, 4, 3, 6, 4, 4, HornetAmber).Box(-6, 1, -3, -6, 1, -2, HornetAmber),

        // The oozes' pool: a ring of slimed stones round a sunken pool of green ooze, with a raised lip of mud and old bones
        // half swallowed in it.
        "ooze_pool_band" => new Builder()
            .Box(-7, 0, -7, 6, 2, 6, Mud).Box(-8, 0, -5, 7, 1, 4, Mud).Box(-5, 0, -8, 4, 1, 7, Mud)
            .Box(-7, 1, 3, -5, 3, 6, Rock).Box(4, 1, -7, 7, 3, -4, Rock).Box(-7, 3, 4, -6, 3, 5, OozeDeep)
            .Box(-5, 2, -5, 4, 2, 4, Team),
        "ooze_pool_head" => new Builder()
            .Box(-7, 0, -7, 6, 1, 6, Mud)
            .Clear(-5, 1, -5, 4, 1, 4).Box(-5, 0, -5, 4, 0, 4, OozeGreen).Box(-3, 1, -2, -2, 1, -1, OozeLight).Box(1, 1, 2, 1, 1, 2, OozeLight)
            .Box(5, 1, -3, 6, 2, 2, Rock).Box(-6, 1, 2, -6, 2, 4, Bone).Box(2, 1, -6, 4, 1, -6, Bone),
        // The rockmaws' pit: a heap of churned earth and broken rock round a dark hole going down into the hill, shed
        // teeth and a cracked shell plate stuck in the rim.
        "maw_pit_band" => new Builder()
            .Box(-7, 0, -7, 6, 5, 6, MawDirt).Box(-8, 0, -5, 7, 3, 4, MawDirt).Box(-5, 0, -8, 4, 3, 7, MawDirt)
            .Box(-7, 2, 3, -5, 5, 6, Rock).Box(4, 1, -7, 7, 4, -4, Rock)                                     // broken rock
            .Box(-5, 4, -5, 4, 4, 4, Team),
        "maw_pit_head" => new Builder()
            .Box(-7, 0, -7, 6, 2, 6, MawDirt).Box(-8, 0, -4, 7, 1, 3, MawDirt)
            .Clear(-4, 1, -4, 3, 2, 3).Box(-4, 0, -4, 3, 0, 3, Dark)                                     // the hole
            .Box(5, 2, -2, 6, 6, 1, MawShell).Box(5, 6, -2, 6, 6, 1, MawShellDark)                         // a shell plate
            .Box(-6, 2, 4, -6, 4, 4, MawTooth).Box(-3, 2, -6, -3, 3, -6, MawTooth).Box(2, 2, 5, 2, 4, 5, MawTooth), // teeth
        // The harpies' eyrie: a crag of grey rock heaped with a nest of sticks and bones, grey feathers caught in it, and
        // on top the nest's rim round a clutch of pale eggs and a harpy skull.
        "harpy_eyrie_band" => new Builder()
            .Box(-6, 0, -6, 5, 7, 5, Rock).Box(-7, 0, -4, 6, 4, 3, DarkRock).Box(-4, 0, -7, 3, 5, 6, Rock)
            .Box(-5, 4, -5, 4, 4, 4, Team)
            .Box(-7, 6, -2, -6, 7, 1, HarpyFeather).Box(5, 2, 2, 6, 3, 4, HarpyFeather),       // feathers caught on the rock
        "harpy_eyrie_head" => new Builder()
            .Box(-7, 0, -7, 6, 2, 6, Wood).Box(-8, 1, -5, 7, 3, 4, Wood).Box(-5, 1, -8, 4, 3, 7, Wood)  // the nest of sticks
            .Clear(-5, 2, -5, 4, 3, 4).Box(-5, 1, -5, 4, 1, 4, HarpyFeatherDark)                         // its hollow, lined with down
            .Box(-2, 2, -2, -1, 3, -1, Bone).Box(1, 2, 0, 2, 3, 1, Bone).Box(-1, 2, 2, 0, 3, 3, Bone)    // a clutch of pale eggs
            .Box(5, 3, -3, 7, 5, -1, Bone).Box(6, 4, -1, 6, 4, -1, Dark)                                // a skull on the rim
            .Box(-8, 3, 3, -6, 4, 5, HarpyFeather).Box(-9, 2, -2, -8, 5, -1, Bone),                     // feathers and bones
        // The gnolls' war totem: a pole of lashed spear shafts hung with flayed hides and strings of bones, ringed by
        // the camp's loot (sacks, a bundle of timber), and on top a hyena's skull with a crest of black mane and red cloth
        // streamers.
        // The skinchangers' hollow: a split old stump hung with skins stretched on bent sticks, a dark hollow at its foot.
        "skin_hollow_band" => new Builder()
            .Box(-5, 0, -5, 4, 6, 4, DeadWood).Clear(-2, 0, 4, 1, 3, 4).Box(-2, 0, 3, 1, 3, 3, Dark)   // the stump and its hollow
            .Box(-7, 1, -2, -6, 6, -2, Wood).Box(-7, 2, -1, -6, 5, 1, SkinWorn)                         // a skin on its frame
            .Box(6, 1, -3, 6, 6, -3, Wood).Box(5, 2, -2, 6, 5, 0, SkinGrey)
            .Box(-5, 5, -5, 4, 5, 4, Team),
        "skin_hollow_head" => new Builder()
            .Box(-5, 0, -5, 4, 3, 4, DeadWood).Box(-4, 4, -4, -1, 7, -1, DeadWood).Box(1, 4, 0, 3, 6, 3, DeadWood) // split top
            .Box(-3, 4, 1, 0, 6, 3, SkinWorn).Box(-2, 5, 3, -2, 5, 3, Dark).Box(-1, 5, 3, -1, 5, 3, Dark)        // a face, empty
            .Box(1, 7, 0, 2, 9, 1, SkinApron),
        "gnoll_camp_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Wood).Box(-6, 1, -6, 5, 5, 5, GnollFur).Box(-6, 2, -6, 5, 2, 5, GnollSpot)
            .Box(-5, 6, -5, 4, 6, 4, Leather).Box(-5, 3, -5, 4, 4, 4, Team)
            .Box(-7, 0, 2, -6, 6, 2, Bone).Box(6, 0, -3, 6, 6, -3, Bone)                                         // strings of bones
            .Box(5, 0, 2, 8, 3, 5, Leather).Box(-9, 0, -6, -6, 2, -3, Leather)                                    // loot sacks
            .Box(-8, 0, 5, -2, 1, 7, Wood),                                                                        // a bundle of timber
        "gnoll_camp_head" => new Builder()
            .Box(-5, 0, -5, 4, 2, 4, Wood).Box(-5, 2, -5, 4, 2, 4, Team)
            .Box(-3, 3, -3, 2, 7, 2, Bone).Box(-2, 3, 3, 1, 5, 7, Bone)                                            // the skull and its muzzle
            .Box(-2, 6, 3, -2, 6, 3, Dark).Box(1, 6, 3, 1, 6, 3, Dark)                                             // eye holes
            .Box(-2, 3, 7, 1, 3, 7, Dark).Box(-1, 3, 6, 0, 3, 6, Bone)                                             // jaw, teeth
            .Box(-4, 7, -1, -3, 9, 0, Bone).Box(2, 7, -1, 3, 9, 0, Bone)                                           // ears of bone
            .Box(-1, 8, -4, 0, 11, 2, GnollMane)                                                                   // the mane crest
            .Box(-6, 1, -2, -6, 6, -2, Fire).Box(5, 1, 1, 5, 5, 1, Fire),                                          // red streamers

        // The bandits' hideout: a lookout platform of lashed poles hung with a green cloak for cover, a rope ladder up its
        // side and a stack of stolen crates and sacks at its foot; on top a lean-to roof of brush and a lantern hooded dark.
        // The warlord's war camp: a thick pole wrapped in hides and lashed with the shields of beaten foes, and on top his
        // red war banner hung from a crossbar, a white skull on it, over a ring of spikes.
        "war_camp_band" => new Builder()
            .Box(-2, 0, -2, 1, 7, 1, Wood).Box(-3, 1, -3, 2, 5, 2, WarHide).Box(-3, 3, -3, 2, 3, 2, Rope)
            .Box(-6, 2, -1, -4, 5, 1, Iron).Box(-6, 3, 0, -6, 4, 0, Steel)                                                    // a beaten foe's shield
            .Box(3, 1, -2, 5, 4, 0, Team).Box(5, 2, -1, 5, 3, -1, Gold)                                                      // another, in its owner's colour
            .Box(-1, 5, 3, 0, 7, 5, Bone)                                                                                     // a skull on a stake
            .Box(-3, 6, -3, 2, 6, 2, Team),
        "war_camp_head" => new Builder()
            .Box(-2, 0, -2, 1, 14, 1, Wood).Box(-7, 13, -1, 6, 13, 0, Wood)                                                   // pole and crossbar
            .Box(-7, 4, 0, 6, 12, 0, WarRed).Box(-7, 3, 0, -6, 3, 0, WarRedDark).Box(5, 2, 0, 6, 3, 0, WarRedDark)            // the banner
            .Box(-2, 8, 1, 1, 10, 1, Bone).Box(-1, 6, 1, 0, 7, 1, Bone).Box(-1, 9, 1, -1, 9, 1, Dark).Box(0, 9, 1, 0, 9, 1, Dark)
            .Box(-2, 8, -1, 1, 10, -1, Bone).Box(-1, 6, -1, 0, 7, -1, Bone)
            .Box(-5, 0, -5, -5, 3, -5, Iron).Box(4, 0, -5, 4, 3, -5, Iron).Box(-5, 0, 4, -5, 3, 4, Iron).Box(4, 0, 4, 4, 3, 4, Iron) // spikes
            .Box(-2, 15, -1, 1, 16, 0, Iron).Box(-1, 17, -1, 0, 18, 0, Iron)                                                   // an iron finial
            .Box(-4, 0, -4, 3, 0, 3, Team),
        "bandit_hideout_band" => new Builder()
            .Box(-5, 0, -5, -4, 7, -4, Wood).Box(3, 0, -5, 4, 7, -4, Wood).Box(-5, 0, 3, -4, 7, 4, Wood).Box(3, 0, 3, 4, 7, 4, Wood) // the poles
            .Box(-5, 2, -5, 4, 2, 4, Rope).Box(-5, 5, -5, 4, 5, 4, Rope)
            .Box(-4, 3, 4, 3, 6, 4, BanditGreen).Box(-4, 3, -5, 3, 6, -5, BanditGreenDark)                                   // cloaks hung for cover
            .Box(-2, 0, 5, -2, 7, 5, Rope).Box(1, 0, 5, 1, 7, 5, Rope).Box(-2, 1, 5, 1, 1, 5, Wood).Box(-2, 4, 5, 1, 4, 5, Wood) // the rope ladder
            .Box(6, 0, -3, 9, 3, 0, Wood).Box(6, 1, -3, 9, 1, 0, Dark).Box(-9, 0, 2, -6, 2, 5, Leather)                       // stolen crates and sacks
            .Box(-3, 3, -3, 2, 4, 2, Team),
        "bandit_hideout_head" => new Builder()
            .Box(-6, 0, -6, 5, 1, 5, Wood).Box(-6, 2, -6, 5, 3, -6, Wood).Box(-6, 2, -6, -6, 3, 5, Wood)                     // the platform and its rail
            .Box(5, 2, -6, 5, 3, 5, Wood).Box(-6, 4, -6, 5, 4, 5, Team)
            .Box(-7, 6, -7, 6, 6, 6, BanditGreenDark).Box(-6, 7, -5, 5, 7, 4, BanditGreen).Box(-4, 8, -3, 3, 8, 2, BanditGreenDark) // a lean-to roof of brush
            .Box(-5, 2, 4, -5, 5, 4, Wood).Box(4, 2, 4, 4, 5, 4, Wood)
            .Box(0, 2, 0, 1, 3, 1, Iron).Box(0, 3, 0, 0, 3, 0, Fire),                                                         // a hooded lantern
        // The pirates' lookout: a post of lashed driftwood hung with a coil of rope, nets and a ship's lantern, kegs and a sea
        // chest round its foot, and on top a crow's nest with a black flag on a pole, a skull on it.
        "pirate_cove_band" => new Builder()
            .Box(-4, 0, -4, 3, 7, 3, DeadWood).Box(-5, 2, -5, 4, 2, 4, Rope).Box(-5, 5, -5, 4, 5, 4, Rope)
            .Box(-4, 3, -4, 3, 4, 3, Team)
            .Box(4, 1, -2, 4, 6, 2, Reed).Box(-5, 3, 1, -5, 5, 3, Reed)                                            // nets hung on it
            .Box(6, 0, 3, 8, 3, 5, Wood).Box(6, 1, 3, 8, 1, 5, Iron).Box(-9, 0, -5, -7, 3, -3, Wood)               // kegs
            .Box(-8, 0, 4, -3, 2, 7, PirateRed).Box(-8, 3, 4, -3, 3, 7, Dark).Box(-6, 1, 8, -5, 1, 8, Gold),       // a sea chest
        "pirate_cove_head" => new Builder()
            .Box(-6, 0, -6, 5, 1, 5, Wood).Box(-6, 2, -6, 5, 4, -6, Wood).Box(-6, 2, 5, 5, 4, 5, Wood)             // the crow's nest
            .Box(-6, 2, -5, -6, 4, 4, Wood).Box(5, 2, -5, 5, 4, 4, Wood).Box(-6, 4, -6, 5, 4, 5, Team)
            .Box(0, 2, 0, 0, 16, 0, DeadWood)                                                                      // the flag's pole
            .Box(1, 9, 0, 9, 15, 0, PirateSail)                                                                    // the black flag
            .Box(4, 11, 0, 6, 13, 0, Bone).Box(4, 12, 0, 4, 12, 0, PirateSail).Box(6, 12, 0, 6, 12, 0, PirateSail) // its skull
            .Box(3, 10, 0, 7, 10, 0, Bone)
            .Box(-2, 5, -2, -2, 7, -2, Iron).Box(-3, 5, -3, -1, 5, -1, Iron).Box(-2, 6, -2, -2, 6, -2, Fire),     // a lantern

        // The merfolk's conch, over its pole of stone: bands crusted with shells and a strap of the holder's colour, and
        // on top a great spiralled conch shell, pale outside and pink in its mouth, hung with pearls.
        "merfolk_conch_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Rock).Box(-5, 0, -5, 4, 0, 4, DarkRock).Box(-5, 7, -5, 4, 7, 4, DarkRock)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(-6, 5, 0, -6, 6, 1, Shell).Box(5, 1, -2, 5, 2, -1, ShellPink)
            .Box(1, 5, 5, 2, 6, 5, Shell),
        "merfolk_conch_head" => new Builder()
            .Box(-5, 0, -5, 4, 2, 4, Rock).Box(-5, 2, -5, 4, 2, 4, Team)                                          // the seat
            .Box(-4, 3, -4, 3, 7, 3, Shell).Box(-3, 8, -3, 2, 10, 2, Shell).Box(-2, 11, -2, 1, 12, 1, Shell)       // the spiralled shell
            .Box(-1, 13, -1, 0, 15, 0, Shell).Box(0, 16, 0, 0, 16, 0, ShellPink)                                  // its tip
            .Box(-4, 5, -4, 3, 5, 3, ShellPink).Box(-3, 9, -3, 2, 9, 2, ShellPink)                                // the spiral's ridges
            .Box(-2, 4, 4, 1, 9, 5, ShellPink).Box(-1, 5, 6, 0, 8, 6, Dark)                                       // its open mouth
            .Box(-6, 1, -1, -6, 3, -1, Pearl).Box(5, 1, 1, 5, 3, 1, Pearl).Box(-1, 1, 5, -1, 2, 5, Pearl),         // pearls hung from it

        // The kobolds' crystal, over its pole of stone: stone bands bound with a strap of the holder's colour, and on
        // top a great violet crystal in a stone cup, with smaller crystals round it.
        "kobold_crystal_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Rock).Box(-5, 0, -5, 4, 0, 4, DarkRock).Box(-5, 7, -5, 4, 7, 4, DarkRock)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(-4, 5, 5, -3, 6, 5, Crystal).Box(2, 1, -6, 3, 2, -6, Crystal),
        "kobold_crystal_head" => new Builder()
            .Box(-5, 0, -5, 4, 2, 4, Rock).Box(-5, 2, -5, 4, 2, 4, Team)                                          // the cup
            .Box(-3, 3, -3, 2, 10, 2, Crystal).Box(-2, 11, -2, 1, 13, 1, Crystal).Box(-1, 14, -1, 0, 15, 0, Glow)  // the great crystal
            .Box(-6, 3, -1, -4, 7, 0, Crystal).Box(3, 3, -2, 5, 6, -1, Crystal)                                    // small ones round it
            .Box(-1, 3, 3, 0, 8, 5, Crystal).Box(0, 3, -6, 1, 5, -4, Crystal),

        // The trolls' standing stone, over its pole of stone: rough grey slabs with moss and a band in the holder's
        // colour, and on top a crude carved troll head, long-nosed and tusked, with a ring of bones hung under it.
        "troll_stone_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Iron).Box(-5, 1, -5, 4, 1, 4, DarkRock).Box(-5, 6, -5, 4, 6, 4, DarkRock)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(-6, 2, 1, -6, 5, 2, Moss).Box(5, 0, -3, 5, 3, -2, Moss),
        "troll_stone_head" => new Builder()
            .Box(-5, 0, -5, 4, 10, 4, Iron).Box(-5, 0, -5, 4, 0, 4, DarkRock)
            .Box(-6, 1, -6, 5, 1, 5, Bone).Box(-6, 0, -6, -6, 0, -6, Bone).Box(5, 0, 5, 5, 0, 5, Bone)              // ring of bones
            .Box(-5, 9, -5, 4, 10, 4, Team)                                                                       // painted crown
            .Box(-4, 7, 5, 3, 8, 5, DarkRock)                                                                     // heavy brow
            .Box(-3, 6, 5, -2, 6, 5, Lamp).Box(1, 6, 5, 2, 6, 5, Lamp)                                            // pale eyes
            .Box(-1, 2, 5, 0, 6, 7, DarkRock).Box(-1, 1, 7, 0, 1, 7, DarkRock)                                    // the long nose
            .Box(-4, 1, 5, -3, 3, 6, Bone).Box(2, 1, 5, 3, 3, 6, Bone)                                            // tusks
            .Box(-3, 11, -2, 2, 11, 1, Moss).Box(-1, 12, -1, 0, 12, 0, Moss),                                     // moss on top

        // The centaurs' standard, over its pole of wood: bands bound with leather and a stripe of the holder's colour, and
        // on top a crossbar hung with long horse tails and a pennant in the holder's colour, under a gilt horseshoe.
        "centaur_standard_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Wood).Box(-5, 1, -5, 4, 1, 4, Leather).Box(-5, 6, -5, 4, 6, 4, Leather)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(-6, 2, 0, -6, 5, 0, Hair).Box(5, 2, -1, 5, 5, -1, Hair),
        "centaur_standard_head" => new Builder()
            .Box(-2, 0, -2, 1, 12, 1, Wood).Box(-2, 0, -2, 1, 0, 1, Leather)                                      // the pole
            .Box(-9, 10, -1, 8, 11, 0, Wood)                                                                      // crossbar
            .Box(-9, 2, -1, -8, 9, 0, Hair).Box(7, 2, -1, 8, 9, 0, Hair).Box(-9, 1, -1, -9, 1, 0, Hair).Box(8, 1, -1, 8, 1, 0, Hair) // horse tails
            .Box(-6, 4, -1, -5, 9, 0, PaleFur).Box(4, 4, -1, 5, 9, 0, PaleFur)
            .Box(-3, 4, 2, 2, 9, 2, Team).Box(-3, 4, 2, 2, 4, 2, TeamDark).Box(-1, 3, 2, 0, 3, 2, TeamDark)        // pennant
            .Box(-3, 13, -1, 2, 13, 0, Gold).Box(-3, 14, -1, -3, 16, 0, Gold).Box(2, 14, -1, 2, 16, 0, Gold),     // gilt horseshoe

        // The ogres' idol, over its pole of stone: rough stone bands with a painted stripe, and on top a broad
        // ogre face with a heavy brow, glaring eyes, an underbite of tusks, a brow band in the holder's colour
        // and a pair of horns.
        "ogre_idol_band" => new Builder()
            .Box(-5, 0, -5, 4, 7, 4, Rock).Box(-5, 2, -5, 4, 2, 4, DarkRock).Box(-5, 5, -5, 4, 5, 4, DarkRock)
            .Box(-5, 3, -5, 4, 4, 4, Team).Box(-6, 0, -1, -6, 7, 0, DarkRock).Box(5, 0, -1, 5, 7, 0, DarkRock),
        "ogre_idol_head" => new Builder()
            .Box(-6, 0, -6, 5, 9, 5, Rock).Box(-6, 0, -6, 5, 0, 5, DarkRock)
            .Box(-6, 7, -6, 5, 8, 5, Team)                                                                        // brow band
            .Box(-5, 6, 6, 4, 6, 6, DarkRock)                                                                     // heavy brow
            .Box(-4, 4, 6, -2, 5, 6, Fire).Box(1, 4, 6, 3, 5, 6, Fire)                                            // glaring eyes
            .Box(-1, 3, 6, 0, 4, 7, DarkRock)                                                                     // nose
            .Box(-4, 1, 6, 3, 1, 6, Dark).Box(-4, 2, 6, -4, 3, 7, Bone).Box(3, 2, 6, 3, 3, 7, Bone)               // mouth and tusks
            .Box(-4, 4, -7, -2, 5, -7, Fire).Box(1, 4, -7, 3, 5, -7, Fire).Box(-4, 1, -7, 3, 1, -7, Dark)         // the back face
            .Box(-9, 8, -1, -7, 9, 0, Bone).Box(-10, 10, -1, -9, 13, 0, Bone)                                     // horns
            .Box(6, 8, -1, 8, 9, 0, Bone).Box(8, 10, -1, 9, 13, 0, Bone),

        "banner" => new Builder()
            .Box(-2, 0, -2, 2, 1, 2, Rock).Box(0, 2, 0, 0, 44, 0, Wood)
            .Box(1, 30, 0, 12, 43, 0, Team).Box(1, 30, 0, 12, 31, 0, TeamDark).Box(1, 42, 0, 12, 43, 0, TeamDark),

        // A lair's den: a mound of rocks two and a half blocks across (so that the pack around it stands
        // clear of it) with a dark way in on the +Z side, and bones.
        "den" => new Builder()
            .Box(-10, 0, -10, 9, 2, 9, DarkRock).Box(-8, 3, -8, 7, 5, 7, Rock)
            .Box(-6, 6, -6, 5, 7, 5, Rock).Box(-4, 8, -4, 3, 9, 3, Rock).Box(-4, 10, -4, 3, 10, -1, Moss)
            .Clear(-3, 0, 2, 2, 4, 10).Box(-3, 0, 1, 2, 4, 1, Dark)                      // the way in
            .Box(4, 0, 11, 7, 0, 11, Cloth).Box(-7, 0, 12, -7, 0, 15, Cloth).Box(-8, 0, 13, -6, 0, 13, Cloth), // bones

        // What a worker carries, on its back: tinted in the colour of the goods (see UnitRenderer.LoadColor).
        "load" => new Builder().Box(-2, 6, -4, 1, 10, -2, Team).Box(-2, 11, -4, 1, 11, -2, TeamDark),
        _ when model.StartsWith("den_", System.StringComparison.Ordinal) => Den(model[4..]),
        _ => null,
    };

    private static readonly Vector3I[] Dirs =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    };

    private static readonly Vector3[][] Quads =
    {
        new Vector3[] { new(1,0,0), new(1,1,0), new(1,1,1), new(1,0,1) },
        new Vector3[] { new(0,0,1), new(0,1,1), new(0,1,0), new(0,0,0) },
        new Vector3[] { new(0,1,0), new(0,1,1), new(1,1,1), new(1,1,0) },
        new Vector3[] { new(0,0,1), new(0,0,0), new(1,0,0), new(1,0,1) },
        new Vector3[] { new(1,0,1), new(1,1,1), new(0,1,1), new(0,0,1) },
        new Vector3[] { new(0,0,0), new(0,1,0), new(1,1,0), new(1,0,0) },
    };

    private static readonly float[] Shade = { 0.85f, 0.85f, 1f, 0.55f, 0.75f, 0.7f };

    private static ArrayMesh Mesh(Builder b, float scale = 1f, int lift = 0)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var colors = new List<Color>();
        var indices = new List<int>();
        foreach (var (p, c) in b.Voxels)
        {
            for (int f = 0; f < 6; f++)
            {
                if (b.Voxels.ContainsKey(p + Dirs[f])) continue;
                int start = verts.Count;
                var shaded = c.A < 0.5f ? new Color(c.R * Shade[f], 0, 0, 0) : new Color(c.R * Shade[f], c.G * Shade[f], c.B * Shade[f], 1);
                foreach (var q in Quads[f])
                {
                    // Voxel coordinates are already centred on x/z, with the feet at y = 0.
                    // A boat is scaled about its middle at the waterline, raised first so its deck clears the water.
                    verts.Add((new Vector3(p.X, p.Y + lift, p.Z) + q) * VoxelSize * scale);
                    normals.Add(new Vector3(Dirs[f].X, Dirs[f].Y, Dirs[f].Z));
                    colors.Add(shaded);
                }
                indices.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // The gargoyle's far-off look (see "gargoyle" above); crouched, it sits two blocks lower on its haunches.
    private static Builder Gargoyle(Color hide, Color dark, Color eye, bool crouched = false)
    {
        int d = crouched ? 2 : 0;
        return new Builder()
            .Box(-3, 0, 0, -2, 0, 2, dark).Box(1, 0, 0, 2, 0, 2, dark)                              // clawed feet
            .Box(-3, 1, -1, -2, 4 - d, 1, hide).Box(1, 1, -1, 2, 4 - d, 1, hide)                    // thick legs
            .Box(-3, 5 - d, -2, 2, 11 - d, 1, hide)                                                 // squat body
            .Box(-1, 3 - d, -4, 0, 5 - d, -3, dark).Box(-1, 2 - d, -5, 0, 2 - d, -5, dark)         // tail and barb
            .Box(-2, 12 - d, -1, 1, 14 - d, 2, hide)                                               // head thrust forward
            .Box(-2, 13 - d, 3, -2, 13 - d, 3, eye).Box(1, 13 - d, 3, 1, 13 - d, 3, eye)           // eyes
            .Box(-3, 15 - d, 0, -3, 15 - d, 1, dark).Box(2, 15 - d, 0, 2, 15 - d, 1, dark)         // horns
            .Box(-4, 6 - d, -1, -4, 11 - d, 1, hide).Box(3, 6 - d, -1, 3, 11 - d, 1, hide)         // arms
            .Box(-6, 7 - d, -3, -5, 15 - d, -2, dark).Box(4, 7 - d, -3, 5, 15 - d, -2, dark)       // stone wings
            .Box(-1, 9 - d, -3, 0, 9 - d, -3, TeamDark);                                           // a mark, once it is someone's
    }
}
