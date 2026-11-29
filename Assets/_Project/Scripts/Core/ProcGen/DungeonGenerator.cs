using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.ProcGen
{
    [Serializable]
    public struct RectI
    {
        public int X, Y, W, H;
        public RectI(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public GridPos Center => new GridPos(X + W / 2, Y + H / 2);
        public bool Contains(GridPos p) => p.X >= X && p.Y >= Y && p.X < X + W && p.Y < Y + H;
        public bool Overlaps(RectI o, int margin) =>
            X - margin < o.X + o.W && X + W + margin > o.X && Y - margin < o.Y + o.H && Y + H + margin > o.Y;
    }

    [Serializable]
    public sealed class DungeonSettings
    {
        public int Width = 44, Height = 44;
        public int RoomsMin = 9, RoomsMax = 14;
        public int RoomSizeMin = 4, RoomSizeMax = 8;
        public float ExtraLoopChance = 0.2f;   // loops create flanking routes and chase escapes
        public float TerrainChance = 0.35f;    // per room: rubble/water/high-ground patch
        public int Players = 4;
        public int Relics = 3;
        public int Chests = 8;
        public int HiddenCaches = 2;           // Scan/Dig reveals; this is where eggs live
        public int EventTiles = 4;
        public int EnemyBudget = 12;
        public int Depth = 1;
        public int MinSpawnDistanceFromStart = 6;
        public float FairnessThreshold = 0.8f; // competitive maps reject anything below this
        public int MaxAttempts = 24;

        /// <summary>
        /// Map size scales with seats. Tuned with the BalanceSimulation harness: card movement averages
        /// ~7 tiles/turn, so a relic should sit ~15–25 path tiles from a start for a 12–20 round match.
        /// </summary>
        public static DungeonSettings ForPlayers(int players, int depth = 1)
        {
            int size = 24 + 2 * players;              // 28 / 32 / 36
            return new DungeonSettings
            {
                Width = size, Height = size, Players = players, Depth = depth,
                RoomsMin = 6 + players / 2, RoomsMax = 9 + players / 2,
                RoomSizeMin = 4, RoomSizeMax = 7,
                Chests = 4 + players, EnemyBudget = 8 + 2 * depth,
                MinSpawnDistanceFromStart = 5
            };
        }
    }

    public enum SpawnTier : byte { Grunt = 1, Brute = 3, Elite = 5 }

    public struct SpawnPoint { public GridPos Position; public SpawnTier Tier; public bool GuardsRelic; }
    public struct ChestPoint { public GridPos Position; public int Tier; }

    public sealed class DungeonResult
    {
        public GridMap Map;
        public ulong Seed;
        public int Attempts;
        public float Fairness;
        public readonly List<RectI> Rooms = new List<RectI>();
        public readonly List<GridPos> Starts = new List<GridPos>();
        public GridPos Exit;
        public readonly List<GridPos> Relics = new List<GridPos>();
        public readonly List<ChestPoint> Chests = new List<ChestPoint>();
        public readonly List<GridPos> HiddenCaches = new List<GridPos>();
        public readonly List<GridPos> Events = new List<GridPos>();
        public readonly List<SpawnPoint> Spawns = new List<SpawnPoint>();
    }

    /// <summary>
    /// Rooms-and-corridors generator with a fairness pass. Pipeline:
    ///  1. scatter rooms (rejection sampling)        5. relics: far from everyone, equally far from each start
    ///  2. connect: MST + extra loops                6. fairness score; reroll the attempt if below threshold
    ///  3. carve L-corridors, sprinkle terrain       7. chests tiered by depth, hidden caches, event tiles
    ///  4. exit near centre, starts on a ring         8. enemy budget spending, then a connectivity validation
    /// Deterministic: same seed + settings = same dungeon on every platform (shareable "seed codes").
    /// </summary>
    public sealed class DungeonGenerator
    {
        private readonly DistanceField _field = new DistanceField();
        private readonly List<int[]> _startFields = new List<int[]>();
        private int _activeStarts; // _startFields is reused across generations; only the first N are valid

        public DungeonResult Generate(ulong seed, DungeonSettings s)
        {
            var master = new GameRandom(seed);
            DungeonResult best = null;
            for (int attempt = 1; attempt <= s.MaxAttempts; attempt++)
            {
                GameRandom rng = master.Fork((ulong)attempt);
                DungeonResult r = TryGenerate(rng, s);
                if (r == null) continue;
                r.Seed = seed;
                r.Attempts = attempt;
                if (best == null || r.Fairness > best.Fairness) best = r;
                if (r.Fairness >= s.FairnessThreshold) return r;
            }
            return best; // fall back to the fairest attempt rather than failing a run
        }

        private DungeonResult TryGenerate(GameRandom rng, DungeonSettings s)
        {
            var r = new DungeonResult { Map = new GridMap(s.Width, s.Height) };
            PlaceRooms(rng, s, r);
            if (r.Rooms.Count < Math.Max(4, s.Players + 1)) return null;
            ConnectRooms(rng, s, r);
            AddTerrain(rng, s, r);

            // Exit: the room nearest the map centre, so every start has a comparable trip home.
            var centre = new GridPos(s.Width / 2, s.Height / 2);
            int exitRoom = 0;
            for (int i = 1; i < r.Rooms.Count; i++)
                if (r.Rooms[i].Center.Manhattan(centre) < r.Rooms[exitRoom].Center.Manhattan(centre)) exitRoom = i;
            r.Exit = r.Rooms[exitRoom].Center;
            r.Map.Set(r.Exit, TileType.Exit);

            if (!PlaceStarts(rng, s, r, exitRoom)) return null;
            BuildStartFields(r);
            if (!PlaceRelics(s, r, exitRoom)) return null;
            r.Fairness = ComputeFairness(r);
            PlaceChestsAndSecrets(rng, s, r, exitRoom);
            SpendEnemyBudget(rng, s, r);
            return Validate(r) ? r : null;
        }

        private static void PlaceRooms(GameRandom rng, DungeonSettings s, DungeonResult r)
        {
            int target = rng.Range(s.RoomsMin, s.RoomsMax + 1);
            for (int tries = 0; tries < target * 30 && r.Rooms.Count < target; tries++)
            {
                int w = rng.Range(s.RoomSizeMin, s.RoomSizeMax + 1);
                int h = rng.Range(s.RoomSizeMin, s.RoomSizeMax + 1);
                var rect = new RectI(rng.Range(1, s.Width - w - 1), rng.Range(1, s.Height - h - 1), w, h);
                bool ok = true;
                for (int i = 0; i < r.Rooms.Count && ok; i++) ok = !rect.Overlaps(r.Rooms[i], 2);
                if (!ok) continue;
                r.Rooms.Add(rect);
                for (int y = rect.Y; y < rect.Y + h; y++)
                    for (int x = rect.X; x < rect.X + w; x++)
                        r.Map.Set(new GridPos(x, y), TileType.Floor);
            }
        }

        private static void ConnectRooms(GameRandom rng, DungeonSettings s, DungeonResult r)
        {
            int n = r.Rooms.Count;
            var inTree = new bool[n];
            inTree[0] = true;
            // Prim's MST on Manhattan distance between room centres (n ≤ ~16, O(n³) is trivially cheap).
            for (int added = 1; added < n; added++)
            {
                int bestA = -1, bestB = -1, bestD = int.MaxValue;
                for (int a = 0; a < n; a++)
                {
                    if (!inTree[a]) continue;
                    for (int b = 0; b < n; b++)
                    {
                        if (inTree[b]) continue;
                        int d = r.Rooms[a].Center.Manhattan(r.Rooms[b].Center);
                        if (d < bestD) { bestD = d; bestA = a; bestB = b; }
                    }
                }
                inTree[bestB] = true;
                Carve(rng, r.Map, r.Rooms[bestA].Center, r.Rooms[bestB].Center);
            }
            // Loops: connect some rooms to their nearest non-adjacent neighbour.
            for (int a = 0; a < n; a++)
            {
                if (!rng.Chance(s.ExtraLoopChance)) continue;
                int b = rng.Range(0, n);
                if (b != a) Carve(rng, r.Map, r.Rooms[a].Center, r.Rooms[b].Center);
            }
        }

        private static void Carve(GameRandom rng, GridMap map, GridPos a, GridPos b)
        {
            bool horizontalFirst = rng.Chance(0.5f);
            GridPos corner = horizontalFirst ? new GridPos(b.X, a.Y) : new GridPos(a.X, b.Y);
            CarveLine(map, a, corner);
            CarveLine(map, corner, b);
        }

        private static void CarveLine(GridMap map, GridPos from, GridPos to)
        {
            int dx = Math.Sign(to.X - from.X), dy = Math.Sign(to.Y - from.Y);
            GridPos p = from;
            while (true)
            {
                if (map.Get(p) == TileType.Wall) map.Set(p, TileType.Floor);
                if (p == to) break;
                p = new GridPos(p.X + dx, p.Y + dy);
            }
        }

        private static void AddTerrain(GameRandom rng, DungeonSettings s, DungeonResult r)
        {
            foreach (RectI room in r.Rooms)
            {
                if (!rng.Chance(s.TerrainChance)) continue;
                int roll = rng.Range(0, 3);
                TileType t = roll == 0 ? TileType.Rubble : roll == 1 ? TileType.Water : TileType.HighGround;
                // Small patch away from the room centre so corridors stay open.
                int px = room.X + rng.Range(0, Math.Max(1, room.W - 2));
                int py = room.Y + rng.Range(0, Math.Max(1, room.H - 2));
                for (int y = py; y < py + 2; y++)
                    for (int x = px; x < px + 2; x++)
                    {
                        var p = new GridPos(x, y);
                        if (room.Contains(p) && p != room.Center) r.Map.Set(p, t);
                    }
            }
        }

        private bool PlaceStarts(GameRandom rng, DungeonSettings s, DungeonResult r, int exitRoom)
        {
            _field.Compute(r.Map, r.Exit);
            // Candidate rooms sorted by distance from exit (descending); take a band of similar distances.
            var order = new List<int>();
            for (int i = 0; i < r.Rooms.Count; i++) if (i != exitRoom && _field.IsReachable(r.Rooms[i].Center)) order.Add(i);
            if (order.Count == 0) return false;
            order.Sort((a, b) => _field.DistanceTo(r.Rooms[b].Center).CompareTo(_field.DistanceTo(r.Rooms[a].Center)));

            // Spread players across rooms; if fewer rooms than players, pack extra starts into the same rooms.
            for (int p = 0; p < s.Players; p++)
            {
                RectI room = r.Rooms[order[p % Math.Min(order.Count, Math.Max(2, s.Players))]];
                GridPos pos = room.Center;
                for (int tries = 0; tries < 20 && (r.Starts.Contains(pos) || r.Map.Get(pos) != TileType.Floor); tries++)
                    pos = new GridPos(room.X + rng.Range(0, room.W), room.Y + rng.Range(0, room.H));
                if (r.Starts.Contains(pos)) return false;
                r.Starts.Add(pos);
            }
            // Rooms were picked farthest-first; shuffle so no seat is systematically handed the worst start.
            rng.Shuffle(r.Starts);
            return true;
        }

        private void BuildStartFields(DungeonResult r)
        {
            while (_startFields.Count < r.Starts.Count) _startFields.Add(null);
            _activeStarts = r.Starts.Count;
            for (int i = 0; i < r.Starts.Count; i++)
            {
                if (_startFields[i] == null || _startFields[i].Length < r.Map.CellCount) _startFields[i] = new int[r.Map.CellCount];
                _field.Compute(r.Map, r.Starts[i]);
                _field.CopyDistances(_startFields[i]);
            }
        }

        private bool PlaceRelics(DungeonSettings s, DungeonResult r, int exitRoom)
        {
            var used = new HashSet<int>();
            for (int k = 0; k < s.Relics; k++)
            {
                int bestRoom = -1;
                float bestScore = float.MinValue;
                GridPos bestPos = default;
                for (int i = 0; i < r.Rooms.Count; i++)
                {
                    if (i == exitRoom || used.Contains(i)) continue;
                    GridPos c = r.Rooms[i].Center;
                    if (r.Starts.Contains(c)) continue;
                    int idx = r.Map.ToIndex(c);
                    int min = int.MaxValue, max = 0;
                    for (int p = 0; p < r.Starts.Count; p++)
                    {
                        int d = _startFields[p][idx];
                        if (d == DistanceField.Unreached) { min = -1; break; }
                        min = Math.Min(min, d);
                        max = Math.Max(max, d);
                    }
                    if (min <= 0) continue;
                    // Far from the closest player, and similar distance for everyone.
                    float score = min - (max - min) * 1.5f;
                    if (score > bestScore) { bestScore = score; bestRoom = i; bestPos = c; }
                }
                if (bestRoom < 0) return false;
                used.Add(bestRoom);
                r.Relics.Add(bestPos);
            }
            return true;
        }

        /// <summary>min/max over players of (sum of distances to every relic + distance from relics to exit).</summary>
        private float ComputeFairness(DungeonResult r)
        {
            if (r.Starts.Count < 2) return 1f;
            float min = float.MaxValue, max = 0f;
            for (int p = 0; p < r.Starts.Count; p++)
            {
                float total = 0f;
                foreach (GridPos relic in r.Relics) total += _startFields[p][r.Map.ToIndex(relic)];
                total += _startFields[p][r.Map.ToIndex(r.Exit)] * 0.5f;
                min = Math.Min(min, total);
                max = Math.Max(max, total);
            }
            return max <= 0f ? 1f : min / max;
        }

        private void PlaceChestsAndSecrets(GameRandom rng, DungeonSettings s, DungeonResult r, int exitRoom)
        {
            int maxDist = 1;
            for (int i = 0; i < r.Map.CellCount; i++)
            {
                int d = NearestStartDistance(i);
                if (d != DistanceField.Unreached) maxDist = Math.Max(maxDist, d);
            }

            var taken = new HashSet<GridPos>(r.Starts) { r.Exit };
            foreach (GridPos rel in r.Relics) taken.Add(rel);

            GridPos RandomFloorInRoom(RectI room)
            {
                for (int t = 0; t < 12; t++)
                {
                    var p = new GridPos(room.X + rng.Range(0, room.W), room.Y + rng.Range(0, room.H));
                    if (!taken.Contains(p) && r.Map.IsWalkable(p)) return p;
                }
                return new GridPos(-1, -1);
            }

            for (int c = 0; c < s.Chests; c++)
            {
                GridPos p = RandomFloorInRoom(r.Rooms[rng.Range(0, r.Rooms.Count)]);
                if (p.X < 0) continue;
                taken.Add(p);
                int d = NearestStartDistance(r.Map.ToIndex(p));
                int tier = 1 + Math.Min(2, d * 3 / (maxDist + 1)); // 1..3, deeper = richer
                r.Chests.Add(new ChestPoint { Position = p, Tier = tier });
            }
            for (int h = 0; h < s.HiddenCaches; h++)
            {
                // Secrets prefer dead-end-ish rooms far from starts.
                int roomIdx = rng.Range(0, r.Rooms.Count);
                if (roomIdx == exitRoom) roomIdx = (roomIdx + 1) % r.Rooms.Count;
                GridPos p = RandomFloorInRoom(r.Rooms[roomIdx]);
                if (p.X < 0) continue;
                taken.Add(p);
                r.HiddenCaches.Add(p);
            }
            for (int e = 0; e < s.EventTiles; e++)
            {
                GridPos p = RandomFloorInRoom(r.Rooms[rng.Range(0, r.Rooms.Count)]);
                if (p.X < 0) continue;
                taken.Add(p);
                r.Events.Add(p);
            }
        }

        private void SpendEnemyBudget(GameRandom rng, DungeonSettings s, DungeonResult r)
        {
            float scale = (1f + 0.25f * (s.Depth - 1)) * (0.6f + 0.1f * s.Players);
            int budget = (int)Math.Round(s.EnemyBudget * scale);
            var occupied = new HashSet<GridPos>(r.Starts) { r.Exit };
            int guard = 0;

            // Each relic gets one guardian first: the most valuable things should be the most contested.
            foreach (GridPos relic in r.Relics)
            {
                if (budget < (int)SpawnTier.Brute) break;
                GridPos p = FirstFreeNeighbour(r.Map, relic, occupied);
                if (p.X < 0) continue;
                occupied.Add(p);
                r.Spawns.Add(new SpawnPoint { Position = p, Tier = SpawnTier.Brute, GuardsRelic = true });
                budget -= (int)SpawnTier.Brute;
            }

            while (budget > 0 && guard++ < 200)
            {
                RectI room = r.Rooms[rng.Range(0, r.Rooms.Count)];
                var p = new GridPos(room.X + rng.Range(0, room.W), room.Y + rng.Range(0, room.H));
                if (occupied.Contains(p) || !r.Map.IsWalkable(p)) continue;
                if (NearestStartDistance(r.Map.ToIndex(p)) < s.MinSpawnDistanceFromStart) continue;
                SpawnTier tier = budget >= 5 && rng.Chance(0.15f + 0.05f * s.Depth) ? SpawnTier.Elite
                               : budget >= 3 && rng.Chance(0.3f) ? SpawnTier.Brute : SpawnTier.Grunt;
                occupied.Add(p);
                r.Spawns.Add(new SpawnPoint { Position = p, Tier = tier });
                budget -= (int)tier;
            }
        }

        /// <summary>
        /// Guardian tile next to a relic that is NOT a chokepoint: it must have ≥ 3 walkable neighbours, so a parked
        /// guardian can never seal a 1-wide doorway (found by the Rivalry evaluation: a sealed room froze whole matches).
        /// </summary>
        private static GridPos FirstFreeNeighbour(GridMap map, GridPos p, HashSet<GridPos> occupied)
        {
            GridPos best = new GridPos(-1, -1);
            int bestOpen = 2;
            for (int d = 0; d < 4; d++)
            {
                GridPos n = p + GridPos.Directions4[d];
                if (!map.IsWalkable(n) || occupied.Contains(n)) continue;
                int open = 0;
                for (int k = 0; k < 4; k++) if (map.IsWalkable(n + GridPos.Directions4[k])) open++;
                if (open > bestOpen) { bestOpen = open; best = n; }
            }
            return best;
        }

        private int NearestStartDistance(int index)
        {
            int min = DistanceField.Unreached;
            for (int p = 0; p < _activeStarts; p++) min = Math.Min(min, _startFields[p][index]);
            return min;
        }

        private bool Validate(DungeonResult r)
        {
            _field.Compute(r.Map, r.Exit);
            foreach (GridPos p in r.Starts) if (!_field.IsReachable(p)) return false;
            foreach (GridPos p in r.Relics) if (!_field.IsReachable(p)) return false;
            return true;
        }
    }
}
