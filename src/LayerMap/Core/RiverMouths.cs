using BtlCore.Front;

namespace LayerMap.Core;

public static class RiverMouths
{
    public const byte TerrainId = 49;
    internal readonly record struct Mouth(byte Variant, sbyte Dx, sbyte Dy);
    readonly record struct Outlet(int Water, byte Facing, int River);

    internal static (Mouth?[] ByHost, int Unplaced) Place(int cols, int rows,
        int[] riverEdges, Func<int, bool> isWater, CancellationToken cancel)
    {
        var byHost = new Mouth?[riverEdges.Length];
        var outlets = new List<Outlet>();
        var owners = new Dictionary<int, int>();
        var overflow = new List<int>();
        for (int water = 0; water < byHost.Length; water++)
        {
            if (water % cols == 0) cancel.ThrowIfCancellationRequested();
            if (!isWater(water)) continue;
            for (byte facing = 0; facing < 6; facing++)
            {
                int river = BattleHexGrid.NeighborIndex(cols, rows, water, facing);
                int towardsWater = (facing + 3) % 6;
                if (river < 0 || isWater(river) || (riverEdges[river] & (1 << towardsWater)) == 0) continue;
                int index = outlets.Count;
                outlets.Add(new Outlet(water, facing, river));
                if (owners.TryAdd(water, index)) byHost[water] = new Mouth(facing, 0, 0);
                else overflow.Add(index);
            }
        }
        if (overflow.Count == 0) return (byHost, 0);

        // A tile has one lower decoration slot. Original maps also store a second
        // mouth on a neighbour, with its art translated back to the water tile.
        int[][] candidates = outlets.Select(o =>
        {
            var nearby = Enumerable.Range(0, 6)
                .Select(d => BattleHexGrid.NeighborIndex(cols, rows, o.Water, d))
                .Where(i => i >= 0 && i != o.River);
            return nearby.OrderBy(i => isWater(i)).Prepend(o.River).Prepend(o.Water).ToArray();
        }).ToArray();
        var assigned = Enumerable.Repeat(-1, outlets.Count).ToArray();
        foreach (var (host, index) in owners) assigned[index] = host;
        var visited = new int[outlets.Count];
        var previous = new int[outlets.Count];
        var queue = new Queue<int>();
        int search = 0, unplaced = 0;
        bool TryAssign(int outlet, bool keepCentered)
        {
            // Find the shortest chain of reassignments to a free slot. This
            // keeps an earlier outlet attached even if a later one needs its host.
            search++;
            queue.Clear();
            queue.Enqueue(outlet);
            visited[outlet] = search;
            previous[outlet] = -1;
            while (queue.TryDequeue(out int next))
            {
                cancel.ThrowIfCancellationRequested();
                foreach (int host in candidates[next])
                {
                    if (owners.TryGetValue(host, out int other))
                    {
                        if (visited[other] == search || (keepCentered && outlets[other].Water == host)) continue;
                        visited[other] = search;
                        previous[other] = next;
                        queue.Enqueue(other);
                        continue;
                    }
                    int free = host;
                    for (int current = next; current >= 0; current = previous[current])
                    {
                        owners[free] = current;
                        int old = assigned[current];
                        assigned[current] = free;
                        free = old;
                    }
                    return true;
                }
            }
            return false;
        }
        foreach (int outlet in overflow)
            if (!TryAssign(outlet, keepCentered: true) && !TryAssign(outlet, keepCentered: false)) unplaced++;
        foreach (var (host, index) in owners)
        {
            var outlet = outlets[index];
            BattleHexGrid.CellCenter(host % cols, host / cols, out int hx, out int hy);
            BattleHexGrid.CellCenter(outlet.Water % cols, outlet.Water / cols, out int wx, out int wy);
            byHost[host] = new Mouth(outlet.Facing, checked((sbyte)(wx - hx)), checked((sbyte)(wy - hy)));
        }
        return (byHost, unplaced);
    }
}
