using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX.EditorTools
{
    /// <summary>
    /// Generates the MainMenu scene: a dark premium studio with a mirror-gloss floor,
    /// glowing turntable ring, ceiling light strips, light pillars and studio spot lights.
    /// </summary>
    public static class VXShowroomBuilder
    {
        const string Gen = VXAssets.Root + "/Generated";

        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var store = new VXMeshStore(Gen + "/Meshes/Showroom.asset");
            string f = Gen + "/Materials";

            // ---------------------------------------------------------- materials
            // Polished dark concrete floor (slightly see-through so the mirrored car below reads as a reflection)
            var floor = VXAssets.LitMat(new Color(0.3f, 0.3f, 0.31f, 0.9f), 0.8f, 0.0f, VXAssets.Tex("concrete_diff"), VXAssets.Tex("concrete_nor"), null, 0.35f);
            floor.SetTextureScale("_BaseMap", new Vector2(6, 6));
            VXAssets.Transparent(floor);
            floor = VXAssets.SaveMat(floor, f, "ShowroomFloor");
            var voidMat = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.005f, 0.005f, 0.006f), 0f, 0f), f, "ShowroomVoid");
            var wall = VXAssets.LitMat(new Color(0.78f, 0.78f, 0.8f), 0.2f, 0f, VXAssets.Tex("concrete_diff"), VXAssets.Tex("concrete_nor"), null, 1f);
            wall.SetTextureScale("_BaseMap", new Vector2(4, 2));
            // Soft bounce light from the studio softbox so the grey concrete reads (photo-studio look)
            VXAssets.Emissive(wall, new Color(0.3f, 0.3f, 0.31f), VXAssets.Tex("concrete_diff"));
            wall.SetTextureScale("_EmissionMap", new Vector2(4, 2));
            wall = VXAssets.SaveMat(wall, f, "ShowroomWall");
            var ceilingMat = VXAssets.LitMat(new Color(0.5f, 0.5f, 0.52f), 0.15f, 0f, VXAssets.Tex("concrete_diff"), VXAssets.Tex("concrete_nor"), null, 1f);
            VXAssets.Emissive(ceilingMat, new Color(0.12f, 0.12f, 0.125f), VXAssets.Tex("concrete_diff"));
            ceilingMat = VXAssets.SaveMat(ceilingMat, f, "ShowroomCeiling");
            // Purple LED strip lighting, as in a private hypercar garage
            var purple = VXAssets.LitMat(new Color(0.6f, 0.2f, 1f), 0.5f, 0f);
            VXAssets.Emissive(purple, new Color(0.55f, 0.12f, 1f) * 9f);
            purple = VXAssets.SaveMat(purple, f, "PurpleLED");
            var strip = VXAssets.LitMat(new Color(1f, 1f, 1f), 0.5f, 0f);
            VXAssets.Emissive(strip, new Color(1f, 0.97f, 0.94f) * 7f);
            strip = VXAssets.SaveMat(strip, f, "LightStrip");
            var ring = VXAssets.LitMat(new Color(1f, 0.3f, 0.12f), 0.5f, 0f);
            VXAssets.Emissive(ring, new Color(0.55f, 0.12f, 1f) * 5f);
            ring = VXAssets.SaveMat(ring, f, "TurntableRing");
            var accentStrip = VXAssets.LitMat(new Color(0.1f, 0.85f, 1f), 0.5f, 0f);
            VXAssets.Emissive(accentStrip, new Color(0.45f, 0.1f, 0.95f) * 4f);
            accentStrip = VXAssets.SaveMat(accentStrip, f, "AccentStrip");
            var plinth = VXAssets.LitMat(new Color(0.02f, 0.021f, 0.024f, 0.75f), 0.96f, 0.4f);
            VXAssets.Transparent(plinth);
            plinth = VXAssets.SaveMat(plinth, f, "TurntableTop");

            GameObject Obj(string name, Mesh mesh, Material mat, Transform parent = null, bool shadows = false)
            {
                var go = new GameObject(name);
                if (parent != null) go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = store.Add(mesh);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                return go;
            }

            var env = new GameObject("Studio").transform;

            // Floor: a large disc, transparent so the reflection car below shows through
            var fl = new MeshBuilder();
            fl.AddDisc(0, 40f, 64, Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90)), true);
            for (int i = 0; i < fl.uv.Count; i++) fl.uv[i] = new Vector2(fl.v[i].x / 4f, fl.v[i].z / 4f);
            var floorGo = Obj("Floor", FixUp(fl.ToMesh("Floor")), floor, env);
            floorGo.GetComponent<MeshRenderer>().receiveShadows = true;
            var floorCol = floorGo.AddComponent<BoxCollider>();
            floorCol.center = new Vector3(0, -0.05f, 0); floorCol.size = new Vector3(80, 0.1f, 80);

            var vd = new MeshBuilder();
            vd.AddDisc(0, 60f, 32, Matrix4x4.TRS(new Vector3(0, -6f, 0), Quaternion.Euler(0, 0, 90), Vector3.one), true);
            Obj("Void", FixUp(vd.ToMesh("Void")), voidMat, env);

            // Turntable: glowing ring + glossy top inset in the floor
            var ringMesh = AnnulusMesh(3.3f, 3.42f, 0.006f, 128);
            Obj("TurntableRing", ringMesh, ring, env);
            Obj("TurntableInner", AnnulusMesh(0f, 3.3f, 0.004f, 96), plinth, env);
            Obj("OuterRing", AnnulusMesh(5.6f, 5.63f, 0.003f, 128), accentStrip, env);

            // Concrete garage: walls, pillars and a ribbed ceiling
            const float RX = 12f, RZ = 12f, RH = 5.6f;
            var walls = new MeshBuilder();
            walls.AddBox(new Vector3(0, RH / 2, RZ + 0.2f), new Vector3(RX * 2 + 0.8f, RH, 0.4f), Quaternion.identity);
            walls.AddBox(new Vector3(0, RH / 2, -RZ - 0.2f), new Vector3(RX * 2 + 0.8f, RH, 0.4f), Quaternion.identity);
            walls.AddBox(new Vector3(RX + 0.2f, RH / 2, 0), new Vector3(0.4f, RH, RZ * 2), Quaternion.identity);
            walls.AddBox(new Vector3(-RX - 0.2f, RH / 2, 0), new Vector3(0.4f, RH, RZ * 2), Quaternion.identity);
            foreach (var px in new[] { -RX + 0.45f, RX - 0.45f })
                foreach (var pz in new[] { -RZ + 0.45f, -4f, 4f, RZ - 0.45f })
                    walls.AddBox(new Vector3(px, RH / 2, pz), new Vector3(0.9f, RH, 0.9f), Quaternion.identity);
            for (int q = 0; q < walls.uv.Count; q++)
            {
                var v = walls.v[q]; var nrm = walls.n[q];
                walls.uv[q] = Mathf.Abs(nrm.x) > 0.5f ? new Vector2(v.z / 6f, v.y / 6f) : new Vector2(v.x / 6f, v.y / 6f);
            }
            Obj("ConcreteWalls", walls.ToMesh("ConcreteWalls"), wall, env);
            var ceil = new MeshBuilder();
            ceil.AddBox(new Vector3(0, RH + 0.2f, 0), new Vector3(RX * 2 + 0.8f, 0.4f, RZ * 2 + 0.8f), Quaternion.identity);
            for (int i = -5; i <= 5; i++)
                ceil.AddBox(new Vector3(0, RH - 0.25f, i * 2.2f), new Vector3(RX * 2, 0.5f, 0.35f), Quaternion.identity);
            for (int q = 0; q < ceil.uv.Count; q++) ceil.uv[q] = new Vector2(ceil.v[q].x / 6f, ceil.v[q].z / 6f);
            Obj("Ceiling", ceil.ToMesh("Ceiling"), ceilingMat, env);

            // LED strips (switched on one by one in the intro)
            var strips = new List<Renderer>();
            var stripRoot = new GameObject("LightStrips").transform;
            stripRoot.SetParent(env);
            void Strip(string name, Vector3 pos, Vector3 size, Material m)
            {
                var sm = new MeshBuilder();
                sm.AddBox(Vector3.zero, size, Quaternion.identity);
                var go = Obj(name, sm.ToMesh(name), m, stripRoot);
                go.transform.position = pos;
                strips.Add(go.GetComponent<Renderer>());
            }
            // Big soft overhead light box above the car, like a photo studio
            var softbox = VXAssets.LitMat(Color.white, 0.2f, 0f);
            VXAssets.Emissive(softbox, new Color(1f, 0.98f, 0.95f) * 9f);
            softbox = VXAssets.SaveMat(softbox, f, "StudioSoftbox");
            Strip("Softbox", new Vector3(0, RH - 0.55f, 0), new Vector3(6.5f, 0.04f, 4.2f), softbox);
            // Ceiling: white key strips above the car, purple lines between the beams
            for (int i = 0; i < 4; i++) Strip("Key" + i, new Vector3(0, RH - 0.52f, -3.3f + i * 2.2f), new Vector3(6f, 0.05f, 0.12f), strip);
            for (int i = -5; i <= 4; i++) Strip("CeilLED" + (i + 5), new Vector3(0, RH - 0.05f, i * 2.2f + 1.1f), new Vector3(RX * 2 - 2f, 0.04f, 0.06f), purple);
            // Walls: low and high horizontal purple lines, vertical lines on the pillars
            foreach (float y in new[] { 0.35f, 3.6f })
            {
                Strip("WallBack" + y, new Vector3(0, y, RZ - 0.03f), new Vector3(RX * 2 - 2f, 0.05f, 0.05f), purple);
                Strip("WallFront" + y, new Vector3(0, y, -RZ + 0.03f), new Vector3(RX * 2 - 2f, 0.05f, 0.05f), purple);
                Strip("WallL" + y, new Vector3(-RX + 0.03f, y, 0), new Vector3(0.05f, 0.05f, RZ * 2 - 2f), purple);
                Strip("WallR" + y, new Vector3(RX - 0.03f, y, 0), new Vector3(0.05f, 0.05f, RZ * 2 - 2f), purple);
            }
            foreach (var px in new[] { -RX + 0.92f, RX - 0.92f })
                foreach (var pz in new[] { -4f, 4f })
                    Strip("PillarLED", new Vector3(px, RH / 2, pz), new Vector3(0.05f, RH - 0.6f, 0.08f), accentStrip);

            // ---------------------------------------------------------- lights
            var lights = new List<Light>();
            Light Spot(string name, Vector3 pos, Vector3 target, float intensity, Color c, float angle, bool shadows)
            {
                var l = new GameObject(name).AddComponent<Light>();
                l.type = LightType.Spot;
                l.transform.position = pos;
                l.transform.rotation = Quaternion.LookRotation(target - pos);
                l.intensity = intensity; l.color = c; l.spotAngle = angle; l.innerSpotAngle = angle * 0.4f;
                l.range = 30f;
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
                lights.Add(l);
                return l;
            }
            Spot("KeyLight", new Vector3(-4f, 4.9f, 5f), new Vector3(0, 0.3f, 0), 140f, new Color(1f, 0.97f, 0.93f), 60, true);
            // Neutral rim lights so the paint shows its true colour (purple stays in the LED lines only)
            Spot("RimLeft", new Vector3(-6f, 3.5f, -6f), new Vector3(0, 0.6f, 0), 70f, new Color(0.9f, 0.92f, 1f), 45, false);
            Spot("RimRight", new Vector3(6f, 3f, -5f), new Vector3(0, 0.6f, 0), 60f, new Color(0.92f, 0.93f, 1f), 45, false);
            // Soft white wash grazing down the walls so the concrete texture reads
            foreach (var wp in new[] { new Vector3(0f, 5.2f, 10.5f), new Vector3(-10.5f, 5.2f, 0f), new Vector3(10.5f, 5.2f, 0f), new Vector3(0f, 5.2f, -10.5f) })
            {
                var wash = Spot("WallWash", wp, new Vector3(wp.x * 1.12f, 0.5f, wp.z * 1.12f), 120f, new Color(0.96f, 0.95f, 1f), 100, false);
                wash.range = 12f;
            }
            // Purple wash on the walls, like light spilling from the LED lines
            foreach (var wp in new[] { new Vector3(-9f, 2.5f, 9f), new Vector3(9f, 2.5f, 9f), new Vector3(-9f, 2.5f, -9f), new Vector3(9f, 2.5f, -9f) })
            {
                var pl = new GameObject("PurpleFill").AddComponent<Light>();
                pl.type = LightType.Point; pl.transform.position = wp; pl.range = 9f; pl.intensity = 6f;
                pl.color = new Color(0.55f, 0.2f, 1f); pl.shadows = LightShadows.None;
                lights.Add(pl);
            }
            // Under the softbox: a wide, soft top light that gives the long hood-and-roof highlight
            var top = Spot("Top", new Vector3(0, RH - 0.7f, 0), new Vector3(0, 0, 0), 280f, new Color(1f, 0.99f, 0.97f), 120, true);
            top.innerSpotAngle = 20f;
            var sweep = Spot("Sweep", new Vector3(4, 2, 6), new Vector3(0, 0.6f, 0), 160f, Color.white, 20, false);
            lights.Remove(sweep);
            sweep.range = 20f;

            // Reflection probe for the car paint (captures the studio, not the car)
            var probeGo = new GameObject("ReflectionProbe");
            probeGo.transform.position = new Vector3(0, 1.2f, 0);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(40, 16, 40);
            probe.resolution = 256;
            probe.hdr = true;
            probe.cullingMask = ~(1 << LayerMask.NameToLayer("Vehicle"));
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;

            // Ambient & fog
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.3f, 0.3f, 0.32f);
            RenderSettings.ambientEquatorColor = new Color(0.2f, 0.2f, 0.21f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.07f, 0.075f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.11f, 0.11f, 0.12f);
            RenderSettings.fogDensity = 0.006f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = VXAssets.Hdri("qwantani_night_puresky");
            RenderSettings.reflectionIntensity = 0.4f;

            // ---------------------------------------------------------- camera, post, controllers
            var volGo = new GameObject("PostProcessing");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = VXAssets.Profile("MenuVolume", true);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.11f, 0.12f);
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 120f; cam.fieldOfView = 38f;
            camGo.AddComponent<AudioListener>();
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true;
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.position = new Vector3(4, 1.6f, 6);
            camGo.transform.LookAt(new Vector3(0, 0.6f, 0));

            var turn = new GameObject("Turntable").transform;
            turn.position = Vector3.zero;

            var roomGo = new GameObject("Showroom");
            var room = roomGo.AddComponent<Showroom>();
            room.cam = cam;
            room.turntable = turn;
            room.lightStrips = strips.ToArray();
            room.studioLights = lights.ToArray();
            room.probe = probe;
            room.volume = vol;
            room.sweepLight = sweep.transform;

            var menu = new GameObject("MenuController").AddComponent<MenuController>();
            menu.showroom = room;

            store.Save();
            Directory.CreateDirectory(VXAssets.Root + "/Scenes/MainMenu");
            EditorSceneManager.SaveScene(scene, VXAssets.Root + "/Scenes/MainMenu/MainMenu.unity");
        }

        static Mesh FixUp(Mesh m)
        {
            m.RecalculateNormals();
            var n = m.normals;
            if (n.Length > 0 && n[0].y < 0)
            {
                var t = m.triangles;
                for (int q = 0; q < t.Length; q += 3) { int tmp = t[q + 1]; t[q + 1] = t[q + 2]; t[q + 2] = tmp; }
                m.triangles = t;
                m.RecalculateNormals();
            }
            return m;
        }

        /// <summary>Flat ring on the floor (or a disc when inner = 0), facing up.</summary>
        static Mesh AnnulusMesh(float inner, float outer, float y, int seg)
        {
            var mb = new MeshBuilder();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                mb.v.Add(d * inner + Vector3.up * y); mb.n.Add(Vector3.up); mb.uv.Add(new Vector2(i / (float)seg, 0));
                mb.v.Add(d * outer + Vector3.up * y); mb.n.Add(Vector3.up); mb.uv.Add(new Vector2(i / (float)seg, 1));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                mb.tris.Add(a); mb.tris.Add(b); mb.tris.Add(c);
                mb.tris.Add(b); mb.tris.Add(d); mb.tris.Add(c);
            }
            return FixUp(mb.ToMesh("Annulus"));
        }
    }
}
