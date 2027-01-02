using System;
using System.Collections;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// A set of walk graph nodes kept as one bit a node, and the nodes in it in the order they came: what a
/// <see cref="HashSet{T}"/> of them does for the searches that add, look up and clear a thousand at a time, without
/// hashing. Walked, it gives the nodes in the order they were added. Clearing it clears only the bits it set.
/// </summary>
public sealed class NodeSet : IEnumerable<int>
{
    private ulong[] _bits = new ulong[64];
    private readonly List<int> _nodes = new();

    public int Count => _nodes.Count;

    /// <summary>Adds node <paramref name="n"/> (0 or more); false if it was in already.</summary>
    public bool Add(int n)
    {
        int word = n >> 6;
        if (word >= _bits.Length) Array.Resize(ref _bits, Math.Max(word + 1, _bits.Length * 2));
        ulong bit = 1UL << n;
        if ((_bits[word] & bit) != 0) return false;
        _bits[word] |= bit;
        _nodes.Add(n);
        return true;
    }

    public bool Contains(int n)
    {
        int word = n >> 6;
        return n >= 0 && word < _bits.Length && (_bits[word] & (1UL << n)) != 0;
    }

    public void Clear()
    {
        foreach (int n in _nodes) _bits[n >> 6] = 0;
        _nodes.Clear();
    }

    public List<int>.Enumerator GetEnumerator() => _nodes.GetEnumerator();
    IEnumerator<int> IEnumerable<int>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
