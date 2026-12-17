using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Combat effects, read from the simulation's recent shots and deaths: a brief tracer for every shot (or, for
    /// weapons with projectile = shell, a shell you can see fly in an arc and burst on impact) and a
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

        class Shell { public Transform Ball; public Vector3 From, To; public float Age, Flight; }
        readonly List<Shell> shells = new List<Shell>();
        const float ShellSpeed = 32f;   // world units per second (looks only: the hit itself is instant)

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
            upgrades = new UpgradeEffects();
        }

        void LateUpdate()
        {
            var world = driver.World;
            if (world == null) return;
            if (world != seenWorld)
            {
                seenWorld = world;
                lastShotTick = lastDeathTick = lastUpgradeTick = world.Tick - 1;
                upgrades?.Clear();
            }
            int me = driver.LocalPlayer;

            int newestShot = lastShotTick;
            foreach (var shot in world.RecentShots)
            {
                if (shot.Tick <= lastShotTick) continue;
                if (shot.Tick > newestShot) newestShot = shot.Tick;
                if (!world.IsVisible(me, shot.From) && !world.IsVisible(me, shot.To) && world.Setup.Scenario == Scenario.Sandbox) continue;
                var type = world.Data.UnitById(shot.UnitType);
                float fromHeight = shot.FromBuilding ? 3.1f : type != null && type.Flying
                    ? UnitView.FlyHeight - 0.3f + TerrainShape.FlyerLift(shot.From.X.ToFloat(), shot.From.Y.ToFloat()) : 1.1f;
                // The gun's barrel tip, when the unit's model has one (turrets turn, so this follows them).
                Vector3 muzzle = default;
                bool hasMuzzle = !shot.FromBuilding && MuzzleOf(shot.ShooterId, out muzzle);
                if (type != null && type.Projectile == "flame")
                {
                    // From the nozzle under the bike's nose, low to the ground.
                    Vector3 a = Visuals.ToWorld(shot.From, 0.62f), b = Visuals.ToWorld(shot.To, 0.7f);
                    Vector3 fwd = b - a; fwd.y = 0f;
                    if (hasMuzzle) a = muzzle;
                    else if (fwd.sqrMagnitude > 0.01f) a += fwd.normalized * 1.35f;
                    SpawnFlame(a, b);
                }
                else if (type != null && type.Projectile == "bullets")
                    SpawnBullets(hasMuzzle ? muzzle : Visuals.ToWorld(shot.From, fromHeight), Visuals.ToWorld(shot.To, 0.8f), type);
                else if (type != null && type.Projectile == "shell")
                    SpawnShell(hasMuzzle ? muzzle : Visuals.ToWorld(shot.From, fromHeight + 0.1f), Visuals.ToWorld(shot.To, 0.8f));
                else
                    SpawnTracer(Visuals.ToWorld(shot.From, fromHeight), Visuals.ToWorld(shot.To, 0.8f), Muzzle[Mathf.Clamp(shot.Owner, 0, 1)]);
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

            // Units picking up upgrades at a Command HQ or Repair bay: beam, light column, rising chevrons and a label.
            foreach (var e in world.RecentUpgrades)
            {
                if (e.Tick <= lastUpgradeTick || !world.TryGetUnit(e.UnitId, out var uu)) continue;
                if (uu.Owner != me && !world.IsVisible(me, uu.Position) && world.Setup.Scenario == Scenario.Sandbox) continue;
                upgrades.Spawn(e);
            }
            if (world.RecentUpgrades.Count > 0) lastUpgradeTick = world.RecentUpgrades[world.RecentUpgrades.Count - 1].Tick;
            upgrades.Update(world);

            DrawRepairBeams(world, me);
            Animate();
        }

        WorldView worldView;
        int lastUpgradeTick = -1;
        UpgradeEffects upgrades;

        /// <summary>Where a unit's gun is right now (its model's barrel tip), if its model marks one.</summary>
        bool MuzzleOf(int unitId, out Vector3 at)
        {
            at = default;
            if (unitId == 0) return false;
            if (worldView == null) worldView = FindAnyObjectByType<WorldView>();
            return worldView != null && worldView.TryGetView(unitId, out var view) && view != null && view.TryGetMuzzle(out at);
        }

        // ---------- Repair beams ----------

        readonly List<LineRenderer> beams = new List<LineRenderer>();
        static readonly Color BeamColor = new Color(0.45f, 1f, 0.55f, 0.85f);

        /// <summary>A green beam from each repair building's beacon to the unit it's healing this tick.</summary>
        void DrawRepairBeams(SimWorld world, int me)
        {
            int used = 0;
            float tile = MapGrid.TileSize.ToFloat();
            foreach (var b in world.Buildings)
            {
                if (b.Type.HealRate <= Fix.Zero || b.TargetId == 0 || !world.TryGetUnit(b.TargetId, out var u)) continue;
                if (b.Owner != me && !world.IsVisible(me, u.Position) && world.Setup.Scenario == Scenario.Sandbox) continue;
                float w = b.Width * tile - 0.4f, d = b.Height * tile - 0.4f;
                Vector3 from = Visuals.ToWorld(b.Center) + new Vector3(w * 0.35f, 3.3f, d * 0.35f);
                Vector3 to = Visuals.ToWorld(u.Position, u.Type.Flying ? UnitView.FlyHeight + TerrainShape.FlyerLift(u.Position.X.ToFloat(), u.Position.Y.ToFloat()) : 0.8f);
                var beam = NextBeam(ref used);
                beam.SetPosition(0, from);
                beam.SetPosition(1, to);
                beam.widthMultiplier = 0.14f + 0.06f * Mathf.Sin(Time.time * 12f);
                if (!beam.gameObject.activeSelf) beam.gameObject.SetActive(true);
            }
            // Mechanics: a thinner beam from the mechanic to the unit it's mending (both may be on the move).
            foreach (var m in world.Units)
            {
                if (m.HealTargetId == 0 || !world.TryGetUnit(m.HealTargetId, out var u)) continue;
                if (m.Owner != me && !world.IsVisible(me, m.Position) && world.Setup.Scenario == Scenario.Sandbox) continue;
                Vector3 from = MuzzleOf(m.Id, out Vector3 torch) ? torch : Visuals.ToWorld(m.Position, 1.3f); // the welding torch
                Vector3 to = Visuals.ToWorld(u.Position, u.Type.Flying ? UnitView.FlyHeight + TerrainShape.FlyerLift(u.Position.X.ToFloat(), u.Position.Y.ToFloat()) : 0.8f);
                var beam = NextBeam(ref used);
                beam.SetPosition(0, from);
                beam.SetPosition(1, to);
                beam.widthMultiplier = 0.08f + 0.04f * Mathf.Sin(Time.time * 14f + m.Id);
                if (!beam.gameObject.activeSelf) beam.gameObject.SetActive(true);
            }
            for (int i = used; i < beams.Count; i++) if (beams[i].gameObject.activeSelf) beams[i].gameObject.SetActive(false);
        }

        LineRenderer NextBeam(ref int used)
        {
            if (used == beams.Count)
            {
                var go = new GameObject("Repair beam");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = tracerMaterial;
                line.positionCount = 2;
                line.widthMultiplier = 0.18f;
                line.startColor = BeamColor;
                line.endColor = new Color(BeamColor.r, BeamColor.g, BeamColor.b, 0.4f);
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                beams.Add(line);
            }
            return beams[used++];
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

        void SpawnShell(Vector3 from, Vector3 to)
        {
            Shell s = shells.Find(x => !x.Ball.gameObject.activeSelf);
            if (s == null)
            {
                var ball = Visuals.Shape(PrimitiveType.Sphere, transform, "Shell", Vector3.zero, Vector3.one * 0.35f, new Color(1f, 0.8f, 0.4f)).transform;
                s = new Shell { Ball = ball };
                shells.Add(s);
            }
            s.From = from;
            s.To = to;
            s.Age = 0f;
            s.Flight = Mathf.Max(0.08f, Vector3.Distance(from, to) / ShellSpeed);
            s.Ball.position = from;
            s.Ball.gameObject.SetActive(true);
        }

        // ---------- Bullets ----------

        class Bullet { public Transform Bolt; public Vector3 From, To; public float Age, Delay, Flight; public bool Live; }
        readonly List<Bullet> bullets = new List<Bullet>();
        class Spark { public Transform Ball; public float Age; }
        readonly List<Spark> sparks = new List<Spark>();
        Material bulletMat, sparkMat;
        const float BulletSpeed = 70f;   // world units per second (looks only: the hit itself is instant)
        const float SparkSeconds = 0.09f;

        /// <summary>
        /// One shot of a gun unit: a stream of glowing rounds, each a short streak flying from the muzzle to the
        /// target with a little scatter, sparking where it lands. Faster guns fire longer, denser streams; harder-
        /// hitting ones fire fatter rounds. The stream fills most of the gap to the next shot, so a firing gun
        /// reads as continuous fire.
        /// </summary>
        void SpawnBullets(Vector3 from, Vector3 to, UnitArchetype type)
        {
            if (bulletMat == null)
            {
                bulletMat = new Material(tracerMaterial) { color = new Color(1f, 0.9f, 0.45f, 1f) };
                sparkMat = new Material(tracerMaterial) { color = new Color(1f, 0.75f, 0.3f, 0.9f) };
            }
            float cooldown = Mathf.Max(0.2f, type.WeaponCooldown.ToFloat());
            int count = Mathf.Clamp(Mathf.RoundToInt(cooldown / 0.08f), 5, 9);
            float spacing = cooldown * 0.7f / count;
            float fat = Mathf.Clamp(0.06f + type.WeaponDamage.ToFloat() * 0.006f, 0.07f, 0.14f);
            float distance = Vector3.Distance(from, to);
            for (int i = 0; i < count; i++)
            {
                Bullet b = bullets.Find(x => !x.Live);
                if (b == null)
                {
                    var bolt = Visuals.Shape(PrimitiveType.Cube, transform, "Bullet", Vector3.zero, Vector3.one, Color.white).transform;
                    var r = bolt.GetComponent<Renderer>();
                    r.sharedMaterial = bulletMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    b = new Bullet { Bolt = bolt };
                    bullets.Add(b);
                }
                b.From = from;
                b.To = to + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.25f, 0.3f), Random.Range(-0.35f, 0.35f));
                b.Age = 0f;
                b.Delay = i * spacing;
                b.Flight = Mathf.Max(0.05f, distance / BulletSpeed);
                b.Live = true;
                b.Bolt.localScale = new Vector3(fat, fat, Mathf.Min(1.4f, 0.5f + distance * 0.04f)); // a streak, longer over long range
                b.Bolt.gameObject.SetActive(false); // shown once its delay has passed
            }
        }

        void AnimateBullets(float dt)
        {
            foreach (var b in bullets)
            {
                if (!b.Live) continue;
                b.Age += dt;
                float t = (b.Age - b.Delay) / b.Flight;
                if (t < 0f) continue;
                if (t >= 1f)
                {
                    b.Live = false;
                    b.Bolt.gameObject.SetActive(false);
                    SpawnSpark(b.To);
                    continue;
                }
                if (!b.Bolt.gameObject.activeSelf) b.Bolt.gameObject.SetActive(true);
                var dir = b.To - b.From;
                b.Bolt.position = Vector3.Lerp(b.From, b.To, t);
                if (dir.sqrMagnitude > 0.0001f) b.Bolt.rotation = Quaternion.LookRotation(dir);
            }
            foreach (var s in sparks)
            {
                if (!s.Ball.gameObject.activeSelf) continue;
                s.Age += dt;
                if (s.Age >= SparkSeconds) { s.Ball.gameObject.SetActive(false); continue; }
                s.Ball.localScale = Vector3.one * Mathf.Lerp(0.45f, 0.1f, s.Age / SparkSeconds);
            }
        }

        void SpawnSpark(Vector3 at)
        {
            Spark s = sparks.Find(x => !x.Ball.gameObject.activeSelf);
            if (s == null)
            {
                var ball = Visuals.Shape(PrimitiveType.Sphere, transform, "Spark", Vector3.zero, Vector3.one * 0.4f, Color.white).transform;
                var r = ball.GetComponent<Renderer>();
                r.sharedMaterial = sparkMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                s = new Spark { Ball = ball };
                sparks.Add(s);
            }
            s.Age = 0f;
            s.Ball.position = at;
            s.Ball.gameObject.SetActive(true);
        }

        // ---------- Flames ----------

        class Flame { public Transform Ball; public Vector3 From, To; public float Age, Delay, Life, Size; }
        readonly List<Flame> flames = new List<Flame>();
        Material[] flameMats;
        static readonly Color[] FlameColors =
        {
            new Color(1f, 0.95f, 0.55f, 0.95f), new Color(1f, 0.62f, 0.15f, 0.85f),
            new Color(0.85f, 0.25f, 0.08f, 0.6f), new Color(0.25f, 0.22f, 0.2f, 0.35f)
        };

        /// <summary>One burst of a flamethrower: a stream of fire blobs that swell, drift and cool from yellow to smoke.</summary>
        void SpawnFlame(Vector3 from, Vector3 to)
        {
            if (flameMats == null)
            {
                flameMats = new Material[FlameColors.Length];
                for (int i = 0; i < flameMats.Length; i++) flameMats[i] = new Material(tracerMaterial) { color = FlameColors[i] };
            }
            for (int i = 0; i < 6; i++)
            {
                Flame f = flames.Find(x => !x.Ball.gameObject.activeSelf && x.Age >= x.Delay + x.Life);
                if (f == null)
                {
                    var ball = Visuals.Shape(PrimitiveType.Sphere, transform, "Flame", Vector3.zero, Vector3.one * 0.2f, Color.white).transform;
                    var r = ball.GetComponent<Renderer>();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    f = new Flame { Ball = ball };
                    flames.Add(f);
                }
                f.From = from;
                f.To = to + new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0f, 0.6f), Random.Range(-0.5f, 0.5f));
                f.Age = 0f;
                f.Delay = i * 0.035f;
                f.Life = Random.Range(0.28f, 0.4f);
                f.Size = Random.Range(0.55f, 0.95f);
                f.Ball.position = from;
                f.Ball.gameObject.SetActive(false); // shown once its delay has passed
            }
        }

        void AnimateFlames(float dt)
        {
            foreach (var f in flames)
            {
                if (f.Age >= f.Delay + f.Life) continue;
                f.Age += dt;
                float t = (f.Age - f.Delay) / f.Life;
                if (t < 0f) continue;
                if (t >= 1f) { f.Ball.gameObject.SetActive(false); continue; }
                if (!f.Ball.gameObject.activeSelf) f.Ball.gameObject.SetActive(true);
                // Fast out of the nozzle, slowing as it reaches the target, rising a little as it burns.
                float travel = 1f - (1f - Mathf.Min(1f, t * 1.4f)) * (1f - Mathf.Min(1f, t * 1.4f));
                f.Ball.position = Vector3.Lerp(f.From, f.To, travel) + Vector3.up * (t * t * 0.8f);
                f.Ball.localScale = Vector3.one * Mathf.Lerp(0.15f, f.Size, Mathf.Sqrt(t)) * (t > 0.8f ? 1f + (t - 0.8f) * 2f : 1f);
                int stage = Mathf.Min(FlameColors.Length - 1, (int)(t * FlameColors.Length));
                f.Ball.GetComponent<Renderer>().sharedMaterial = flameMats[stage];
            }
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
            AnimateFlames(dt);
            AnimateBullets(dt);
            foreach (var s in shells)
            {
                if (!s.Ball.gameObject.activeSelf) continue;
                s.Age += dt;
                float f = s.Age / s.Flight;
                if (f >= 1f)
                {
                    s.Ball.gameObject.SetActive(false);
                    SpawnBurst(s.To - Vector3.up * 0.6f, 0); // a small burst where it lands
                    continue;
                }
                float arc = Mathf.Sin(f * Mathf.PI) * Mathf.Min(2.5f, Vector3.Distance(s.From, s.To) * 0.12f);
                s.Ball.position = Vector3.Lerp(s.From, s.To, f) + Vector3.up * arc;
            }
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
