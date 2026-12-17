using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Genera automáticamente (sin tocar el mapa ni mover ninguna estructura de SampleScene)
/// los prefabs definitivos del Modo Pesadilla en Assets/Resources/NightmareEnemies/:
/// - Araña Egipcia Gigante (LowPoly Egypt Spider, animada con SpiderAnimator y más grande que el jugador/enemigos)
/// - Zombie Hospitalario (3D Characters Zombie Hospital Lowpoly Pack - Lite, tocho y con animaciones)
/// - Zombie Coloso Urbano (3D Characters Zombie City Streets Lowpoly Pack - Lite, tanque muy duro y animado)
/// </summary>
[InitializeOnLoad]
public static class NightmareRosterAutoSetup
{
    private const string ResourcesDir = "Assets/Resources";
    private const string NightmareDir = "Assets/Resources/NightmareEnemies";

    private const string SpiderPrefabPath = NightmareDir + "/Enemy_Nightmare_EgyptSpider.prefab";
    private const string ZombieHospitalPrefabPath = NightmareDir + "/Enemy_Nightmare_ZombieHospital.prefab";
    private const string ZombieCityPrefabPath = NightmareDir + "/Enemy_Nightmare_ZombieCity.prefab";

    private const string SpiderSourceModel = "Assets/AntikMisirOrumcegi/Prefabs/Spider_Obsidian.prefab";
    private const string SpiderAnimatorPath = "Assets/AntikMisirOrumcegi/Animations/SpiderAnimator.controller";
    private const string ZombieHospitalSourceModel = "Assets/3D Characters Zombie Hospital Lowpoly Pack - Lite/Prefabs/(P) Characters_Zombie_Pacient_04.prefab";
    private const string ZombieCitySourceModel = "Assets/3D Characters Zombie City Streets Lowpoly Pack - Lite/Prefabs/(P) Characters_Zombie_SuitMan_1.prefab";
    private const string RocketPrefabPath = "Assets/Prefabs/Bullet_Rocket.prefab";

    static NightmareRosterAutoSetup()
    {
        EditorApplication.delayCall += RunEditorStartupChecks;
    }

    private static void RunEditorStartupChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            return;

