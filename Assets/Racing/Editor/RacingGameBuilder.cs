using System.Collections.Generic;
using System.Linq;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing.EditorTools
{
    /// <summary>
    /// Racing > Build Whole Game: generates MainMenu, Track1-3 and Results scenes, wires every
    /// component, and fills the Build Profiles scene list. Safe to run again (it overwrites the
    /// generated scenes and materials, nothing else).
    /// </summary>
    public static class RacingGameBuilder
    {
        const string Root = "Assets/Racing";
        const string SceneDir = Root + "/Scenes";
        const string MatDir = Root + "/Generated";

        const string GameControllerPrefab = "Assets/BxB Studio/MVC/Prefabs/_GameController.prefab";
        const string MvcCameraPrefab = "Assets/BxB Studio/MVC/Prefabs/SimpleCamera.prefab";
        const string PlayerCarPrefab = "Assets/BxB Studio/MVC Getting Started/Prefabs/Vehicles/Cars/1993 Toyota Supra MK4.prefab";
        const string MvcCarDir = "Assets/BxB Studio/MVC Getting Started/Prefabs/Vehicles/Cars/";
        /// <summary>Garage cars after the Samurai (same order as CarCatalog.Ids[1..]).</summary>
        static readonly string[] AltCarPrefabs =
        {
            MvcCarDir + "1993 Toyota Supra MK4.prefab",
            MvcCarDir + "2005 BMW M3 GTR E46.prefab",
            MvcCarDir + "2012 Lexus LFA.prefab",
            MvcCarDir + "2019 VW Golf MK7 GTI.prefab",
            MvcCarDir + "2020 Porsche Taycan Turbo S.prefab",
            MvcCarDir + "2008 Subaru Impreza WRX STi - Police Edition.prefab",
        };
        const string SamuraiDir = "Assets/ICONIC - Sports Car FREE Vol.02/Prefabs/NoColliders/";
        const string PlayerSkin = SamuraiDir + "Samurai_BlueDark_A.prefab";
        const string GhostSkin = SamuraiDir + "Samurai_White_B.prefab";
        static readonly string[] RivalSkins =
        {
            SamuraiDir + "Samurai_Red_A.prefab",
            SamuraiDir + "Samurai_Yellow_A.prefab",
            SamuraiDir + "Samurai_Green_A.prefab"
        };

        const string GameTitle = "SAMURAI SPRINT";

        // ------------------------------------------------------------------ entry point

        [MenuItem("Racing/Build Whole Game")]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Racing", "Stop Play mode first.", "OK");
                return;
            }

            wallPhysics = null;
            Directory.CreateDirectory(SceneDir);
            ConfigureTextures();
            ConfigureMusic();
            ConfigureUrp();
            Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();
            EnsureQualityLevels();
            PolishSamurai();

            for (int i = 1; i <= 3; i++)
                if (AssetDatabase.LoadAssetAtPath<LevelConfig>(LevelPath(i)) == null) { Debug.LogError($"[Builder] Missing Levels/Track{i}.asset"); return; }

            EnsureTougeLevel();
            BuildLoadingScreen();
            var scenes = new List<string>();
            scenes.Add(BuildBoot());
            scenes.Add(BuildMainMenu());
            scenes.Add(BuildTrack(1, TrackStyle.Day));
            scenes.Add(BuildTrack(2, TrackStyle.Sunset));
            scenes.Add(BuildTrack(3, TrackStyle.Night));
            scenes.Add(BuildTrack(4, TrackStyle.Touge));
            scenes.Add(BuildResults());

            var list = new List<EditorBuildSettingsScene>();
            foreach (var s in scenes) list.Add(new EditorBuildSettingsScene(s, true));
            EditorBuildSettings.scenes = list.ToArray();

            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(scenes[0]);
            Debug.Log("[Builder] Done! Open Boot and press Play.");
            EditorUtility.DisplayDialog("Racing", "Game built: Boot, MainMenu, 4 tracks and Results are in Assets/Racing/Scenes.\n\nPress Play in Boot (it is open now).", "OK");
        }

        // ------------------------------------------------------------------ tracks

        enum TrackStyle { Day, Sunset, Night, Touge }

        /// <summary>
        /// The Pass of Apostasy: a ~4.4 km downhill sprint – a twisting summit section, eight switchback legs
        /// (each with its own mix of kinks and esses) joined by hairpins of different radii, then a
        /// fast run-out. Built turtle-style from straights and arcs (checked for overlaps in a
        /// prototype: legs never come closer than 35 m), sampled every ~6 m; drops ~200 m overall.
        /// </summary>
        static List<Vector3> TougeLine()
        {
            var cmds = new List<Vector3>();   // x = 0 straight / 1 arc, y = length or angle (deg), z = radius
            void S(float len) => cmds.Add(new Vector3(0f, len, 0f));
            void A(float deg, float r) => cmds.Add(new Vector3(1f, deg, r));
            // zero-drift "wiggle": +a, -2a, +a – changes direction twice but rejoins the leg's line
            void W(float deg, float r) { A(deg, r); A(-2f * deg, r); A(deg, r); }

            // summit: a fast, twisting descent on the far side of the mountain
            S(60f); A(-35f, 90f); S(50f); A(80f, 48f); S(40f); A(-45f, 70f); S(30f);

            // the switchbacks: eight legs, every one different, joined by hairpins of different radii
            S(40f); W(22f, 55f); S(60f); W(-30f, 32f); S(40f);        A(180f, 30f);
            S(30f); W(-35f, 28f); S(70f); W(18f, 80f); S(50f);        A(-180f, 26f);
            S(50f); W(28f, 40f); S(30f); W(-24f, 50f); S(60f);        A(180f, 36f);
            S(60f); W(-20f, 70f); S(40f); W(38f, 26f); S(30f);        A(-180f, 24f);
            S(30f); W(32f, 34f); S(80f); W(-26f, 45f); S(40f);        A(180f, 32f);
            S(50f); W(-24f, 55f); S(40f); W(30f, 36f); S(50f);        A(-180f, 28f);
            S(40f); W(36f, 27f); S(60f); W(-22f, 60f); S(40f);        A(180f, 34f);
            S(60f); W(-30f, 38f); S(50f); W(20f, 75f); S(30f);

            // the run-out: big, fast corners down to the valley floor
            S(60f); A(-60f, 70f); S(70f); A(100f, 42f); S(50f); A(-55f, 85f); S(110f); A(30f, 140f); S(90f); A(-40f, 100f); S(160f);

            var pts = new List<Vector3> { Vector3.zero };
            float x = 0f, z = 0f, h = 0f;
            const float step = 6f;
            foreach (var c in cmds)
            {
                if (c.x == 0f)
                {
                    int m = Mathf.Max(1, Mathf.RoundToInt(c.y / step));
                    for (int i = 0; i < m; i++) { x += Mathf.Sin(h) * c.y / m; z += Mathf.Cos(h) * c.y / m; pts.Add(new Vector3(x, 0f, z)); }
                }
                else
                {
                    float ang = c.y * Mathf.Deg2Rad, len = Mathf.Abs(ang) * c.z;
                    int m = Mathf.Max(2, Mathf.RoundToInt(len / step));
                    for (int i = 0; i < m; i++) { h += ang / m; x += Mathf.Sin(h) * len / m; z += Mathf.Cos(h) * len / m; pts.Add(new Vector3(x, 0f, z)); }
                }
            }
            float total = 0f;
            var dist = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) { total += Vector3.Distance(pts[i - 1], pts[i]); dist[i] = total; }
            for (int i = 0; i < pts.Count; i++)
            {
                float s01 = dist[i] / total;
                var v = pts[i];
                v.y = 200f * (1f - s01) + 1.8f * Mathf.Sin(dist[i] / 35f) + 2f;
                pts[i] = v;
            }
            return pts;
        }

        static List<Vector3> Centerline(TrackStyle style)
        {
            if (style == TrackStyle.Touge) return TougeLine();
            var pts = new List<Vector3>();
            const int n = 96;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n * Mathf.PI * 2f + Mathf.PI * 0.5f; // start on the top straight
                Vector3 p;
                switch (style)
                {
                    case TrackStyle.Day:      // wide oval
                        p = new Vector3(Mathf.Cos(t) * 130f, 0f, Mathf.Sin(t) * 75f);
                        break;
                    case TrackStyle.Sunset:   // three lobes, tighter corners
                    {
                        float r = 95f + 28f * Mathf.Sin(3f * t);
                        // touge: a long climb to a ridge ~20 m up and back down, with rolling crests.
                        // Flat at the start/finish; grades stay under ~7 degrees.
                        float u = i / (float)n * Mathf.PI * 2f;
                        float y = 9f * (1f - Mathf.Cos(u)) + 1.6f * (1f - Mathf.Cos(3f * u));
                        p = new Vector3(Mathf.Cos(t) * r * 1.25f, y, Mathf.Sin(t) * r);
                        break;
                    }
                    default:                  // irregular night circuit
                    {
                        float r = 105f + 25f * Mathf.Sin(2f * t) + 14f * Mathf.Cos(5f * t);
                        p = new Vector3(Mathf.Cos(t) * r * 1.2f, 0f, Mathf.Sin(t) * r);
                        break;
                    }
                }
                pts.Add(p);
            }
            return pts;
        }

        static string LevelPath(int i) => $"{Root}/Levels/Track{i}.asset";

        static string BuildTrack(int levelIndex, TrackStyle style)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // load AFTER NewScene: opening a scene unloads assets loaded before it
            var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(LevelPath(levelIndex));
            float width = style == TrackStyle.Day ? 20f : 16f;
            var line = Centerline(style);
            int n = line.Count;
            openTrack = style == TrackStyle.Touge;
            int finishIdx = openTrack ? n - 15 : 0;   // the sprint finishes ~85 m before the end of the road

            // --- materials (procedural textures in Assets/Racing/Textures)
            string groundTex = style == TrackStyle.Day || style == TrackStyle.Touge ? "Grass" : style == TrackStyle.Sunset ? "Sand" : "NightGround";
            var groundMat = TexMat($"Ground_{style}", groundTex, new Vector2(150f, 150f), Color.white, 0.08f);
            var roadMat = TexMat($"Road_{style}", "Asphalt", Vector2.one, style == TrackStyle.Night ? new Color(0.36f, 0.36f, 0.42f) : Color.white, style == TrackStyle.Night ? 0.62f : 0.3f);
            AddAsphaltDetail(roadMat, new Vector2(7f, 10f));   // road UVs: u = drivable width, v = 1.5 widths
            if (style == TrackStyle.Touge)
                groundMat = PhMat("Ground_Touge_Leaves", "leaves_forest_ground", new Vector2(500f, 500f), new Color(0.75f, 0.75f, 0.72f), 0.08f, 1f, groundTex);
            else if (style == TrackStyle.Sunset)
                groundMat = PhMat("Ground_Sunset_Gravel", "gravel_stones", new Vector2(400f, 400f), new Color(1f, 0.82f, 0.64f), 0.06f, 0.9f, groundTex);
            var wallMat = TexMat($"Wall_{style}", "Wall", Vector2.one, style == TrackStyle.Night ? new Color(0.75f, 0.7f, 0.95f) : Color.white, 0.35f);
            var wallMat2 = Mat($"Wall2_{style}", new Color(0.95f, 0.95f, 0.95f), 0.4f);
            var curbMat = TexMat("Curb", "Curb", Vector2.one, Color.white, 0.4f);
            var lineMat = Mat("FinishLine", Color.white, 0.2f);
            var archMat = Mat($"Arch_{style}", style == TrackStyle.Night ? new Color(0.35f, 0.2f, 0.85f) : new Color(0.85f, 0.15f, 0.15f), 0.4f);
            if (style == TrackStyle.Night) Emissive(archMat, new Color(0.35f, 0.15f, 1f) * 2f);
            float dw = width;                    // drivable width
            float wallInner = dw * 0.5f + 1.4f;  // inner face of the walls

            // --- lighting & atmosphere
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.skybox = SkyboxFor(style);
            switch (style)
            {
                case TrackStyle.Day:      // evening: low golden-pink sun, long shadows, lamps coming on
                    sun.intensity = 0.95f; sun.color = new Color(1f, 0.58f, 0.36f);
                    sunGo.transform.rotation = Quaternion.Euler(9f, -35f, 0f);
                    RenderSettings.ambientMode = AmbientMode.Skybox;
                    RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
                    RenderSettings.fogColor = new Color(0.55f, 0.36f, 0.42f); RenderSettings.fogDensity = 0.0016f;
                    break;
                case TrackStyle.Sunset:
                    sun.intensity = 1.15f; sun.color = new Color(1f, 0.62f, 0.35f);
                    sunGo.transform.rotation = Quaternion.Euler(10f, 60f, 0f);
                    RenderSettings.ambientMode = AmbientMode.Skybox;
                    RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
                    RenderSettings.fogColor = new Color(0.95f, 0.62f, 0.45f); RenderSettings.fogDensity = 0.0022f;
                    break;
                case TrackStyle.Touge:    // mountain pass at last light: blood-red sky, long shadows
                    sun.intensity = 0.8f; sun.color = new Color(1f, 0.45f, 0.3f);
                    sunGo.transform.rotation = Quaternion.Euler(8f, 120f, 0f);
                    RenderSettings.ambientMode = AmbientMode.Skybox;
                    RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
                    RenderSettings.fogColor = new Color(0.32f, 0.17f, 0.2f); RenderSettings.fogDensity = 0.0018f;
                    break;
                default:
                    sun.intensity = 0.4f; sun.color = new Color(0.55f, 0.6f, 1f);
                    sunGo.transform.rotation = Quaternion.Euler(60f, 20f, 0f);
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(0.24f, 0.24f, 0.36f);
                    RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
                    RenderSettings.fogColor = new Color(0.06f, 0.06f, 0.14f); RenderSettings.fogDensity = 0.0012f;
                    break;
            }

            // --- ground
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(150f, 1f, 150f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            ground.isStatic = true;

            // --- road surface (visual only; the ground collider carries the car). It runs all the
            //     way to the walls, with red/white curbs along both edges of the drivable part.
            var road = new GameObject("Road");
            road.AddComponent<MeshFilter>().sharedMesh = RoadMesh(line, wallInner * 2f + 0.4f, dw, 0.02f, style.ToString());
            road.AddComponent<MeshRenderer>().sharedMaterial = roadMat;
            road.isStatic = true;
            bool elevated = false;
            foreach (var pt in line) if (pt.y > 0.5f) { elevated = true; break; }
            if (elevated && style == TrackStyle.Touge)
            {
                road.AddComponent<MeshCollider>().sharedMesh = road.GetComponent<MeshFilter>().sharedMesh;
                TougeTerrain(line, wallInner);
            }
            else if (elevated)
            {
                // hills: the road itself carries the car, and rock embankments fill in down to the ground
                road.AddComponent<MeshCollider>().sharedMesh = road.GetComponent<MeshFilter>().sharedMesh;
                var rockMat = PhMat("Embankment_Gravel", "gravel_stones", new Vector2(3f, 2.5f), new Color(0.95f, 0.8f, 0.66f), 0.06f, 1f, "Rock");
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    var emb = new GameObject(sgn < 0 ? "EmbankmentLeft" : "EmbankmentRight");
                    emb.AddComponent<MeshFilter>().sharedMesh = EmbankmentMesh(line, sgn, wallInner + 0.6f, style.ToString());
                    emb.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                    emb.isStatic = true;
                }
            }
            var curbs = new GameObject("Curbs");
            curbs.AddComponent<MeshFilter>().sharedMesh = CurbMesh(line, dw * 0.5f, dw * 0.5f + 1.3f, 0.035f, style.ToString());
            curbs.AddComponent<MeshRenderer>().sharedMaterial = curbMat;
            curbs.isStatic = true;

            // --- breakable sections (touge): the outside of the sharpest corners gets chevron boards
            bool[][] breakable = { new bool[n], new bool[n] };   // [0] = left, [1] = right
            if (openTrack) MarkBreakable(line, finishIdx, breakable);

            // --- walls: one smooth mesh per side (no seams for the car to snag on)
            var walls = new GameObject("Walls");
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var wgo = new GameObject(sgn < 0 ? "WallLeft" : "WallRight");
                wgo.transform.SetParent(walls.transform);
                var wmesh = WallMesh(line, sgn, wallInner, 0.6f, 1.2f, style.ToString(), openTrack ? breakable[sgn < 0 ? 0 : 1] : null);
                wgo.AddComponent<MeshFilter>().sharedMesh = wmesh;
                wgo.AddComponent<MeshRenderer>().sharedMaterial = wallMat;
                var mc = wgo.AddComponent<MeshCollider>();
                mc.sharedMesh = wmesh;
                mc.sharedMaterial = WallPhysics();
                wgo.AddComponent<TrackBarrier>();
                wgo.isStatic = true;
            }
            float half = wallInner + 0.3f;
            if (style == TrackStyle.Night) NeonStreet(line, wallInner, half);
            if (openTrack) BreakableBoards(line, wallInner, breakable);

            // --- checkpoints (8 per lap, first = start/finish)
            var cpRoot = new GameObject("Checkpoints");
            var cpm = cpRoot.AddComponent<CheckpointManager>();
            int cpCount = openTrack ? 12 : 8;
            for (int c = 0; c < cpCount; c++)
            {
                // loop: evenly round the lap, CP0 on the start line. Sprint: CP0 is the finish, the rest spread out before it
                int idx = openTrack ? (c == 0 ? finishIdx : 2 + c * (finishIdx - 2) / cpCount) : c * n / cpCount;
                var go = new GameObject(c == 0 ? (openTrack ? "CP0_Finish" : "CP0_StartFinish") : $"CP{c}");
                go.transform.SetParent(cpRoot.transform);
                go.transform.position = line[idx];
                go.transform.rotation = Quaternion.LookRotation(Dir(line, idx), Vector3.up);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(wallInner * 2f, 8f, 3f);
                box.center = new Vector3(0f, 4f, 0f);
                go.AddComponent<Checkpoint>();
            }
            // finish line stripe + arch
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(stripe.GetComponent<Collider>());
            stripe.name = "FinishLine";
            stripe.transform.position = line[finishIdx] + Vector3.up * 0.03f;
            stripe.transform.rotation = Quaternion.LookRotation(Dir(line, finishIdx));
            stripe.transform.localScale = new Vector3(width, 0.02f, 1.5f);
            stripe.GetComponent<Renderer>().sharedMaterial = lineMat;
            Arch(line[finishIdx], Dir(line, finishIdx), wallInner * 2f + 1.2f, archMat);
            if (openTrack)
            {
                // close both ends of the road
                foreach (int e in new[] { 0, n - 1 })
                {
                    Vector3 d = Dir(line, e) * (e == 0 ? -1f : 1f);
                    var cap = Prim(PrimitiveType.Cube, null, line[e] + d * 1.5f + Vector3.up * 0.6f, new Vector3(wallInner * 2f + 1.2f, 1.2f, 0.8f), wallMat, collider: true, rot: Quaternion.LookRotation(d));
                    cap.name = "EndBarrier"; cap.GetComponent<Collider>().sharedMaterial = WallPhysics(); cap.AddComponent<TrackBarrier>();
                }
            }

            // --- street lights: warm on the evening track, pink/cyan neon on the night street
            if (style == TrackStyle.Day || style == TrackStyle.Night)
            {
                bool neon = style == TrackStyle.Night;
                int step = neon ? 6 : 8;
                var lamps = new GameObject("StreetLights");
                var lampMat = Mat("LampGlow", Color.white, 0.5f);
                Emissive(lampMat, new Color(1f, 0.85f, 0.55f) * 4f);
                var lampPink = Mat("LampPink", new Color(1f, 0.3f, 0.8f), 0.5f); Emissive(lampPink, new Color(1f, 0.2f, 0.7f) * 5f);
                var lampCyan = Mat("LampCyan", new Color(0.3f, 0.9f, 1f), 0.5f); Emissive(lampCyan, new Color(0.2f, 0.85f, 1f) * 5f);
                for (int i = 0; i < n; i += step)
                {
                    float side = (i / step) % 2 == 0 ? 1f : -1f;
                    Vector3 pos = line[i] + Right(line, i) * side * (half + 2f);
                    var lampGo = new GameObject("Lamp");
                    lampGo.transform.SetParent(lamps.transform);
                    lampGo.transform.position = pos + Vector3.up * 7f;
                    var l = lampGo.AddComponent<Light>();
                    l.type = LightType.Point; l.range = 45f; l.intensity = neon ? 34f : 22f;
                    bool pinkLamp = (i / step) % 2 == 0;
                    l.color = neon ? (pinkLamp ? new Color(1f, 0.3f, 0.8f) : new Color(0.3f, 0.85f, 1f)) : new Color(1f, 0.8f, 0.55f);
                    var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Object.DestroyImmediate(bulb.GetComponent<Collider>());
                    bulb.transform.SetParent(lampGo.transform, false);
                    bulb.transform.localScale = Vector3.one * 0.8f;
                    bulb.GetComponent<Renderer>().sharedMaterial = neon ? (pinkLamp ? lampPink : lampCyan) : lampMat;
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    post.transform.SetParent(lamps.transform);
                    post.transform.position = pos + Vector3.up * 3.5f;
                    post.transform.localScale = new Vector3(0.25f, 3.5f, 0.25f);
                    post.GetComponent<Renderer>().sharedMaterial = wallMat2;
                }
            }

            // --- obstacles on the sunset track
            if (style == TrackStyle.Sunset)
            {
                var obs = new GameObject("Obstacles");
                var obsMat = Mat("Obstacle", new Color(1f, 0.55f, 0.05f), 0.3f);
                int k = 0;
                for (int i = 6; i < n; i += 9)
                {
                    float side = (k++ % 2 == 0) ? 1f : -1f;
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube.name = "Barrier";
                    cube.transform.SetParent(obs.transform);
                    cube.transform.position = line[i] + Right(line, i) * side * (width * 0.25f) + Vector3.up * 0.6f;
                    cube.transform.rotation = Quaternion.LookRotation(Dir(line, i));
                    cube.transform.localScale = new Vector3(width * 0.4f, 1.2f, 1.2f);
                    cube.GetComponent<Renderer>().sharedMaterial = obsMat;
                    cube.GetComponent<Collider>().sharedMaterial = WallPhysics();
                    cube.AddComponent<TrackBarrier>();
                }
            }

            // --- MVC manager
            var gc = InstantiatePrefab(GameControllerPrefab, "_GameController");
            if (gc != null)
            {
                var mvcCanvas = gc.transform.Find("Canvas");
                if (mvcCanvas != null) mvcCanvas.gameObject.SetActive(false);
                var mvcPost = gc.transform.Find("PostProcessing");
                if (mvcPost != null) mvcPost.gameObject.SetActive(false);   // our own Volume replaces it
            }
            // MVC expects its Vehicle Follower in the scene; keep it, but let our FollowCamera render.
            var mvcCam = InstantiatePrefab(MvcCameraPrefab, "MVC_Follower");
            if (mvcCam != null)
            {
                foreach (var c in mvcCam.GetComponentsInChildren<Camera>(true)) { c.enabled = false; c.tag = "Untagged"; }
                // MVC's follower keeps the scene's single AudioListener (it re-enables it at runtime anyway)
            }

            // --- player car (MVC Supra physics + Samurai body)
            Vector3 startPos = PointAt(line, 2) + Vector3.up * 0.6f;
            Quaternion startRot = Quaternion.LookRotation(Dir(line, 2));
            var car = BuildPlayerCar(PlayerCarPrefab, "PlayerCar", true, startPos, startRot, style, out Racer playerRacer, out GhostRecorder recorder);

            // the other garage cars as alternative bodies on the same tuned chassis (the Samurai way):
            // their own body shells, scaled so their axles sit on this car's wheels; picked at runtime
            if (car != null) AddAltBodies(car);

            // --- ghost
            var ghostRoot = new GameObject("Ghost");
            var ghostPlayer = ghostRoot.AddComponent<GhostPlayer>();
            var ghostCar = InstantiatePrefab(GhostSkin, "GhostCar");
            if (ghostCar != null)
            {
                PrefabUtility.UnpackPrefabInstance(ghostCar, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var col in ghostCar.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                ghostCar.transform.SetParent(ghostRoot.transform, false);
                ghostCar.AddComponent<WheelSpinner>();
                // see-through, pale blue: a ghost, not a car to dodge
                var gm = GhostMat();
                foreach (var r in ghostCar.GetComponentsInChildren<Renderer>(true))
                {
                    var arr = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < arr.Length; i++) arr[i] = gm;
                    r.sharedMaterials = arr;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                Set(ghostPlayer, "ghostVisual", ghostRoot.transform);
            }

            // --- AI rivals (night track: 3, sunset: 1)
            // every track holds 3 rivals; the championship uses 0/1/3 and practice lets the player choose
            int championshipRivals = style == TrackStyle.Night ? 3 : style == TrackStyle.Sunset || style == TrackStyle.Touge ? 1 : 0;
            int rivals = 3;
            if (rivals > 0)
            {
                var pathGo = new GameObject("RacingLine");
                var path = pathGo.AddComponent<WaypointPath>();
                SetBool(path, "loop", !openTrack);
                for (int i = 0; i < n; i += 3)
                {
                    var wp = new GameObject($"WP{i}");
                    wp.transform.SetParent(pathGo.transform);
                    wp.transform.position = line[i];
                }
                for (int r = 0; r < rivals; r++)
                {
                    var ai = InstantiatePrefab(RivalSkins[r % RivalSkins.Length], $"Rival{r + 1}");
                    if (ai == null) continue;
                    PrefabUtility.UnpackPrefabInstance(ai, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    float lane = (r % 2 == 0 ? -1f : 1f) * width * 0.22f;
                    int slot = 3 + r;
                    ai.transform.position = PointAt(line, slot) + Right(line, slot) * lane;
                    ai.transform.rotation = Quaternion.LookRotation(Dir(line, slot));
                    var rb = ai.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    var box = ai.AddComponent<BoxCollider>();
                    box.size = new Vector3(1.9f, 1.2f, 4.4f);
                    box.center = new Vector3(0f, 0.7f, 0f);
                    var racer = ai.AddComponent<Racer>();
                    racer.displayName = $"Rival {r + 1}";
                    racer.isPlayer = false;
                    ai.AddComponent<WheelSpinner>();
                    SplitTailLights(ai);
                    AddRivalBodies(ai);
                    ai.AddComponent<BrakeLights>();
                    AddRimFitter(ai, r == 0 ? 0 : 1 + (r * 4) % RimPrefabs.Length);   // rival 1 stock, the others aftermarket
                    var air = ai.AddComponent<AIRacer>();
                    Set(air, "path", path);
                    SetFloat(air, "laneOffset", lane);
                    SetFloat(air, "roadHalfWidth", width * 0.5f);
                }
            }

            // --- camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 1500f;
            cam.fieldOfView = 62f;
            cam.depth = 10f;
            cam.cullingMask = ~(1 << MapLayer);
            SetupCameraQuality(cam);
            var follow = camGo.AddComponent<FollowCamera>();
            if (car != null)
            {
                Set(follow, "target", car.transform);
                camGo.transform.position = startPos + startRot * new Vector3(0f, 2.8f, -6.5f);
                camGo.transform.LookAt(startPos + Vector3.up);
            }

            // --- race controller
            var raceGo = new GameObject("Race");
            var race = raceGo.AddComponent<RaceController>();
            Set(race, "level", level);
            Set(race, "checkpoints", cpm);
            Set(race, "player", playerRacer);
            Set(race, "ghostRecorder", recorder);
            Set(race, "ghostPlayer", ghostPlayer);
            SetInt(race, "championshipRivals", championshipRivals);
            SetBool(race, "pointToPoint", openTrack);
            SetBool(race, "fallOffIsLoss", openTrack);
            SetFloat(race, "offRoadDistance", wallInner + 2.6f);

            // --- graphics & scenery
            switch (style)
            {
                case TrackStyle.Day: AddVolume("Day", 1.0f, 0.2f, 16f, 14f, 0.3f, 16f); break;
                case TrackStyle.Sunset: AddVolume("Sunset", 0.8f, 0.05f, 16f, 14f, 0.28f, 18f); break;
                case TrackStyle.Touge: AddVolume("Touge", 1.1f, 0.15f, 18f, 10f, 0.34f, 10f); break;
                default: AddVolume("Night", 1.5f, 0.35f, 18f, 6f, 0.3f, -8f); break;
            }
            BuildScenery(style, line, dw, wallInner);
            AddCullLods("Scenery");
            AddCullLods("NeonStreet");

            // --- UI
            Color mapAccent = style == TrackStyle.Night ? new Color(0.65f, 0.45f, 1f) : style == TrackStyle.Sunset ? new Color(1f, 0.55f, 0.2f)
                            : style == TrackStyle.Touge ? new Color(1f, 0.3f, 0.3f) : new Color(1f, 0.82f, 0.25f);
            var minimap = BuildMinimap(line, mapAccent, style.ToString());
            if (car != null) AddMapMarker(car, style == TrackStyle.Touge ? new Color(0.3f, 0.9f, 1f) : mapAccent, 30f, "Player");
            foreach (var ai in Object.FindObjectsByType<AIRacer>(FindObjectsSortMode.None))
                AddMapMarker(ai.gameObject, new Color(1f, 0.12f, 0.12f), 24f, "Rival");
            BuildHUD(level, style, true, minimap);

            string path2 = $"{SceneDir}/{level.sceneName}.unity";
            ApplyFont();
            EditorSceneManager.SaveScene(scene, path2);
            return path2;
        }

        // ------------------------------------------------------------------ HUD + pause

        static void BuildHUD(LevelConfig level, TrackStyle style, bool hasRivals, RenderTexture minimap)
        {
            var canvas = MakeCanvas("HUD");
            Color accent = style == TrackStyle.Night ? new Color(0.65f, 0.45f, 1f)
                         : style == TrackStyle.Sunset ? new Color(1f, 0.55f, 0.2f)
                         : new Color(1f, 0.82f, 0.25f);
            Color dim = new Color(0.75f, 0.75f, 0.8f);

            var hudGo = new GameObject("HUDController");
            hudGo.transform.SetParent(canvas.transform, false);
            var hud = hudGo.AddComponent<HUDController>();

            // LAP card (top-left)
            var lapCard = Card(canvas.transform, "LapCard", new Vector2(0, 1), new Vector2(30, -30), new Vector2(300, 175), accent);
            T(lapCard, "LapLabel", "LAP", 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -16), new Vector2(260, 30), accent, true);
            var lap = T(lapCard, "Lap", "1 / 2", 64, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -40), new Vector2(260, 75), Color.white, true);
            T(lapCard, "CpLabel", "CHECKPOINT", 20, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -125), new Vector2(160, 30), dim, true);
            var cp = T(lapCard, "Checkpoints", "0 / 7", 26, TextAlignmentOptions.Right, new Vector2(0, 1), new Vector2(160, -122), new Vector2(120, 34), Color.white, true);

            // POSITION card (under LAP, only shown with rivals)
            var posCard = Card(canvas.transform, "PositionCard", new Vector2(0, 1), new Vector2(30, -220), new Vector2(300, 140), accent);
            T(posCard, "PosLabel", "POSITION", 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -16), new Vector2(260, 30), accent, true);
            var pos = T(posCard, "Position", "1ST / 4", 80, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -38), new Vector2(270, 95), Color.white, true);

            // TIME card (top-centre)
            var timeCard = Card(canvas.transform, "TimeCard", new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(380, 140), accent);
            T(timeCard, "TimeLabel", "TIME LEFT", 22, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(360, 30), accent, true);
            var time = T(timeCard, "Time", "0:40.00", 76, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -38), new Vector2(370, 90), Color.white, true);
            var bonus = T(canvas.transform, "TimeBonus", "+4s", 52, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(300, 64), new Color(0.4f, 1f, 0.5f), true);

            // LAP TIME / BEST / SCORE card (top-right)
            var infoCard = Card(canvas.transform, "InfoCard", new Vector2(1, 1), new Vector2(-30, -30), new Vector2(340, 205), accent);
            T(infoCard, "LapTimeLabel", "LAP TIME", 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -20), new Vector2(150, 40), accent, true);
            var lapTime = T(infoCard, "LapTime", "0:00.00", 40, TextAlignmentOptions.Right, new Vector2(0, 1), new Vector2(130, -12), new Vector2(190, 50), Color.white, true);
            T(infoCard, "BestLabel", "BEST", 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -84), new Vector2(150, 40), dim, true);
            var best = T(infoCard, "BestLap", "-:--.--", 32, TextAlignmentOptions.Right, new Vector2(0, 1), new Vector2(130, -78), new Vector2(190, 46), new Color(0.6f, 1f, 0.7f), true);
            T(infoCard, "ScoreLabel", "SCORE", 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -144), new Vector2(150, 40), dim, true);
            var score = T(infoCard, "Score", "0", 32, TextAlignmentOptions.Right, new Vector2(0, 1), new Vector2(130, -138), new Vector2(190, 46), Color.white, true);

            // TACHOMETER (bottom-right): needle gauge with redline + launch window, gear and speed inside
            var dial = new GameObject("Tachometer", typeof(RectTransform)).GetComponent<RectTransform>();
            dial.SetParent(canvas.transform, false);
            dial.anchorMin = dial.anchorMax = new Vector2(1, 0); dial.pivot = new Vector2(1, 0);
            dial.anchoredPosition = new Vector2(-30, 30); dial.sizeDelta = new Vector2(360, 360);
            Disc(dial, "Face", 360f, new Color(0.03f, 0.03f, 0.07f, 0.85f));
            Disc(dial, "Rim", 352f, new Color(accent.r, accent.g, accent.b, 0.9f));
            Disc(dial, "RingBG", 344f, new Color(0.06f, 0.06f, 0.11f, 1f));
            var redArc = Disc(dial, "RedlineArc", 330f, new Color(0.95f, 0.18f, 0.15f, 0.95f));
            var launchArc = Disc(dial, "LaunchArc", 330f, new Color(0.3f, 1f, 0.45f, 0.6f));
            Disc(dial, "Inner", 290f, new Color(0.04f, 0.04f, 0.08f, 1f));
            var marks = new GameObject("Marks", typeof(RectTransform)).GetComponent<RectTransform>();
            marks.SetParent(dial, false); marks.sizeDelta = Vector2.zero;
            var gear = T(dial, "Gear", "N", 44, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 52), new Vector2(120, 56), accent, true);
            var speed = T(dial, "Speed", "000", 72, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -42), new Vector2(220, 80), Color.white, true);
            T(dial, "Unit", "KM/H", 20, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -92), new Vector2(120, 26), new Color(0.75f, 0.75f, 0.8f), true);
            T(dial, "RpmLabel", "x1000 RPM", 16, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -128), new Vector2(160, 22), new Color(0.6f, 0.6f, 0.68f), false);
            var needleGo = new GameObject("Needle", typeof(RectTransform), typeof(Image));
            needleGo.transform.SetParent(dial, false);
            var needle = (RectTransform)needleGo.transform;
            needle.anchorMin = needle.anchorMax = new Vector2(0.5f, 0.5f);
            needle.pivot = new Vector2(0.5f, 0.08f);
            needle.sizeDelta = new Vector2(7f, 160f);
            needle.anchoredPosition = Vector2.zero;
            needle.localEulerAngles = new Vector3(0, 0, 135f);
            var nImg = needleGo.GetComponent<Image>();
            nImg.sprite = UiSprite(); nImg.color = new Color(1f, 0.32f, 0.22f); nImg.raycastTarget = false;
            Disc(dial, "Cap", 30f, new Color(0.85f, 0.85f, 0.9f, 1f));

            // TURBO meter (left of the dial, only shown when Turbo is upgraded)
            var turbo = Card(canvas.transform, "Turbo", new Vector2(1, 0), new Vector2(-405, 40), new Vector2(250, 80), new Color(0.3f, 0.75f, 1f));
            T(turbo, "Label", "BOOST", 20, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(16, -14), new Vector2(120, 26), new Color(0.5f, 0.85f, 1f), true);
            var boostText = T(turbo, "Bar", "+0.00 bar", 24, TextAlignmentOptions.Right, new Vector2(0, 1), new Vector2(110, -12), new Vector2(124, 30), Color.white, true);
            var tBg = new GameObject("BarBG", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            tBg.SetParent(turbo, false);
            tBg.anchorMin = tBg.anchorMax = new Vector2(0, 0); tBg.pivot = Vector2.zero;
            tBg.anchoredPosition = new Vector2(16, 14); tBg.sizeDelta = new Vector2(218, 20);
            var tBgImg = tBg.GetComponent<Image>(); tBgImg.sprite = UiSprite(); tBgImg.type = Image.Type.Sliced; tBgImg.color = new Color(1, 1, 1, 0.12f);
            var tFill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            tFill.SetParent(tBg, false);
            tFill.anchorMin = Vector2.zero; tFill.anchorMax = Vector2.one; tFill.offsetMin = tFill.offsetMax = Vector2.zero;
            var turboFill = tFill.GetComponent<Image>();
            turboFill.sprite = UiSprite(); turboFill.type = Image.Type.Filled;
            turboFill.fillMethod = Image.FillMethod.Horizontal; turboFill.fillAmount = 1f;
            turboFill.color = new Color(0.3f, 0.75f, 1f);

            // NOS bottle (above the boost card, only with NOS fitted)
            var nos = Card(canvas.transform, "Nos", new Vector2(1, 0), new Vector2(-405, 132), new Vector2(250, 80), new Color(0.8f, 0.35f, 1f));
            T(nos, "Label", "NOS  [SHIFT]", 20, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(16, -14), new Vector2(220, 26), new Color(0.9f, 0.6f, 1f), true);
            var nBg = new GameObject("BarBG", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            nBg.SetParent(nos, false);
            nBg.anchorMin = nBg.anchorMax = new Vector2(0, 0); nBg.pivot = Vector2.zero;
            nBg.anchoredPosition = new Vector2(16, 14); nBg.sizeDelta = new Vector2(218, 20);
            var nBgImg = nBg.GetComponent<Image>(); nBgImg.sprite = UiSprite(); nBgImg.type = Image.Type.Sliced; nBgImg.color = new Color(1, 1, 1, 0.12f);
            var nFill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            nFill.SetParent(nBg, false);
            nFill.anchorMin = Vector2.zero; nFill.anchorMax = Vector2.one; nFill.offsetMin = nFill.offsetMax = Vector2.zero;
            var nosFill = nFill.GetComponent<Image>();
            nosFill.sprite = UiSprite(); nosFill.type = Image.Type.Filled;
            nosFill.fillMethod = Image.FillMethod.Horizontal; nosFill.fillAmount = 1f;
            nosFill.color = new Color(0.75f, 0.3f, 1f);

            // MINIMAP (bottom-left)
            if (minimap != null)
            {
                var mapCard = Card(canvas.transform, "Minimap", new Vector2(0, 0), new Vector2(30, 30), new Vector2(300, 300), accent);
                var raw = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
                raw.transform.SetParent(mapCard, false);
                var rRt = (RectTransform)raw.transform;
                rRt.anchorMin = Vector2.zero; rRt.anchorMax = Vector2.one;
                rRt.offsetMin = new Vector2(10, 10); rRt.offsetMax = new Vector2(-10, -16);
                var ri = raw.GetComponent<RawImage>();
                ri.texture = minimap; ri.raycastTarget = false;
            }

            // centre texts
            var countdown = T(canvas.transform, "Countdown", "3", 190, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(700, 240), accent, true);
            var message = T(canvas.transform, "Message", "", 44, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -70), new Vector2(1200, 70), Color.white, true);
            var wrong = MakePanel(canvas.transform, "WrongWay", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 200), new Vector2(560, 90), new Color(0.85f, 0.05f, 0.05f, 0.88f));
            T(wrong, "Label", "WRONG WAY!", 56, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 90), Color.white, true);

            // controls hint
            T(canvas.transform, "Hint", "Hold UP on the grid: the launch limiter keeps you in the green     SHIFT: NOS     C: camera     R: back on track     Esc: pause", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(1100, 30), new Color(1, 1, 1, 0.55f), false);

            Set(hud, "timeText", time);
            Set(hud, "lapText", lap);
            Set(hud, "lapTimeText", lapTime);
            Set(hud, "bestLapText", best);
            Set(hud, "checkpointText", cp);
            Set(hud, "scoreText", score);
            Set(hud, "positionText", pos);
            Set(hud, "positionGroup", posCard.gameObject);
            Set(hud, "speedText", speed);
            Set(hud, "rpmNeedle", needle);
            Set(hud, "dialMarks", marks);
            SetFloat(hud, "dialRadius", 165f);
            Set(hud, "redlineArc", redArc);
            Set(hud, "launchArc", launchArc);
            Set(hud, "gearText", gear);
            Set(hud, "turboGroup", turbo.gameObject);
            Set(hud, "turboFill", turboFill);
            Set(hud, "boostText", boostText);
            Set(hud, "nosGroup", nos.gameObject);
            Set(hud, "nosFill", nosFill);
            Set(hud, "countdownText", countdown);
            Set(hud, "messageText", message);
            Set(hud, "timeBonusText", bonus);
            Set(hud, "wrongWayBanner", wrong.gameObject);
            if (!hasRivals) posCard.gameObject.SetActive(false);

            // pause menu
            var pauseGo = new GameObject("PauseMenu");
            pauseGo.transform.SetParent(canvas.transform, false);
            var pause = pauseGo.AddComponent<PauseMenuUI>();
            var panel = MakePanel(canvas.transform, "PausePanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 480), new Color(0.05f, 0.05f, 0.1f, 0.94f));
            MakeText(panel, "Title", "PAUSED", 60, TextAlignmentOptions.Center, new Vector2(0, -30), new Vector2(520, 80), accent, anchor: new Vector2(0.5f, 1));
            MakeButton(panel, "Resume", new Vector2(0, -140), pause.Resume, accent);
            MakeButton(panel, "Restart Race", new Vector2(0, -230), pause.Restart, accent);
            MakeButton(panel, "Settings", new Vector2(0, -320), pause.OpenSettings, accent);
            MakeButton(panel, "Main Menu", new Vector2(0, -410), pause.MainMenu, accent);
            var settings = SettingsPanel(canvas.transform, accent, pause.CloseSettings);
            Set(pause, "panel", panel.gameObject);
            Set(pause, "settingsPanel", settings);
            panel.gameObject.SetActive(false);
            settings.SetActive(false);
            wrong.gameObject.SetActive(false);
        }

        static Sprite UiSprite() => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        /// <summary>Dark HUD card with a coloured strip along its top edge.</summary>
        static RectTransform Card(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color accent)
        {
            var rt = MakePanel(parent, name, anchor, anchor, pos, size, new Color(0.03f, 0.03f, 0.07f, 0.72f));
            var strip = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            strip.transform.SetParent(rt, false);
            var s = (RectTransform)strip.transform;
            s.anchorMin = new Vector2(0, 1); s.anchorMax = new Vector2(1, 1); s.pivot = new Vector2(0.5f, 1);
            s.anchoredPosition = Vector2.zero; s.sizeDelta = new Vector2(0, 5);
            var img = strip.GetComponent<Image>();
            img.color = accent; img.raycastTarget = false;
            rt.GetComponent<Image>().raycastTarget = false;
            return rt;
        }

        /// <summary>Text with an explicit anchor = pivot, placed at pos.</summary>
        static TextMeshProUGUI T(Transform parent, string name, string value, float size, TextAlignmentOptions align,
            Vector2 anchor, Vector2 pos, Vector2 box, Color color, bool bold)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = value; t.fontSize = size; t.color = color; t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold | FontStyles.Italic : FontStyles.Normal;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        // ------------------------------------------------------------------ minimap

        const int MapLayer = 4; // built-in "Water" layer, unused by this project

        static RenderTexture BuildMinimap(List<Vector3> line, Color accent, string key)
        {
            var rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32) { name = "Minimap_" + key };
            string p = $"{MatDir}/Minimap_{key}.renderTexture";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(rt, p);

            Vector3 min = line[0], max = line[0];
            foreach (var v in line) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
            Vector3 centre = (min + max) * 0.5f;
            float extent = Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f + 20f;
            mapExtent = extent;

            var lineGo = new GameObject("MinimapTrack");
            lineGo.layer = MapLayer;
            var lr = lineGo.AddComponent<LineRenderer>();
            lr.loop = !openTrack;
            lr.useWorldSpace = true;
            lr.positionCount = line.Count;
            for (int i = 0; i < line.Count; i++) lr.SetPosition(i, line[i] + Vector3.up * 50f);
            lr.widthMultiplier = extent * 0.06f;
            lr.sharedMaterial = UnlitMat("MapTrack", new Color(0.55f, 0.55f, 0.6f));
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.TransformZ;
            lineGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var start = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(start.GetComponent<Collider>());
            start.name = "MinimapStart";
            start.layer = MapLayer;
            start.transform.position = line[0] + Vector3.up * 51f;
            start.transform.rotation = Quaternion.LookRotation(Dir(line, 0));
            start.transform.localScale = new Vector3(extent * 0.14f, 1f, extent * 0.03f);
            start.GetComponent<Renderer>().sharedMaterial = UnlitMat("MapStart", accent);

            var camGo = new GameObject("MinimapCamera");
            camGo.transform.position = new Vector3(centre.x, 600f, centre.z);   // high above the pass's 250 m map line and the 420 m markers
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = extent;
            cam.cullingMask = 1 << MapLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.targetTexture = rt;
            cam.nearClipPlane = 1f; cam.farClipPlane = 1000f;
            cam.depth = -5f;
            return rt;
        }

        static float mapExtent = 200f;

        static void AddMapMarker(GameObject car, Color color, float size, string key)
        {
            size = Mathf.Max(size, mapExtent * (key == "Player" ? 0.085f : 0.065f));   // readable on big maps too
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.name = "MinimapMarker_" + car.name;
            dot.layer = MapLayer;
            dot.transform.position = new Vector3(car.transform.position.x, 420f, car.transform.position.z);
            dot.transform.localScale = Vector3.one * size;
            var r = dot.GetComponent<Renderer>();
            r.sharedMaterial = UnlitMat("MapDot_" + key, color);
            r.shadowCastingMode = ShadowCastingMode.Off;
            var m = dot.AddComponent<MinimapMarker>();
            Set(m, "target", car.transform);
            SetFloat(m, "height", 420f);   // above the track line (road height + 50, up to ~250 on the pass), well below the map camera
        }

        static Material UnlitMat(string name, Color color)
        {
            string p = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, p);
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static PhysicsMaterial wallPhysics;

        static PhysicsMaterial WallPhysics()
        {
            if (wallPhysics != null) return wallPhysics;
            string p = $"{MatDir}/WallPhysics.physicMaterial";
            wallPhysics = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(p);
            if (wallPhysics == null)
            {
                wallPhysics = new PhysicsMaterial("WallPhysics");
                AssetDatabase.CreateAsset(wallPhysics, p);
            }
            wallPhysics.dynamicFriction = 0f;
            wallPhysics.staticFriction = 0f;
            wallPhysics.bounciness = 0.05f;
            wallPhysics.frictionCombine = PhysicsMaterialCombine.Minimum;
            wallPhysics.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(wallPhysics);
            return wallPhysics;
        }

        // ------------------------------------------------------------------ main menu

        static string BuildMainMenu()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Color accent = new Color(1f, 0.82f, 0.25f);
            UnityEngine.Random.InitState(4242);

            // --- camera (MenuIntro flies it, then lets it drift)
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.farClipPlane = 900f;
            cam.fieldOfView = 50f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(3.2f, 1.6f, -6.2f);
            camGo.transform.LookAt(new Vector3(1.4f, 0.6f, 0f));
            var amb = camGo.AddComponent<AudioSource>();
            amb.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Resources/Sfx/menu_ambience.wav");
            amb.loop = true; amb.playOnAwake = true; amb.spatialBlend = 0f; amb.volume = 0f;

            // --- midnight atmosphere
            RenderSettings.skybox = SkyboxFor(TrackStyle.Night);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.06f, 0.14f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.045f, 0.03f, 0.11f); RenderSettings.fogDensity = 0.0045f;
            var moonGo = new GameObject("Moonlight");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional; moon.intensity = 0.22f; moon.color = new Color(0.55f, 0.6f, 1f);
            moon.shadows = LightShadows.Soft;
            moonGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.sun = moon;

            // wet asphalt that mirrors the neon (realtime probe, rendered once on load)
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "WetAsphalt";
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            ground.GetComponent<Renderer>().sharedMaterial = TexMat("MenuWetAsphalt", "Asphalt", new Vector2(90f, 90f), new Color(0.07f, 0.07f, 0.1f), 0.62f);
            RenderSettings.reflectionIntensity = 0.45f;
            var probeGo = new GameObject("ReflectionProbe");
            probeGo.transform.position = new Vector3(0f, 1.5f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256; probe.size = new Vector3(400f, 120f, 400f); probe.intensity = 0.9f;

            // turntable with neon edge rings
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Turntable";
            floor.transform.localScale = new Vector3(7f, 0.05f, 7f);
            floor.transform.position = new Vector3(0f, 0.0f, 0f);
            floor.GetComponent<Renderer>().sharedMaterial = Mat("MenuFloor", new Color(0.05f, 0.05f, 0.08f), 0.6f);
            var ringMat = Mat("NeonRing", new Color(0.6f, 0.2f, 1f), 0.5f); Emissive(ringMat, new Color(0.55f, 0.15f, 1f) * 5f);
            var ring = Prim(PrimitiveType.Cylinder, null, new Vector3(0f, -0.02f, 0f), new Vector3(7.35f, 0.03f, 7.35f), ringMat);
            ring.name = "NeonRing";
            var cyan = Mat("NeonCyanMenu", new Color(0.2f, 0.9f, 1f), 0.5f); Emissive(cyan, new Color(0.15f, 0.85f, 1f) * 4f);
            var pink = Mat("NeonPinkMenu", new Color(1f, 0.2f, 0.7f), 0.5f); Emissive(pink, new Color(1f, 0.15f, 0.65f) * 4f);

            // car with headlights and a red tail glow (lights ride the turntable)
            var showCar = InstantiatePrefab(PlayerSkin, "ShowCar");
            var headlights = new List<Light>();
            Turntable spinner = null;
            if (showCar != null)
            {
                spinner = showCar.AddComponent<Turntable>();
                AddPaint(showCar);
                var b = new Bounds(showCar.transform.position, Vector3.zero);
                foreach (var r in showCar.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    var hl = new GameObject(sgn < 0 ? "HeadlightL" : "HeadlightR");
                    hl.transform.SetParent(showCar.transform, false);
                    hl.transform.position = new Vector3(sgn * b.extents.x * 0.6f, b.min.y + b.size.y * 0.42f, b.max.z - 0.1f);
                    hl.transform.rotation = Quaternion.Euler(6f, sgn * 6f, 0f);
                    var l = hl.AddComponent<Light>();
                    l.type = LightType.Spot; l.range = 30f; l.spotAngle = 55f; l.innerSpotAngle = 25f;
                    l.intensity = 45f; l.color = new Color(0.85f, 0.9f, 1f); l.shadows = LightShadows.Soft;
                    headlights.Add(l);
                }
                // the other garage cars, display-only, riding the same turntable
                var models = new List<Object>();
                var modelIds = new List<string>();
                var showBounds = new Bounds(showCar.transform.position, Vector3.zero);
                bool sb = false;
                foreach (var r in showCar.GetComponentsInChildren<Renderer>()) { if (!sb) { showBounds = r.bounds; sb = true; } else showBounds.Encapsulate(r.bounds); }
                for (int k = 0; k < AltCarPrefabs.Length; k++)
                {
                    var m = DisplayModel(AltCarPrefabs[k], "Show_" + CarCatalog.Ids[k + 1]);
                    if (m == null) continue;
                    m.transform.SetPositionAndRotation(showCar.transform.position, showCar.transform.rotation);
                    var mb = new Bounds(m.transform.position, Vector3.zero); bool any = false;
                    foreach (var r in m.GetComponentsInChildren<Renderer>()) { if (!any) { mb = r.bounds; any = true; } else mb.Encapsulate(r.bounds); }
                    if (any) m.transform.position += new Vector3(showBounds.center.x - mb.center.x, showBounds.min.y - mb.min.y, showBounds.center.z - mb.center.z);
                    m.transform.SetParent(showCar.transform, true);
                    m.SetActive(false);
                    models.Add(m); modelIds.Add(CarCatalog.Ids[k + 1]);
                }
                AddRimFitter(showCar);
                var room = showCar.AddComponent<CarShowroom>();
                SetArray(room, "models", models.ToArray());
                var rso = new SerializedObject(room);
                var rp = rso.FindProperty("ids");
                rp.arraySize = modelIds.Count;
                for (int k = 0; k < modelIds.Count; k++) rp.GetArrayElementAtIndex(k).stringValue = modelIds[k];
                rso.ApplyModifiedPropertiesWithoutUndo();

                var tail = new GameObject("TailGlow");
                tail.transform.SetParent(showCar.transform, false);
                tail.transform.position = new Vector3(0f, b.min.y + b.size.y * 0.5f, b.min.z - 0.4f);
                var tl = tail.AddComponent<Light>(); tl.type = LightType.Point; tl.range = 5f; tl.intensity = 6f; tl.color = new Color(1f, 0.08f, 0.05f);
                headlights.Add(tl);
            }

            // overhead rim lights: violet and cyan
            foreach (var (pos, col) in new[] { (new Vector3(-4f, 5f, 3f), new Color(0.6f, 0.25f, 1f)), (new Vector3(4.5f, 4.5f, 2.5f), new Color(0.2f, 0.8f, 1f)) })
            {
                var go = new GameObject("RimSpot");
                go.transform.position = pos;
                go.transform.LookAt(new Vector3(0f, 0.4f, 0f));
                var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.range = 20f; l.spotAngle = 60f; l.intensity = 60f; l.color = col;
            }

            // car-park lamps (sodium orange), neon pillars, and the city all around
            var post = Mat("LampPost", new Color(0.12f, 0.12f, 0.14f), 0.5f);
            var bulb = Mat("SodiumBulb", new Color(1f, 0.7f, 0.35f), 0.5f); Emissive(bulb, new Color(1f, 0.6f, 0.25f) * 6f);
            Vector3[] lamps = { new Vector3(-11f, 0f, 9f), new Vector3(12f, 0f, 11f), new Vector3(-14f, 0f, -6f), new Vector3(15f, 0f, -4f) };
            foreach (var lp in lamps)
            {
                Prim(PrimitiveType.Cylinder, null, lp + Vector3.up * 3.5f, new Vector3(0.18f, 3.5f, 0.18f), post);
                Prim(PrimitiveType.Sphere, null, lp + Vector3.up * 7.1f, Vector3.one * 0.6f, bulb);
                var lg = new GameObject("SodiumLamp"); lg.transform.position = lp + Vector3.up * 6.8f;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 20f; l.intensity = 28f; l.color = new Color(1f, 0.62f, 0.3f);
            }
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.Lerp(-0.2f, Mathf.PI * 1.2f, i / 9f);
                Vector3 p = new Vector3(Mathf.Cos(a) * 22f, 0f, Mathf.Sin(a) * 22f + 6f);
                Prim(PrimitiveType.Cube, null, p + Vector3.up * 3f, new Vector3(0.35f, 6f, 0.35f), i % 2 == 0 ? pink : cyan);
            }
            var b1 = BuildingMat("Building_A", new Vector2(3, 5));
            var b2 = BuildingMat("Building_B", new Vector2(3, 10));
            var b3 = BuildingMat("Building_C", new Vector2(2, 14));
            for (int i = 0; i < 140; i++)
            {
                float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float r = UnityEngine.Random.Range(70f, 260f);
                Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                float w = UnityEngine.Random.Range(14f, 34f), d = UnityEngine.Random.Range(14f, 34f);
                float h = Mathf.Lerp(30f, 190f, Mathf.Pow(UnityEngine.Random.value, 1.5f)) * (r > 160f ? 1.4f : 1f);
                var m = h < 70f ? b1 : h < 130f ? b2 : b3;
                Prim(PrimitiveType.Cube, null, p + Vector3.up * h * 0.5f, new Vector3(w, h, d), m, rot: Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 90f), 0f));
                if (UnityEngine.Random.value < 0.35f)
                {
                    Vector3 toC = -p.normalized;
                    Prim(PrimitiveType.Cube, null, p + toC * (Mathf.Max(w, d) * 0.5f + 0.3f) + Vector3.up * UnityEngine.Random.Range(10f, h * 0.8f),
                        new Vector3(UnityEngine.Random.Range(8f, 18f), 2.4f, 0.4f), UnityEngine.Random.value < 0.5f ? pink : cyan, rot: Quaternion.LookRotation(toC));
                }
            }

            // elevated highway with streaming traffic behind the car park
            var deck = Mat("HighwayDeck", new Color(0.06f, 0.06f, 0.08f), 0.4f);
            var hwy = new GameObject("Highway").transform;
            hwy.position = new Vector3(0f, 5.5f, 44f);
            Prim(PrimitiveType.Cube, hwy, hwy.position + Vector3.down * 0.4f, new Vector3(380f, 0.8f, 9f), deck);
            Prim(PrimitiveType.Cube, hwy, hwy.position + new Vector3(0f, 0.55f, 4.4f), new Vector3(380f, 0.3f, 0.2f), cyan);
            Prim(PrimitiveType.Cube, hwy, hwy.position + new Vector3(0f, 0.55f, -4.4f), new Vector3(380f, 0.3f, 0.2f), pink);
            for (int i = -6; i <= 6; i++)
                Prim(PrimitiveType.Cube, hwy, new Vector3(i * 30f, 2.55f, 44f), new Vector3(2f, 5.1f, 2.6f), deck);
            var traffic = new GameObject("Traffic");
            traffic.transform.position = hwy.position + Vector3.up * 0.7f;
            var mt = traffic.AddComponent<MenuTraffic>();
            Set(mt, "additive", AdditiveMat());

            // big neon sign on the skyline
            var signRoot = new GameObject("NeonSign").transform;
            signRoot.position = new Vector3(-22f, 13f, 66f);
            signRoot.rotation = Quaternion.LookRotation(signRoot.position - new Vector3(3.2f, 1.6f, -6.2f));
            var frame = Prim(PrimitiveType.Cube, signRoot, signRoot.position, new Vector3(30f, 7f, 0.6f), Mat("SignBack", new Color(0.03f, 0.02f, 0.06f), 0.3f), rot: signRoot.rotation);
            foreach (var (dy, mat) in new[] { (3.6f, pink), (-3.6f, cyan) })
                Prim(PrimitiveType.Cube, signRoot, signRoot.position + signRoot.up * dy - signRoot.forward * 0.35f, new Vector3(30.5f, 0.35f, 0.2f), mat, rot: signRoot.rotation);
            var signText = new GameObject("SignText");
            signText.transform.SetParent(signRoot, false);
            signText.transform.position = signRoot.position - signRoot.forward * 0.4f;
            signText.transform.rotation = signRoot.rotation;
            var tmp = signText.AddComponent<TextMeshPro>();
            tmp.text = "SAMURAI SPRINT"; tmp.fontSize = 60f; tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.55f, 0.95f);
            tmp.rectTransform.sizeDelta = new Vector2(29f, 6f);
            tmp.enableAutoSizing = true; tmp.fontSizeMin = 10f; tmp.fontSizeMax = 80f;
            var signLight = new GameObject("SignGlow"); signLight.transform.position = signRoot.position - signRoot.forward * 4f;
            var sgl = signLight.AddComponent<Light>(); sgl.type = LightType.Point; sgl.range = 30f; sgl.intensity = 25f; sgl.color = new Color(1f, 0.3f, 0.8f);

            // low mist drifting over the wet ground
            var mistGo = new GameObject("GroundMist");
            mistGo.transform.position = new Vector3(0f, 0.4f, 13f);
            var mist = mistGo.AddComponent<ParticleSystem>();
            var mm = mist.main;
            mm.startLifetime = 9f; mm.startSpeed = 0.35f; mm.startSize = new ParticleSystem.MinMaxCurve(6f, 11f);
            mm.startColor = new Color(0.45f, 0.35f, 0.85f, 0.03f); mm.maxParticles = 120; mm.prewarm = true;
            mm.simulationSpace = ParticleSystemSimulationSpace.World;
            var me = mist.emission; me.rateOverTime = 12f;
            var ms = mist.shape; ms.shapeType = ParticleSystemShapeType.Box; ms.scale = new Vector3(40f, 0.4f, 16f);
            var mc = mist.colorOverLifetime; mc.enabled = true;
            var mg = new Gradient();
            mg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                       new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.4f), new GradientAlphaKey(0f, 1f) });
            mc.color = mg;
            mistGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = AdditiveMat();

            // rain
            var rainGo = new GameObject("Rain");
            rainGo.transform.position = new Vector3(0f, 22f, 4f);
            rainGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var rain = rainGo.AddComponent<ParticleSystem>();
            var rm = rain.main;
            rm.startLifetime = 1.4f; rm.startSpeed = 20f; rm.startSize = 0.03f; rm.maxParticles = 6000;
            rm.startColor = new Color(0.65f, 0.75f, 1f, 0.35f);
            rm.simulationSpace = ParticleSystemSimulationSpace.World;
            var re = rain.emission; re.rateOverTime = 2600f;
            var rs = rain.shape; rs.shapeType = ParticleSystemShapeType.Box; rs.scale = new Vector3(50f, 40f, 1f);
            var rr = rainGo.GetComponent<ParticleSystemRenderer>();
            rr.sharedMaterial = AdditiveMat(); rr.renderMode = ParticleSystemRenderMode.Stretch; rr.velocityScale = 0.03f; rr.lengthScale = 1f;

            // --- UI
            var canvas = MakeCanvas("MenuCanvas");
            var ctrlGo = new GameObject("MainMenuController");
            ctrlGo.transform.SetParent(canvas.transform, false);
            var ctrl = ctrlGo.AddComponent<MainMenuController>();

            var main = MakePanel(canvas.transform, "MainPanel", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 0), new Vector2(560, 920), new Color(0.02f, 0.02f, 0.07f, 0.72f));
            var mainGroup = main.gameObject.AddComponent<CanvasGroup>();
            MakeText(main, "Title", GameTitle, 52, TextAlignmentOptions.Center, new Vector2(0, -40), new Vector2(540, 100), accent, anchor: new Vector2(0.5f, 1));
            MakeText(main, "Subtitle", "MIDNIGHT TIME-ATTACK CHAMPIONSHIP", 22, TextAlignmentOptions.Center, new Vector2(0, -135), new Vector2(540, 40), new Color(0.75f, 0.6f, 1f), anchor: new Vector2(0.5f, 1));
            var driver = T(main, "Driver", "DRIVER", 22, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -172), new Vector2(520, 32), Color.white, true);
            var startBtn = MakeButton(main, "Start Championship", new Vector2(0, -212), ctrl.Play, accent);
            startBtn.GetComponent<Image>().color = new Color(0.78f, 0.1f, 0.16f, 1f);   // the main call to action: red
            ((RectTransform)startBtn.transform).sizeDelta = new Vector2(440, 74);
            var tougeBtn = MakeButton(main, "Touge Showdown", new Vector2(0, -296), ctrl.PlayTouge, accent);
            MakeButton(main, "Practice", new Vector2(0, -370), ctrl.ShowPractice, accent);
            MakeButton(main, "Garage", new Vector2(0, -444), ctrl.ShowGarage, accent);
            MakeButton(main, "Profiles", new Vector2(0, -518), ctrl.ShowProfiles, accent);
            MakeButton(main, "Best Times", new Vector2(0, -592), ctrl.ShowRecords, accent);
            MakeButton(main, "Settings", new Vector2(0, -666), ctrl.ShowSettings, accent);
            MakeButton(main, "Quit", new Vector2(0, -740), ctrl.Quit, accent);
            var hs = MakeText(main, "HighScore", "Championship High Score: 0", 26, TextAlignmentOptions.Center, new Vector2(0, -835), new Vector2(540, 40), accent, anchor: new Vector2(0.5f, 1));
            Set(ctrl, "driverText", driver);
            Set(ctrl, "tougeButton", tougeBtn.GetComponent<UnityEngine.UI.Button>());
            Set(ctrl, "tougeLabel", tougeBtn.transform.Find("Label").GetComponent<TMP_Text>());

            var rec = MakePanel(canvas.transform, "RecordsPanel", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 0), new Vector2(560, 760), new Color(0.02f, 0.02f, 0.07f, 0.8f));
            MakeText(rec, "Title", "BEST TIMES", 56, TextAlignmentOptions.Center, new Vector2(0, -30), new Vector2(540, 80), accent, anchor: new Vector2(0.5f, 1));
            var recText = MakeText(rec, "Records", "", 26, TextAlignmentOptions.TopLeft, new Vector2(0, -120), new Vector2(480, 460), Color.white, anchor: new Vector2(0.5f, 1));
            MakeButton(rec, "Reset Records", new Vector2(0, -600), ctrl.ResetRecords, new Color(1f, 0.4f, 0.4f));
            MakeButton(rec, "Back", new Vector2(0, -690), ctrl.ShowMain, accent);

            var settings = SettingsPanel(canvas.transform, accent, ctrl.ShowMain);
            var garage = GaragePanel(canvas.transform, accent, ctrl.ShowMain, ctrl.ShowGarage, ctrl.ShowPaint);
            var paint = PaintPanel(canvas.transform, accent, ctrl.ShowMain, ctrl.ShowGarage, ctrl.ShowPaint);
            var practice = PracticePanel(canvas.transform, accent, ctrl.ShowMain);
            var profiles = ProfilePanel(canvas.transform, accent, ctrl.ShowMain);
            Set(ctrl, "profilePanel", profiles);
            profiles.SetActive(false);

            Set(ctrl, "practicePanel", practice);
            Set(ctrl, "paintPanel", paint);
            Set(ctrl, "garagePanel", garage);
            Set(ctrl, "mainPanel", main.gameObject);
            Set(ctrl, "recordsPanel", rec.gameObject);
            Set(ctrl, "settingsPanel", settings);
            Set(ctrl, "highScoreText", hs);
            Set(ctrl, "recordsText", recText);
            foreach (var go in new[] { practice, paint, garage, rec.gameObject, settings }) go.SetActive(false);

            // --- intro overlay (drawn above every panel)
            var big = T(canvas.transform, "IntroTitle", GameTitle, 150, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(1800, 220), Color.white, true);
            var bigSub = T(canvas.transform, "IntroSubtitle", "MIDNIGHT  CHAMPIONSHIP", 36, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -70), new Vector2(1400, 60), new Color(0.75f, 0.55f, 1f), true);
            var slashGo = new GameObject("Slash", typeof(RectTransform), typeof(Image));
            slashGo.transform.SetParent(canvas.transform, false);
            var slashRt = (RectTransform)slashGo.transform;
            slashRt.anchorMin = slashRt.anchorMax = new Vector2(0.5f, 0.5f);
            slashRt.sizeDelta = new Vector2(1400, 9); slashRt.localRotation = Quaternion.Euler(0f, 0f, -11f);
            var slashImg = slashGo.GetComponent<Image>(); slashImg.color = new Color(1f, 1f, 1f, 0.95f); slashImg.raycastTarget = false;
            var fadeGo = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            fadeGo.transform.SetParent(canvas.transform, false);
            var fadeRt = (RectTransform)fadeGo.transform;
            fadeRt.anchorMin = Vector2.zero; fadeRt.anchorMax = Vector2.one; fadeRt.offsetMin = fadeRt.offsetMax = Vector2.zero;
            var fadeImg = fadeGo.GetComponent<Image>(); fadeImg.color = Color.black;

            var intro = ctrlGo.AddComponent<MenuIntro>();
            Set(intro, "cameraRig", camGo.transform);
            if (showCar != null) Set(intro, "car", showCar.transform);
            SetArray(intro, "headlights", headlights.ToArray());
            if (spinner != null) Set(intro, "turntable", spinner);
            Set(intro, "ambience", amb);
            Set(intro, "fade", fadeImg);
            Set(intro, "slash", slashRt);
            Set(intro, "bigTitle", big);
            Set(intro, "bigSubtitle", bigSub);
            Set(intro, "menuPanel", main);
            Set(intro, "menuGroup", mainGroup);

            SetupCameraQuality(cam);
            AddVolume("Menu", 1.9f, 0.05f, 22f, 14f, 0.48f, -12f);

            string scenePath = SceneDir + "/MainMenu.unity";
            ApplyFont();
            EditorSceneManager.SaveScene(scene, scenePath);
            return scenePath;
        }

        // ------------------------------------------------------------------ results

        /// <summary>Resources/LoadingScreen.prefab: track name, controls map, tip and progress bar.</summary>
        static void BuildLoadingScreen()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Color accent = new Color(1f, 0.82f, 0.25f);
            var canvas = MakeCanvas("LoadingScreen");
            canvas.GetComponent<UnityEngine.Canvas>().sortingOrder = 1000;
            Object.DestroyImmediate(Object.FindFirstObjectByType<EventSystem>()?.gameObject);
            var group = canvas.AddComponent<CanvasGroup>();
            var ls = canvas.AddComponent<LoadingScreen>();

            var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(canvas.transform, false);
            var bgRt = (RectTransform)bg.transform; bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one; bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = new Color(0.03f, 0.02f, 0.07f, 1f);
            for (int k = 0; k < 3; k++)
            {
                var st = new GameObject($"Stripe{k}", typeof(RectTransform), typeof(Image));
                st.transform.SetParent(canvas.transform, false);
                var srt = (RectTransform)st.transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(560 + k * 80, 0); srt.sizeDelta = new Vector2(30 - k * 8, 2400); srt.localRotation = Quaternion.Euler(0, 0, -24);
                st.GetComponent<Image>().color = k == 0 ? new Color(1f, 0.15f, 0.3f, 0.55f) : new Color(0.6f, 0.3f, 1f, 0.25f);
            }

            var title = T(canvas.transform, "Title", "TRACK", 96, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(90, -90), new Vector2(1300, 120), accent, true);
            var sub = T(canvas.transform, "Subtitle", "", 30, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(96, -210), new Vector2(1300, 44), new Color(0.75f, 0.6f, 1f), true);

            // controls map
            var card = Card(canvas.transform, "Controls", new Vector2(0, 0.5f), new Vector2(90, 20), new Vector2(980, 470), accent);
            T(card, "Head", "CONTROLS", 30, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(28, -18), new Vector2(400, 40), accent, true);
            T(card, "Kb", "KEYBOARD", 20, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(420, -26), new Vector2(240, 30), new Color(0.7f, 0.7f, 0.8f), true);
            T(card, "Pad", "GAMEPAD", 20, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(700, -26), new Vector2(240, 30), new Color(0.7f, 0.7f, 0.8f), true);
            string[,] rows =
            {
                { "THROTTLE", "W  /  UP", "RT" }, { "BRAKE / REVERSE", "S  /  DOWN", "LT" }, { "STEER", "A D  /  LEFT RIGHT", "LEFT STICK" },
                { "HANDBRAKE", "SPACE", "A" }, { "NITROUS", "SHIFT", "B" }, { "CAMERA", "C", "VIEW" },
                { "BACK ON TRACK", "R", "Y" }, { "PAUSE", "ESC  /  P", "START" },
            };
            for (int r = 0; r < rows.GetLength(0); r++)
            {
                float y = -74 - r * 47;
                T(card, $"Act{r}", rows[r, 0], 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(28, y), new Vector2(380, 40), Color.white, true);
                T(card, $"Key{r}", rows[r, 1], 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(420, y), new Vector2(270, 40), accent, true);
                T(card, $"Btn{r}", rows[r, 2], 22, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(700, y), new Vector2(260, 40), new Color(0.55f, 0.85f, 1f), true);
            }

            // tip + progress
            var tipCard = Card(canvas.transform, "Tip", new Vector2(0, 0), new Vector2(90, 120), new Vector2(1500, 110), new Color(1f, 0.25f, 0.35f));
            T(tipCard, "Label", "TIP", 26, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(90, 40), new Color(1f, 0.35f, 0.45f), true);
            var tip = T(tipCard, "Text", "", 24, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(120, 0), new Vector2(1350, 90), Color.white, false);
            tip.textWrappingMode = TextWrappingModes.Normal;
            var barBg = new GameObject("ProgressBG", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(canvas.transform, false);
            var bbRt = (RectTransform)barBg.transform; bbRt.anchorMin = new Vector2(0, 0); bbRt.anchorMax = new Vector2(1, 0); bbRt.pivot = new Vector2(0.5f, 0);
            bbRt.offsetMin = new Vector2(90, 60); bbRt.offsetMax = new Vector2(-90, 72);
            var bbImg = barBg.GetComponent<Image>(); bbImg.sprite = UiSprite(); bbImg.type = Image.Type.Sliced; bbImg.color = new Color(1, 1, 1, 0.1f);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var fRt = (RectTransform)fillGo.transform; fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one; fRt.offsetMin = fRt.offsetMax = Vector2.zero;
            var fill = fillGo.GetComponent<Image>(); fill.sprite = UiSprite(); fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.color = accent;
            var spin = new GameObject("Spinner", typeof(RectTransform), typeof(Image));
            spin.transform.SetParent(canvas.transform, false);
            var spRt = (RectTransform)spin.transform; spRt.anchorMin = spRt.anchorMax = new Vector2(1, 0); spRt.anchoredPosition = new Vector2(-130, 190); spRt.sizeDelta = new Vector2(70, 70);
            var spImg = spin.GetComponent<Image>(); spImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"); spImg.type = Image.Type.Filled;
            spImg.fillMethod = Image.FillMethod.Radial360; spImg.fillAmount = 0.75f; spImg.color = new Color(1f, 0.25f, 0.4f);

            Set(ls, "group", group);
            Set(ls, "titleText", title);
            Set(ls, "subtitleText", sub);
            Set(ls, "tipText", tip);
            Set(ls, "progressFill", fill);
            Set(ls, "spinner", spRt);
            ApplyFont();
            tip.enableAutoSizing = true; tip.fontSizeMax = 24f; tip.fontSizeMin = 14f; tip.textWrappingMode = TextWrappingModes.Normal;

            string dir = Root + "/Resources";
            PrefabUtility.SaveAsPrefabAsset(canvas, dir + "/LoadingScreen.prefab");
            Object.DestroyImmediate(canvas);
        }

        static string BuildResults()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Color accent = new Color(1f, 0.82f, 0.25f);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.04f, 0.1f);
            camGo.AddComponent<AudioListener>();

            SetupCameraQuality(cam);
            var canvas = MakeCanvas("ResultsCanvas");
            var ctrlGo = new GameObject("ResultsController");
            ctrlGo.transform.SetParent(canvas.transform, false);
            var ctrl = ctrlGo.AddComponent<ResultsController>();

            var bdGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bdGo.transform.SetParent(canvas.transform, false);
            var bdRt = (RectTransform)bdGo.transform; bdRt.anchorMin = Vector2.zero; bdRt.anchorMax = Vector2.one; bdRt.offsetMin = bdRt.offsetMax = Vector2.zero;
            var backdrop = bdGo.GetComponent<Image>(); backdrop.color = new Color(0.1f, 0.02f, 0.22f, 0.9f);
            for (int k = 0; k < 3; k++)   // diagonal speed stripes
            {
                var st = new GameObject($"Stripe{k}", typeof(RectTransform), typeof(Image));
                st.transform.SetParent(canvas.transform, false);
                var srt = (RectTransform)st.transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2(-520 + k * 90, 0); srt.sizeDelta = new Vector2(26 - k * 7, 2400); srt.localRotation = Quaternion.Euler(0, 0, -24);
                st.GetComponent<Image>().color = k == 0 ? new Color(1f, 0.15f, 0.3f, 0.5f) : new Color(1f, 1f, 1f, 0.1f);
            }
            var panel = MakePanel(canvas.transform, "Panel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-120, 0), new Vector2(900, 1000), new Color(0, 0, 0, 0.6f));
            var panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            var rank = T(canvas.transform, "Rank", "S", 340, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(640, 90), new Vector2(520, 380), Color.white, true);
            var rankWord = T(canvas.transform, "RankWord", "SAVAGE", 60, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(640, -150), new Vector2(560, 90), Color.white, true);
            var slashGo = new GameObject("Slash", typeof(RectTransform), typeof(Image));
            slashGo.transform.SetParent(canvas.transform, false);
            var slashRt = (RectTransform)slashGo.transform;
            slashRt.anchorMin = slashRt.anchorMax = new Vector2(0.5f, 0.5f); slashRt.sizeDelta = new Vector2(1500, 8); slashRt.localRotation = Quaternion.Euler(0, 0, -12);
            slashGo.GetComponent<Image>().raycastTarget = false;
            slashGo.SetActive(false);
            var title = MakeText(panel, "Title", "Results", 44, TextAlignmentOptions.Center, new Vector2(0, -30), new Vector2(880, 90), accent, anchor: new Vector2(0.5f, 1));
            var badge = MakePanel(panel, "NewRecord", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -130), new Vector2(360, 50), new Color(1f, 0.82f, 0.25f, 0.9f));
            MakeText(badge, "Label", "NEW RECORD!", 32, TextAlignmentOptions.Center, Vector2.zero, new Vector2(360, 50), Color.black, anchor: new Vector2(0.5f, 0.5f));
            var details = MakeText(panel, "Details", "", 30, TextAlignmentOptions.TopLeft, new Vector2(0, -190), new Vector2(700, 400), Color.white, anchor: new Vector2(0.5f, 1));
            var total = MakeText(panel, "Total", "", 32, TextAlignmentOptions.Center, new Vector2(0, -600), new Vector2(860, 90), accent, anchor: new Vector2(0.5f, 1));
            var next = MakeButton(panel, "Next Race", new Vector2(-220, -730), ctrl.Next, accent);
            MakeButton(panel, "Retry", new Vector2(220, -730), ctrl.Retry, accent);
            MakeButton(panel, "Main Menu", new Vector2(-220, -820), ctrl.MainMenu, accent);
            MakeButton(panel, "Quit", new Vector2(220, -820), ctrl.Quit, accent);
            MakeButton(panel, "Watch Replay", new Vector2(0, -905), ctrl.WatchReplay, accent);

            Set(ctrl, "titleText", title);
            Set(ctrl, "detailsText", details);
            Set(ctrl, "totalText", total);
            Set(ctrl, "nextButton", next);
            Set(ctrl, "newRecordBadge", badge.gameObject);
            Set(ctrl, "panel", panel);
            Set(ctrl, "panelGroup", panelGroup);
            Set(ctrl, "rankText", rank);
            Set(ctrl, "rankWordText", rankWord);
            Set(ctrl, "backdrop", backdrop);
            Set(ctrl, "slash", slashRt);

            string p = SceneDir + "/Results.unity";
            ApplyFont();
            EditorSceneManager.SaveScene(scene, p);
            return p;
        }

        // ------------------------------------------------------------------ settings panel

        static GameObject SettingsPanel(Transform parent, Color accent, UnityAction onBack)
        {
            var panel = MakePanel(parent, "SettingsPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 880), new Color(0.05f, 0.05f, 0.1f, 0.95f));
            var menu = panel.gameObject.AddComponent<SettingsMenu>();
            MakeText(panel, "Title", "SETTINGS", 56, TextAlignmentOptions.Center, new Vector2(0, -25), new Vector2(600, 80), accent, anchor: new Vector2(0.5f, 1));

            var res = UIResources();
            string[] volNames = { "Master", "Car", "Effects", "Music" };
            var sliders = new Object[4]; var labels = new Object[4];
            for (int i = 0; i < 4; i++)
            {
                float y = -110 - i * 78;
                labels[i] = MakeText(panel, $"{volNames[i]}Label", volNames[i] + " 80%", 26, TextAlignmentOptions.Left, new Vector2(-250, y), new Vector2(500, 34), Color.white, anchor: new Vector2(0.5f, 1), pivotLeft: true);
                var sl = DefaultControls.CreateSlider(res);
                sl.name = volNames[i] + "Slider";
                sl.transform.SetParent(panel, false);
                Place(sl.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0, y - 42), new Vector2(500, 26));
                sl.AddComponent<UISound>();
                sliders[i] = sl.GetComponent<Slider>();
            }

            MakeText(panel, "QualityLabel", "Graphics Quality", 26, TextAlignmentOptions.Left, new Vector2(-250, -425), new Vector2(500, 36), Color.white, anchor: new Vector2(0.5f, 1), pivotLeft: true);
            var dd = TMP_DefaultControls.CreateDropdown(TmpResources());
            dd.name = "QualityDropdown";
            dd.transform.SetParent(panel, false);
            Place(dd.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0, -470), new Vector2(500, 50));

            var toggle = DefaultControls.CreateToggle(res);
            toggle.name = "GhostToggle";
            toggle.transform.SetParent(panel, false);
            Place(toggle.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(0, -545), new Vector2(500, 40));
            var label = toggle.transform.Find("Label");
            if (label != null)
            {
                var legacy = label.GetComponent<UnityEngine.UI.Text>();
                if (legacy != null) Object.DestroyImmediate(legacy);
                var t = label.gameObject.AddComponent<TextMeshProUGUI>();
                t.text = "Show best-lap ghost"; t.fontSize = 28; t.color = Color.white;
                t.alignment = TextAlignmentOptions.Left;
            }

            // rival AI: difficulty + catch-up, each a  < value >  row
            string[] aiLabels = { "RIVAL SKILL", "CATCH-UP" };
            UnityAction<int>[] aiActs = { menu.ChangeDifficulty, menu.ChangeCatchUp };
            var aiValues = new TextMeshProUGUI[2];
            for (int i = 0; i < 2; i++)
            {
                var row = Card(panel, $"AIOption{i}", new Vector2(0.5f, 1), new Vector2(0, -600 - i * 78), new Vector2(560, 66), accent);
                ((RectTransform)row).pivot = new Vector2(0.5f, 1);
                T(row, "Label", aiLabels[i], 22, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), new Vector2(22, 0), new Vector2(190, 30), new Color(0.75f, 0.75f, 0.8f), true);
                SmallButton(row, "<", new Vector2(220, 0), 54, accent, aiActs[i], -1);
                aiValues[i] = T(row, "Value", "-", 26, TextAlignmentOptions.Center, new Vector2(0f, 0.5f), new Vector2(278, 0), new Vector2(200, 40), Color.white, true);
                SmallButton(row, ">", new Vector2(484, 0), 54, accent, aiActs[i], 1);
            }
            MakeButton(panel, "Back", new Vector2(0, -785), onBack, accent);

            dd.AddComponent<UISound>();
            toggle.AddComponent<UISound>();
            SetArray(menu, "volumeSliders", sliders);
            SetArray(menu, "volumeLabels", labels);
            Set(menu, "qualityDropdown", dd.GetComponent<TMP_Dropdown>());
            Set(menu, "ghostToggle", toggle.GetComponent<Toggle>());
            Set(menu, "difficultyText", aiValues[0]);
            Set(menu, "catchUpText", aiValues[1]);
            return panel.gameObject;
        }

        // ------------------------------------------------------------------ UI helpers

        static GameObject MakeCanvas(string name)
        {
            var go = new GameObject(name);
            var c = go.AddComponent<UnityEngine.Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();

            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
            return go;
        }

        static RectTransform MakePanel(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            img.type = Image.Type.Sliced;
            return rt;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, string value, float size, TextAlignmentOptions align,
            Vector2 pos, Vector2 box, Color color, Vector2? anchor = null, bool rightAnchored = false, bool pivotLeft = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Vector2 a = anchor ?? (rightAnchored ? new Vector2(1, 1) : new Vector2(0, 1));
            rt.anchorMin = rt.anchorMax = a;
            rt.pivot = pivotLeft ? new Vector2(0, 1) : rightAnchored ? new Vector2(1, 1) : anchor.HasValue ? new Vector2(0.5f, a.y >= 1f ? 1f : 0.5f) : new Vector2(0, 1);
            if (anchor.HasValue && a.x == 0f) rt.pivot = new Vector2(0, a.y >= 1f ? 1f : a.y <= 0f ? 0f : 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = size >= 40 ? FontStyles.Bold : FontStyles.Normal;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static GameObject MakeButton(Transform parent, string label, Vector2 pos, UnityAction action, Color accent)
        {
            var go = new GameObject(label + "Button", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, new Vector2(0.5f, 1), pos, new Vector2(400, 70));
            var img = go.GetComponent<Image>();
            img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            img.type = Image.Type.Sliced;
            img.color = new Color(0.12f, 0.12f, 0.2f, 0.95f);
            var b = go.GetComponent<UnityEngine.UI.Button>();
            var colors = b.colors;
            colors.highlightedColor = accent;
            colors.selectedColor = accent * 0.85f;
            colors.pressedColor = accent * 0.7f;
            b.colors = colors;
            if (action != null) UnityEventTools.AddPersistentListener(b.onClick, action);
            go.AddComponent<UISound>();

            var t = MakeText(go.transform, "Label", label, 32, TextAlignmentOptions.Center, Vector2.zero, new Vector2(400, 70), Color.white, anchor: new Vector2(0.5f, 0.5f));
            t.fontStyle = FontStyles.Bold;
            return go;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, anchor.y >= 1f ? 1f : 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static DefaultControls.Resources UIResources()
        {
            return new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
                dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
                mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
            };
        }

        static TMP_DefaultControls.Resources TmpResources()
        {
            return new TMP_DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
                dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
                mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
            };
        }

        // ------------------------------------------------------------------ car skin

        /// <summary>Hides the MVC car's body and puts the ICONIC Samurai body on it (keeps MVC's wheels).</summary>
        /// <summary>
        /// One drivable player car with everything the race needs (racer, ghost recorder, assists,
        /// boost, audio, nitrous FX). The Samurai gets the Samurai body and the paint shop; the other
        /// garage cars keep their own MVC bodies.
        /// </summary>
        static GameObject BuildPlayerCar(string prefab, string name, bool samurai, Vector3 pos, Quaternion rot, TrackStyle style,
                                         out Racer racer, out GhostRecorder recorder)
        {
            racer = null; recorder = null;
            var car = InstantiatePrefab(prefab, name);
            if (car == null) return null;
            car.transform.SetPositionAndRotation(pos, rot);
            car.tag = "Player";
            SimplifyBodyColliders(car);
            if (samurai) ApplySkin(car, PlayerSkin);
            racer = car.AddComponent<Racer>();
            racer.displayName = "You";
            racer.isPlayer = true;
            recorder = car.AddComponent<GhostRecorder>();
            car.AddComponent<SetPlayerVehicle>();
            car.AddComponent<WallAssist>();
            car.AddComponent<PerformanceBoost>();
            car.AddComponent<CarAudioFX>();
            car.AddComponent<HandlingAssist>();
            car.AddComponent<CarAudioMixer>();
            if (samurai) AddPaint(car);
            if (style == TrackStyle.Night || style == TrackStyle.Touge) AddHeadlights(car);
            var nitro = car.AddComponent<NitrousController>();
            Set(nitro, "additive", AdditiveMat());
            Set(nitro, "chrome", ChromeMat());
            return car;
        }

        /// <summary>
        /// The MVC Supra's body uses detailed convex mesh colliders that exceed Unity's 255-polygon limit
        /// (Unity then builds partial hulls and logs a warning on every load). MVC expects its body
        /// MeshColliders to stay, so each keeps its component and material but gets a simple 12-triangle
        /// box mesh fitted to the piece it covers. Together the boxes still follow the body's shape.
        /// </summary>
        static void SimplifyBodyColliders(GameObject car)
        {
            foreach (var mc in car.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc.sharedMesh == null || !mc.convex) continue;
                string path = PathOf(mc.transform, car.transform).ToLowerInvariant();
                if (path.Contains("wheel")) continue;
                if (mc.sharedMesh.triangles.Length / 3 <= 255) continue;   // already fine
                mc.sharedMesh = BoxMeshFor(mc.sharedMesh);
            }
        }

        static readonly Dictionary<Mesh, Mesh> boxMeshCache = new Dictionary<Mesh, Mesh>();

        static Mesh BoxMeshFor(Mesh src)
        {
            if (boxMeshCache.TryGetValue(src, out var m) && m != null) return m;
            var b = src.bounds;
            Vector3 c = b.center, e = b.extents;
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++)
                v[i] = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            int[] t =
            {
                0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,   0, 1, 4, 1, 5, 4,
                2, 6, 3, 3, 6, 7,   0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,
            };
            m = new Mesh { name = src.name + "_ColBox", vertices = v, triangles = t };
            m.RecalculateNormals(); m.RecalculateBounds();
            string mp = MatDir + "/ColBox_" + MakeSafe(src.name) + "_" + boxMeshCache.Count + ".asset";
            AssetDatabase.DeleteAsset(mp);
            AssetDatabase.CreateAsset(m, mp);
            boxMeshCache[src] = m;
            return m;
        }

        static string MakeSafe(string n)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            return n.Replace(' ', '_').Replace('#', '_');
        }

        /// <summary>
        /// Adds every other garage car's body shell to the player car as an inactive child
        /// ("Body_<id>"), scaled and placed so its wheel arches line up with this chassis' wheels.
        /// PlayerBodySelector shows the one picked in the garage.
        /// </summary>
        static void AddAltBodies(GameObject car)
        {
            Transform cFL = FindDeep(car.transform, "WheelFL"), cFR = FindDeep(car.transform, "WheelFR");
            Transform cRL = FindDeep(car.transform, "WheelRL"), cRR = FindDeep(car.transform, "WheelRR");
            if (cFL == null || cFR == null || cRL == null || cRR == null) { Debug.LogWarning("[Builder] chassis wheels not found; no alt bodies"); return; }
            Vector3 cFront = (cFL.position + cFR.position) * 0.5f, cRear = (cRL.position + cRR.position) * 0.5f;

            var bodies = new List<Object>();
            var ids = new List<string>();
            var engines = new List<PlayerBodySelector.EngineSpec>();
            for (int k = 0; k < AltCarPrefabs.Length; k++)
            {
                var m = DisplayModel(AltCarPrefabs[k], "Body_" + CarCatalog.Ids[k + 1]);
                if (m == null) continue;
                m.transform.SetPositionAndRotation(car.transform.position, car.transform.rotation);
                Transform aFL = FindDeep(m.transform, "WheelFL"), aFR = FindDeep(m.transform, "WheelFR");
                Transform aRL = FindDeep(m.transform, "WheelRL"), aRR = FindDeep(m.transform, "WheelRR");
                if (aFL == null || aFR == null || aRL == null || aRR == null) { Object.DestroyImmediate(m); continue; }
                Vector3 aFront = (aFL.position + aFR.position) * 0.5f, aRear = (aRL.position + aRR.position) * 0.5f;
                float scale = Vector3.Distance(cFront, cRear) / Mathf.Max(0.5f, Vector3.Distance(aFront, aRear));
                scale = Mathf.Clamp(scale, 0.8f, 1.25f);
                m.transform.localScale = Vector3.one * scale;
                aFront = (aFL.position + aFR.position) * 0.5f; aRear = (aRL.position + aRR.position) * 0.5f;
                m.transform.position += (cFront + cRear) * 0.5f - (aFront + aRear) * 0.5f;
                // the chassis' own wheels do the rolling; hide the shell's wheels, brakes and driver
                foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                {
                    string path = PathOf(r.transform, m.transform).ToLowerInvariant();
                    if (path.Contains("wheel") || path.Contains("rim") || path.Contains("tire") || path.Contains("tyre") ||
                        path.Contains("brake") || path.Contains("disc") || path.Contains("calip") || path.Contains("driver"))
                        r.enabled = false;
                }
                m.transform.SetParent(car.transform, true);
                m.SetActive(false);
                bodies.Add(m); ids.Add(CarCatalog.Ids[k + 1]);
                engines.Add(ReadEngine(AltCarPrefabs[k]));
            }
            var sel = car.AddComponent<PlayerBodySelector>();
            SetArray(sel, "bodies", bodies.ToArray());
            var so = new SerializedObject(sel);
            var idp = so.FindProperty("ids");
            idp.arraySize = ids.Count;
            for (int k = 0; k < ids.Count; k++) idp.GetArrayElementAtIndex(k).stringValue = ids[k];
            so.ApplyModifiedPropertiesWithoutUndo();
            WriteEngines(sel, engines);
            var sb = FindDeep(car.transform, "SamuraiBody");
            if (sb != null) Set(sel, "samuraiBody", sb.gameObject);
            SplitTailLights(car);
            var bl = car.AddComponent<BrakeLights>();
            SetBool(bl, "isPlayer", true);
            AddRimFitter(car);
        }

        /// <summary>
        /// Every garage car's body shell on a rival (inactive "Body_<id>"), scaled onto the Samurai's
        /// wheels like the player's shells. RivalBody shows the car GameManager picked for that rival.
        /// </summary>
        static void AddRivalBodies(GameObject ai)
        {
            Transform cFL = FindDeep(ai.transform, "Wheel_FrontLeft"), cFR = FindDeep(ai.transform, "Wheel_FrontRight");
            Transform cRL = FindDeep(ai.transform, "Wheel_RearLeft"), cRR = FindDeep(ai.transform, "Wheel_RearRight");
            var body = FindDeep(ai.transform, "Body");
            if (cFL == null || cFR == null || cRL == null || cRR == null || body == null) { Debug.LogWarning("[Builder] rival wheels/body not found"); return; }
            Vector3 cFront = (cFL.position + cFR.position) * 0.5f, cRear = (cRL.position + cRR.position) * 0.5f;
            var bodies = new List<Object>();
            var ids = new List<string>();
            for (int k = 0; k < AltCarPrefabs.Length; k++)
            {
                var m = DisplayModel(AltCarPrefabs[k], "Body_" + CarCatalog.Ids[k + 1]);
                if (m == null) continue;
                m.transform.SetPositionAndRotation(ai.transform.position, ai.transform.rotation);
                Transform aFL = FindDeep(m.transform, "WheelFL"), aFR = FindDeep(m.transform, "WheelFR");
                Transform aRL = FindDeep(m.transform, "WheelRL"), aRR = FindDeep(m.transform, "WheelRR");
                if (aFL == null || aFR == null || aRL == null || aRR == null) { Object.DestroyImmediate(m); continue; }
                Vector3 aFront = (aFL.position + aFR.position) * 0.5f, aRear = (aRL.position + aRR.position) * 0.5f;
                float scale = Mathf.Clamp(Vector3.Distance(cFront, cRear) / Mathf.Max(0.5f, Vector3.Distance(aFront, aRear)), 0.8f, 1.25f);
                m.transform.localScale = Vector3.one * scale;
                aFront = (aFL.position + aFR.position) * 0.5f; aRear = (aRL.position + aRR.position) * 0.5f;
                m.transform.position += (cFront + cRear) * 0.5f - (aFront + aRear) * 0.5f;
                // the rival's own (Samurai) wheels roll; hide the shell's wheels, brakes and driver
                foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                {
                    string path = PathOf(r.transform, m.transform).ToLowerInvariant();
                    if (path.Contains("wheel") || path.Contains("rim") || path.Contains("tire") || path.Contains("tyre") ||
                        path.Contains("brake") || path.Contains("disc") || path.Contains("calip") || path.Contains("driver"))
                        r.enabled = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                m.transform.SetParent(ai.transform, true);
                m.SetActive(false);
                bodies.Add(m); ids.Add(CarCatalog.Ids[k + 1]);
            }
            var sel = ai.AddComponent<RivalBody>();
            SetArray(sel, "bodies", bodies.ToArray());
            var so = new SerializedObject(sel);
            var idp = so.FindProperty("ids");
            idp.arraySize = ids.Count;
            for (int k = 0; k < ids.Count; k++) idp.GetArrayElementAtIndex(k).stringValue = ids[k];
            so.ApplyModifiedPropertiesWithoutUndo();
            Set(sel, "samuraiBody", body.gameObject);
        }

        static readonly string[] RimPrefabs =
        {
            "W10_S1", "W10_S2", "W10_S3", "W20_S1", "W20_S2", "W20_S3", "W30_S1", "W30_S2", "W30_S3",
        };

        /// <summary>Aftermarket wheels (RIMS - Lite Edition). style &lt; 0 = the player's choice.</summary>
        static void AddRimFitter(GameObject car, int fixedStyle = -1)
        {
            var list = new List<Object>();
            foreach (var n in RimPrefabs)
                list.Add(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RIMS - Lite Edition/Prefabs/" + n + ".prefab"));
            var f = car.AddComponent<RimFitter>();
            SetArray(f, "rims", list.ToArray());
            if (fixedStyle >= 0)
            {
                SetBool(f, "usePlayerChoice", false);
                var so = new SerializedObject(f);
                so.FindProperty("fixedStyle").intValue = fixedStyle;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static readonly Dictionary<Mesh, Mesh> tailSplitCache = new Dictionary<Mesh, Mesh>();
        static Material tailSplitMat;

        /// <summary>
        /// The Samurai has one "Lights" material for head and tail lights. Give each such mesh a copy
        /// whose rear-facing light triangles are moved into their own sub-mesh with a
        /// "TailLightsSplit" material, so BrakeLights can light the tails on their own.
        /// </summary>
        static void SplitTailLights(GameObject car)
        {
            Vector3 fwd = car.transform.forward;
            foreach (var mr in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mats = mr.sharedMaterials;
                int li = System.Array.FindIndex(mats, m => m != null && m.name == "Lights");
                if (li < 0 || li >= mf.sharedMesh.subMeshCount) continue;

                if (!tailSplitCache.TryGetValue(mf.sharedMesh, out var split) || split == null)
                {
                    var src = mf.sharedMesh;
                    string mp = MatDir + "/" + src.name + "_TailSplit.asset";
                    split = Object.Instantiate(src);
                    split.name = src.name + "_TailSplit";
                    var verts = src.vertices;
                    var tris = src.GetTriangles(li);
                    // rear = behind the light triangles' own centre, along the car's forward axis (mesh space)
                    Vector3 f = mr.transform.InverseTransformDirection(fwd).normalized;
                    float lo = float.MaxValue, hi = float.MinValue;
                    foreach (var v in verts) { float d = Vector3.Dot(v, f); lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
                    float mid = (lo + hi) * 0.5f;   // middle of the whole body along its length
                    var front = new List<int>(); var rear = new List<int>();
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        float c = (Vector3.Dot(verts[tris[t]], f) + Vector3.Dot(verts[tris[t + 1]], f) + Vector3.Dot(verts[tris[t + 2]], f)) / 3f;
                        var dst = c < mid ? rear : front;
                        dst.Add(tris[t]); dst.Add(tris[t + 1]); dst.Add(tris[t + 2]);
                    }
                    split.subMeshCount = src.subMeshCount + 1;
                    for (int k = 0; k < src.subMeshCount; k++) split.SetTriangles(k == li ? front.ToArray() : src.GetTriangles(k), k);
                    split.SetTriangles(rear.ToArray(), src.subMeshCount);
                    split.RecalculateBounds();
                    AssetDatabase.DeleteAsset(mp);
                    AssetDatabase.CreateAsset(split, mp);
                    tailSplitCache[src] = split;
                }
                if (tailSplitMat == null)
                {
                    string matPath = MatDir + "/TailLightsSplit.mat";
                    tailSplitMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (tailSplitMat == null)
                    {
                        tailSplitMat = new Material(mats[li]) { name = "TailLightsSplit" };
                        AssetDatabase.CreateAsset(tailSplitMat, matPath);
                    }
                }
                mf.sharedMesh = split;
                var list = new List<Material>(mats);
                while (list.Count < split.subMeshCount - 1) list.Add(mats[li]);
                list.Add(tailSplitMat);
                mr.sharedMaterials = list.ToArray();
            }
        }

        /// <summary>Reads an MVC car prefab's engine setup (its Vehicle "behaviour" block).</summary>
        static PlayerBodySelector.EngineSpec ReadEngine(string prefabPath)
        {
            var e = new PlayerBodySelector.EngineSpec();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (go == null) return e;
            Component vehicle = null;
            foreach (var c in go.GetComponents<MonoBehaviour>()) if (c != null && c.GetType().Name == "Vehicle") { vehicle = c; break; }
            if (vehicle == null) return e;
            var so = new SerializedObject(vehicle);
            var b = so.FindProperty("behaviour");
            if (b == null) return e;
            SerializedProperty P(string n) => b.FindPropertyRelative(n);
            e.engineName = P("engineName")?.stringValue;
            e.turbochargerName = P("turbochargerName")?.stringValue;
            e.superchargerName = P("superchargerName")?.stringValue;
            e.engineIndex = P("engineIndex")?.intValue ?? 0;
            var asp = P("aspiration");
            e.aspiration = asp == null ? 0 : asp.propertyType == SerializedPropertyType.Enum ? asp.enumValueIndex : asp.intValue;
            e.turbochargerIndex = P("turbochargerIndex")?.intValue ?? 0;
            e.superchargerIndex = P("superchargerIndex")?.intValue ?? 0;
            e.isTurbocharged = P("isTurbocharged")?.boolValue ?? false;
            e.isSupercharged = P("isSupercharged")?.boolValue ?? false;
            // the STI's add-on supercharger whines non-stop (and a real STI is turbo only): drop it
            if (prefabPath.Contains("Subaru")) e.isSupercharged = false;
            e.useExhaustEffects = P("useExhaustEffects")?.boolValue ?? true;
            e.peakPowerRPM = P("peakPowerRPM")?.floatValue ?? 5000f;
            e.peakTorqueRPM = P("peakTorqueRPM")?.floatValue ?? 3500f;
            e.powerCurve = P("powerCurve")?.animationCurveValue;
            e.torqueCurve = P("torqueCurve")?.animationCurveValue;
            return e;
        }

        static void WriteEngines(PlayerBodySelector sel, List<PlayerBodySelector.EngineSpec> engines)
        {
            var so = new SerializedObject(sel);
            var arr = so.FindProperty("engines");
            arr.arraySize = engines.Count;
            for (int i = 0; i < engines.Count; i++)
            {
                var e = engines[i];
                var el = arr.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("engineName").stringValue = e.engineName ?? "";
                el.FindPropertyRelative("turbochargerName").stringValue = e.turbochargerName ?? "";
                el.FindPropertyRelative("superchargerName").stringValue = e.superchargerName ?? "";
                el.FindPropertyRelative("engineIndex").intValue = e.engineIndex;
                el.FindPropertyRelative("aspiration").intValue = e.aspiration;
                el.FindPropertyRelative("turbochargerIndex").intValue = e.turbochargerIndex;
                el.FindPropertyRelative("superchargerIndex").intValue = e.superchargerIndex;
                el.FindPropertyRelative("isTurbocharged").boolValue = e.isTurbocharged;
                el.FindPropertyRelative("isSupercharged").boolValue = e.isSupercharged;
                el.FindPropertyRelative("useExhaustEffects").boolValue = e.useExhaustEffects;
                el.FindPropertyRelative("peakPowerRPM").floatValue = e.peakPowerRPM;
                el.FindPropertyRelative("peakTorqueRPM").floatValue = e.peakTorqueRPM;
                el.FindPropertyRelative("powerCurve").animationCurveValue = e.powerCurve ?? new AnimationCurve();
                el.FindPropertyRelative("torqueCurve").animationCurveValue = e.torqueCurve ?? new AnimationCurve();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A display-only copy of an MVC car for the menu turntable: renderers only, no physics or scripts.</summary>
        static GameObject DisplayModel(string prefab, string name)
        {
            var go = InstantiatePrefab(prefab, name);
            if (go == null) return null;
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            // scripts first (they require the physics components), then everything else but the meshes
            for (int pass = 0; pass < 6 && go.GetComponentsInChildren<MonoBehaviour>(true).Length > 0; pass++)
                foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (c == null) continue;
                    // only remove a script once nothing else on its object still needs it
                    bool needed = false;
                    foreach (var other in c.GetComponents<MonoBehaviour>())
                        if (other != null && other != c && System.Attribute.GetCustomAttributes(other.GetType(), typeof(RequireComponent), true)
                                .Cast<RequireComponent>().Any(rc => rc.m_Type0 == c.GetType() || rc.m_Type1 == c.GetType() || rc.m_Type2 == c.GetType()
                                    || (rc.m_Type0 != null && rc.m_Type0.IsAssignableFrom(c.GetType()))))
                        { needed = true; break; }
                    if (!needed) Object.DestroyImmediate(c);
                }
            foreach (var c in go.GetComponentsInChildren<Joint>(true)) if (c != null) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer || c is LODGroup || c is Rigidbody) continue;
                Object.DestroyImmediate(c);
            }
            foreach (var c in go.GetComponentsInChildren<Rigidbody>(true)) if (c != null) Object.DestroyImmediate(c);
            // drop driver figures and interior helpers if any
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t != null && t != go.transform && t.name.ToLowerInvariant().Contains("driver")) t.gameObject.SetActive(false);
            return go;
        }

        static void ApplySkin(GameObject car, string skinPrefab)
        {
            var skinAsset = AssetDatabase.LoadAssetAtPath<GameObject>(skinPrefab);
            if (skinAsset == null) { Debug.LogWarning("[Builder] Skin prefab not found: " + skinPrefab); return; }

            bool any = false;
            Bounds old = default;
            foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                string path = PathOf(r.transform, car.transform).ToLowerInvariant();
                if (path.Contains("wheel") || path.Contains("rim") || path.Contains("tire") || path.Contains("tyre") ||
                    path.Contains("brake") || path.Contains("disc") || path.Contains("calip") || path.Contains("callip") ||
                    path.Contains("driver")) continue;
                if (!any) { old = r.bounds; any = true; } else old.Encapsulate(r.bounds);
                r.enabled = false;
            }

            var skin = (GameObject)Object.Instantiate(skinAsset);
            Transform body = skin.transform.Find("Meshes/Body");
            if (body == null) body = FindDeep(skin.transform, "Body");
            if (body == null) { Object.DestroyImmediate(skin); return; }

            body.SetParent(car.transform, true);
            body.name = "SamuraiBody";
            Object.DestroyImmediate(skin);
            foreach (var c in body.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            // keep the Samurai's own placement relative to the car root, then nudge to the old body's footprint
            body.localPosition = new Vector3(0f, 0.27f, 0f);
            body.localRotation = Quaternion.identity;
            if (any)
            {
                var nb = body.GetComponent<Renderer>().bounds;
                Vector3 shift = new Vector3(old.center.x - nb.center.x, old.min.y - nb.min.y, old.center.z - nb.center.z);
                body.position += shift;
            }
        }

        static string PathOf(Transform t, Transform root)
        {
            string p = t.name;
            while (t.parent != null && t != root) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }

        // ------------------------------------------------------------------ geometry helpers

        /// <summary>True while building a point-to-point track (the touge): meshes don't close the loop.</summary>
        static bool openTrack;
        static int Segs(int n) => openTrack ? n - 1 : n;

        static Vector3 Dir(List<Vector3> line, int i)
        {
            int n = line.Count;
            Vector3 d = openTrack ? line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)]
                                  : line[(i + 1) % n] - line[(i - 1 + n) % n];
            d.y = 0f;
            return d.normalized;
        }

        static Vector3 Right(List<Vector3> line, int i) => Vector3.Cross(Vector3.up, Dir(line, i)).normalized;

        static Vector3 PointAt(List<Vector3> line, int i) => line[(i % line.Count + line.Count) % line.Count];

        /// <summary>Collects quads with a desired facing and builds a flat-shaded mesh asset.</summary>
        class MeshBuilder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 facing)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0f;
                if (!flip) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
                else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
            }

            public Mesh Save(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
                string p = $"{MatDir}/{name}.asset";
                AssetDatabase.DeleteAsset(p);
                AssetDatabase.CreateAsset(m, p);
                return m;
            }
        }

        static float[] Distances(List<Vector3> line)
        {
            int n = line.Count;
            var d = new float[n + 1];
            for (int i = 1; i <= n; i++) d[i] = d[i - 1] + Vector3.Distance(line[(i - 1) % n], line[i % n]);
            return d;
        }

        /// <summary>Asphalt ribbon. u is mapped so the texture's edge lines sit at the drivable edges.</summary>
        static Mesh RoadMesh(List<Vector3> line, float totalWidth, float drivableWidth, float y, string key)
        {
            int n = line.Count;
            var dist = Distances(line);
            var mb = new MeshBuilder();
            float half = totalWidth * 0.5f;
            float uL = 0.045f + 0.91f * ((-half + drivableWidth * 0.5f) / drivableWidth);
            float uR = 0.045f + 0.91f * ((half + drivableWidth * 0.5f) / drivableWidth);
            float vScale = 1f / (drivableWidth * 1.5f);
            for (int i = 0; i < Segs(n); i++)
            {
                int j = (i + 1) % n;
                Vector3 ri = Right(line, i) * half, rj = Right(line, j) * half;
                Vector3 up = Vector3.up * y;
                mb.Quad(line[i] - ri + up, line[i] + ri + up, line[j] + rj + up, line[j] - rj + up,
                    new Vector2(uL, dist[i] * vScale), new Vector2(uR, dist[i] * vScale),
                    new Vector2(uR, dist[i + 1] * vScale), new Vector2(uL, dist[i + 1] * vScale), Vector3.up);
            }
            return mb.Save("RoadMesh_" + key);
        }

        /// <summary>Red/white curbs on both edges of the drivable road.</summary>
        static Mesh CurbMesh(List<Vector3> line, float inner, float outer, float y, string key)
        {
            int n = line.Count;
            var dist = Distances(line);
            var mb = new MeshBuilder();
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < Segs(n); i++)
                {
                    int j = (i + 1) % n;
                    Vector3 ri = Right(line, i) * s, rj = Right(line, j) * s, up = Vector3.up * y;
                    float v0 = dist[i] / 4f, v1 = dist[i + 1] / 4f;
                    mb.Quad(line[i] + ri * inner + up, line[i] + ri * outer + up, line[j] + rj * outer + up, line[j] + rj * inner + up,
                        new Vector2(0, v0), new Vector2(1, v0), new Vector2(1, v1), new Vector2(0, v1), Vector3.up);
                }
            return mb.Save("CurbMesh_" + key);
        }

        /// <summary>A continuous wall (inner face, top, outer face) along one side of the track.</summary>
        static Mesh WallMesh(List<Vector3> line, int side, float inner, float thickness, float height, string key, bool[] gaps = null)
        {
            int n = line.Count;
            var dist = Distances(line);
            var mb = new MeshBuilder();
            float outer = inner + thickness;
            for (int i = 0; i < Segs(n); i++)
            {
                if (gaps != null && gaps[i]) continue;   // breakable boards go here instead
                int j = (i + 1) % n;
                Vector3 ri = Right(line, i) * side, rj = Right(line, j) * side;
                Vector3 h = Vector3.up * height;
                Vector3 ai = line[i] + ri * inner, aj = line[j] + rj * inner;   // inner bottom
                Vector3 bi = line[i] + ri * outer, bj = line[j] + rj * outer;   // outer bottom
                float u0 = dist[i] / 6f, u1 = dist[i + 1] / 6f;
                Vector3 towardTrack = -(ri + rj) * 0.5f;
                mb.Quad(ai, aj, aj + h, ai + h, new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, 1), new Vector2(u0, 1), towardTrack);
                mb.Quad(ai + h, aj + h, bj + h, bi + h, new Vector2(u0, 0.95f), new Vector2(u1, 0.95f), new Vector2(u1, 1), new Vector2(u0, 1), Vector3.up);
                mb.Quad(bi, bj, bj + h, bi + h, new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, 1), new Vector2(u0, 1), -towardTrack);
            }
            return mb.Save($"WallMesh_{key}_{(side < 0 ? "L" : "R")}");
        }

        /// <summary>Sloped rock skirt from the outer foot of a wall down to the ground (for raised road).</summary>
        static Mesh EmbankmentMesh(List<Vector3> line, int side, float from, string key)
        {
            int n = line.Count;
            var dist = Distances(line);
            var mb = new MeshBuilder();
            for (int i = 0; i < Segs(n); i++)
            {
                int j = (i + 1) % n;
                Vector3 ri = Right(line, i) * side, rj = Right(line, j) * side;
                Vector3 ti = line[i] + ri * from + Vector3.up * 0.05f, tj = line[j] + rj * from + Vector3.up * 0.05f;
                Vector3 gi = line[i] + ri * (from + Mathf.Max(0f, line[i].y) * 1.4f); gi.y = -0.3f;
                Vector3 gj = line[j] + rj * (from + Mathf.Max(0f, line[j].y) * 1.4f); gj.y = -0.3f;
                float u0 = dist[i] / 10f, u1 = dist[i + 1] / 10f;
                float vi = (line[i].y + 1f) / 8f, vj = (line[j].y + 1f) / 8f;
                mb.Quad(ti, tj, gj, gi, new Vector2(u0, vi), new Vector2(u1, vj), new Vector2(u1, 0), new Vector2(u0, 0), ri + Vector3.up);
            }
            return mb.Save($"Embankment_{key}_{(side < 0 ? "L" : "R")}");
        }

        static void Arch(Vector3 at, Vector3 dir, float width, Material m)
        {
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            var root = new GameObject("StartArch");
            for (int s = -1; s <= 1; s += 2)
            {
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.transform.SetParent(root.transform);
                pillar.transform.position = at + right * s * (width * 0.5f + 1.2f) + Vector3.up * 3f;
                pillar.transform.localScale = new Vector3(0.8f, 6f, 0.8f);
                pillar.GetComponent<Renderer>().sharedMaterial = m;
                pillar.GetComponent<Collider>().sharedMaterial = WallPhysics();
                pillar.AddComponent<TrackBarrier>();
            }
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(beam.GetComponent<Collider>());
            beam.transform.SetParent(root.transform);
            beam.transform.position = at + Vector3.up * 6.2f;
            beam.transform.rotation = Quaternion.LookRotation(dir);
            beam.transform.localScale = new Vector3(width + 3.2f, 1f, 0.8f);
            beam.GetComponent<Renderer>().sharedMaterial = m;
        }

        // ------------------------------------------------------------------ textures, sky, quality

        const string TexDir = Root + "/Textures";

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}.png");

        /// <summary>Import settings: repeat + anisotropic filtering so the road stays sharp at grazing angles.</summary>
        static void ConfigureTextures()
        {
            if (!AssetDatabase.IsValidFolder(TexDir)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                bool sky = p.Contains("NightSky");
                bool changed = false;
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; changed = true; }
                if (p.Contains("/PolyHaven/"))
                {
                    if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; changed = true; }
                    bool normal = p.Contains("_normal");
                    var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (ti.textureType != type) { ti.textureType = type; changed = true; }
                    bool srgb = !normal && !p.Contains("_metal_smooth");
                    if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; changed = true; }
                    if (p.Contains("_metal_smooth") && ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; changed = true; }
                }
                var wrap = sky ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                if (ti.wrapMode != wrap) { ti.wrapMode = wrap; changed = true; }
                if (sky && ti.mipmapEnabled) { ti.mipmapEnabled = false; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
        }

        /// <summary>OST import: Vorbis, compressed in memory (accurate seeking for the drop-on-GO sync).</summary>
        static void ConfigureMusic()
        {
            string dir = Root + "/Resources/Music";
            if (!AssetDatabase.IsValidFolder(dir)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(p) is AudioImporter ai)) continue;
                var s = ai.defaultSampleSettings;
                bool changed = s.loadType != AudioClipLoadType.CompressedInMemory || s.compressionFormat != AudioCompressionFormat.Vorbis
                               || Mathf.Abs(s.quality - 0.7f) > 0.01f || s.preloadAudioData || ai.loadInBackground;
                if (!changed) continue;
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.7f;
                s.preloadAudioData = false;
                ai.defaultSampleSettings = s;
                ai.loadInBackground = false;
                ai.SaveAndReimport();
            }
        }

        /// <summary>
        /// Small scenery (trees, rocks, props, window lights) stops drawing once it's under ~1.2% of the
        /// screen height: far-off clutter costs nothing. The road, walls and terrain are left alone.
        /// </summary>
        static void AddCullLods(string rootName)
        {
            var root = GameObject.Find(rootName);
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponentInParent<LODGroup>() != null) continue;
                if (r.bounds.size.magnitude > 30f) continue;   // big landmarks stay
                var lg = r.gameObject.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(0.012f, new Renderer[] { r }) });
                lg.RecalculateBounds();
            }
        }

        /// <summary>
        /// Three graphics presets that all ship on Windows and the web: Low (the template's Mobile
        /// URP asset, which the template excluded from Standalone builds), a new Medium (its own copy
        /// of the PC asset) and High (PC). Windows defaults to High, the browser build to Medium.
        /// ConfigureUrp then sets each asset's shadow distance / cascades by its place in the list.
        /// </summary>
        static void EnsureQualityLevels()
        {
            const string pcPath = "Assets/Settings/PC_RPAsset.asset", mobilePath = "Assets/Settings/Mobile_RPAsset.asset";
            const string medPath = "Assets/Settings/Medium_RPAsset.asset";
            var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pcPath);
            var low = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(mobilePath);
            if (pc == null || low == null) { Debug.LogWarning("[Builder] URP assets not found; quality presets left as they are"); return; }
            if (AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(medPath) == null) AssetDatabase.CopyAsset(pcPath, medPath);
            var med = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(medPath);

            var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (qs == null || qs.Length == 0) return;
            var so = new SerializedObject(qs[0]);
            var levels = so.FindProperty("m_QualitySettings");
            while (levels.arraySize < 3) levels.InsertArrayElementAtIndex(0);
            while (levels.arraySize > 3) levels.DeleteArrayElementAtIndex(levels.arraySize - 1);
            string[] names = { "Low", "Medium", "High" };
            UniversalRenderPipelineAsset[] rp = { low, med, pc };
            float[] lod = { 0.6f, 1f, 1.5f };
            for (int i = 0; i < 3; i++)
            {
                var e = levels.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = names[i];
                e.FindPropertyRelative("customRenderPipeline").objectReferenceValue = rp[i];
                e.FindPropertyRelative("lodBias").floatValue = lod[i];
                var ex = e.FindPropertyRelative("excludedTargetPlatforms");
                if (ex != null) ex.arraySize = 0;   // every preset ships on every platform
            }
            var defaults = so.FindProperty("m_PerPlatformDefaultQuality");
            if (defaults != null)
                for (int i = 0; i < defaults.arraySize; i++)
                {
                    var kv = defaults.GetArrayElementAtIndex(i);
                    var key = kv.FindPropertyRelative("first"); var val = kv.FindPropertyRelative("second");
                    if (key == null || val == null) continue;
                    val.intValue = key.stringValue == "Standalone" ? 2 : key.stringValue == "WebGL" ? 1 : val.intValue >= 1 ? 1 : 0;
                }
            var cur = so.FindProperty("m_CurrentQuality");
            if (cur != null) cur.intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            // shadows per preset, set directly (the editor's QualitySettings list may not have refreshed yet)
            low.shadowDistance = 90f; low.shadowCascadeCount = 2;
            med.shadowDistance = 150f; med.shadowCascadeCount = 3;
            pc.shadowDistance = 220f; pc.shadowCascadeCount = 4;
            EditorUtility.SetDirty(low); EditorUtility.SetDirty(med); EditorUtility.SetDirty(pc);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Shadows per graphics preset: the lowest preset gets short, 2-cascade shadows, the middle one
        /// medium, the top one the full 220 m / 4 cascades.
        /// </summary>
        static void ConfigureUrp()
        {
            var tier = new Dictionary<UniversalRenderPipelineAsset, float>();
            int count = Mathf.Max(1, QualitySettings.count);
            for (int q = 0; q < count; q++)
                if (QualitySettings.GetRenderPipelineAssetAt(q) is UniversalRenderPipelineAsset a)
                {
                    float t = count > 1 ? q / (float)(count - 1) : 1f;
                    tier[a] = tier.TryGetValue(a, out float old) ? Mathf.Max(old, t) : t;
                }
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset d && !tier.ContainsKey(d)) tier[d] = 1f;
            foreach (var kv in tier)
            {
                var a = kv.Key; float t = kv.Value;
                if (t < 0.34f) { a.shadowDistance = 90f; a.shadowCascadeCount = 2; }
                else if (t < 0.67f) { a.shadowDistance = 150f; a.shadowCascadeCount = 3; }
                else { a.shadowDistance = 220f; a.shadowCascadeCount = 4; }
                EditorUtility.SetDirty(a);
            }
        }

        static void SetupCameraQuality(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
        }

        const string HdrSkyDir = "Assets/Free HDR Skyboxes Pack/Material";

        static Material SkyboxFor(TrackStyle style)
        {
            // Prefer the imported Free HDR Skyboxes Pack: sky-2 = clear blue day, sky-4 = red desert sunset
            if (style != TrackStyle.Night)
            {
                var hdr = AssetDatabase.LoadAssetAtPath<Material>($"{HdrSkyDir}/{(style == TrackStyle.Day ? "sky-5" : style == TrackStyle.Touge ? "sky-1" : "sky-4")}.mat");
                if (hdr != null)
                {
                    hdr.SetFloat("_Exposure", style == TrackStyle.Day ? 1.15f : style == TrackStyle.Touge ? 1.25f : 0.9f);
                    EditorUtility.SetDirty(hdr);
                    return hdr;
                }
            }
            string p = $"{MatDir}/Sky_{style}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            Shader shader = style == TrackStyle.Night ? Shader.Find("Skybox/Panoramic") : Shader.Find("Skybox/Procedural");
            if (shader == null) return null;
            if (mat == null || mat.shader != shader)
            {
                AssetDatabase.DeleteAsset(p);
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, p);
            }
            if (style == TrackStyle.Night)
            {
                mat.SetTexture("_MainTex", Tex("NightSky"));
                mat.SetFloat("_Mapping", 1f);      // latitude-longitude
                mat.SetFloat("_ImageType", 0f);    // 360
                mat.SetFloat("_Exposure", 1.1f);
            }
            else
            {
                bool sunset = style == TrackStyle.Sunset;
                mat.SetFloat("_SunSize", sunset ? 0.06f : 0.035f);
                mat.SetFloat("_SunSizeConvergence", 5f);
                mat.SetFloat("_AtmosphereThickness", sunset ? 1.7f : 0.9f);
                mat.SetColor("_SkyTint", sunset ? new Color(0.8f, 0.45f, 0.35f) : new Color(0.45f, 0.55f, 0.75f));
                mat.SetColor("_GroundColor", sunset ? new Color(0.45f, 0.3f, 0.25f) : new Color(0.38f, 0.42f, 0.36f));
                mat.SetFloat("_Exposure", sunset ? 1.15f : 1.3f);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Global post-processing: ACES tonemapping, bloom, grading and vignette.</summary>
        static void AddVolume(string key, float bloom, float exposure, float contrast, float saturation, float vignette, float temperature)
        {
            string p = $"{MatDir}/PP_{key}.asset";
            AssetDatabase.DeleteAsset(p);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, p);

            var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var b = profile.Add<Bloom>(true); b.intensity.Override(bloom); b.threshold.Override(0.9f); b.scatter.Override(0.65f);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(exposure); ca.contrast.Override(contrast); ca.saturation.Override(saturation);
            var vg = profile.Add<Vignette>(true); vg.intensity.Override(vignette); vg.smoothness.Override(0.45f);
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(temperature);
            if (key == "Menu")
            {
                var fg = profile.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Medium1); fg.intensity.Override(0.3f);
                var cab = profile.Add<ChromaticAberration>(true); cab.intensity.Override(0.18f);
            }
            if (key != "Menu")
            {
                var mb = profile.Add<MotionBlur>(true);
                mb.mode.Override(MotionBlurMode.CameraOnly);
                mb.quality.Override(MotionBlurQuality.High);
                mb.intensity.Override(0.35f);
                mb.clamp.Override(0.06f);
            }
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PostProcessVolume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        static Material TexMat(string name, string tex, Vector2 tiling, Color tint, float smoothness)
        {
            var mat = Mat(name, tint, smoothness);
            var t = Tex(tex);
            if (t != null)
            {
                mat.SetTexture("_BaseMap", t);
                mat.mainTexture = t;
                mat.SetTextureScale("_BaseMap", tiling);
                mat.mainTextureScale = tiling;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------- Poly Haven (CC0) photo-scanned surfaces ----------------
        const string PhDir = TexDir + "/PolyHaven";
        static Texture2D PhTex(string set, string map) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{PhDir}/{set}_{map}.jpg") ?? AssetDatabase.LoadAssetAtPath<Texture2D>($"{PhDir}/{set}_{map}.png");
        static bool HasPh(string set) => PhTex(set, "albedo") != null;

        /// <summary>
        /// Full PBR material from a Poly Haven set: albedo, normal and metallic/smoothness maps.
        /// Falls back to the procedural texture when the set isn't in the project.
        /// </summary>
        static Material PhMat(string name, string set, Vector2 tiling, Color tint, float smoothness, float bump, string fallbackTex)
        {
            if (!HasPh(set)) return TexMat(name, fallbackTex, tiling, tint, smoothness);
            var mat = Mat(name, tint, smoothness);
            var alb = PhTex(set, "albedo");
            mat.SetTexture("_BaseMap", alb); mat.mainTexture = alb;
            mat.SetTextureScale("_BaseMap", tiling); mat.mainTextureScale = tiling;
            var nrm = PhTex(set, "normal");
            if (nrm != null)
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.SetFloat("_BumpScale", bump);
                mat.EnableKeyword("_NORMALMAP");
            }
            var ms = PhTex(set, "metal_smooth");
            if (ms != null)
            {
                mat.SetTexture("_MetallicGlossMap", ms);
                mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothness * 4f));   // multiplies the map's alpha
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Keeps the road's own texture (lane markings, edge lines) and layers the scanned asphalt on
        /// top as a URP detail map: real aggregate grain in colour and normal, ~2 m per repeat.
        /// </summary>
        static void AddAsphaltDetail(Material road, Vector2 tiling)
        {
            if (!HasPh("asphalt_track")) return;
            road.SetTexture("_DetailAlbedoMap", PhTex("asphalt_track", "detail"));
            road.SetFloat("_DetailAlbedoMapScale", 1f);
            road.SetTexture("_DetailNormalMap", PhTex("asphalt_track", "normal"));
            road.SetFloat("_DetailNormalMapScale", 1.2f);
            road.SetTextureScale("_DetailAlbedoMap", tiling);
            road.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(road);
        }

        /// <summary>A circular UI image (for the tachometer).</summary>
        static Image Disc(Transform parent, string name, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // ------------------------------------------------------------------ garage

        /// <summary>PERFORMANCE | PAINT tab buttons at the top of both garage pages.</summary>
        static void GarageTabs(Transform panel, Color accent, UnityAction perf, UnityAction paint, bool paintActive, float y, float width)
        {
            var a = MakeButton(panel, "Performance", new Vector2(-width * 0.26f, y), perf, accent);
            var b = MakeButton(panel, "Paint", new Vector2(width * 0.26f, y), paint, accent);
            foreach (var (btn, active) in new[] { (a, !paintActive), (b, paintActive) })
            {
                ((RectTransform)btn.transform).sizeDelta = new Vector2(width * 0.46f, 58);
                ((RectTransform)btn.transform.Find("Label")).sizeDelta = new Vector2(width * 0.46f, 58);
                btn.GetComponent<Image>().color = active ? new Color(accent.r * 0.55f, accent.g * 0.45f, 0.1f, 1f) : new Color(0.1f, 0.1f, 0.18f, 0.95f);
            }
        }

        static GameObject GaragePanel(Transform parent, Color accent, UnityAction onBack, UnityAction perfTab, UnityAction paintTab)
        {
            var panel = MakePanel(parent, "GaragePanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(120, 0), new Vector2(1080, 1060), new Color(0.03f, 0.03f, 0.08f, 0.94f));
            // compact, on the left: the car card sits at its left edge and the car stays visible on the right
            const float garageScale = 0.78f;
            panel.anchorMin = panel.anchorMax = new Vector2(0f, 0.5f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.anchoredPosition = new Vector2(30f + 480f * garageScale, 0f);
            panel.localScale = Vector3.one * garageScale;
            var g = panel.gameObject.AddComponent<GarageMenu>();
            T(panel, "Title", "GARAGE", 52, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(30, -16), new Vector2(400, 64), accent, true);
            var credits = T(panel, "Credits", "CREDITS 0", 30, TextAlignmentOptions.Right, new Vector2(1, 1), new Vector2(-30, -24), new Vector2(500, 44), Color.white, true);
            GarageTabs(panel, accent, perfTab, paintTab, false, -88, 1000);
            T(panel, "Info", "1 credit per 10 race points. BUY the next stage, use the arrows to swap between stages you own. Stage 4 needs an achievement.", 17, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -152), new Vector2(1000, 26), new Color(0.7f, 0.7f, 0.78f), false);

            int n = Upgrades.Count;
            var levels = new Object[n]; var costs = new Object[n]; var descs = new Object[n];
            var buys = new Object[n]; var downs = new Object[n]; var ups = new Object[n];
            for (int i = 0; i < n; i++)
            {
                float y = -186 - i * 97;
                var row = Card(panel, $"Row{i}", new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(1020, 90), accent);
                ((RectTransform)row).pivot = new Vector2(0.5f, 1);
                T(row, "Name", Upgrades.Names[i], 28, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -10), new Vector2(420, 38), Color.white, true);
                var d = T(row, "Desc", Upgrades.Descriptions[i], 17, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -54), new Vector2(470, 30), new Color(0.72f, 0.72f, 0.8f), false);
                d.enableAutoSizing = true; d.fontSizeMin = 11f; d.fontSizeMax = 17f;
                descs[i] = d;
                downs[i] = SmallButton(row, "<", new Vector2(520, 0), 56, accent, g.Downgrade, i);
                levels[i] = T(row, "Level", "LV 0", 24, TextAlignmentOptions.Center, new Vector2(0, 0.5f), new Vector2(582, 0), new Vector2(160, 40), accent, true);
                ups[i] = SmallButton(row, ">", new Vector2(748, 0), 56, accent, g.Upgrade, i);
                costs[i] = T(row, "Cost", "250", 24, TextAlignmentOptions.Right, new Vector2(0, 0.5f), new Vector2(812, 0), new Vector2(84, 40), Color.white, true);
                buys[i] = SmallButton(row, "BUY", new Vector2(906, 0), 100, accent, g.BuyPart, i);
            }
            var back = MakeButton(panel, "Back", new Vector2(0, -980), onBack, accent);
            ((RectTransform)back.transform).sizeDelta = new Vector2(300, 60);
            ((RectTransform)back.transform).sizeDelta = new Vector2(300, 64);

            // car card, to the left of the parts list: pick the car you drive (and upgrade)
            var card = Card(panel, "CarCard", new Vector2(0.5f, 0.5f), new Vector2(-790f, 120f), new Vector2(460, 560), accent);
            card.pivot = new Vector2(0.5f, 0.5f);
            var cardBg = card.GetComponent<Image>(); if (cardBg != null) cardBg.color = new Color(0.03f, 0.03f, 0.08f, 0.94f);
            T(card, "Title", "YOUR CAR", 30, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -22), new Vector2(420, 40), accent, true);
            var pick = new GameObject("Picker", typeof(RectTransform));
            pick.transform.SetParent(card, false);
            var prt = (RectTransform)pick.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1); prt.pivot = new Vector2(0.5f, 1);
            prt.anchoredPosition = new Vector2(0, -74); prt.sizeDelta = new Vector2(430, 64);
            SmallButton(prt, "<", new Vector2(0, 0), 56, accent, g.ChangeCar, -1);
            var cname = T(prt, "Name", "SAMURAI", 28, TextAlignmentOptions.Center, new Vector2(0f, 0.5f), new Vector2(62, 0), new Vector2(306, 44), Color.white, true);
            cname.enableAutoSizing = true; cname.fontSizeMin = 16f; cname.fontSizeMax = 28f;
            SmallButton(prt, ">", new Vector2(374, 0), 56, accent, g.ChangeCar, 1);
            var cblurb = T(card, "Blurb", "", 19, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(430, 26), new Color(0.72f, 0.72f, 0.8f), false);
            cblurb.enableAutoSizing = true; cblurb.fontSizeMin = 12f; cblurb.fontSizeMax = 19f;
            var cstats = T(card, "Stats", "", 31, TextAlignmentOptions.TopLeft, new Vector2(0.5f, 1), new Vector2(10, -192), new Vector2(410, 320), Color.white, false);
            cstats.lineSpacing = 22f;
            T(card, "Note", "Parts are bought for each car. Stage-4 unlocks count for every car.", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(430, 24), new Color(0.6f, 0.6f, 0.7f), false).enableAutoSizing = true;
            Set(g, "carName", cname);
            Set(g, "carStats", cstats);
            Set(g, "carBlurb", cblurb);

            Set(g, "creditsText", credits);
            SetArray(g, "levelTexts", levels);
            SetArray(g, "costTexts", costs);
            SetArray(g, "descTexts", descs);
            SetArray(g, "buyButtons", buys);
            SetArray(g, "downButtons", downs);
            SetArray(g, "upButtons", ups);
            return panel.gameObject;
        }

        /// <summary>Compact button, left-anchored at x within its row, calling action(arg).</summary>
        static UnityEngine.UI.Button SmallButton(Transform row, string label, Vector2 pos, float width, Color accent, UnityAction<int> action, int arg)
        {
            var go = new GameObject(label + "Btn", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(row, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f); rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(width, 56);
            var img = go.GetComponent<Image>();
            img.sprite = UiSprite(); img.type = Image.Type.Sliced; img.color = new Color(0.14f, 0.14f, 0.24f, 0.95f);
            var b = go.GetComponent<UnityEngine.UI.Button>();
            var colors = b.colors;
            colors.highlightedColor = accent; colors.pressedColor = accent * 0.7f; colors.selectedColor = accent * 0.85f;
            colors.disabledColor = new Color(0.4f, 0.4f, 0.45f, 0.35f);
            b.colors = colors;
            UnityEventTools.AddIntPersistentListener(b.onClick, action, arg);
            go.AddComponent<UISound>();
            var t = T(go.transform, "Label", label, 24, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 56), Color.white, true);
            return b;
        }

        static GameObject ProfilePanel(Transform parent, Color accent, UnityAction onBack)
        {
            var panel = MakePanel(parent, "ProfilePanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(120, 0), new Vector2(1000, 860), new Color(0.03f, 0.03f, 0.08f, 0.94f));
            var pm = panel.gameObject.AddComponent<ProfileMenu>();
            MakeText(panel, "Title", "PROFILES", 52, TextAlignmentOptions.Center, new Vector2(0, -18), new Vector2(960, 70), accent, anchor: new Vector2(0.5f, 1));
            T(panel, "Info", "Each driver keeps their own garage, paint, credits, records and ghosts. Settings are shared.", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -92), new Vector2(940, 26), new Color(0.7f, 0.7f, 0.78f), false);
            int n = SaveSystem.MaxProfiles;
            var names = new Object[n]; var infos = new Object[n]; var rows = new Object[n]; var backs = new Object[n];
            for (int i = 0; i < n; i++)
            {
                var row = Card(panel, $"Profile{i}", new Vector2(0.5f, 1), new Vector2(0, -132 - i * 100), new Vector2(940, 88), accent);
                ((RectTransform)row).pivot = new Vector2(0.5f, 1);
                names[i] = T(row, "Name", "Driver", 28, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -10), new Vector2(460, 38), Color.white, true);
                infos[i] = T(row, "Stats", "", 17, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(22, -52), new Vector2(480, 26), new Color(0.72f, 0.72f, 0.8f), false);
                SmallButton(row, "LOAD", new Vector2(540, 0), 120, accent, pm.Select, i);
                SmallButton(row, "RESET", new Vector2(670, 0), 120, new Color(1f, 0.6f, 0.2f), pm.ResetRow, i);
                SmallButton(row, "DELETE", new Vector2(800, 0), 124, new Color(1f, 0.3f, 0.3f), pm.DeleteRow, i);
                rows[i] = row.gameObject;
                backs[i] = row.GetComponent<Image>();
            }
            T(panel, "NewLabel", "NEW DRIVER", 24, TextAlignmentOptions.Left, new Vector2(0.5f, 1), new Vector2(-240, -640), new Vector2(500, 34), accent, true);
            var input = TMP_DefaultControls.CreateInputField(TmpResources());
            input.name = "AliasInput";
            input.transform.SetParent(panel, false);
            Place(input.GetComponent<RectTransform>(), new Vector2(0.5f, 1), new Vector2(-90, -690), new Vector2(600, 56));
            var field = input.GetComponent<TMP_InputField>();
            field.characterLimit = 16;
            if (field.placeholder is TMP_Text ph) ph.text = "Type an alias...";
            if (field.textComponent != null) field.textComponent.fontSize = 26;
            var create = MakeButton(panel, "Create", new Vector2(320, -690), pm.Create, accent);
            ((RectTransform)create.transform).sizeDelta = new Vector2(220, 56);
            ((RectTransform)create.transform.Find("Label")).sizeDelta = new Vector2(220, 56);
            var status = T(panel, "Status", "", 20, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -760), new Vector2(940, 30), Color.white, false);
            var back = MakeButton(panel, "Back", new Vector2(0, -790), onBack, accent);
            ((RectTransform)back.transform).sizeDelta = new Vector2(300, 56);

            SetArray(pm, "nameTexts", names);
            SetArray(pm, "infoTexts", infos);
            SetArray(pm, "rows", rows);
            SetArray(pm, "rowBacks", backs);
            Set(pm, "nameInput", field);
            Set(pm, "statusText", status);
            return panel.gameObject;
        }

        static GameObject PracticePanel(Transform parent, Color accent, UnityAction onBack)
        {
            var panel = MakePanel(parent, "PracticePanel", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 0), new Vector2(560, 1000), new Color(0, 0, 0, 0.7f));
            var pm = panel.gameObject.AddComponent<PracticeMenu>();
            MakeText(panel, "Title", "PRACTICE", 52, TextAlignmentOptions.Center, new Vector2(0, -30), new Vector2(540, 80), accent, anchor: new Vector2(0.5f, 1));
            T(panel, "Info", "Any track, your rules. Half credits, no championship score.", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -115), new Vector2(520, 28), new Color(0.75f, 0.75f, 0.8f), false);
            string[] labels = { "TRACK", "LAPS", "OPPONENTS", "RIVAL SKILL", "CATCH-UP" };
            UnityAction<int>[] acts = { pm.ChangeTrack, pm.ChangeLaps, pm.ChangeRivals, pm.ChangeDifficulty, pm.ChangeCatchUp };
            var values = new TextMeshProUGUI[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var row = Card(panel, $"Option{i}", new Vector2(0.5f, 1), new Vector2(0, -160 - i * 118), new Vector2(500, 104), accent);
                ((RectTransform)row).pivot = new Vector2(0.5f, 1);
                T(row, "Label", labels[i], 20, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(480, 28), new Color(0.75f, 0.75f, 0.8f), true);
                SmallButton(row, "<", new Vector2(16, -14), 60, accent, acts[i], -1);
                values[i] = T(row, "Value", "-", 30, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(330, 44), Color.white, true);
                values[i].richText = true;
                SmallButton(row, ">", new Vector2(424, -14), 60, accent, acts[i], 1);
            }
            var go = MakeButton(panel, "Start Practice", new Vector2(0, -770), pm.StartPractice, accent);
            go.GetComponent<Image>().color = new Color(0.78f, 0.1f, 0.16f, 1f);
            MakeButton(panel, "Back", new Vector2(0, -860), onBack, accent);
            Set(pm, "trackText", values[0]);
            Set(pm, "lapsText", values[1]);
            Set(pm, "rivalsText", values[2]);
            Set(pm, "difficultyText", values[3]);
            Set(pm, "catchUpText", values[4]);
            return panel.gameObject;
        }

        static GameObject PaintPanel(Transform parent, Color accent, UnityAction onBack, UnityAction perfTab, UnityAction paintTab)
        {
            var panel = MakePanel(parent, "PaintPanel", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 0), new Vector2(560, 1010), new Color(0.03f, 0.03f, 0.08f, 0.85f));
            var pm = panel.gameObject.AddComponent<PaintMenu>();
            MakeText(panel, "Title", "GARAGE", 52, TextAlignmentOptions.Center, new Vector2(0, -16), new Vector2(540, 70), accent, anchor: new Vector2(0.5f, 1));
            GarageTabs(panel, accent, perfTab, paintTab, true, -92, 520);

            // car picker
            var carRow = Card(panel, "CarRow", new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(520, 70), accent);
            ((RectTransform)carRow).pivot = new Vector2(0.5f, 1);
            SmallButton(carRow, "<", new Vector2(14, 0), 56, accent, pm.ChangeCar, -1);
            var carName = T(carRow, "CarName", "SAMURAI", 30, TextAlignmentOptions.Center, new Vector2(0f, 0.5f), new Vector2(80, 0), new Vector2(360, 44), Color.white, true);
            carName.enableAutoSizing = true; carName.fontSizeMin = 18f; carName.fontSizeMax = 30f;
            SmallButton(carRow, ">", new Vector2(450, 0), 56, accent, pm.ChangeCar, 1);
            var carBlurb = T(panel, "CarBlurb", "", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -228), new Vector2(520, 28), new Color(0.75f, 0.75f, 0.8f), false);

            // everything below is the paint shop (Samurai only)
            var optsGo = new GameObject("PaintOptions", typeof(RectTransform), typeof(CanvasGroup));
            optsGo.transform.SetParent(panel, false);
            var opts = (RectTransform)optsGo.transform;
            opts.anchorMin = Vector2.zero; opts.anchorMax = Vector2.one; opts.offsetMin = Vector2.zero; opts.offsetMax = Vector2.zero;
            var sel = T(panel, "Selection", "", 24, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -275), new Vector2(520, 40), Color.white, true);
            var frames = new Object[CarPaint.Swatches.Length];
            for (int i = 0; i < CarPaint.Swatches.Length; i++)
            {
                int col = i % 5, rowN = i / 5;
                var go = new GameObject($"Swatch{i}", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
                go.transform.SetParent(opts, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-200 + col * 100, -360 - rowN * 96); rt.sizeDelta = new Vector2(78, 78);
                var img = go.GetComponent<Image>(); img.sprite = UiSprite(); img.type = Image.Type.Sliced; img.color = CarPaint.Swatches[i];
                var b = go.GetComponent<UnityEngine.UI.Button>();
                var cb = b.colors; cb.highlightedColor = new Color(1.2f, 1.2f, 1.2f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); b.colors = cb;
                UnityEventTools.AddIntPersistentListener(b.onClick, pm.SelectColor, i);
                go.AddComponent<UISound>();
                frames[i] = rt;
            }
            var solid = MakeButton(opts, "Solid", new Vector2(-120, -525), null, accent);
            var livery = MakeButton(opts, "Livery", new Vector2(120, -525), null, accent);
            foreach (var (btn, style) in new[] { (solid, 0), (livery, 1) })
            {
                ((RectTransform)btn.transform).sizeDelta = new Vector2(220, 64);
                var ub = btn.GetComponent<UnityEngine.UI.Button>();
                ub.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                UnityEventTools.AddIntPersistentListener(ub.onClick, pm.SelectStyle, style);
            }
            T(opts, "RimsLabel", "RIMS", 26, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -615), new Vector2(520, 34), Color.white, true);
            var rims = new Object[CarPaint.RimColors.Length];
            for (int i = 0; i < CarPaint.RimColors.Length; i++)
            {
                var go = new GameObject($"Rim{i}", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
                go.transform.SetParent(opts, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-210 + i * 60, -680); rt.sizeDelta = new Vector2(48, 48);
                var img = go.GetComponent<Image>();
                img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
                img.color = i == 0 ? new Color(0.85f, 0.86f, 0.9f) : CarPaint.RimColors[i];
                UnityEventTools.AddIntPersistentListener(go.GetComponent<UnityEngine.UI.Button>().onClick, pm.SelectRim, i);
                go.AddComponent<UISound>();
                rims[i] = rt;
            }
            SetArray(pm, "rimFrames", rims);
            T(opts, "Hint", "Used in every race. First rim swatch = stock finish.", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -730), new Vector2(520, 28), new Color(0.75f, 0.75f, 0.8f), false);
            // aftermarket wheels: every car
            var wheelRow = Card(panel, "WheelRow", new Vector2(0.5f, 1), new Vector2(0, -775), new Vector2(520, 96), accent);
            ((RectTransform)wheelRow).pivot = new Vector2(0.5f, 1);
            T(wheelRow, "Label", "WHEELS (ANY CAR)", 18, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(500, 26), new Color(0.75f, 0.75f, 0.8f), true);
            SmallButton(wheelRow, "<", new Vector2(14, -12), 56, accent, pm.ChangeWheels, -1);
            var wheelText = T(wheelRow, "Value", "STOCK", 26, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -12), new Vector2(360, 40), Color.white, true);
            SmallButton(wheelRow, ">", new Vector2(450, -12), 56, accent, pm.ChangeWheels, 1);
            Set(pm, "wheelText", wheelText);
            MakeButton(panel, "Back", new Vector2(0, -915), onBack, accent);
            Set(pm, "selectionText", sel);
            Set(pm, "carText", carName);
            Set(pm, "carBlurb", carBlurb);
            Set(pm, "paintGroup", optsGo.GetComponent<CanvasGroup>());
            SetArray(pm, "swatchFrames", frames);
            return panel.gameObject;
        }

        /// <summary>Fills a CarPaint component with the Samurai pack's 10 colours × 2 styles.</summary>
        static void AddPaint(GameObject car)
        {
            string[] names = { "Black", "BlueDark", "Blue", "GreenDark", "Green", "Grey", "RedDark", "Red", "White", "Yellow" };
            var solid = new Object[names.Length];
            var livery = new Object[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                solid[i] = PaintMaterial($"{SamuraiDir}Samurai_{names[i]}_A.prefab");
                livery[i] = PaintMaterial($"{SamuraiDir}Samurai_{names[i]}_B.prefab");
            }
            var paint = car.AddComponent<CarPaint>();
            SetArray(paint, "solid", solid);
            SetArray(paint, "livery", livery);
        }

        /// <summary>
        /// The Samurai pack is flat-shaded and matte (smoothness 0.3, no metal), so it looked dull and
        /// blocky next to the MVC cars. Smooth its normals (keeping hard creases) and give its paint a
        /// glossy metallic finish through a mask that follows the pack's colour atlas: body paint is
        /// shiny metallic, windows are glass-smooth, tyres and plastics stay matte.
        /// </summary>
        static void PolishSamurai()
        {
            const string fbx = "Assets/ICONIC - Sports Car FREE Vol.02/Meshes/Samurai.fbx";
            if (AssetImporter.GetAtPath(fbx) is ModelImporter mi &&
                (mi.importNormals != ModelImporterNormals.Calculate || mi.normalSmoothingSource != ModelImporterNormalSmoothingSource.FromAngle))
            {
                mi.importNormals = ModelImporterNormals.Calculate;
                mi.normalSmoothingSource = ModelImporterNormalSmoothingSource.FromAngle;
                mi.normalSmoothingAngle = 50f;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.SaveAndReimport();
            }

            // metallic (R) + smoothness (A) mask in the atlas layout (512², top-down rows as in the image)
            string maskPath = MatDir + "/SamuraiPaintMask.png";
            const int N = 512;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
            for (int y = 0; y < N; y++)
            {
                int row = N - 1 - y;   // image row from the top
                for (int x = 0; x < N; x++)
                {
                    float metal, smooth;
                    if (row >= 128 && (row >= 256 || x < 256)) { metal = 0.35f; smooth = 0.86f; }   // body paint (+ livery stripes)
                    else if (x >= 256 && row < 128) { metal = 0f; smooth = 0.95f; }                 // glass
                    else if (x >= 256) { metal = 0f; smooth = 0.25f; }                              // tyres / underbody / grille
                    else if (row >= 64) { metal = x < 64 ? 0.9f : 0.2f; smooth = x < 64 ? 0.8f : 0.45f; }   // chrome / trim
                    else { metal = 0f; smooth = 0.7f; }                                             // lenses / accents
                    tex.SetPixel(x, y, new Color(metal, 0f, 0f, smooth));
                }
            }
            File.WriteAllBytes(maskPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(maskPath) is TextureImporter ti)
            {
                ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);

            foreach (string guid in AssetDatabase.FindAssets("t:Material Classic_Mat", new[] { "Assets/ICONIC - Sports Car FREE Vol.02/Materials" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || !m.HasProperty("_MetallicGlossMap")) continue;
                m.SetTexture("_MetallicGlossMap", mask);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_Metallic", 1f);
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                m.SetFloat("_EnvironmentReflections", 1f);
                m.SetFloat("_SpecularHighlights", 1f);
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
        }

        static Material PaintMaterial(string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith("Classic_Mat")) return m;
            return null;
        }

        // ------------------------------------------------------------------ font

        const string FontTtf = Root + "/Fonts/KenseiSprint.ttf";
        const string FontAssetPath = Root + "/Fonts/KenseiSprint SDF.asset";
        static TMP_FontAsset fontAsset;

        /// <summary>Our own display font (Kensei Sprint), made into a TMP SDF font asset once.</summary>
        static TMP_FontAsset GameFont()
        {
            if (fontAsset != null) return fontAsset;
            fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (fontAsset != null) return fontAsset;
            var ttf = AssetDatabase.LoadAssetAtPath<Font>(FontTtf);
            if (ttf == null) { Debug.LogWarning("[Builder] Font missing: " + FontTtf); return null; }
            fontAsset = TMP_FontAsset.CreateFontAsset(ttf, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024,
                AtlasPopulationMode.Dynamic, true);
            fontAsset.name = "KenseiSprint SDF";
            fontAsset.TryAddCharacters(" !\"#%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]_abcdefghijklmnopqrstuvwxyz|");
            AssetDatabase.CreateAsset(fontAsset, FontAssetPath);
            foreach (var tex in fontAsset.atlasTextures) if (tex != null) { tex.name = "KenseiSprint Atlas"; AssetDatabase.AddObjectToAsset(tex, fontAsset); }
            fontAsset.material.name = "KenseiSprint Material";
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            if (TMP_Settings.defaultFontAsset != null)
                fontAsset.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return fontAsset;
        }

        /// <summary>Puts every text in the open scene on the game font (the font is already italic).</summary>
        static void ApplyFont()
        {
            var f = GameFont();
            if (f == null) return;
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                t.font = f;
                t.fontSharedMaterial = f.material;
                t.fontStyle &= ~(FontStyles.Italic | FontStyles.Bold);
                t.characterSpacing = 2f;
                // the face is wide: shrink a little, and let long strings shrink further to fit their box
                float size = t.fontSize * 0.86f;
                t.enableAutoSizing = true;
                t.fontSizeMax = size;
                t.fontSizeMin = Mathf.Max(8f, size * 0.45f);
                t.fontSize = size;
                var rt = t.rectTransform;
                if (!t.text.Contains("\n") && rt.rect.height < size * 2.2f)
                    t.textWrappingMode = TextWrappingModes.NoWrap;   // one-liners shrink instead of wrapping
                EditorUtility.SetDirty(t);
            }
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) { Debug.LogWarning($"[Builder] {field} array not found"); return; }
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ scenery

        static bool FarFromTrack(List<Vector3> line, Vector3 p, float minDist)
        {
            float sq = minDist * minDist;
            foreach (var v in line)
            {
                float dx = v.x - p.x, dz = v.z - p.z;
                if (dx * dx + dz * dz < sq) return false;
            }
            return true;
        }

        static Vector3 Centroid(List<Vector3> line)
        {
            Vector3 c = Vector3.zero;
            foreach (var v in line) c += v;
            return c / line.Count;
        }

        static GameObject Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m, bool collider = false, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (rot.HasValue) go.transform.rotation = rot.Value;
            go.GetComponent<Renderer>().sharedMaterial = m;
            go.isStatic = true;
            return go;
        }

        static Vector3 RandomAround(Vector3 c, float minR, float maxR)
        {
            float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Sqrt(UnityEngine.Random.Range(minR * minR, maxR * maxR));
            return c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

        static void BuildScenery(TrackStyle style, List<Vector3> line, float dw, float wallInner)
        {
            var root = new GameObject("Scenery").transform;
            UnityEngine.Random.InitState(1234 + (int)style * 97);
            Vector3 c = Centroid(line);
            float clear = wallInner + 9f;

            if (style == TrackStyle.Touge) { TougeScenery(root, line, wallInner); return; }
            Grandstand(root, line, wallInner, style);
            Billboards(root, line, wallInner, style);

            if (style == TrackStyle.Day)
            {
                var trunk = Mat("TreeTrunk", new Color(0.35f, 0.24f, 0.15f), 0.1f);
                var leaves = TexMat("TreeLeaves", "Foliage", new Vector2(2, 2), Color.white, 0.05f);
                var leaves2 = TexMat("TreeLeaves2", "Foliage", new Vector2(2, 2), new Color(0.8f, 0.95f, 0.7f), 0.05f);
                for (int i = 0, placed = 0; i < 900 && placed < 260; i++)
                {
                    Vector3 p = RandomAround(c, 20f, 420f);
                    if (!FarFromTrack(line, p, clear)) continue;
                    float h = UnityEngine.Random.Range(4f, 7f);
                    Prim(PrimitiveType.Cylinder, root, p + Vector3.up * h * 0.5f, new Vector3(0.6f, h * 0.5f, 0.6f), trunk, collider: true);
                    float s = UnityEngine.Random.Range(4.5f, 7.5f);
                    var lm = UnityEngine.Random.value < 0.5f ? leaves : leaves2;
                    Prim(PrimitiveType.Sphere, root, p + Vector3.up * (h + s * 0.25f), new Vector3(s, s * 1.15f, s), lm);
                    if (UnityEngine.Random.value < 0.6f)
                        Prim(PrimitiveType.Sphere, root, p + new Vector3(s * 0.35f, h + s * 0.05f, s * 0.2f), Vector3.one * s * 0.75f, lm);
                    placed++;
                }
                var hill = TexMat("Hill", "Grass", new Vector2(10, 4), new Color(0.75f, 0.85f, 0.75f), 0.05f);
                for (int i = 0; i < 16; i++)
                {
                    float a = i / 16f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.15f, 0.15f);
                    float r = UnityEngine.Random.Range(520f, 640f);
                    Vector3 p = c + new Vector3(Mathf.Cos(a) * r, -25f, Mathf.Sin(a) * r);
                    Prim(PrimitiveType.Sphere, root, p, new Vector3(UnityEngine.Random.Range(220f, 320f), UnityEngine.Random.Range(90f, 170f), UnityEngine.Random.Range(220f, 320f)), hill);
                }
                TireStacks(root, line, wallInner);
            }
            else if (style == TrackStyle.Sunset)
            {
                var rock = TexMat("Rock", "Rock", new Vector2(3, 2), Color.white, 0.1f);
                var rockSmall = TexMat("RockSmall", "Rock", Vector2.one, new Color(0.9f, 0.85f, 0.8f), 0.1f);
                var cactus = Mat("Cactus", new Color(0.25f, 0.45f, 0.22f), 0.2f);
                for (int i = 0; i < 18; i++)
                {
                    float a = i / 18f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.12f, 0.12f);
                    float r = UnityEngine.Random.Range(380f, 600f);
                    Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    float w = UnityEngine.Random.Range(60f, 130f), h = UnityEngine.Random.Range(35f, 90f);
                    Prim(PrimitiveType.Cylinder, root, p + Vector3.up * h * 0.5f, new Vector3(w, h * 0.5f, w * UnityEngine.Random.Range(0.7f, 1.2f)), rock,
                        rot: Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0));
                }
                for (int i = 0, placed = 0; i < 600 && placed < 70; i++)
                {
                    Vector3 p = RandomAround(c, 20f, 360f);
                    if (!FarFromTrack(line, p, clear)) continue;
                    Vector3 s = new Vector3(UnityEngine.Random.Range(3f, 11f), UnityEngine.Random.Range(2f, 7f), UnityEngine.Random.Range(3f, 11f));
                    Prim(PrimitiveType.Sphere, root, p + Vector3.up * s.y * 0.3f, s, rockSmall, collider: true,
                        rot: Quaternion.Euler(UnityEngine.Random.Range(-15f, 15f), UnityEngine.Random.Range(0f, 360f), 0));
                    placed++;
                }
                for (int i = 0, placed = 0; i < 600 && placed < 45; i++)
                {
                    Vector3 p = RandomAround(c, 20f, 320f);
                    if (!FarFromTrack(line, p, clear)) continue;
                    float h = UnityEngine.Random.Range(3f, 6f);
                    Prim(PrimitiveType.Capsule, root, p + Vector3.up * h * 0.5f, new Vector3(0.8f, h * 0.5f, 0.8f), cactus, collider: true);
                    Prim(PrimitiveType.Capsule, root, p + new Vector3(0.9f, h * 0.6f, 0f), new Vector3(0.5f, 0.9f, 0.5f), cactus);
                    Prim(PrimitiveType.Capsule, root, p + new Vector3(-0.9f, h * 0.45f, 0f), new Vector3(0.5f, 0.7f, 0.5f), cactus);
                    placed++;
                }
            }
            else
            {
                var b1 = BuildingMat("Building_A", new Vector2(3, 5));
                var b2 = BuildingMat("Building_B", new Vector2(3, 10));
                var b3 = BuildingMat("Building_C", new Vector2(2, 14));
                var neonPink = Mat("NeonPink", new Color(1f, 0.2f, 0.7f), 0.5f); Emissive(neonPink, new Color(1f, 0.15f, 0.65f) * 4f);
                var neonCyan = Mat("NeonCyan", new Color(0.2f, 0.9f, 1f), 0.5f); Emissive(neonCyan, new Color(0.15f, 0.85f, 1f) * 4f);
                for (int i = 0, placed = 0; i < 1200 && placed < 110; i++)
                {
                    Vector3 p = RandomAround(c, 60f, 420f);
                    if (!FarFromTrack(line, p, clear + 14f)) continue;
                    float w = UnityEngine.Random.Range(18f, 36f), d = UnityEngine.Random.Range(18f, 36f);
                    float h = Mathf.Lerp(25f, 170f, Mathf.Pow(UnityEngine.Random.value, 1.6f)) * (Vector3.Distance(p, c) > 300f ? 1.4f : 1f);
                    var m = h < 60f ? b1 : h < 110f ? b2 : b3;
                    var bld = Prim(PrimitiveType.Cube, root, p + Vector3.up * h * 0.5f, new Vector3(w, h, d), m, collider: true);
                    if (UnityEngine.Random.value < 0.25f)
                    {
                        Vector3 toC = (c - p); toC.y = 0f; toC.Normalize();
                        Prim(PrimitiveType.Cube, root, p + toC * (Mathf.Max(w, d) * 0.5f + 0.3f) + Vector3.up * UnityEngine.Random.Range(12f, Mathf.Max(14f, h * 0.8f)),
                            new Vector3(UnityEngine.Random.Range(8f, 16f), 2.2f, 0.4f), UnityEngine.Random.value < 0.5f ? neonPink : neonCyan,
                            rot: Quaternion.LookRotation(toC));
                    }
                    placed++;
                }
            }
        }

        /// <summary>
        /// Track 3 as a neon street: glowing strips along the wall tops, neon gantries over the road,
        /// a wall of shopfront buildings lining both sides with signs facing the track, and a realtime
        /// reflection probe so the wet road mirrors it all.
        /// </summary>
        static void NeonStreet(List<Vector3> line, float wallInner, float half)
        {
            int n = line.Count;
            var root = new GameObject("NeonStreet").transform;
            var pink = Mat("NeonStreetPink", new Color(1f, 0.2f, 0.7f), 0.5f); Emissive(pink, new Color(1f, 0.12f, 0.6f) * 6f);
            var cyan = Mat("NeonStreetCyan", new Color(0.2f, 0.9f, 1f), 0.5f); Emissive(cyan, new Color(0.1f, 0.8f, 1f) * 6f);
            var violet = Mat("NeonStreetViolet", new Color(0.6f, 0.3f, 1f), 0.5f); Emissive(violet, new Color(0.5f, 0.2f, 1f) * 6f);
            var steel = Mat("GantrySteel", new Color(0.1f, 0.1f, 0.13f), 0.6f);
            Material[] signs = { pink, cyan, violet };

            // glowing strip on top of each wall
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var mb = new MeshBuilder();
                for (int i = 0; i < Segs(n); i++)
                {
                    int j = (i + 1) % n;
                    Vector3 ri = Right(line, i) * sgn, rj = Right(line, j) * sgn, up = Vector3.up * 1.215f;
                    mb.Quad(line[i] + ri * wallInner + up, line[i] + ri * (wallInner + 0.18f) + up, line[j] + rj * (wallInner + 0.18f) + up, line[j] + rj * wallInner + up,
                        Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
                }
                var strip = new GameObject(sgn < 0 ? "WallNeonL" : "WallNeonR");
                strip.transform.SetParent(root);
                strip.AddComponent<MeshFilter>().sharedMesh = mb.Save("WallNeon_" + (sgn < 0 ? "L" : "R"));
                strip.AddComponent<MeshRenderer>().sharedMaterial = sgn < 0 ? pink : cyan;
            }

            // neon gantries over the road
            for (int i = 6; i < n; i += 12)
            {
                Vector3 c = line[i], r = Right(line, i), d = Dir(line, i);
                Quaternion rot = Quaternion.LookRotation(d);
                var mat = signs[(i / 12) % signs.Length];
                for (int sgn = -1; sgn <= 1; sgn += 2)
                    Prim(PrimitiveType.Cube, root, c + r * sgn * (half + 0.8f) + Vector3.up * 3.6f, new Vector3(0.5f, 7.2f, 0.5f), steel, collider: true, rot: rot)
                        .AddComponent<TrackBarrier>();
                Prim(PrimitiveType.Cube, root, c + Vector3.up * 7.3f, new Vector3((half + 1.3f) * 2f, 0.5f, 0.6f), steel, rot: rot);
                Prim(PrimitiveType.Cube, root, c + Vector3.up * 6.95f - d * 0.32f, new Vector3((half + 0.9f) * 2f, 0.16f, 0.05f), mat, rot: rot);
                Prim(PrimitiveType.Cube, root, c + Vector3.up * 7.65f - d * 0.32f, new Vector3((half + 0.9f) * 2f, 0.16f, 0.05f), mat, rot: rot);
            }

            // shopfronts lining the street, signs facing the road
            Vector3 centre = Centroid(line);
            var b1 = BuildingMat("Building_A", new Vector2(3, 5));
            var b2 = BuildingMat("Building_B", new Vector2(3, 10));
            for (int i = 0; i < n; i += 2)
            {
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 r = Right(line, i) * sgn, d = Dir(line, i);
                    float off = wallInner + 9f + UnityEngine.Random.Range(0f, 5f);
                    Vector3 p = line[i] + r * off; p.y = 0f;
                    if (!FarFromTrack(line, p, wallInner + 7.5f)) continue;
                    float w = UnityEngine.Random.Range(9f, 13f), depth = UnityEngine.Random.Range(10f, 16f);
                    float h = UnityEngine.Random.Range(14f, 55f);
                    Quaternion rot = Quaternion.LookRotation(-r);   // facade faces the road
                    Prim(PrimitiveType.Cube, root, p + r * depth * 0.5f + Vector3.up * h * 0.5f, new Vector3(w, h, depth), h < 30f ? b1 : b2, collider: true, rot: rot);
                    if (UnityEngine.Random.value < 0.7f)
                    {
                        var m = signs[UnityEngine.Random.Range(0, signs.Length)];
                        bool vertical = UnityEngine.Random.value < 0.4f;
                        Vector3 sz = vertical ? new Vector3(1.2f, UnityEngine.Random.Range(5f, 10f), 0.3f) : new Vector3(UnityEngine.Random.Range(5f, 9f), 1.3f, 0.3f);
                        Prim(PrimitiveType.Cube, root, p - r * 0.25f + d * UnityEngine.Random.Range(-w * 0.3f, w * 0.3f) + Vector3.up * UnityEngine.Random.Range(4f, Mathf.Min(h - 2f, 14f)), sz, m, rot: rot);
                    }
                    // shop window glow at street level
                    Prim(PrimitiveType.Cube, root, p - r * 0.2f + Vector3.up * 1.6f, new Vector3(w * 0.8f, 2.4f, 0.2f), UnityEngine.Random.value < 0.5f ? violet : cyan, rot: rot);
                }
            }

            var probeGo = new GameObject("StreetReflections");
            probeGo.transform.position = centre + Vector3.up * 4f;
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256; probe.size = new Vector3(700f, 160f, 700f); probe.intensity = 0.8f;
        }

        // ------------------------------------------------------------------ touge

        /// <summary>
        /// Marks the outside wall of every tight corner (radius under ~45 m over a 24 m window) as
        /// breakable, padded by one segment each way. Keeps clear of the start and the finish.
        /// </summary>
        static void MarkBreakable(List<Vector3> line, int finishIdx, bool[][] breakable)
        {
            int n = line.Count;
            for (int i = 8; i < finishIdx - 4 && i < n - 3; i++)
            {
                Vector3 a = Dir(line, i - 2), b = Dir(line, i + 2);
                float ang = Vector3.Angle(a, b) * Mathf.Deg2Rad;
                float len = Vector3.Distance(line[i - 2], line[i + 2]);
                if (ang < 1e-3f || len / ang > 45f) continue;
                bool turningRight = Vector3.Cross(a, b).y > 0f;
                var side = breakable[turningRight ? 0 : 1];      // outside of the corner
                for (int k = i - 1; k <= i + 1; k++) side[k] = true;
            }
        }

        /// <summary>Yellow/black chevron boards that fill the gaps left in the walls.</summary>
        static void BreakableBoards(List<Vector3> line, float wallInner, bool[][] breakable)
        {
            var root = new GameObject("BreakableBarriers").transform;
            var chevron = TexMat("Chevron", "Chevron", Vector2.one, Color.white, 0.35f);
            if (chevron.HasProperty("_EmissionColor")) Emissive(chevron, new Color(0.35f, 0.25f, 0.02f));
            int n = line.Count;
            for (int s = 0; s < 2; s++)
            {
                int sgn = s == 0 ? -1 : 1;
                for (int i = 0; i < n - 1; i++)
                {
                    if (!breakable[s][i]) continue;
                    Vector3 ri = Right(line, i) * sgn, rj = Right(line, i + 1) * sgn;
                    Vector3 a = line[i] + ri * (wallInner + 0.3f), b = line[i + 1] + rj * (wallInner + 0.3f);
                    Vector3 mid = (a + b) * 0.5f + Vector3.up * 0.6f;
                    Vector3 along = b - a;
                    var board = Prim(PrimitiveType.Cube, root, mid, new Vector3(0.35f, 1.15f, along.magnitude + 0.15f), chevron, collider: true,
                        rot: Quaternion.LookRotation(along.normalized, Vector3.up));
                    board.name = "ChevronBoard";
                    board.isStatic = false;
                    var rb = board.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    var br = board.AddComponent<BreakableBarrier>();
                    var toRoad = -(ri + rj) * 0.5f; toRoad.y = 0f;
                    var so = new SerializedObject(br);
                    so.FindProperty("roadSide").vector3Value = toRoad.normalized;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    // red/white posts at the ends make the section read as "different" from far away
                    Prim(PrimitiveType.Cylinder, root, a + Vector3.up * 0.75f, new Vector3(0.18f, 0.75f, 0.18f), Mat("ChevronPost", new Color(0.9f, 0.1f, 0.1f), 0.5f));
                }
            }
        }

        static float[,] tougeHeights;
        static Vector3 tougeOrigin;
        const float TougeCell = 8f;

        /// <summary>Mountain surface around the pass: heights blend between the nearby road legs
        /// (so the slope runs from one switchback down to the next), stay just under the road
        /// near the asphalt, and fall away beyond the outermost legs.</summary>
        static float TougeHeightAt(List<Vector3> line, Vector3 p, float wallInner)
        {
            float wsum = 0f, hsum = 0f, dmin = float.MaxValue, ynear = 0f;
            for (int i = 0; i < line.Count; i += 2)
            {
                float dx = line[i].x - p.x, dz = line[i].z - p.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < dmin) { dmin = d2; ynear = line[i].y; }
                float w = 1f / Mathf.Pow(d2 + 64f, 1.6f);
                wsum += w; hsum += w * line[i].y;
            }
            dmin = Mathf.Sqrt(dmin);
            float h = hsum / wsum;
            if (dmin < wallInner + 1.5f) h = Mathf.Min(h, ynear - 0.45f);
            else if (dmin < wallInner + 6f) h = Mathf.Lerp(ynear - 0.45f, h, (dmin - wallInner - 1.5f) / 4.5f);
            h -= Mathf.Max(0f, dmin - 34f) * 0.55f;
            return Mathf.Max(h, -6f);
        }

        static void TougeTerrain(List<Vector3> line, float wallInner)
        {
            Vector3 min = line[0], max = line[0];
            foreach (var v in line) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
            min -= new Vector3(160f, 0f, 160f); max += new Vector3(160f, 0f, 160f);
            int nx = Mathf.CeilToInt((max.x - min.x) / TougeCell) + 1, nz = Mathf.CeilToInt((max.z - min.z) / TougeCell) + 1;
            tougeOrigin = new Vector3(min.x, 0f, min.z);
            tougeHeights = new float[nx, nz];
            var verts = new Vector3[nx * nz];
            var uvs = new Vector2[nx * nz];
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    var p = tougeOrigin + new Vector3(ix * TougeCell, 0f, iz * TougeCell);
                    float h = TougeHeightAt(line, p, wallInner);
                    tougeHeights[ix, iz] = h;
                    verts[ix * nz + iz] = new Vector3(p.x, h, p.z);
                    uvs[ix * nz + iz] = new Vector2(p.x / 12f, p.z / 12f);
                }
            var tris = new List<int>();
            for (int ix = 0; ix < nx - 1; ix++)
                for (int iz = 0; iz < nz - 1; iz++)
                {
                    int a = ix * nz + iz, b = (ix + 1) * nz + iz, c = (ix + 1) * nz + iz + 1, d = ix * nz + iz + 1;
                    tris.Add(a); tris.Add(d); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(b);
                }
            var mesh = new Mesh { name = "TougeTerrain", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string mp = $"{MatDir}/TougeTerrain.asset";
            AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
            var go = new GameObject("Mountain");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = PhMat("MountainForestFloor", "leaves_forest_ground", new Vector2(4f, 4f), new Color(0.72f, 0.7f, 0.66f), 0.08f, 1f, "Rock");
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
        }

        static float SampleTouge(Vector3 p)
        {
            if (tougeHeights == null) return 0f;
            int nx = tougeHeights.GetLength(0), nz = tougeHeights.GetLength(1);
            float fx = (p.x - tougeOrigin.x) / TougeCell, fz = (p.z - tougeOrigin.z) / TougeCell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, nx - 2), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, nz - 2);
            float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
            return Mathf.Lerp(Mathf.Lerp(tougeHeights[ix, iz], tougeHeights[ix + 1, iz], tx), Mathf.Lerp(tougeHeights[ix, iz + 1], tougeHeights[ix + 1, iz + 1], tx), tz);
        }

        static Mesh coneMesh;

        /// <summary>Unit cone (radius 1 at y=0, apex at y=1), 18 sides, flat-shaded: pines and peaks.</summary>
        static Mesh Cone()
        {
            if (coneMesh != null) return coneMesh;
            string mp = $"{MatDir}/Cone.asset";
            coneMesh = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (coneMesh != null) return coneMesh;
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            const int sides = 18;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)); var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                int k = v.Count;
                v.Add(p0); v.Add(Vector3.up); v.Add(p1);
                uv.Add(new Vector2(i / (float)sides, 0f)); uv.Add(new Vector2((i + 0.5f) / sides, 1f)); uv.Add(new Vector2((i + 1f) / sides, 0f));
                t.Add(k); t.Add(k + 1); t.Add(k + 2);
            }
            coneMesh = new Mesh { name = "Cone" };
            coneMesh.SetVertices(v); coneMesh.SetUVs(0, uv); coneMesh.SetTriangles(t, 0);
            coneMesh.RecalculateNormals(); coneMesh.RecalculateBounds();
            AssetDatabase.CreateAsset(coneMesh, mp);
            return coneMesh;
        }

        static GameObject ConeAt(Transform root, Vector3 basePos, float radius, float height, Material m)
        {
            var go = new GameObject("Cone");
            go.transform.SetParent(root);
            go.transform.position = basePos;
            go.transform.localScale = new Vector3(radius, height, radius);
            go.transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            go.AddComponent<MeshFilter>().sharedMesh = Cone();
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            go.isStatic = true;
            return go;
        }

        static float HorizontalDistanceToLine(List<Vector3> line, Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < line.Count; i++)
            {
                float dx = line[i].x - p.x, dz = line[i].z - p.z;
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Pine forest on the slopes, boulders, and distant peaks.</summary>
        static void TougeScenery(Transform root, List<Vector3> line, float wallInner)
        {
            var trunk = Mat("PineTrunk", new Color(0.25f, 0.17f, 0.11f), 0.1f);
            var needles = TexMat("PineNeedles", "Foliage", new Vector2(2, 3), new Color(0.35f, 0.5f, 0.35f), 0.05f);
            var rock = TexMat("PassRock", "Rock", Vector2.one, new Color(0.7f, 0.65f, 0.58f), 0.1f);
            Vector3 c = Centroid(line);
            for (int i = 0, placed = 0; i < 4000 && placed < 520; i++)
            {
                Vector3 p = RandomAround(c, 0f, 420f);
                if (!FarFromTrack(line, p, wallInner + 7f)) continue;
                p.y = SampleTouge(p);
                if (UnityEngine.Random.value < 0.12f)
                {
                    float s = UnityEngine.Random.Range(2f, 6f);
                    Prim(PrimitiveType.Sphere, root, p + Vector3.up * s * 0.2f, new Vector3(s, s * 0.6f, s * 0.9f), rock, rot: Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                }
                else
                {
                    float h = UnityEngine.Random.Range(7f, 14f);
                    Prim(PrimitiveType.Cylinder, root, p + Vector3.up * h * 0.25f, new Vector3(0.45f, h * 0.25f, 0.45f), trunk);
                    for (int k = 0; k < 3; k++)
                    {
                        float w = (2.6f - k * 0.6f) * (h / 11f);
                        ConeAt(root, p + Vector3.up * (h * 0.22f + k * h * 0.22f), w, h * 0.42f, needles);
                    }
                }
                placed++;
            }
            float lowestRoad = float.MaxValue;
            foreach (var v in line) lowestRoad = Mathf.Min(lowestRoad, v.y);
            var snow = Mat("Snowcap", new Color(0.92f, 0.9f, 0.95f), 0.3f);
            var farRock = TexMat("PeakRock", "Rock", new Vector2(3, 3), new Color(0.45f, 0.38f, 0.36f), 0.1f);
            for (int i = 0; i < 22; i++)
            {
                float a = i / 22f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.1f, 0.1f);
                float r = UnityEngine.Random.Range(620f, 950f);
                // base well below the lowest road point: the old base (pass centre height) left the
                // peaks floating in the sky over the low end of the pass
                Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                p.y = lowestRoad - 40f;
                float rad = UnityEngine.Random.Range(180f, 320f), h = UnityEngine.Random.Range(260f, 460f);
                // never let a peak swallow the road (the long run-out reaches the outer ring):
                // push it further out until its whole base clears the track by 80 m
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int guard = 0; guard < 40 && HorizontalDistanceToLine(line, p) < rad + 80f; guard++)
                    p += outward * 40f;
                ConeAt(root, p, rad, h, farRock);
                ConeAt(root, p + Vector3.up * h * 0.72f, rad * 0.29f, h * 0.285f, snow);
            }
        }

        static void AddHeadlights(GameObject car)
        {
            var b = new Bounds(car.transform.position, Vector3.zero);
            foreach (var r in car.GetComponentsInChildren<Renderer>()) if (r.enabled) b.Encapsulate(r.bounds);
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var hl = new GameObject(sgn < 0 ? "HeadlightL" : "HeadlightR");
                hl.transform.SetParent(car.transform, false);
                hl.transform.localPosition = new Vector3(sgn * 0.6f, 0.7f, b.extents.z * 0.95f);
                hl.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
                var l = hl.AddComponent<Light>();
                l.type = LightType.Spot; l.range = 55f; l.spotAngle = 62f; l.innerSpotAngle = 30f;
                l.intensity = 60f; l.color = new Color(0.9f, 0.93f, 1f); l.shadows = LightShadows.None;
            }
        }

        static void EnsureTougeLevel()
        {
            string path = LevelPath(4);
            var lv = AssetDatabase.LoadAssetAtPath<LevelConfig>(path);
            if (lv == null)
            {
                lv = ScriptableObject.CreateInstance<LevelConfig>();
                AssetDatabase.CreateAsset(lv, path);
            }
            lv.trackId = "touge_apostasy";   // new id: the longer pass starts with fresh records and no stale ghost
            lv.displayName = "Touge - The Pass of Apostasy";
            lv.sprint = true;
            lv.sceneName = "Track4";
            lv.laps = 1;
            lv.startTime = 100f;
            lv.checkpointBonus = 6f;
            lv.lapBonus = 0f;
            lv.basePoints = 3000;
            lv.pointsPerSecondLeft = 30;
            EditorUtility.SetDirty(lv);
            var gmPrefab = AssetDatabase.LoadAssetAtPath<GameManager>(Root + "/Resources/GameManager.prefab");
            if (gmPrefab != null) { Set(gmPrefab, "touge", lv); EditorUtility.SetDirty(gmPrefab); }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Boot: "KBphenom Productions" reveal, then a driving-safety notice, then the menu.</summary>
        static string BuildBoot()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            camGo.AddComponent<AudioListener>();
            var canvas = MakeCanvas("BootCanvas");
            Color accent = new Color(1f, 0.82f, 0.25f);

            var logoGo = new GameObject("Logo", typeof(RectTransform), typeof(CanvasGroup));
            logoGo.transform.SetParent(canvas.transform, false);
            var logoRt = (RectTransform)logoGo.transform; logoRt.anchorMin = logoRt.anchorMax = new Vector2(0.5f, 0.5f); logoRt.sizeDelta = new Vector2(1400, 400);
            T(logoRt, "Name", "KBPHENOM", 150, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(1400, 200), Color.white, true);
            T(logoRt, "Productions", "P  R  O  D  U  C  T  I  O  N  S", 34, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -95), new Vector2(1200, 50), accent, true);
            var ulGo = new GameObject("Underline", typeof(RectTransform), typeof(Image));
            ulGo.transform.SetParent(logoRt, false);
            var ulRt = (RectTransform)ulGo.transform; ulRt.anchorMin = ulRt.anchorMax = new Vector2(0.5f, 0.5f); ulRt.anchoredPosition = new Vector2(0, -45); ulRt.sizeDelta = new Vector2(900, 5);
            var ul = ulGo.GetComponent<Image>(); ul.sprite = UiSprite(); ul.type = Image.Type.Filled; ul.fillMethod = Image.FillMethod.Horizontal; ul.fillOrigin = 0; ul.color = new Color(1f, 0.2f, 0.35f);
            var swGo = new GameObject("Sweep", typeof(RectTransform), typeof(Image));
            swGo.transform.SetParent(logoRt, false);
            var swRt = (RectTransform)swGo.transform; swRt.anchorMin = swRt.anchorMax = new Vector2(0.5f, 0.5f); swRt.sizeDelta = new Vector2(70, 420); swRt.localRotation = Quaternion.Euler(0, 0, -18);
            swGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.18f);
            logoRt.gameObject.AddComponent<RectMask2D>();

            var safeGo = new GameObject("Safety", typeof(RectTransform), typeof(CanvasGroup));
            safeGo.transform.SetParent(canvas.transform, false);
            var safeRt = (RectTransform)safeGo.transform; safeRt.anchorMin = safeRt.anchorMax = new Vector2(0.5f, 0.5f); safeRt.sizeDelta = new Vector2(1400, 700);
            T(safeRt, "Title", "DRIVE SAFE", 64, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 220), new Vector2(1300, 90), new Color(1f, 0.3f, 0.35f), true);
            var body = T(safeRt, "Body",
                "Samurai Sprint is driven by digital professionals on closed, entirely imaginary roads.\n\n" +
                "Out there in the real world: buckle up, respect the speed limit, and never drive tired, distracted or impaired. " +
                "Put the phone down. The group chat can wait.\n\n" +
                "Remember: real cars don't have a respawn button. Neither do you.",
                30, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -20), new Vector2(1150, 360), Color.white, false);
            body.textWrappingMode = TextWrappingModes.Normal;
            T(safeRt, "Skip", "press any key", 20, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -290), new Vector2(600, 30), new Color(1, 1, 1, 0.35f), false);

            var fadeGo = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            fadeGo.transform.SetParent(canvas.transform, false);
            var fRt = (RectTransform)fadeGo.transform; fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one; fRt.offsetMin = fRt.offsetMax = Vector2.zero;
            var fade = fadeGo.GetComponent<Image>(); fade.color = Color.black; fade.raycastTarget = false;

            var boot = canvas.AddComponent<BootSequence>();
            Set(boot, "logoGroup", logoGo.GetComponent<CanvasGroup>());
            Set(boot, "logoRoot", logoRt);
            Set(boot, "sweep", swRt);
            Set(boot, "underline", ul);
            Set(boot, "safetyGroup", safeGo.GetComponent<CanvasGroup>());
            Set(boot, "fade", fade);
            ApplyFont();
            body.enableAutoSizing = true; body.fontSizeMax = 30f; body.fontSizeMin = 16f; body.textWrappingMode = TextWrappingModes.Normal;
            string path = SceneDir + "/Boot.unity";
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        static Material BuildingMat(string name, Vector2 tiling)
        {
            var m = TexMat(name, "Building", tiling, Color.white, 0.5f);
            var em = Tex("BuildingEmission");
            if (em != null)
            {
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_EmissionMap", em);
                m.SetTextureScale("_EmissionMap", tiling);
                m.SetColor("_EmissionColor", Color.white * 4.5f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(m);
            }
            return m;
        }

        /// <summary>Stepped grandstand with a crowd and a roof, outside the wall at the start/finish.</summary>
        static void Grandstand(Transform root, List<Vector3> line, float wallInner, TrackStyle style)
        {
            Vector3 c = Centroid(line);
            int idx = line.Count - 4;
            Vector3 dir = Dir(line, idx);
            Vector3 right = Right(line, idx);
            Vector3 outward = Vector3.Dot(right, line[idx] - c) > 0f ? right : -right;
            Quaternion rot = Quaternion.LookRotation(dir);
            var crowd = TexMat("Crowd", "Crowd", new Vector2(6, 1), Color.white, 0.1f);
            var concrete = Mat("Concrete", new Color(0.62f, 0.62f, 0.65f), 0.2f);
            var roofMat = Mat($"Roof_{style}", style == TrackStyle.Night ? new Color(0.25f, 0.18f, 0.5f) : new Color(0.75f, 0.12f, 0.12f), 0.4f);
            Vector3 basePos = line[idx] + outward * (wallInner + 6f);
            var stand = new GameObject("Grandstand").transform;
            stand.SetParent(root);
            for (int k = 0; k < 4; k++)
            {
                float h = 1.4f * (k + 1);
                Prim(PrimitiveType.Cube, stand, basePos + outward * (k * 2.6f) + Vector3.up * h * 0.5f, Vector3.one, k == 0 ? concrete : crowd, collider: true, rot: rot)
                    .transform.localScale = new Vector3(2.6f, h, 60f);
            }
            for (int s = -1; s <= 1; s += 2)
                Prim(PrimitiveType.Cube, stand, basePos + outward * 9f + dir * 29f * s + Vector3.up * 5.5f, new Vector3(0.6f, 11f, 0.6f), concrete, rot: rot);
            Prim(PrimitiveType.Cube, stand, basePos + outward * 5f + Vector3.up * 11.2f, new Vector3(12f, 0.5f, 62f), roofMat, rot: rot);
        }

        static void Billboards(Transform root, List<Vector3> line, float wallInner, TrackStyle style)
        {
            Vector3 c = Centroid(line);
            string[] words = { "SAMURAI SPRINT", "TURBO", "MVC RACING", "PERFECT LAUNCH", "CS 458", "FULL THROTTLE" };
            Color[] cols = { new Color(0.9f, 0.15f, 0.15f), new Color(0.1f, 0.35f, 0.8f), new Color(0.95f, 0.7f, 0.1f), new Color(0.1f, 0.6f, 0.3f) };
            var pole = Mat("Pole", new Color(0.3f, 0.3f, 0.33f), 0.4f);
            for (int i = 0; i < 6; i++)
            {
                int idx = (i * line.Count / 6 + line.Count / 12) % line.Count;
                Vector3 right = Right(line, idx);
                Vector3 outward = Vector3.Dot(right, line[idx] - c) > 0f ? right : -right;
                Vector3 p = line[idx] + outward * (wallInner + 5f);
                var boardMat = Mat($"Board{i % 4}_{style}", cols[i % 4], 0.3f);
                if (style == TrackStyle.Night) Emissive(boardMat, cols[i % 4] * 1.4f);
                Quaternion face = Quaternion.LookRotation(outward);
                Prim(PrimitiveType.Cube, root, p + Vector3.up * 5f, new Vector3(14f, 4f, 0.3f), boardMat, rot: face);
                float poleH = (p.y + 3.2f) * 0.5f;   // poles reach the ground even on the raised road
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 foot = p + Vector3.Cross(Vector3.up, outward) * 5f * s; foot.y = 0f;
                    Prim(PrimitiveType.Cylinder, root, foot + Vector3.up * poleH, new Vector3(0.3f, poleH, 0.3f), pole);
                }

                var txtGo = new GameObject("BoardText");
                txtGo.transform.SetParent(root);
                txtGo.transform.position = p + Vector3.up * 5f - outward * 0.2f;
                txtGo.transform.rotation = face;
                var tmp = txtGo.AddComponent<TextMeshPro>();
                tmp.text = words[i];
                tmp.fontSize = 18f;
                tmp.fontStyle = FontStyles.Bold | FontStyles.Italic;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.rectTransform.sizeDelta = new Vector2(13f, 3.6f);
                tmp.enableAutoSizing = true; tmp.fontSizeMin = 6f; tmp.fontSizeMax = 24f;
            }
        }

        static void TireStacks(Transform root, List<Vector3> line, float wallInner)
        {
            Vector3 c = Centroid(line);
            var tire = Mat("Tire", new Color(0.06f, 0.06f, 0.07f), 0.3f);
            for (int i = 0; i < 14; i++)
            {
                int idx = (i * line.Count / 14 + 3) % line.Count;
                Vector3 right = Right(line, idx);
                Vector3 outward = Vector3.Dot(right, line[idx] - c) > 0f ? right : -right;
                Vector3 p = line[idx] + outward * (wallInner + 1.6f);
                for (int k = 0; k < 3; k++)
                    for (int j = -1; j <= 1; j++)
                        Prim(PrimitiveType.Cylinder, root, p + Dir(line, idx) * j * 0.75f + Vector3.up * (0.15f + k * 0.3f), new Vector3(0.7f, 0.15f, 0.7f), tire);
            }
        }


        // ------------------------------------------------------------------ assets & serialization

        static Material Mat(string name, Color color, float smoothness)
        {
            string p = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, p);
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>URP particle material, additive, soft round glow: flames, trails, sparks, speed lines.</summary>
        static Material AdditiveMat()
        {
            string p = $"{MatDir}/FX_Additive.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null || mat.shader != shader)
            {
                AssetDatabase.DeleteAsset(p);
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, p);
            }
            mat.SetTexture("_BaseMap", Tex("Glow"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);   // transparent
            mat.SetFloat("_Blend", 2f);     // additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Transparent (alpha-blended) pale-blue Lit material for the ghost car.</summary>
        static Material GhostMat()
        {
            string p = $"{MatDir}/GhostCar.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null || mat.shader != shader)
            {
                AssetDatabase.DeleteAsset(p);
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, p);
            }
            mat.SetColor("_BaseColor", new Color(0.55f, 0.85f, 1f, 0.22f));
            mat.SetFloat("_Smoothness", 0.8f);
            mat.SetFloat("_Surface", 1f);   // transparent
            mat.SetFloat("_Blend", 0f);     // alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            Emissive(mat, new Color(0.05f, 0.18f, 0.3f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material ChromeMat()
        {
            var m = Mat("Chrome", new Color(0.78f, 0.79f, 0.82f), 0.95f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
            return m;
        }

        static void Emissive(Material m, Color c)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
        }

        static GameObject InstantiatePrefab(string path, string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) { Debug.LogError("[Builder] Prefab not found: " + path); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = name;
            return go;
        }

        static void Set(Object target, string field, Object value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) { Debug.LogWarning($"[Builder] {target.GetType().Name}.{field} not found"); return; }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
