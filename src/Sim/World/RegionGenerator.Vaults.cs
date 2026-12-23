using System;
using System.Collections.Generic;

namespace Rts.Sim.World;

public static partial class RegionGenerator
{
    /// <summary>Sealed vaults in the deep caves for each 512 by 512 blocks (4 on the default map); none on a map with no deep caves.</summary>
    public const int VaultsPer512 = 2;

    /// <summary>Half the width of a vault's walls, as a ruin's (<see cref="RuinHalf"/>): searching reaches the same way.</summary>
    public const int VaultHalf = RuinHalf;

    /// <summary>Layers of a vault's walls over its floor.</summary>
    public const int VaultWall = 4;

    /// <summary>Least distance between two vaults (blocks on a 512 map, scaled with the map), and from a vault to a start.</summary>
    private const int VaultGap = 150, VaultStartGap = 110;

    private sealed partial class Builder
    {
        // --- Deep vaults ----------------------------------------------------------------------------

        /// <summary>
        /// Sealed vaults (<see cref="VaultsPer512"/> for every 512 by 512 blocks): the halls an older people cut in the
        /// deep caves' lower level and shut their treasure in. Each stands in a lower chamber, not a monsters' nest's
        /// (see <see cref="DeepNestEvery"/>) nor the one the dark power sleeps in (the lower chamber nearest the middle
        /// of the map, see <see cref="AwakeningSystem"/>), at least <see cref="VaultStartGap"/> from every start and
        /// <see cref="VaultGap"/> from each other; the fairest first (as near the furthest start as the nearest, so no
        /// side has one on its doorstep), ties to the earlier chamber. The last thing made, from a random stream of its own,
        /// so the rest of the map is as it was.
        /// </summary>
        private void PlaceVaults()
        {
            if (_upperDeeps == 0) return;
            var rng = new DeterministicRandom(_seed ^ 0x7A017EDUL);
            int want = Math.Max(1, (int)((long)VaultsPer512 * _sx * _sz / (512 * 512)));
            var deeps = _map.Deeps;
            // The dark power's chamber: as AwakeningSystem picks it (the lower level is under a quarter of the map's height).
            int heart = -1;
            long heartD = long.MaxValue;
            for (int k = 0; k < deeps.Count; k++)
            {
                var d = deeps[k];
                long score = (long)(d.X - _sx / 2) * (d.X - _sx / 2) + (long)(d.Z - _sz / 2) * (d.Z - _sz / 2) + (d.Y > _sy / 4 ? 1L << 40 : 0);
                if (score < heartD) (heartD, heart) = (score, k);
            }
            int startGap = Sx(VaultStartGap), gap = Sx(VaultGap);
            var ranked = new List<(int Score, int K)>();
            for (int k = _upperDeeps; k < deeps.Count; k++)
            {
                if (k % DeepNestEvery == 0 || k == heart) continue;
                var (x, _, z) = deeps[k];
                if (heart >= 0 && Math.Abs(x - deeps[heart].X) + Math.Abs(z - deeps[heart].Z) < gap / 2) continue;
                int near = int.MaxValue, far = 0;
                foreach (var s in _map.Starts)
                {
                    int d = IntMath.Distance(s.X, s.Z, x, z);
                    near = Math.Min(near, d);
                    far = Math.Max(far, d);
                }
                if (_map.Starts.Count > 0 && near < startGap) continue;
                ranked.Add((_map.Starts.Count > 1 ? far - near : 0, k));
            }
            ranked.Sort((a, b) => a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.K.CompareTo(b.K));
            foreach (var (_, k) in ranked)
            {
                if (_map.Vaults.Count == want) break;
                var n = deeps[k];
                bool apart = true;
                foreach (var v in _map.Vaults)
                    if (IntMath.Distance(v.X, v.Z, n.X, n.Z) < gap) apart = false;
                if (!apart) continue;
                int floor = n.Y - 2;
                if (!VaultFits(n.X, floor, n.Z)) continue;
                BuildVault(n.X, floor, n.Z, rng);
                _map.Vaults.Add((n.X, floor - 1, n.Z));
            }
        }

        /// <summary>Room for a vault with its floor at <paramref name="floor"/>: in the map, the deep rock's roof well over it.</summary>
        private bool VaultFits(int cx, int floor, int cz)
        {
            int r = VaultHalf + 2;
            if (cx - r < 4 || cz - r < 4 || cx + r >= _sx - 4 || cz + r >= _sz - 4 || floor < 4) return false;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
                if (floor + VaultWall + 3 > _height[Idx(cx + dx, cz + dz)] - DeepRoof) return false;
            return true;
        }

