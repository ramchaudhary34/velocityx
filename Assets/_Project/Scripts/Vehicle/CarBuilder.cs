using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    public enum CarRole { Display, Player, AI, Traffic }

    /// <summary>
    /// Builds a complete car (body, glass, lights, wheels, interior and, if needed,
    /// physics) from a <see cref="VehicleData"/> asset. Meshes are cached per model.
    /// </summary>
    public static class CarBuilder
    {
        const float Deg = Mathf.Deg2Rad;
        static readonly Dictionary<string, Dictionary<string, Mesh>> cache = new Dictionary<string, Dictionary<string, Mesh>>();

        public static int VehicleLayer => LayerMask.NameToLayer("Vehicle") >= 0 ? LayerMask.NameToLayer("Vehicle") : 0;

        public static GameObject Build(VehicleData d, CarCustomization c, CarRole role)
        {
            var root = new GameObject("Car_" + d.id);
            var rig = root.AddComponent<CarRig>();
            rig.data = d;
            rig.shape = new CarShape(d);
            var shape = rig.shape;

            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            rig.model = model;

            // ---------- materials (instances so each car can have its own colours)
            rig.paint = CarMaterials.Instance(CarMaterials.PaintTemplate);
            rig.stripe = CarMaterials.Instance(CarMaterials.PaintTemplate);
            rig.rim = CarMaterials.Instance("VX_Chrome");
            rig.caliper = CarMaterials.Instance("VX_Caliper");
            rig.glass = CarMaterials.Instance("VX_Glass");
            rig.headlight = CarMaterials.Instance("VX_Headlight");
            rig.taillight = CarMaterials.Instance("VX_Taillight");

            bool imported = d.modelPrefab != null;
            if (imported) BuildImported(rig, model, d);
            else BuildGenerated(rig, model, d, c, shape);

            // Camera anchors
            float driverX = -0.37f * (d.width / 2f);
            rig.cockpitPoint = new GameObject("CockpitCam").transform;
            rig.cockpitPoint.SetParent(root.transform, false);
            rig.cockpitPoint.localPosition = new Vector3(driverX, shape.DriverEyeHeight, shape.DriverZ + 0.05f);
            rig.bumperPoint = new GameObject("BumperCam").transform;
            rig.bumperPoint.SetParent(root.transform, false);
            rig.bumperPoint.localPosition = new Vector3(0, shape.Top(0.97f) * 0.75f, d.length * 0.5f + 0.05f);

            // Exhaust anchors (flames, smoke)
            var ex = new List<Transform>();
            foreach (var p in ExhaustPositions(d, shape))
            {
                var t = new GameObject("Exhaust").transform;
                t.SetParent(root.transform, false);
                t.localPosition = p + new Vector3(0, 0, -0.05f);
                t.localRotation = Quaternion.LookRotation(Vector3.back);
                ex.Add(t);
            }
            rig.exhausts = ex.ToArray();

            if (!imported) BuildWheels(rig, model, d, c, shape);
            AddUnderglowAndLights(root, rig, model, d, shape, role);

            rig.ApplyCustomization(c);
            rig.SetTaillights(0.5f);
            rig.SetHeadlights(0.3f, false);

            if (role != CarRole.Display) AddPhysics(root, rig, d, shape, role);
            rig.SetLayer(VehicleLayer);
            return root;
        }

        /// <summary>
        /// Uses a licensed 3D model instead of the generated body. Materials whose names contain
        /// "paint"/"body", "headlight", "taillight"/"brake" or "glass" become the customisable
        /// instances; wheels named Wheel_FL/FR/RL/RR are re-parented under steer and spin pivots.
        /// </summary>
        static void BuildImported(CarRig rig, Transform model, VehicleData d)
        {
            var inst = Object.Instantiate(d.modelPrefab, model);
            inst.name = "ImportedModel";
            inst.transform.localPosition = d.modelOffset;
            inst.transform.localRotation = Quaternion.Euler(0, d.modelYaw, 0);
            var shared = new Dictionary<Material, Material>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                rig.Register(r);
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox;
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k];
                    if (m == null) continue;
                    if (shared.TryGetValue(m, out var mapped)) { mats[k] = mapped; continue; }
                    string n = m.name.ToLowerInvariant();
                    Material rep = null;
                    // Customisable parts use the rig's own material instances (paint shader, tint, lights).
                    if (n.Contains("paint") || n.Contains("body")) rep = rig.paint;
                    else if (n.Contains("taillight") || n.Contains("rearlight")) rep = rig.taillight;
                    else if (n.Contains("headlight") || n.Contains("frontlight")) rep = rig.headlight;
                    else if (n.Contains("glass") || n.Contains("window")) rep = rig.glass;
                    else if (n.Contains("caliper")) rep = rig.caliper;
                    else if (n.Contains("rim")) rep = rig.rim;
                    if (rep != null) { shared[m] = rep; mats[k] = rep; }
                }
                r.sharedMaterials = mats;
            }

            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                var wheel = FindDeep(inst.transform, "Wheel_" + names[i]);
                var pivot = new GameObject("Wheel_" + names[i]).transform;
                pivot.SetParent(model, false);
                var spin = new GameObject("Spin").transform;
                if (wheel != null)
                {
                    Vector3 lp = model.InverseTransformPoint(wheel.position);
                    pivot.localPosition = new Vector3(lp.x, d.wheelRadius, lp.z);
                    var mount = new GameObject("Mount").transform;
                    mount.SetParent(pivot, false);
                    spin.SetParent(mount, false);
                    spin.position = wheel.position;
                    wheel.SetParent(spin, true);
                    // Brake calipers steer with the wheel but do not spin.
                    var caliper = FindDeep(inst.transform, "Caliper_" + names[i]);
                    if (caliper != null) caliper.SetParent(mount, true);
                }
                else
                {
                    Debug.LogWarning($"[VX] {d.id}: no child named Wheel_{names[i]} in the imported model; that wheel will not turn.");
                    var shape = rig.shape;
                    bool front = i < 2, left = i % 2 == 0;
                    pivot.localPosition = new Vector3(left ? -shape.trackHalf : shape.trackHalf, d.wheelRadius, front ? shape.frontAxleZ : shape.rearAxleZ);
                    spin.SetParent(pivot, false);
                }
                rig.wheelPivots[i] = pivot;
                rig.wheelSpins[i] = spin;
            }
            // Keep the rig's other material slots valid so customisation never hits null.
            if (rig.paint == null) rig.paint = CarMaterials.Instance(CarMaterials.PaintTemplate);
        }

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
                if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        static void BuildGenerated(CarRig rig, Transform model, VehicleData d, CarCustomization c, CarShape shape)
        {
            var blackGloss = CarMaterials.Template("VX_BlackGloss");
            var blackMatte = CarMaterials.Template("VX_BlackMatte");
            var chrome = CarMaterials.Template("VX_ChromeStatic");
            var interior = CarMaterials.Template("VX_Interior");
            var lens = CarMaterials.Template("VX_LightHousing");
            int spoiler = c.spoiler < 0 ? d.stockSpoiler : c.spoiler;
            var parts = GetBodyMeshes(d, shape, spoiler, c.stripe);
            AddPart(rig, model, "Body", parts["paint"], rig.paint);
            if (parts.TryGetValue("stripe", out var stripeMesh)) AddPart(rig, model, "Stripes", stripeMesh, rig.stripe);
            AddPart(rig, model, "Glass", parts["glass"], rig.glass, false);
            AddPart(rig, model, "Trim", parts["black"], blackGloss);
            AddPart(rig, model, "Underbody", parts["matte"], blackMatte, false);
            AddPart(rig, model, "LightHousings", parts["housing"], lens, false);
            AddPart(rig, model, "Headlights", parts["head"], rig.headlight, false);
            AddPart(rig, model, "Taillights", parts["tail"], rig.taillight, false);
            AddPart(rig, model, "Chrome", parts["chrome"], chrome, false);
            AddPart(rig, model, "Interior", parts["interior"], interior, false);

            // Steering wheel (separate so it can turn)
            var sw = new GameObject("SteeringWheel").transform;
            sw.SetParent(model, false);
            float driverX = -0.37f * (d.width / 2f);
            float swY = shape.Top(shape.CabinT(0.62f)) - 0.02f;
            sw.localPosition = new Vector3(driverX, swY, shape.DriverZ + 0.52f);
            sw.localRotation = Quaternion.Euler(-24f, 0, 0);
            AddPart(rig, sw, "Wheel", GetCached(d.id, "steer", () => SteeringWheelMesh()), interior, false);
            rig.steeringWheel = sw;
        }

        static void BuildWheels(CarRig rig, Transform model, VehicleData d, CarCustomization c, CarShape shape)
        {
            var rubber = CarMaterials.Template("VX_Rubber");
            var disc = CarMaterials.Template("VX_BrakeDisc");
            string rimKey = "rim" + c.rimStyle;
            Mesh tireMesh = GetCached(d.id, "tire", () => TireMesh(d.wheelRadius, d.tireWidth));
            Mesh rimMesh = GetCached(d.id, rimKey, () => RimMesh(d.wheelRadius, d.tireWidth, c.rimStyle));
            Mesh discMesh = GetCached(d.id, "disc", () => DiscMesh(d.wheelRadius, d.tireWidth));
            Mesh caliperMesh = GetCached(d.id, "caliper", () => CaliperMesh(d.wheelRadius, d.tireWidth));
            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                var pivot = new GameObject("Wheel_" + names[i]).transform;
                pivot.SetParent(model, false);
                pivot.localPosition = new Vector3(left ? -shape.trackHalf : shape.trackHalf, d.wheelRadius, front ? shape.frontAxleZ : shape.rearAxleZ);
                var mount = new GameObject("Mount").transform;   // mirrors the left wheels so the rim faces out
                mount.SetParent(pivot, false);
                if (left) mount.localRotation = Quaternion.Euler(0, 180, 0);
                var spin = new GameObject("Spin").transform;
                spin.SetParent(mount, false);
                AddPart(rig, spin, "Tire", tireMesh, rubber, false);
                AddPart(rig, spin, "Rim", rimMesh, rig.rim, false);
                AddPart(rig, spin, "Disc", discMesh, disc, false);
                AddPart(rig, mount, "Caliper", caliperMesh, rig.caliper, false);
                rig.wheelPivots[i] = pivot;
                rig.wheelSpins[i] = spin;
            }
        }

        static void AddUnderglowAndLights(GameObject root, CarRig rig, Transform model, VehicleData d, CarShape shape, CarRole role)
        {
            // ---------- neon underglow
            var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(glow.GetComponent<Collider>());
            glow.name = "Underglow";
            glow.transform.SetParent(model, false);
            glow.transform.localPosition = new Vector3(0, 0.03f, 0);
            glow.transform.localRotation = Quaternion.Euler(90, 0, 0);
            glow.transform.localScale = new Vector3(d.width * 0.95f, d.length * 0.85f, 1);
            var glowMat = CarMaterials.Instance("VX_Underglow");
            glow.GetComponent<Renderer>().sharedMaterial = glowMat;
            glow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rig.underglow = glow;
            if (role == CarRole.Player || role == CarRole.Display)
            {
                var l = new GameObject("UnderglowLight").AddComponent<Light>();
                l.transform.SetParent(glow.transform, false);
                l.transform.localPosition = new Vector3(0, 0, 0.2f);
                l.type = LightType.Point; l.range = 4.5f; l.intensity = 3f; l.shadows = LightShadows.None;
                rig.underglowLight = l;
            }

            // ---------- headlight beams (player only: real lights are expensive on mobile)
            if (role == CarRole.Player)
            {
                var beam = new GameObject("HeadlightBeam").AddComponent<Light>();
                beam.transform.SetParent(root.transform, false);
                beam.transform.localPosition = new Vector3(0, shape.Top(0.97f) - 0.05f, d.length * 0.5f - 0.1f);
                beam.transform.localRotation = Quaternion.Euler(7, 0, 0);
                beam.type = LightType.Spot; beam.spotAngle = 78; beam.innerSpotAngle = 35;
                beam.range = 90; beam.intensity = 60; beam.color = new Color(0.9f, 0.95f, 1f);
                beam.shadows = LightShadows.None;
                beam.enabled = false;
                rig.headlights = new[] { beam };
            }
        }

        static void AddPart(CarRig rig, Transform parent, string name, Mesh mesh, Material mat, bool shadows = true)
        {
            if (mesh == null || mesh.vertexCount == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox;
            rig.Register(r);
        }

        static Mesh GetCached(string id, string key, System.Func<Mesh> make)
        {
            if (!cache.TryGetValue(id, out var dict)) cache[id] = dict = new Dictionary<string, Mesh>();
            if (!dict.TryGetValue(key, out var m) || m == null) dict[key] = m = make();
            return m;
        }

        // ================================================================ physics

        static void AddPhysics(GameObject root, CarRig rig, VehicleData d, CarShape s, CarRole role)
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = d.massKg;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = role == CarRole.Player ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 0.6f;

            var pm = new PhysicsMaterial("CarBody") { dynamicFriction = 0.2f, staticFriction = 0.25f, bounciness = 0.05f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            var lower = root.AddComponent<BoxCollider>();
            float midTop = s.Top(0.5f);
            lower.center = new Vector3(0, (0.3f + midTop) * 0.5f, 0);
            lower.size = new Vector3(d.width * 0.94f, midTop - 0.3f, d.length * 0.95f);
            lower.sharedMaterial = pm;
            var cabin = root.AddComponent<BoxCollider>();
            float cz = (s.Z(d.cabinFront) + s.Z(d.cabinRear)) * 0.5f;
            cabin.center = new Vector3(0, (midTop + d.roofHeight) * 0.5f, cz);
            cabin.size = new Vector3(d.width * 0.7f, d.roofHeight - midTop, (d.cabinFront - d.cabinRear) * d.length * 0.8f);
            cabin.sharedMaterial = pm;

            var wheels = new WheelCollider[4];
            var wheelRoot = new GameObject("WheelColliders").transform;
            wheelRoot.SetParent(root.transform, false);
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("WC_" + i);
                go.transform.SetParent(wheelRoot, false);
                var p = rig.wheelPivots[i].localPosition;
                go.transform.localPosition = new Vector3(p.x, d.wheelRadius + 0.09f, p.z);
                var wc = go.AddComponent<WheelCollider>();
                wc.radius = d.wheelRadius;
                wc.mass = 22f;
                wc.suspensionDistance = 0.18f;
                wc.forceAppPointDistance = 0.12f;
                wc.wheelDampingRate = 0.35f;
                wheels[i] = wc;
            }

            var ctrl = root.AddComponent<CarController>();
            ctrl.Setup(rig, wheels, role);
            root.AddComponent<CarAudio>().Setup(ctrl, role);
            root.AddComponent<CarEffects>().Setup(ctrl, role);
        }

        // ================================================================ body

        static Dictionary<string, Mesh> GetBodyMeshes(VehicleData d, CarShape s, int spoiler, int stripe)
        {
            string key = $"body_{spoiler}_{stripe}";
            if (!cache.TryGetValue(d.id, out var dict)) cache[d.id] = dict = new Dictionary<string, Mesh>();
            if (dict.ContainsKey(key + "paint"))
            {
                var r = new Dictionary<string, Mesh>();
                foreach (var kv in dict) if (kv.Key.StartsWith(key)) r[kv.Key.Substring(key.Length)] = kv.Value;
                return r;
            }

            var paint = new MeshBuilder();
            var stripeB = new MeshBuilder();
            var glass = new MeshBuilder();
            var black = new MeshBuilder();
            var matte = new MeshBuilder();
            var housing = new MeshBuilder();
            var head = new MeshBuilder();
            var tail = new MeshBuilder();
            var chrome = new MeshBuilder();
            var interior = new MeshBuilder();

            System.Func<float, float, Vector3> body = s.Body;
            System.Func<float, Vector3> bodyIn = s.BodyCenter;
            System.Func<int, int, float> endDense = (i, n) => 0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / n);

            // Main shell
            paint.AddSurface(body, bodyIn, 0f, 1f, 0f, Mathf.PI * 2f, 150, 64, 0f, endDense, true);

            // Glasshouse and the painted roof panel on top of it
            System.Func<float, float, Vector3> cabin = s.Cabin;
            System.Func<float, Vector3> cabinIn = s.CabinCenter;
            glass.AddSurface(cabin, cabinIn, 0f, 1f, 0f, Mathf.PI, 60, 36);
            float ws = d.windscreenShare, rs = d.rearWindowShare;
            float roofStart = rs * 0.82f, roofEnd = 1f - ws * 0.9f;
            if (roofEnd > roofStart + 0.02f)
                paint.AddSurface(cabin, cabinIn, roofStart, roofEnd, 45 * Deg, 135 * Deg, 24, 20, 0.006f);
            // Window frames (A-pillars and sills) in black
            black.AddSurface(cabin, cabinIn, 0.02f, 0.98f, 0f, 9 * Deg, 40, 3, 0.004f);
            black.AddSurface(cabin, cabinIn, 0.02f, 0.98f, 171 * Deg, 180 * Deg, 40, 3, 0.004f);
            float aStart = 1f - ws * 0.98f;
            black.AddSurface(cabin, cabinIn, aStart, 0.985f, 34 * Deg, 44 * Deg, 24, 3, 0.005f);
            black.AddSurface(cabin, cabinIn, aStart, 0.985f, 136 * Deg, 146 * Deg, 24, 3, 0.005f);

            // Stripes
            if (stripe == 1)
            {
                foreach (var (a, b) in new[] { (77f, 84f), (96f, 103f) })
                {
                    stripeB.AddSurface(body, bodyIn, 0.015f, 0.985f, a * Deg, b * Deg, 90, 3, 0.003f, endDense);
                    if (roofEnd > roofStart) stripeB.AddSurface(cabin, cabinIn, roofStart, roofEnd, a * Deg, b * Deg, 24, 3, 0.009f);
                }
            }
            else if (stripe == 2)
            {
                stripeB.AddSurface(body, bodyIn, 0.015f, 0.985f, 80 * Deg, 100 * Deg, 90, 4, 0.003f, endDense);
                if (roofEnd > roofStart) stripeB.AddSurface(cabin, cabinIn, roofStart, roofEnd, 80 * Deg, 100 * Deg, 24, 4, 0.009f);
            }
            else if (stripe == 3)
            {
                stripeB.AddSurface(body, bodyIn, 0.12f, 0.9f, -6 * Deg, 4 * Deg, 60, 3, 0.003f);
                stripeB.AddSurface(body, bodyIn, 0.12f, 0.9f, 176 * Deg, 186 * Deg, 60, 3, 0.003f);
            }

            // Underbody tub (fills the space between the wheels so you cannot see through)
            float tubHalf = s.trackHalf - d.tireWidth * 0.5f - 0.06f;
            float tubTop = Mathf.Min(s.Top(0.5f) - 0.12f, 0.62f);
            matte.AddBox(new Vector3(0, (d.groundClearance + tubTop) * 0.5f, 0), new Vector3(tubHalf * 2, tubTop - d.groundClearance, d.length * 0.86f), Quaternion.identity);
            // Inner wheel-arch liners (dark, seen above the tyres)
            foreach (float az in new[] { s.frontAxleZ, s.rearAxleZ })
                foreach (float sx in new[] { -1f, 1f })
                {
                    float r = d.wheelRadius + 0.055f;
                    var m = Matrix4x4.Translate(new Vector3(sx * s.trackHalf, d.wheelRadius, az));
                    var liner = new List<Vector2> { new Vector2(-d.tireWidth * 0.75f, r), new Vector2(d.tireWidth * 0.75f, r) };
                    AddLatheDoubleSided(matte, liner, 20, m, -95, 95);
                }

            // Front grille / splitter, side intakes, diffuser
            black.AddSurface(body, bodyIn, 0.968f, 0.996f, 205 * Deg, 335 * Deg, 6, 24, 0.003f);
            matte.AddSurface(body, bodyIn, 0.012f, 0.05f, 200 * Deg, 340 * Deg, 6, 24, 0.003f);
            if (d.sideIntakes)
            {
                float t0 = Mathf.Max(0.12f, d.cabinRear - 0.14f), t1 = d.cabinRear + 0.02f;
                black.AddSurface(body, bodyIn, t0, t1, -24 * Deg, 6 * Deg, 14, 8, 0.003f);
                black.AddSurface(body, bodyIn, t0, t1, 174 * Deg, 204 * Deg, 14, 8, 0.003f);
            }
            if (d.hoodVents)
            {
                black.AddSurface(body, bodyIn, 0.8f, 0.88f, 62 * Deg, 78 * Deg, 6, 6, 0.003f);
                black.AddSurface(body, bodyIn, 0.8f, 0.88f, 102 * Deg, 118 * Deg, 6, 6, 0.003f);
            }
            // Rear engine-cover louvres on mid-engine cars
            if (d.cabinRear > 0.3f)
                for (int k = 0; k < 5; k++)
                {
                    float tt = 0.1f + k * (d.cabinRear - 0.16f) / 5f;
                    black.AddSurface(body, bodyIn, tt, tt + 0.012f, 66 * Deg, 114 * Deg, 2, 12, 0.003f);
                }

            // Headlights: black housing with a bright lens inside
            float hT0 = 0.952f, hT1 = 0.985f;
            var headRanges = d.headlightStyle switch
            {
                1 => new[] { (14f, 48f) },
                2 => new[] { (14f, 28f), (34f, 46f) },
                _ => new[] { (20f, 44f) },
            };
            foreach (var (a, b) in headRanges)
                foreach (bool mirror in new[] { false, true })
                {
                    float a0 = mirror ? 180 - b : a, a1 = mirror ? 180 - a : b;
                    housing.AddSurface(body, bodyIn, hT0 - 0.006f, hT1 + 0.005f, (a0 - 3) * Deg, (a1 + 3) * Deg, 6, 10, 0.002f);
                    head.AddSurface(body, bodyIn, hT0, hT1, a0 * Deg, a1 * Deg, 6, 10, 0.0045f);
                }
            // Taillights
            float tT0 = 0.006f, tT1 = 0.03f;
            var tailRanges = d.taillightStyle switch
            {
                1 => new[] { (22f, 34f), (42f, 54f), (126f, 138f), (146f, 158f) },
                2 => new[] { (14f, 62f), (118f, 166f) },
                _ => new[] { (18f, 162f) },
            };
            housing.AddSurface(body, bodyIn, tT0 - 0.004f, tT1 + 0.006f, 12 * Deg, 168 * Deg, 5, 40, 0.002f);
            foreach (var (a, b) in tailRanges)
                tail.AddSurface(body, bodyIn, tT0, tT1, a * Deg, b * Deg, 5, Mathf.Max(4, (int)((b - a) / 3)), 0.0045f);

            // Mirrors
            foreach (float sx in new[] { -1f, 1f })
            {
                float t = d.cabinFront - 0.03f;
                float y = s.Top(t) + 0.13f;
                float x = sx * (s.HalfWidth(t) * 0.86f + 0.11f);
                var prof = new List<Vector2>();
                for (int k = 0; k <= 8; k++)
                {
                    float a = Mathf.PI * k / 8f;
                    prof.Add(new Vector2(-Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f));
                }
                var m = Matrix4x4.TRS(new Vector3(x, y, s.Z(t)), Quaternion.Euler(0, 90, 0), new Vector3(0.12f, 0.08f, 0.2f));
                paint.AddLathe(prof, 12, m);
                black.AddBox(new Vector3(sx * (Mathf.Abs(x) - 0.07f), y - 0.06f, s.Z(t) + 0.02f), new Vector3(0.12f, 0.025f, 0.05f), Quaternion.identity);
            }

            // Spoilers
            AddSpoiler(d, s, spoiler, black, paint);

            // Exhaust tips
            foreach (var p in ExhaustPositions(d, s))
            {
                var prof = new List<Vector2> { new Vector2(-0.18f, 0.0f), new Vector2(-0.18f, 0.035f), new Vector2(0.0f, 0.042f), new Vector2(0.01f, 0.05f), new Vector2(0.012f, 0.04f), new Vector2(-0.05f, 0.032f) };
                var m = Matrix4x4.TRS(p, Quaternion.Euler(0, 90, 0), Vector3.one);
                chrome.AddLathe(prof, 16, m);
                matte.AddDisc(-0.05f, 0.033f, 12, m, true);
            }

            // Interior: seats, dash and console (seen through the glass and from the cockpit camera)
            float seatZ = s.DriverZ;
            float floorY = Mathf.Max(d.groundClearance + 0.12f, 0.25f);
            float beltY = s.Top(s.CabinT(0.5f));
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * 0.37f * (d.width / 2f);
                interior.AddBox(new Vector3(x, floorY + 0.1f, seatZ), new Vector3(0.48f, 0.14f, 0.5f), Quaternion.identity);
                interior.AddBox(new Vector3(x, floorY + 0.42f, seatZ - 0.26f), new Vector3(0.48f, 0.62f, 0.12f), Quaternion.Euler(-18, 0, 0));
            }
            interior.AddBox(new Vector3(0, beltY - 0.08f, seatZ + 0.78f), new Vector3(d.width * 0.78f, 0.18f, 0.42f), Quaternion.Euler(8, 0, 0));
            interior.AddBox(new Vector3(0, floorY + 0.18f, seatZ + 0.25f), new Vector3(0.22f, 0.3f, 0.9f), Quaternion.identity);
            interior.AddBox(new Vector3(0, floorY, seatZ + 0.1f), new Vector3(d.width * 0.82f, 0.04f, 1.8f), Quaternion.identity);

            var result = new Dictionary<string, Mesh>
            {
                ["paint"] = paint.ToMesh(d.id + "_paint"),
                ["glass"] = glass.ToMesh(d.id + "_glass"),
                ["black"] = black.ToMesh(d.id + "_black"),
                ["matte"] = matte.ToMesh(d.id + "_matte"),
                ["housing"] = housing.ToMesh(d.id + "_housing"),
                ["head"] = head.ToMesh(d.id + "_head"),
                ["tail"] = tail.ToMesh(d.id + "_tail"),
                ["chrome"] = chrome.ToMesh(d.id + "_chrome"),
                ["interior"] = interior.ToMesh(d.id + "_interior"),
            };
            if (!stripeB.IsEmpty) result["stripe"] = stripeB.ToMesh(d.id + "_stripe");
            foreach (var kv in result) dict[key + kv.Key] = kv.Value;
            return result;
        }

        static void AddSpoiler(VehicleData d, CarShape s, int type, MeshBuilder carbon, MeshBuilder paint)
        {
            if (type <= 0) return;
            float t = 0.06f;
            float deck = s.Top(t);
            float z = s.Z(t) + 0.06f;
            if (type == 1)
            {
                // Duck-tail lip
                carbon.AddBox(new Vector3(0, deck + 0.025f, s.Z(0.035f)), new Vector3(d.width * 0.82f, 0.035f, 0.16f), Quaternion.Euler(-14, 0, 0));
                return;
            }
            float height = type == 3 ? 0.36f : 0.22f;
            float span = d.width * (type == 3 ? 0.94f : 0.84f);
            float chord = type == 3 ? 0.34f : 0.27f;
            float wingY = deck + height;
            // Main plane
            carbon.AddBox(new Vector3(0, wingY, z - 0.02f), new Vector3(span, 0.04f, chord), Quaternion.Euler(-8f, 0, 0));
            // Gurney flap
            carbon.AddBox(new Vector3(0, wingY + 0.03f, z - 0.02f - chord * 0.5f), new Vector3(span, 0.05f, 0.012f), Quaternion.identity);
            // End plates
            foreach (float sx in new[] { -1f, 1f })
                carbon.AddBox(new Vector3(sx * span * 0.5f, wingY - 0.02f, z - 0.02f), new Vector3(0.012f, 0.16f, chord + 0.06f), Quaternion.identity);
            // Pylons
            foreach (float sx in new[] { -1f, 1f })
                carbon.AddBox(new Vector3(sx * span * 0.28f, deck + height * 0.5f, z + 0.02f), new Vector3(0.025f, height + 0.04f, 0.14f), Quaternion.Euler(-12, 0, 0));
        }

        static List<Vector3> ExhaustPositions(VehicleData d, CarShape s)
        {
            float y = Mathf.Max(s.Bottom(0.03f) + 0.06f, 0.3f);
            float z = -d.length * 0.5f + 0.13f;
            var list = new List<Vector3>();
            switch (d.exhaustStyle)
            {
                case 1:
                    foreach (float x in new[] { -0.46f, -0.33f, 0.33f, 0.46f }) list.Add(new Vector3(x * d.width / 2f, y, z));
                    break;
                case 2:
                    float yh = s.Top(0.03f) - 0.18f;
                    list.Add(new Vector3(-0.07f, yh, z + 0.02f)); list.Add(new Vector3(0.07f, yh, z + 0.02f));
                    break;
                default:
                    list.Add(new Vector3(-0.42f * d.width / 2f, y, z)); list.Add(new Vector3(0.42f * d.width / 2f, y, z));
                    break;
            }
            return list;
        }

        static void AddLatheDoubleSided(MeshBuilder mb, List<Vector2> profile, int seg, Matrix4x4 m, float a0, float a1)
        {
            mb.AddLathe(profile, seg, m, true, a0, a1);
            var rev = new List<Vector2>(profile);
            rev.Reverse();
            mb.AddLathe(rev, seg, m, true, a0, a1);
        }

        // ================================================================ wheels

        static Mesh TireMesh(float R, float w)
        {
            float rim = R * 0.66f;
            var p = new List<Vector2>();
            // Inner sidewall (facing -X), tread, outer sidewall (facing +X)
            p.Add(new Vector2(-w * 0.44f, rim));
            p.Add(new Vector2(-w * 0.5f, rim + (R - rim) * 0.35f));
            p.Add(new Vector2(-w * 0.5f, R - 0.045f));
            p.Add(new Vector2(-w * 0.47f, R - 0.015f));
            p.Add(new Vector2(-w * 0.42f, R));
            for (int k = 0; k <= 6; k++) p.Add(new Vector2(Mathf.Lerp(-w * 0.38f, w * 0.38f, k / 6f), R + (k % 2 == 0 ? 0 : -0.002f)));
            p.Add(new Vector2(w * 0.42f, R));
            p.Add(new Vector2(w * 0.47f, R - 0.015f));
            p.Add(new Vector2(w * 0.5f, R - 0.045f));
            p.Add(new Vector2(w * 0.52f, rim + (R - rim) * 0.45f));
            p.Add(new Vector2(w * 0.46f, rim));
            var mb = new MeshBuilder();
            mb.AddLathe(p, 40, Matrix4x4.identity);
            return mb.ToMesh("Tire");
        }

        static Mesh RimMesh(float R, float w, int style)
        {
            float rim = R * 0.66f;
            var mb = new MeshBuilder();
            float face = w * 0.42f;
            // Lip and barrel
            var lip = new List<Vector2>
            {
                new Vector2(-w * 0.42f, rim - 0.012f),
                new Vector2(face - 0.03f, rim - 0.012f),
                new Vector2(face - 0.01f, rim - 0.004f),
                new Vector2(face + 0.008f, rim + 0.006f),
                new Vector2(face + 0.012f, rim - 0.01f),
                new Vector2(face, rim - 0.022f),
            };
            AddLatheDoubleSided(mb, lip, 40, Matrix4x4.identity, 0, 360);
            // Inner dark dish behind the spokes
            mb.AddDisc(-w * 0.2f, rim - 0.01f, 32, Matrix4x4.identity, true);
            // Hub
            var hub = new List<Vector2> { new Vector2(face - 0.08f, 0.075f), new Vector2(face - 0.02f, 0.075f), new Vector2(face - 0.01f, 0.06f), new Vector2(face - 0.005f, 0.0f) };
            mb.AddLathe(hub, 20, Matrix4x4.identity);

            float inner = 0.07f, outer = rim - 0.02f;
            float len = outer - inner;
            float mid = (inner + outer) * 0.5f;
            void Spoke(float angleDeg, float width, float twist, float rIn, float rOut, float depth)
            {
                float a = angleDeg * Deg;
                float m = (rIn + rOut) * 0.5f;
                Vector3 c = new Vector3(face - 0.035f - depth, Mathf.Cos(a) * m, Mathf.Sin(a) * m);
                var rot = Quaternion.AngleAxis(angleDeg, Vector3.right) * Quaternion.Euler(twist, 0, 0);
                mb.AddBox(c, new Vector3(0.03f, rOut - rIn, width), rot);
            }
            switch (style)
            {
                case 1: // mesh / cross-spoke
                    for (int i = 0; i < 10; i++)
                    {
                        Spoke(i * 36 + 7, 0.022f, 0, inner, outer, 0);
                        Spoke(i * 36 - 7, 0.022f, 0, inner, outer, 0.008f);
                    }
                    break;
                case 2: // turbine
                    for (int i = 0; i < 14; i++) Spoke(i * 360f / 14, 0.05f, 38, inner, outer, 0);
                    break;
                case 3: // split seven-spoke
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * 360f / 7;
                        Spoke(a, 0.05f, 0, inner, mid, 0);
                        Spoke(a + 6, 0.03f, 0, mid - 0.01f, outer, 0);
                        Spoke(a - 6, 0.03f, 0, mid - 0.01f, outer, 0);
                    }
                    break;
                default: // twin five-spoke
                    for (int i = 0; i < 5; i++)
                    {
                        Spoke(i * 72 + 5, 0.034f, 0, inner, outer, 0);
                        Spoke(i * 72 - 5, 0.034f, 0, inner, outer, 0);
                    }
                    break;
            }
            // Lug nuts
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72 * Deg + 36 * Deg;
                mb.AddBox(new Vector3(face - 0.012f, Mathf.Cos(a) * 0.05f, Mathf.Sin(a) * 0.05f), new Vector3(0.02f, 0.014f, 0.014f), Quaternion.identity);
            }
            return mb.ToMesh("Rim" + style);
        }

        static Mesh DiscMesh(float R, float w)
        {
            float r = R * 0.66f * 0.86f;
            var mb = new MeshBuilder();
            var p = new List<Vector2> { new Vector2(-0.015f, 0.09f), new Vector2(-0.015f, r), new Vector2(0.015f, r), new Vector2(0.015f, 0.09f) };
            var m = Matrix4x4.Translate(new Vector3(w * 0.42f - 0.12f, 0, 0));
            mb.AddLathe(p, 32, m, false);
            return mb.ToMesh("Disc");
        }

        static Mesh CaliperMesh(float R, float w)
        {
            float r = R * 0.66f * 0.78f;
            var mb = new MeshBuilder();
            float x = w * 0.42f - 0.12f;
            // Curved caliper made of a short thick arc at the rear-top of the disc
            var p = new List<Vector2> { new Vector2(x - 0.045f, r - 0.05f), new Vector2(x - 0.045f, r + 0.035f), new Vector2(x + 0.05f, r + 0.035f), new Vector2(x + 0.05f, r - 0.05f), new Vector2(x - 0.045f, r - 0.05f) };
            mb.AddLathe(p, 8, Matrix4x4.identity, false, -75, -25);
            return mb.ToMesh("Caliper");
        }

        static Mesh SteeringWheelMesh()
        {
            var mb = new MeshBuilder();
            // Torus: lathe of a small circle around the X axis, then turned to face the driver (Z)
            var p = new List<Vector2>();
            for (int k = 0; k <= 10; k++)
            {
                float a = Mathf.PI * 2 * k / 10f;
                p.Add(new Vector2(Mathf.Cos(a) * 0.017f, 0.18f + Mathf.Sin(a) * 0.017f));
            }
            var m = Matrix4x4.Rotate(Quaternion.Euler(0, 90, 0));
            mb.AddLathe(p, 28, m);
            mb.AddBox(new Vector3(0, 0, 0), new Vector3(0.3f, 0.04f, 0.03f), Quaternion.identity);
            mb.AddBox(new Vector3(0, -0.08f, 0), new Vector3(0.04f, 0.16f, 0.03f), Quaternion.identity);
            mb.AddBox(new Vector3(0, 0, 0.02f), new Vector3(0.1f, 0.08f, 0.05f), Quaternion.identity);
            return mb.ToMesh("SteeringWheel");
        }
    }
}