        EnsureNightmarePrefabsIfMissing();
        UpgradeRocketPrefabIfLegacy();
        RemoveChestBeaconsInOpenScene();
    }

    private static void EnsureNightmarePrefabsIfMissing()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            return;

        bool missingAny =
            AssetDatabase.LoadAssetAtPath<GameObject>(SpiderPrefabPath) == null ||
            AssetDatabase.LoadAssetAtPath<GameObject>(ZombieHospitalPrefabPath) == null ||
            AssetDatabase.LoadAssetAtPath<GameObject>(ZombieCityPrefabPath) == null;

        if (missingAny)
        {
            BuildAllNightmarePrefabs(showDialog: false);
        }
    }

    [MenuItem("Tools/FPSPoley/Limpiar Haces de Luz de Cofres y Actualizar Cohete")]
    public static void CleanBeaconsAndUpdateRocketMenu()
    {
        int removed = RemoveChestBeaconsInOpenScene();
        GameObject rocket = BuildPolygonRocketPrefab(RocketPrefabPath);
        EditorUtility.DisplayDialog(
            "Limpieza y Cohete POLYGON",
            $"Haces de luz eliminados en escena: {removed}\n" +
            $"Prefab de cohete actualizado: {(rocket != null ? RocketPrefabPath : "No generado")}",
            "OK"
        );
    }

    public static int RemoveChestBeaconsInOpenScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            return 0;

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded)
            return 0;

        int removedCount = 0;
        LootChest[] chests = Object.FindObjectsByType<LootChest>();
        foreach (LootChest lc in chests)
        {
            if (lc == null) continue;
            bool chestModified = false;

            if (lc.beaconBeamRenderer != null)
            {
                GameObject beamGo = lc.beaconBeamRenderer.gameObject;
                lc.beaconBeamRenderer = null;
                if (beamGo != null)
                {
                    Object.DestroyImmediate(beamGo);
                    removedCount++;
                }
                chestModified = true;
            }

            for (int i = lc.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = lc.transform.GetChild(i);
                if (child == null) continue;
                string lower = child.name.ToLowerInvariant();
                if (lower.Contains("beacon") || lower.Contains("beam"))
                {
                    Object.DestroyImmediate(child.gameObject);
                    removedCount++;
                    chestModified = true;
                }
            }

            if (chestModified)
                EditorUtility.SetDirty(lc);
        }

        if (removedCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
            Debug.Log($"[NightmareRosterAutoSetup] Eliminados {removedCount} haces de luz verticales de cofres en {activeScene.name} sin alterar estructuras.");
        }

        return removedCount;
    }

    private static void UpgradeRocketPrefabIfLegacy()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(RocketPrefabPath);
        if (existing == null || existing.transform.Find("PolygonRocketVisual") == null)
        {
            BuildPolygonRocketPrefab(RocketPrefabPath);
        }
    }

    public static GameObject BuildPolygonRocketPrefab(string targetPath)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pickups"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");

        GameObject root = new GameObject("Bullet_Rocket");
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.radius = 0.18f;
        sc.isTrigger = false;

        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.useGravity = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Bullet b = root.AddComponent<Bullet>();
        b.vidaUtil = 5.0f;
        b.damage = 210f;
        b.targetTag = "Enemy";
        b.sweepRadius = 0.26f;
        b.isExplosive = true;
        b.explosionRadius = 8.0f;
        b.explosionFxPrefab = null;
        b.tintByTeam = false;
        b.playerBulletColor = new Color(1f, 0.45f, 0.1f);

        GameObject visualRoot = new GameObject("PolygonRocketVisual");
        visualRoot.transform.SetParent(root.transform, false);

        Material oliveMat = GetOrCreateRocketAssetMat("Assets/Prefabs/Pickups/Mat_RocketOlive.mat", "Universal Render Pipeline/Lit", new Color(0.24f, 0.30f, 0.18f), 0.28f, false);
        Material metalMat = GetOrCreateRocketAssetMat("Assets/Prefabs/Pickups/Mat_RocketMetal.mat", "Universal Render Pipeline/Lit", new Color(0.20f, 0.22f, 0.25f), 0.55f, false);
        Material redMat = GetOrCreateRocketAssetMat("Assets/Prefabs/Pickups/Mat_RocketWarhead.mat", "Universal Render Pipeline/Lit", new Color(0.76f, 0.15f, 0.12f), 0.35f, false);
        Material flameMat = GetOrCreateRocketAssetMat("Assets/Prefabs/Pickups/Mat_RocketFlame.mat", "Universal Render Pipeline/Unlit", new Color(1f, 0.58f, 0.12f), 0f, true);
        Material trailMat = GetOrCreateRocketAssetMat("Assets/Prefabs/Pickups/Mat_RocketTrail.mat", "Universal Render Pipeline/Particles/Unlit", new Color(1f, 0.55f, 0.15f, 0.85f), 0f, false);

        CreateEditorRocketPart(visualRoot.transform, "RocketBody", PrimitiveType.Cylinder,
            Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.14f, 0.34f, 0.14f), oliveMat);
        CreateEditorRocketPart(visualRoot.transform, "RocketCollar", PrimitiveType.Cylinder,
            new Vector3(0f, 0f, 0.28f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.16f, 0.05f, 0.16f), metalMat);
        CreateEditorRocketPart(visualRoot.transform, "RocketWarhead", PrimitiveType.Sphere,
            new Vector3(0f, 0f, 0.40f), Quaternion.identity, new Vector3(0.18f, 0.18f, 0.30f), redMat);
        CreateEditorRocketPart(visualRoot.transform, "RocketFins_H", PrimitiveType.Cube,
            new Vector3(0f, 0f, -0.28f), Quaternion.identity, new Vector3(0.34f, 0.025f, 0.16f), metalMat);
        CreateEditorRocketPart(visualRoot.transform, "RocketFins_V", PrimitiveType.Cube,
            new Vector3(0f, 0f, -0.28f), Quaternion.identity, new Vector3(0.025f, 0.34f, 0.16f), metalMat);
        CreateEditorRocketPart(visualRoot.transform, "RocketFlame", PrimitiveType.Sphere,
            new Vector3(0f, 0f, -0.42f), Quaternion.identity, new Vector3(0.13f, 0.13f, 0.24f), flameMat);

        GameObject lightObj = new GameObject("RocketThrusterLight");
        lightObj.transform.SetParent(visualRoot.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 0f, -0.45f);
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.56f, 0.16f);
        l.intensity = 5.5f;
        l.range = 8f;

        GameObject trailObj = new GameObject("RocketTrail");
        trailObj.transform.SetParent(visualRoot.transform, false);
        trailObj.transform.localPosition = new Vector3(0f, 0f, -0.42f);
        TrailRenderer trail = trailObj.AddComponent<TrailRenderer>();
        trail.time = 0.42f;
        trail.startWidth = 0.24f;
        trail.endWidth = 0.02f;
        trail.minVertexDistance = 0.08f;
        if (trailMat != null) trail.sharedMaterial = trailMat;
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.65f, 0.15f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 0.4f), new GradientColorKey(new Color(0.25f, 0.25f, 0.25f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) }
        );
        trail.colorGradient = tg;

        GameObject exhaustObj = new GameObject("RocketExhaust");
        exhaustObj.transform.SetParent(visualRoot.transform, false);
        exhaustObj.transform.localPosition = new Vector3(0f, 0f, -0.46f);
        ParticleSystem ps = exhaustObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 5f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.12f, 0.9f), new Color(0.32f, 0.32f, 0.32f, 0.78f));
        main.gravityModifier = -0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 55f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.05f;
        shape.rotation = new Vector3(0f, 180f, 0f);
        var rend = exhaustObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && trailMat != null) rend.sharedMaterial = trailMat;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, targetPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[NightmareRosterAutoSetup] Prefab de cohete POLYGON actualizado en {targetPath}");
        return saved;
    }

    private static void CreateEditorRocketPart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = localRot;
        part.transform.localScale = localScale;
        Collider c = part.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Material GetOrCreateRocketAssetMat(string matPath, string shaderName, Color col, float smoothness, bool emissive)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (existing != null) return existing;

        Shader sh = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (sh == null) return null;
        Material m = new Material(sh);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emissive)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", col * 2.5f);
        }
        AssetDatabase.CreateAsset(m, matPath);
        return m;
    }

    [MenuItem("Tools/FPSPoley/Regenerar Enemigos Pesadilla (Araña + Zombies)")]
    public static void RebuildFromMenu()
    {
        BuildAllNightmarePrefabs(showDialog: true);
    }

    public static List<GameObject> BuildAllNightmarePrefabs(bool showDialog = false)
    {
        if (!AssetDatabase.IsValidFolder(ResourcesDir))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(NightmareDir))
            AssetDatabase.CreateFolder(ResourcesDir, "NightmareEnemies");

        List<GameObject> created = new List<GameObject>();

        // 1. Araña Egipcia Gigante (2.40m de alto -> más grande que el jugador y enemigos normales, muy dura)
        GameObject spider = BuildNightmareCreaturePrefab(
            savePath: SpiderPrefabPath,
            displayName: "Araña Egipcia Gigante",
            sourceModelPath: SpiderSourceModel,
            animatorControllerPath: SpiderAnimatorPath,
            archetype: HorrorCreatureAI.CreatureArchetype.GiantSpider,
            targetHeight: 2.40f,
            hp: 720f,
            coinReward: 18,
            chaseSpeed: 5.8f,
            biteDmg: 42f,
            punchDmg: 36f,
            attackRange: 3.6f,
            attackHitReach: 4.5f,
            agentRadius: 1.0f,
            colliderRadius: 1.25f,
            auraColor: new Color(1f, 0.24f, 0.08f)
        );
        if (spider != null) created.Add(spider);

        // 2. Zombie Hospitalario (tocho, rápido, duro de matar y con animación humanoid zombie)
        GameObject zHospital = BuildNightmareCreaturePrefab(
            savePath: ZombieHospitalPrefabPath,
            displayName: "Zombie Hospitalario",
            sourceModelPath: ZombieHospitalSourceModel,
            animatorControllerPath: null,
            archetype: HorrorCreatureAI.CreatureArchetype.Zombie,
            targetHeight: 2.12f,
            hp: 460f,
            coinReward: 10,
            chaseSpeed: 6.1f,
            biteDmg: 34f,
            punchDmg: 28f,
            attackRange: 2.75f,
            attackHitReach: 3.55f,
            agentRadius: 0.52f,
            colliderRadius: 0.50f,
            auraColor: new Color(0.85f, 0.14f, 0.28f)
        );
        if (zHospital != null) created.Add(zHospital);

        // 3. Zombie Coloso Urbano (más alto y tanque, muy difícil de matar)
        GameObject zCity = BuildNightmareCreaturePrefab(
            savePath: ZombieCityPrefabPath,
            displayName: "Zombie Coloso Urbano",
            sourceModelPath: ZombieCitySourceModel,
            animatorControllerPath: null,
            archetype: HorrorCreatureAI.CreatureArchetype.Zombie,
            targetHeight: 2.28f,
            hp: 580f,
            coinReward: 12,
            chaseSpeed: 5.3f,
            biteDmg: 38f,
            punchDmg: 32f,
            attackRange: 2.95f,
            attackHitReach: 3.75f,
            agentRadius: 0.58f,
            colliderRadius: 0.56f,
            auraColor: new Color(1f, 0.12f, 0.12f)
        );
        if (zCity != null) created.Add(zCity);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[NightmareRosterAutoSetup] Generados {created.Count} prefabs de Modo Pesadilla en {NightmareDir}.");

        if (showDialog)
        {
            EditorUtility.DisplayDialog(
                "Modo Pesadilla actualizado",
                $"Se han generado {created.Count} prefabs en {NightmareDir}:\n" +
                "- Araña Egipcia Gigante (2.40m, 720 HP, animada)\n" +
                "- Zombie Hospitalario (2.12m, 460 HP, animado)\n" +
                "- Zombie Coloso Urbano (2.28m, 580 HP, animado)\n\n" +
                "No se ha modificado ninguna estructura de tu mapa.",
                "OK"
            );
        }

        return created;
    }

    private static GameObject BuildNightmareCreaturePrefab(
        string savePath,
        string displayName,
        string sourceModelPath,
        string animatorControllerPath,
        HorrorCreatureAI.CreatureArchetype archetype,
        float targetHeight,
        float hp,
        int coinReward,
        float chaseSpeed,
        float biteDmg,
        float punchDmg,
        float attackRange,
        float attackHitReach,
        float agentRadius,
        float colliderRadius,
        Color auraColor)
    {
        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sourceModelPath);
        if (modelPrefab == null)
        {
            Debug.LogWarning($"[NightmareRosterAutoSetup] No se encontró el modelo: {sourceModelPath}");
            return null;
        }

        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(savePath));
        root.tag = "Enemy";

        GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
        vis.name = "Creep_Model";
        vis.transform.localPosition = Vector3.zero;
        vis.transform.localRotation = Quaternion.identity;

        // Quitar colliders internos del modelo para usar el CapsuleCollider principal limpio
        foreach (Collider c in vis.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);

        // Escalar exactamente a targetHeight y apoyar los pies/patas en Y = 0
        Bounds nativeBounds = ComputeCombinedRendererBounds(vis);
        float nativeHeight = Mathf.Max(0.15f, nativeBounds.size.y);
        float scaleMult = Mathf.Clamp(targetHeight / nativeHeight, 0.2f, 12f);
        vis.transform.localScale = vis.transform.localScale * scaleMult;

        Bounds scaledBounds = ComputeCombinedRendererBounds(vis);
        vis.transform.localPosition = new Vector3(
            -scaledBounds.center.x,
            -scaledBounds.min.y,
            -scaledBounds.center.z
        );

        // Configurar Animator si tiene controlador dedicado (ej. SpiderAnimator)
        if (!string.IsNullOrEmpty(animatorControllerPath))
        {
            RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(animatorControllerPath);
            if (ctrl != null)
            {
                Animator anim = vis.GetComponentInChildren<Animator>(true);
                if (anim == null) anim = vis.AddComponent<Animator>();
                anim.runtimeAnimatorController = ctrl;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }

        float finalHeight = Mathf.Max(1.6f, targetHeight);

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.speed = chaseSpeed;
        agent.radius = agentRadius;
        agent.height = finalHeight;
        agent.stoppingDistance = Mathf.Max(1.8f, attackRange * 0.72f);
        agent.acceleration = 14f;
        agent.angularSpeed = 340f;

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, finalHeight * 0.5f, 0f);
        col.radius = colliderRadius;
        col.height = finalHeight;

        // Luz de aura carmesí
        GameObject lightObj = new GameObject("Aura");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = Vector3.up * (finalHeight * 0.65f);
        Light auraLight = lightObj.AddComponent<Light>();
        auraLight.type = LightType.Point;
        auraLight.color = auraColor;
        auraLight.intensity = 3.2f;
        auraLight.range = 7.5f;

        EnemyHealthBar bar = CreateWorldHealthBar(root.transform, finalHeight + 0.45f);

        EnemyHealth eh = root.AddComponent<EnemyHealth>();
        eh.enemyName = displayName;
        eh.isHorrorCreature = true;
        eh.maxSalud = hp;
        eh.salud = hp;
        eh.coinReward = coinReward;
        eh.healthBar = bar;
        eh.deathEffectPrefab = null;

        HorrorCreatureAI ai = root.AddComponent<HorrorCreatureAI>();
        ai.archetype = archetype;
        ai.agent = agent;
        ai.chaseSpeed = chaseSpeed;
        ai.biteDamage = biteDmg;
        ai.punchDamage = punchDmg;
        ai.attackRange = attackRange;
        ai.attackHitReach = attackHitReach;
        ai.emergeDuration = 0.90f;
        ai.emergeDepth = archetype == HorrorCreatureAI.CreatureArchetype.GiantSpider ? 1.15f : 1.35f;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, savePath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static Bounds ComputeCombinedRendererBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(go.transform.position, Vector3.one);
        bool init = false;
        foreach (Renderer r in renderers)
        {
            if (r == null || r is ParticleSystemRenderer) continue;
            if (!init) { b = r.bounds; init = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private static EnemyHealthBar CreateWorldHealthBar(Transform parent, float height)
    {
        GameObject co = new GameObject("EnemyHealthCanvas");
        co.transform.SetParent(parent, false);
        co.transform.localPosition = new Vector3(0f, height, 0f);
        co.transform.localScale = Vector3.one * 0.01f;
        co.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        co.GetComponent<RectTransform>().sizeDelta = new Vector2(150f, 24f);

        GameObject bg = new GameObject("Bg", typeof(RectTransform));
        bg.transform.SetParent(co.transform, false);
        RectTransform bRt = bg.GetComponent<RectTransform>();
        bRt.anchorMin = Vector2.zero;
        bRt.anchorMax = Vector2.one;
        bRt.offsetMin = Vector2.zero;
        bRt.offsetMax = Vector2.zero;
        bg.AddComponent<UnityEngine.UI.Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);

        GameObject fill = new GameObject("Fill", typeof(RectTransform));
        fill.transform.SetParent(co.transform, false);
        RectTransform fRt = fill.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = new Vector2(3, 3);
        fRt.offsetMax = new Vector2(-3, -3);
        UnityEngine.UI.Image fImg = fill.AddComponent<UnityEngine.UI.Image>();
        fImg.color = Color.red;

        UnityEngine.UI.Slider sl = co.AddComponent<UnityEngine.UI.Slider>();
        sl.interactable = false;
        sl.transition = UnityEngine.UI.Selectable.Transition.None;
        sl.fillRect = fRt;
        sl.minValue = 0;
        sl.maxValue = 100;
        sl.value = 100;

        EnemyHealthBar bar = co.AddComponent<EnemyHealthBar>();
        bar.slider = sl;
        bar.fillImage = fImg;
        bar.worldOffset = new Vector3(0f, height, 0f);
        return bar;
    }
}
