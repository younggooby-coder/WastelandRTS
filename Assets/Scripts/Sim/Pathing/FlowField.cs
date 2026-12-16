using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>
    /// Distance-to-goal for every tile of the map, built once per goal and shared by every unit heading there.
    /// A unit just steps to whichever neighbouring tile is closer to the goal, so 200 units cost one search,
    /// not 200. Integer costs only: 10 for a straight step, 14 for a diagonal. Diagonals may not cut a
    /// blocked corner, so units never squeeze between two ruins that touch at a corner.
    /// </summary>
    public sealed class FlowField
    {
        public const int Unreachable = int.MaxValue;
        public const int StraightCost = 10;
        public const int DiagonalCost = 14;

        // Neighbour order is fixed: it decides ties, so it must never change between machines.
        internal static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        internal static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        public readonly int GoalX, GoalY;   // the first goal tile
        readonly MapGrid map;
        readonly int[] cost;
        readonly List<int> goals;
        readonly int player;   // whose units use it (other players' gates block them), or MapGrid.AnyPlayer

        /// <summary>Last tick this field was asked for (cache bookkeeping only, never affects the game).</summary>
        internal int LastUsed;

        public FlowField(MapGrid map, int goalX, int goalY, int player = MapGrid.AnyPlayer) : this(map, new List<int> { goalY * map.Width + goalX }, player) { }

        /// <summary>
        /// A field toward the nearest of several goal tiles (tile indexes, y * width + x). Used to reach
        /// "anywhere beside this building": every open tile around it is a goal.
        /// </summary>
        public FlowField(MapGrid map, List<int> goalTiles, int player = MapGrid.AnyPlayer)
        {
            this.map = map;
            this.player = player;
            goals = goalTiles;
            GoalX = goalTiles.Count > 0 ? goalTiles[0] % map.Width : 0;
            GoalY = goalTiles.Count > 0 ? goalTiles[0] / map.Width : 0;
            cost = new int[map.Width * map.Height];
            Build();
        }

        void Build()
        {
            for (int i = 0; i < cost.Length; i++) cost[i] = Unreachable;

            int w = map.Width;
            var heap = new MinHeap();
            foreach (int goal in goals)
            {
                if (map.IsBlockedFor(player, goal % w, goal / w) || cost[goal] == 0) continue;
                cost[goal] = 0;
                heap.Push(0, goal);
            }

            while (heap.Count > 0)
            {
                heap.Pop(out int c, out int index);
                if (c > cost[index]) continue; // stale entry
                int x = index % w, y = index / w;

                for (int d = 0; d < 8; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (!map.CanStepFor(player, x, y, d)) continue;
                    int n = ny * w + nx;
                    int nc = c + (d < 4 ? StraightCost : DiagonalCost);
                    if (nc < cost[n])
                    {
                        cost[n] = nc;
                        heap.Push(nc, n);
                    }
                }
            }
        }

        public int Cost(int x, int y) => map.InBounds(x, y) ? cost[y * map.Width + x] : Unreachable;

        public bool Reaches(int x, int y) => Cost(x, y) != Unreachable;

        /// <summary>The neighbouring tile one step closer to the goal. False at the goal or where it can't be reached.</summary>
        public bool TryGetNext(int x, int y, out int nextX, out int nextY)
        {
            nextX = x;
            nextY = y;
            int best = Cost(x, y);
            bool found = false;
            for (int d = 0; d < 8; d++)
            {
                if (!map.CanStepFor(player, x, y, d)) continue;
                int c = cost[(y + DY[d]) * map.Width + x + DX[d]];
                if (c < best)
                {
                    best = c;
                    nextX = x + DX[d];
                    nextY = y + DY[d];
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Binary min-heap of (cost, tile index); ties broken by index so the order is fixed.</summary>
        sealed class MinHeap
        {
            readonly List<long> items = new List<long>();
            public int Count => items.Count;

            public void Push(int c, int index)
            {
                items.Add(((long)c << 20) | (uint)index);
                int i = items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (items[parent] <= items[i]) break;
                    long t = items[parent]; items[parent] = items[i]; items[i] = t;
                    i = parent;
                }
            }

            public void Pop(out int c, out int index)
            {
                long top = items[0];
                c = (int)(top >> 20);
                index = (int)(top & 0xFFFFF);

                int last = items.Count - 1;
                items[0] = items[last];
                items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, smallest = i;
                    if (l < items.Count && items[l] < items[smallest]) smallest = l;
                    if (r < items.Count && items[r] < items[smallest]) smallest = r;
                    if (smallest == i) break;
                    long t = items[smallest]; items[smallest] = items[i]; items[i] = t;
                    i = smallest;
                }
            }
        }
    }
}
