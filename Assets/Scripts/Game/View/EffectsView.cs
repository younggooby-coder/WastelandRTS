using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Combat effects, read from the simulation's recent shots and deaths: a brief tracer for every shot and a
    /// burst of flying debris where something is destroyed. Only what the local player can see is shown.
    /// Purely visual; nothing here affects the game.
    /// </summary>
    public class EffectsView : MonoBehaviour
    {
        public SimDriver driver;

        const float TracerSeconds = 0.12f;
        const float BurstSeconds = 0.9f;

        class Tracer { public LineRenderer Line; public float Age; }
        class Burst { public Transform Root; public List<Transform> Pieces = new List<Transform>(); public List<Vector3> Velocity = new List<Vector3>(); public float Age; }

        readonly List<Tracer> tracers = new List<Tracer>();
        readonly List<Burst> bursts = new List<Burst>();
        Material tracerMaterial;
        int lastShotTick = -1, lastDeathTick = -1;
        SimWorld seenWorld;

        static readonly Color[] Muzzle = { new Color(0.55f, 0.95f, 1f), new Color(1f, 0.75f, 0.35f) };

        void Start()
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            tracerMaterial = new Material(shader);
        }

        void LateUpdate()
        {
            var world = driver.World;
            if (world == null) return;
            if (world != seenWorld)
            {
                seenWorld = world;
                lastShotTick = lastDeathTick = world.Tick - 1;
            }
            int me = driver.LocalPlayer;

            int newestShot = lastShotTick;
            foreach (var shot in world.RecentShots)
            {
                if (shot.Tick <= lastShotTick) continue;
                if (shot.Tick > newestShot) newestShot = shot.Tick;
                if (!world.IsVisible(me, shot.From) && !world.IsVisible(me, shot.To) && world.Setup.Scenario == Scenario.Sandbox) continue;
                SpawnTracer(Visuals.ToWorld(shot.From, 1.1f), Visuals.ToWorld(shot.To, 0.8f), Muzzle[Mathf.Clamp(shot.Owner, 0, 1)]);
            }
            lastShotTick = newestShot;

            int newestDeath = lastDeathTick;
            foreach (var death in world.RecentDeaths)
            {
                if (death.Tick <= lastDeathTick) continue;
                if (death.Tick > newestDeath) newestDeath = death.Tick;
                if (!world.IsVisible(me, death.Position) && world.Setup.Scenario == Scenario.Sandbox) continue;
                SpawnBurst(Visuals.ToWorld(death.Position), death.WasBuilding ? death.Size : death.Size == 0 ? 0 : 1);
            }
            lastDeathTick = newestDeath;

            Animate();
        }

        void SpawnTracer(Vector3 from, Vector3 to, Color color)
        {
            Tracer t = tracers.Find(x => !x.Line.gameObject.activeSelf);
            if (t == null)
            {
                var go = new GameObject("Tracer");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = tracerMaterial;
                line.positionCount = 2;
                line.widthMultiplier = 0.12f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                t = new Tracer { Line = line };
                tracers.Add(t);
            }
            t.Age = 0f;
            t.Line.SetPosition(0, from);
            t.Line.SetPosition(1, to);
            t.Line.startColor = color;
            t.Line.endColor = new Color(color.r, color.g, color.b, 0.2f);
            t.Line.gameObject.SetActive(true);
        }

        /// <summary>size: 0 = a pipe, 1 = a unit, otherwise a building's size in tiles.</summary>
        void SpawnBurst(Vector3 at, int size)
        {
            var b = new Burst { Root = new GameObject("Debris").transform };
            b.Root.SetParent(transform, false);
            b.Root.position = at;
            int count = size == 0 ? 4 : size == 1 ? 8 : 10 + size * 4;
            float spread = size <= 1 ? 1f : size * 1.2f;
            for (int i = 0; i < count; i++)
            {
                float s = Random.Range(0.15f, 0.45f) * (size > 1 ? 1.8f : 1f);
                var color = i % 3 == 0 ? new Color(1f, 0.55f, 0.15f) : new Color(0.25f, 0.23f, 0.2f);
                var piece = Visuals.Shape(PrimitiveType.Cube, b.Root, "Piece", new Vector3(0f, 0.6f, 0f), Vector3.one * s, color).transform;
                b.Pieces.Add(piece);
                b.Velocity.Add(new Vector3(Random.Range(-1f, 1f) * spread * 3f, Random.Range(3f, 7f), Random.Range(-1f, 1f) * spread * 3f));
            }
            bursts.Add(b);
        }

        void Animate()
        {
            float dt = Time.deltaTime;
            foreach (var t in tracers)
            {
                if (!t.Line.gameObject.activeSelf) continue;
                t.Age += dt;
                if (t.Age >= TracerSeconds) t.Line.gameObject.SetActive(false);
            }

            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i];
                b.Age += dt;
                if (b.Age >= BurstSeconds)
                {
                    Destroy(b.Root.gameObject);
                    bursts.RemoveAt(i);
                    continue;
                }
                for (int k = 0; k < b.Pieces.Count; k++)
                {
                    var v = b.Velocity[k];
                    v.y -= 14f * dt;
                    b.Velocity[k] = v;
                    var p = b.Pieces[k];
                    p.localPosition += v * dt;
                    if (p.localPosition.y < 0.1f) { p.localPosition = new Vector3(p.localPosition.x, 0.1f, p.localPosition.z); b.Velocity[k] = Vector3.zero; }
                    p.Rotate(400f * dt, 300f * dt, 0f);
                    p.localScale *= 1f - dt * 0.8f;
                }
            }
        }
    }
}
