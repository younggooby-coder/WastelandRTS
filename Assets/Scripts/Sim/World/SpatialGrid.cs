using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>
    /// Buckets units into 4x4-unit cells each tick so "who is near me?" checks a few cells instead of every unit.
    /// Linked lists in flat arrays: no allocation per tick, and the iteration order depends only on the unit list.
    /// </summary>
    public sealed class SpatialGrid
    {
        public static readonly Fix CellSize = Fix.FromInt(4);

        public readonly int Columns, Rows;
        readonly int[] head;
        int[] next = new int[256];

        public SpatialGrid(Fix worldWidth, Fix worldHeight)
        {
            Columns = (worldWidth / CellSize).FloorToInt() + 1;
            Rows = (worldHeight / CellSize).FloorToInt() + 1;
            head = new int[Columns * Rows];
        }

        /// <summary>Indexes refer to positions in the list passed to Build.</summary>
        public void Build(List<SimUnit> units)
        {
            for (int i = 0; i < head.Length; i++) head[i] = -1;
            if (next.Length < units.Count) next = new int[units.Count * 2];

            for (int i = 0; i < units.Count; i++)
            {
                CellOf(units[i].Position, out int cx, out int cy);
                int c = cy * Columns + cx;
                next[i] = head[c];
                head[c] = i;
            }
        }

        public void CellOf(FixVec2 p, out int cx, out int cy)
        {
            cx = (p.X / CellSize).FloorToInt();
            cy = (p.Y / CellSize).FloorToInt();
            if (cx < 0) cx = 0; else if (cx >= Columns) cx = Columns - 1;
            if (cy < 0) cy = 0; else if (cy >= Rows) cy = Rows - 1;
        }

        /// <summary>First unit index in a cell, or -1. Out-of-range cells are empty.</summary>
        public int First(int cx, int cy) =>
            cx < 0 || cy < 0 || cx >= Columns || cy >= Rows ? -1 : head[cy * Columns + cx];

        public int Next(int index) => next[index];
    }
}
