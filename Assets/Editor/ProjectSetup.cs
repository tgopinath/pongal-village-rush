using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PongalRush.Characters;
using PongalRush.Gameplay;
using PongalRush.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace PongalRush.EditorTools
{
    /// <summary>
    /// Rebuilds Pongal Village Rush's generated content, idempotently: player settings and layers, materials and textures,
    /// the six villager-and-cart prefabs, the audio bank, and the village race scene — ground with the pond basin and canal,
    /// the road swept along <see cref="TrackLayout"/> (rising over the canal bridge), water, the festival entrance and five
    /// thoranam arches, houses with kolam at every doorstep, the market street with stalls and bunting, sugarcane fields,
    /// banana groves and palms, the festival square with the stage and boiling pongal pots, the decorated bullock cart,
    /// the sugarcane pickups — and the title scene. All positions come from TrackLayout, so scene and rules agree.
    /// Menu: Pongal Village Rush/Rebuild Everything.  Batch: -executeMethod PongalRush.EditorTools.ProjectSetup.ApplyBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string ArenaScene = "Assets/Scenes/GameMaps/VillageRace.unity";
        public const string MenuScene = "Assets/Scenes/Menu.unity";
        const string Mat = "Assets/Art/Materials";
        const string Tex = "Assets/Art/Textures";
        const string Vfx = "Assets/Art/VFX";
        const string PChar = "Assets/Prefabs/Characters";
        const string Env = "Assets/Art/Environments/Village";
        const string Props = "Assets/Art/Props/Village";
        const string Nature = KenneyDecor.Root + "/NatureKit";
        const string Survival = KenneyDecor.Root + "/SurvivalKit";

        [MenuItem("Pongal Village Rush/Rebuild Everything")]
        public static void Apply()
        {
            ApplyPlayerSettings();
            AssetDatabase.Refresh();
            _frontYaw = float.NaN;
            var mats = BuildMaterials();
            BuildFighterPrefabs(mats);
            BuildAudioBank();
            BuildVillage(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[PV] Setup complete.");
        }

        public static void ApplyBatch()
        {
            try { Apply(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ---------------------------------------------------------------- settings
        static void ApplyPlayerSettings()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            layers.GetArrayElementAtIndex(Fighter.PlayerLayer).stringValue = "Racer";
            layers.GetArrayElementAtIndex(9).stringValue = "";
            tm.ApplyModifiedProperties();
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(9, i, false);
            Physics.IgnoreLayerCollision(Fighter.PlayerLayer, Fighter.PlayerLayer, true);   // carts bump by rule, not by physics

            PlayerSettings.companyName = "BANIANTREEE";
            PlayerSettings.productName = "Pongal Village Rush";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.baniantreee.pongalvillagerush");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        }

        // ---------------------------------------------------------------- materials
        public class Mats
        {
            public Material Palette, Grass, Road, Soil, Square, Stone, Bank, Water, Star, Smoke, Spark, Ring;
            public Material[] Kolam;
        }

        static Mats BuildMaterials()
        {
            Directory.CreateDirectory(Mat); Directory.CreateDirectory(Vfx); Directory.CreateDirectory(Tex);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Mats
            {
                Palette = LitMat("PV_Palette", lit, Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/PV_Palette.png"), 0.15f),
                Grass = LitMat("PV_Grass", lit, Color.white, NoiseTexture("PV_GrassNoise", Hex("7DBE4E"), Hex("5E9E3A")), 0.05f),
                Road = LitMat("PV_Road", lit, Color.white, RoadTexture(), 0.05f),
                Soil = LitMat("PV_Soil", lit, Color.white, FurrowTexture(), 0.05f),
                Square = LitMat("PV_Square", lit, Color.white, NoiseTexture("PV_SquareNoise", Hex("D9B98A"), Hex("C9A574")), 0.05f),
                Stone = LitMat("PV_Stone", lit, Hex("B9B2A6"), null, 0.1f),
                Bank = LitMat("PV_Bank", lit, Color.white, NoiseTexture("PV_BankNoise", Hex("9C8A5C"), Hex("7E9A4E")), 0.05f),
            };
            m.Water = ShaderMat("PV_Water", Shader.Find("PongalRush/Water"), mat =>
            {
                mat.SetColor("_Shallow", new Color(0.45f, 0.75f, 0.7f, 0.8f)); mat.SetColor("_Deep", new Color(0.2f, 0.5f, 0.55f, 0.9f));
                mat.SetFloat("_Scale", 0.5f); mat.SetFloat("_WaveHeight", 0.02f);
            });
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m.Kolam = Enumerable.Range(0, 3).Select(i => ShaderMat($"PV_Kolam{i}", unlit, mat =>
            {
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/PV_Kolam{i}.png")); mat.SetColor("_BaseColor", new Color(1, 1, 1, 0.95f));
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent - 50; mat.SetOverrideTag("RenderType", "Transparent");
            })).ToArray();

            var dot = MakeTexture("PV_SoftDot", (u, v) => Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)));
            var ring = MakeTexture("PV_Ring", (u, v) => { float r = Mathf.Sqrt(u * u + v * v); return Mathf.Clamp01(1 - Mathf.Abs(r - 0.8f) * 9f); });
            m.Star = ParticleMat("PV_VFX_Star", FindKenneyParticle("star_06") ?? dot, true);
            m.Smoke = ParticleMat("PV_VFX_Smoke", FindKenneyParticle("smoke_07") ?? dot, false);
            m.Spark = ParticleMat("PV_VFX_Drop", FindKenneyParticle("circle_05") ?? dot, false);
            m.Ring = ParticleMat("PV_VFX_Ring", ring, false);
            return m;
        }

        /// <summary>Packed red-brown dirt road: wheel ruts along the road (V) and grassy, lighter edges.</summary>
        static Texture2D RoadTexture() => SaveTexture("PV_RoadDirt", 256, (u, v) =>
        {
            Color mud = Hex("B77B4A"), light = Hex("D29E68"), grass = Hex("7DBE4E");
            float n = Mathf.PerlinNoise(u * 20f, v * 7f) * 0.6f + Mathf.PerlinNoise(u * 70f, v * 25f) * 0.4f;
            Color c = Color.Lerp(mud, light, n);
            float rut = Mathf.Min(Mathf.Abs(u - 0.32f), Mathf.Abs(u - 0.68f));
            if (rut < 0.03f) c *= 0.85f;
            float edge = Mathf.Min(u, 1 - u);
            if (edge < 0.06f) c = Color.Lerp(grass, c, Mathf.Clamp01(edge / 0.06f + Mathf.PerlinNoise(u * 40, v * 40) * 0.6f - 0.3f));
            return c;
        });

        static Texture2D FurrowTexture() => SaveTexture("PV_Furrows", 256, (u, v) =>
            Color.Lerp(Hex("8A5A36"), Hex("A8703F"), 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 16f) * 0.8f + Mathf.PerlinNoise(u * 30, v * 30) * 0.3f - 0.15f));

        static Texture2D NoiseTexture(string name, Color a, Color b) =>
            SaveTexture(name, 256, (u, v) => Color.Lerp(a, b, Mathf.PerlinNoise(u * 9f + 3, v * 9f + 7) * 0.7f + Mathf.PerlinNoise(u * 31f, v * 31f) * 0.3f));

        static Texture2D SaveTexture(string name, int n, Func<float, float, Color> f)
        {
            string path = $"{Tex}/{name}.png";
            var t = new Texture2D(n, n, TextureFormat.RGB24, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, y, f(x / (float)n, y / (float)n));
            File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path); imp.wrapMode = TextureWrapMode.Repeat; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Transparent(string name, Shader sh, Color c, bool additive) => ShaderMat(name, sh, mat =>
        {
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static Texture2D FindKenneyParticle(string prefix)
        {
            var guid = AssetDatabase.FindAssets(prefix + " t:Texture2D", new[] { "Assets/Art/VFX" }).FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
        }

        static Material ShaderMat(string name, Shader shader, Action<Material> setup)
        {
            string path = $"{Mat}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader; setup(mat); EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material LitMat(string name, Shader shader, Color c, Texture tex, float smooth) => ShaderMat(name, shader, mat =>
        { mat.SetColor("_BaseColor", c); mat.SetTexture("_BaseMap", tex); mat.SetFloat("_Smoothness", smooth); mat.enableInstancing = true; });

        static Material ParticleMat(string name, Texture tex, bool additive) => ShaderMat(name, Shader.Find("Universal Render Pipeline/Particles/Unlit"), mat =>
        {
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static Texture2D MakeTexture(string name, Func<float, float, float> alpha)
        {
            string path = $"{Vfx}/{name}.png";
            if (!File.Exists(path))
            {
                const int n = 128;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                    { float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1; t.SetPixel(x, y, new Color(1, 1, 1, alpha(u, v))); }
                File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T Add<T>(GameObject go) where T : Component { var c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }

        static GameObject Save(GameObject go, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }


        // ---------------------------------------------------------------- characters
        /// <summary>Six villagers in festival clothes, each with their own cart colour.</summary>
        static readonly (string model, string cart, string sash, bool jasmine, bool thundu)[] Seats =
        {
            ("character-male-a", "Red", null, false, true),
            ("character-female-b", "Blue", "Pink", true, false),
            ("character-male-e", "Green", "Cream", false, false),
            ("character-female-d", "Yellow", "Purple", true, false),
            ("character-male-c", "Purple", null, false, true),
            ("character-female-a", "Pink", "Teal", true, false),
        };

        static void BuildFighterPrefabs(Mats m)
        {
            var ctrl = KenneyCharacters.BuildController();
            var wheel = AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/PV_CartWheel.fbx");
            float fy = FrontYaw();
            for (int i = 0; i < Seats.Length; i++)
            {
                var seat = Seats[i];
                var root = new GameObject($"PF_Racer{i}_{seat.cart}") { layer = Fighter.PlayerLayer };
                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.3f; cc.radius = 0.75f; cc.center = new Vector3(0, 0.72f, 0); cc.stepOffset = 0.4f; cc.slopeLimit = 45; cc.skinWidth = 0.06f;
                var f = root.AddComponent<Fighter>();

                var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
                var cart = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/PV_Cart_{seat.cart}.fbx"), visual.transform);
                cart.name = "Cart"; cart.transform.localPosition = Vector3.zero; cart.transform.localRotation = Quaternion.Euler(0, fy, 0);
                foreach (var r in cart.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m.Palette;
                var wheels = new List<Transform>();
                foreach (var (x, z) in new[] { (-0.72f, -0.62f), (0.72f, -0.62f), (-0.72f, 0.62f), (0.72f, 0.62f) })
                {
                    var pivot = new GameObject("Wheel").transform; pivot.SetParent(visual.transform, false); pivot.localPosition = new Vector3(x, 0.3f, z);
                    var w = (GameObject)PrefabUtility.InstantiatePrefab(wheel, pivot); w.transform.localPosition = Vector3.zero; w.transform.localRotation = Quaternion.identity;
                    foreach (var r in w.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m.Palette;
                    wheels.Add(pivot);
                }
                // the driver, seated
                var driverRoot = new GameObject("Driver").transform; driverRoot.SetParent(visual.transform, false);
                driverRoot.localPosition = new Vector3(0, DriverHeight, DriverBack);
                var model = KenneyCharacters.AttachModel(KenneyCharacters.Model(seat.model), driverRoot, ctrl, 1.35f);
                Dress(model, seat, m);

                var dust = Loop("Dust", root.transform, m.Smoke, 0.5f, 0.9f, 0.5f, 1.0f, new Color(0.85f, 0.7f, 0.5f, 0.55f), 0f, 0.8f, -0.05f, 0.5f, 20);
                dust.transform.localPosition = new Vector3(0, 0.15f, -1.0f); dust.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var dm = dust.main; dm.playOnAwake = true;
                var trail = Loop("BoostTrail", root.transform, m.Star, 0.3f, 0.6f, 0.15f, 0.35f, new Color(1f, 0.85f, 0.3f), 0f, 1.5f, -0.1f, 0.4f, 25);
                trail.transform.localPosition = new Vector3(0, 0.6f, -1.1f); trail.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var tm2 = trail.main; tm2.playOnAwake = true;

                var anim = root.AddComponent<FighterAnimator>(); anim.Fighter = f; anim.VisualRoot = visual.transform; anim.Wheels = wheels.ToArray(); anim.Dust = dust; anim.BoostTrail = trail;
                anim.Animator = model.GetComponent<Animator>();
                root.AddComponent<Fusion.NetworkObject>();
                root.AddComponent<Fusion.NetworkCharacterController>();
                var nf = root.AddComponent<NetworkFighter>();
                nf.Visual = visual.transform;
                Save(root, PChar, root.name);
            }
        }

        public static float DriverHeight = 0.42f, DriverBack = -0.28f;

        /// <summary>Festival clothing pieces on the Kenney rig: a sash (saree pallu / angavastram) across the chest,
        /// jasmine in the hair, or a thundu (cotton towel) over the shoulder.</summary>
        static void Dress(GameObject model, (string model, string cart, string sash, bool jasmine, bool thundu) seat, Mats m)
        {
            var bones = model.GetComponentsInChildren<Transform>();
            Transform torso = bones.FirstOrDefault(t => t.name == "torso"), head = bones.FirstOrDefault(t => t.name == "head");
            float s = model.transform.lossyScale.y;
            GameObject Put(string name, Transform bone, Vector3 offset, float yaw, float scale)
            {
                if (bone == null) return null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/{name}.fbx"), bone);
                go.transform.position = bone.position + model.transform.rotation * offset;
                go.transform.rotation = model.transform.rotation * Quaternion.Euler(0, yaw + FrontYaw(), 0);
                go.transform.localScale = Vector3.one * scale / bone.lossyScale.x;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.sharedMaterial = m.Palette; r.shadowCastingMode = ShadowCastingMode.Off; }
                return go;
            }
            if (torso != null) Debug.Log($"[PV] {seat.model}: torso at {model.transform.InverseTransformPoint(torso.position)}, head at {(head != null ? model.transform.InverseTransformPoint(head.position) : Vector3.zero)}, scale {s:0.###}");
            if (seat.sash != null) Put("PV_Sash_" + seat.sash, torso, SashOffset, 0, 1.0f);
            if (seat.thundu) Put("PV_Thundu", torso, ThunduOffset, 0, 1.0f);
            if (seat.jasmine) Put("PV_Jasmine", head, JasmineOffset, 180, 1.1f);
        }
        public static Vector3 SashOffset = new(0f, 0.18f, 0.16f), ThunduOffset = new(-0.2f, 0.3f, 0.02f), JasmineOffset = new(0f, 0.45f, -0.22f);

        // ---------------------------------------------------------------- placement helpers
        static Transform _root;

        static GameObject Fit(string path, Vector3 at, float yaw, float scale, Transform parent, bool solid = true, Material mat = null, bool box = false)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) { Debug.LogWarning("[PV] missing " + path); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale; go.transform.position = Vector3.zero;
            if (mat != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => mat).ToArray();
            var b = Bounds(go);
            go.transform.position += new Vector3(at.x - b.center.x, at.y - b.min.y, at.z - b.center.z);
            if (solid)
            {
                if (box) { var bc = go.AddComponent<BoxCollider>(); var bb = Bounds(go); bc.center = go.transform.InverseTransformPoint(bb.center); bc.size = Div(bb.size, go.transform.lossyScale); }
                else foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { var mc = Add<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | (solid ? StaticEditorFlags.NavigationStatic : 0));
            return go;
        }
        static Vector3 Div(Vector3 a, Vector3 b) => new(a.x / b.x, a.y / b.y, a.z / b.z);
        /// <summary>Our Blender model placed with its front (Blender -Y) facing 'yaw' (0 = +z).</summary>
        static GameObject Our(string name, Vector3 at, float yaw, Mats m, Transform parent, bool solid = true, bool box = true, float scale = 1f)
        {
            string path = File.Exists($"{Env}/{name}.fbx") ? $"{Env}/{name}.fbx" : $"{Props}/{name}.fbx";
            return Fit(path, at, yaw + FrontYaw(), scale, parent, solid, m.Palette, box);
        }

        static float _frontYaw = float.NaN;
        /// <summary>Extra yaw so a model's front (Blender -Y) faces +z: measured once on the bullock cart (bullocks in front, cart behind).</summary>
        static float FrontYaw()
        {
            if (!float.IsNaN(_frontYaw)) return _frontYaw;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/PV_BullockCart.fbx"));
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _frontYaw = Bounds(go).center.z > 0 ? 180f : 0f;
            Object.DestroyImmediate(go);
            Debug.Log($"[PV] Blender front correction: {_frontYaw} deg");
            return _frontYaw;
        }
        static GameObject Kit(string folder, string name, Vector3 at, float yaw, float scale, Transform parent, bool solid = true, bool box = true)
            => Fit($"{folder}/{name}.fbx", at, yaw, scale, parent, solid, null, box);

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static GameObject Box(string name, Vector3 min, Vector3 max, Material mat, Transform parent, bool visible = true, int layer = 0)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (min + max) * 0.5f; go.transform.localScale = max - min;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.enabled = visible;
            go.layer = layer;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
            return go;
        }

        static void Ramp(string name, Vector3 from, Vector3 to, float width, Transform parent)
        {
            Vector3 d = to - from; float len = d.magnitude;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (from + to) * 0.5f - Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            go.transform.localScale = new Vector3(width, 0.3f, len + 0.2f);
            go.GetComponent<MeshRenderer>().enabled = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.NavigationStatic);
        }


        static Transform Group(string name, Transform parent = null) { var t = new GameObject(name).transform; t.SetParent(parent != null ? parent : _root, false); return t; }

        static ParticleSystem Loop(string name, Transform parent, Material mat, float life0, float life1, float size0, float size1, Color c, float rate, float speed, float gravity, float radius, float angle)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1); main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startSpeed = speed; main.startColor = c; main.gravityModifier = gravity; main.maxParticles = 120;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = angle; sh.radius = radius;
            var col = ps.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = gr;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
            return ps;
        }

        /// <summary>Is this spot clear of the road (by 'margin' metres beyond the edge), the pond, the canal and the square?</summary>
        static bool Clear(Vector3 p, float margin)
        {
            TrackLayout.NearestGlobal(p, out float lat);
            float u = TrackLayout.NearestGlobal(p, out lat);
            var c = TrackLayout.Point(u);
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(c.x, c.z)) < TrackLayout.RoadHalfWidth + margin) return false;
            for (float k = 0; k < 1; k += 0.004f) { var q = TrackLayout.Point(k); if ((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) < (TrackLayout.RoadHalfWidth + margin) * (TrackLayout.RoadHalfWidth + margin)) return false; }
            if (Vector2.Distance(new Vector2(p.x, p.z), TrackLayout.PondCentre) < TrackLayout.PondRadius + 3f) return false;
            if (TrackLayout.CanalDistance(p.x, p.z) < TrackLayout.CanalHalfWidth + 3f) return false;
            if (p.x > -20 && p.x < 26 && p.z < -50 && p.z > -72) return false;   // festival square
            return true;
        }

        static float YawToward(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d).eulerAngles.y; }

        // ---------------------------------------------------------------- the village
        static void BuildVillage(Mats m)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArenaScene));
            foreach (var old in new[] { "Assets/Scenes/GameMaps/SplashLagoon.unity", "Assets/Scenes/GameMaps/SplashLagoon_NavMesh.asset" }) AssetDatabase.DeleteAsset(old);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ArenaScene);

            // Thai Pongal morning: low golden sun, warm haze
            var sun = Object.FindAnyObjectByType<Light>();
            sun.transform.rotation = Quaternion.Euler(38, -60, 0);
            sun.color = Hex("FFE2B0"); sun.intensity = 1.25f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.6f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("B5D3EE"); RenderSettings.ambientEquatorColor = Hex("F0D9B5"); RenderSettings.ambientGroundColor = Hex("8E7B5A");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Hex("E6E9DE");
            RenderSettings.fogStartDistance = 90; RenderSettings.fogEndDistance = 260;
            var sky = ShaderMat("PV_Sky", Shader.Find("Skybox/Procedural"), s =>
            {
                s.SetColor("_SkyTint", Hex("6AA8E8")); s.SetFloat("_AtmosphereThickness", 0.8f); s.SetFloat("_Exposure", 1.2f);
                s.SetColor("_GroundColor", Hex("CFE3F0")); s.SetFloat("_SunSize", 0.05f);
            });
            RenderSettings.skybox = sky; RenderSettings.sun = sun;
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.Skybox; cam.fieldOfView = 58; cam.farClipPlane = 220;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var follow = cam.gameObject.AddComponent<FollowCamera>();
            var g0 = TrackLayout.GridPosition(5, out var r0); follow.SnapTo(g0, r0 * Vector3.forward);
            BuildPost();

            _root = new GameObject("Village").transform;
            BuildGround(m);
            BuildRoad(m);
            BuildWater(m);
            BuildMud(m);
            BuildArches(m);
            BuildSquare(m, out Vector3 stagePoint);
            BuildHouses(m);
            BuildMarket(m);
            BuildFields(m);

            // the decorated bullock cart (posed from network time by BullockCartView)
            var bull = Our("PV_BullockCart", TrackLayout.BullockA, 0, m, _root, false);
            bull.name = "BullockCart";
            foreach (var t in bull.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            var holder = new GameObject("BullockCartMover"); holder.transform.SetParent(_root, false); holder.transform.position = TrackLayout.BullockA;
            bull.transform.SetParent(holder.transform, true);
            bull.transform.localPosition = new Vector3(bull.transform.localPosition.x, 0, bull.transform.localPosition.z);
            holder.AddComponent<BullockCartView>();

            // sugarcane pickups
            var pickups = Group("Sugarcane");
            var views = new GameObject[TrackLayout.PickupCount];
            for (int i = 0; i < views.Length; i++)
            {
                var v = Our("PV_SugarcanePickup", TrackLayout.Pickup(i), 0, m, pickups, false, true, 1.3f);
                foreach (var t in v.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                var holderP = new GameObject("Pickup" + i); holderP.transform.SetParent(pickups, false); holderP.transform.position = TrackLayout.Pickup(i);
                v.transform.SetParent(holderP.transform, true);
                views[i] = holderP;
            }

            // boundary: the world ends past the fields
            var walls = Group("Boundary");
            foreach (var (a, b) in new[] { (new Vector3(-108, -3, -102), new Vector3(108, 6, -100)), (new Vector3(-108, -3, 100), new Vector3(108, 6, 102)), (new Vector3(-110, -3, -102), new Vector3(-108, 6, 102)), (new Vector3(108, -3, -102), new Vector3(110, 6, 102)) })
                Box("Wall", a, b, m.Stone, walls, false);

            // ---- systems
            var sys = new GameObject("Systems");
            sys.AddComponent<Fusion.NetworkObject>();
            var match = sys.AddComponent<MatchManager>();
            match.SeatPrefabs = Enumerable.Range(0, Seats.Length).Select(i => AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Racer{i}_{Seats[i].cart}.prefab")).ToArray();
            match.PickupViews = views;
            sys.AddComponent<ArenaSync>();
            var vfx = sys.AddComponent<VfxLibrary>(); vfx.StarMaterial = m.Star; vfx.SmokeMaterial = m.Smoke; vfx.SparkMaterial = m.Spark; vfx.RingMaterial = m.Ring; vfx.StagePoint = stagePoint;
            sys.AddComponent<Hud>();

            Debug.Log($"[PV] Track: {TrackLayout.Length:0} m per lap, bridge at u={TrackLayout.BridgeU:0.000}, mud at u={TrackLayout.MudU:0.000}");
            EditorSceneManager.SaveScene(scene, ArenaScene);
            BuildMenuScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuScene, true), new EditorBuildSettingsScene(ArenaScene, true) };
            Fusion.Editor.NetworkProjectConfigUtilities.RebuildPrefabTable();
        }

        // ---- ground: heightfield (pond basin, canal channel); grass, ploughed fields and the packed-earth square
        static void BuildGround(Mats m)
        {
            float x0 = -110, x1 = 110, z0 = -102, z1 = 102, step = 1.5f;
            int nx = Mathf.RoundToInt((x1 - x0) / step) + 1, nz = Mathf.RoundToInt((z1 - z0) / step) + 1;
            var verts = new Vector3[nx * nz]; var uvs = new Vector2[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                float x = x0 + i * step, z = z0 + j * step;
                verts[j * nx + i] = new Vector3(x, TrackLayout.GroundHeight(x, z) - 0.02f, z);
                uvs[j * nx + i] = new Vector2(x, z) * 0.12f;
            }
            var subs = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() }; // grass, soil, square, stone (pond/canal banks)
            for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                Vector3 mid = (verts[a] + verts[d]) * 0.5f;
                int s = 0;
                if (mid.y < -0.25f) s = 3;
                else if (InField(mid.x, mid.z)) s = 1;
                else if (mid.x > -24 && mid.x < 30 && mid.z < -38 && mid.z > -74) s = 2;
                subs[s].AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "PV_Ground", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts; mesh.uv = uvs; mesh.subMeshCount = 4;
            for (int k = 0; k < 4; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            SaveMesh(mesh, "PV_Ground");
            var go = new GameObject("Ground"); go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { m.Grass, m.Soil, m.Square, m.Bank };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static readonly Rect[] Fields = { new(56, -40, 30, 75), new(28, -30, 10, 22), new(-30, -26, 22, 20), new(-14, 6, 28, 22), new(-90, -40, 26, 50) };
        static bool InField(float x, float z) { foreach (var f in Fields) if (f.Contains(new Vector2(x, z))) return true; return false; }

        static void SaveMesh(Mesh mesh, string name)
        {
            string path = $"{Env}/{name}.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
        }

        // ---- the road: swept along the track, with grassy shoulders; on the bridge, stone sides and painted rails
        static void BuildRoad(Mats m)
        {
            int n = 900; float[] across = { -1.18f, -1f, -0.5f, 0f, 0.5f, 1f, 1.18f };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n; var p = TrackLayout.Point(u); var r = TrackLayout.Right(u);
                for (int k = 0; k < across.Length; k++)
                {
                    float a = across[k], edgeDrop = Mathf.Abs(a) > 1.01f ? 0.12f : 0f;
                    var q = p + r * a * TrackLayout.RoadHalfWidth;
                    float ground = TrackLayout.GroundHeight(q.x, q.z);
                    float y = Mathf.Max(p.y, ground) + 0.05f - edgeDrop;
                    v.Add(new Vector3(q.x, y, q.z));
                    uv.Add(new Vector2((a / 1.18f) * 0.5f + 0.5f, u * TrackLayout.Length / 9f));
                }
                if (i < n)
                    for (int k = 0; k < across.Length - 1; k++)
                    {
                        int a0 = i * across.Length + k, b0 = a0 + across.Length;
                        t.AddRange(new[] { a0, b0, a0 + 1, a0 + 1, b0, b0 + 1 });
                    }
            }
            var mesh = new Mesh { name = "PV_Road", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            SaveMesh(mesh, "PV_Road");
            var go = new GameObject("Road"); go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m.Road;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;

            // bridge: stone sides under the deck and painted rails along both edges
            var br = Group("Bridge");
            float du = 4f / TrackLayout.Length;
            for (float u = TrackLayout.BridgeU - TrackLayout.BridgeHalfLength; u < TrackLayout.BridgeU + TrackLayout.BridgeHalfLength; u += du)
            {
                var p = TrackLayout.Point(u + du / 2); var tan = TrackLayout.Tangent(u + du / 2); var r = TrackLayout.Right(u + du / 2);
                foreach (var side in new[] { -1f, 1f })
                {
                    var rail = Our("PV_BridgeRail", p + r * side * (TrackLayout.RoadHalfWidth + 0.15f) + Vector3.up * 0.05f, 0, m, br, true, true);
                    rail.transform.rotation = Quaternion.LookRotation(r);
                    rail.transform.position = p + r * side * (TrackLayout.RoadHalfWidth + 0.15f) + Vector3.up * 0.05f;
                }
                var deck = GameObject.CreatePrimitive(PrimitiveType.Cube); deck.name = "Deck"; deck.transform.SetParent(br, false);
                deck.transform.SetPositionAndRotation(p + Vector3.down * 1.05f, Quaternion.LookRotation(tan));
                deck.transform.localScale = new Vector3(TrackLayout.RoadHalfWidth * 2 + 0.6f, 1.8f, du * TrackLayout.Length + 0.1f);
                deck.GetComponent<MeshRenderer>().sharedMaterial = m.Stone; Object.DestroyImmediate(deck.GetComponent<Collider>());
            }

            // start/finish line: a white rice-flour line across the road
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube); line.name = "StartLine"; line.transform.SetParent(_root, false);
            line.transform.SetPositionAndRotation(TrackLayout.Point(0) + Vector3.up * 0.07f, Quaternion.LookRotation(TrackLayout.Tangent(0)));
            line.transform.localScale = new Vector3(TrackLayout.RoadHalfWidth * 2, 0.02f, 0.5f);
            line.GetComponent<MeshRenderer>().sharedMaterial = LitMat("PV_White", Shader.Find("Universal Render Pipeline/Lit"), Hex("F7F4EC"), null, 0.1f);
            Object.DestroyImmediate(line.GetComponent<Collider>());
        }

        // ---- mud by the pond: dark wet patches on the inner half of the road where the rules slow you down
        static void BuildMud(Mats m)
        {
            var g = Group("Mud");
            var mat = LitMat("PV_Mud", Shader.Find("Universal Render Pipeline/Lit"), Hex("6B4528"), null, 0.65f);
            var rnd = new System.Random(3);
            for (float u = TrackLayout.MudU - TrackLayout.MudHalfU; u < TrackLayout.MudU + TrackLayout.MudHalfU; u += 2.2f / TrackLayout.Length)
            {
                var p = TrackLayout.Point(u) + TrackLayout.Right(u) * (-2.2f + (float)rnd.NextDouble() * 1.4f);
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder); c.name = "Puddle"; Object.DestroyImmediate(c.GetComponent<Collider>());
                c.transform.SetParent(g, false);
                c.transform.SetPositionAndRotation(p + Vector3.up * 0.07f, Quaternion.Euler(0, (float)rnd.NextDouble() * 180, 0));
                c.transform.localScale = new Vector3(2.4f + (float)rnd.NextDouble() * 1.4f, 0.005f, 1.6f + (float)rnd.NextDouble());
                var r = c.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ---- water: the pond (kulam) with stone steps and lotus, and the canal
        static void BuildWater(Mats m)
        {
            // pond disc
            var pv = new List<Vector3>(); var pc = new List<Color>(); var pt = new List<int>();
            int seg = 48, rings = 8;
            pv.Add(new Vector3(TrackLayout.PondCentre.x, TrackLayout.PondWaterY, TrackLayout.PondCentre.y)); pc.Add(Color.white);
            for (int r = 1; r <= rings; r++) for (int k = 0; k < seg; k++)
            {
                float a = k / (float)seg * Mathf.PI * 2, rr = r / (float)rings * (TrackLayout.PondRadius + 0.8f);
                float x = TrackLayout.PondCentre.x + Mathf.Cos(a) * rr, z = TrackLayout.PondCentre.y + Mathf.Sin(a) * rr;
                pv.Add(new Vector3(x, TrackLayout.PondWaterY, z)); pc.Add(new Color(1, 1, 1, Mathf.Clamp01((TrackLayout.PondWaterY - TrackLayout.GroundHeight(x, z)) / 0.6f)));
            }
            for (int k = 0; k < seg; k++) pt.AddRange(new[] { 0, 1 + (k + 1) % seg, 1 + k });
            for (int r = 1; r < rings; r++) for (int k = 0; k < seg; k++)
            {
                int a = 1 + (r - 1) * seg + k, b = 1 + (r - 1) * seg + (k + 1) % seg;
                pt.AddRange(new[] { a, b, a + seg, b, b + seg, a + seg });
            }
            WaterMesh("PV_PondWater", pv, pc, pt, m);
            // canal strip
            var cv = new List<Vector3>(); var cc = new List<Color>(); var ct = new List<int>();
            int cn = 40;
            Vector2 dir = (TrackLayout.CanalB - TrackLayout.CanalA).normalized, side = new(dir.y, -dir.x);
            for (int i = 0; i <= cn; i++)
            {
                Vector2 p = Vector2.Lerp(TrackLayout.CanalA, TrackLayout.CanalB, i / (float)cn);
                for (int k = 0; k < 3; k++)
                {
                    float o = (k - 1) * (TrackLayout.CanalHalfWidth + 0.8f); var q = p + side * o;
                    cv.Add(new Vector3(q.x, TrackLayout.CanalWaterY, q.y)); cc.Add(new Color(1, 1, 1, k == 1 ? 1 : 0));
                }
                if (i < cn) for (int k = 0; k < 2; k++) { int a = i * 3 + k, b = a + 3; ct.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 }); }
            }
            WaterMesh("PV_CanalWater", cv, cc, ct, m);

            var pond = Group("Pond");
            // stone steps down to the water on the north side
            Vector3 stepsAt = new(TrackLayout.PondCentre.x - 2f, 0, TrackLayout.PondCentre.y + TrackLayout.PondRadius + 0.5f);
            Our("PV_PondSteps", stepsAt + Vector3.down * 1.4f, 180, m, pond, false);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.7f + 0.4f, rr = TrackLayout.PondRadius * 0.55f;
                var lot = Our("PV_Lotus", new Vector3(TrackLayout.PondCentre.x + Mathf.Cos(a) * rr, TrackLayout.PondWaterY + 0.01f, TrackLayout.PondCentre.y + Mathf.Sin(a) * rr), a * 50, m, pond, false, true, 1.2f);
                foreach (var t in lot.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            }
        }

        static void WaterMesh(string name, List<Vector3> v, List<Color> c, List<int> t, Mats m)
        {
            var mesh = new Mesh { name = name }; mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            SaveMesh(mesh, name);
            var go = new GameObject(name) { layer = 2 }; go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m.Water; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- festival entrance (start/finish) and the thoranam checkpoint arches
        static void BuildArches(Mats m)
        {
            var g = Group("Arches");
            for (int i = 0; i < TrackLayout.Checkpoints; i++)
            {
                float u = TrackLayout.CheckpointU(i);
                var p = TrackLayout.Point(u); var tan = TrackLayout.Tangent(u);
                var arch = Our(i == 0 ? "PV_EntranceArch" : "PV_CheckpointArch", p, 0, m, g, false);
                arch.transform.rotation = Quaternion.LookRotation(tan) * Quaternion.Euler(0, FrontYaw(), 0);
                var b = Bounds(arch); arch.transform.position += new Vector3(p.x - b.center.x, p.y - b.min.y, p.z - b.center.z);
                // colliders only on the posts (the road between them is open)
                var r = TrackLayout.Right(u);
                foreach (var s in new[] { -1f, 1f })
                {
                    var post = new GameObject("Post"); post.transform.SetParent(arch.transform, true);
                    post.transform.position = p + r * s * (i == 0 ? 6.0f : 5.2f) + Vector3.up * 1.5f;
                    var bc = post.AddComponent<BoxCollider>(); bc.size = new Vector3(1.0f, 3f, 1.0f) / arch.transform.lossyScale.x;
                }
            }
        }

        // ---- festival square: the stage, boiling pongal pots on hearths, sugarcane, a big coloured kolam, bunting
        static void BuildSquare(Mats m, out Vector3 stagePoint)
        {
            var g = Group("FestivalSquare");
            var road = TrackLayout.Point(0.02f);
            Vector3 stage = new(2f, 0, -64f);
            stagePoint = stage + Vector3.up * 2f;
            Our("PV_Stage", stage, YawToward(stage, road), m, g, true, true);
            // a row of families' pongal pots on three-stone hearths with sugarcane tied either side
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = new(-10f + i * 5f, 0, -54.5f);
                Our("PV_Hearth", at, 0, m, g, false);
                var pot = Our(i % 2 == 0 ? "PV_PongalPotBoiling" : "PV_PongalPot", at + Vector3.up * 0.22f, i * 40, m, g, false, true, 1.3f);
                Our("PV_SugarcaneBundle", at + new Vector3(-0.9f, 0, 0.3f), 0, m, g, false);
                Our("PV_SugarcaneBundle", at + new Vector3(0.9f, 0, 0.3f), 60, m, g, false);
                Kolam(at + new Vector3(0, 0, 1.6f), 1.8f, i % 3, m, g);
                var steam = Loop("Steam", g, m.Smoke, 1.5f, 2.5f, 0.4f, 0.9f, new Color(1, 1, 1, 0.35f), 5f, 0.6f, -0.05f, 0.15f, 8);
                steam.transform.position = at + Vector3.up * 1.3f; steam.transform.rotation = Quaternion.Euler(-90, 0, 0);
                var sm = steam.main; sm.playOnAwake = true;
            }
            Kolam(new Vector3(2f, 0, -59.5f), 5.5f, 2, m, g);
            foreach (var x in new[] { -16f, 20f }) Our("PV_BananaPlant", new Vector3(x, 0, -60f), 0, m, g, false, true, 1.2f);
            for (int i = 0; i < 4; i++)
            {
                var a = new Vector3(-14f + i * 9f, 0, -51.5f);
                Our("PV_LampPost", a, 0, m, g, false);
                if (i < 3) { var bunt = Our(i % 2 == 0 ? "PV_Bunting_A" : "PV_Bunting_B", a + new Vector3(4.5f, 2.7f, 0), 0, m, g, false, true, 0.9f); }
            }
            foreach (var x in new[] { -20f, 24f }) Our("PV_Haystack", new Vector3(x, 0, -68f), 0, m, g, true, true);
        }

        static void Kolam(Vector3 at, float size, int idx, Mats m, Transform parent)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Kolam"; Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(new Vector3(at.x, TrackLayout.GroundHeight(at.x, at.z) + 0.025f, at.z), Quaternion.Euler(90, 45, 0));
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m.Kolam[idx % m.Kolam.Length]; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- houses along the village street and the bends, each facing the road with a kolam at the doorstep
        static void BuildHouses(Mats m)
        {
            var g = Group("Houses");
            string[] kinds = { "PV_HouseThatch_A", "PV_HouseTiled_A", "PV_HouseThatch_B", "PV_HouseTiled_B", "PV_HouseTiled_C" };
            var rnd = new System.Random(21);
            int n = 0;
            foreach (var (from, to) in new[] { (0.66f, 0.97f), (0.04f, 0.22f), (0.44f, 0.53f), (0.6f, 0.66f) })
                for (float u = from; u < to; u += 12f / TrackLayout.Length)
                    foreach (var (side, dist) in new[] { (-1f, 7.5f), (1f, 7.5f), (-1f, 20f), (1f, 20f) })
                    {
                        if (dist > 10f && rnd.NextDouble() < 0.4) continue;
                        var p = TrackLayout.Point(u) + TrackLayout.Right(u) * side * (TrackLayout.RoadHalfWidth + dist);
                        p.y = 0;
                        if (!Clear(p, 5.5f) || rnd.NextDouble() < 0.15) continue;
                        var road = TrackLayout.Point(u); road.y = 0;
                        float yaw = YawToward(p, road);
                        Our(kinds[rnd.Next(kinds.Length)], p, yaw, m, g, true, true);
                        var front = (road - p).normalized;
                        Kolam(p + front * 3.6f, 1.6f, rnd.Next(3), m, g);
                        if (rnd.NextDouble() < 0.5) Our("PV_SugarcaneBundle", p + front * 2.8f + Vector3.Cross(Vector3.up, front) * 2.6f, rnd.Next(360), m, g, false);
                        if (rnd.NextDouble() < 0.3) Our("PV_PongalPot", p + front * 3.0f - Vector3.Cross(Vector3.up, front) * 2.4f, rnd.Next(360), m, g, false);
                        n++;
                    }
            Debug.Log($"[PV] Houses: {n}");
        }

        // ---- market street (north): stalls both sides, bunting overhead, lamp posts
        static void BuildMarket(Mats m)
        {
            var g = Group("Market");
            var rnd = new System.Random(5);
            for (float u = 0.52f; u < 0.62f; u += 9f / TrackLayout.Length)
                foreach (var side in new[] { -1f, 1f })
                {
                    var p = TrackLayout.Point(u) + TrackLayout.Right(u) * side * (TrackLayout.RoadHalfWidth + 2.8f); p.y = 0;
                    if (!Clear(p, 1.8f)) continue;
                    var road = TrackLayout.Point(u); road.y = 0;
                    Our(rnd.NextDouble() < 0.5 ? "PV_MarketStall_A" : "PV_MarketStall_B", p, YawToward(p, road), m, g, true, true);
                }
            for (float u = 0.53f; u < 0.62f; u += 14f / TrackLayout.Length)
            {
                var p = TrackLayout.Point(u); var r = TrackLayout.Right(u);
                foreach (var side in new[] { -1f, 1f }) Our("PV_LampPost", p + r * side * (TrackLayout.RoadHalfWidth + 0.8f), 0, m, g, false);
                var b = Our(rnd.NextDouble() < 0.5 ? "PV_Bunting_A" : "PV_Bunting_B", p + Vector3.up * 2.7f, 0, m, g, false);
                b.transform.rotation = Quaternion.LookRotation(TrackLayout.Tangent(u)) * Quaternion.Euler(0, FrontYaw(), 0);
                b.transform.position = p + Vector3.up * 2.9f;
            }
        }

        // ---- fields and trees: sugarcane blocks, banana groves, coconut palms, haystacks, fences, rocks
        static void BuildFields(Mats m)
        {
            var g = Group("Countryside");
            var rnd = new System.Random(8);
            foreach (var f in Fields)
                for (float x = f.xMin + 2.5f; x < f.xMax - 2f; x += 4.6f)
                    for (float z = f.yMin + 2f; z < f.yMax - 1.5f; z += 3.6f)
                    {
                        var p = new Vector3(x, 0, z);
                        if (!Clear(p, 2.5f)) continue;
                        Our("PV_CaneField", p, rnd.Next(4) * 90, m, g, false);
                    }
            string[] palms = { "tree_palm", "tree_palmBend", "tree_palmTall", "tree_palmDetailedShort", "tree_palmDetailedTall", "tree_palmShort" };
            int trees = 0;
            for (int i = 0; i < 400 && trees < 120; i++)
            {
                var p = new Vector3((float)rnd.NextDouble() * 200 - 100, 0, (float)rnd.NextDouble() * 190 - 95);
                if (InField(p.x, p.z) || !Clear(p, 3.5f)) continue;
                double k = rnd.NextDouble();
                if (k < 0.5) Kit(Nature, palms[rnd.Next(palms.Length)], p, (float)rnd.NextDouble() * 360, 3.4f, g, false);
                else if (k < 0.8) Our("PV_BananaPlant", p, (float)rnd.NextDouble() * 360, m, g, false, true, 1f + (float)rnd.NextDouble() * 0.3f);
                else if (k < 0.88) Our("PV_Haystack", p, 0, m, g, true, true);
                else if (k < 0.95) Kit(Survival, rnd.Next(2) == 0 ? "rock-a" : "rock-b", p, (float)rnd.NextDouble() * 360, 2.2f, g, true, true);
                else Kit(Nature, "plant_bushLarge", p, (float)rnd.NextDouble() * 360, 2.4f, g, false);
                trees++;
            }
            // palms ring the pond
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2 + 0.3f, rr = TrackLayout.PondRadius + 2.2f;
                var p = new Vector3(TrackLayout.PondCentre.x + Mathf.Cos(a) * rr, 0, TrackLayout.PondCentre.y + Mathf.Sin(a) * rr);
                if (!Clear(p + (p - new Vector3(TrackLayout.PondCentre.x, 0, TrackLayout.PondCentre.y)).normalized * 4f, 1f)) continue;
                Kit(Nature, palms[i % palms.Length], p, i * 60, 3.4f, g, false);
            }
        }

        static void BuildPost()
        {
            const string path = "Assets/Settings/PV_SunnyVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.35f); bloom.scatter.Override(0.6f); bloom.highQualityFiltering.Override(false);
            if (!profile.TryGet<Tonemapping>(out var tm)) tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(16f); ca.contrast.Override(8f); ca.postExposure.Override(-0.05f); ca.colorFilter.Override(new Color(1f, 0.97f, 0.9f));
            if (!profile.TryGet<Vignette>(out var vg)) vg = profile.Add<Vignette>(true);
            vg.intensity.Override(0.18f); vg.color.Override(Hex("3A1E10"));
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("Morning (Bloom, Colour)").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;
        }



        static void BuildMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("E8892B");
            new GameObject("Menu").AddComponent<MenuUI>();
            EditorSceneManager.SaveScene(scene, MenuScene);
        }

        // ---------------------------------------------------------------- audio
        static void BuildAudioBank()
        {
            const string path = "Assets/Resources/PV_AudioBank.asset";
            Directory.CreateDirectory("Assets/Resources");
            var bank = AssetDatabase.LoadAssetAtPath<PongalRush.Audio.AudioBank>(path);
            if (bank == null) { bank = ScriptableObject.CreateInstance<PongalRush.Audio.AudioBank>(); AssetDatabase.CreateAsset(bank, path); }
            AudioClip A(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{n}.wav");
            bank.Rumble = A("SFX/PV_Rumble"); bank.Boost = A("SFX/PV_Boost"); bank.Pickup = A("SFX/PV_Pickup"); bank.Bump = A("SFX/PV_Bump");
            bank.Hop = A("SFX/PV_Hop"); bank.Checkpoint = A("SFX/PV_Checkpoint"); bank.Lap = A("SFX/PV_Lap"); bank.Splash = A("SFX/PV_Splash");
            bank.CartBells = A("SFX/PV_CartBells"); bank.Cheer = A("SFX/PV_Cheer"); bank.Ambience = A("SFX/PV_Ambience");
            bank.Count = A("SFX/PV_Count"); bank.Go = A("SFX/PV_Go"); bank.Victory = A("SFX/PV_Victory"); bank.Defeat = A("SFX/PV_Defeat"); bank.Click = A("SFX/PV_Click");
            bank.MenuMusic = A("Music/PV_Menu"); bank.BattleMusic = A("Music/PV_Battle");
            int missing = new Object[] { bank.Rumble, bank.Boost, bank.Pickup, bank.Bump, bank.Hop, bank.Checkpoint, bank.Lap, bank.Splash, bank.CartBells, bank.Cheer,
                bank.Ambience, bank.Count, bank.Go, bank.Victory, bank.Defeat, bank.Click, bank.MenuMusic, bank.BattleMusic }.Count(o => o == null);
            if (missing > 0) Debug.LogWarning($"[PV] Audio bank: {missing} clip(s) missing — run Audio/generate_audio.py");
            EditorUtility.SetDirty(bank);
        }

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    }
}