        /// <summary>
        /// A vault: a level apron of rock cut round it (any spikes, giant mushrooms and pools there gone); a floor of
        /// stone brick; walls of stone brick <see cref="VaultWall"/> high on a square <see cref="VaultHalf"/> from the
        /// middle, with one doorway three wide; a crystal lamp on each corner and on four pillars inside; an altar of gold
        /// ore against the wall facing the door; fallen stone here and there. And the rock of the chamber round it richly
        /// veined with gold and crystal (see <see cref="VaultVeins"/>).
        /// </summary>
        private void BuildVault(int cx, int floor, int cz, DeterministicRandom rng)
        {
            int r = VaultHalf, apron = VaultHalf + 2;
            for (int dz = -apron; dz <= apron; dz++)
            for (int dx = -apron; dx <= apron; dx++)
            {
                int x = cx + dx, z = cz + dz;
                bool inside = Math.Max(Math.Abs(dx), Math.Abs(dz)) <= r;
                for (int y = floor - 3; y < floor - 1; y++)
                    if (_w.Get(x, y, z) is BlockType.Air or BlockType.Water or BlockType.Lava) _w.Set(x, y, z, BlockType.Stone);
                _w.Set(x, floor - 1, z, inside ? BlockType.StoneBrick : BlockType.Stone);
                for (int y = floor; y <= floor + VaultWall + 1; y++)
                    if (_w.Get(x, y, z) != BlockType.Bedrock) _w.Set(x, y, z, BlockType.Air);
                // What is left of a giant mushroom over the apron goes too, up to the cave's roof.
                for (int y = floor + VaultWall + 2; y < _sy - 1; y++)
                {
                    var b = _w.Get(x, y, z);
                    if (b is BlockType.MushroomStem or BlockType.MushroomCap) _w.Set(x, y, z, BlockType.Air);
                    else if (b != BlockType.Air) break;
                }
            }
            int door = rng.Range(0, 4);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = cx + dx, z = cz + dz;
                uint h = DeterministicRandom.Hash(x, z, _seed + 77);
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) < r)
                {
                    // Four pillars, each with a crystal lamp on top, and fallen stone off the middle.
                    if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2)
                    {
                        for (int y = floor; y < floor + VaultWall - 1; y++) _w.Set(x, y, z, BlockType.StoneBrick);
                        _w.Set(x, floor + VaultWall - 1, z, BlockType.Crystal);
                    }
                    else if (Math.Max(Math.Abs(dx), Math.Abs(dz)) >= 2 && h % 9 == 0) _w.Set(x, floor, z, BlockType.StoneRubble);
                    continue;
                }
                int side = dz == -r ? 0 : dx == r ? 1 : dz == r ? 2 : 3;
                bool corner = Math.Abs(dx) == r && Math.Abs(dz) == r;
                if (!corner && side == door && Math.Abs(side % 2 == 0 ? dx : dz) <= 1) continue; // the doorway
                for (int y = floor; y < floor + VaultWall; y++) _w.Set(x, y, z, BlockType.StoneBrick);
                if (corner) _w.Set(x, floor + VaultWall, z, BlockType.Crystal);
            }
            // The altar: three blocks of gold ore against the wall across from the door.
            var (ax, az) = door switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
            for (int k = -1; k <= 1; k++)
            {
                int x = cx + ax * (r - 1) + (az != 0 ? k : 0), z = cz + az * (r - 1) + (ax != 0 ? k : 0);
                _w.Set(x, floor, z, BlockType.GoldOre);
            }
            VaultVeins(cx, floor, cz);
        }

        /// <summary>Columns round a vault within which the chamber's rock is richly veined.</summary>
        private const int VaultVeinReach = 16;

        /// <summary>
        /// The rock round a vault (within <see cref="VaultVeinReach"/>): stone facing the open cave from the floor up to
        /// ten layers over it is gold ore one time in five and crystal one time in five (the floor itself one time in
        /// twenty each), so the vault's chamber is worth mining once its guardians are beaten.
        /// </summary>
        private void VaultVeins(int cx, int floor, int cz)
        {
            int reach = VaultVeinReach;
            for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                if (dx * dx + dz * dz > reach * reach || Math.Max(Math.Abs(dx), Math.Abs(dz)) <= VaultHalf + 2) continue;
                int x = cx + dx, z = cz + dz;
                if (x < 1 || z < 1 || x >= _sx - 1 || z >= _sz - 1) continue;
                for (int y = Math.Max(1, floor - 1); y <= floor + 10 && y < _sy - 1; y++)
                {
                    if (_w.Get(x, y, z) != BlockType.Stone) continue;
                    if (_w.Get(x + 1, y, z) != BlockType.Air && _w.Get(x - 1, y, z) != BlockType.Air && _w.Get(x, y + 1, z) != BlockType.Air
                        && _w.Get(x, y - 1, z) != BlockType.Air && _w.Get(x, y, z + 1) != BlockType.Air && _w.Get(x, y, z - 1) != BlockType.Air) continue;
                    int p = Noise.Permille(x, y, z, _seed ^ 0x6A17UL);
                    int each = y < floor ? 50 : 200; // the floor walked on more sparingly, so the chamber still reads as a cave
                    if (p < each) _w.Set(x, y, z, BlockType.GoldOre);
                    else if (p < each * 2) _w.Set(x, y, z, BlockType.Crystal);
                }
            }
        }
    }
}
