using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Where the selected units are headed, the way modern RTS games show it: a small ring on the ground at each
    /// unit's own end spot (its place in the formation), green for a move, red for an attack-move. Lines from the unit
    /// through its queued waypoints appear only while Shift is held (when you're queuing orders), with a smaller
    /// ring at each waypoint - so routes no longer streak across hills and ruins the rest of the time.
    /// Drawn for at most MaxUnits units to keep big selections readable.
    /// </summary>
    public class WaypointLines
    {
        const int MaxUnits = 40;
        const float Height = 0.25f;
        const int RingSegments = 20;

        readonly List<LineRenderer> linePool = new List<LineRenderer>();
        readonly List<LineRenderer> ringPool = new List<LineRenderer>();
        readonly List<Vector3> points = new List<Vector3>();
        readonly Color moveColor, attackColor;
        readonly Material material;
        readonly Transform root;

        public WaypointLines(Color moveColor, Color attackColor)
        {
            this.moveColor = moveColor;
            this.attackColor = attackColor;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader);
            root = new GameObject("Waypoint markers").transform;
        }

        /// <param name="showLines">Shift held: also draw the routes through queued waypoints.</param>
        public void Draw(SimWorld world, IEnumerable<int> selected, bool showLines = false)
        {
            int lines = 0, rings = 0, units = 0;
            foreach (int id in selected)
            {
                if (units >= MaxUnits) break;
                if (!world.TryGetUnit(id, out var unit) || unit.Orders.Count == 0) continue;

                points.Clear();
                points.Add(Ground(unit.Position));
                foreach (var order in unit.Orders)
                {
                    if (order.Type == OrderType.Construct || order.Type == OrderType.Attack || order.Type == OrderType.ReturnCargo ||
                        order.Type == OrderType.Gather || order.Type == OrderType.Repair) break; // no single point to mark
                    points.Add(Ground(order.Target));
                }
                if (points.Count < 2) continue;
                units++;

                Color c = unit.Orders[0].Type == OrderType.AttackMove ? attackColor : moveColor;
                float radius = Mathf.Max(0.45f, unit.Type.Radius.ToFloat() * 0.9f);

                // The end spot always; the waypoints on the way only while queuing.
                Ring(rings++, points[points.Count - 1], radius, WithAlpha(c, 0.8f));
                if (!showLines) continue;
                for (int i = 1; i < points.Count - 1; i++) Ring(rings++, points[i], radius * 0.6f, WithAlpha(c, 0.6f));

                var line = Get(linePool, lines++, false);
                line.widthMultiplier = 0.1f;
                line.positionCount = points.Count;
                for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i] + Vector3.up * Height);
                line.startColor = line.endColor = WithAlpha(c, 0.45f);
                line.gameObject.SetActive(true);
            }
            for (int i = lines; i < linePool.Count; i++) if (linePool[i].gameObject.activeSelf) linePool[i].gameObject.SetActive(false);
            for (int i = rings; i < ringPool.Count; i++) if (ringPool[i].gameObject.activeSelf) ringPool[i].gameObject.SetActive(false);
        }

        static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        /// <summary>A point on the ground (raised on mesas and ramps).</summary>
        static Vector3 Ground(FixVec2 p)
        {
            var w = Visuals.ToWorld(p);
            return new Vector3(w.x, TerrainShape.HeightAt(w.x, w.z), w.z);
        }

        void Ring(int index, Vector3 at, float radius, Color color)
        {
            var ring = Get(ringPool, index, true);
            ring.widthMultiplier = 0.09f;
            ring.positionCount = RingSegments;
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                float x = at.x + Mathf.Cos(a) * radius, z = at.z + Mathf.Sin(a) * radius;
                ring.SetPosition(i, new Vector3(x, TerrainShape.HeightAt(x, z) + 0.12f, z));
            }
            ring.startColor = ring.endColor = color;
            ring.gameObject.SetActive(true);
        }

        LineRenderer Get(List<LineRenderer> pool, int index, bool loop)
        {
            while (pool.Count <= index)
            {
                var go = new GameObject(loop ? "End spot" : "Route");
                go.transform.SetParent(root, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.loop = loop;
                line.numCapVertices = loop ? 0 : 2;
                line.alignment = LineAlignment.View;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.useWorldSpace = true;
                pool.Add(line);
            }
            return pool[index];
        }
    }
}
