using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>UI sounds other scripts can ask for (GameAudio.PlayUi).</summary>
    public enum UiSound { Click, Error, Ack }

    /// <summary>
    /// All game audio. Spawns itself after the first scene loads (no scene setup needed), survives scene changes,
    /// and only ever READS the simulation: shots and deaths from world.RecentShots / RecentDeaths (like
    /// EffectsView), plus a per-frame diff of units and buildings (trained, placed, finished, cargo, damage).
    /// World sounds are 3D around a listener that sits above the camera's focus point, obey fog of war, and are
    /// capped per sound so big fights stay readable. Clips load once from Resources/Audio.
    /// Volume: AudioSettingsStore. Ctrl+M toggles mute.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        public static GameAudio Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Audio");
            DontDestroyOnLoad(go);
            go.AddComponent<GameAudio>();
        }

        // ---------- Public API (hooks for UI / input scripts) ----------

        /// <summary>A flat (non-positional) UI sound: button click, error/cannot-place, command acknowledged.</summary>
        public static void PlayUi(UiSound sound)
        {
            var a = Instance;
            if (a == null || !a.ready) return;
            switch (sound)
            {
                case UiSound.Click: a.Play(a.uiClick, Vector3.zero); break;
                case UiSound.Error: a.Play(a.uiError, Vector3.zero); break;
                case UiSound.Ack: a.Play(a.uiAck, Vector3.zero); break;
            }
        }

        /// <summary>A player was knocked out of the match (all their buildings gone): a soft, low two-note horn.</summary>
        public static void PlayEliminated()
        {
            var a = Instance;
            if (a == null || !a.ready) return;
            a.Play(a.eliminated, Vector3.zero);
        }

        // ---------- Sound table ----------

        sealed class Sfx
        {
            public AudioClip[] Clips;
            public float Volume = 1f, PitchJitter = 0.05f, VolumeJitter = 0.1f, MinGap;
            public int MaxVoices = 3, Priority = 128; // AudioSource priority: lower = more important
            public bool Spatial = true, Steal, Ambient; // Ambient: scaled by the Ambience setting instead of Effects
            public float Range = 1.1f;  // how far it carries, in "half-screens" from the camera's focus point: quiet work
                                        // sounds only when you're looking right at them, explosions a little off screen
            public float LastPlay = -99f;
        }

        Sfx gatling, heavyMg, heliGun, towerGun, cannon, flame, impact, shellLand;
        Sfx explodeUnit, explodeBuilding, debrisThud;
        Sfx unitReady, gather, dropOff, buildPlace, buildHammer, buildComplete;
        Sfx alertAttack, victory, defeat, geiger, uiClick, uiError, uiAck, eliminated;
        AudioClip windClip, rotorClip;
        bool ready;

        Sfx Make(float volume, int maxVoices, float minGap, params string[] names)
        {
            var clips = new List<AudioClip>(names.Length);
            foreach (var n in names)
            {
                var c = Resources.Load<AudioClip>("Audio/" + n);
                if (c != null) clips.Add(c);
                else Debug.LogWarning("[GameAudio] Missing clip Resources/Audio/" + n);
            }
            return new Sfx { Clips = clips.ToArray(), Volume = volume, MaxVoices = maxVoices, MinGap = minGap };
        }

        Sfx Flat(Sfx s) { s.Spatial = false; s.Priority = 10; s.PitchJitter = 0f; s.VolumeJitter = 0f; return s; }

        void LoadSounds()
        {
            // Soft mix: clips peak around -12 dBFS; volumes and voice caps keep big fights from turning into a wall of noise.
            gatling = Make(0.28f, 3, 0.07f, "gun_gatling");
            heavyMg = Make(0.26f, 2, 0.15f, "gun_heavy");
            heliGun = Make(0.34f, 2, 0.08f, "gun_heli");
            towerGun = Make(0.34f, 2, 0.12f, "gun_tower");
            cannon = Make(0.6f, 2, 0.12f, "cannon"); cannon.Priority = 60;
            flame = Make(0.22f, 4, 0.2f, "flame"); // 1 s rumble re-triggered every 0.25 s: 4 voices overlap into one even roar
            impact = Make(0.22f, 2, 0.08f, "impact_1", "impact_2", "impact_3"); impact.Priority = 200; impact.PitchJitter = 0.1f;
            shellLand = Make(0.3f, 2, 0.12f, "explode_unit_1", "explode_unit_2"); shellLand.Priority = 150;
            explodeUnit = Make(0.7f, 3, 0.06f, "explode_unit_1", "explode_unit_2"); explodeUnit.Priority = 40; explodeUnit.Steal = true;
            explodeBuilding = Make(0.85f, 2, 0.1f, "explode_building"); explodeBuilding.Priority = 20; explodeBuilding.Steal = true; explodeBuilding.PitchJitter = 0.04f;
            debrisThud = Make(0.5f, 2, 0.12f, "debris_thud");
            unitReady = Make(0.45f, 2, 0.25f, "unit_ready"); unitReady.Priority = 50;
            gather = Make(0.22f, 2, 1.1f, "gather_1", "gather_2"); gather.Priority = 240; gather.PitchJitter = 0.06f;
            dropOff = Make(0.26f, 2, 0.6f, "dropoff"); dropOff.Priority = 120;
            buildPlace = Make(0.4f, 2, 0.15f, "build_place"); buildPlace.Priority = 50;
            buildHammer = Make(0.28f, 1, 1.2f, "build_hammer", "build_hammer_2"); buildHammer.Priority = 230; buildHammer.PitchJitter = 0.06f;
            buildComplete = Make(0.4f, 2, 0.3f, "build_complete"); buildComplete.Priority = 30;
            // Proximity: scavengers and construction are only heard with the camera right over them.
            gather.Range = 0.45f; dropOff.Range = 0.55f; buildHammer.Range = 0.5f; buildPlace.Range = 0.8f;
            buildComplete.Range = 0.9f; unitReady.Range = 0.8f; impact.Range = 0.8f; debrisThud.Range = 1f;
            cannon.Range = 1.3f; shellLand.Range = 1.2f; explodeUnit.Range = 1.4f; explodeBuilding.Range = 2f;
            alertAttack = Flat(Make(0.4f, 1, 1f, "alert_attack"));
            victory = Flat(Make(0.6f, 1, 2f, "victory"));
            defeat = Flat(Make(0.6f, 1, 2f, "defeat"));
            eliminated = Flat(Make(0.45f, 1, 1.5f, "player_eliminated"));
            geiger = Flat(Make(0.1f, 1, 2f, "geiger")); geiger.Priority = 250; geiger.Ambient = true;
            uiClick = Flat(Make(0.3f, 2, 0.03f, "ui_click"));
            uiError = Flat(Make(0.35f, 1, 0.2f, "error"));
            uiAck = Flat(Make(0.28f, 1, 0.15f, "ui_ack"));
            windClip = Resources.Load<AudioClip>("Audio/wind_loop");
            rotorClip = Resources.Load<AudioClip>("Audio/rotor_loop");
            ready = true;
        }

        // ---------- Voices ----------

        const int VoiceCount = 28;
        struct Voice { public AudioSource Source; public Sfx Sound; public float Started; }
        readonly Voice[] voices = new Voice[VoiceCount];

        struct Delayed { public Sfx Sound; public Vector3 Position; public float At, Volume, Pitch; public bool Used; }
        readonly Delayed[] delayed = new Delayed[48];

        AudioSource wind, rotor;
        Transform listener;
        float camDistance = 55f;
        float listenerHeight = 16f;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            LoadSounds();

            var l = new GameObject("Listener");
            l.transform.SetParent(transform, false);
            l.AddComponent<AudioListener>();
            listener = l.transform;

            for (int i = 0; i < VoiceCount; i++)
            {
                var go = new GameObject("Voice " + i);
                go.transform.SetParent(transform, false);
                voices[i].Source = NewSource(go, false);
            }
            wind = NewSource(new GameObject("Wind"), true);
            wind.transform.SetParent(transform, false);
            wind.clip = windClip;
            wind.spatialBlend = 0f;
            wind.priority = 5;
            rotor = NewSource(new GameObject("Rotor"), true);
            rotor.transform.SetParent(transform, false);
            rotor.clip = rotorClip;
            rotor.spatialBlend = 1f;
            rotor.priority = 90;

            SceneManager.sceneLoaded += OnSceneLoaded;
            AudioSettingsStore.Apply();
            SilenceOtherListeners();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        static AudioSource NewSource(GameObject go, bool loop)
        {
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.spread = 60f;
            return s;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            driver = null;
            nextDriverSearch = 0f;
            SilenceOtherListeners();
        }

        /// <summary>Only one AudioListener may be active: ours, which follows the camera's focus point.</summary>
        void SilenceOtherListeners()
        {
            var all = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            foreach (var l in all) if (l.transform != listener && l.enabled) l.enabled = false;
            nextListenerCheck = Time.unscaledTime + 2f;
        }
        float nextListenerCheck;

        /// <summary>Plays a sound now. pos is ignored for flat sounds.</summary>
        void Play(Sfx s, Vector3 pos, float volume = 1f, float pitch = 1f)
        {
            if (s == null || s.Clips.Length == 0) return;
            float now = Time.unscaledTime;
            if (now - s.LastPlay < s.MinGap) return;
            // Hearing range: a share of what's on screen, measured along the ground from the camera's focus.
            float reach = s.Range * camDistance * 0.55f + 4f;
            float maxDist = Mathf.Sqrt(listenerHeight * listenerHeight + reach * reach);
            if (s.Spatial)
            {
                Vector3 lp = listener.position;
                float dx = pos.x - lp.x, dz = pos.z - lp.z;
                if (dx * dx + dz * dz > reach * reach) return; // too far from where you're looking: silent
            }

            int active = 0, oldestSame = -1, free = -1, weakest = -1;
            for (int i = 0; i < VoiceCount; i++)
            {
                var v = voices[i];
                if (!v.Source.isPlaying) { if (free < 0) free = i; continue; }
                if (v.Sound == s)
                {
                    active++;
                    if (oldestSame < 0 || v.Started < voices[oldestSame].Started) oldestSame = i;
                }
                if (v.Sound != null && v.Sound.Priority > s.Priority && (weakest < 0 || v.Sound.Priority > voices[weakest].Sound.Priority)) weakest = i;
            }
            int slot;
            if (active >= s.MaxVoices)
            {
                if (!s.Steal) return;
                slot = oldestSame;
            }
            else slot = free >= 0 ? free : weakest;
            if (slot < 0) return;

            s.LastPlay = now;
            var src = voices[slot].Source;
            src.Stop();
            src.clip = s.Clips.Length == 1 ? s.Clips[0] : s.Clips[Random.Range(0, s.Clips.Length)];
            src.volume = Mathf.Clamp01(s.Volume * volume * Random.Range(1f - s.VolumeJitter, 1f) * (s.Ambient ? AudioSettingsStore.Ambience : AudioSettingsStore.Effects));
            src.pitch = pitch * Random.Range(1f - s.PitchJitter, 1f + s.PitchJitter);
            src.priority = s.Priority;
            src.panStereo = 0f;
            if (s.Spatial)
            {
                src.spatialBlend = 1f;
                // Full volume close to the focus point, fading to nothing at the edge of its reach.
                float near = reach * 0.25f;
                src.minDistance = Mathf.Sqrt(listenerHeight * listenerHeight + near * near);
                src.maxDistance = maxDist;
                src.transform.position = pos;
            }
            else
            {
                src.spatialBlend = 0f;
                src.transform.localPosition = Vector3.zero;
            }
            src.Play();
            voices[slot].Sound = s;
            voices[slot].Started = now;
        }

        void PlayLater(Sfx s, Vector3 pos, float delay, float volume = 1f, float pitch = 1f)
        {
            for (int i = 0; i < delayed.Length; i++)
            {
                if (delayed[i].Used) continue;
                delayed[i] = new Delayed { Sound = s, Position = pos, At = Time.unscaledTime + delay, Volume = volume, Pitch = pitch, Used = true };
                return;
            }
        }

        void RunDelayed()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < delayed.Length; i++)
            {
                if (!delayed[i].Used || delayed[i].At > now) continue;
                delayed[i].Used = false;
                Play(delayed[i].Sound, delayed[i].Position, delayed[i].Volume, delayed[i].Pitch);
            }
        }

        // ---------- Frame ----------

        SimDriver driver;
        float nextDriverSearch;
        SimWorld seenWorld;
        int lastShotTick = -1, lastDeathTick = -1;
        float primedAt;
        bool endPlayed;
        float lastAlert = -99f;
        float nextGeiger;
        Sfx[] shotSounds = new Sfx[0];

        struct UnitTrack { public int Cargo; public Fix Hp; public int Stamp; }
        struct BuildingTrack { public bool Complete; public Fix Hp, Progress; public float NextHammer; public int Stamp; }
        readonly Dictionary<int, UnitTrack> unitTracks = new Dictionary<int, UnitTrack>(512);
        readonly Dictionary<int, BuildingTrack> buildingTracks = new Dictionary<int, BuildingTrack>(256);
        readonly List<int> stale = new List<int>(64);
        int stamp;

        void LateUpdate()
        {
            if (!ready) return;
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && kb.ctrlKey.isPressed) AudioSettingsStore.ToggleMute();
            if (Time.unscaledTime >= nextListenerCheck) SilenceOtherListeners();

            UpdateListener();

            if (driver == null && Time.unscaledTime >= nextDriverSearch)
            {
                driver = FindAnyObjectByType<SimDriver>();
                nextDriverSearch = Time.unscaledTime + 1f;
            }
            var world = driver != null ? driver.World : null;
            UpdateAmbience(world != null);
            if (world == null)
            {
                seenWorld = null;
                FadeRotor(null);
                return;
            }
            if (world != seenWorld) Prime(world);

            int me = driver.LocalPlayer;
            ScanShots(world, me);
            ScanDeaths(world, me);
            stamp++;
            ScanUnits(world, me);
            ScanBuildings(world, me);
            CheckEnd(world, me);
            RunDelayed();
        }

        void UpdateListener()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var t = cam.transform;
            Vector3 fwd = t.forward;
            Vector3 focus;
            if (fwd.y < -0.05f)
            {
                float k = -t.position.y / fwd.y;
                focus = t.position + fwd * k;
                camDistance = Mathf.Clamp(k, 10f, 200f);
            }
            else
            {
                focus = t.position;
                camDistance = 55f;
            }
            // Above the point the camera looks at: on-screen action is close, zooming out makes it all a bit quieter.
            listenerHeight = Mathf.Clamp(camDistance * 0.3f, 5f, 40f);
            listener.SetPositionAndRotation(focus + Vector3.up * listenerHeight,
                Quaternion.Euler(0f, t.eulerAngles.y, 0f));
        }

        void Prime(SimWorld world)
        {
            seenWorld = world;
            lastShotTick = lastDeathTick = world.Tick - 1;
            primedAt = Time.unscaledTime;
            endPlayed = world.Winner >= 0;
            unitTracks.Clear();
            buildingTracks.Clear();
            foreach (var u in world.Units) unitTracks[u.Id] = new UnitTrack { Cargo = u.Cargo, Hp = u.Hp, Stamp = stamp };
            foreach (var b in world.Buildings)
                buildingTracks[b.Id] = new BuildingTrack { Complete = b.IsComplete, Hp = b.Hp, Progress = b.BuildProgress, NextHammer = 0f, Stamp = stamp };

            // Per unit type: which gun sound its shots make.
            var data = world.Data;
            shotSounds = new Sfx[data.Units.Count + 1];
            for (int id = 1; id <= data.Units.Count; id++)
            {
                var type = data.UnitById(id);
                if (type == null) continue;
                switch (type.Key)
                {
                    case "scout_bike": shotSounds[id] = gatling; break;
                    case "gun_truck": shotSounds[id] = heavyMg; break;
                    case "helicopter": shotSounds[id] = heliGun; break;
                    case "tank": shotSounds[id] = cannon; break;
                    case "flame_bike": shotSounds[id] = flame; break;
                    default:
                        shotSounds[id] = type.Projectile == "shell" ? cannon : type.Projectile == "flame" ? flame
                            : type.Flying ? heliGun : type.WeaponCooldown.ToFloat() >= 0.9f ? heavyMg : gatling;
                        break;
                }
            }
            nextGeiger = Time.unscaledTime + Random.Range(8f, 20f);
        }

        static bool Seen(SimWorld world, int me, FixVec2 p) =>
            world.Setup.Scenario != Scenario.Sandbox || world.IsVisible(me, p);

        // ---------- Combat ----------

        void ScanShots(SimWorld world, int me)
        {
            int newest = lastShotTick;
            foreach (var shot in world.RecentShots)
            {
                if (shot.Tick <= lastShotTick) continue;
                if (shot.Tick > newest) newest = shot.Tick;
                if (!world.IsVisible(me, shot.From) && !world.IsVisible(me, shot.To) && world.Setup.Scenario == Scenario.Sandbox) continue;

                var type = shot.FromBuilding ? null : world.Data.UnitById(shot.UnitType);
                Sfx s = shot.FromBuilding ? towerGun
                    : shot.UnitType > 0 && shot.UnitType < shotSounds.Length && shotSounds[shot.UnitType] != null ? shotSounds[shot.UnitType] : gatling;
                float fromY = shot.FromBuilding ? 3f : type != null && type.Flying ? UnitView.FlyHeight : 1f;
                Vector3 from = Visuals.ToWorld(shot.From, fromY), to = Visuals.ToWorld(shot.To, 0.8f);
                Play(s, from);

                float dist = Vector3.Distance(from, to);
                if (s == cannon) PlayLater(shellLand, to, dist / 32f, 1f, 1.25f);           // EffectsView's shell speed
                else if (s != flame)
                {
                    float r = Random.value;
                    if (r < 0.2f) PlayLater(impact, to, dist / 70f + Random.Range(0.02f, 0.25f));
                }
            }
            lastShotTick = newest;
        }

        void ScanDeaths(SimWorld world, int me)
        {
            int newest = lastDeathTick;
            foreach (var death in world.RecentDeaths)
            {
                if (death.Tick <= lastDeathTick) continue;
                if (death.Tick > newest) newest = death.Tick;
                if (!world.IsVisible(me, death.Position) && world.Setup.Scenario == Scenario.Sandbox) continue;
                Vector3 at = Visuals.ToWorld(death.Position, 0.5f);
                if (death.WasBuilding)
                {
                    if (death.Size <= 1) { Play(debrisThud, at, 1f, 0.9f); Play(explodeUnit, at, 0.6f, 0.9f); }
                    else Play(explodeBuilding, at, Mathf.Clamp(0.65f + death.Size * 0.1f, 0.7f, 1f), Mathf.Clamp(1.25f - death.Size * 0.08f, 0.8f, 1.1f));
                }
                else if (death.Size == 0) Play(debrisThud, at);
                else Play(explodeUnit, at);
            }
            lastDeathTick = newest;
        }

        /// <summary>The local player's stuff took damage: sound the alarm, unless it's on screen or we did recently.</summary>
        void NoteDamage(Vector3 at)
        {
            float now = Time.unscaledTime;
            if (now - primedAt < 3f || now - lastAlert < 15f) return;
            Vector3 focus = listener.position; focus.y = 0f;
            float onScreen = 18f + camDistance * 0.45f;
            at.y = 0f;
            if ((at - focus).sqrMagnitude < onScreen * onScreen) return;
            lastAlert = now;
            Play(alertAttack, Vector3.zero);
        }

        // ---------- Units ----------

        void ScanUnits(SimWorld world, int me)
        {
            SimUnit nearestFlyer = null;
            float nearestD2 = float.MaxValue;
            Vector3 lp = listener.position;

            foreach (var u in world.Units)
            {
                bool mine = u.Owner == me;
                if (!unitTracks.TryGetValue(u.Id, out var tr))
                {
                    // A new unit: trained (or otherwise spawned) since last frame.
                    if (mine || Seen(world, me, u.Position)) Play(unitReady, Visuals.ToWorld(u.Position, 1f), mine ? 1f : 0.6f);
                    unitTracks[u.Id] = new UnitTrack { Cargo = u.Cargo, Hp = u.Hp, Stamp = stamp };
                    continue;
                }

                bool audible = mine || Seen(world, me, u.Position);
                if (u.IsWorker && audible)
                {
                    if (u.Working && u.CurrentOrder != null && u.CurrentOrder.Type == OrderType.Gather) Play(gather, Visuals.ToWorld(u.Position, 0.8f)); // soft low idle rumble while harvesting (rate-limited, overlaps softly)
                    else if (tr.Cargo > 0 && u.Cargo == 0) Play(dropOff, Visuals.ToWorld(u.Position, 0.8f));
                }
                if (mine && u.Hp < tr.Hp) NoteDamage(Visuals.ToWorld(u.Position));

                if (u.Type.Flying && audible)
                {
                    float d2 = (Visuals.ToWorld(u.Position, UnitView.FlyHeight) - lp).sqrMagnitude;
                    if (d2 < nearestD2) { nearestD2 = d2; nearestFlyer = u; }
                }

                tr.Cargo = u.Cargo;
                tr.Hp = u.Hp;
                tr.Stamp = stamp;
                unitTracks[u.Id] = tr;
            }

            stale.Clear();
            foreach (var kv in unitTracks) if (kv.Value.Stamp != stamp) stale.Add(kv.Key);
            foreach (int id in stale) unitTracks.Remove(id);

            FadeRotor(nearestFlyer);
        }

        void FadeRotor(SimUnit flyer)
        {
            if (rotor == null || rotorClip == null) return;
            float target = 0f;
            if (flyer != null)
            {
                float maxDist = 40f + camDistance * 0.6f;
                rotor.minDistance = 6f + camDistance * 0.12f;
                rotor.maxDistance = maxDist;
                Vector3 p = Visuals.ToWorld(flyer.Position, UnitView.FlyHeight);
                rotor.transform.position = Vector3.Lerp(rotor.transform.position, p, rotor.isPlaying ? 0.25f : 1f);
                target = 0.2f * AudioSettingsStore.Effects; // a touch quieter (was 0.25)
            }
            rotor.volume = Mathf.MoveTowards(rotor.volume, target, Time.unscaledDeltaTime * 0.8f);
            if (target > 0f && !rotor.isPlaying) { rotor.volume = 0f; rotor.Play(); }
            else if (target == 0f && rotor.isPlaying && rotor.volume <= 0.001f) rotor.Stop();
        }

        // ---------- Buildings ----------

        void ScanBuildings(SimWorld world, int me)
        {
            float now = Time.unscaledTime;
            foreach (var b in world.Buildings)
            {
                bool mine = b.Owner == me;
                bool audible = mine || Seen(world, me, b.Center);
                Vector3 at = Visuals.ToWorld(b.Center, 1f);
                if (!buildingTracks.TryGetValue(b.Id, out var tr))
                {
                    if (audible && !b.IsComplete) Play(buildPlace, at, mine ? 1f : 0.7f);
                    buildingTracks[b.Id] = new BuildingTrack { Complete = b.IsComplete, Hp = b.Hp, Progress = b.BuildProgress, NextHammer = now + Random.Range(1.5f, 3.5f), Stamp = stamp };
                    continue;
                }

                if (b.IsComplete && !tr.Complete && audible) Play(buildComplete, at, mine ? 1f : 0.7f);
                if (!b.IsComplete && b.BuildProgress > tr.Progress && audible && now >= tr.NextHammer)
                {
                    Play(buildHammer, at);
                    tr.NextHammer = now + Random.Range(3.0f, 6.0f);
                }
                if (mine && b.Hp < tr.Hp) NoteDamage(at);

                tr.Complete = b.IsComplete;
                tr.Hp = b.Hp;
                tr.Progress = b.BuildProgress;
                tr.Stamp = stamp;
                buildingTracks[b.Id] = tr;
            }

            stale.Clear();
            foreach (var kv in buildingTracks) if (kv.Value.Stamp != stamp) stale.Add(kv.Key);
            foreach (int id in stale) buildingTracks.Remove(id);
        }

        void CheckEnd(SimWorld world, int me)
        {
            if (endPlayed || world.Winner < 0) return;
            endPlayed = true;
            Play(world.HasWon(me) ? victory : defeat, Vector3.zero);
        }

        // ---------- Ambience ----------

        void UpdateAmbience(bool inMatch)
        {
            float target = inMatch ? 0.2f * AudioSettingsStore.Ambience * (endPlayed ? 0.4f : 1f) : 0f;
            if (wind != null && windClip != null)
            {
                wind.volume = Mathf.MoveTowards(wind.volume, target, Time.unscaledDeltaTime * 0.15f);
                if (target > 0f && !wind.isPlaying) { wind.time = Random.Range(0f, windClip.length * 0.9f); wind.Play(); }
                else if (target == 0f && wind.isPlaying && wind.volume <= 0.001f) wind.Stop();
            }
            if (inMatch && Time.unscaledTime >= nextGeiger)
            {
                nextGeiger = Time.unscaledTime + Random.Range(10f, 28f);
                Play(geiger, Vector3.zero, 1f, Random.Range(0.9f, 1.1f));
            }
        }
    }
}
