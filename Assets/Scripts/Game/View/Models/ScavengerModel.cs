using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>What the scavenger is doing right now, for its animation.</summary>
    public enum ScavengerAction { Idle, Harvesting, Unloading, Building }

    /// <summary>
    /// Scavenger (worker): the little six-wheeled dump truck, now with a yellow knuckle-boom loader crane between
    /// the cab and the tipper bed. Harvesting: the crane swings out to the right, lowers its two-jaw grab to the
    /// ground, closes on a chunk (cargo colour), lifts it, swings back and drops it into the bed (loops every 1.4 s).
    /// Unloading (front/overhead dump, toward the depot the truck faces): the crane parks out to the right with its grab
    /// on the ground like an outrigger; two hydraulic lift rams raise the bed straight up clear of the crane and cab,
    /// then carry it forward over the cab and pitch it ~40 degrees nose-down; its front wall swings open and chunks
    /// pour off the front lip, landing ahead of the bumper while the heap shrinks; then it all comes back and settles.
    /// Building: the grab reaches out over the front and taps; each strike throws a burst of welding sparks and a flash. Idle/driving: crane folded flat over the bed front.
    /// The heap in the bed grows with fill. Everything eases between poses; no allocations per frame.
    /// </summary>
    public sealed class ScavengerModel
    {
        static readonly Color Dark = new Color(0.16f, 0.15f, 0.14f);
        static readonly Color Metal = new Color(0.42f, 0.4f, 0.37f);
        static readonly Color CabGlass = new Color(0.22f, 0.32f, 0.4f);
        static readonly Color Crane = new Color(0.8f, 0.62f, 0.16f);

        // Crane geometry: shoulder at body (0, 1.05, 0.22); boom lengths.
        const float L1 = 0.75f, L2 = 0.7f, ShoulderY = 1.05f, CraneZ = 0.22f;
        const float Period = 1.4f;       // one grab-and-toss
        const float GrabAt = 0.53f, ReleaseAt = 0.87f;
        const float DumpPitch = 40f;
        static readonly Vector3 BedRest = new Vector3(0f, 0.57f, -0.8f);
        const int PoolSize = 6;
        const int SparkCount = 10;
        const float TapSpeed = 4.5f;   // rad/s of the tap wave; a strike every pi/TapSpeed s
        static readonly Color SparkHot = new Color(1f, 0.78f, 0.35f);
        static readonly Color FlashWhite = new Color(0.9f, 0.95f, 1f);

        Transform slew, shoulder, elbow, wrist, jawL, jawR, clawChunk;
        Transform bed, frontWall, heap;
        Transform[] ramSleeve = new Transform[2], ramRod = new Transform[2];
        Renderer clawChunkR, heapR, lumpR;
        Material cargoMat;
        Color shownColor = new Color(-1f, 0f, 0f, 0f);

        // Current (eased) crane pose: slew yaw, boom 1 and boom 2 elevations (degrees, absolute), jaw opening 0..1.
        float yaw = 180f, e1 = 14f, e2 = -177f, jaw;
        float lift, bedPitch, heapFill, cycle, time, dumpTimer;
        ScavengerAction last = ScavengerAction.Idle;

        // Pooled falling chunks (body space).
        Transform[] poolT;
        Renderer[] poolR;
        Vector3[] poolVel, poolSpin;
        float[] poolFloor, poolRest;
        bool[] poolLive, poolIntoBed;
        Transform body;

        // Welding sparks (body space) and the contact flash at the grab tip.
        Transform tip, flash;
        Renderer flashR;
        Transform[] sparkT;
        Vector3[] sparkVel;
        float[] sparkLife, sparkMax;
        float flashTime, tapPhase;

        public static ScavengerModel Build(Transform body, Color team, Color alt)
        {
            if (ImportedModel.Available("Scavenger")) return BuildImported(body, team);
            var m = new ScavengerModel { body = body };

            // Chassis, six wheels, cab (as before; the exhaust stack moved to the left, clear of the crane).
            Box(body, "Chassis", new Vector3(0f, 0.42f, 0f), new Vector3(0.8f, 0.14f, 1.6f), Dark);
            float[] axles = { 0.55f, -0.3f, -0.6f };
            for (int a = 0; a < axles.Length; a++)
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? -0.42f : 0.42f;
                    Part(PrimitiveType.Cylinder, body, "Wheel", new Vector3(x, 0.26f, axles[a]), new Vector3(0.46f, 0.1f, 0.46f), Dark, new Vector3(0f, 0f, 90f));
                    Part(PrimitiveType.Cylinder, body, "Hub", new Vector3(x * 1.03f, 0.26f, axles[a]), new Vector3(0.18f, 0.1f, 0.18f), Metal, new Vector3(0f, 0f, 90f));
                }
            Box(body, "Cab", new Vector3(0f, 0.8f, 0.55f), new Vector3(0.86f, 0.58f, 0.5f), team);
            Box(body, "Windshield", new Vector3(0f, 0.92f, 0.805f), new Vector3(0.72f, 0.24f, 0.03f), CabGlass);
            Box(body, "Side window", new Vector3(-0.435f, 0.92f, 0.6f), new Vector3(0.02f, 0.2f, 0.28f), CabGlass);
            Box(body, "Side window", new Vector3(0.435f, 0.92f, 0.6f), new Vector3(0.02f, 0.2f, 0.28f), CabGlass);
            Box(body, "Grille", new Vector3(0f, 0.62f, 0.805f), new Vector3(0.6f, 0.2f, 0.03f), Dark);
            Box(body, "Bumper", new Vector3(0f, 0.42f, 0.86f), new Vector3(0.92f, 0.1f, 0.08f), Metal);
            Box(body, "Roof light", new Vector3(0f, 1.11f, 0.6f), new Vector3(0.3f, 0.05f, 0.08f), new Color(1f, 0.7f, 0.2f));
            Cyl(body, "Exhaust stack", new Vector3(-0.38f, 0.97f, 0.3f), 0.07f, 0.5f, Metal);   // kept below the dumping bed's path

            // Tipper bed, pivoting about its rear hinge (body (0, 0.57, -0.8)); slightly shorter to make room for the crane.
            m.bed = Group(body, "Bed", new Vector3(0f, 0.57f, -0.8f));
            Box(m.bed, "Bed floor", new Vector3(0f, 0.03f, 0.46f), new Vector3(0.9f, 0.06f, 0.92f), alt);
            Box(m.bed, "Bed side", new Vector3(-0.43f, 0.23f, 0.46f), new Vector3(0.05f, 0.36f, 0.92f), alt);
            Box(m.bed, "Bed side", new Vector3(0.43f, 0.23f, 0.46f), new Vector3(0.05f, 0.36f, 0.92f), alt);
            // Front wall hinged along its top edge: it is the pouring lip when the bed dumps forward over the cab.
            m.frontWall = Group(m.bed, "Front wall hinge", new Vector3(0f, 0.45f, 0.9f));
            Box(m.frontWall, "Bed front", new Vector3(0f, -0.2f, 0f), new Vector3(0.9f, 0.4f, 0.05f), alt * 0.88f);
            float[] ribs = { 0.15f, 0.46f, 0.77f };
            for (int r = 0; r < ribs.Length; r++)
                for (int i = 0; i < 2; i++)
                    Box(m.bed, "Rib", new Vector3(i == 0 ? -0.465f : 0.465f, 0.23f, ribs[r]), new Vector3(0.03f, 0.38f, 0.05f), Metal);
            Box(m.bed, "Tailgate", new Vector3(0f, 0.21f, 0.01f), new Vector3(0.9f, 0.32f, 0.05f), alt * 0.88f);
            // Lift rams, one each side: a dark sleeve pinned to the chassis tail and a steel rod up to the bed's flank.
            // They lie flat along the chassis when the bed is down and are re-aimed every frame (see ApplyPose).
            for (int i = 0; i < 2; i++)
            {
                m.ramSleeve[i] = Box(body, "Lift ram", Vector3.zero, new Vector3(0.09f, 0.09f, 0.3f), Dark).transform;
                m.ramRod[i] = Box(body, "Ram rod", Vector3.zero, new Vector3(0.04f, 0.04f, 1f), Metal).transform;
            }
            // Heap: grows in Y from the bed floor with fill.
            m.heap = Group(m.bed, "Heap", new Vector3(0f, 0.06f, 0.46f));
            m.heapR = Box(m.heap, "Cargo", new Vector3(0f, 0.5f, 0f), new Vector3(0.78f, 1f, 0.84f), Metal).GetComponent<Renderer>();
            m.lumpR = Box(m.heap, "Cargo lump", new Vector3(0.08f, 1.0f, -0.12f), new Vector3(0.42f, 0.5f, 0.46f), Metal, new Vector3(0f, 25f, 0f)).GetComponent<Renderer>();
            m.heap.gameObject.SetActive(false);

            // Knuckle-boom crane: turntable, column, boom with ram, second boom, grab with two jaws.
            m.slew = Group(body, "Crane", new Vector3(0f, 0.49f, CraneZ));
            Cyl(m.slew, "Turntable", new Vector3(0f, 0.04f, 0f), 0.26f, 0.08f, Dark);
            Box(m.slew, "Column", new Vector3(0f, 0.3f, 0f), new Vector3(0.14f, 0.5f, 0.14f), Crane);
            m.shoulder = Group(m.slew, "Shoulder", new Vector3(0f, ShoulderY - 0.49f, 0f));
            Box(m.shoulder, "Boom", new Vector3(0f, 0f, L1 / 2f), new Vector3(0.1f, 0.1f, L1 + 0.08f), Crane);
            Box(m.shoulder, "Ram", new Vector3(0f, -0.08f, 0.22f), new Vector3(0.05f, 0.05f, 0.42f), Metal);
            m.elbow = Group(m.shoulder, "Elbow", new Vector3(0f, 0f, L1));
            Box(m.elbow, "Jib", new Vector3(0.09f, 0f, L2 / 2f), new Vector3(0.08f, 0.08f, L2 + 0.06f), Crane * 0.85f);
            m.wrist = Group(m.elbow, "Grab", new Vector3(0.09f, 0f, L2));
            Box(m.wrist, "Grab head", new Vector3(0f, -0.04f, 0f), new Vector3(0.16f, 0.08f, 0.16f), Dark);
            m.jawL = Group(m.wrist, "Jaw", new Vector3(-0.06f, -0.08f, 0f));
            Box(m.jawL, "Jaw", new Vector3(0f, -0.11f, 0f), new Vector3(0.04f, 0.22f, 0.13f), Dark);
            m.jawR = Group(m.wrist, "Jaw", new Vector3(0.06f, -0.08f, 0f));
            Box(m.jawR, "Jaw", new Vector3(0f, -0.11f, 0f), new Vector3(0.04f, 0.22f, 0.13f), Dark);
            var cc = Box(m.wrist, "Held chunk", new Vector3(0f, -0.19f, 0f), new Vector3(0.15f, 0.13f, 0.15f), Metal, new Vector3(15f, 30f, 10f));
            m.clawChunk = cc.transform;
            m.clawChunkR = cc.GetComponent<Renderer>();
            cc.SetActive(false);

            // Pool of chunks that fall into the bed (harvest toss) or out of it (unloading).
            m.poolT = new Transform[PoolSize];
            m.poolR = new Renderer[PoolSize];
            m.poolVel = new Vector3[PoolSize];
            m.poolSpin = new Vector3[PoolSize];
            m.poolFloor = new float[PoolSize];
            m.poolRest = new float[PoolSize];
            m.poolLive = new bool[PoolSize];
            m.poolIntoBed = new bool[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var c = Box(body, "Scrap chunk", Vector3.zero, new Vector3(0.14f, 0.12f, 0.15f), Metal);
                m.poolT[i] = c.transform;
                m.poolR[i] = c.GetComponent<Renderer>();
                c.SetActive(false);
            }

            // Grab tip, contact flash and the spark pool.
            m.tip = Group(m.wrist, "Grab tip", new Vector3(0f, -0.3f, 0f));
            var fl = GlowPart(PrimitiveType.Cube, m.tip, "Weld flash", Vector3.zero, Vector3.one * 0.1f, FlashWhite);
            m.flash = fl.transform;
            m.flashR = fl.GetComponent<Renderer>();
            m.flashR.enabled = false;
            m.sparkT = new Transform[SparkCount];
            m.sparkVel = new Vector3[SparkCount];
            m.sparkLife = new float[SparkCount];
            m.sparkMax = new float[SparkCount];
            for (int i = 0; i < SparkCount; i++)
            {
                var sp = GlowPart(PrimitiveType.Cube, body, "Spark", Vector3.zero, Vector3.one * 0.04f, SparkHot);
                m.sparkT[i] = sp.transform;
                sp.SetActive(false);
            }

            m.cargoMat = m.heapR.sharedMaterial;
            m.ApplyPose();
            return m;
        }

        // ---------------- The Blender scavenger (Art/Scavenger.blend): a tracked salvage hauler ----------------
        // Parts (origin = pivot): SV_Bin tips back on its rear hinge to dump; SV_Heap (in the bin) grows with the load;
        // SV_Boom pitches the big front claw arm, SV_Claw is its head with three jaws (SV_Jaw1-3, hinged on their own X)
        // and the torch flame (SV_Torch); SV_Arm2 is the small manipulator; SV_Beacon blinks while it works.
        bool imported;
        Transform iBin, iHeap, iBoom, iClaw, iArm2;
        Transform[] iJaw;
        Quaternion[] iJawRest;
        Renderer iTorch, iBeacon;
        float iBoomPitch, iBinPitch, iJawOpen, iHeapShown;

        // Signs and sizes of the moves (degrees); tuned to the model.
        const float BoomDown = 50f, BoomBuild = 18f, BinTip = 52f, JawSwing = 28f;

        static ScavengerModel BuildImported(Transform body, Color team)
        {
            var m = new ScavengerModel { body = body, imported = true };
            var root = ImportedModel.Spawn("Scavenger", body, 1f, 0f);
            System.Func<string, Transform, string, Transform> grp = (n, parent, label) =>
            {
                var t = ImportedModel.FindDeep(body, n);   // (parts already regrouped have moved out of root)
                return t != null ? ImportedModel.Regroup(t, parent, label) : null;
            };
            m.iBin = grp("SV_Bin", body, "Bin");
            m.iHeap = m.iBin != null ? grp("SV_Heap", m.iBin, "Heap") : null;
            m.iBoom = grp("SV_Boom", body, "Boom");
            m.iClaw = m.iBoom != null ? grp("SV_Claw", m.iBoom, "Claw") : null;
            m.iArm2 = grp("SV_Arm2", body, "Arm2");
            var groups = new System.Collections.Generic.List<Transform> { root };
            foreach (var g in new[] { m.iBin, m.iHeap, m.iBoom, m.iClaw, m.iArm2 }) if (g != null) groups.Add(g);
            ImportedModel.Finish("Scavenger", team, groups.ToArray(), "SV_Jaw1", "SV_Jaw2", "SV_Jaw3", "SV_Torch", "SV_Beacon");
            m.iJaw = new Transform[3];
            m.iJawRest = new Quaternion[3];
            for (int i = 0; i < 3; i++)
            {
                m.iJaw[i] = ImportedModel.FindDeep(body, "SV_Jaw" + (i + 1));
                if (m.iJaw[i] != null) m.iJawRest[i] = m.iJaw[i].localRotation;
            }
            var torch = ImportedModel.FindDeep(body, "SV_Torch");
            m.iTorch = torch != null ? torch.GetComponent<Renderer>() : null;
            var beacon = ImportedModel.FindDeep(body, "SV_Beacon");
            m.iBeacon = beacon != null ? beacon.GetComponent<Renderer>() : null;
            m.TickImported(0f, ScavengerAction.Idle, 0f, 0f);
            return m;
        }

        void TickImported(float dt, ScavengerAction action, float fill, float unload)
        {
            float k = 1f - Mathf.Exp(-dt * 8f);   // easing
            float boom = 0f, bin = 0f, jaw = 0.35f;
            bool torchOn = false;
            switch (action)
            {
                case ScavengerAction.Harvesting:
                {
                    // Reach down, bite, lift: once every Period seconds.
                    float c = (time / Period) % 1f;
                    boom = BoomDown * Mathf.Sin(Mathf.Clamp01(c / 0.8f) * Mathf.PI);
                    jaw = c < 0.35f ? 1f : c < 0.5f ? 1f - (c - 0.35f) / 0.15f : 0.05f;
                    break;
                }
                case ScavengerAction.Unloading:
                    // Tip the bin back, hold while it empties, then settle.
                    bin = BinTip * Mathf.Clamp01(unload / 0.25f) * Mathf.Clamp01((1f - unload) / 0.2f);
                    jaw = 0.2f;
                    break;
                case ScavengerAction.Building:
                    boom = BoomBuild + 3f * Mathf.Sin(time * 9f);
                    jaw = 0.6f;
                    torchOn = Mathf.PerlinNoise(time * 14f, 0.3f) > 0.35f;
                    break;
            }
            if (dt <= 0f) k = 1f;
            iBoomPitch = Mathf.Lerp(iBoomPitch, boom, k);
            iBinPitch = Mathf.Lerp(iBinPitch, bin, k * 0.6f);
            iJawOpen = Mathf.Lerp(iJawOpen, jaw, k * 1.5f);
            if (iBoom != null) iBoom.localRotation = Quaternion.Euler(iBoomPitch, 0f, 0f);
            if (iBin != null) iBin.localRotation = Quaternion.Euler(-iBinPitch, 0f, 0f);
            for (int i = 0; i < 3; i++)
                if (iJaw[i] != null) iJaw[i].localRotation = iJawRest[i] * Quaternion.Euler(iJawOpen * JawSwing, 0f, 0f);
            if (iArm2 != null) iArm2.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 0.7f) * (action == ScavengerAction.Idle ? 15f : 45f), 0f);

            // The load: the heap grows with fill and drains while tipping.
            float heap = action == ScavengerAction.Unloading ? fill * Mathf.Clamp01(1f - (unload - 0.2f) / 0.6f) : fill;
            iHeapShown = Mathf.Lerp(iHeapShown, heap, dt <= 0f ? 1f : k * 0.5f);
            if (iHeap != null)
            {
                bool show = iHeapShown > 0.03f;
                if (iHeap.gameObject.activeSelf != show) iHeap.gameObject.SetActive(show);
                iHeap.localScale = new Vector3(1f, Mathf.Max(0.05f, iHeapShown), 1f);
            }
            if (iTorch != null)
            {
                if (iTorch.enabled != torchOn) iTorch.enabled = torchOn;
                if (torchOn) iTorch.transform.localScale = Vector3.one * (0.8f + 0.4f * Mathf.PerlinNoise(time * 20f, 1f));
            }
            if (iBeacon != null)
            {
                bool on = action != ScavengerAction.Idle ? (time % 0.8f) < 0.4f : (time % 2.4f) < 0.25f;
                if (iBeacon.enabled != on) iBeacon.enabled = on;
            }
        }

        /// <summary>Per frame. fill: 0..1 of capacity; unloadFraction: 0..1 progress of the current unload.</summary>
        public void Tick(float dt, ScavengerAction action, float fill, Color cargoColor, float unloadFraction)
        {
            time += dt;
            if (imported) { TickImported(dt, action, fill, Mathf.Clamp01(unloadFraction)); return; }
            if (action != last)
            {
                if (action == ScavengerAction.Harvesting) cycle = 0.1f;   // start by swinging out
                if (action == ScavengerAction.Unloading) dumpTimer = 0f;
                last = action;
            }
            if (cargoColor != shownColor)
            {
                shownColor = cargoColor;
                cargoMat = Visuals.MakeMaterial(cargoColor);
                heapR.sharedMaterial = cargoMat;
                lumpR.sharedMaterial = cargoMat;
                clawChunkR.sharedMaterial = cargoMat;
            }
            float u = Mathf.Clamp01(unloadFraction);

            // Crane target pose.
            float ty, t1, t2, tj;
            bool holding = false, release = false;
            switch (action)
            {
                case ScavengerAction.Harvesting:
                {
                    float prev = cycle;
                    cycle += dt / Period;
                    if (cycle >= 1f) cycle -= 1f;
                    release = prev < ReleaseAt && cycle >= ReleaseAt;
                    holding = cycle >= GrabAt && cycle < ReleaseAt;
                    HarvestPose(cycle, out ty, out t1, out t2, out tj);
                    break;
                }
                case ScavengerAction.Unloading:
                    ty = 90f; t1 = -8f; t2 = -72f; tj = 1f;        // parked low on the right, grab on the ground, clear of the bed
                    break;
                case ScavengerAction.Building:
                {
                    float tap = Mathf.Abs(Mathf.Sin(time * TapSpeed));
                    ty = 15f; tj = 0.35f;
                    IK(1.05f, -0.5f - 0.1f * tap * tap, out t1, out t2);
                    break;
                }
                default:
                    ty = 180f; t1 = 14f; t2 = -177f; tj = 0f;      // folded flat over the bed front
                    break;
            }
            float k = 1f - Mathf.Exp(-12f * dt);
            yaw = Mathf.Lerp(yaw, ty, k);
            e1 = Mathf.Lerp(e1, t1, k);
            e2 = Mathf.Lerp(e2, t2, k);
            jaw = Mathf.Lerp(jaw, tj, 1f - Mathf.Exp(-18f * dt));

            // Bed: tips up fast, shakes while it pours, comes down near the end.
            // Bed: lifts over the cab quickly (starting a beat late so the crane is out of the way), holds and
            // shakes while it pours, comes back down near the end.
            float liftTarget = 0f, shake = 0f;
            if (action == ScavengerAction.Unloading)
            {
                if (u < 0.25f) liftTarget = Smooth((u - 0.04f) / 0.21f);
                else if (u < 0.75f) { liftTarget = 1f; shake = Mathf.Sin(time * 38f) * 1.5f; }
                else liftTarget = 1f - Smooth((u - 0.75f) / 0.25f);
            }
            lift = Mathf.Lerp(lift, liftTarget, 1f - Mathf.Exp(-10f * dt));
            bedPitch = shake * lift;

            // Heap follows fill, and empties with the unload.
            float shown = Mathf.Clamp01(fill);
            if (action == ScavengerAction.Unloading) shown = Mathf.Min(shown, 1f - Smooth((u - 0.25f) / 0.5f));
            heapFill = Mathf.Lerp(heapFill, shown, 1f - Mathf.Exp(-6f * dt));

            ApplyPose();

            bool showHeld = holding && clawChunk != null;
            if (clawChunk.gameObject.activeSelf != showHeld) clawChunk.gameObject.SetActive(showHeld);
            if (release)
            {
                // Drop the chunk from the grab into the bed; it vanishes into the heap when it lands.
                Vector3 p = body.InverseTransformPoint(clawChunk.position);
                Spawn(p, new Vector3(0f, -0.4f, 0f), 0.63f + HeapHeight(), true);
            }
            if (action == ScavengerAction.Unloading && u > 0.27f && u < 0.78f && lift > 0.85f && heapFill > 0.03f)
            {
                dumpTimer -= dt;
                if (dumpTimer <= 0f)
                {
                    dumpTimer = 0.1f;
                    // Off the front lip of the raised bed, forward and down past the bumper.
                    Vector3 lip = bed.localPosition + bed.localRotation * new Vector3(Random.Range(-0.3f, 0.3f), 0.08f, 0.95f);
                    Spawn(lip, new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(-0.2f, 0.3f), Random.Range(0.6f, 1.2f)), 0.065f, false);
                }
            }
            UpdatePool(dt);
            UpdateSparks(dt, action == ScavengerAction.Building);
        }

        /// <summary>The grab-and-toss loop: out to the right, down, grab, up, back over the bed, open.</summary>
        static void HarvestPose(float c, out float yawT, out float t1, out float t2, out float jawT)
        {
            // Key points in the crane's plane: r out from the column, h relative to the shoulder.
            const float bedR = 0.55f, bedH = 0.2f, upR = 0.95f, upH = -0.35f, downR = 1.0f, downH = -0.77f;
            float r, h;
            if (c < 0.3f)
            {
                float s = Smooth(c / 0.3f);
                yawT = Mathf.Lerp(180f, 90f, s); r = Mathf.Lerp(bedR, upR, s); h = Mathf.Lerp(bedH, upH, s); jawT = 1f;
            }
            else if (c < 0.45f)
            {
                float s = Smooth((c - 0.3f) / 0.15f);
                yawT = 90f; r = Mathf.Lerp(upR, downR, s); h = Mathf.Lerp(upH, downH, s); jawT = 1f;
            }
            else if (c < 0.55f)
            {
                yawT = 90f; r = downR; h = downH; jawT = 1f - Smooth((c - 0.45f) / 0.08f);
            }
            else if (c < 0.65f)
            {
                float s = Smooth((c - 0.55f) / 0.1f);
                yawT = 90f; r = Mathf.Lerp(downR, upR, s); h = Mathf.Lerp(downH, upH, s); jawT = 0f;
            }
            else if (c < 0.85f)
            {
                float s = Smooth((c - 0.65f) / 0.2f);
                yawT = Mathf.Lerp(90f, 180f, s); r = Mathf.Lerp(upR, bedR, s); h = Mathf.Lerp(upH, bedH, s); jawT = 0f;
            }
            else
            {
                yawT = 180f; r = bedR; h = bedH; jawT = Smooth((c - 0.85f) / 0.05f);
            }
            IK(r, h, out t1, out t2);
        }

        /// <summary>Two-link IK (elbow up) in the crane's vertical plane: boom elevations in degrees.</summary>
        static void IK(float r, float h, out float a1, out float a2)
        {
            float d = Mathf.Clamp(Mathf.Sqrt(r * r + h * h), Mathf.Abs(L1 - L2) + 0.01f, L1 + L2 - 0.001f);
            float baseAngle = Mathf.Atan2(h, r);
            float off = Mathf.Acos(Mathf.Clamp((L1 * L1 + d * d - L2 * L2) / (2f * L1 * d), -1f, 1f));
            float b1 = baseAngle + off;
            float ex = L1 * Mathf.Cos(b1), ey = L1 * Mathf.Sin(b1);
            a1 = b1 * Mathf.Rad2Deg;
            a2 = Mathf.Atan2(h - ey, r - ex) * Mathf.Rad2Deg;
        }

        void ApplyPose()
        {
            slew.localRotation = Quaternion.Euler(0f, yaw, 0f);
            shoulder.localRotation = Quaternion.Euler(-e1, 0f, 0f);
            elbow.localRotation = Quaternion.Euler(e1 - e2, 0f, 0f);
            wrist.localRotation = Quaternion.Euler(e2, 0f, 0f);     // grab always hangs straight down
            float j = Mathf.Lerp(-12f, 30f, jaw);
            jawR.localRotation = Quaternion.Euler(0f, 0f, j);
            jawL.localRotation = Quaternion.Euler(0f, 0f, -j);

            BedPose(lift, out Vector3 bedPos, out float pitch);
            pitch += bedPitch;
            bed.localPosition = bedPos;
            bed.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            frontWall.localRotation = Quaternion.Euler(-2.5f * Mathf.Max(0f, pitch), 0f, 0f); // swings up and open, clear of the pour
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.52f : 0.52f;
                Vector3 a = new Vector3(x, 0.55f, -0.75f);                                    // pin on the chassis tail
                Vector3 b = bedPos + bed.localRotation * new Vector3(x, 0.08f, 0.35f);        // pin on the bed's flank
                Vector3 d = b - a;
                float len = d.magnitude;
                Quaternion look = Quaternion.LookRotation(d / len);
                ramSleeve[i].localPosition = a + d * (0.15f / len);
                ramSleeve[i].localRotation = look;
                ramRod[i].localPosition = (a + b) * 0.5f;
                ramRod[i].localRotation = look;
                ramRod[i].localScale = new Vector3(0.04f, 0.04f, len);
            }

            bool heapOn = heapFill > 0.02f;
            if (heap.gameObject.activeSelf != heapOn) heap.gameObject.SetActive(heapOn);
            if (heapOn) heap.localScale = new Vector3(1f, HeapHeight(), 1f);
        }

        /// <summary>
        /// Bed path for lift 0..1 (origin = the bed's rear-bottom edge). First straight up until its floor clears the
        /// crane column and cab roof (y 1.38), then forward over the cab while pitching nose-down to DumpPitch, so the
        /// front lip ends up ahead of and above the bumper (about z 1.13, y 1.24).
        /// </summary>
        static void BedPose(float s, out Vector3 pos, out float pitch)
        {
            const float split = 0.45f, upY = 1.38f, topY = 1.79f, topZ = 0.35f;
            if (s <= split)
            {
                float a = Mathf.Clamp01(s / split);
                pos = new Vector3(0f, Mathf.Lerp(BedRest.y, upY, a), BedRest.z);
                pitch = 0f;
            }
            else
            {
                float b = Mathf.Clamp01((s - split) / (1f - split));
                pos = new Vector3(0f, Mathf.Lerp(upY, topY, b), Mathf.Lerp(BedRest.z, topZ, b));
                pitch = DumpPitch * b;
            }
        }

        float HeapHeight() => 0.04f + 0.3f * heapFill;

        void Spawn(Vector3 pos, Vector3 vel, float floor, bool intoBed)
        {
            for (int i = 0; i < PoolSize; i++)
            {
                if (poolLive[i]) continue;
                poolLive[i] = true;
                poolIntoBed[i] = intoBed;
                poolVel[i] = vel;
                poolSpin[i] = new Vector3(Random.Range(-400f, 400f), Random.Range(-300f, 300f), Random.Range(-400f, 400f));
                poolFloor[i] = floor;
                poolRest[i] = 0.8f;
                var t = poolT[i];
                t.localPosition = pos;
                t.localRotation = Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f);
                if (poolR[i].sharedMaterial != cargoMat) poolR[i].sharedMaterial = cargoMat;
                t.gameObject.SetActive(true);
                return;
            }
        }

        void UpdatePool(float dt)
        {
            for (int i = 0; i < PoolSize; i++)
            {
                if (!poolLive[i]) continue;
                var t = poolT[i];
                Vector3 p = t.localPosition;
                if (p.y > poolFloor[i])
                {
                    poolVel[i].y -= 9.8f * dt;
                    p += poolVel[i] * dt;
                    t.localRotation = Quaternion.Euler(poolSpin[i] * dt) * t.localRotation;
                    if (p.y <= poolFloor[i])
                    {
                        p.y = poolFloor[i];
                        if (poolIntoBed[i]) poolRest[i] = 0f;   // merges into the heap
                    }
                    t.localPosition = p;
                }
                else
                {
                    poolRest[i] -= dt;
                }
                if (poolRest[i] <= 0f)
                {
                    poolLive[i] = false;
                    t.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Strikes happen where the tap wave bottoms out (|sin| = 1, every pi/TapSpeed s); the eased grab lags the target
        /// by ~0.08 s, so the burst fires a little after the target's lowest point, when the grab actually hits.
        /// </summary>
        void UpdateSparks(float dt, bool building)
        {
            if (building)
            {
                float prev = tapPhase;
                tapPhase = Mathf.Repeat(time * TapSpeed, Mathf.PI);
                const float strike = Mathf.PI * 0.5f + 0.36f;
                bool struck = prev < strike && tapPhase >= strike;
                if (struck)
                {
                    flashTime = 0.09f;
                    Vector3 at = body.InverseTransformPoint(tip.position);
                    int burst = Random.Range(4, 7);
                    for (int i = 0; i < SparkCount && burst > 0; i++)
                    {
                        if (sparkLife[i] > 0f) continue;
                        burst--;
                        float life = Random.Range(0.3f, 0.6f);
                        sparkLife[i] = life;
                        sparkMax[i] = life;
                        sparkVel[i] = new Vector3(Random.Range(-1.3f, 1.3f), Random.Range(0.5f, 1.8f), Random.Range(-1.3f, 1.3f));
                        var t = sparkT[i];
                        t.localPosition = at;
                        t.localScale = Vector3.one * 0.04f;
                        t.gameObject.SetActive(true);
                    }
                }
            }
            else flashTime = 0f;

            // Contact flash: on briefly after each strike, flickering in size.
            flashTime -= dt;
            bool flashOn = flashTime > 0f;
            if (flashR.enabled != flashOn) flashR.enabled = flashOn;
            if (flashOn) flash.localScale = Vector3.one * Random.Range(0.06f, 0.14f);

            // Live sparks finish their flight even after building stops.
            for (int i = 0; i < SparkCount; i++)
            {
                if (sparkLife[i] <= 0f) continue;
                sparkLife[i] -= dt;
                var t = sparkT[i];
                if (sparkLife[i] <= 0f)
                {
                    t.gameObject.SetActive(false);
                    continue;
                }
                sparkVel[i].y -= 9.8f * dt;
                Vector3 p = t.localPosition + sparkVel[i] * dt;
                if (p.y < 0.02f)
                {
                    p.y = 0.02f;
                    sparkVel[i] = new Vector3(sparkVel[i].x * 0.5f, -sparkVel[i].y * 0.3f, sparkVel[i].z * 0.5f);   // skitter
                }
                t.localPosition = p;
                t.localScale = Vector3.one * (0.012f + 0.03f * sparkLife[i] / sparkMax[i]);
            }
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
