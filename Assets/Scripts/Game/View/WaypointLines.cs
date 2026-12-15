using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Thin lines from each selected unit through its queued orders (green = move, red = attack-move),
    /// so Shift-queued routes are visible. Drawn for at most MaxLines units to keep big selections readable.
    /// </summary>
    public class WaypointLines
    {
        const int MaxLines = 40;
        const float Height = 0.25f;

        readonly List<LineRenderer> pool = new List<LineRenderer>();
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
            root = new GameObject("Waypoint lines").transform;
        }

        public void Draw(SimWorld world, IEnumerable<int> selected)
        {
            int used = 0;
            foreach (int id in selected)
            {
                if (used >= MaxLines) break;
                if (!world.TryGetUnit(id, out var unit) || unit.Orders.Count == 0) continue;

                points.Clear();
                points.Add(Visuals.ToWorld(unit.Position, Height));
                foreach (var order in unit.Orders)
                {
                    if (order.Type == OrderType.Construct || order.Type == OrderType.Attack || order.Type == OrderType.ReturnCargo) break; // no single point to draw to
                    points.Add(Visuals.ToWorld(order.Target, Height));
                }
                if (points.Count < 2) continue;

                var line = Get(used++);
                line.positionCount = points.Count;
                for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i]);
                Color c = unit.Orders[0].Type == OrderType.AttackMove ? attackColor : moveColor;
                c.a = 0.55f;
                line.startColor = c;
                line.endColor = c;
                line.gameObject.SetActive(true);
            }
            for (int i = used; i < pool.Count; i++) pool[i].gameObject.SetActive(false);
        }

        LineRenderer Get(int index)
        {
            while (pool.Count <= index)
            {
                var go = new GameObject("Route");
                go.transform.SetParent(root, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.widthMultiplier = 0.12f;
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.useWorldSpace = true;
                pool.Add(line);
            }
            return pool[index];
        }
    }
}
