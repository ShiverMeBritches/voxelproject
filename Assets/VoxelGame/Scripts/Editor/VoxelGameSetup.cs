using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VoxelGame.Engine;
using VoxelGame.Gameplay;

namespace VoxelGame.EditorTools
{
    /// <summary>
    /// One-click project bootstrap. "Create Default Assets" makes the block database, atlas preview, materials,
    /// the terrain material and the starfield. "Setup Scene" builds the space scene: sun, stars, post-processing,
    /// SSAO, the demo universe of planets, the mothership and the player.
    /// </summary>
    public static class VoxelGameSetup
    {
        private const string ResourcesDir = "Assets/VoxelGame/Resources";
        private const string DatabasePath = ResourcesDir + "/BlockDatabase.asset";
        private const string AtlasPath = ResourcesDir + "/VoxelAtlas.png";
        private const string MaterialPath = ResourcesDir + "/VoxelMaterial.mat";
        private const string EmissivePath = ResourcesDir + "/VoxelEmissiveMaterial.mat";
        private const string TerrainMaterialPath = ResourcesDir + "/VoxelTerrainMaterial.mat";
        private const string StarfieldPath = ResourcesDir + "/Starfield.cubemap";
        private const string SkyMaterialPath = ResourcesDir + "/SpaceSky.mat";
        private const string ScenePath = "Assets/Scenes/VoxelUniverse.unity";
        private const string VolumeProfilePath = "Assets/Settings/VoxelSpaceProfile.asset";

        [MenuItem("Voxel Game/1. Create Default Assets")]
        public static void CreateDefaultAssets()
        {
            Directory.CreateDirectory(ResourcesDir);

            var db = AssetDatabase.LoadAssetAtPath<BlockDatabase>(DatabasePath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<BlockDatabase>();
                db.ResetToDefaults();
                AssetDatabase.CreateAsset(db, DatabasePath);
            }
            BakeAtlas(db);
            var atlasTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);

            var mat = GetOrCreateMaterial(MaterialPath, "Universal Render Pipeline/Lit");
            mat.SetFloat("_Smoothness", 0.1f); mat.SetFloat("_Metallic", 0f);
            mat.SetTexture("_BaseMap", atlasTex); mat.mainTexture = atlasTex;
            EditorUtility.SetDirty(mat);

            var emissive = GetOrCreateMaterial(EmissivePath, "Universal Render Pipeline/Lit");
            emissive.SetFloat("_Smoothness", 0.1f); emissive.SetFloat("_Metallic", 0f);
            emissive.SetTexture("_BaseMap", atlasTex); emissive.mainTexture = atlasTex;
            emissive.SetTexture("_EmissionMap", atlasTex);
            emissive.SetColor("_EmissionColor", Color.white * 2.5f);
            emissive.EnableKeyword("_EMISSION");
            emissive.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(emissive);

            var terrainShader = Shader.Find("VoxelGame/Terrain");
            if (terrainShader == null) Debug.LogWarning("VoxelGame/Terrain shader not found (compile error?). Terrain will use the flat fallback.");
            else
            {
                var terrain = GetOrCreateMaterial(TerrainMaterialPath, "VoxelGame/Terrain");
                terrain.shader = terrainShader;
                terrain.SetFloat("_Tiling", 0.5f);
                terrain.SetFloat("_NormalStrength", 1f);
                terrain.SetFloat("_Smoothness", 0.12f);
                terrain.SetFloat("_AOStrength", 0.9f);
                terrain.SetFloat("_EmissiveStrength", 1.1f);
                EditorUtility.SetDirty(terrain);
            }

            var stars = AssetDatabase.LoadAssetAtPath<Cubemap>(StarfieldPath);
            if (stars == null)
            {
                stars = StarfieldGenerator.Build(512, 42);
                AssetDatabase.CreateAsset(stars, StarfieldPath);
            }
            var sky = GetOrCreateMaterial(SkyMaterialPath, "Skybox/Cubemap");
            sky.SetTexture("_Tex", stars);
            sky.SetFloat("_Exposure", 1.0f);
            EditorUtility.SetDirty(sky);

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            Debug.Log("Voxel Game: default assets ready in " + ResourcesDir);
        }

