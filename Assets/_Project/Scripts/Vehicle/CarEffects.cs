using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Visual feedback: brake and head lights, tyre smoke, rain spray,
    /// nitro flames and skid marks.
    /// </summary>
    public class CarEffects : MonoBehaviour
    {
        CarController car;
        ParticleSystem smoke, flames, snowSpray;
        bool player;
        float smokeAcc;
        int[] skidIds = { -1, -1, -1, -1 };
        int[] trackIds = { -1, -1, -1, -1 };
        Transform bodyShadow;
        readonly Transform[] wheelShadows = new Transform[4];
        Material contactMat;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        public static bool NightLights;     // set by EnvironmentController
        public static bool WetRoads;
        public static bool SnowGround;      // alpine tracks: off-road means deep snow

        public void Setup(CarController c, CarRole role)
        {
            car = c;
            player = role == CarRole.Player;
            smoke = MakeSmoke();
            flames = MakeFlames();
            snowSpray = MakeSnowSpray();
            MakeContactShadows();
        }

        // ------------------------------------------------------------------ contact shadows

        static Mesh quad;
        static Mesh Quad()
        {
            if (quad != null) return quad;
            quad = new Mesh { name = "ContactQuad" };
            quad.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.bounds = new Bounds(Vector3.zero, new Vector3(1, 0.2f, 1));
            return quad;
        }

        Transform ShadowQuad(string name, Vector3 size, float alpha)
        {
            var go = new GameObject(name);
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            var r = go.AddComponent<MeshRenderer>();
            var m = new Material(contactMat);
            m.SetColor("_BaseColor", new Color(0f, 0f, 0.01f, alpha));
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>
        /// Ambient-occlusion style shadows: a large soft patch under the body and a darker one where
        /// each tyre touches the ground. They follow the ground (road or snow) every frame.
        /// </summary>
        void MakeContactShadows()
        {
            contactMat = CarMaterials.Template("VX_ContactShadow");
            if (contactMat == null) return;
            var d = car.Data;
            bodyShadow = ShadowQuad("BodyContactShadow", new Vector3(d.width * 1.35f, 1f, d.length * 1.2f), 0.75f);
            for (int i = 0; i < 4; i++)
                wheelShadows[i] = ShadowQuad("WheelContactShadow", new Vector3(d.tireWidth * 2.2f, 1f, d.wheelRadius * 2.4f), 0.85f);
        }

        void LateUpdate()
        {
            if (car == null || bodyShadow == null) return;
            // Body: ground under the car's centre, ignoring cars
            int mask = ~(1 << CarBuilder.VehicleLayer);
            Vector3 origin = transform.position + Vector3.up * 1.5f;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 6f, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; RaycastHit ground = default;
            for (int k = 0; k < n; k++) if (hits[k].distance < best) { best = hits[k].distance; ground = hits[k]; }
            if (n > 0)
            {
                float height = best - 1.5f;   // how far the car is above the ground
                bodyShadow.gameObject.SetActive(height < 2.5f);
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, ground.normal);
                bodyShadow.SetPositionAndRotation(ground.point + ground.normal * 0.04f, Quaternion.LookRotation(fwd, ground.normal));
                float fade = Mathf.Clamp01(1f - height / 2.5f);
                bodyShadow.localScale = new Vector3(car.Data.width * 1.35f, 1f, car.Data.length * 1.2f) * Mathf.Lerp(1.3f, 1f, fade);
            }
            else bodyShadow.gameObject.SetActive(false);
            // Wheels: exactly at each tyre's contact point
            for (int i = 0; i < 4; i++)
            {
                var ws = wheelShadows[i];
                if (ws == null) continue;
                bool onGround = car.Wheels[i].GetGroundHit(out var h);
                ws.gameObject.SetActive(onGround);
                if (!onGround) continue;
                Vector3 f = Vector3.ProjectOnPlane(transform.forward, h.normal);
                ws.SetPositionAndRotation(h.point + h.normal * 0.045f, Quaternion.LookRotation(f, h.normal));
            }
        }

        /// <summary>Lumps of snow thrown up by the tyres; they arc up and fall back down.</summary>
        ParticleSystem MakeSnowSpray()
        {
            var go = new GameObject("SnowSpray");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.32f);
            main.startColor = new Color(0.95f, 0.97f, 1f, 0.9f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = player ? 700 : 250;
            main.gravityModifier = 1.4f;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = CarMaterials.Template("VX_Smoke");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        ParticleSystem MakeSmoke()
        {
            var go = new GameObject("TireSmoke");
            go.transform.SetParent(null);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new Color(0.85f, 0.85f, 0.88f, 0.35f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = player ? 300 : 120;
            main.gravityModifier = -0.02f;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.5f, 1, 3.2f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0.0f, 0), new GradientAlphaKey(0.6f, 0.1f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = CarMaterials.Template("VX_Smoke");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sortingFudge = 10;
            ps.Play();
            return ps;
        }

        ParticleSystem MakeFlames()
        {
            if (car.Rig.exhausts == null || car.Rig.exhausts.Length == 0) return null;
            var go = new GameObject("NitroFlames");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 0.6f, 1f), new Color(1f, 0.6f, 0.2f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 80;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = CarMaterials.Template("VX_Flame");
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 2.5f;
            r.velocityScale = 0.05f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        void Update()
        {
            if (car == null) return;
            var rig = car.Rig;
            // Lights
            bool braking = car.input.brake > 0.1f && !car.Reversing && car.SpeedKmh > 1f;
            rig.SetTaillights(braking || car.locked ? 2f : NightLights ? 1f : 0.35f);
            rig.SetHeadlights(NightLights ? 1f : 0.25f, player && NightLights);

            // Smoke / spray from slipping or wet wheels
            if (SettingsManager.Current.vegetation >= 0)
            {
                smokeAcc += Time.deltaTime;
                if (smokeAcc > 0.03f)
                {
                    smokeAcc = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        if (!car.WheelOnGround[i]) continue;
                        float slip = car.WheelSlip[i];
                        bool spray = WetRoads && car.SpeedKmh > 40f && i >= 2;
                        if (SnowGround && car.OffRoad)
                        {
                            EmitSnow(i);
                            continue;
                        }
                        // Light tyre smoke when braking very hard from high speed
                        bool brakeSmoke = car.input.brake > 0.9f && car.SpeedKmh > 110f && !car.OffRoad && i >= 2 && Random.value < 0.35f;
                        if ((slip > 0.55f && car.SpeedKmh > 8f && !car.OffRoad) || spray || brakeSmoke)
                        {
                            var w = car.Wheels[i];
                            var ep = new ParticleSystem.EmitParams
                            {
                                position = w.transform.position - transform.up * (w.radius * 0.8f) + Random.insideUnitSphere * 0.2f,
                                velocity = car.Body.linearVelocity * 0.15f + Vector3.up * 0.6f,
                                startColor = spray ? new Color(0.8f, 0.85f, 0.9f, 0.18f) : new Color(0.9f, 0.9f, 0.92f, 0.35f),
                            };
                            ep.applyShapeToPosition = false;
                            smoke.Emit(ep, 1);
                        }
                    }
                }
            }

            // Nitro flames
            if (flames != null && car.NitroActive)
            {
                foreach (var ex in rig.exhausts)
                {
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = transform.InverseTransformPoint(ex.position),
                        velocity = transform.InverseTransformDirection(-transform.forward) * Random.Range(6f, 10f),
                        applyShapeToPosition = false
                    };
                    flames.Emit(ep, 2);
                }
            }

            // Skid marks on tarmac; tyre tracks pressed into the snow off the road
            for (int i = 0; i < 4; i++)
            {
                bool inSnow = SnowGround && car.OffRoad && car.WheelOnGround[i] && car.SpeedKmh > 1.5f;
                if (inSnow && car.Wheels[i].GetGroundHit(out var sh))
                    trackIds[i] = Skidmarks.Snow.Add(sh.point + sh.normal * 0.025f, sh.normal, 1f, trackIds[i], car.Data.tireWidth * 1.05f);
                else trackIds[i] = -1;
                // Hard braking on tarmac leaves faint rubber even with ABS; real slides leave dark marks.
                bool hardBrake = car.input.brake > 0.7f && car.SpeedKmh > 45f && !car.Reversing;
                float slipMark = Mathf.Clamp01((car.WheelSlip[i] - 0.5f) * 1.5f);
                float brakeMark = hardBrake ? Mathf.Lerp(0.18f, 0.4f, Mathf.InverseLerp(45f, 200f, car.SpeedKmh)) : 0f;
                bool mark = car.WheelOnGround[i] && (car.WheelSlip[i] > 0.5f || hardBrake) && car.SpeedKmh > 6f && !car.OffRoad;
                if (mark && car.Wheels[i].GetGroundHit(out var hit))
                    skidIds[i] = Skidmarks.Instance.Add(hit.point + hit.normal * 0.02f, hit.normal, Mathf.Max(slipMark, brakeMark), skidIds[i], car.Data.tireWidth * 0.9f);
                else skidIds[i] = -1;
            }
        }

        /// <summary>Snow thrown up by one wheel: more with speed, wheelspin and braking.</summary>
        void EmitSnow(int i)
        {
            float speed = car.SpeedKmh;
            float slip = car.WheelSlip[i];
            bool braking = car.input.brake > 0.1f;
            float amount = Mathf.Clamp01(speed / 120f) + slip * 0.8f + (braking ? 0.6f : 0f);
            if (amount < 0.08f) return;
            var w = car.Wheels[i];
            Vector3 contact = w.transform.position - transform.up * (w.radius * 0.85f);
            Vector3 v = car.Body.linearVelocity;
            // Lumps: thrown backwards and up from the tyre
            int lumps = Mathf.CeilToInt(amount * (i >= 2 ? 4f : 2f));
            for (int k = 0; k < lumps; k++)
            {
                var ep = new ParticleSystem.EmitParams
                {
                    position = contact + Random.insideUnitSphere * 0.15f,
                    velocity = v * Random.Range(0.25f, 0.6f) - transform.forward * Random.Range(1f, 4f) * amount
                               + Vector3.up * Random.Range(1.5f, 4.5f) * Mathf.Min(1.4f, amount) + transform.right * Random.Range(-1.5f, 1.5f),
                    startSize = Random.Range(0.08f, 0.3f),
                    applyShapeToPosition = false,
                };
                snowSpray.Emit(ep, 1);
            }
            // Powder cloud hanging behind the car
            var cloud = new ParticleSystem.EmitParams
            {
                position = contact + Random.insideUnitSphere * 0.3f,
                velocity = v * 0.2f + Vector3.up * 0.8f,
                startColor = new Color(0.96f, 0.97f, 1f, Mathf.Clamp(amount * 0.45f, 0.1f, 0.5f)),
                startSize = Random.Range(1.2f, 2.4f) * Mathf.Clamp(amount, 0.5f, 1.5f),
                applyShapeToPosition = false,
            };
            smoke.Emit(cloud, 1);
        }

        void OnDestroy()
        {
            if (snowSpray != null) Destroy(snowSpray.gameObject);
            if (bodyShadow != null) Destroy(bodyShadow.gameObject);
            foreach (var w in wheelShadows) if (w != null) Destroy(w.gameObject);
            if (smoke != null) Destroy(smoke.gameObject);
        }
    }

    /// <summary>One shared ring-buffer mesh for every skid mark in the scene.</summary>
    public class Skidmarks : MonoBehaviour
    {
        static Skidmarks instance, snow;
        public static Skidmarks Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Skidmarks");
                    instance = go.AddComponent<Skidmarks>();
                }
                return instance;
            }
        }

        /// <summary>Tyre tracks pressed into snow: blue-grey compacted ruts that stay much longer.</summary>
        public static Skidmarks Snow
        {
            get
            {
                if (snow == null)
                {
                    var go = new GameObject("SnowTracks");
                    go.SetActive(false);
                    snow = go.AddComponent<Skidmarks>();
                    snow.tint = new Color32(118, 128, 148, 255);
                    snow.alphaScale = 215;
                    go.SetActive(true);
                    var r = go.GetComponent<MeshRenderer>();
                    var m = new Material(r.sharedMaterial);
                    m.SetColor("_BaseColor", Color.white);   // the rubber skid template is tinted black
                    r.sharedMaterial = m;
                }
                return snow;
            }
        }

        Color32 tint = new Color32(20, 20, 20, 255);
        float alphaScale = 200;

        const int Max = 2400;
        struct Mark { public Vector3 pos, normal, right; public float alpha; public int prev; }
        readonly Mark[] marks = new Mark[Max];
        int next;
        Mesh mesh;
        Vector3[] verts; Color32[] colors; Vector3[] normals; Vector2[] uvs; int[] tris;
        bool dirty;

        void Awake()
        {
            mesh = new Mesh { name = "Skidmarks" };
            mesh.MarkDynamic();
            verts = new Vector3[Max * 4]; colors = new Color32[Max * 4]; normals = new Vector3[Max * 4]; uvs = new Vector2[Max * 4]; tris = new int[Max * 6];
            for (int i = 0; i < Max; i++)
            {
                tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 2; tris[i * 6 + 2] = i * 4 + 1;
                tris[i * 6 + 3] = i * 4 + 2; tris[i * 6 + 4] = i * 4 + 3; tris[i * 6 + 5] = i * 4 + 1;
            }
            mesh.vertices = verts; mesh.colors32 = colors; mesh.normals = normals; mesh.uv = uvs; mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = CarMaterials.Template("VX_Skid");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public int Add(Vector3 pos, Vector3 normal, float intensity, int prevIndex, float width)
        {
            if (prevIndex >= 0 && (pos - marks[prevIndex].pos).sqrMagnitude < 0.04f) return prevIndex;
            int i = next;
            next = (next + 1) % Max;
            var m = new Mark { pos = pos, normal = normal, alpha = intensity, prev = prevIndex };
            if (prevIndex >= 0)
            {
                var p = marks[prevIndex];
                Vector3 dir = pos - p.pos;
                m.right = Vector3.Cross(dir, normal).normalized * width * 0.5f;
                if (p.right == Vector3.zero) p.right = m.right;
                marks[i] = m;
                verts[i * 4] = p.pos + p.right; verts[i * 4 + 1] = p.pos - p.right;
                verts[i * 4 + 2] = pos + m.right; verts[i * 4 + 3] = pos - m.right;
                byte a0 = (byte)(p.alpha * alphaScale), a1 = (byte)(intensity * alphaScale);
                colors[i * 4] = colors[i * 4 + 1] = new Color32(tint.r, tint.g, tint.b, a0);
                colors[i * 4 + 2] = colors[i * 4 + 3] = new Color32(tint.r, tint.g, tint.b, a1);
                for (int k = 0; k < 4; k++) normals[i * 4 + k] = normal;
                uvs[i * 4] = new Vector2(0, 0); uvs[i * 4 + 1] = new Vector2(1, 0); uvs[i * 4 + 2] = new Vector2(0, 1); uvs[i * 4 + 3] = new Vector2(1, 1);
                dirty = true;
            }
            else
            {
                marks[i] = m;
                for (int k = 0; k < 4; k++) verts[i * 4 + k] = Vector3.zero;
            }
            return i;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = verts; mesh.colors32 = colors; mesh.normals = normals; mesh.uv = uvs;
        }
    }
}
