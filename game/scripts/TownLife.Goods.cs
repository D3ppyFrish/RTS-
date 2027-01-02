using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Goods piled outside busy workshops and storehouses (see <see cref="TownLife"/>): a smelter's ore, coal and
/// ingots, a sawmill's logs and planks, a mason's stone and cut blocks, a storehouse's most plentiful goods, each in a
/// heap beside the building that grows with its stock (a piece for every few, four at most, and a second heap stacked
/// on the first). A workshop shows its own stock; a storehouse shows its share of all the town keeps (its hall's too,
/// shared between its storehouses), so a rich town's yards are full. What is drawn is a look only.
/// </summary>
public partial class TownLife
{
    public int GoodsShown { get; private set; }

    /// <summary>The open cells beside each building where its heaps go, best first, made again when the town changes.</summary>
    private readonly Dictionary<int, (long Key, List<int> Cells)> _heapCells = new();
    private readonly List<(Good Good, int Amount)> _stocked = new();
    private readonly int[] _townStock = new int[Goods.Count];

    private void DrawGoods(TownLifeLevel level)
    {
        float bs = ChunkMesher.BlockSize;
        int shown = 0;
        int most = level == TownLifeLevel.Full ? 3 : 1;
        foreach (var t in _towns)
        {
            Array.Clear(_townStock);
            int stores = 0;
            foreach (var p in t.Places)
                if (_sim.Buildings.Get(p.Building) is { Active: true, Def.Storage: true } sb)
                {
                    for (int g = 0; g < Goods.Count; g++) _townStock[g] += sb.Stock[g];
                    if (p.Kind == PlaceKind.Store) stores++;
                }
            foreach (var p in t.Places)
            {
                if (p.Kind is not (PlaceKind.Workshop or PlaceKind.Store)) continue;
                if (_sim.Buildings.Get(p.Building) is not { Active: true } b) continue;
                if (!_fog.Sees((p.X0 + p.X1) / 2, (p.Z0 + p.Z1) / 2)) continue;
                _stocked.Clear();
                foreach (var g in Goods.All)
                {
                    int amount = p.Kind == PlaceKind.Store ? _townStock[(int)g] / Math.Max(1, stores) : b.Stock[(int)g];
                    if (amount > 0) _stocked.Add((g, amount));
                }
                if (_stocked.Count == 0) continue;
                _stocked.Sort((a, c) => c.Amount != a.Amount ? c.Amount.CompareTo(a.Amount) : a.Good.CompareTo(c.Good));
                var cells = HeapCells(t, p);
                // A town keeps hundreds: a piece for every 40. A workshop's few inputs and outputs: one for every 2.
                int per = p.Kind == PlaceKind.Store ? 40 : 2;
                for (int j = 0; j < Math.Min(most, Math.Min(_stocked.Count, cells.Count)); j++)
                {
                    var (good, amount) = _stocked[j];
                    int pieces = Math.Clamp((amount + per - 1) / per, 1, 7);
                    var (cx, cz) = CentreOf(t, cells[j]);
                    float y = t.H[cells[j]];
                    string model = PieceModel(good);
                    uint h = (uint)(p.Building * 2654435761u) ^ (uint)j * 40503u;
                    float turn = (h & 1023) / 1023f * Mathf.Tau;
                    for (int k = 0; k < pieces; k++)
                    {
                        // Four on the ground in a square, then three on top of them.
                        float ox = (k < 4 ? ((k & 1) - 0.5f) * 0.46f : ((k - 4) - 1f) * 0.24f) * PieceScale * 0.75f;
                        float oz = (k < 4 ? ((k >> 1) - 0.5f) * 0.46f : 0f) * PieceScale * 0.75f;
                        float up = k < 4 ? 0f : 0.2f * PieceScale;
                        float c = MathF.Cos(turn), s = MathF.Sin(turn);
                        var at = new Vector3((cx + ox * c + oz * s) * bs, (y + up) * bs, (cz - ox * s + oz * c) * bs);
                        _units.Extras.Add(new UnitRenderer.Extra(model, at, turn + k * 0.4f, Colors.White, default, 0));
                        shown++;
                    }
                }
            }
        }
        GoodsShown = shown;
    }

    private List<int> HeapCells(Town t, in Place p)
    {
        if (_heapCells.TryGetValue(p.Building, out var known) && known.Key == t.Key) return known.Cells;
        var list = new List<(int Cell, float Score)>();
        for (int z = p.Z0 - 1; z <= p.Z1 + 1; z++)
            for (int x = p.X0 - 1; x <= p.X1 + 1; x++)
            {
                if (x >= p.X0 && x <= p.X1 && z >= p.Z0 && z <= p.Z1) continue;
                if (_benches.TryGetValue(p.Building, out var bench) && bench.Found && Math.Abs(x - bench.X) <= 1 && Math.Abs(z - bench.Z) <= 1) continue; // somebody works here
                bool corner = (x < p.X0 || x > p.X1) && (z < p.Z0 || z > p.Z1);
                if (corner || Cell(t, x, z) is not int c || !Open(t, c)) continue;
                // Against the wall away from the middle of town, out of the way of the door.
                float score = -((x - t.CX) * (x - t.CX) + (z - t.CZ) * (z - t.CZ)) + (((uint)(x * 73856093) ^ (uint)(z * 19349663)) & 7);
                list.Add((c, score));
            }
        list.Sort((a, b) => a.Score.CompareTo(b.Score));
        var cells = new List<int>();
        foreach (var (c, _) in list)
        {
            // Heaps a cell apart, so they read as heaps.
            bool near = false;
            foreach (int o in cells)
                if (Math.Abs(o % N - c % N) <= 1 && Math.Abs(o / N - c / N) <= 1) near = true;
            if (!near) cells.Add(c);
            if (cells.Count == 3) break;
        }
        _heapCells[p.Building] = (t.Key, cells);
        return cells;
    }
}