        private static Material GetOrCreateMaterial(string path, string shaderName)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        [MenuItem("Voxel Game/Rebake Atlas Preview")]
        public static void RebakeAtlas()
        {
            var db = AssetDatabase.LoadAssetAtPath<BlockDatabase>(DatabasePath);
            if (db == null) { Debug.LogWarning("Run 'Create Default Assets' first."); return; }
            BakeAtlas(db);
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Voxel Game/Reset Block Database To Defaults")]
        public static void ResetDatabase()
        {
            if (!EditorUtility.DisplayDialog("Reset Block Database", "Replace all blocks, tools, weapons, machines and recipes with the built-in defaults?", "Reset", "Cancel")) return;
            ResetDatabaseSilent();
        }

        public static void ResetDatabaseSilent()
        {
            var db = AssetDatabase.LoadAssetAtPath<BlockDatabase>(DatabasePath);
            if (db == null) { CreateDefaultAssets(); return; }
            Undo.RecordObject(db, "Reset Block Database");
            db.ResetToDefaults();
            BakeAtlas(db);
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            Debug.Log("Voxel Game: block database reset to defaults.");
        }

        private static void BakeAtlas(BlockDatabase db)
        {
            var tex = TextureAtlasGenerator.Build(db);
            File.WriteAllBytes(AtlasPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(AtlasPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }
        }

        /// <summary>
        /// Forward+ everywhere. The "PC" assets get per-pixel shadowed additional lights, long shadows and SSAO;
        /// the "Mobile" assets become the Low graphics preset (no extra shadows, no SSAO, small shadow map).
        /// </summary>
        [MenuItem("Voxel Game/Configure URP (Forward+, shadows, SSAO)")]
        public static void ConfigurePipeline()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                var so = new SerializedObject(data);
                SetInt(so, "m_RenderingMode", (int)RenderingMode.ForwardPlus);
                so.ApplyModifiedPropertiesWithoutUndo();
                if (!path.Contains("Mobile")) EnsureSsao(data);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                bool low = path.Contains("Mobile");
                var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>(path));
                SetInt(so, "m_AdditionalLightsRenderingMode", 1);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
                SetBool(so, "m_AdditionalLightShadowsSupported", !low);
                SetInt(so, "m_AdditionalLightsShadowmapResolution", low ? 512 : 2048);
                SetBool(so, "m_SoftShadowsSupported", !low);
                SetBool(so, "m_SupportsHDR", true);
                SetInt(so, "m_MainLightShadowmapResolution", low ? 1024 : 4096);
                SetInt(so, "m_ShadowCascadeCount", low ? 1 : 4);
                SetFloat(so, "m_ShadowDistance", low ? 45f : 160f);
                SetBool(so, "m_RequireDepthTexture", !low);
                SetBool(so, "m_RequireOpaqueTexture", false);
                SetFloat(so, "m_RenderScale", low ? 0.8f : 1f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++) if (names[i] == "PC") QualitySettings.SetQualityLevel(i, true);
            AssetDatabase.SaveAssets();
            Debug.Log("Voxel Game: URP configured (Forward+, shadowed point lights, SSAO).");
        }

