using System;

namespace Rts.Sim.Units;

/// <summary>
/// A queue of distinct 64-bit keys that always hands back the smallest first: a binary heap of the keys
/// themselves. The searches that use it fold what they rank by and the node together into one key, so no two keys are
/// equal and the order keys come out in is the same whatever the heap (the same as a
/// <see cref="System.Collections.Generic.PriorityQueue{TElement, TPriority}"/> of them gives), only several times
/// quicker: a search for the nearest place a unit can get to takes 40,000 of them at a time.
/// </summary>
public sealed class KeyHeap
{
    private long[] _keys = new long[256];

    /// <summary>How many keys are waiting.</summary>
    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Push(long key)
    {
        if (Count == _keys.Length) Array.Resize(ref _keys, _keys.Length * 2);
        var keys = _keys;
        int at = Count++;
        while (at > 0)
        {
            int up = (at - 1) >> 1;
            long parent = keys[up];
            if (parent <= key) break;
            keys[at] = parent;
            at = up;
        }
        keys[at] = key;
    }

    /// <summary>Takes the smallest key out. There must be one.</summary>
    public long Pop()
    {
        var keys = _keys;
        long top = keys[0];
        int n = --Count;
        if (n == 0) return top;
        long last = keys[n];
        int at = 0;
        while (true)
        {
            int child = 2 * at + 1;
            if (child >= n) break;
            long c = keys[child];
            if (child + 1 < n && keys[child + 1] < c) c = keys[++child];
            if (last <= c) break;
            keys[at] = c;
            at = child;
        }
        keys[at] = last;
        return top;
    }
}
