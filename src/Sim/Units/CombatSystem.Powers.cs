namespace Rts.Sim.Units;

/// <summary>What faction powers (<see cref="PowerSystem"/>) do through the fighting: the Beast-King's roar putting units to flight.</summary>
public sealed partial class CombatSystem
{
    /// <summary>Unit i loses heart and breaks and runs at once (the Beast-King's roar).</summary>
    internal void Terrify(int i)
    {
        if ((uint)i >= (uint)U.Count || U.Hp[i] <= 0) return;
        U.Morale[i] = 0;
        if (U.Rout[i] == 0) StartRout(i);
    }
}