        private static void EnsureSsao(UniversalRendererData data)
        {
            foreach (var f in data.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) return;
            var feature = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            feature.name = "ScreenSpaceAmbientOcclusion";
            var fso = new SerializedObject(feature);
            SetFloat(fso, "m_Settings.Intensity", 1.6f);
            SetFloat(fso, "m_Settings.Radius", 0.35f);
            SetFloat(fso, "m_Settings.DirectLightingStrength", 0.4f);
            SetInt(fso, "m_Settings.Source", 0);        // depth normals
            SetBool(fso, "m_Settings.Downsample", true);
            SetBool(fso, "m_Settings.AfterOpaque", false);
            fso.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.AddObjectToAsset(feature, data);
            var so = new SerializedObject(data);
            var list = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
            if (map != null)
            {
                map.arraySize++;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
        }

        private static void SetInt(SerializedObject so, string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
        private static void SetBool(SerializedObject so, string name, bool v) { var p = so.FindProperty(name); if (p != null) p.boolValue = v; }
        private static void SetFloat(SerializedObject so, string name, float v) { var p = so.FindProperty(name); if (p != null) p.floatValue = v; }

        [MenuItem("Voxel Game/2. Setup Scene")]
        public static void SetupScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateDefaultAssets();
            ConfigurePipeline();
            var db = AssetDatabase.LoadAssetAtPath<BlockDatabase>(DatabasePath);
            // New built-in blocks (lava) need the database rebuilt once.
            if (db != null && db.GetId("Lava") == 0) { ResetDatabaseSilent(); db = AssetDatabase.LoadAssetAtPath<BlockDatabase>(DatabasePath); }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            var emissive = AssetDatabase.LoadAssetAtPath<Material>(EmissivePath);
            var terrain = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // A single hard sun in space, stars all around, faint ambient.
            var light = Object.FindFirstObjectByType<Light>();
            if (light != null)
            {
                light.name = "Sun";
                light.transform.rotation = Quaternion.Euler(28f, -40f, 0f);
                light.intensity = 1.7f;
                light.color = new Color(1f, 0.96f, 0.88f);
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.95f;
                light.shadowBias = 0.03f;
                light.shadowNormalBias = 0.5f;
            }
            RenderSettings.skybox = sky;
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.18f, 0.24f);
            RenderSettings.ambientEquatorColor = new Color(0.1f, 0.1f, 0.12f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.06f);
            RenderSettings.fog = false;

            var volumeGo = new GameObject("Global Volume");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = GetOrCreateVolumeProfile();

            // Universe
            var universeGo = new GameObject("VoxelUniverse");
            var universe = universeGo.AddComponent<VoxelUniverse>();
            universe.database = db;
            universe.voxelMaterial = mat;
            universe.emissiveMaterial = emissive;
            universe.terrainMaterial = terrain;
            universe.voxelSize = 0.25f;
            universe.planets = DemoUniverse();

            // Mothership
            var shipGo = new GameObject("Mothership");
            shipGo.AddComponent<Inventory>();
            var ship = shipGo.AddComponent<Mothership>();
            ship.orbitHeight = 45f;
            ship.tractorRange = 1500f;

            // A fixed, untouchable sun far away in the direction the light comes from.
            if (light != null)
            {
                var sunGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sunGo.name = "SunDisc";
                Object.DestroyImmediate(sunGo.GetComponent<Collider>());
                sunGo.transform.position = -light.transform.forward * 3200f;
                sunGo.transform.localScale = Vector3.one * 150f;
                var sunMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                sunMat.SetColor("_BaseColor", new Color(1f, 0.95f, 0.8f) * 6f);
                sunGo.GetComponent<MeshRenderer>().sharedMaterial = sunMat;
                sunGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            // Player rig: Player (rigidbody capsule) > CameraPivot (pitch) > Main Camera > ToolViewModel, Headlamp
            var playerGo = new GameObject("Player");
            playerGo.transform.position = new Vector3(0f, 120f, 0f);
            var capsule = playerGo.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f; capsule.radius = 0.38f; capsule.center = new Vector3(0f, 0.9f, 0f);
            var physMat = new PhysicsMaterial("PlayerNoFriction") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            capsule.material = physMat;
            playerGo.AddComponent<Rigidbody>();
            var controller = playerGo.AddComponent<SpacePlayerController>();
            var inventory = playerGo.AddComponent<Inventory>();
            var interaction = playerGo.AddComponent<PlayerInteraction>();
            playerGo.AddComponent<Scanner>();
            playerGo.AddComponent<PlayerUpgrades>();
            playerGo.AddComponent<Backpack>();
            playerGo.AddComponent<DroneController>();

            var pivot = new GameObject("CameraPivot").transform;
            pivot.SetParent(playerGo.transform, false);
            pivot.localPosition = new Vector3(0f, 1.62f, 0.1f);   // eyes sit at the front of the head, ahead of the chest
            controller.cameraPivot = pivot;

            // The visible suit (torso, legs). Arms are on the view model.
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(playerGo.transform, false);
            bodyGo.AddComponent<PlayerBody>().controller = controller;

            var cam = Camera.main;
            if (cam == null) { cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.gameObject.AddComponent<AudioListener>(); }
            cam.transform.SetParent(pivot, false);
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 4000f;
            cam.fieldOfView = 72f;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.gameObject.AddComponent<CameraShake>();

            var viewModelGo = new GameObject("ToolViewModel");
            viewModelGo.transform.SetParent(cam.transform, false);
            var viewModel = viewModelGo.AddComponent<ToolViewModel>();
            viewModel.controller = controller;

            var lampGo = new GameObject("Headlamp");
            lampGo.transform.SetParent(cam.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, -0.05f, 0.42f);   // ahead of the chest so it never lights the suit point-blank
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot; lamp.range = 70f; lamp.spotAngle = 68f; lamp.innerSpotAngle = 30f;
            lamp.intensity = 12f; lamp.color = new Color(0.98f, 0.98f, 0.92f); lamp.shadows = LightShadows.Soft; lamp.shadowStrength = 0.7f;

            // Suit light: lights the player's surroundings whichever way they look.
            var suitGo = new GameObject("SuitLight");
            suitGo.transform.SetParent(playerGo.transform, false);
            suitGo.transform.localPosition = new Vector3(0f, 1.1f, 0.15f);
            var suit = suitGo.AddComponent<Light>();
            suit.type = LightType.Point; suit.range = 10f; suit.intensity = 1.8f; suit.color = new Color(0.85f, 0.92f, 1f);
            suit.shadows = LightShadows.None;

            var highlight = new GameObject("BlockHighlight").AddComponent<BlockHighlight>();

            interaction.viewCamera = cam;
            interaction.inventory = inventory;
            interaction.viewModel = viewModel;
            interaction.highlight = highlight;
            interaction.controller = controller;
            universe.viewer = playerGo.transform;

            var gm = new GameObject("GameManager").AddComponent<GameManager>();
            gm.universe = universe; gm.player = controller; gm.interaction = interaction; gm.ship = ship; gm.headlamp = lamp;
            gm.gameObject.AddComponent<AlienManager>();
            gm.gameObject.AddComponent<QualityController>();
            gm.gameObject.AddComponent<AtmosphereFX>().player = controller;

            new GameObject("GameHUD").AddComponent<GameHUD>();

            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            Debug.Log("Voxel Game: scene created at " + ScenePath + ". Press Play.");
        }

        /// <summary>
        /// One giant planet (150 m radius, sparse storage keeps it near 200 MB) and three moons of the earlier
        /// sizes, 500 to 800 m out so each body's gravity rules its own neighbourhood. The ship starts at the
        /// smallest moon so the first load is quick; the giant keeps meshing in the background.
        /// </summary>
        private static List<PlanetDefinition> DemoUniverse()
        {
            var list = new List<PlanetDefinition>
            {
                new PlanetDefinition { name = "Dusty",  kind = PlanetKind.Desert,    position = new Vector3(380f, 60f, 120f),    radius = 20f,  seed = 202, gravity = 8.5f,  terrainAmplitude = 1.8f, terrainFrequency = 2.8f, craterCount = 8,  oreRichness = 1.2f,
                    volcanoCount = 0, valleyCount = 2, valleyDepth = 3f, valleyWidth = 4f,
                    orbitsIndex = 1, orbitPeriodMinutes = 8f, orbitAxis = new Vector3(0.1f, 1f, 0.05f) },
                new PlanetDefinition { name = "Magna",  kind = PlanetKind.Grassland, position = new Vector3(0f, 0f, 0f),         radius = 150f, seed = 101, gravity = 18f,   terrainAmplitude = 7f,   terrainFrequency = 3.5f, craterCount = 14, oreRichness = 1.2f,
                    volcanoCount = 2, volcanoHeight = 18f, valleyCount = 4, valleyDepth = 8f, valleyWidth = 14f,
                    hasRing = true, ringInner = 1.55f, ringOuter = 2.3f, ringTilt = 22f },
                new PlanetDefinition { name = "Frost",  kind = PlanetKind.Ice,       position = new Vector3(-330f, -90f, 300f),  radius = 32f,  seed = 404, gravity = 11f,   terrainAmplitude = 2.2f, terrainFrequency = 2f,   craterCount = 5,
                    volcanoCount = 0, valleyCount = 1, valleyDepth = 4f, valleyWidth = 6f,
                    orbitsIndex = 1, orbitPeriodMinutes = 12f, orbitAxis = new Vector3(-0.2f, 1f, 0.1f) },
                new PlanetDefinition { name = "Ferrum", kind = PlanetKind.Rocky,     position = new Vector3(180f, -200f, -420f), radius = 48f,  seed = 505, gravity = 13f,   terrainAmplitude = 3.5f, terrainFrequency = 2.4f, craterCount = 12, oreRichness = 1.6f,
                    volcanoCount = 2, volcanoHeight = 12f, valleyCount = 2, valleyDepth = 5f, valleyWidth = 7f,
                    orbitsIndex = 1, orbitPeriodMinutes = 16f, orbitAxis = new Vector3(0.15f, 1f, -0.2f) },
            };
            Boost(list[0], "Copper Ore", 1.8f);
            Boost(list[1], "Gold Ore", 1.3f);
            Boost(list[2], "Diamond Ore", 1.6f);
            Boost(list[3], "Iron Ore", 1.8f);
            return list;
        }

        private static void Boost(PlanetDefinition def, string block, float factor)
        {
            foreach (var o in def.ores) if (o.block == block) { o.clusterChance = Mathf.Clamp01(o.clusterChance * factor); o.maxRadius *= 1.2f; }
        }

        private static VolumeProfile GetOrCreateVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null) return profile;
            Directory.CreateDirectory("Assets/Settings");
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.55f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.65f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.28f);
            var colour = profile.Add<ColorAdjustments>(true);
            colour.postExposure.Override(0.15f);
            colour.contrast.Override(10f);
            colour.saturation.Override(4f);

            AssetDatabase.AddObjectToAsset(tonemapping, profile);
            AssetDatabase.AddObjectToAsset(bloom, profile);
            AssetDatabase.AddObjectToAsset(vignette, profile);
            AssetDatabase.AddObjectToAsset(colour, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(path, true) };
            foreach (var s in EditorBuildSettings.scenes) if (s.path != path) scenes.Add(s);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
