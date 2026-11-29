using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.Grid
{
    /// <summary>
    /// One allocation-free weighted flood fill (Dial's algorithm / bucket queue, valid because tile
    /// costs are small integers 1..3). The same field powers: movement range highlighting, path
    /// reconstruction, AI "distance to target" queries, treasure placement and spawn fairness.
    /// Reuse one instance per consumer; buffers grow once and are then recycled (zero GC per query,
    /// which matters on Switch where GC spikes are very visible).
    /// </summary>
    public sealed class DistanceField
    {
        public const int Unreached = int.MaxValue;
        private const int MaxEdgeCost = 3;
        private const int BucketCount = MaxEdgeCost + 1;

        private int[] _dist = Array.Empty<int>();
        private int[] _parent = Array.Empty<int>();
        private readonly List<int>[] _buckets;
        private GridMap _map;
        private readonly List<GridPos> _singleSource = new List<GridPos>(1);

        public DistanceField()
        {
            _buckets = new List<int>[BucketCount];
            for (int i = 0; i < BucketCount; i++) _buckets[i] = new List<int>(64);
        }

        /// <param name="isBlocked">Optional extra blocking (occupied tiles). Cache the delegate; do not allocate a lambda per call.</param>
        public void Compute(GridMap map, GridPos source, int maxCost = int.MaxValue - 8, Func<int, bool> isBlocked = null)
        {
            _singleSource.Clear();
            _singleSource.Add(source);
            Compute(map, _singleSource, maxCost, isBlocked);
        }

        public void Compute(GridMap map, IReadOnlyList<GridPos> sources, int maxCost = int.MaxValue - 8, Func<int, bool> isBlocked = null)
        {
            _map = map;
            int n = map.CellCount;
            if (_dist.Length < n)
            {
                _dist = new int[n];
                _parent = new int[n];
            }
            for (int i = 0; i < n; i++) { _dist[i] = Unreached; _parent[i] = -1; }
            for (int b = 0; b < BucketCount; b++) _buckets[b].Clear();

            int pending = 0;
            for (int s = 0; s < sources.Count; s++)
            {
                if (!map.InBounds(sources[s])) continue;
                int idx = map.ToIndex(sources[s]);
                _dist[idx] = 0;
                _buckets[0].Add(idx);
                pending++;
            }

            int current = 0;
            while (pending > 0)
            {
                List<int> bucket = _buckets[current % BucketCount];
                for (int b = 0; b < bucket.Count; b++)
                {
                    int idx = bucket[b];
                    pending--;
                    if (_dist[idx] != current) continue; // stale entry
                    GridPos p = map.FromIndex(idx);
                    for (int d = 0; d < 4; d++)
                    {
                        GridPos np = p + GridPos.Directions4[d];
                        if (!map.InBounds(np)) continue;
                        int ni = map.ToIndex(np);
                        int cost = GridMap.MoveCost(map.Get(ni));
                        if (cost <= 0) continue;
                        if (isBlocked != null && isBlocked(ni)) continue;
                        int nd = current + cost;
                        if (nd > maxCost || nd >= _dist[ni]) continue;
                        _dist[ni] = nd;
                        _parent[ni] = idx;
                        _buckets[nd % BucketCount].Add(ni);
                        pending++;
                    }
                }
                bucket.Clear();
                current++;
            }
        }

        public int DistanceTo(GridPos p) => _map != null && _map.InBounds(p) ? _dist[_map.ToIndex(p)] : Unreached;
        public bool IsReachable(GridPos p) => DistanceTo(p) != Unreached;

        /// <summary>Fills <paramref name="results"/> with every reached cell (excluding sources if requested).</summary>
        public void CollectReachable(List<GridPos> results, bool includeSources = false)
        {
            results.Clear();
            for (int i = 0; i < _map.CellCount; i++)
            {
                int d = _dist[i];
                if (d == Unreached || (!includeSources && d == 0)) continue;
                results.Add(_map.FromIndex(i));
            }
        }

        /// <summary>Copies raw distances (Unreached = int.MaxValue) for callers that need several fields at once.</summary>
        public void CopyDistances(int[] destination) => Array.Copy(_dist, destination, _map.CellCount);

        /// <summary>Path from the nearest source to <paramref name="target"/>, inclusive of both ends.</summary>
        public bool TryGetPath(GridPos target, List<GridPos> path)
        {
            path.Clear();
            if (!IsReachable(target)) return false;
            int idx = _map.ToIndex(target);
            while (idx != -1)
            {
                path.Add(_map.FromIndex(idx));
                idx = _parent[idx];
            }
            path.Reverse();
            return true;
        }
    }
}
