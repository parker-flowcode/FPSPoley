using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public static class FPSPoleySetup
{
    private struct OccupiedZone
    {
        public Vector2 center;
        public float radius;
        public string label;
    }

    private enum ColliderMode
    {
        ExactMesh,
        PerMeshBoxes
    }

    [MenuItem("Tools/FPSPoley/Configurar Tramo 7 (Iluminación, Audio y Pulido Final — Respeta tu Mapa)", false, 1)]
    public static void ConfigureTramo7Only()
    {
        // 1. Asegurar HUD limpio, EventSystem, Tutorial Interactivo y Menús (con control de Volumen)
        SetupHUD();
        SetupMenusTutorialAndEventSystem();

        // 2. Configurar Audio completo, Iluminación cinematográfica URP (ACES + Bloom + Niebla + Skybox) y Escenario Vivo
        SetupTramo7Systems();

        // 3. Auditar SWAT ya colocados (sin borrarlos ni mover tu mapa)
        int auditedSwat = AuditPlacedSwatEnemiesOnNavMesh();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "FPSPoley - Tramo 7 Completo (Pulido Final)",
            "¡Tramo 7 aplicado respetando al 100% tu mapa!\n\n" +
            "- Iluminación cinematográfica: sol Golden Hour, ambiente Trilight, niebla alpina, Skybox procedural y sombras a 125m\n" +
            "- Post-procesado URP (ACES Tonemapping, Bloom limpio, Color Grading, White Balance, Vignette y SMAA en cámara)\n" +
            "- Audio completo autónomo (5 disparos distintos por arma, SWAT 3D, recarga, granadas, hitmarker, pasos/salto, monedas, UI, viento y volumen en menú)\n" +
            "- Animaciones FP de arma (sway, respiración, bobbing, sprint, desenfunde, fogonazo) + caída al morir de SWAT\n" +
            "- HUD táctico pulido: fondos oscuros discretos, mirilla dinámica, hitmarker blanco/rojo, viñeta de daño y salud baja\n" +
            $"- Entorno vivo: rotores giratorios en el Helicóptero, balizas en el Helipuerto, farol cálido en el Refugio, luces tácticas y polvo solar ({auditedSwat} SWAT verificados)\n\n" +
            "Pulsa Ctrl + S para guardar la escena y dale a Play.",
            "¡Brutal!"
        );
    }

    private static void SetupTramo7Systems()
    {
        SetupAudioAndListeners();
        SetupCinematicLightingAndURP();
        SetupLivingAtmosphereAndTacticalLights();
        DynamicGI.UpdateEnvironment();
    }

    private static void SetupAudioAndListeners()
    {
        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        SoundManager sm = Object.FindFirstObjectByType<SoundManager>();
        if (sm == null)
        {
            GameObject host = gm != null ? gm.gameObject : new GameObject("SoundManager");
            sm = host.AddComponent<SoundManager>();
        }
        sm.masterVolume = 0.85f;
        sm.ambientWindVolume = 0.08f;
        EditorUtility.SetDirty(sm.gameObject);

        // Asegurar exactamente un AudioListener activo en la cámara principal
        Camera mainCam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
        AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
        if (listeners.Length == 0 && mainCam != null)
        {
            mainCam.gameObject.AddComponent<AudioListener>();
            EditorUtility.SetDirty(mainCam.gameObject);
        }
        else if (listeners.Length > 1)
        {
            AudioListener keep = mainCam != null ? mainCam.GetComponent<AudioListener>() : listeners[0];
            if (keep == null) keep = listeners[0];
            foreach (AudioListener l in listeners)
            {
                if (l != keep)
                {
                    l.enabled = false;
                    EditorUtility.SetDirty(l.gameObject);
                }
            }
        }
    }

    private static void SetupCinematicLightingAndURP()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Settings"))
            AssetDatabase.CreateFolder("Assets", "Settings");

        // 1. Ampliar distancia de sombras en URP para cubrir todo el valle y la fortaleza (125m)
        UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        if (urpAsset == null)
            urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urpAsset != null)
        {
            urpAsset.shadowDistance = 125f;
            urpAsset.shadowCascadeCount = 4;
            EditorUtility.SetDirty(urpAsset);
        }

        // 2. Luz solar direccional (Golden Hour táctica con sombras nítidas y largas)
        Light sunLight = RenderSettings.sun;
        if (sunLight == null)
        {
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional)
                {
                    sunLight = l;
                    break;
                }
            }
        }
        if (sunLight == null)
        {
            GameObject sunObj = new GameObject("Sun_DirectionalLight");
            sunLight = sunObj.AddComponent<Light>();
            sunLight.type = LightType.Directional;
        }

        sunLight.transform.rotation = Quaternion.Euler(36f, -42f, 0f);
        sunLight.color = new Color(1.0f, 0.94f, 0.83f);
        sunLight.intensity = 1.45f;
        sunLight.shadows = LightShadows.Soft;
        sunLight.shadowStrength = 0.82f;
        sunLight.shadowBias = 0.04f;
        sunLight.shadowNormalBias = 0.35f;
        RenderSettings.sun = sunLight;
        EditorUtility.SetDirty(sunLight.gameObject);

        // 3. Skybox Procedural táctico sincronizado con el ángulo del sol
        Shader skyShader = Shader.Find("Skybox/Procedural");
        if (skyShader != null)
        {
            string skyMatPath = "Assets/Settings/FPSPoley_TacticalSky.mat";
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyMatPath);
            if (skyMat == null)
            {
                skyMat = new Material(skyShader);
                AssetDatabase.CreateAsset(skyMat, skyMatPath);
            }
            else
            {
                skyMat.shader = skyShader;
            }

            if (skyMat.HasProperty("_SunDisk")) skyMat.SetFloat("_SunDisk", 2f);
            if (skyMat.HasProperty("_SunSize")) skyMat.SetFloat("_SunSize", 0.042f);
            if (skyMat.HasProperty("_SunSizeConvergence")) skyMat.SetFloat("_SunSizeConvergence", 6f);
            if (skyMat.HasProperty("_AtmosphereThickness")) skyMat.SetFloat("_AtmosphereThickness", 0.88f);
            if (skyMat.HasProperty("_SkyTint")) skyMat.SetColor("_SkyTint", new Color(0.44f, 0.60f, 0.82f));
            if (skyMat.HasProperty("_GroundColor")) skyMat.SetColor("_GroundColor", new Color(0.28f, 0.27f, 0.25f));
            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(skyMat);

            RenderSettings.skybox = skyMat;
        }

        // 4. Iluminación ambiental Trilight + Niebla atmosférica alpina muy fina
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.50f, 0.64f, 0.84f);
        RenderSettings.ambientEquatorColor = new Color(0.62f, 0.65f, 0.68f);
        RenderSettings.ambientGroundColor = new Color(0.28f, 0.26f, 0.24f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.85f;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.66f, 0.74f, 0.83f);
        RenderSettings.fogDensity = 0.0038f;

        // 5. Volume Global URP con ACES Tonemapping, Bloom limpio, Color Grading, White Balance y Vignette
        string profilePath = "Assets/Settings/FPSPoley_PostProcessProfile.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
        }

        UnityEngine.Rendering.Universal.Tonemapping tonemap = GetOrAddVolumeOverride<UnityEngine.Rendering.Universal.Tonemapping>(profile);
        tonemap.active = true;
        tonemap.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);

        UnityEngine.Rendering.Universal.Bloom bloom = GetOrAddVolumeOverride<UnityEngine.Rendering.Universal.Bloom>(profile);
        bloom.active = true;
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(0.36f);
        bloom.scatter.Override(0.62f);
        bloom.highQualityFiltering.Override(true);

        UnityEngine.Rendering.Universal.ColorAdjustments colorAdj = GetOrAddVolumeOverride<UnityEngine.Rendering.Universal.ColorAdjustments>(profile);
        colorAdj.active = true;
        colorAdj.postExposure.Override(0.10f);
        colorAdj.contrast.Override(12f);
        colorAdj.saturation.Override(12f);

        UnityEngine.Rendering.Universal.WhiteBalance whiteBal = GetOrAddVolumeOverride<UnityEngine.Rendering.Universal.WhiteBalance>(profile);
        whiteBal.active = true;
        whiteBal.temperature.Override(6f);
        whiteBal.tint.Override(2f);

        UnityEngine.Rendering.Universal.Vignette vignette = GetOrAddVolumeOverride<UnityEngine.Rendering.Universal.Vignette>(profile);
        vignette.active = true;
        vignette.intensity.Override(0.18f);
        vignette.smoothness.Override(0.42f);

        EditorUtility.SetDirty(profile);

        GameObject volObj = GameObject.Find("FPSPoley_GlobalVolume");
        if (volObj == null)
            volObj = new GameObject("FPSPoley_GlobalVolume");

        Volume globalVol = volObj.GetComponent<Volume>();
        if (globalVol == null) globalVol = volObj.AddComponent<Volume>();
        globalVol.isGlobal = true;
        globalVol.priority = 10f;
        globalVol.weight = 1f;
        globalVol.sharedProfile = profile;
        EditorUtility.SetDirty(volObj);

        // 6. Activar Post-Processing y SMAA en la cámara principal
        Camera mainCam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
        if (mainCam != null)
        {
            UniversalAdditionalCameraData camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(mainCam.gameObject);
        }
    }

    private static T GetOrAddVolumeOverride<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T comp))
        {
            comp = profile.Add<T>(true);
            comp.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
        }
        return comp;
    }

    private static void SetupLivingAtmosphereAndTacticalLights()
    {
        // Grupo dedicado 100% idempotente (nunca borra ni mueve tus construcciones)
        GameObject oldGroup = GameObject.Find("IluminacionTactica_T7");
        if (oldGroup != null)
            Object.DestroyImmediate(oldGroup);

        GameObject root = new GameObject("IluminacionTactica_T7");
        Material lampMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_WarmLampGlow.mat",
            new Color(1f, 0.88f, 0.62f), new Color(2.4f, 1.65f, 0.72f));
        Material beaconMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_HelipadBeacon.mat",
            new Color(1f, 0.55f, 0.14f), new Color(2.2f, 1.0f, 0.18f));
        Material darkSteelMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_MilitaryDarkTrim.mat",
            new Color(0.18f, 0.20f, 0.22f), Color.black);

        // 1. Farol cálido interior en la Tienda del Refugio
        GameObject refuge = GameObject.Find("TiendaRefugio") ?? GameObject.Find("ArmeriaRefugio");
        if (refuge != null)
        {
            Bounds rb = GetCombinedBounds(refuge);
            Vector3 lampPos = new Vector3(rb.center.x, rb.max.y - 0.85f, rb.center.z);
            CreatePointLight(root.transform, "RefugeWarmLight", lampPos, new Color(1f, 0.76f, 0.44f), 4.2f, 13f);

            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "RefugeLanternBulb";
            bulb.transform.SetParent(root.transform, false);
            bulb.transform.position = lampPos;
            bulb.transform.localScale = Vector3.one * 0.28f;
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.GetComponent<Renderer>().sharedMaterial = lampMat;
        }

        // 2. Luces tácticas interiores en las plantas cubiertas de la Fortaleza Vertical
        string[] floorNames = { "Planta_2", "Planta_3" };
        foreach (string fname in floorNames)
        {
            GameObject fl = GameObject.Find(fname);
            if (fl == null) continue;
            Vector3 lPos = fl.transform.TransformPoint(new Vector3(0f, 3.2f, 0f));
            CreatePointLight(root.transform, $"Light_{fname}", lPos, new Color(0.76f, 0.88f, 1f), 2.8f, 15f);
        }

        // 3. Balizas luminosas en las 4 esquinas del Helipuerto de la Cima + animación de rotores del Helicóptero
        List<Renderer> beaconRenderers = new List<Renderer>();
        List<Light> beaconLights = new List<Light>();

        GameObject helipad = GameObject.Find("Planta_4_Helipuerto");
        if (helipad != null)
        {
            Vector3[] corners =
            {
                new Vector3(-6.4f, 0.22f, -6.4f),
                new Vector3( 6.4f, 0.22f, -6.4f),
                new Vector3(-6.4f, 0.22f,  6.4f),
                new Vector3( 6.4f, 0.22f,  6.4f)
            };

            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 wPos = helipad.transform.TransformPoint(corners[i]);

                GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pedestal.name = $"HelipadBeacon_{i + 1}";
                pedestal.transform.SetParent(root.transform, false);
                pedestal.transform.position = wPos;
                pedestal.transform.localScale = new Vector3(0.32f, 0.14f, 0.32f);
                Object.DestroyImmediate(pedestal.GetComponent<Collider>());
                pedestal.GetComponent<Renderer>().sharedMaterial = darkSteelMat;

                GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dome.name = "Dome";
                dome.transform.SetParent(pedestal.transform, false);
                dome.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                dome.transform.localScale = new Vector3(0.75f, 1.4f, 0.75f);
                Object.DestroyImmediate(dome.GetComponent<Collider>());
                Renderer domeRend = dome.GetComponent<Renderer>();
                domeRend.sharedMaterial = beaconMat;
                beaconRenderers.Add(domeRend);

                // Dos luces suaves diagonales para iluminar la cima sin sobrecargar pixel lights
                if (i == 0 || i == 3)
                {
                    Light bl = CreatePointLight(root.transform, $"HelipadLight_{i + 1}", wPos + Vector3.up * 0.45f,
                        new Color(1f, 0.52f, 0.12f), 2.2f, 11f);
                    beaconLights.Add(bl);
                }
            }
        }

        // Conectar animador de rotores al Helicóptero existente (sin moverlo)
        GameObject heliObj = null;
        foreach (Transform tr in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (tr.name.IndexOf("Helicopter", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                heliObj = tr.gameObject;
                break;
            }
        }
        if (heliObj != null)
        {
            HelicopterRotorAnimator rotorAnim = heliObj.GetComponent<HelicopterRotorAnimator>();
            if (rotorAnim == null) rotorAnim = heliObj.AddComponent<HelicopterRotorAnimator>();
            rotorAnim.cornerBeaconRenderers = beaconRenderers.ToArray();
            rotorAnim.cornerBeaconLights = beaconLights.ToArray();
            EditorUtility.SetDirty(heliObj);
        }

        // 4. Partículas ambientales de polvo solar flotando suavemente sobre el valle
        Vector3 dustCenter = Vector3.zero;
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (helipad != null && player != null)
            dustCenter = (player.transform.position + helipad.transform.position) * 0.5f + Vector3.up * 4f;
        else if (player != null)
            dustCenter = player.transform.position + Vector3.up * 6f;

        CreateAmbientDustParticles(root.transform, dustCenter);
        EditorUtility.SetDirty(root);
    }

    private static Light CreatePointLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    private static void CreateAmbientDustParticles(Transform parent, Vector3 centerPos)
    {
        GameObject psObj = new GameObject("AmbientSunDust");
        psObj.transform.SetParent(parent, false);
        psObj.transform.position = centerPos;

        ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = new Color(1f, 0.94f, 0.82f, 0.28f);
        main.maxParticles = 140;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 16f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(85f, 24f, 85f);

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.95f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.95f, 0.85f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.32f, 0.25f), new GradientAlphaKey(0.32f, 0.75f), new GradientAlphaKey(0f, 1f) }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.08f, 0.12f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.3f);

        ParticleSystemRenderer psr = psObj.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = CreateOrLoadSoftParticleMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }
    }

    private static Material CreateOrLoadSoftParticleMaterial()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pickups"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");

        string texPath = "Assets/Prefabs/Pickups/Tex_SoftParticle.png";
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex == null)
        {
            int s = 64;
            Texture2D created = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = ((y + 0.5f) / s - 0.5f) * 2f;
                for (int x = 0; x < s; x++)
                {
                    float nx = ((x + 0.5f) / s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a;
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            created.SetPixels32(px);
            created.Apply();
            File.WriteAllBytes(texPath, created.EncodeToPNG());
            Object.DestroyImmediate(created);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        }

        string matPath = "Assets/Prefabs/Pickups/Mat_AmbientDust.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        if (mat == null && shader != null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        if (mat != null)
        {
            if (shader != null) mat.shader = shader;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    [MenuItem("Tools/FPSPoley/Configurar Tramo 6 (Tutorial, Menús y SWAT — Respeta tu Mapa)", false, 10)]
    public static void ConfigureTramo6Only()
    {
        // 1. Configurar HUD limpio + EventSystem (InputSystemUI) + MenuManager + TutorialManager
        SetupHUD();
        SetupMenusTutorialAndEventSystem();

        // 2. Actualizar prefabs de SWAT en su sitio (sin tocar el mapa ni mover objetos)
        GameObject bulletPistol = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet_Pistol.prefab");
        GameObject bulletRifle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet_Rifle.prefab");
        GameObject bulletSniper = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet_Sniper.prefab");

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Enemies"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Enemies");

        GameObject smgPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_SMG.prefab",
            "SWAT Asalto",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_1.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/SMG_Q.prefab",
            bulletPistol,
            maxHp: 75f, reward: 2, patrolSpeed: 1.7f, chaseSpeed: 3.3f, vision: 28f, shootRange: 17f,
            fireInterval: 0.95f, bulletDamage: 10f, bulletSpeed: 42f, aimSpread: 3.5f, patrolRadius: 5.5f
        );

        GameObject riflePrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Rifle.prefab",
            "SWAT Comando",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_2.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/AR_W_Black.prefab",
            bulletRifle,
            maxHp: 110f, reward: 3, patrolSpeed: 1.55f, chaseSpeed: 3.0f, vision: 34f, shootRange: 23f,
            fireInterval: 1.35f, bulletDamage: 16f, bulletSpeed: 50f, aimSpread: 2.2f, patrolRadius: 4.5f
        );

        GameObject sniperPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Sniper.prefab",
            "SWAT Francotirador",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_3.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/Recon_M.prefab",
            bulletSniper,
            maxHp: 90f, reward: 5, patrolSpeed: 1.35f, chaseSpeed: 2.5f, vision: 48f, shootRange: 40f,
            fireInterval: 2.3f, bulletDamage: 26f, bulletSpeed: 72f, aimSpread: 0.8f, patrolRadius: 3.2f
        );

        // 3. Re-hornear el NavMesh respetando tus cambios manuales del mapa
        BakeNavMesh();

        // 4. Auditar y corregir todos los SWAT ya presentes en la escena SIN borrarlos ni reubicar tu mapa
        int fixedEnemies = AuditPlacedSwatEnemiesOnNavMesh();

        // 5. Asegurar referencias de prefabs en WaveManager y re-proyectar puntos de spawn si alguno quedó fuera del NavMesh
        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm != null)
        {
            if (smgPrefab != null) wm.smgEnemyPrefab = smgPrefab;
            if (riflePrefab != null) wm.rifleEnemyPrefab = riflePrefab;
            if (sniperPrefab != null) wm.sniperEnemyPrefab = sniperPrefab;

            for (int i = 0; i < wm.spawnPoints.Count; i++)
            {
                Vector3 sp = wm.spawnPoints[i];
                if (NavMesh.SamplePosition(sp, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                    Mathf.Abs(hit.position.y - sp.y) <= 1.8f)
                {
                    wm.spawnPoints[i] = hit.position;
                }
            }
            EditorUtility.SetDirty(wm);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "FPSPoley - Tramo 6 Listo (Tu Mapa Intacto)",
            "¡Tramo 6 configurado sin tocar tus ajustes del mapa!\n\n" +
            "- Menú Principal (Jugar, Tutorial Interactivo, Controles, Salir)\n" +
            "- Tutorial Interactivo paso a paso con foco luminoso sobre cada parte del HUD\n" +
            "- Menú de Pausa (Esc / P) con acceso a Tutorial, Controles, Reinicio y Menú Principal\n" +
            "- Pantalla de Victoria y Game Over con estadísticas completas y Rango Táctico\n" +
            "- EventSystem configurado con InputSystemUIInputModule para clics en UI\n" +
            $"- NavMesh re-horneado a tu mapa actual y {fixedEnemies} SWAT auditados (patrulla, pose táctica y colisiones de impacto verificadas)\n\n" +
            "Pulsa Ctrl + S para guardar la escena y dale a Play.",
            "¡Perfecto!"
        );
    }

    private static void SetupMenusTutorialAndEventSystem()
    {
        // 1. EventSystem compatible con el Nuevo Input System (Unity 6)
        EventSystem es = Object.FindFirstObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esObj = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es = esObj.GetComponent<EventSystem>();
        }
        else
        {
            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null)
                Object.DestroyImmediate(legacy);

            InputSystemUIInputModule inputMod = es.GetComponent<InputSystemUIInputModule>();
            if (inputMod == null)
                inputMod = es.gameObject.AddComponent<InputSystemUIInputModule>();
            inputMod.enabled = true;
            EditorUtility.SetDirty(es.gameObject);
        }

        // 2. Asegurar GraphicRaycaster en el Canvas HUD para recibir clics en botones
        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
        if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
        {
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            EditorUtility.SetDirty(canvas.gameObject);
        }

        // 3. Conectar MenuManager y TutorialManager en GameManager
        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            gm.startInMainMenu = true;

            TutorialManager tm = Object.FindFirstObjectByType<TutorialManager>();
            if (tm == null)
                tm = gm.gameObject.AddComponent<TutorialManager>();

            MenuManager mm = Object.FindFirstObjectByType<MenuManager>();
            if (mm == null)
                mm = gm.gameObject.AddComponent<MenuManager>();

            EditorUtility.SetDirty(gm.gameObject);
        }
    }

    private static int AuditPlacedSwatEnemiesOnNavMesh()
    {
        EnemyAI[] placed = Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        int count = 0;

        foreach (EnemyAI ai in placed)
        {
            if (ai == null) continue;
            GameObject go = ai.gameObject;
            go.tag = "Enemy";

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;

            NavMeshAgent agent = go.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.stoppingDistance = 0.25f;
                agent.autoBraking = true;
                ai.agent = agent;
            }

            CapsuleCollider cap = go.GetComponent<CapsuleCollider>();
            if (cap != null)
            {
                cap.isTrigger = false;
                if (cap.radius < 0.45f) cap.radius = 0.50f;
                if (cap.height < 1.85f) cap.height = 1.95f;
            }

            EnemyProceduralAnimator anim = go.GetComponent<EnemyProceduralAnimator>();
            if (anim == null)
            {
                anim = go.AddComponent<EnemyProceduralAnimator>();
                Transform wm = go.transform.Find("EnemyWeapon");
                if (wm != null) anim.weaponMount = wm;
            }

            // Si un enemigo quedó ligeramente fuera del NavMesh tras mover props, re-ajustarlo al punto más cercano del mismo nivel
            Vector3 pos = go.transform.position;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit exactHit, 0.35f, NavMesh.AllAreas))
            {
                if (NavMesh.SamplePosition(pos, out NavMeshHit nearHit, 5f, NavMesh.AllAreas) &&
                    Mathf.Abs(nearHit.position.y - pos.y) <= 1.8f)
                {
                    go.transform.position = nearHit.position;
                }
            }

            EditorUtility.SetDirty(go);
            count++;
        }

        return count;
    }

    [MenuItem("Tools/FPSPoley/Configurar Juego Completo (Reconstruye Mapa + Tramo 6)", false, 20)]
    public static void ConfigureAll()
    {
        // 0. Convertir materiales Built-in a URP y asegurar mallas legibles para MeshColliders en PhysX
        int convertedMats = ConvertBuiltInMaterialsToURP();
        int readableMeshes = EnsureReadablePropMeshes();

        // 1. Crear / actualizar prefabs de balas 3D por calibre y granada RGD-5
        GameObject bulletPistol = CreateOrUpdateBulletPrefab(
            "Assets/Prefabs/Bullet_Pistol.prefab",
            "Assets/DuNguyn/Bullets Pack/Prefabs/SM_Bullet_06.prefab",
            new Vector3(0.5f, 0.5f, 0.5f)
        );
        GameObject bulletShotgun = CreateOrUpdateBulletPrefab(
            "Assets/Prefabs/Bullet_Shotgun.prefab",
            "Assets/DuNguyn/Bullets Pack/Prefabs/SM_Bullet_09.prefab",
            new Vector3(0.45f, 0.45f, 0.45f)
        );
        GameObject bulletRifle = CreateOrUpdateBulletPrefab(
            "Assets/Prefabs/Bullet_Rifle.prefab",
            "Assets/DuNguyn/Bullets Pack/Prefabs/SM_Bullet_03.prefab",
            new Vector3(0.5f, 0.5f, 0.5f)
        );
        GameObject bulletSniper = CreateOrUpdateBulletPrefab(
            "Assets/Prefabs/Bullet_Sniper.prefab",
            "Assets/DuNguyn/Bullets Pack/Prefabs/SM_Bullet_01.prefab",
            new Vector3(0.65f, 0.65f, 0.65f)
        );
        GameObject grenadePrefab = CreateOrUpdateGrenadePrefab("Assets/Prefabs/Grenade_RGD5.prefab");

        // 2. Limpiar TODOS los grupos generados previamente ANTES de medir alturas
        CleanupUnusedSceneObjects(out Vector3 oldChestPos, out bool hasExistingShelter);

        // 3. Asegurar colisiones sólidas en la geometría base existente
        EnsureBaseWorldColliders();

        // 4. Detectar referencias geométricas reales de la escena (incluida la Terraza P1 existente)
        AnalyzeSceneLayout(oldChestPos, hasExistingShelter, out Vector3 refugioAnchor, out Vector3 tunelCenter, out Bounds tunelBounds,
            out Vector3 stairsCenter, out float p1TopY, out bool hasUpperTerrace, out Bounds upperTerraceBounds,
            out Vector3 valleyForward, out Vector3 valleySide, out Material platformMat);

        // 5. Configurar HUD limpio y compacto
        SetupHUD();

        // 6. Configurar PlayerShooting + WeaponManager + PlayerGrenade (G) + CharacterController
        SetupPlayerWeapons(bulletPistol, bulletShotgun, bulletRifle, bulletSniper, grenadePrefab);

        // 7. Montar Tienda de Campaña Refugio con base de hormigón militar + Caja de Depósito + Armería
        Material concreteMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_MilitaryConcrete.mat", new Color(0.42f, 0.44f, 0.43f), Color.black);
        Material darkTrimMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_MilitaryDarkTrim.mat", new Color(0.20f, 0.22f, 0.24f), Color.black);
        Material helipadPaintMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_HelipadPaint.mat", new Color(0.95f, 0.78f, 0.16f), new Color(0.22f, 0.17f, 0.02f));

        SetupShelterAndArmory(refugioAnchor, valleyForward, concreteMat);

        // 8. Construir Fortaleza Vertical terminada (15x15m uniforme, rampas 21° fuera de losas sin cortes, acero + hormigón + H de helipuerto)
        List<Vector3> floorCenters = BuildVerticalFortress(stairsCenter, p1TopY, tunelCenter, tunelBounds, valleyForward, valleySide, concreteMat, darkTrimMat, helipadPaintMat);

        // 9. Registro estricto de zonas ocupadas (0 solapes, 0 objetos apilados, 0 choques con montañas o rampas)
        List<OccupiedZone> occupiedZones = BuildBaseOccupiedRegistry(tunelBounds, refugioAnchor);

        // 10. Colocar Patio Oeste + Campamento Militar Este + terminar la Terraza P1 (pilares sólidos y barandillas)
        List<Vector3> outpostLandmarks = SetupGroundMilitaryProps(
            tunelCenter, tunelBounds, refugioAnchor, stairsCenter, hasUpperTerrace, upperTerraceBounds,
            valleyForward, valleySide, occupiedZones, concreteMat, darkTrimMat);

        // 11. Repartir monedas sobre terreno/suelos libres (0 flotando en techos ni dentro de objetos)
        DistributeCoinsAcrossFloors(tunelCenter, stairsCenter, p1TopY, hasUpperTerrace, upperTerraceBounds,
            floorCenters, outpostLandmarks, occupiedZones, valleyForward, valleySide);

        // 12. Distribuir pickups tácticos equilibrados en puntos despejados
        SetupTacticalPickups(refugioAnchor, tunelCenter, stairsCenter, p1TopY, hasUpperTerrace, upperTerraceBounds,
            floorCenters, outpostLandmarks, occupiedZones, valleyForward, valleySide);

        // 13. Crear Zona de Extracción / Victoria en el Gran Helipuerto de la Cima (Planta 4)
        SummitExtractionZone extractionZone = SetupSummitExtractionZone(floorCenters);

        // 14. Re-hornear el NavMesh (los techos de vehículos, tiendas y contenedores están marcados Not Walkable!)
        BakeNavMesh();

        // 15. Crear prefabs SWAT con Rigidbody cinemático + detección de impacto infalible + desplegar en NavMesh limpio
        SetupSwatEnemiesAndWaves(bulletPistol, bulletRifle, bulletSniper, tunelCenter, stairsCenter, p1TopY,
            hasUpperTerrace, upperTerraceBounds, floorCenters, outpostLandmarks, occupiedZones, valleySide, extractionZone);

        // 16. Configurar Tramo 6 (EventSystem InputSystemUI, Tutorial Interactivo con Foco y Menús)
        SetupMenusTutorialAndEventSystem();

        // 17. Configurar Tramo 7 (Audio completo, Iluminación cinematográfica URP, Post-procesado ACES y Escenario Vivo)
        SetupTramo7Systems();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "FPSPoley - Físicas, SWAT, Mira Redonda y Escenario Terminado",
            "¡Correcciones profundas aplicadas con éxito!\n\n" +
            $"- {convertedMats} materiales URP y {readableMeshes} mallas FBX listas para colisiones PhysX\n" +
            "- Físicas FPS reales: velocidad 7.5/11.5, gravedad -26, salto reactivo con Coyote Time, bajada suave en rampas y agachado con cámara\n" +
            "- Enemigos SWAT reparados de raíz: eliminado bug de escala 100x en Hips y conflicto Rigidbody/NavMesh (se mueven bien, animan natural y reciben daño 100%)\n" +
            "- Monedas y pickups con recogida cilíndrica amplia e imán suave\n" +
            "- Mira del francotirador M107 REDONDA real (512x512 con viñeta óptica y retícula Duplex Mil-Dot)\n" +
            "- Fortaleza terminada en hormigón/acero militar (15x15m simétrica, rampas externas sin cortes ni Z-fighting, H amarilla de helipuerto) + pilares sólidos bajo la Terraza P1\n\n" +
            "Pulsa Ctrl + S para guardar la escena y dale a Play.",
            "¡A probar!"
        );
    }

    private static int EnsureReadablePropMeshes()
    {
        string[] fbxPaths =
        {
            "Assets/ithappy/Military_Free/Meshes/Buildings/Tent_010.fbx",
            "Assets/ithappy/Military_Free/Meshes/Buildings/Tent_002.fbx",
            "Assets/ithappy/Military_Free/Meshes/Buildings/Tower_003.fbx",
            "Assets/ithappy/Military_Free/Meshes/Vehicles/Helicopter_001.fbx",
            "Assets/ithappy/Military_Free/Meshes/Vehicles/Tank_006.fbx",
            "Assets/ithappy/Military_Free/Meshes/Vehicles/Hummer_003.fbx",
            "Assets/ithappy/Military_Free/Meshes/Buildings/Radiostation_001.fbx"
        };

        int updated = 0;
        foreach (string path in fbxPaths)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                updated++;
            }
        }
        return updated;
    }

    private static int ConvertBuiltInMaterialsToURP()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return 0;

        string[] folders =
        {
            "Assets/Low Poly Character Series 1_SWAT",
            "Assets/Tiny Teacup Studio",
            "Assets/Low Poly Weapons VOL.1"
        };

        int count = 0;
        foreach (string folder in folders)
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { folder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;

                string shaderName = mat.shader.name;
                if (shaderName.StartsWith("Universal Render Pipeline") || shaderName.StartsWith("Skybox"))
                    continue;

                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Color baseColor = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                Texture bumpMap = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                float metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
                float smoothness = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0.35f;

                mat.shader = urpLit;
                if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                mat.SetColor("_BaseColor", baseColor);
                if (bumpMap != null) mat.SetTexture("_BumpMap", bumpMap);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                EditorUtility.SetDirty(mat);
                count++;
            }
        }

        return count;
    }

    private static void CleanupUnusedSceneObjects(out Vector3 oldChestPos, out bool hasExistingShelter)
    {
        oldChestPos = Vector3.zero;
        hasExistingShelter = false;

        // Si el Refugio ya existe, conservar solo su XZ y destruirlo ANTES de hacer raycasts al suelo
        // (evita que los raycasts impacten con el techo de la tienda anterior y la hagan flotar!)
        GameObject existingArmory = GameObject.Find("ArmeriaRefugio");
        if (existingArmory != null)
        {
            oldChestPos = existingArmory.transform.position;
            hasExistingShelter = true;
            Object.DestroyImmediate(existingArmory);
        }

        // Destruir también los demás grupos generados antes de medir el terreno y plataformas base
        string[] generatedGroups =
        {
            "EdificioVertical", "BaseMilitarProps", "CampamentoMilitarEste", "TerrazaP1Props",
            "PickupsTacticos", "ZonaExtraccion_Cima", "EnemigosSWAT", "MonedasVerticales"
        };
        foreach (string groupName in generatedGroups)
        {
            GameObject go = GameObject.Find(groupName);
            if (go != null) Object.DestroyImmediate(go);
        }

        // Eliminar textos 3D fantasma ("New Text" / "Sample text") que flotan fuera del HUD Canvas
        foreach (TMP_Text tmp in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
        {
            if (tmp != null && tmp.canvas == null)
            {
                string t = tmp.text != null ? tmp.text.Trim() : "";
                if (t == "New Text" || t == "Sample text")
                    Object.DestroyImmediate(tmp.gameObject);
            }
        }
        foreach (TextMesh tm in Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
        {
            if (tm != null && (tm.text == "New Text" || tm.text == "Hello World"))
                Object.DestroyImmediate(tm.gameObject);
        }

        // Guardar posición del cofre antiguo antes de eliminarlo (solo si aún no había Refugio)
        GameObject chestObj = GameObject.Find("Animated PBR Chest _Wood_Demo");
        if (chestObj != null)
        {
            if (!hasExistingShelter)
                oldChestPos = chestObj.transform.position;
            Object.DestroyImmediate(chestObj);
        }
        else if (!hasExistingShelter)
        {
            DepositBox existingDeposit = Object.FindFirstObjectByType<DepositBox>();
            if (existingDeposit != null)
                oldChestPos = existingDeposit.transform.position;
        }

        // Eliminar balas y granadas sueltas en la escena
        foreach (Bullet b in Object.FindObjectsByType<Bullet>(FindObjectsSortMode.None))
        {
            if (b != null && b.gameObject.scene.IsValid())
                Object.DestroyImmediate(b.gameObject);
        }
        foreach (Grenade g in Object.FindObjectsByType<Grenade>(FindObjectsSortMode.None))
        {
            if (g != null && g.gameObject.scene.IsValid())
                Object.DestroyImmediate(g.gameObject);
        }

        // Eliminar vieja cápsula Enemigo
        GameObject oldEnemy = GameObject.Find("Enemigo");
        if (oldEnemy != null) Object.DestroyImmediate(oldEnemy);

        // Eliminar cubos sueltos innecesarios en la raíz
        foreach (GameObject rootObj in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (rootObj.name == "Cube" && rootObj.transform.childCount == 0)
            {
                Object.DestroyImmediate(rootObj);
            }
        }
    }

    private static void EnsureBaseWorldColliders()
    {
        string[] baseGroups = { "Plataformas", "Tunel", "Stairs", "Obstaculos" };
        foreach (string groupName in baseGroups)
        {
            GameObject go = GameObject.Find(groupName);
            if (go != null) AddSolidColliders(go, ColliderMode.ExactMesh);
        }
    }

    private static void AnalyzeSceneLayout(
        Vector3 oldChestPos,
        bool hasExistingShelter,
        out Vector3 refugioAnchor,
        out Vector3 tunelCenter,
        out Bounds tunelBounds,
        out Vector3 stairsCenter,
        out float p1TopY,
        out bool hasUpperTerrace,
        out Bounds upperTerraceBounds,
        out Vector3 valleyForward,
        out Vector3 valleySide,
        out Material platformMat)
    {
        GameObject tunel = GameObject.Find("Tunel");
        GameObject stairs = GameObject.Find("Stairs");
        GameObject plataformas = GameObject.Find("Plataformas");
        PlayerController player = Object.FindFirstObjectByType<PlayerController>();

        tunelBounds = tunel != null ? GetCombinedBounds(tunel) : new Bounds(new Vector3(95f, 1f, 55f), new Vector3(14f, 5f, 6f));
        tunelCenter = tunelBounds.center;

        Bounds stairsBounds = stairs != null ? GetCombinedBounds(stairs) : new Bounds(tunelCenter + new Vector3(-16f, 2f, 0f), new Vector3(6f, 4f, 6f));
        stairsCenter = stairsBounds.center;
        p1TopY = stairsBounds.max.y;

        // Buscar material de las plataformas existentes, la plataforma pegada a Stairs y la terraza elevada grande
        platformMat = null;
        float bestPlatDist = float.MaxValue;
        Bounds bestP1Bounds = stairsBounds;
        bool foundP1Plat = false;
        hasUpperTerrace = false;
        upperTerraceBounds = new Bounds();
        float bestTerraceArea = 0f;
        float terrainAtStairs = GetTerrainY(stairsBounds.center);

        if (plataformas != null)
        {
            Renderer[] rends = plataformas.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in rends)
            {
                if (platformMat == null && r.sharedMaterial != null)
                    platformMat = r.sharedMaterial;

                float distXZ = Vector2.Distance(
                    new Vector2(r.bounds.center.x, r.bounds.center.z),
                    new Vector2(stairsBounds.center.x, stairsBounds.center.z));

                if (distXZ < 15f && Mathf.Abs(r.bounds.max.y - stairsBounds.max.y) <= 0.9f)
                {
                    if (distXZ < bestPlatDist)
                    {
                        bestPlatDist = distXZ;
                        bestP1Bounds = r.bounds;
                        foundP1Plat = true;
                    }
                }

                // Detectar la gran terraza blanca elevada junto a las escaleras (para ambientarla tácticamente)
                float area = r.bounds.size.x * r.bounds.size.z;
                if (r.bounds.max.y > terrainAtStairs + 2.5f && r.bounds.size.y < 2.2f && area > 35f && distXZ < 28f)
                {
                    if (area > bestTerraceArea)
                    {
                        bestTerraceArea = area;
                        upperTerraceBounds = r.bounds;
                        hasUpperTerrace = true;
                    }
                }
            }
        }

        if (foundP1Plat)
        {
            stairsCenter = new Vector3(bestP1Bounds.center.x, bestP1Bounds.max.y, bestP1Bounds.center.z);
            p1TopY = bestP1Bounds.max.y;
        }

        // Posición del refugio: anclado sobre el suelo/plataforma base cerca del spawn del jugador
        if (oldChestPos != Vector3.zero)
        {
            refugioAnchor = oldChestPos;
        }
        else if (player != null)
        {
            refugioAnchor = player.transform.position;
        }
        else
        {
            refugioAnchor = tunelCenter + new Vector3(18f, 0f, 0f);
        }

        valleyForward = stairsCenter - refugioAnchor;
        valleyForward.y = 0f;
        if (valleyForward.sqrMagnitude < 1f) valleyForward = Vector3.left;
        valleyForward.Normalize();

        valleySide = Vector3.Cross(Vector3.up, valleyForward).normalized;

        // Proyectar firmemente al suelo/plataforma base (NUNCA flotando en el aire)
        Vector3 targetXZ = hasExistingShelter ? refugioAnchor : (refugioAnchor + valleyForward * 3.5f);
        float terrainY = GetTerrainY(targetXZ);
        refugioAnchor = SnapToBaseGround(targetXZ, tunel, terrainY);
    }

    private static Vector3 SnapToBaseGround(Vector3 pos, GameObject ignoreObj, float terrainY)
    {
        // Lanzar raycast desde +12m sobre el terreno (evita objetos altos pero detecta la plataforma blanca base)
        Vector3 rayStart = new Vector3(pos.x, terrainY + 12f, pos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (ignoreObj != null && hit.transform.IsChildOf(ignoreObj.transform))
                continue;
            if (hit.collider.GetComponentInParent<PlayerController>() != null)
                continue;
            // Aceptar suelo/terreno o plataforma base baja (máx. 3m sobre el terreno)
            if (hit.point.y <= terrainY + 3.2f)
                return hit.point;
        }

        return new Vector3(pos.x, terrainY, pos.z);
    }

    private static void SetupShelterAndArmory(Vector3 refugioPos, Vector3 valleyForward, Material platformMat)
    {
        GameObject oldArmory = GameObject.Find("ArmeriaRefugio");
        if (oldArmory != null) Object.DestroyImmediate(oldArmory);

        GameObject armory = new GameObject("ArmeriaRefugio");
        armory.transform.position = refugioPos;
        // La tienda mira hacia el centro del valle (valleyForward)
        armory.transform.rotation = Quaternion.LookRotation(valleyForward);

        int interactLayer = LayerMask.NameToLayer("Interactuable");
        if (interactLayer < 0) interactLayer = 0;

        // 0. Suelo base sólido de hormigón bajo toda la tienda y las 4 mesas (evita cualquier hueco o mesa flotando)
        float terrainUnder = GetTerrainY(refugioPos);
        float padDepth = Mathf.Max(0.45f, (refugioPos.y - terrainUnder) + 0.6f);
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "Refugio_SueloBase";
        pad.transform.SetParent(armory.transform, false);
        pad.transform.localPosition = new Vector3(0f, -padDepth * 0.5f, 0.9f);
        pad.transform.localRotation = Quaternion.identity;
        pad.transform.localScale = new Vector3(9.4f, padDepth, 8.2f);
        pad.isStatic = true;
        if (platformMat != null)
        {
            Renderer pr = pad.GetComponent<Renderer>();
            if (pr != null) pr.sharedMaterial = platformMat;
        }

        // 1. Tienda de campaña militar (asentada a ras de suelo con MeshCollider legible y techo Not Walkable)
        GameObject tentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Military_Free/Prefabs/Buildings/Tent_010.prefab");
        if (tentPrefab != null)
        {
            GameObject tent = (GameObject)PrefabUtility.InstantiatePrefab(tentPrefab, armory.transform);
            tent.name = "Refugio_TiendaCampana";
            tent.transform.localPosition = new Vector3(0f, 0f, -1.0f);
            tent.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            tent.transform.localScale = new Vector3(1.55f, 1.35f, 1.45f);
            AlignObjectBottomToY(tent, refugioPos.y);
            AddSolidColliders(tent, ColliderMode.ExactMesh);
            MarkNotWalkableForNavMesh(tent);
        }

        // 2. Caja Militar de Depósito (reemplaza al cofre pirata) en el centro-frente de la tienda
        GameObject cratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_022.prefab");
        GameObject depositObj = new GameObject("CajaDepositoRefugio");
        depositObj.transform.SetParent(armory.transform, false);
        depositObj.transform.localPosition = new Vector3(0f, 0f, 1.8f);
        depositObj.layer = interactLayer;

        BoxCollider depCol = depositObj.AddComponent<BoxCollider>();
        depCol.center = new Vector3(0f, 0.55f, 0f);
        depCol.size = new Vector3(1.3f, 1.1f, 1.1f);
        depositObj.AddComponent<DepositBox>();

        if (cratePrefab != null)
        {
            GameObject crateVisual = (GameObject)PrefabUtility.InstantiatePrefab(cratePrefab, depositObj.transform);
            crateVisual.name = "CajaMilitarVisual";
            crateVisual.transform.localPosition = Vector3.zero;
            crateVisual.transform.localScale = new Vector3(1.25f, 1.25f, 1.25f);
            SetLayerRecursively(crateVisual, interactLayer);
            AddSolidColliders(crateVisual, ColliderMode.PerMeshBoxes);
            MarkNotWalkableForNavMesh(crateVisual);
        }

        // 3. 4 Mesas Militares de la Armería dispuestas en semicírculo / dos filas limpias junto a la tienda
        GameObject tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Military_Free/Prefabs/Decorations/Table_002.prefab");

        CreateShopStand(armory.transform, new Vector3(-3.2f, 0f, 1.2f), Quaternion.Euler(0f, 25f, 0f),
            "Uzi", "Uzi", 5, 0, "Assets/Low Poly Weapons VOL.1/Prefabs/Uzi.prefab", tablePrefab, interactLayer);
        CreateShopStand(armory.transform, new Vector3(-1.8f, 0f, 3.0f), Quaternion.Euler(0f, 10f, 0f),
            "Bennelli_M4", "Escopeta M4", 10, 0, "Assets/Low Poly Weapons VOL.1/Prefabs/Bennelli_M4.prefab", tablePrefab, interactLayer);
        CreateShopStand(armory.transform, new Vector3(1.8f, 0f, 3.0f), Quaternion.Euler(0f, -10f, 0f),
            "AK74", "AK-74", 15, 0, "Assets/Low Poly Weapons VOL.1/Prefabs/AK74.prefab", tablePrefab, interactLayer);
        CreateShopStand(armory.transform, new Vector3(3.2f, 0f, 1.2f), Quaternion.Euler(0f, -25f, 0f),
            "M107", "M107 Franco", 25, 0, "Assets/Low Poly Weapons VOL.1/Prefabs/M107.prefab", tablePrefab, interactLayer);
    }

    private static void CreateShopStand(
        Transform parent, Vector3 localOffset, Quaternion localRot, string weaponId, string weaponName,
        int cost, int reqKills, string modelPrefabPath, GameObject tablePrefab, int interactLayer)
    {
        GameObject stand = new GameObject($"Stand_{weaponId}");
        stand.transform.SetParent(parent, false);
        stand.transform.localPosition = localOffset;
        stand.transform.localRotation = localRot;
        stand.layer = interactLayer;

        // Collider sólido de la mesa para que no se traspase e interactúe con E
        BoxCollider col = stand.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.55f, 0f);
        col.size = new Vector3(1.5f, 1.1f, 0.9f);

        if (tablePrefab != null)
        {
            GameObject table = (GameObject)PrefabUtility.InstantiatePrefab(tablePrefab, stand.transform);
            table.name = "MesaMilitar";
            table.transform.localPosition = Vector3.zero;
            table.transform.localRotation = Quaternion.identity;
            table.transform.localScale = Vector3.one;
            SetLayerRecursively(table, interactLayer);
            AddSolidColliders(table, ColliderMode.PerMeshBoxes);
            MarkNotWalkableForNavMesh(table);
        }

        WeaponShopStand shop = stand.AddComponent<WeaponShopStand>();
        shop.weaponId = weaponId;
        shop.weaponName = weaponName;
        shop.coinCost = cost;
        shop.requiredKills = reqKills;

        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPrefabPath);
        if (modelPrefab != null)
        {
            GameObject display = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, stand.transform);
            display.name = $"Display_{weaponId}";
            display.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            display.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            display.transform.localScale = new Vector3(1.35f, 1.35f, 1.35f);
            SetLayerRecursively(display, interactLayer);

            foreach (Collider c in display.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);

            if (weaponId == "M107")
                AttachSniperScope(display);

            shop.displayModel = display.transform;
        }
    }

    private static List<Vector3> BuildVerticalFortress(
        Vector3 stairsCenter, float p1TopY, Vector3 tunelCenter, Bounds tunelBounds,
        Vector3 valleyForward, Vector3 valleySide, Material concreteMat, Material darkTrimMat, Material helipadPaintMat)
    {
        GameObject oldVert = GameObject.Find("EdificioVertical");
        if (oldVert != null) Object.DestroyImmediate(oldVert);

        GameObject root = new GameObject("EdificioVertical");
        List<Vector3> floors = new List<Vector3>();

        Vector3 awayFromTunel = stairsCenter - tunelCenter;
        awayFromTunel.y = 0f;
        if (awayFromTunel.sqrMagnitude < 1f) awayFromTunel = valleyForward;
        awayFromTunel.Normalize();
        Vector3 towerRight = Vector3.Cross(Vector3.up, awayFromTunel).normalized;
        Quaternion towerRot = Quaternion.LookRotation(awayFromTunel, Vector3.up);

        // Posicionar torre uniforme 15x15m bien separada de las escaleras y del túnel
        Vector3 towerOriginXZ = new Vector3(stairsCenter.x, 0f, stairsCenter.z) + towerRight * 16.5f + awayFromTunel * 8.0f;
        Vector3 tunelXZ = new Vector3(tunelBounds.center.x, 0f, tunelBounds.center.z);
        float minTunelClearance = Mathf.Max(tunelBounds.extents.x, tunelBounds.extents.z) + 13.0f;
        float currentDist = Vector3.Distance(towerOriginXZ, tunelXZ);
        if (currentDist < minTunelClearance)
            towerOriginXZ += awayFromTunel * (minTunelClearance - currentDist);

        Vector3 ToWorld(float rx, float topY, float fz) =>
            new Vector3(towerOriginXZ.x, topY, towerOriginXZ.z) + towerRight * rx + awayFromTunel * fz;

        Bounds tunelForbidden = tunelBounds;
        tunelForbidden.Expand(new Vector3(2.4f, 40f, 2.4f));

        float baseGroundY = GetTerrainY(new Vector3(towerOriginXZ.x, 0f, towerOriginXZ.z));
        float floorSize = 15f;     // Las 3 plantas tienen el mismo tamaño exacto 15x15m (x,z en [-7.5, +7.5])
        float rampAxis = 9.35f;    // Rampas estrictamente EXTERNAS (borde interior 9.35 - 1.7 = 7.65 > 7.5: 0 intersecciones!)
        float rampWidth = 3.4f;
        float landingSize = 3.6f;
        float floorStep = 3.8f;
        float slabThick = 0.5f;

        float y1 = p1TopY;
        float y2 = y1 + floorStep;
        float y3 = y2 + floorStep;
        float y4 = y3 + floorStep;

        // --- PUENTE TÁCTICO LIMPIO DESDE PLANTA 1 (ESCALERAS) HASTA LA BASE DE RAMPA 1 ---
        Vector3 p1StartFlat = new Vector3(stairsCenter.x, y1, stairsCenter.z) + towerRight * 1.4f;
        Vector3 r1EntryLanding = ToWorld(-6.0f, y1, -rampAxis);
        CreateFloorSlab(root.transform, "Descanso_Inicio_R1", r1EntryLanding, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateRampBetween(root.transform, "Puente_P1_a_Torre", p1StartFlat, r1EntryLanding, 3.4f, concreteMat, darkTrimMat, addCurbs: true);
        CreateSafePillarToGround(root.transform, "Pilar_InicioR1", r1EntryLanding, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        // --- RAMPA 1 (Cara Sur exterior, pendiente suave 22.9°: 9.0m horizontal x 3.8m vertical) ---
        Vector3 r1Start = ToWorld(-4.5f, y1, -rampAxis);
        Vector3 r1End = ToWorld(4.5f, y2, -rampAxis);
        CreateRampBetween(root.transform, "Rampa_P1_a_P2", r1Start, r1End, rampWidth, concreteMat, darkTrimMat, addCurbs: true);

        // Descanso SE conectado con paso libre de 2.65m sin tocar la columna de esquina
        Vector3 p2Landing = ToWorld(5.8f, y2, -rampAxis);
        CreateFloorSlab(root.transform, "Descanso_P2", p2Landing, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateSafePillarToGround(root.transform, "Pilar_DescansoP2", p2Landing, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        // --- PLANTA 2 (15m x 15m, hormigón militar + bordes oscuros, 0 Z-fighting) ---
        Vector3 p2Top = ToWorld(0f, y2, 0f);
        CreateOrientedFloor(root.transform, "Planta_2", p2Top, new Vector3(floorSize, slabThick, floorSize), towerRot, concreteMat, darkTrimMat,
            openSouthEast: true, openEastSouth: true, openNorthEast: false, openNorthWest: false);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "P2_Cobertura1",
            ToWorld(-3.6f, y2, 3.4f), towerRot * Quaternion.Euler(0f, 35f, 0f), Vector3.one, root.transform, snapBottomToY: y2, colliderMode: ColliderMode.PerMeshBoxes);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_005.prefab", "P2_Cajas",
            ToWorld(-4.0f, y2, -3.2f), towerRot * Quaternion.Euler(0f, -15f, 0f), Vector3.one, root.transform, snapBottomToY: y2, colliderMode: ColliderMode.PerMeshBoxes);
        floors.Add(p2Top);

        // --- RAMPA 2 (Cara Este exterior, pendiente suave 22.9°, cielo abierto) ---
        Vector3 r2EntryLanding = ToWorld(rampAxis, y2, -5.8f);
        CreateFloorSlab(root.transform, "Inicio_Rampa2", r2EntryLanding, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateSafePillarToGround(root.transform, "Pilar_InicioR2", r2EntryLanding, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        Vector3 r2Start = ToWorld(rampAxis, y2, -4.5f);
        Vector3 r2End = ToWorld(rampAxis, y3, 4.5f);
        CreateRampBetween(root.transform, "Rampa_P2_a_P3", r2Start, r2End, rampWidth, concreteMat, darkTrimMat, addCurbs: true);

        // Descanso NE conectado limpiamente a Planta 3
        Vector3 p3Landing = ToWorld(rampAxis, y3, 5.8f);
        CreateFloorSlab(root.transform, "Descanso_P3", p3Landing, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateSafePillarToGround(root.transform, "Pilar_DescansoP3", p3Landing, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        // --- PLANTA 3 (15m x 15m, contenedor rojo 100% sólido contra pared oeste) ---
        Vector3 p3Top = ToWorld(0f, y3, 0f);
        CreateOrientedFloor(root.transform, "Planta_3", p3Top, new Vector3(floorSize, slabThick, floorSize), towerRot, concreteMat, darkTrimMat,
            openSouthEast: false, openEastSouth: false, openNorthEast: true, openNorthWest: false);
        SpawnSolidProp("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container2.prefab", "P3_Contenedor",
            ToWorld(-4.2f, y3, -2.2f), towerRot * Quaternion.Euler(0f, 90f, 0f), new Vector3(0.85f, 0.85f, 0.85f), root.transform, snapBottomToY: y3, colliderMode: ColliderMode.PerMeshBoxes);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_004.prefab", "P3_Barrera",
            ToWorld(3.4f, y3, -4.2f), towerRot * Quaternion.Euler(0f, 20f, 0f), Vector3.one, root.transform, snapBottomToY: y3, colliderMode: ColliderMode.PerMeshBoxes);
        floors.Add(p3Top);

        // --- RAMPA 3 (Cara Norte exterior, pendiente suave 22.9°, 0 intersecciones con la Cima!) ---
        Vector3 r3EntryLanding = ToWorld(5.8f, y3, rampAxis);
        CreateFloorSlab(root.transform, "Inicio_Rampa3", r3EntryLanding, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateSafePillarToGround(root.transform, "Pilar_InicioR3", r3EntryLanding, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        Vector3 r3Start = ToWorld(4.5f, y3, rampAxis);
        Vector3 r3End = ToWorld(-4.5f, y4, rampAxis);
        CreateRampBetween(root.transform, "Rampa_P3_a_Cima", r3Start, r3End, rampWidth, concreteMat, darkTrimMat, addCurbs: true);

        // Descanso NW conectado limpiamente al Helipuerto de la Cima
        Vector3 p4Landing = ToWorld(-5.8f, y4, rampAxis);
        CreateFloorSlab(root.transform, "Descanso_Cima", p4Landing, new Vector3(3.8f, slabThick, 3.8f), towerRot, concreteMat);
        CreateSafePillarToGround(root.transform, "Pilar_DescansoCima", p4Landing, baseGroundY, darkTrimMat, tunelForbidden, 0.65f);

        // --- PLANTA 4 — HELIPUERTO DE LA CIMA (15m x 15m alineado exacto con la torre + marcas H amarillas) ---
        Vector3 p4Top = ToWorld(0f, y4, 0f);
        GameObject p4Group = CreateOrientedFloor(root.transform, "Planta_4_Helipuerto", p4Top, new Vector3(floorSize, slabThick, floorSize), towerRot, concreteMat, darkTrimMat,
            openSouthEast: false, openEastSouth: false, openNorthEast: false, openNorthWest: true);

        // Marcas tácticas pintadas "H" del Helipuerto (sin colliders)
        CreateDecalStrip(p4Group.transform, "Helipad_H_Left", new Vector3(-2.4f, 0.015f, 0f), new Vector3(0.55f, 0.03f, 6.4f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_H_Right", new Vector3(2.4f, 0.015f, 0f), new Vector3(0.55f, 0.03f, 6.4f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_H_Bar", new Vector3(0f, 0.015f, 0f), new Vector3(4.8f, 0.03f, 0.55f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_BorderN", new Vector3(0f, 0.015f, 5.4f), new Vector3(10.8f, 0.03f, 0.3f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_BorderS", new Vector3(0f, 0.015f, -5.4f), new Vector3(10.8f, 0.03f, 0.3f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_BorderE", new Vector3(5.4f, 0.015f, 0f), new Vector3(0.3f, 0.03f, 10.8f), helipadPaintMat);
        CreateDecalStrip(p4Group.transform, "Helipad_BorderW", new Vector3(-5.4f, 0.015f, 0f), new Vector3(0.3f, 0.03f, 10.8f), helipadPaintMat);

        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Helicopter_001.prefab", "Cima_Helicoptero",
            ToWorld(0.3f, y4, -0.5f), towerRot * Quaternion.Euler(0f, 35f, 0f), new Vector3(0.92f, 0.92f, 0.92f), root.transform, snapBottomToY: y4, colliderMode: ColliderMode.ExactMesh);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_003.prefab", "Cima_Suministros",
            ToWorld(-5.6f, y4, -5.6f), towerRot, Vector3.one, root.transform, snapBottomToY: y4, colliderMode: ColliderMode.PerMeshBoxes);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrel_005.prefab", "Cima_Barriles",
            ToWorld(5.6f, y4, -5.6f), towerRot, Vector3.one, root.transform, snapBottomToY: y4, colliderMode: ColliderMode.PerMeshBoxes);
        floors.Add(p4Top);

        // --- 4 COLUMNAS DE ACERO EN LAS 4 ESQUINAS EXACTAS DE LA TORRE (0 Z-fighting con muros) ---
        CreateSafePillarToGround(root.transform, "Columna_NE", ToWorld(7.05f, y4 + 0.05f, 7.05f), baseGroundY, darkTrimMat, tunelForbidden, 0.95f);
        CreateSafePillarToGround(root.transform, "Columna_NW", ToWorld(-7.05f, y4 + 0.05f, 7.05f), baseGroundY, darkTrimMat, tunelForbidden, 0.95f);
        CreateSafePillarToGround(root.transform, "Columna_SE", ToWorld(7.05f, y4 + 0.05f, -7.05f), baseGroundY, darkTrimMat, tunelForbidden, 0.95f);
        CreateSafePillarToGround(root.transform, "Columna_SW", ToWorld(-7.05f, y4 + 0.05f, -7.05f), baseGroundY, darkTrimMat, tunelForbidden, 0.95f);

        return floors;
    }

    private static void CreateDecalStrip(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        strip.name = name;
        strip.transform.SetParent(parent, false);
        strip.transform.localPosition = localPos;
        strip.transform.localRotation = Quaternion.identity;
        strip.transform.localScale = localScale;
        strip.isStatic = true;
        Collider c = strip.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        if (mat != null)
        {
            Renderer r = strip.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
    }

    private static void CreateFloorSlab(Transform parent, string name, Vector3 topCenter, Vector3 size, Quaternion rot, Material mat)
    {
        Vector3 blockCenter = topCenter - Vector3.up * (size.y * 0.5f);
        CreateSolidBlock(parent, name, blockCenter, size, rot, mat);
    }

    private static GameObject CreateOrientedFloor(
        Transform parent, string floorName, Vector3 topCenter, Vector3 size, Quaternion rot, Material concreteMat, Material trimMat,
        bool openSouthEast, bool openEastSouth, bool openNorthEast, bool openNorthWest)
    {
        GameObject floorGroup = new GameObject(floorName);
        floorGroup.transform.SetParent(parent, false);
        floorGroup.transform.position = topCenter;
        floorGroup.transform.rotation = rot;

        // Losa principal (cara superior exactamente en local Y = 0)
        CreateLocalSolidBlock(floorGroup.transform, $"{floorName}_Suelo", new Vector3(0f, -size.y * 0.5f, 0f), size, concreteMat);

        float hx = size.x * 0.5f;
        float hz = size.z * 0.5f;
        float colClearance = 0.98f; // Detener muros exactamente a 2cm de las columnas de esquina (0 Z-fighting!)
        float segX = hx - colClearance;
        float segZ = hz - colClearance;
        float wallH = 1.05f;
        float wallT = 0.34f;
        float wallY = wallH * 0.5f;

        void AddWall(string wName, Vector3 pos, Vector3 wSize)
        {
            CreateLocalSolidBlock(floorGroup.transform, wName, pos, wSize, concreteMat);
            CreateLocalSolidBlock(floorGroup.transform, $"{wName}_Cap", pos + Vector3.up * (wallH * 0.5f + 0.04f),
                new Vector3(wSize.x + 0.04f, 0.08f, wSize.z + 0.04f), trimMat);
        }

        // Lado Oeste (-X)
        AddWall("Muro_W_Sur", new Vector3(-hx + wallT * 0.5f, wallY, -segZ * 0.5f), new Vector3(wallT, wallH, segZ));
        if (!openNorthWest)
            AddWall("Muro_W_Norte", new Vector3(-hx + wallT * 0.5f, wallY, segZ * 0.5f), new Vector3(wallT, wallH, segZ));

        // Lado Sur (-Z)
        AddWall("Muro_S_Oeste", new Vector3(-segX * 0.5f, wallY, -hz + wallT * 0.5f), new Vector3(segX, wallH, wallT));
        if (!openSouthEast)
            AddWall("Muro_S_Este", new Vector3(segX * 0.5f, wallY, -hz + wallT * 0.5f), new Vector3(segX, wallH, wallT));

        // Lado Este (+X)
        if (!openEastSouth)
            AddWall("Muro_E_Sur", new Vector3(hx - wallT * 0.5f, wallY, -segZ * 0.5f), new Vector3(wallT, wallH, segZ));
        if (!openNorthEast)
            AddWall("Muro_E_Norte", new Vector3(hx - wallT * 0.5f, wallY, segZ * 0.5f), new Vector3(wallT, wallH, segZ));

        // Lado Norte (+Z)
        if (!openNorthWest)
            AddWall("Muro_N_Oeste", new Vector3(-segX * 0.5f, wallY, hz - wallT * 0.5f), new Vector3(segX, wallH, wallT));
        if (!openNorthEast)
            AddWall("Muro_N_Este", new Vector3(segX * 0.5f, wallY, hz - wallT * 0.5f), new Vector3(segX, wallH, wallT));

        return floorGroup;
    }

    private static void CreateLocalSolidBlock(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.localPosition = localPos;
        block.transform.localRotation = Quaternion.identity;
        block.transform.localScale = localScale;
        block.isStatic = true;
        if (mat != null)
        {
            Renderer r = block.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
    }

    private static void CreateSafePillarToGround(Transform parent, string name, Vector3 topPos, float groundY, Material mat, Bounds forbiddenTunnel, float thickness = 0.75f)
    {
        if (forbiddenTunnel.Contains(new Vector3(topPos.x, forbiddenTunnel.center.y, topPos.z)))
            return;

        float height = Mathf.Max(1f, topPos.y - groundY + 1.5f);
        Vector3 midPos = new Vector3(topPos.x, topPos.y - height * 0.5f, topPos.z);
        CreateSolidBlock(parent, name, midPos, new Vector3(thickness, height, thickness), Quaternion.identity, mat);
    }

    private static void CreateRampBetween(Transform parent, string rampName, Vector3 startPos, Vector3 endPos, float width, Material concreteMat, Material trimMat, bool addCurbs = false)
    {
        Vector3 diff = endPos - startPos;
        float thickness = 0.44f;
        float horizDist = new Vector2(diff.x, diff.z).magnitude;
        float totalDist = diff.magnitude;
        float cosSlope = totalDist > 0.01f ? Mathf.Clamp(horizDist / totalDist, 0.5f, 1f) : 1f;

        // Longitud exacta y compensación vertical por coseno para empalmar a ras SIN picos sobresaliendo
        float length = totalDist + 0.12f;
        Vector3 mid = (startPos + endPos) * 0.5f - Vector3.up * ((thickness * 0.5f) / cosSlope);
        Quaternion rot = Quaternion.LookRotation(diff.normalized, Vector3.up);

        CreateSolidBlock(parent, rampName, mid, new Vector3(width, thickness, length), rot, concreteMat);

        if (addCurbs)
        {
            Vector3 right = rot * Vector3.right;
            Vector3 up = rot * Vector3.up;
            float curbOffset = width * 0.5f - 0.12f;
            CreateSolidBlock(parent, $"{rampName}_BordilloL", mid - right * curbOffset + up * 0.38f, new Vector3(0.22f, 0.42f, length), rot, trimMat);
            CreateSolidBlock(parent, $"{rampName}_BordilloR", mid + right * curbOffset + up * 0.38f, new Vector3(0.22f, 0.42f, length), rot, trimMat);
        }
    }

    private static GameObject CreateSolidBlock(Transform parent, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.position = pos;
        block.transform.rotation = rot;
        block.transform.localScale = scale;
        block.isStatic = true;

        if (mat != null)
        {
            Renderer r = block.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
        return block;
    }

    private static List<OccupiedZone> BuildBaseOccupiedRegistry(Bounds tunelBounds, Vector3 refugioAnchor)
    {
        List<OccupiedZone> zones = new List<OccupiedZone>();

        // 1. Registrar toda la huella del túnel (3 círculos a lo largo de su eje mayor)
        Vector3 tSize = tunelBounds.size;
        Vector3 majorAxis = tSize.x >= tSize.z ? Vector3.right : Vector3.forward;
        float halfLen = Mathf.Max(tSize.x, tSize.z) * 0.42f;
        float tubeRad = Mathf.Min(tSize.x, tSize.z) * 0.55f + 1.8f;
        RegisterZone(zones, tunelBounds.center - majorAxis * halfLen, tubeRad, "Tunel_A");
        RegisterZone(zones, tunelBounds.center, tubeRad, "Tunel_B");
        RegisterZone(zones, tunelBounds.center + majorAxis * halfLen, tubeRad, "Tunel_C");

        // 2. Registrar Refugio + Armería completo
        RegisterZone(zones, refugioAnchor, 7.2f, "ArmeriaRefugio");

        // 3. Registrar Escaleras y TODAS las piezas de Plataformas y EdificioVertical
        RegisterGroupRenderers(zones, "Stairs", 2.0f);
        RegisterGroupRenderers(zones, "Plataformas", 1.2f);
        RegisterGroupRenderers(zones, "EdificioVertical", 2.2f);

        return zones;
    }

    private static void RegisterGroupRenderers(List<OccupiedZone> zones, string groupName, float pad)
    {
        GameObject group = GameObject.Find(groupName);
        if (group == null) return;

        foreach (Renderer r in group.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            float rad = Mathf.Max(r.bounds.extents.x, r.bounds.extents.z);
            if (rad < 0.35f) continue;
            RegisterZone(zones, r.bounds.center, rad + pad, $"{groupName}_{r.name}");
        }
    }

    private static void RegisterZone(List<OccupiedZone> zones, Vector3 worldPos, float radius, string label)
    {
        zones.Add(new OccupiedZone
        {
            center = new Vector2(worldPos.x, worldPos.z),
            radius = Mathf.Max(0.5f, radius),
            label = label
        });
    }

    /// <summary>
    /// Comprueba estrictamente que un punto del valle tenga terreno llano en sus 9 muestras
    /// (centro + 8 puntos del perímetro, NUNCA tocando montañas) y 0 solapes con otras estructuras.
    /// </summary>
    private static bool IsSpotStrictlyFlatAndClear(
        Vector3 pos, float radius, List<OccupiedZone> occupied, float baseValleyY, float extraMargin)
    {
        Vector2 p2 = new Vector2(pos.x, pos.z);

        // 1. Verificar separación libre de TODAS las zonas ocupadas
        foreach (OccupiedZone z in occupied)
        {
            float minAllowed = radius + z.radius + extraMargin;
            if (Vector2.Distance(p2, z.center) < minAllowed)
                return false;
        }

        // 2. Verificar llanura del terreno en centro + 8 puntos alrededor (evita laderas y montañas!)
        float minH = float.MaxValue;
        float maxH = float.MinValue;
        float checkRad = radius + 1.6f;

        for (int i = -1; i < 8; i++)
        {
            Vector3 sample = pos;
            if (i >= 0)
            {
                float ang = i * (Mathf.PI * 2f / 8f);
                sample += new Vector3(Mathf.Cos(ang) * checkRad, 0f, Mathf.Sin(ang) * checkRad);
            }

            float h = GetTerrainY(sample);
            if (Mathf.Abs(h - baseValleyY) > 1.45f)
                return false;
            if (h < minH) minH = h;
            if (h > maxH) maxH = h;
        }

        return (maxH - minH) <= 0.9f;
    }

    private static bool TryFindClearFlatSpot(
        Vector3 desired, float radius, List<OccupiedZone> occupied, float baseValleyY,
        out Vector3 foundPos, float maxSearchRadius = 32f, float extraMargin = 2.4f)
    {
        for (float ring = 0f; ring <= maxSearchRadius; ring += 2.0f)
        {
            int steps = ring < 0.1f ? 1 : 16;
            for (int i = 0; i < steps; i++)
            {
                float angle = (i / (float)steps) * Mathf.PI * 2f;
                Vector3 candidate = desired + new Vector3(Mathf.Cos(angle) * ring, 0f, Mathf.Sin(angle) * ring);

                if (IsSpotStrictlyFlatAndClear(candidate, radius, occupied, baseValleyY, extraMargin))
                {
                    foundPos = new Vector3(candidate.x, GetTerrainY(candidate), candidate.z);
                    return true;
                }
            }
        }

        foundPos = Vector3.zero;
        return false;
    }

    private static bool TryPlaceValleyProp(
        string prefabPath, string objName, Vector3 desiredPos, Quaternion rot, Vector3 scale,
        float estimatedRadius, Transform parent, List<OccupiedZone> occupied, float baseValleyY,
        ColliderMode colliderMode, out Vector3 placedPos, float extraMargin = 3.2f)
    {
        placedPos = Vector3.zero;
        if (!TryFindClearFlatSpot(desiredPos, estimatedRadius, occupied, baseValleyY, out Vector3 clearPos, 30f, extraMargin))
            return false;

        GameObject obj = SpawnSolidProp(prefabPath, objName, clearPos, rot, scale, parent,
            snapBottomToY: clearPos.y, colliderMode: colliderMode);
        if (obj == null) return false;

        Bounds b = GetCombinedBounds(obj);
        float realRad = Mathf.Max(estimatedRadius, Mathf.Max(b.extents.x, b.extents.z));
        RegisterZone(occupied, b.center, realRad, objName);
        placedPos = new Vector3(clearPos.x, clearPos.y, clearPos.z);
        return true;
    }

    private static List<Vector3> SetupGroundMilitaryProps(
        Vector3 tunelCenter, Bounds tunelBounds, Vector3 refugioPos, Vector3 stairsCenter,
        bool hasUpperTerrace, Bounds upperTerraceBounds,
        Vector3 valleyForward, Vector3 valleySide, List<OccupiedZone> occupiedZones,
        Material concreteMat, Material darkTrimMat)
    {
        GameObject oldBase = GameObject.Find("BaseMilitarProps");
        if (oldBase != null) Object.DestroyImmediate(oldBase);
        GameObject oldCamp = GameObject.Find("CampamentoMilitarEste");
        if (oldCamp != null) Object.DestroyImmediate(oldCamp);
        GameObject oldTerrace = GameObject.Find("TerrazaP1Props");
        if (oldTerrace != null) Object.DestroyImmediate(oldTerrace);

        GameObject baseRoot = new GameObject("BaseMilitarProps");
        GameObject campRoot = new GameObject("CampamentoMilitarEste");
        List<Vector3> outpostLandmarks = new List<Vector3>();

        float baseValleyY = GetTerrainY(tunelCenter);

        // ================= SECTOR 2: PATIO OESTE Y FLANCO DEL TÚNEL =================
        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Hummer_003.prefab",
            "Hummer_Tactico", tunelCenter - valleySide * 13.5f - valleyForward * 2.5f,
            Quaternion.LookRotation(valleyForward + valleySide * 0.35f), new Vector3(1.85f, 1.85f, 1.85f),
            3.2f, baseRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container1.prefab",
            "ContenedorMilitar_Patio", tunelCenter - valleySide * 12.0f + valleyForward * 7.5f,
            Quaternion.LookRotation(valleySide), Vector3.one,
            3.5f, baseRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab",
            "Cobertura_Patio1", tunelCenter - valleySide * 8.5f - valleyForward * 10.5f,
            Quaternion.LookRotation(valleyForward), Vector3.one,
            1.8f, baseRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Hedgehog_001.prefab",
            "ErizoAntitanque_Oeste", tunelCenter - valleySide * 8.0f + valleyForward * 1.5f,
            Quaternion.Euler(0f, 25f, 0f), new Vector3(1.3f, 1.3f, 1.3f),
            1.3f, baseRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        // ================= SECTOR 3: CAMPAMENTO MILITAR ESTE (0 SOLAPES, 0 MONTAÑAS, 0 FLOTANTES) =================
        if (TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Buildings/Tower_003.prefab",
            "TorreVigilancia_Este", tunelCenter + valleySide * 13.0f - valleyForward * 1.5f,
            Quaternion.LookRotation(-valleySide), Vector3.one,
            3.2f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.ExactMesh, out Vector3 towerPlaced))
        {
            outpostLandmarks.Add(towerPlaced);
        }

        if (TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Tank_006.prefab",
            "TanqueMilitar_Campamento", tunelCenter + valleySide * 22.0f - valleyForward * 5.0f,
            Quaternion.LookRotation(-valleySide * 0.85f - valleyForward * 0.5f), new Vector3(1.45f, 1.45f, 1.45f),
            4.2f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out Vector3 tankPlaced))
        {
            outpostLandmarks.Add(tankPlaced);
        }

        if (TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Buildings/Tent_002.prefab",
            "Barracon_Campamento", tunelCenter + valleySide * 16.0f - valleyForward * 14.0f,
            Quaternion.LookRotation(-valleySide + valleyForward * 0.3f), new Vector3(1.4f, 1.3f, 1.4f),
            4.5f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.ExactMesh, out Vector3 tentPlaced))
        {
            outpostLandmarks.Add(tentPlaced);
        }

        if (TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Buildings/Radiostation_001.prefab",
            "EstacionRadio_Campamento", tunelCenter + valleySide * 25.0f + valleyForward * 4.5f,
            Quaternion.LookRotation(-valleySide - valleyForward * 0.25f), new Vector3(1.25f, 1.25f, 1.25f),
            3.5f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out Vector3 radioPlaced))
        {
            outpostLandmarks.Add(radioPlaced);
        }

        TryPlaceValleyProp("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container3.prefab",
            "Contenedor_Campamento", tunelCenter + valleySide * 14.5f + valleyForward * 9.5f,
            Quaternion.LookRotation(valleyForward), Vector3.one,
            3.5f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab",
            "Cobertura_EntradaEste", tunelCenter + valleySide * 9.5f - valleyForward * 8.0f,
            Quaternion.LookRotation(valleyForward - valleySide * 0.3f), Vector3.one,
            1.8f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Generator_004.prefab",
            "Generador_Campamento", tunelCenter + valleySide * 24.0f - valleyForward * 14.0f,
            Quaternion.Euler(0f, 40f, 0f), new Vector3(1.25f, 1.25f, 1.25f),
            2.2f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        TryPlaceValleyProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Tires_001.prefab",
            "Neumaticos_Campamento", tunelCenter + valleySide * 11.5f + valleyForward * 4.0f,
            Quaternion.Euler(0f, 15f, 0f), new Vector3(1.25f, 1.25f, 1.25f),
            1.6f, campRoot.transform, occupiedZones, baseValleyY, ColliderMode.PerMeshBoxes, out _);

        // ================= TERRAZA ELEVADA P1 EXISTENTE (TERMINADA CON 4 PILARES SÓLIDOS Y COBERTURA) =================
        if (hasUpperTerrace)
        {
            GameObject terraceRoot = new GameObject("TerrazaP1Props");
            float tTopY = upperTerraceBounds.max.y;
            float tBotY = upperTerraceBounds.min.y;
            Vector3 tCenter = new Vector3(upperTerraceBounds.center.x, tTopY, upperTerraceBounds.center.z);
            Bounds noTunel = tunelBounds;
            noTunel.Expand(new Vector3(1.5f, 30f, 1.5f));

            // 4 pilares de acero estructurales sujetando la terraza hasta el suelo (ya no flota en el aire!)
            float px = Mathf.Max(1.5f, upperTerraceBounds.extents.x - 0.7f);
            float pz = Mathf.Max(1.5f, upperTerraceBounds.extents.z - 0.7f);
            Vector3[] corners =
            {
                new Vector3(tCenter.x + px, tBotY + 0.1f, tCenter.z + pz),
                new Vector3(tCenter.x - px, tBotY + 0.1f, tCenter.z + pz),
                new Vector3(tCenter.x + px, tBotY + 0.1f, tCenter.z - pz),
                new Vector3(tCenter.x - px, tBotY + 0.1f, tCenter.z - pz)
            };
            for (int i = 0; i < corners.Length; i++)
            {
                CreateSafePillarToGround(terraceRoot.transform, $"TerrazaP1_Pilar{i + 1}", corners[i], GetTerrainY(corners[i]), darkTrimMat, noTunel, 0.85f);
            }

            SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "TerrazaP1_Cobertura",
                tCenter - valleyForward * 1.8f, Quaternion.LookRotation(-valleyForward), Vector3.one,
                terraceRoot.transform, snapBottomToY: tTopY, colliderMode: ColliderMode.PerMeshBoxes);

            SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_005.prefab", "TerrazaP1_Cajas",
                tCenter + valleyForward * 2.2f - valleySide * 2.2f, Quaternion.Euler(0f, 25f, 0f), Vector3.one,
                terraceRoot.transform, snapBottomToY: tTopY, colliderMode: ColliderMode.PerMeshBoxes);
        }

        return outpostLandmarks;
    }

    private static void DistributeCoinsAcrossFloors(
        Vector3 tunelCenter, Vector3 stairsCenter, float p1TopY,
        bool hasUpperTerrace, Bounds upperTerraceBounds,
        List<Vector3> floorCenters, List<Vector3> outpostLandmarks, List<OccupiedZone> occupiedZones,
        Vector3 valleyForward, Vector3 valleySide)
    {
        GameObject oldCoins = GameObject.Find("MonedasVerticales");
        if (oldCoins != null) Object.DestroyImmediate(oldCoins);

        GameObject bronzeTemplate = FindFirstCoinInGroup("MonedasBronze");
        GameObject silverTemplate = FindFirstCoinInGroup("MonedasPlata");
        GameObject goldTemplate = FindFirstCoinInGroup("MonedasOro");

        if (bronzeTemplate == null && silverTemplate == null && goldTemplate == null)
            return;

        if (silverTemplate == null) silverTemplate = bronzeTemplate ?? goldTemplate;
        if (goldTemplate == null) goldTemplate = silverTemplate ?? bronzeTemplate;
        if (bronzeTemplate == null) bronzeTemplate = silverTemplate ?? goldTemplate;

        GameObject root = new GameObject("MonedasVerticales");
        float baseValleyY = GetTerrainY(tunelCenter);

        Transform p2Tr = GameObject.Find("Planta_2")?.transform;
        Transform p3Tr = GameObject.Find("Planta_3")?.transform;
        Transform p4Tr = GameObject.Find("Planta_4_Helipuerto")?.transform;

        // SECTOR 2 (Patio Oeste y camino al Campamento) -> Bronce (1) estrictamente sobre terreno libre
        SpawnClearGroundCoin(bronzeTemplate, tunelCenter - valleySide * 9.5f - valleyForward * 6.5f, 1, root.transform, "Coin_PatioOeste_1", occupiedZones, baseValleyY);
        SpawnClearGroundCoin(bronzeTemplate, tunelCenter - valleySide * 9.0f + valleyForward * 4.5f, 1, root.transform, "Coin_PatioOeste_2", occupiedZones, baseValleyY);
        SpawnClearGroundCoin(bronzeTemplate, tunelCenter + valleySide * 7.5f - valleyForward * 4.5f, 1, root.transform, "Coin_CaminoEste_1", occupiedZones, baseValleyY);
        SpawnClearGroundCoin(bronzeTemplate, tunelCenter + valleySide * 8.0f + valleyForward * 5.0f, 1, root.transform, "Coin_CaminoEste_2", occupiedZones, baseValleyY);

        // SECTOR 3 (Campamento Militar Este) -> Plata (2) strictly on flat open ground (NEVER floating on roofs!)
        if (outpostLandmarks != null)
        {
            for (int i = 0; i < Mathf.Min(outpostLandmarks.Count, 4); i++)
            {
                Vector3 desired = outpostLandmarks[i] - valleySide * 4.5f;
                SpawnClearGroundCoin(silverTemplate, desired, 2, root.transform, $"Coin_Camp_{i + 1}", occupiedZones, baseValleyY);
            }
        }

        // TERRAZA ELEVADA P1 (Planta 1 existente) -> Plata (2)
        if (hasUpperTerrace)
        {
            Vector3 tBase = new Vector3(upperTerraceBounds.center.x, upperTerraceBounds.max.y + 1.15f, upperTerraceBounds.center.z);
            SpawnCoin(silverTemplate, tBase + valleySide * 2.2f, 2, root.transform, "Coin_TerrazaP1_1");
            SpawnCoin(silverTemplate, tBase - valleySide * 2.2f + valleyForward * 1.5f, 2, root.transform, "Coin_TerrazaP1_2");
        }
        else
        {
            Vector3 p1Base = new Vector3(stairsCenter.x, p1TopY + 1.15f, stairsCenter.z);
            SpawnCoin(silverTemplate, p1Base - valleySide * 2.0f, 2, root.transform, "Coin_P1_1");
        }

        // PLANTA 2 -> Plata (3)
        if (p2Tr != null)
        {
            SpawnCoin(silverTemplate, p2Tr.TransformPoint(new Vector3(0.5f, 1.15f, 0.5f)), 3, root.transform, "Coin_P2_Centro");
            SpawnCoin(silverTemplate, p2Tr.TransformPoint(new Vector3(-3.8f, 1.15f, 4.2f)), 3, root.transform, "Coin_P2_NW");
        }

        // PLANTA 3 -> Oro (4)
        if (p3Tr != null)
        {
            SpawnCoin(goldTemplate, p3Tr.TransformPoint(new Vector3(3.6f, 1.15f, 0.5f)), 4, root.transform, "Coin_P3_Este");
            SpawnCoin(goldTemplate, p3Tr.TransformPoint(new Vector3(-0.5f, 1.15f, 4.0f)), 4, root.transform, "Coin_P3_Norte");
        }

        // PLANTA 4 — HELIPUERTO 15x15m (4 esquinas exteriores limpias lejos del helicóptero) -> Oro (5)
        if (p4Tr != null)
        {
            SpawnCoin(goldTemplate, p4Tr.TransformPoint(new Vector3(-5.8f, 1.2f, 5.6f)), 5, root.transform, "Coin_Cima_NW");
            SpawnCoin(goldTemplate, p4Tr.TransformPoint(new Vector3(5.8f, 1.2f, 5.6f)), 5, root.transform, "Coin_Cima_NE");
            SpawnCoin(goldTemplate, p4Tr.TransformPoint(new Vector3(-5.8f, 1.2f, -2.5f)), 5, root.transform, "Coin_Cima_SW");
            SpawnCoin(goldTemplate, p4Tr.TransformPoint(new Vector3(5.8f, 1.2f, -2.5f)), 5, root.transform, "Coin_Cima_SE");
        }

        // Mejorar el rango cilíndrico e imán de TODAS las monedas de la escena (incluidas las originales)
        foreach (Coin c in Object.FindObjectsByType<Coin>(FindObjectsSortMode.None))
        {
            c.pickupRange = 2.2f;
            c.magnetRange = 4.4f;
            c.magnetSpeed = 18f;
            EditorUtility.SetDirty(c);
        }
    }

    private static void SpawnClearGroundCoin(
        GameObject template, Vector3 desiredPos, int value, Transform parent, string name,
        List<OccupiedZone> occupiedZones, float baseValleyY)
    {
        if (TryFindClearFlatSpot(desiredPos, 0.9f, occupiedZones, baseValleyY, out Vector3 clearPos, 18f, extraMargin: 1.2f))
        {
            SpawnCoin(template, clearPos + Vector3.up * 1.15f, value, parent, name);
        }
    }

    private static GameObject FindFirstCoinInGroup(string groupName)
    {
        GameObject group = GameObject.Find(groupName);
        if (group == null) return null;
        Coin c = group.GetComponentInChildren<Coin>(true);
        return c != null ? c.gameObject : null;
    }

    private static void SpawnCoin(GameObject template, Vector3 pos, int value, Transform parent, string name)
    {
        if (template == null) return;
        GameObject coinObj = Object.Instantiate(template, pos, template.transform.rotation, parent);
        coinObj.name = name;
        coinObj.SetActive(true);
        Coin coin = coinObj.GetComponent<Coin>();
        if (coin != null)
        {
            coin.value = value;
            coin.pickupRange = 2.2f;
            coin.magnetRange = 4.4f;
            coin.magnetSpeed = 18f;
        }
    }

    private static GameObject SpawnSolidProp(
        string prefabPath, string objName, Vector3 pos, Quaternion rot, Vector3 scale, Transform parent,
        float? snapBottomToY = null, ColliderMode colliderMode = ColliderMode.ExactMesh, bool markNotWalkable = true)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return null;

        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        obj.name = objName;
        obj.transform.position = pos;
        obj.transform.rotation = rot;
        obj.transform.localScale = scale;

        if (snapBottomToY.HasValue)
            AlignObjectBottomToY(obj, snapBottomToY.Value);

        AddSolidColliders(obj, colliderMode);
        if (markNotWalkable)
            MarkNotWalkableForNavMesh(obj);

        return obj;
    }

    private static void AlignObjectBottomToY(GameObject obj, float targetY)
    {
        Bounds b = GetCombinedBounds(obj);
        float deltaY = targetY - b.min.y;
        obj.transform.position += Vector3.up * deltaY;
    }

    private static void MarkNotWalkableForNavMesh(GameObject root)
    {
        if (root == null) return;
        NavMeshModifier mod = root.GetComponent<NavMeshModifier>();
        if (mod == null) mod = root.AddComponent<NavMeshModifier>();
        mod.overrideArea = true;
        mod.area = 1; // Built-in "Not Walkable" -> evita islas de NavMesh sobre techos de tanques/tiendas/contenedores
        mod.applyToChildren = true;
        EditorUtility.SetDirty(mod);
    }

    private static void AddSolidColliders(GameObject root, ColliderMode mode = ColliderMode.ExactMesh)
    {
        // Si es PerMeshBoxes sobre un prefab con MeshColliders rotos (ej. Container1/2/3), desempaquetar para que Unity guarde los BoxColliders limpiamente
        if (mode == ColliderMode.PerMeshBoxes && PrefabUtility.IsPartOfPrefabInstance(root))
        {
            bool hasBrokenMeshCol = false;
            foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc.sharedMesh == null) { hasBrokenMeshCol = true; break; }
            }
            if (hasBrokenMeshCol)
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        }

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;

            if (mode == ColliderMode.PerMeshBoxes)
            {
                // Desactivar cualquier MeshCollider roto y usar BoxCollider exacto por pieza (ignorando antenas finas)
                MeshCollider existingMc = mf.GetComponent<MeshCollider>();
                if (existingMc != null)
                {
                    if (existingMc.sharedMesh == null)
                        existingMc.enabled = false;
                    else
                        existingMc.enabled = false; // el BoxCollider por pieza es más sólido y fiable
                }

                Bounds mb = mf.sharedMesh.bounds;
                Vector3 sz = mb.size;
                // Ignorar piezas diminutas o antenas ultrafinas que crearían cajas raras en el aire
                if (sz.x < 0.08f && sz.z < 0.08f) continue;

                BoxCollider box = mf.GetComponent<BoxCollider>();
                if (box == null) box = mf.gameObject.AddComponent<BoxCollider>();
                box.center = mb.center;
                box.size = sz;
                box.isTrigger = false;
                box.enabled = true;
                EditorUtility.SetDirty(box);
            }
            else
            {
                MeshCollider existingMc = mf.GetComponent<MeshCollider>();
                if (existingMc != null)
                {
                    if (existingMc.sharedMesh == null)
                        existingMc.sharedMesh = mf.sharedMesh;
                    existingMc.isTrigger = false;
                    existingMc.enabled = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(existingMc);
                    EditorUtility.SetDirty(existingMc);
                }
                else if (mf.GetComponent<Collider>() == null)
                {
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = false;
                    mc.isTrigger = false;
                    EditorUtility.SetDirty(mc);
                }
            }
        }
    }

    private static void BakeNavMesh()
    {
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        foreach (NavMeshSurface surface in surfaces)
        {
            if (surface != null)
            {
                surface.BuildNavMesh();
                EditorUtility.SetDirty(surface);
            }
        }
    }

    private static void SetupSwatEnemiesAndWaves(
        GameObject bulletPistol, GameObject bulletRifle, GameObject bulletSniper,
        Vector3 tunelCenter, Vector3 stairsCenter, float p1TopY,
        bool hasUpperTerrace, Bounds upperTerraceBounds,
        List<Vector3> floorCenters, List<Vector3> outpostLandmarks, List<OccupiedZone> occupiedZones,
        Vector3 valleySide, SummitExtractionZone extractionZone)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Enemies"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Enemies");

        // Velocidades realistas y suaves (patrulla calmada + trote táctico sin tirones ni carreras bruscas)
        GameObject smgPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_SMG.prefab",
            "SWAT Asalto",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_1.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/SMG_Q.prefab",
            bulletPistol,
            maxHp: 75f, reward: 2, patrolSpeed: 1.7f, chaseSpeed: 3.3f, vision: 28f, shootRange: 17f,
            fireInterval: 0.95f, bulletDamage: 10f, bulletSpeed: 42f, aimSpread: 3.5f, patrolRadius: 5.5f
        );

        GameObject riflePrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Rifle.prefab",
            "SWAT Comando",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_2.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/AR_W_Black.prefab",
            bulletRifle,
            maxHp: 110f, reward: 3, patrolSpeed: 1.55f, chaseSpeed: 3.0f, vision: 34f, shootRange: 23f,
            fireInterval: 1.35f, bulletDamage: 16f, bulletSpeed: 50f, aimSpread: 2.2f, patrolRadius: 4.5f
        );

        GameObject sniperPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Sniper.prefab",
            "SWAT Francotirador",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_3.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/Recon_M.prefab",
            bulletSniper,
            maxHp: 90f, reward: 5, patrolSpeed: 1.35f, chaseSpeed: 2.5f, vision: 48f, shootRange: 40f,
            fireInterval: 2.3f, bulletDamage: 26f, bulletSpeed: 72f, aimSpread: 0.8f, patrolRadius: 3.2f
        );

        GameObject oldSquad = GameObject.Find("EnemigosSWAT");
        if (oldSquad != null) Object.DestroyImmediate(oldSquad);

        GameObject squadRoot = new GameObject("EnemigosSWAT");
        float baseValleyY = GetTerrainY(tunelCenter);

        Transform p2Tr = GameObject.Find("Planta_2")?.transform;
        Transform p3Tr = GameObject.Find("Planta_3")?.transform;
        Transform p4Tr = GameObject.Find("Planta_4_Helipuerto")?.transform;

        List<Vector3> waveSpawnPoints = new List<Vector3>();

        // SECTOR 2: Patio Oeste (estrictamente sobre suelo libre del NavMesh, NUNCA encima de vehículos)
        if (TryFindClearFlatSpot(tunelCenter - valleySide * 9.0f, 1.2f, occupiedZones, baseValleyY, out Vector3 spOeste, 18f, 1.4f))
        {
            waveSpawnPoints.Add(spOeste);
            SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_PatioOeste", spOeste, squadRoot.transform, spOeste.y);
        }

        // SECTOR 3: Campamento Militar Este (2 SWAT en suelo libre entre los puntos del campamento)
        Vector3 campDesired1 = (outpostLandmarks != null && outpostLandmarks.Count > 0)
            ? outpostLandmarks[0] - valleySide * 5.0f
            : tunelCenter + valleySide * 10.5f;
        if (TryFindClearFlatSpot(campDesired1, 1.2f, occupiedZones, baseValleyY, out Vector3 spCamp1, 22f, 1.4f))
        {
            waveSpawnPoints.Add(spCamp1);
            SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_Campamento1", spCamp1, squadRoot.transform, spCamp1.y);
        }

        Vector3 campDesired2 = (outpostLandmarks != null && outpostLandmarks.Count > 1)
            ? outpostLandmarks[1] - valleySide * 5.0f
            : tunelCenter + valleySide * 15.0f;
        if (TryFindClearFlatSpot(campDesired2, 1.2f, occupiedZones, baseValleyY, out Vector3 spCamp2, 22f, 1.4f))
        {
            waveSpawnPoints.Add(spCamp2);
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Comando_Campamento2", spCamp2, squadRoot.transform, spCamp2.y);
        }

        // TERRAZA P1 (Defensor en la gran terraza elevada existente o encima de las escaleras)
        Vector3 sp1 = hasUpperTerrace
            ? new Vector3(upperTerraceBounds.center.x, upperTerraceBounds.max.y + 0.1f, upperTerraceBounds.center.z)
            : new Vector3(stairsCenter.x, p1TopY + 0.1f, stairsCenter.z);
        waveSpawnPoints.Add(sp1);
        SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_TerrazaP1", sp1, squadRoot.transform, sp1.y);

        // PLANTA 2
        if (p2Tr != null)
        {
            Vector3 sp2 = p2Tr.TransformPoint(new Vector3(2.4f, 0.15f, 1.8f));
            waveSpawnPoints.Add(sp2);
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Comando_P2", sp2, squadRoot.transform, sp2.y);
        }

        // PLANTA 3
        if (p3Tr != null)
        {
            Vector3 sp3 = p3Tr.TransformPoint(new Vector3(2.6f, 0.15f, 1.8f));
            waveSpawnPoints.Add(sp3);
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Comando_P3", sp3, squadRoot.transform, sp3.y);
        }

        // PLANTA 4 — HELIPUERTO 15x15m (bien separados del helicóptero en NavMesh libre)
        if (p4Tr != null)
        {
            Vector3 sp4a = p4Tr.TransformPoint(new Vector3(-5.2f, 0.15f, 4.5f));
            Vector3 sp4b = p4Tr.TransformPoint(new Vector3(5.2f, 0.15f, 4.5f));
            waveSpawnPoints.Add(sp4a);
            waveSpawnPoints.Add(sp4b);
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Jefe_Cima", sp4a, squadRoot.transform, sp4a.y);
            SpawnEnemyOnNavMesh(sniperPrefab, "SWAT_Franco_Cima", sp4b, squadRoot.transform, sp4b.y);
        }

        // Configurar WaveManager en GameManager (o en objeto propio)
        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm == null)
        {
            GameObject host = gm != null ? gm.gameObject : new GameObject("WaveManager");
            wm = host.AddComponent<WaveManager>();
        }

        wm.totalWaves = 3;
        wm.timeBetweenWaves = 4f;
        wm.bonusTimePerWave = 35f;
        wm.smgEnemyPrefab = smgPrefab;
        wm.rifleEnemyPrefab = riflePrefab;
        wm.sniperEnemyPrefab = sniperPrefab;
        wm.spawnPoints = waveSpawnPoints;
        wm.extractionZone = extractionZone;
        EditorUtility.SetDirty(wm);
    }

    private static GameObject CreateSwatEnemyPrefab(
        string savePath,
        string displayName,
        string characterPrefabPath,
        string weaponPrefabPath,
        GameObject bulletPrefab,
        float maxHp, int reward, float patrolSpeed, float chaseSpeed, float vision, float shootRange,
        float fireInterval, float bulletDamage, float bulletSpeed, float aimSpread, float patrolRadius)
    {
        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(savePath));
        root.tag = "Enemy";

        // Rigidbody cinemático SIN interpolación (CRÍTICO: Interpolate pelea con NavMeshAgent y provoca vibraciones/bloqueos!)
        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.speed = patrolSpeed;
        agent.acceleration = 4.8f;
        agent.angularSpeed = 180f;
        agent.autoBraking = true;
        agent.radius = 0.45f;
        agent.height = 1.9f;
        agent.stoppingDistance = 0.25f;

        CapsuleCollider bodyCol = root.AddComponent<CapsuleCollider>();
        bodyCol.center = new Vector3(0f, 0.98f, 0f);
        bodyCol.radius = 0.50f;
        bodyCol.height = 1.95f;
        bodyCol.isTrigger = false;

        SphereCollider meleeTrigger = root.AddComponent<SphereCollider>();
        meleeTrigger.center = new Vector3(0f, 1.0f, 0f);
        meleeTrigger.radius = 1.25f;
        meleeTrigger.isTrigger = true;

        // Modelo SWAT 3D
        GameObject charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(characterPrefabPath);
        if (charPrefab != null)
        {
            GameObject charObj = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab, root.transform);
            charObj.name = "SWAT_Model";
            charObj.transform.localPosition = Vector3.zero;
            charObj.transform.localRotation = Quaternion.identity;
            charObj.transform.localScale = Vector3.one;

            foreach (Collider c in charObj.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }

        // Arma 3D del SWAT bien visible al frente en su costado derecho (apuntando hacia +Z)
        GameObject weaponMount = new GameObject("EnemyWeapon");
        weaponMount.transform.SetParent(root.transform, false);
        weaponMount.transform.localPosition = new Vector3(0.32f, 1.18f, 0.35f);
        weaponMount.transform.localRotation = Quaternion.identity;

        GameObject wpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(weaponPrefabPath);
        if (wpPrefab != null)
        {
            GameObject wpObj = (GameObject)PrefabUtility.InstantiatePrefab(wpPrefab, weaponMount.transform);
            wpObj.name = "WeaponModel";
            wpObj.transform.localPosition = Vector3.zero;
            wpObj.transform.localRotation = Quaternion.identity;
            wpObj.transform.localScale = new Vector3(1.35f, 1.35f, 1.35f);

            foreach (Collider c in wpObj.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }

        GameObject fpObj = new GameObject("FirePoint");
        fpObj.transform.SetParent(weaponMount.transform, false);
        fpObj.transform.localPosition = new Vector3(0f, 0.08f, 0.75f);
        fpObj.transform.localRotation = Quaternion.identity;

        GameObject lightObj = new GameObject("MuzzleLight");
        lightObj.transform.SetParent(fpObj.transform, false);
        lightObj.transform.localPosition = Vector3.zero;
        Light muzzleLight = lightObj.AddComponent<Light>();
        muzzleLight.type = LightType.Point;
        muzzleLight.color = new Color(1f, 0.5f, 0.1f);
        muzzleLight.range = 4.5f;
        muzzleLight.intensity = 4.5f;
        muzzleLight.enabled = false;

        EnemyHealthBar healthBar = CreateWorldHealthBar(root.transform);

        EnemyHealth health = root.AddComponent<EnemyHealth>();
        health.enemyName = displayName;
        health.maxSalud = maxHp;
        health.salud = maxHp;
        health.coinReward = reward;
        health.healthBar = healthBar;
        GameObject impactFx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ImpactFX.prefab");
        if (impactFx != null) health.deathEffectPrefab = impactFx;

        EnemyAI ai = root.AddComponent<EnemyAI>();
        ai.agent = agent;
        ai.patrolSpeed = patrolSpeed;
        ai.chaseSpeed = chaseSpeed;
        ai.visionRange = vision;
        ai.enablePatrol = true;
        ai.patrolRadius = patrolRadius;
        ai.canShoot = true;
        ai.shootRange = shootRange;
        ai.bulletPrefab = bulletPrefab;
        ai.firePoint = fpObj.transform;
        ai.fireInterval = fireInterval;
        ai.bulletDamage = bulletDamage;
        ai.bulletSpeed = bulletSpeed;
        ai.aimSpread = aimSpread;
        ai.muzzleLight = muzzleLight;

        // Animación procedural completa (elimina T-Pose, anima caminar/correr/apuntar/retroceso)
        EnemyProceduralAnimator procAnim = root.AddComponent<EnemyProceduralAnimator>();
        procAnim.weaponMount = weaponMount.transform;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, savePath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static EnemyHealthBar CreateWorldHealthBar(Transform parent)
    {
        GameObject canvasObj = new GameObject("EnemyHealthCanvas");
        canvasObj.transform.SetParent(parent, false);
        canvasObj.transform.localPosition = new Vector3(0f, 2.35f, 0f);
        canvasObj.transform.localScale = new Vector3(0.01f, 0.01f, 0.01f);

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform canvasRt = canvasObj.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(140f, 22f);

        GameObject bgObj = new GameObject("Background", typeof(RectTransform));
        bgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);

        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(canvasObj.transform, false);
        RectTransform faRt = fillArea.GetComponent<RectTransform>();
        faRt.anchorMin = Vector2.zero;
        faRt.anchorMax = Vector2.one;
        faRt.offsetMin = new Vector2(3f, 3f);
        faRt.offsetMax = new Vector2(-3f, -3f);

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform));
        fillObj.transform.SetParent(fillArea.transform, false);
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.color = Color.green;

        Slider slider = canvasObj.AddComponent<Slider>();
        slider.interactable = false;
        slider.transition = Selectable.Transition.None;
        slider.fillRect = fillRt;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.value = 100f;

        EnemyHealthBar bar = canvasObj.AddComponent<EnemyHealthBar>();
        bar.slider = slider;
        bar.fillImage = fillImg;
        bar.worldOffset = new Vector3(0f, 2.35f, 0f);
        bar.hideWhenFull = false;
        return bar;
    }

    private static GameObject CreateOrUpdateBulletPrefab(string targetPath, string modelPath, Vector3 modelScale)
    {
        GameObject baseBullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab");
        GameObject impactFx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ImpactFX.prefab");
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

        GameObject root = baseBullet != null
            ? (GameObject)PrefabUtility.InstantiatePrefab(baseBullet)
            : GameObject.CreatePrimitive(PrimitiveType.Sphere);

        if (PrefabUtility.IsPartOfPrefabInstance(root))
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        root.name = Path.GetFileNameWithoutExtension(targetPath);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        MeshRenderer rootRenderer = root.GetComponent<MeshRenderer>();
        if (rootRenderer != null) rootRenderer.enabled = false;

        SphereCollider sphereCol = root.GetComponent<SphereCollider>();
        if (sphereCol == null) sphereCol = root.AddComponent<SphereCollider>();
        sphereCol.radius = 0.08f;
        sphereCol.isTrigger = false;

        Rigidbody rb = root.GetComponent<Rigidbody>();
        if (rb == null) rb = root.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Bullet bulletComp = root.GetComponent<Bullet>();
        if (bulletComp == null) bulletComp = root.AddComponent<Bullet>();
        bulletComp.vidaUtil = 3f;
        bulletComp.tintByTeam = true;
        bulletComp.tintMesh = false;
        if (impactFx != null) bulletComp.impactEffectPrefab = impactFx;

        // Asegurar TrailRenderer en la raíz (siempre presente para estela amarilla/roja)
        TrailRenderer trail = root.GetComponent<TrailRenderer>();
        if (trail == null)
        {
            trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.12f;
            trail.startWidth = 0.08f;
            trail.endWidth = 0.01f;
            trail.minVertexDistance = 0.1f;
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
                trail.sharedMaterial = new Material(spriteShader);
        }

        for (int i = root.transform.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

        if (modelAsset != null)
        {
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visual.transform.localScale = modelScale;

            foreach (Collider col in visual.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
        }

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, targetPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void SetupHUD()
    {
        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
        if (gm == null || canvas == null) return;

        TMP_FontAsset font = gm.timerText != null ? gm.timerText.font : null;

        Transform existingAmmo = canvas.transform.Find("AmmoText");
        GameObject ammoObj = gm.ammoText != null
            ? gm.ammoText.gameObject
            : (existingAmmo != null ? existingAmmo.gameObject : new GameObject("AmmoText", typeof(RectTransform)));
        ammoObj.transform.SetParent(canvas.transform, false);

        RectTransform ammoRt = ammoObj.GetComponent<RectTransform>();
        ammoRt.anchorMin = new Vector2(1f, 0f);
        ammoRt.anchorMax = new Vector2(1f, 0f);
        ammoRt.pivot = new Vector2(1f, 0f);
        ammoRt.anchoredPosition = new Vector2(-25f, 20f);
        ammoRt.sizeDelta = new Vector2(460f, 50f);

        TextMeshProUGUI ammoTmp = ammoObj.GetComponent<TextMeshProUGUI>();
        if (ammoTmp == null) ammoTmp = ammoObj.AddComponent<TextMeshProUGUI>();
        if (font != null) ammoTmp.font = font;
        ammoTmp.fontSize = 28f;
        ammoTmp.color = Color.white;
        ammoTmp.alignment = TextAlignmentOptions.BottomRight;
        ammoTmp.textWrappingMode = TextWrappingModes.NoWrap;
        ammoTmp.raycastTarget = false;
        ammoTmp.text = "M1911  |  12/12";
        gm.ammoText = ammoTmp;
        EditorUtility.SetDirty(ammoObj);

        Transform existingPrompt = canvas.transform.Find("InteractPromptText");
        GameObject promptObj = gm.interactPromptText != null
            ? gm.interactPromptText.gameObject
            : (existingPrompt != null ? existingPrompt.gameObject : new GameObject("InteractPromptText", typeof(RectTransform)));
        promptObj.transform.SetParent(canvas.transform, false);

        RectTransform promptRt = promptObj.GetComponent<RectTransform>();
        promptRt.anchorMin = new Vector2(0.5f, 0.5f);
        promptRt.anchorMax = new Vector2(0.5f, 0.5f);
        promptRt.pivot = new Vector2(0.5f, 0.5f);
        promptRt.anchoredPosition = new Vector2(0f, -65f);
        promptRt.sizeDelta = new Vector2(680f, 45f);

        TextMeshProUGUI promptTmp = promptObj.GetComponent<TextMeshProUGUI>();
        if (promptTmp == null) promptTmp = promptObj.AddComponent<TextMeshProUGUI>();
        if (font != null) promptTmp.font = font;
        promptTmp.fontSize = 24f;
        promptTmp.color = new Color(1f, 0.92f, 0.4f);
        promptTmp.alignment = TextAlignmentOptions.Center;
        promptTmp.textWrappingMode = TextWrappingModes.NoWrap;
        promptTmp.raycastTarget = false;
        promptTmp.text = string.Empty;
        gm.interactPromptText = promptTmp;
        EditorUtility.SetDirty(promptObj);

        // Granadas (G) encima del contador de munición
        Transform existingGren = canvas.transform.Find("GrenadeText");
        GameObject grenObj = gm.grenadeText != null
            ? gm.grenadeText.gameObject
            : (existingGren != null ? existingGren.gameObject : new GameObject("GrenadeText", typeof(RectTransform)));
        grenObj.transform.SetParent(canvas.transform, false);

        RectTransform grenRt = grenObj.GetComponent<RectTransform>();
        grenRt.anchorMin = new Vector2(1f, 0f);
        grenRt.anchorMax = new Vector2(1f, 0f);
        grenRt.pivot = new Vector2(1f, 0f);
        grenRt.anchoredPosition = new Vector2(-25f, 68f);
        grenRt.sizeDelta = new Vector2(360f, 40f);

        TextMeshProUGUI grenTmp = grenObj.GetComponent<TextMeshProUGUI>();
        if (grenTmp == null) grenTmp = grenObj.AddComponent<TextMeshProUGUI>();
        if (font != null) grenTmp.font = font;
        grenTmp.fontSize = 22f;
        grenTmp.color = new Color(0.95f, 0.85f, 0.45f);
        grenTmp.alignment = TextAlignmentOptions.BottomRight;
        grenTmp.textWrappingMode = TextWrappingModes.NoWrap;
        grenTmp.raycastTarget = false;
        grenTmp.text = "Granadas (G): 3/5";
        gm.grenadeText = grenTmp;
        EditorUtility.SetDirty(grenObj);

        // Indicador de Ronda / Oleada SWAT
        Transform existingWave = canvas.transform.Find("WaveText");
        GameObject waveObj = gm.waveText != null
            ? gm.waveText.gameObject
            : (existingWave != null ? existingWave.gameObject : new GameObject("WaveText", typeof(RectTransform)));
        waveObj.transform.SetParent(canvas.transform, false);

        RectTransform waveRt = waveObj.GetComponent<RectTransform>();
        waveRt.anchorMin = new Vector2(0.5f, 1f);
        waveRt.anchorMax = new Vector2(0.5f, 1f);
        waveRt.pivot = new Vector2(0.5f, 1f);
        waveRt.anchoredPosition = new Vector2(0f, -62f);
        waveRt.sizeDelta = new Vector2(560f, 40f);

        TextMeshProUGUI waveTmp = waveObj.GetComponent<TextMeshProUGUI>();
        if (waveTmp == null) waveTmp = waveObj.AddComponent<TextMeshProUGUI>();
        if (font != null) waveTmp.font = font;
        waveTmp.fontSize = 24f;
        waveTmp.color = new Color(0.85f, 0.95f, 1f);
        waveTmp.alignment = TextAlignmentOptions.Center;
        waveTmp.textWrappingMode = TextWrappingModes.NoWrap;
        waveTmp.raycastTarget = false;
        waveTmp.text = "Ronda 1/3  |  SWAT restantes: 7";
        gm.waveText = waveTmp;
        EditorUtility.SetDirty(waveObj);

        // Overlay de Mira Telescópica REDONDA M107 (sprite PNG 512x512 guardado como asset permanente)
        Sprite circularScopeSprite = GetOrCreateCircularScopeSpriteAsset("Assets/Prefabs/SniperScope_Circle.png");
        gm.circularScopeSprite = circularScopeSprite;
        Transform existingScope = canvas.transform.Find("SniperScopeOverlay");
        if (existingScope != null) Object.DestroyImmediate(existingScope.gameObject);
        gm.scopeOverlay = GameManager.BuildScopeOverlayUI(canvas.transform, circularScopeSprite);

        if (gm.defaultCrosshair == null)
        {
            string[] crosshairNames = { "Mirilla", "Crosshair", "Reticle" };
            foreach (string cname in crosshairNames)
            {
                Transform found = canvas.transform.Find(cname);
                if (found != null)
                {
                    gm.defaultCrosshair = found.gameObject;
                    break;
                }
            }
        }

        // Dar tiempo holgado para las 3 oleadas y conquista de la cima
        if (gm.timeLimit <= 90f)
            gm.timeLimit = 180f;

        // Aplicar maquetación HUD limpia, compacta y sin solapes (también visible en Edit Mode)
        gm.ApplyCleanHUDLayout();
        if (gm.ammoText != null) EditorUtility.SetDirty(gm.ammoText.gameObject);
        if (gm.grenadeText != null) EditorUtility.SetDirty(gm.grenadeText.gameObject);
        if (gm.waveText != null) EditorUtility.SetDirty(gm.waveText.gameObject);
        if (gm.carriedCoinsText != null) EditorUtility.SetDirty(gm.carriedCoinsText.gameObject);
        if (gm.depositedCoinsText != null) EditorUtility.SetDirty(gm.depositedCoinsText.gameObject);
        if (gm.timerText != null) EditorUtility.SetDirty(gm.timerText.gameObject);
        if (gm.playerHealthText != null) EditorUtility.SetDirty(gm.playerHealthText.gameObject);
        if (gm.playerHealthBar != null) EditorUtility.SetDirty(gm.playerHealthBar.gameObject);
        if (gm.statusMessageText != null) EditorUtility.SetDirty(gm.statusMessageText.gameObject);

        EditorUtility.SetDirty(gm);
    }

    private static void SetupPlayerWeapons(
        GameObject bulletPistol, GameObject bulletShotgun, GameObject bulletRifle, GameObject bulletSniper, GameObject grenadePrefab)
    {
        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        if (player == null) return;

        PlayerShooting shooting = player.GetComponent<PlayerShooting>();
        if (shooting == null) shooting = player.gameObject.AddComponent<PlayerShooting>();

        Camera mainCam = Camera.main;
        Transform weaponHolder = mainCam != null ? mainCam.transform.Find("WeaponHolder") : null;
        if (weaponHolder == null && mainCam != null)
        {
            GameObject holderObj = new GameObject("WeaponHolder");
            holderObj.transform.SetParent(mainCam.transform, false);
            weaponHolder = holderObj.transform;
        }

        if (weaponHolder != null)
        {
            weaponHolder.localPosition = new Vector3(0.24f, -0.34f, 0.50f);
            weaponHolder.localRotation = Quaternion.identity;
        }

        shooting.weaponTransform = weaponHolder;
        shooting.reloadDropDistance = 0.07f;
        shooting.reloadTiltAngle = 22f;
        shooting.bulletSpeed = 85f;
        shooting.useProjectiles = true;
        shooting.useAmmo = true;
        shooting.autoReloadOnEmpty = false;
        if (bulletPistol != null) shooting.bulletPrefab = bulletPistol;

        WeaponManager wm = player.GetComponent<WeaponManager>();
        if (wm == null) wm = player.gameObject.AddComponent<WeaponManager>();
        wm.playerShooting = shooting;
        wm.weapons = new List<WeaponManager.WeaponSlot>();

        (GameObject m1911Obj, Transform m1911Fp) = EnsureWeaponModel(
            weaponHolder, "M1911", "Assets/Low Poly Weapons VOL.1/Prefabs/M1911.prefab",
            new Vector3(0f, 0.05f, 0f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.06f, -0.22f)
        );
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "M1911", displayName = "M1911", unlocked = true,
            modelObject = m1911Obj, firePoint = m1911Fp, bulletPrefab = bulletPistol,
            automatic = false, fireRate = 0.22f, damage = 25f, range = 60f,
            magazineSize = 12, reloadTime = 1.2f, pelletsPerShot = 1, spreadAngle = 0f, bulletSpeed = 85f
        });

        (GameObject uziObj, Transform uziFp) = EnsureWeaponModel(
            weaponHolder, "Uzi", "Assets/Low Poly Weapons VOL.1/Prefabs/Uzi.prefab",
            new Vector3(0f, 0.02f, 0.04f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.08f, -0.35f)
        );
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "Uzi", displayName = "Uzi", unlocked = false,
            modelObject = uziObj, firePoint = uziFp, bulletPrefab = bulletPistol,
            automatic = true, fireRate = 0.09f, damage = 18f, range = 55f,
            magazineSize = 28, reloadTime = 1.4f, pelletsPerShot = 1, spreadAngle = 1.8f, bulletSpeed = 88f
        });

        (GameObject shotObj, Transform shotFp) = EnsureWeaponModel(
            weaponHolder, "Bennelli_M4", "Assets/Low Poly Weapons VOL.1/Prefabs/Bennelli_M4.prefab",
            new Vector3(0f, -0.02f, 0.08f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.07f, -0.65f)
        );
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "Bennelli_M4", displayName = "Escopeta M4", unlocked = false,
            modelObject = shotObj, firePoint = shotFp, bulletPrefab = bulletShotgun,
            automatic = false, fireRate = 0.75f, damage = 20f, range = 35f,
            magazineSize = 6, reloadTime = 1.8f, pelletsPerShot = 6, spreadAngle = 5f, bulletSpeed = 78f
        });

        (GameObject akObj, Transform akFp) = EnsureWeaponModel(
            weaponHolder, "AK74", "Assets/Low Poly Weapons VOL.1/Prefabs/AK74.prefab",
            new Vector3(0f, -0.02f, 0.08f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.07f, -0.7f)
        );
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "AK74", displayName = "AK-74", unlocked = false,
            modelObject = akObj, firePoint = akFp, bulletPrefab = bulletRifle,
            automatic = true, fireRate = 0.12f, damage = 32f, range = 80f,
            magazineSize = 30, reloadTime = 1.6f, pelletsPerShot = 1, spreadAngle = 1f, bulletSpeed = 95f
        });

        (GameObject snpObj, Transform snpFp) = EnsureWeaponModel(
            weaponHolder, "M107", "Assets/Low Poly Weapons VOL.1/Prefabs/M107.prefab",
            new Vector3(0f, -0.03f, 0.1f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.08f, -0.95f)
        );
        if (snpObj != null)
            AttachSniperScope(snpObj);

        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "M107", displayName = "M107 Franco", unlocked = false,
            modelObject = snpObj, firePoint = snpFp, bulletPrefab = bulletSniper,
            automatic = false, fireRate = 1.1f, damage = 100f, range = 150f,
            magazineSize = 5, reloadTime = 2.0f, pelletsPerShot = 1, spreadAngle = 0f, bulletSpeed = 130f,
            canZoom = true, zoomFov = 16f
        });

        // Aplicar físicas FPS precisas y ágiles al PlayerController serializado en la escena
        player.walkSpeed = 7.5f;
        player.sprintSpeed = 11.5f;
        player.crouchSpeed = 4.2f;
        player.groundAcceleration = 16f;
        player.airAcceleration = 6f;
        player.jumpHeight = 1.55f;
        player.gravity = -26f;
        player.coyoteTime = 0.12f;
        player.jumpBufferTime = 0.12f;
        player.crouchHeight = 1.0f;
        EditorUtility.SetDirty(player);

        // Asegurar que CharacterController sube las rampas suavemente
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null)
        {
            cc.slopeLimit = 48f;
            cc.stepOffset = 0.45f;
            EditorUtility.SetDirty(cc);
        }

        // Configurar lanzador de granadas RGD-5 (Tecla G) con animación en primera persona
        PlayerGrenade playerGrenade = player.GetComponent<PlayerGrenade>();
        if (playerGrenade == null) playerGrenade = player.gameObject.AddComponent<PlayerGrenade>();
        playerGrenade.grenadePrefab = grenadePrefab;
        playerGrenade.handGrenadeVisualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Low Poly Weapons VOL.1/Prefabs/RGD-5.prefab");
        playerGrenade.weaponHolder = weaponHolder;
        playerGrenade.startingGrenades = 3;
        playerGrenade.maxGrenades = 5;
        playerGrenade.throwForce = 18f;
        playerGrenade.upwardBoost = 3.5f;
        EditorUtility.SetDirty(playerGrenade);

        if (m1911Fp != null) shooting.firePoint = m1911Fp;
        for (int i = 0; i < wm.weapons.Count; i++)
        {
            if (wm.weapons[i].modelObject != null)
                wm.weapons[i].modelObject.SetActive(i == 0);
        }

        EditorUtility.SetDirty(shooting);
        EditorUtility.SetDirty(wm);
    }

    private static void AttachSniperScope(GameObject m107Obj)
    {
        if (m107Obj == null) return;

        Transform existing = m107Obj.transform.Find("SR_Scope_00");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject scopePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Low Poly Weapons VOL.1/Prefabs/SR_Scope_00.prefab");
        if (scopePrefab == null) return;

        // Calcular altura del raíl superior del M107 a partir de su malla
        float railY = 0.12f;
        MeshFilter m107Mf = m107Obj.GetComponent<MeshFilter>();
        if (m107Mf != null && m107Mf.sharedMesh != null)
            railY = m107Mf.sharedMesh.bounds.max.y + 0.015f;

        GameObject scopeObj = (GameObject)PrefabUtility.InstantiatePrefab(scopePrefab, m107Obj.transform);
        scopeObj.name = "SR_Scope_00";
        scopeObj.transform.localPosition = new Vector3(0f, railY, -0.06f);
        scopeObj.transform.localRotation = Quaternion.identity;
        scopeObj.transform.localScale = Vector3.one;

        foreach (Collider c in scopeObj.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);
    }

    private static GameObject CreateOrUpdateGrenadePrefab(string targetPath)
    {
        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(targetPath));

        SphereCollider col = root.AddComponent<SphereCollider>();
        col.radius = 0.14f;
        col.isTrigger = false;

        PhysicsMaterial bounceMat = GetOrCreateBouncePhysicsMaterial("Assets/Prefabs/PhysMat_Grenade.physicMaterial");
        if (bounceMat != null)
            col.sharedMaterial = bounceMat;

        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.mass = 0.6f;
        rb.useGravity = true;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 0.4f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Low Poly Weapons VOL.1/Prefabs/RGD-5.prefab");
        if (modelPrefab != null)
        {
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
            visual.name = "RGD5_Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = new Vector3(1.65f, 1.65f, 1.65f);

            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }

        GameObject lightObj = new GameObject("FuseLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        Light fuseLight = lightObj.AddComponent<Light>();
        fuseLight.type = LightType.Point;
        fuseLight.color = new Color(1f, 0.25f, 0.1f);
        fuseLight.intensity = 3.5f;
        fuseLight.range = 3.5f;

        Grenade grenade = root.AddComponent<Grenade>();
        grenade.fuseTime = 2.4f;
        grenade.explosionRadius = 8f;
        grenade.maxDamage = 135f;
        grenade.selfDamageMultiplier = 0.35f;
        grenade.explosionForce = 12f;
        grenade.fuseLight = fuseLight;

        GameObject impactFx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ImpactFX.prefab");
        if (impactFx != null) grenade.explosionEffectPrefab = impactFx;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, targetPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static PhysicsMaterial GetOrCreateBouncePhysicsMaterial(string assetPath)
    {
        PhysicsMaterial mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(assetPath);
        if (mat == null)
        {
            mat = new PhysicsMaterial("PhysMat_Grenade")
            {
                bounciness = 0.42f,
                dynamicFriction = 0.55f,
                staticFriction = 0.6f,
                bounceCombine = PhysicsMaterialCombine.Average
            };
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        return mat;
    }

    private static void SetupTacticalPickups(
        Vector3 refugioPos, Vector3 tunelCenter, Vector3 stairsCenter, float p1TopY,
        bool hasUpperTerrace, Bounds upperTerraceBounds,
        List<Vector3> floorCenters, List<Vector3> outpostLandmarks, List<OccupiedZone> occupiedZones,
        Vector3 valleyForward, Vector3 valleySide)
    {
        GameObject oldPickups = GameObject.Find("PickupsTacticos");
        if (oldPickups != null) Object.DestroyImmediate(oldPickups);

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pickups"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");

        Material matWhite = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_MedkitWhite.mat", new Color(0.95f, 0.96f, 0.98f), Color.black);
        Material matRed = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_MedkitRed.mat", new Color(0.92f, 0.12f, 0.12f), new Color(0.75f, 0.08f, 0.08f));
        Material matAmmoGlow = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_AmmoGlow.mat", new Color(0.25f, 0.85f, 0.35f), new Color(0.18f, 0.65f, 0.25f));

        GameObject root = new GameObject("PickupsTacticos");
        float baseValleyY = GetTerrainY(tunelCenter);

        Transform p2Tr = GameObject.Find("Planta_2")?.transform;
        Transform p3Tr = GameObject.Find("Planta_3")?.transform;
        Transform p4Tr = GameObject.Find("Planta_4_Helipuerto")?.transform;

        // 1. REFUGIO (Inicio): 1 Botiquín + 1 Suministros sobre la plataforma del Refugio
        SpawnMedkitPickup(root.transform, "Botiquin_Refugio",
            new Vector3(refugioPos.x, refugioPos.y + 0.72f, refugioPos.z) + valleySide * 3.6f + valleyForward * 2.2f,
            matWhite, matRed);
        SpawnAmmoPickup(root.transform, "Suministros_Refugio",
            new Vector3(refugioPos.x, refugioPos.y + 0.72f, refugioPos.z) - valleySide * 3.6f + valleyForward * 2.2f,
            matAmmoGlow);

        // 2. CAMPAMENTO MILITAR ESTE: estrictamente en terreno libre (NUNCA flotando sobre techos!)
        if (outpostLandmarks != null && outpostLandmarks.Count > 0)
        {
            Vector3 desiredMed = outpostLandmarks[0] - valleySide * 5.2f + valleyForward * 2.0f;
            if (TryFindClearFlatSpot(desiredMed, 1.0f, occupiedZones, baseValleyY, out Vector3 medPos, 20f, 1.4f))
                SpawnMedkitPickup(root.transform, "Botiquin_Campamento", medPos + Vector3.up * 0.72f, matWhite, matRed);

            Vector3 desiredAmmo = outpostLandmarks[outpostLandmarks.Count - 1] - valleySide * 5.0f - valleyForward * 2.0f;
            if (TryFindClearFlatSpot(desiredAmmo, 1.0f, occupiedZones, baseValleyY, out Vector3 ammoPos, 20f, 1.4f))
                SpawnAmmoPickup(root.transform, "Suministros_Campamento", ammoPos + Vector3.up * 0.72f, matAmmoGlow);
        }

        // 3. PATIO OESTE: 1 Suministros en suelo despejado
        if (TryFindClearFlatSpot(tunelCenter - valleySide * 9.5f - valleyForward * 2.5f, 1.0f, occupiedZones, baseValleyY, out Vector3 westAmmo, 18f, 1.4f))
            SpawnAmmoPickup(root.transform, "Suministros_PatioOeste", westAmmo + Vector3.up * 0.72f, matAmmoGlow);

        // 4. TERRAZA P1 Y FORTALEZA VERTICAL (equilibrados sin sobrecargar la Cima)
        if (hasUpperTerrace)
        {
            SpawnMedkitPickup(root.transform, "Botiquin_TerrazaP1",
                new Vector3(upperTerraceBounds.center.x, upperTerraceBounds.max.y + 0.78f, upperTerraceBounds.center.z) - valleyForward * 2.5f + valleySide * 2.2f,
                matWhite, matRed);
        }
        else
        {
            SpawnMedkitPickup(root.transform, "Botiquin_P1",
                new Vector3(stairsCenter.x, p1TopY + 0.82f, stairsCenter.z) - valleySide * 2.0f,
                matWhite, matRed);
        }

        if (p2Tr != null)
            SpawnAmmoPickup(root.transform, "Suministros_P2", p2Tr.TransformPoint(new Vector3(3.6f, 0.82f, 3.6f)), matAmmoGlow);

        if (p3Tr != null)
            SpawnMedkitPickup(root.transform, "Botiquin_P3", p3Tr.TransformPoint(new Vector3(3.8f, 0.85f, 3.6f)), matWhite, matRed);

        if (p4Tr != null)
            SpawnAmmoPickup(root.transform, "Suministros_Cima", p4Tr.TransformPoint(new Vector3(5.6f, 0.82f, 2.5f)), matAmmoGlow);
    }

    private static Sprite GetOrCreateCircularScopeSpriteAsset(string assetPath)
    {
        if (!File.Exists(assetPath))
        {
            Texture2D tex = GameManager.CreateCircularScopeTexture(512);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            File.WriteAllBytes(assetPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null && (importer.textureType != TextureImporterType.Sprite || !importer.alphaIsTransparency))
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    private static void SpawnMedkitPickup(Transform parent, string name, Vector3 pos, Material whiteMat, Material redMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        SphereCollider trig = root.AddComponent<SphereCollider>();
        trig.isTrigger = true;
        trig.radius = 1.45f;

        // Caja blanca del botiquín
        CreatePickupVisualBlock(root.transform, "Caja", Vector3.zero, new Vector3(0.58f, 0.36f, 0.42f), whiteMat);
        // Cruz roja en cara superior, frontal y trasera
        CreatePickupVisualBlock(root.transform, "CruzTopA", new Vector3(0f, 0.19f, 0f), new Vector3(0.28f, 0.04f, 0.09f), redMat);
        CreatePickupVisualBlock(root.transform, "CruzTopB", new Vector3(0f, 0.19f, 0f), new Vector3(0.09f, 0.04f, 0.28f), redMat);
        CreatePickupVisualBlock(root.transform, "CruzFrontA", new Vector3(0f, 0f, 0.22f), new Vector3(0.22f, 0.07f, 0.03f), redMat);
        CreatePickupVisualBlock(root.transform, "CruzFrontB", new Vector3(0f, 0f, 0.22f), new Vector3(0.07f, 0.22f, 0.03f), redMat);

        PickupItem item = root.AddComponent<PickupItem>();
        item.pickupType = PickupItem.PickupType.Botiquin;
        item.healAmount = 45f;
        item.pickupRange = 2.4f;
        item.respawnTime = 22f;
    }

    private static void SpawnAmmoPickup(Transform parent, string name, Vector3 pos, Material glowMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        SphereCollider trig = root.AddComponent<SphereCollider>();
        trig.isTrigger = true;
        trig.radius = 1.45f;

        GameObject boxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_005.prefab");
        if (boxPrefab != null)
        {
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(boxPrefab, root.transform);
            visual.name = "AmmoBoxVisual";
            visual.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            visual.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }
        else
        {
            CreatePickupVisualBlock(root.transform, "AmmoFallback", Vector3.zero, new Vector3(0.55f, 0.35f, 0.38f), glowMat);
        }

        // Franja luminosa verde para identificar fácilmente el pickup desde lejos
        CreatePickupVisualBlock(root.transform, "GlowBadge", new Vector3(0f, 0.28f, 0f), new Vector3(0.32f, 0.08f, 0.32f), glowMat);

        PickupItem item = root.AddComponent<PickupItem>();
        item.pickupType = PickupItem.PickupType.MunicionYGranada;
        item.grenadeAmount = 1;
        item.pickupRange = 2.4f;
        item.respawnTime = 22f;
    }

    private static void CreatePickupVisualBlock(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, false);
        cube.transform.localPosition = localPos;
        cube.transform.localScale = scale;
        Collider c = cube.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        if (mat != null)
        {
            Renderer r = cube.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
    }

    private static SummitExtractionZone SetupSummitExtractionZone(List<Vector3> floorCenters)
    {
        GameObject oldZone = GameObject.Find("ZonaExtraccion_Cima");
        if (oldZone != null) Object.DestroyImmediate(oldZone);

        if (floorCenters == null || floorCenters.Count < 3)
            return null;

        int interactLayer = LayerMask.NameToLayer("Interactuable");
        if (interactLayer < 0) interactLayer = 0;

        Vector3 summitCenter = floorCenters[2];
        GameObject zoneObj = new GameObject("ZonaExtraccion_Cima");
        zoneObj.transform.position = summitCenter + new Vector3(0f, 0.4f, 0f);
        zoneObj.layer = interactLayer;

        // Collider amplio alrededor del helicóptero para interactuar fácilmente con E desde cualquier lado
        BoxCollider col = zoneObj.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.8f, 0f);
        col.size = new Vector3(9.5f, 3.8f, 9.5f);
        col.isTrigger = true;

        // Baliza luminosa visible sobre el mástil del helicóptero desde todo el valle
        GameObject beaconMesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beaconMesh.name = "BalizaExtraccion";
        beaconMesh.transform.SetParent(zoneObj.transform, false);
        beaconMesh.transform.localPosition = new Vector3(0f, 4.4f, 0f);
        beaconMesh.transform.localScale = new Vector3(0.55f, 0.30f, 0.55f);
        beaconMesh.layer = interactLayer;
        Collider bCol = beaconMesh.GetComponent<Collider>();
        if (bCol != null) Object.DestroyImmediate(bCol);

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pickups"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");
        Material beaconMat = GetOrCreateUrpMaterial("Assets/Prefabs/Pickups/Mat_ExtractionBeacon.mat", new Color(1f, 0.25f, 0.15f), new Color(1f, 0.25f, 0.15f));
        Renderer beaconRend = beaconMesh.GetComponent<Renderer>();
        if (beaconRend != null && beaconMat != null)
            beaconRend.sharedMaterial = beaconMat;

        GameObject lightObj = new GameObject("BeaconLight");
        lightObj.transform.SetParent(beaconMesh.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        Light beaconLight = lightObj.AddComponent<Light>();
        beaconLight.type = LightType.Point;
        beaconLight.color = new Color(1f, 0.25f, 0.15f);
        beaconLight.intensity = 2.5f;
        beaconLight.range = 14f;

        SummitExtractionZone zone = zoneObj.AddComponent<SummitExtractionZone>();
        zone.isExtractionReady = false;
        zone.beaconLight = beaconLight;
        zone.beaconRenderer = beaconRend;
        EditorUtility.SetDirty(zoneObj);
        return zone;
    }

    private static Material GetOrCreateUrpMaterial(string assetPath, Color baseColor, Color emissionColor)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (mat == null && urpLit != null)
        {
            mat = new Material(urpLit);
            AssetDatabase.CreateAsset(mat, assetPath);
        }

        if (mat != null)
        {
            if (urpLit != null) mat.shader = urpLit;
            mat.SetColor("_BaseColor", baseColor);
            if (emissionColor != Color.black && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor);
            }
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    private static (GameObject, Transform) EnsureWeaponModel(
        Transform holder, string objName, string prefabPath,
        Vector3 localPos, Vector3 localEuler, Vector3 localScale, Vector3 firePointLocalPos)
    {
        if (holder == null) return (null, null);

        Transform existing = holder.Find(objName);
        GameObject weaponObj;
        if (existing != null)
        {
            weaponObj = existing.gameObject;
        }
        else
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return (null, null);

            weaponObj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            weaponObj.name = objName;
            weaponObj.transform.localPosition = localPos;
            weaponObj.transform.localRotation = Quaternion.Euler(localEuler);
            weaponObj.transform.localScale = localScale;
        }

        foreach (Collider col in weaponObj.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);

        Transform fp = weaponObj.transform.Find("FirePoint");
        if (fp == null)
        {
            GameObject fpObj = new GameObject("FirePoint");
            fpObj.transform.SetParent(weaponObj.transform, false);
            fpObj.transform.localPosition = firePointLocalPos;
            fpObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            fp = fpObj.transform;
        }

        return (weaponObj, fp);
    }

    private static void SpawnEnemyOnNavMesh(GameObject prefab, string objName, Vector3 approxPos, Transform parent, float expectedY)
    {
        if (prefab == null) return;

        Vector3 spawnPos = approxPos;
        if (NavMesh.SamplePosition(approxPos, out NavMeshHit hit, 5f, NavMesh.AllAreas))
        {
            // Solo aceptar el punto si pertenece al mismo nivel/planta (evita aparecer en techos o bajar de planta)
            if (Mathf.Abs(hit.position.y - expectedY) <= 1.5f)
                spawnPos = hit.position;
        }

        GameObject enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        enemy.name = objName;
        enemy.transform.position = spawnPos;
    }

    private static Bounds GetCombinedBounds(GameObject obj)
    {
        Renderer[] rends = obj.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return new Bounds(obj.transform.position, Vector3.one);

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
            b.Encapsulate(rends[i].bounds);
        return b;
    }

    private static float GetTerrainY(Vector3 pos)
    {
        if (Terrain.activeTerrain != null)
            return Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y;
        return 0f;
    }

    private static Vector3 SnapToGroundIgnoring(Vector3 pos, GameObject ignoreObj)
    {
        Vector3 rayStart = new Vector3(pos.x, pos.y + 40f, pos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (ignoreObj != null && hit.transform.IsChildOf(ignoreObj.transform))
                continue;
            return hit.point;
        }
        return new Vector3(pos.x, GetTerrainY(pos), pos.z);
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
            SetLayerRecursively(child.gameObject, layer);
    }
}
