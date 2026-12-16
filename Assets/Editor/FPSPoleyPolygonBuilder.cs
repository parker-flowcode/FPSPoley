using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Constructor 1-Clic de Escenario POLYGON Limpio (Terreno Plano 96x96m en Y=0):
/// - Cero solapes, cero edificios dentro de montañas, cero monedas/luces flotantes antiguas, cero escalas anidadas.
/// - Posicionamiento exacto por Bounds (ignora pivotes desplazados de prefabs Synty).
/// - Aprovecha todo el mapa: Refugio Sur, Patio Central, Hangares Oeste, Radio/Torre Este,
///   Gran Cuartel Vertical Norte (20x20m con Helipuerto sobrado para el Helicóptero) y anillo de montañas POLYGON a 68m.
/// </summary>
public static class FPSPoleyPolygonBuilder
{
    private const string SyntyBase = "Assets/Synty/PolygonGeneric/Prefabs/Base/";
    private const string SyntyProps = "Assets/Synty/PolygonGeneric/Prefabs/Props/";
    private const string SyntyChars = "Assets/Synty/PolygonGeneric/Prefabs/Characters/";
    private const string SyntyFx = "Assets/Synty/PolygonGeneric/Prefabs/FX/";
    private const string SyntyStarter = "Assets/Synty/PolygonStarter/Prefabs/";
    private const string StylizedGuns = "Assets/Low Poly Stylized Gun Demo/Low Poly Stylized Gun/URP/Prefab/";
    private const string FantasyChests = "Assets/POLY STYLE - Fantasy Treasure Chest/Fantasy Treasure Chest_URP/Prefabs/Chest/";

    [MenuItem("Tools/FPSPoley/Remodelar Juego Completo Estilo POLYGON (Mapa Limpio Plano)", false, 0)]
    public static void BuildCleanPolygonArena()
    {
        // 0. Backup automático
        string scenePath = EditorSceneManager.GetActiveScene().path;
        if (!string.IsNullOrEmpty(scenePath) && File.Exists(scenePath))
        {
            string backupPath = Path.Combine(Path.GetDirectoryName(scenePath), "SampleScene_Backup.unity");
            if (!File.Exists(backupPath))
                AssetDatabase.CopyAsset(scenePath, backupPath);
        }

        // 1. Sprites Clean Vector Icons + conversión URP
        EnsureIconsImportedAsSprites();
        ConvertLegacyMaterialsToURP();

        // 2. Guardar plantillas de moneda antes de limpiar la escena vieja (SIN operador ?? en UnityEngine.Object!)
        GameObject bronzeCoinTpl = FindOrCreateCoinTemplate("MonedasBronze", "Assets/DavePixel/PirateCoin/Prefabs/Coin_Bronze.prefab");
        GameObject silverCoinTpl = FindOrCreateCoinTemplate("MonedasPlata", "Assets/DavePixel/PirateCoin/Prefabs/Coin_Silver.prefab");
        if (silverCoinTpl == null) silverCoinTpl = bronzeCoinTpl;
        GameObject goldCoinTpl = FindOrCreateCoinTemplate("MonedasOro", "Assets/DavePixel/PirateCoin/Prefabs/Coin_Gold.prefab");
        if (goldCoinTpl == null) goldCoinTpl = silverCoinTpl;

        // 3. Limpiar TODO el escenario antiguo desigual (Terrain viejo, cubos, túnel, props viejos, monedas/luces flotantes)
        CleanOldWorldCompletely();

        // 4. Crear el Suelo Plano POLYGON (110x110m en Y=0) + Anillo de Montañas POLYGON (a radio 68m -> NADA toca montañas!) + Límites invisibles
        BuildFlatPolygonGroundAndMountains();

        // 5. Configurar Sangre POLYGON, 8 Armas (1-8), Upgrades y HUD Addon (Radar + Escudo + Iconos)
        SetupPolygonBloodFX();
        GameObject rocketPrefab = CreateOrUpdateRocketPrefab("Assets/Prefabs/Bullet_Rocket.prefab");
        SetupExpandedPlayerArsenalAndUpgrades(rocketPrefab);
        SetupTacticalHUDAddon();

        // 6. Posicionar al Jugador limpio en el Refugio Sur mirando al Norte (+Z)
        PlacePlayerAtRefugeSpawn();

        // 7. Construir todas las zonas del mapa con coordenadas exactas en Y=0 (CERO solapes!)
        BuildRefugeArmoryAndPerks();              // Z = -40..-26
        List<Vector3> spawns = new List<Vector3>();
        spawns.AddRange(BuildCentralCourtyard()); // Z = -20..+6
        spawns.AddRange(BuildWestHangarWing());   // X = -36..-22
        spawns.AddRange(BuildEastRadioWing());    // X = +22..+36
        spawns.AddRange(BuildNorthVerticalHQ(out Vector3 summitCenter)); // Z = +16..+36 (20x20m, 3 plantas + Helipuerto a Y=12)

        // 9. 6 Cofres de Botín Animados en posiciones limpias y visibles
        int chestCount = SpawnCleanLootChests(summitCenter);

        // 10. Monedas (Bronce, Plata, Oro) y Botiquines/Munición repartidos en Y exacto (NADA flotando!)
        SpawnCleanCoinsAndPickups(bronzeCoinTpl, silverCoinTpl, goldCoinTpl, summitCenter);

        // 11. Zona de Extracción del Helicóptero en el centro exacto de la Azotea (20x20m)
        SummitExtractionZone extraction = RebuildSummitExtraction(summitCenter);

        // 12. Hornear NavMesh limpio sobre TODO el suelo plano + Hangares + Rampas + 3 Plantas del Cuartel
        BakeCleanNavMesh();

        // 13. Crear Monstruos POLYGON (Charred, Skeleton, Robot Boss) + 5 Rondas Aleatorias + Escuadrón SWAT Inicial
        List<GameObject> polygonMonsters = CreatePolygonNightmarePrefabs();
        ConfigureWavesAndInitialSwat(spawns, polygonMonsters, extraction);

        // 14. Iluminación limpia de día POLYGON (quita el cielo amarillo raro)
        FixCleanDaylightAndSky();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "FPSPoley — Escenario POLYGON Limpio Creado",
            "¡Escenario completamente limpio sobre terreno plano 96x96m en Y=0!\n\n" +
            "- Cero edificios dentro de montañas (montañas POLYGON en anillo exterior a 68m)\n" +
            "- Cero objetos flotando y cero solapes entre Hangar, Garage, Radio, Torre y Cuartel\n" +
            "- Gran Cuartel Norte 20x20m con rampas anchas limpias y Helipuerto amplio para el Helicóptero\n" +
            $"- {chestCount} Cofres de Botín Animados + Ascensor Táctico + 8 Armas + 4 Mesas de Mejoras\n" +
            "- Monstruos POLYGON (Charred, Skeleton, Robot Boss) + 5 Rondas aleatorias + Radar vertical\n\n" +
            "Revisa la vista Scene, pulsa Ctrl + S para guardar y dale a Play.",
            "¡Perfecto!"
        );
    }

    private static void CleanOldWorldCompletely()
    {
        // Preservar únicamente los sistemas esenciales del juego
        HashSet<string> keepNames = new HashSet<string>
        {
            "Main Camera", "Directional Light", "Global Volume", "Player", "CinemachineCamera",
            "Canvas", "EventSystem", "GameManager", "NavMesh_Surface", "SoundManager", "BloodFXManager",
            "WaveManager", "MenuManager", "TutorialManager"
        };

        // Guardar también cualquier objeto que tenga scripts core
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (keepNames.Contains(root.name)) continue;
            if (root.GetComponent<GameManager>() != null ||
                root.GetComponent<PlayerController>() != null ||
                root.GetComponent<WaveManager>() != null ||
                root.GetComponent<MenuManager>() != null ||
                root.GetComponent<TutorialManager>() != null ||
                root.GetComponent<NavMeshSurface>() != null ||
                root.GetComponent<Canvas>() != null ||
                root.GetComponent<Camera>() != null ||
                root.GetComponent<Light>() != null)
            {
                continue;
            }

            Object.DestroyImmediate(root);
        }
    }

    private static void BuildFlatPolygonGroundAndMountains()
    {
        GameObject world = new GameObject("MundoPolygon_Terreno");

        // Materiales limpios POLYGON (tierra/hierba táctica + asfalto patio)
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pickups"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");

        Material groundMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_PolygonGround.mat", new Color(0.32f, 0.44f, 0.28f), 0.12f);
        Material courtyardMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_PolygonAsphalt.mat", new Color(0.34f, 0.36f, 0.39f), 0.22f);
        Material roadMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_PolygonRoad.mat", new Color(0.25f, 0.27f, 0.30f), 0.25f);

        // Suelo principal 140x140m (cara superior exactamente en Y = 0)
        CreateBox(world.transform, "SueloBase_Valle", new Vector3(0f, -0.5f, 0f), new Vector3(140f, 1f, 140f), groundMat);

        // Pavimento táctico del Refugio, Patio Central y Caminos (Y = 0.02m, 0 Z-fighting)
        CreateBox(world.transform, "Pavimento_Refugio", new Vector3(0f, -0.02f, -35f), new Vector3(36f, 0.08f, 18f), courtyardMat);
        CreateBox(world.transform, "Pavimento_PatioCentral", new Vector3(0f, -0.02f, -7f), new Vector3(34f, 0.08f, 34f), courtyardMat);
        CreateBox(world.transform, "Camino_Norte", new Vector3(0f, -0.01f, 12f), new Vector3(10f, 0.08f, 14f), roadMat);
        CreateBox(world.transform, "Camino_Oeste", new Vector3(-22f, -0.01f, -2f), new Vector3(16f, 0.08f, 8f), roadMat);
        CreateBox(world.transform, "Camino_Este", new Vector3(22f, -0.01f, -2f), new Vector3(16f, 0.08f, 8f), roadMat);

        // Muralla perimetral militar POLYGON 360° bien marcada en +-47m (muros, pilares, torres de esquina y barreras)
        BuildPerimeterFortressWall(world.transform);

        // Límites invisibles de seguridad detrás de la muralla (+-49m) para evitar cualquier salida por salto/glitch
        CreateInvisibleWall(world.transform, "Limite_Norte", new Vector3(0f, 15f, 49f), new Vector3(100f, 30f, 2f));
        CreateInvisibleWall(world.transform, "Limite_Sur", new Vector3(0f, 15f, -49f), new Vector3(100f, 30f, 2f));
        CreateInvisibleWall(world.transform, "Limite_Este", new Vector3(49f, 15f, 0f), new Vector3(2f, 30f, 100f));
        CreateInvisibleWall(world.transform, "Limite_Oeste", new Vector3(-49f, 15f, 0f), new Vector3(2f, 30f, 100f));

        // Anillo 360° de Montañas POLYGON de Synty en radio 66-74m (lejos de todos los edificios -> 0 traspasos!)
        GameObject mtnA = AssetDatabase.LoadAssetAtPath<GameObject>(SyntyStarter + "SM_Generic_Mountains_Grass_02.prefab");
        GameObject mtnB = AssetDatabase.LoadAssetAtPath<GameObject>(SyntyStarter + "SM_Generic_Mountains_Soft_01.prefab");
        int mtnCount = 16;
        for (int i = 0; i < mtnCount; i++)
        {
            float angle = (i / (float)mtnCount) * Mathf.PI * 2f;
            float radius = (i % 2 == 0) ? 72f : 68f;
            Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, -1f, Mathf.Sin(angle) * radius);
            GameObject prefab = (i % 2 == 0) ? (mtnA != null ? mtnA : mtnB) : (mtnB != null ? mtnB : mtnA);
            if (prefab != null)
            {
                GameObject m = (GameObject)PrefabUtility.InstantiatePrefab(prefab, world.transform);
                m.name = $"MontanaPolygon_{i + 1}";
                m.transform.position = pos;
                m.transform.rotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg + 90f, 0f);
                m.transform.localScale = new Vector3(1.45f, 1.55f + (i % 3) * 0.25f, 1.45f);
                m.isStatic = true;
                MarkNavMeshIgnored(m);
            }
        }

        // Árboles y rocas POLYGON bien separados de la muralla (+-47m) y de los edificios
        string[] trees = { "SM_Generic_Tree_01.prefab", "SM_Generic_Tree_02.prefab", "SM_Generic_Tree_03.prefab", "SM_Generic_Tree_04.prefab" };
        string[] rocks = { "SM_Generic_Small_Rocks_01.prefab", "SM_Generic_Small_Rocks_02.prefab", "SM_Generic_Small_Rocks_03.prefab" };
        Vector3[] borderSpots =
        {
            new Vector3(-39, 0, -39), new Vector3(-24, 0, -40), new Vector3(24, 0, -40), new Vector3(39, 0, -39),
            new Vector3(-40, 0, -24), new Vector3(-40, 0,  26), new Vector3(40, 0, -24), new Vector3(40, 0,  26),
            new Vector3(-36, 0,  40), new Vector3(-20, 0,  40), new Vector3(20, 0,  40), new Vector3(36, 0,  40)
        };
        for (int i = 0; i < borderSpots.Length; i++)
        {
            PlacePrefabBottomAt(SyntyStarter + trees[i % trees.Length], $"Arbol_{i + 1}", borderSpots[i], Quaternion.Euler(0f, i * 53f, 0f), Vector3.one * 1.15f, world.transform, addCollider: true);
            PlacePrefabBottomAt(SyntyStarter + rocks[i % rocks.Length], $"Roca_{i + 1}", borderSpots[i] + new Vector3(2.0f, 0f, -1.4f), Quaternion.Euler(0f, i * 31f, 0f), Vector3.one * 1.05f, world.transform, addCollider: true);
        }

        // Anillo de nubes POLYGON alto en el cielo (ignorado por el NavMesh para no hornear azul en las nubes!)
        GameObject clouds = PlacePrefabBottomAt(SyntyStarter + "SM_Generic_CloudRing_01.prefab", "NubesPolygon", new Vector3(0f, 52f, 0f), Quaternion.identity, Vector3.one * 2.1f, world.transform, addCollider: false);
        if (clouds != null) MarkNavMeshIgnored(clouds);
    }

    /// <summary>
    /// Muralla perimetral militar 360° en +-47m con muros de hormigón, contrafuertes, valla superior,
    /// 4 torres de vigilancia en las esquinas y barricadas militares para delimitar el mapa con claridad.
    /// </summary>
    private static void BuildPerimeterFortressWall(Transform parent)
    {
        GameObject wallRoot = new GameObject("MurallaPerimetral");
        wallRoot.transform.SetParent(parent, false);

        Material wallMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryConcrete.mat", new Color(0.56f, 0.58f, 0.60f), 0.22f);
        Material trimMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryDarkTrim.mat", new Color(0.22f, 0.24f, 0.28f), 0.35f);
        Material warnMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_HelipadPaint.mat", new Color(0.95f, 0.78f, 0.14f), 0.30f);

        float edge = 47.0f;
        float span = edge * 2f; // 94m
        float wallH = 3.8f;
        float wallT = 1.2f;

        // 4 lienzos continuos de muralla + remate superior oscuro + franja amarilla de advertencia
        CreateBox(wallRoot.transform, "Muralla_Norte", new Vector3(0f, wallH * 0.5f, edge), new Vector3(span, wallH, wallT), wallMat);
        CreateBox(wallRoot.transform, "Muralla_Sur",   new Vector3(0f, wallH * 0.5f, -edge), new Vector3(span, wallH, wallT), wallMat);
        CreateBox(wallRoot.transform, "Muralla_Este",  new Vector3(edge, wallH * 0.5f, 0f), new Vector3(wallT, wallH, span), wallMat);
        CreateBox(wallRoot.transform, "Muralla_Oeste", new Vector3(-edge, wallH * 0.5f, 0f), new Vector3(wallT, wallH, span), wallMat);

        CreateBox(wallRoot.transform, "Remate_Norte", new Vector3(0f, wallH + 0.2f, edge), new Vector3(span + 0.6f, 0.4f, wallT + 0.35f), trimMat);
        CreateBox(wallRoot.transform, "Remate_Sur",   new Vector3(0f, wallH + 0.2f, -edge), new Vector3(span + 0.6f, 0.4f, wallT + 0.35f), trimMat);
        CreateBox(wallRoot.transform, "Remate_Este",  new Vector3(edge, wallH + 0.2f, 0f), new Vector3(wallT + 0.35f, 0.4f, span + 0.6f), trimMat);
        CreateBox(wallRoot.transform, "Remate_Oeste", new Vector3(-edge, wallH + 0.2f, 0f), new Vector3(wallT + 0.35f, 0.4f, span + 0.6f), trimMat);

        // Franja táctica amarilla interior a altura de pecho para marcar el perímetro visualmente
        CreateDecal(wallRoot.transform, "Franja_N", new Vector3(0f, 1.35f, edge - 0.62f), new Vector3(span - 2f, 0.22f, 0.05f), warnMat);
        CreateDecal(wallRoot.transform, "Franja_S", new Vector3(0f, 1.35f, -edge + 0.62f), new Vector3(span - 2f, 0.22f, 0.05f), warnMat);
        CreateDecal(wallRoot.transform, "Franja_E", new Vector3(edge - 0.62f, 1.35f, 0f), new Vector3(0.05f, 0.22f, span - 2f), warnMat);
        CreateDecal(wallRoot.transform, "Franja_O", new Vector3(-edge + 0.62f, 1.35f, 0f), new Vector3(0.05f, 0.22f, span - 2f), warnMat);

        // Contrafuertes / pilares cada 12m en los 4 muros
        for (float d = -42f; d <= 42f; d += 12f)
        {
            CreateBox(wallRoot.transform, $"Pilar_N_{d:0}", new Vector3(d, 2.25f, edge - 0.2f), new Vector3(1.6f, 4.5f, 1.8f), trimMat);
            CreateBox(wallRoot.transform, $"Pilar_S_{d:0}", new Vector3(d, 2.25f, -edge + 0.2f), new Vector3(1.6f, 4.5f, 1.8f), trimMat);
            CreateBox(wallRoot.transform, $"Pilar_E_{d:0}", new Vector3(edge - 0.2f, 2.25f, d), new Vector3(1.8f, 4.5f, 1.6f), trimMat);
            CreateBox(wallRoot.transform, $"Pilar_O_{d:0}", new Vector3(-edge + 0.2f, 2.25f, d), new Vector3(1.8f, 4.5f, 1.6f), trimMat);
        }

        // 4 Torres de vigilancia militares en las esquinas (+ baliza de luz)
        (Vector3 pos, float rotY, string name)[] cornerTowers =
        {
            (new Vector3(-44.0f, 0f,  44.0f),  135f, "TorrePerimetro_NO"),
            (new Vector3( 44.0f, 0f,  44.0f), -135f, "TorrePerimetro_NE"),
            (new Vector3(-44.0f, 0f, -44.0f),   45f, "TorrePerimetro_SO"),
            (new Vector3( 44.0f, 0f, -44.0f),  -45f, "TorrePerimetro_SE")
        };
        foreach (var tw in cornerTowers)
        {
            GameObject tObj = PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Buildings/Tower1.prefab",
                tw.name, tw.pos, Quaternion.Euler(0f, tw.rotY, 0f), Vector3.one * 1.15f, wallRoot.transform, addCollider: true);
            if (tObj == null)
                CreateBox(wallRoot.transform, tw.name, tw.pos + Vector3.up * 3.5f, new Vector3(3.6f, 7f, 3.6f), trimMat);
            AddTacticalLight(wallRoot.transform, tw.name + "_Luz", tw.pos + Vector3.up * 6.5f, new Color(1f, 0.78f, 0.38f), 2.5f, 18f);
        }

        // Barricadas militares reforzando el interior del perímetro
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "BarricadaPerim_N1", new Vector3(-16f, 0f, 44.8f), Quaternion.identity, Vector3.one, wallRoot.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "BarricadaPerim_N2", new Vector3( 16f, 0f, 44.8f), Quaternion.identity, Vector3.one, wallRoot.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "BarricadaPerim_O1", new Vector3(-44.8f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, wallRoot.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "BarricadaPerim_E1", new Vector3( 44.8f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, wallRoot.transform, addCollider: true);
    }

    private static void PlacePlayerAtRefugeSpawn()
    {
        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        if (player == null) return;
        // Spawnear dentro de la Casa Base mirando hacia la puerta principal (+Z, Patio Central)
        player.transform.position = new Vector3(0f, 1.0f, -31.0f);
        player.transform.rotation = Quaternion.identity;
        EditorUtility.SetDirty(player.transform);

        // Asegurar que al morir el jugador reaparezca siempre dentro de la Casa Base
        PlayerHealth ph = player.GetComponent<PlayerHealth>();
        if (ph != null)
        {
            ph.respawnPoint = null;
            EditorUtility.SetDirty(ph);
        }
    }

    private static void BuildRefugeArmoryAndPerks()
    {
        GameObject root = new GameObject("ArmeriaRefugio");
        int layer = LayerMask.NameToLayer("Interactuable");
        if (layer < 0) layer = 0;

        // 1. Casa Base Militar POLYGON 100% transitable (24x14m en Z=-35, entrada plana sin escalón y rampa suave a la azotea!)
        BuildWalkableBaseHouse(root.transform);

        // 2. Caja de Depósito Militar centrada DENTRO de la Casa Base
        GameObject dep = new GameObject("CajaDepositoRefugio");
        dep.transform.SetParent(root.transform, false);
        dep.transform.position = new Vector3(0f, 0f, -34.5f);
        dep.layer = layer;
        BoxCollider depCol = dep.AddComponent<BoxCollider>();
        depCol.center = new Vector3(0f, 0.55f, 0f);
        depCol.size = new Vector3(1.6f, 1.1f, 1.4f);
        dep.AddComponent<DepositBox>();
        GameObject crateVis = PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Crate_01.prefab", "CrateDeposit",
            dep.transform.position, Quaternion.identity, Vector3.one * 1.2f, dep.transform, addCollider: false);
        if (crateVis != null) SetLayerRecursively(crateVis, layer);
        AddTacticalLight(dep.transform, "LuzCajaDeposito", dep.transform.position + Vector3.up * 2.2f, new Color(1f, 0.85f, 0.35f), 2.8f, 8f);

        // 3. 7 Mesas POLYGON de Armería alineadas DENTRO de la Casa Base (muro trasero Z=-39.5)
        GameObject tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SyntyProps + "SM_Gen_Prop_Table_01.prefab");
        (string id, string name, int cost, string model, Vector3 pos)[] weapons =
        {
            ("Uzi",             "Uzi",          5,  "Assets/Low Poly Weapons VOL.1/Prefabs/Uzi.prefab",          new Vector3(-9.0f, 0f, -39.5f)),
            ("Bennelli_M4",     "Escopeta M4",  10, "Assets/Low Poly Weapons VOL.1/Prefabs/Bennelli_M4.prefab",  new Vector3(-6.0f, 0f, -39.5f)),
            ("AK74",            "AK-74",        15, "Assets/Low Poly Weapons VOL.1/Prefabs/AK74.prefab",         new Vector3(-3.0f, 0f, -39.5f)),
            ("M107",            "M107 Franco",  22, "Assets/Low Poly Weapons VOL.1/Prefabs/M107.prefab",         new Vector3( 0.0f, 0f, -39.5f)),
            ("CarabinaTactica", "Carabina",     26, StylizedGuns + "Assult Rifel 2 .prefab",                     new Vector3( 3.0f, 0f, -39.5f)),
            ("M249",            "M249 Pesada",  32, "Assets/Low Poly Weapons VOL.1/Prefabs/M249.prefab",         new Vector3( 6.0f, 0f, -39.5f)),
            ("Launcher1",       "Lanzacohetes", 40, StylizedGuns + "Launcher 1 .prefab",                         new Vector3( 9.0f, 0f, -39.5f))
        };
        foreach (var w in weapons)
            CreateWeaponStand(root.transform, w.pos, w.id, w.name, w.cost, w.model, tablePrefab, layer);

        // 4. 4 Mesas de Mejoras Permanentes (Perks) DENTRO de la Casa Base (laterales Oeste y Este)
        CreatePerkStand(root.transform, new Vector3(-9.5f, 0f, -35.8f), UpgradeShopStand.PerkType.EscudoAntibalas, 8, SyntyStarter + "SM_Wep_Shield_04.prefab", tablePrefab, layer);
        CreatePerkStand(root.transform, new Vector3(-9.5f, 0f, -32.6f), UpgradeShopStand.PerkType.MunicionPerforante, 10, SyntyProps + "SM_Gen_Prop_Crate_02.prefab", tablePrefab, layer);
        CreatePerkStand(root.transform, new Vector3( 9.5f, 0f, -35.8f), UpgradeShopStand.PerkType.BotasTacticas, 8, SyntyProps + "SM_Gen_Prop_Potion_01.prefab", tablePrefab, layer);
        CreatePerkStand(root.transform, new Vector3( 9.5f, 0f, -32.6f), UpgradeShopStand.PerkType.ManosAgiles, 9, SyntyProps + "SM_Gen_Prop_Crate_03.prefab", tablePrefab, layer);

        // 5. Estación de Suministros (Botiquín + Munición/Granada) DENTRO de la Casa Base para los descansos
        SpawnCleanPickup(root.transform, "Botiquin_Base", new Vector3(-5.2f, 0.55f, -34.5f), PickupItem.PickupType.Botiquin);
        SpawnCleanPickup(root.transform, "Municion_Base", new Vector3( 5.2f, 0.55f, -34.5f), PickupItem.PickupType.MunicionYGranada);
    }

    /// <summary>
    /// Casa Base Militar enterable sin saltar (suelo plano a Y=0, puerta principal de 8m, puertas laterales,
    /// interior amplio con toda la armería y perks, y rampa-escalera exterior suave hasta la azotea de vigilancia).
    /// </summary>
    private static void BuildWalkableBaseHouse(Transform parent)
    {
        GameObject house = new GameObject("Casa_Base_Refugio");
        house.transform.SetParent(parent, false);

        Material wallMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_BaseHouseWall.mat", new Color(0.68f, 0.65f, 0.58f), 0.18f);
        Material trimMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryDarkTrim.mat", new Color(0.22f, 0.24f, 0.28f), 0.35f);
        Material roofMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryConcrete.mat", new Color(0.56f, 0.58f, 0.60f), 0.22f);
        Material safeMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_BaseSafeStrip.mat", new Color(0.18f, 0.85f, 0.45f), 0.40f);

        // Dimensiones: X in [-12, +12] (24m), Z in [-42, -28] (14m), Altura techo Y = 4.6m
        float wallH = 4.6f;
        float wallT = 0.5f;

        // Muro trasero Sur (Z = -42)
        CreateBox(house.transform, "Muro_Sur", new Vector3(0f, wallH * 0.5f, -42f), new Vector3(24.5f, wallH, wallT), wallMat);

        // Fachada Norte (Z = -28) con abertura principal gigante de 8m (X en [-4, +4]) SIN escalón!
        CreateBox(house.transform, "Muro_Norte_Izq", new Vector3(-8f, wallH * 0.5f, -28f), new Vector3(8.2f, wallH, wallT), wallMat);
        CreateBox(house.transform, "Muro_Norte_Der", new Vector3( 8f, wallH * 0.5f, -28f), new Vector3(8.2f, wallH, wallT), wallMat);
        CreateBox(house.transform, "Dintel_Entrada", new Vector3( 0f, 4.1f, -28f), new Vector3(8.2f, 1.0f, wallT + 0.15f), trimMat);
        CreateDecal(house.transform, "Letrero_Base", new Vector3( 0f, 4.1f, -27.65f), new Vector3(6.4f, 0.30f, 0.08f), safeMat);

        // Muro Oeste (X = -12) con puerta lateral abierta de 3.4m (Z en [-32.4, -29.0])
        CreateBox(house.transform, "Muro_Oeste_Sur",   new Vector3(-12f, wallH * 0.5f, -37.2f), new Vector3(wallT, wallH, 9.6f), wallMat);
        CreateBox(house.transform, "Dintel_Oeste",     new Vector3(-12f, 4.1f, -30.7f), new Vector3(wallT + 0.1f, 1.0f, 3.6f), trimMat);
        CreateBox(house.transform, "Muro_Oeste_Norte", new Vector3(-12f, wallH * 0.5f, -28.5f), new Vector3(wallT, wallH, 1.2f), wallMat);

        // Muro Este (X = +12) sólido limpio (la rampa exterior a la azotea discurre pegada por fuera en X=+13.9 -> 0 puertas bloqueadas!)
        CreateBox(house.transform, "Muro_Este", new Vector3(12f, wallH * 0.5f, -35f), new Vector3(wallT, wallH, 14.2f), wallMat);

        // 4 Pilares de esquina decorativos
        CreateBox(house.transform, "Pilar_Casa_NO", new Vector3(-12f, wallH * 0.5f, -28f), new Vector3(0.9f, wallH + 0.3f, 0.9f), trimMat);
        CreateBox(house.transform, "Pilar_Casa_NE", new Vector3( 12f, wallH * 0.5f, -28f), new Vector3(0.9f, wallH + 0.3f, 0.9f), trimMat);
        CreateBox(house.transform, "Pilar_Casa_SO", new Vector3(-12f, wallH * 0.5f, -42f), new Vector3(0.9f, wallH + 0.3f, 0.9f), trimMat);
        CreateBox(house.transform, "Pilar_Casa_SE", new Vector3( 12f, wallH * 0.5f, -42f), new Vector3(0.9f, wallH + 0.3f, 0.9f), trimMat);

        // Techo / Azotea transitable (cara superior exacta en Y = 4.6m) + parapetos bajos (abierto en Este para la rampa!)
        CreateBox(house.transform, "Techo_Base", new Vector3(0f, wallH - 0.25f, -35f), new Vector3(24.8f, 0.5f, 14.8f), roofMat);
        CreateBox(house.transform, "Parapet_Casa_N", new Vector3(0f, wallH + 0.45f, -27.8f), new Vector3(24.6f, 0.9f, 0.4f), trimMat);
        CreateBox(house.transform, "Parapet_Casa_S", new Vector3(0f, wallH + 0.45f, -42.2f), new Vector3(24.6f, 0.9f, 0.4f), trimMat);
        CreateBox(house.transform, "Parapet_Casa_O", new Vector3(-12.2f, wallH + 0.45f, -35f), new Vector3(0.4f, 0.9f, 14.4f), trimMat);
        CreateBox(house.transform, "Parapet_Casa_E_N", new Vector3(12.2f, wallH + 0.45f, -32.2f), new Vector3(0.4f, 0.9f, 8.8f), trimMat);

        // Escalera-Rampa exterior suave en el lateral Este (pendiente ~19°, 100% caminable sin saltar!)
        CreateCleanRamp(house.transform, "Rampa_Techo_Base", new Vector3(13.9f, 0f, -27.5f), new Vector3(13.9f, wallH, -39.2f), 3.0f, roofMat, trimMat);
        CreateBox(house.transform, "Descanso_Techo_Base", new Vector3(13.9f, wallH - 0.255f, -40.8f), new Vector3(3.4f, 0.5f, 3.2f), roofMat);
        CreateBox(house.transform, "Pilar_Rampa_Base", new Vector3(15.2f, (wallH - 0.5f) * 0.5f, -41.9f), new Vector3(0.6f, wallH - 0.5f, 0.6f), trimMat);

        // Iluminación interior clara y acogedora + luz verde de zona segura en la entrada
        AddTacticalLight(house.transform, "Luz_Base_Centro", new Vector3( 0f, 3.9f, -35f), new Color(1f, 0.95f, 0.85f), 2.8f, 16f);
        AddTacticalLight(house.transform, "Luz_Base_Izq",    new Vector3(-7f, 3.9f, -36f), new Color(1f, 0.92f, 0.80f), 2.2f, 13f);
        AddTacticalLight(house.transform, "Luz_Base_Der",    new Vector3( 7f, 3.9f, -36f), new Color(1f, 0.92f, 0.80f), 2.2f, 13f);
        AddTacticalLight(house.transform, "Luz_Entrada_Base",new Vector3( 0f, 3.5f, -27.2f), new Color(0.25f, 1f, 0.55f), 2.4f, 10f);
    }

    private static List<Vector3> BuildCentralCourtyard()
    {
        GameObject root = new GameObject("PatioCentral");
        List<Vector3> spawns = new List<Vector3>();

        // Vehículos tácticos y coberturas bien separados (cero solapes!)
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Vehicles/Hummer_003.prefab", "Hummer_Oeste",
            new Vector3(-10f, 0f, -12f), Quaternion.Euler(0f, 35f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt(SyntyStarter + "SM_PolygonCity_Veh_Car_Small_01.prefab", "Coche_Este",
            new Vector3(10f, 0f, -14f), Quaternion.Euler(0f, -40f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Vehicles/Tank_006.prefab", "Tanque_Centro",
            new Vector3(0f, 0f, -2f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.85f, 0.85f, 0.85f), root.transform, addCollider: true);

        // Barreras y cajas de cobertura simétricas
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "Barrera_SW", new Vector3(-8f, 0f, -20f), Quaternion.Euler(0f, 15f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "Barrera_SE", new Vector3( 8f, 0f, -20f), Quaternion.Euler(0f, -15f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Crate_Preset_01.prefab", "Cajas_NW", new Vector3(-11f, 0f, 4f), Quaternion.Euler(0f, 20f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Crate_Preset_01.prefab", "Cajas_NE", new Vector3( 11f, 0f, 4f), Quaternion.Euler(0f, -25f, 0f), Vector3.one, root.transform, addCollider: true);

        spawns.Add(new Vector3(-7f, 0f, -4f));
        spawns.Add(new Vector3( 7f, 0f, -4f));
        spawns.Add(new Vector3(-14f, 0f, -16f));
        spawns.Add(new Vector3( 14f, 0f, -16f));
        spawns.Add(new Vector3( 0f, 0f, 8f));
        return spawns;
    }

    private static List<Vector3> BuildWestHangarWing()
    {
        GameObject root = new GameObject("AlaOeste_Hangares");
        List<Vector3> spawns = new List<Vector3>();

        // Hangar1 y Garage1 separados 20m entre sí -> 0 solapes!
        PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Buildings/Hangar1.prefab", "Hangar_Principal",
            new Vector3(-31f, 0f, -10f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Buildings/Garage1.prefab", "Garage_Tactico",
            new Vector3(-31f, 0f, 12f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container1.prefab", "Contenedor_Oeste",
            new Vector3(-22f, 0f, 2f), Quaternion.Euler(0f, 0f, 0f), Vector3.one, root.transform, addCollider: true);

        spawns.Add(new Vector3(-24f, 0f, -10f));
        spawns.Add(new Vector3(-24f, 0f, 12f));
        spawns.Add(new Vector3(-35f, 0f, 2f));
        return spawns;
    }

    private static List<Vector3> BuildEastRadioWing()
    {
        GameObject root = new GameObject("AlaEste_RadioYTorre");
        List<Vector3> spawns = new List<Vector3>();

        // Estación de Radio y UNA sola Torre de Vigilancia separadas 20m -> 0 solapes!
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Buildings/Radiostation_001.prefab", "EstacionRadio",
            new Vector3(31f, 0f, -10f), Quaternion.Euler(0f, -90f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Buildings/Tower_003.prefab", "TorreVigilancia",
            new Vector3(31f, 0f, 12f), Quaternion.Euler(0f, -90f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container2.prefab", "Contenedor_Este",
            new Vector3(22f, 0f, 2f), Quaternion.Euler(0f, 0f, 0f), Vector3.one, root.transform, addCollider: true);

        spawns.Add(new Vector3(24f, 0f, -10f));
        spawns.Add(new Vector3(24f, 0f, 12f));
        spawns.Add(new Vector3(35f, 0f, 2f));
        return spawns;
    }

    /// <summary>
    /// Gran Cuartel Vertical Norte (20x20m centrado en X=0, Z=+26, 3 Plantas + Helipuerto a Y=12m).
    /// Todas las piezas se colocan por Bounds exactos y SIN escalas anidadas -> 0 palos estirados, 0 huecos,
    /// y el Helicóptero cabe sobradísimo con 6m libres a cada lado!
    /// </summary>
    private static List<Vector3> BuildNorthVerticalHQ(out Vector3 summitCenter)
    {
        GameObject root = new GameObject("CuartelNorte_Vertical");
        List<Vector3> spawns = new List<Vector3>();

        Material concreteMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryConcrete.mat", new Color(0.56f, 0.58f, 0.60f), 0.22f);
        Material trimMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MilitaryDarkTrim.mat", new Color(0.22f, 0.24f, 0.28f), 0.35f);
        Material helipadMat = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_HelipadPaint.mat", new Color(0.95f, 0.78f, 0.14f), 0.30f);

        Vector3 hqCenter = new Vector3(0f, 0f, 26f);
        float size = 20f;      // 20x20m -> X in [-10, +10], Z in [+16, +36]
        float floorH = 4.0f;   // 3 plantas: Y=4, Y=8, Y=12 (Helipuerto!)
        float slabT = 0.5f;

        // 4 Columnas maestras de esquina limpias (de Y=0 hasta Y=11.5, debajo del Helipuerto)
        float colOff = 9.4f;
        Vector3[] cols =
        {
            hqCenter + new Vector3( colOff, 0f,  colOff),
            hqCenter + new Vector3(-colOff, 0f,  colOff),
            hqCenter + new Vector3( colOff, 0f, -colOff),
            hqCenter + new Vector3(-colOff, 0f, -colOff)
        };
        for (int i = 0; i < cols.Length; i++)
            CreateBox(root.transform, $"Columna_{i + 1}", cols[i] + Vector3.up * 5.75f, new Vector3(1.1f, 11.5f, 1.1f), trimMat);

        // Planta 0 interior del Cuartel (coberturas y luz)
        PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Crate_01.prefab", "HQ_P0_Crate1", hqCenter + new Vector3(-4f, 0f, 2f), Quaternion.identity, Vector3.one * 1.2f, root.transform, addCollider: true);
        PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Shelf_01.prefab", "HQ_P0_Shelf", hqCenter + new Vector3(5f, 0f, 5f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 1.2f, root.transform, addCollider: true);
        spawns.Add(hqCenter + new Vector3(0f, 0f, 0f));

        // --- RAMPA 1 (Sur exterior: Y=0 -> Y=4, X de -7 a +7 en Z = 13.8) ---
        CreateCleanRamp(root.transform, "Rampa_P0_a_P1", new Vector3(-6.5f, 0f, 13.8f), new Vector3(6.5f, 4f, 13.8f), 3.6f, concreteMat, trimMat);
        CreateBox(root.transform, "Descanso_P1", new Vector3(8.5f, 3.75f, 13.8f), new Vector3(4.2f, slabT, 4.2f), concreteMat);
        CreateBox(root.transform, "Pilar_DescansoP1", new Vector3(9.8f, 1.75f, 15.2f), new Vector3(0.7f, 3.5f, 0.7f), trimMat);

        // --- PLANTA 1 (Y = 4m) ---
        BuildCleanHQFloor(root.transform, "HQ_Planta_1", hqCenter + Vector3.up * 4f, size, slabT, concreteMat, trimMat, openSE: true, openNE: false, openNW: false);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "P1_Barrera1", hqCenter + new Vector3(-4f, 4f, -3f), Quaternion.Euler(0f, 20f, 0f), Vector3.one, root.transform, addCollider: true);
        PlacePrefabBottomAt(SyntyProps + "SM_Gen_Prop_Crate_Preset_01.prefab", "P1_Cajas", hqCenter + new Vector3(3f, 4f, 4f), Quaternion.Euler(0f, -30f, 0f), Vector3.one, root.transform, addCollider: true);
        AddTacticalLight(root.transform, "Luz_P1", hqCenter + Vector3.up * 6.8f, new Color(1f, 0.90f, 0.75f), 2.2f, 20f);
        spawns.Add(hqCenter + new Vector3(-4f, 4f, 4f));
        spawns.Add(hqCenter + new Vector3(4f, 4f, -4f));

        // --- RAMPA 2 (Este exterior: Y=4 -> Y=8, Z de 19.5 a 32.5 en X = +12.2) ---
        CreateBox(root.transform, "Inicio_R2", new Vector3(12.2f, 3.75f, 17.5f), new Vector3(4.2f, slabT, 4.2f), concreteMat);
        CreateCleanRamp(root.transform, "Rampa_P1_a_P2", new Vector3(12.2f, 4f, 19.5f), new Vector3(12.2f, 8f, 32.5f), 3.6f, concreteMat, trimMat);
        CreateBox(root.transform, "Descanso_P2", new Vector3(12.2f, 7.75f, 34.5f), new Vector3(4.2f, slabT, 4.2f), concreteMat);
        CreateBox(root.transform, "Pilar_DescansoP2", new Vector3(13.6f, 3.75f, 35.8f), new Vector3(0.7f, 7.5f, 0.7f), trimMat);

        // --- PLANTA 2 (Y = 8m) ---
        BuildCleanHQFloor(root.transform, "HQ_Planta_2", hqCenter + Vector3.up * 8f, size, slabT, concreteMat, trimMat, openSE: false, openNE: true, openNW: false);
        PlacePrefabBottomAt("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container1.prefab", "P2_Contenedor", hqCenter + new Vector3(-4f, 8f, 0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.85f, 0.85f, 0.85f), root.transform, addCollider: true);
        PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_004.prefab", "P2_Barrera", hqCenter + new Vector3(4f, 8f, -4f), Quaternion.Euler(0f, 15f, 0f), Vector3.one, root.transform, addCollider: true);
        AddTacticalLight(root.transform, "Luz_P2", hqCenter + Vector3.up * 10.8f, new Color(0.70f, 0.90f, 1f), 2.4f, 20f);
        spawns.Add(hqCenter + new Vector3(-4f, 8f, -5f));
        spawns.Add(hqCenter + new Vector3(4f, 8f, 4f));

        // --- RAMPA 3 (Norte exterior: Y=8 -> Y=12 Helipuerto, X de +6.5 a -6.5 en Z = 38.2) ---
        CreateBox(root.transform, "Inicio_R3", new Vector3(8.5f, 7.75f, 38.2f), new Vector3(4.2f, slabT, 4.2f), concreteMat);
        CreateCleanRamp(root.transform, "Rampa_P2_a_Cima", new Vector3(6.5f, 8f, 38.2f), new Vector3(-6.5f, 12f, 38.2f), 3.6f, concreteMat, trimMat);
        CreateBox(root.transform, "Descanso_Cima", new Vector3(-8.5f, 11.75f, 38.2f), new Vector3(4.2f, slabT, 4.2f), concreteMat);
        CreateBox(root.transform, "Pilar_DescansoCima", new Vector3(-9.8f, 5.75f, 39.5f), new Vector3(0.7f, 11.5f, 0.7f), trimMat);

        // --- PLANTA 3 — AZOTEA HELIPUERTO 20x20m (Y = 12m) ---
        summitCenter = hqCenter + Vector3.up * (3 * floorH);
        BuildCleanHQFloor(root.transform, "HQ_Helipuerto_Cima", summitCenter, size, slabT, concreteMat, trimMat, openSE: false, openNE: false, openNW: true);

        // Marcas amarillas "H" gigantes y limpias en el Helipuerto (sin collider)
        CreateDecal(root.transform, "H_Left", summitCenter + new Vector3(-3.0f, 0.02f, 0f), new Vector3(0.7f, 0.04f, 8.0f), helipadMat);
        CreateDecal(root.transform, "H_Right", summitCenter + new Vector3(3.0f, 0.02f, 0f), new Vector3(0.7f, 0.04f, 8.0f), helipadMat);
        CreateDecal(root.transform, "H_Mid", summitCenter + new Vector3(0f, 0.02f, 0f), new Vector3(6.0f, 0.04f, 0.7f), helipadMat);
        CreateDecal(root.transform, "H_BorderN", summitCenter + new Vector3(0f, 0.02f, 7.2f), new Vector3(14.4f, 0.04f, 0.35f), helipadMat);
        CreateDecal(root.transform, "H_BorderS", summitCenter + new Vector3(0f, 0.02f, -7.2f), new Vector3(14.4f, 0.04f, 0.35f), helipadMat);
        CreateDecal(root.transform, "H_BorderE", summitCenter + new Vector3(7.2f, 0.02f, 0f), new Vector3(0.35f, 0.04f, 14.4f), helipadMat);
        CreateDecal(root.transform, "H_BorderW", summitCenter + new Vector3(-7.2f, 0.02f, 0f), new Vector3(0.35f, 0.04f, 14.4f), helipadMat);

        // Helicóptero centrado con muchísimo espacio libre alrededor!
        GameObject heli = PlacePrefabBottomAt("Assets/ithappy/Military_Free/Prefabs/Vehicles/Helicopter_001.prefab", "Cima_Helicoptero",
            summitCenter, Quaternion.Euler(0f, 145f, 0f), new Vector3(0.95f, 0.95f, 0.95f), root.transform, addCollider: true);
        if (heli != null && heli.GetComponent<HelicopterRotorAnimator>() == null)
            heli.AddComponent<HelicopterRotorAnimator>();

        spawns.Add(summitCenter + new Vector3(-6.5f, 0f, -6.5f));
        spawns.Add(summitCenter + new Vector3( 6.5f, 0f, -6.5f));
        return spawns;
    }

    private static void BuildCleanHQFloor(
        Transform parent, string name, Vector3 topCenter, float size, float slabT, Material conc, Material trim,
        bool openSE, bool openNE, bool openNW)
    {
        GameObject grp = new GameObject(name);
        grp.transform.SetParent(parent, false);
        CreateBox(grp.transform, "Losa", topCenter - Vector3.up * (slabT * 0.5f), new Vector3(size, slabT, size), conc);

        float half = size * 0.5f;
        float wallH = 1.1f;
        float wallY = topCenter.y + wallH * 0.5f;
        float seg = 8.4f;

        // Muros bajos perimetrales (siempre hijos de grp a escala 1,1,1 -> CERO distorsión!)
        CreateBox(grp.transform, "Parapet_SW", new Vector3(topCenter.x - 4.6f, wallY, topCenter.z - half + 0.2f), new Vector3(seg, wallH, 0.4f), trim);
        if (!openSE) CreateBox(grp.transform, "Parapet_SE", new Vector3(topCenter.x + 4.6f, wallY, topCenter.z - half + 0.2f), new Vector3(seg, wallH, 0.4f), trim);

        if (!openNW) CreateBox(grp.transform, "Parapet_NW", new Vector3(topCenter.x - 4.6f, wallY, topCenter.z + half - 0.2f), new Vector3(seg, wallH, 0.4f), trim);
        if (!openNE) CreateBox(grp.transform, "Parapet_NE", new Vector3(topCenter.x + 4.6f, wallY, topCenter.z + half - 0.2f), new Vector3(seg, wallH, 0.4f), trim);

        if (!openSE) CreateBox(grp.transform, "Parapet_ES", new Vector3(topCenter.x + half - 0.2f, wallY, topCenter.z - 4.6f), new Vector3(0.4f, wallH, seg), trim);
        if (!openNE) CreateBox(grp.transform, "Parapet_EN", new Vector3(topCenter.x + half - 0.2f, wallY, topCenter.z + 4.6f), new Vector3(0.4f, wallH, seg), trim);

        CreateBox(grp.transform, "Parapet_WS", new Vector3(topCenter.x - half + 0.2f, wallY, topCenter.z - 4.6f), new Vector3(0.4f, wallH, seg), trim);
        if (!openNW) CreateBox(grp.transform, "Parapet_WN", new Vector3(topCenter.x - half + 0.2f, wallY, topCenter.z + 4.6f), new Vector3(0.4f, wallH, seg), trim);
    }

    /// <summary>
    /// Rampa limpia SIN escalas anidadas: tanto la losa como los dos bordillos cuelgan de un contenedor a escala (1,1,1)!
    /// </summary>
    private static void CreateCleanRamp(Transform parent, string name, Vector3 startTop, Vector3 endTop, float width, Material conc, Material trim)
    {
        GameObject rampRoot = new GameObject(name);
        rampRoot.transform.SetParent(parent, false);
        rampRoot.transform.localScale = Vector3.one;

        Vector3 diff = endTop - startTop;
        float length = diff.magnitude + 0.4f;
        Quaternion rot = Quaternion.LookRotation(diff.normalized, Vector3.up);
        float thick = 0.42f;
        Vector3 up = rot * Vector3.up;
        Vector3 right = rot * Vector3.right;
        Vector3 mid = (startTop + endTop) * 0.5f - up * (thick * 0.5f);

        CreateRotatedBox(rampRoot.transform, "LosaRampa", mid, new Vector3(width, thick, length), rot, conc);
        CreateRotatedBox(rampRoot.transform, "Bordillo_L", mid - right * (width * 0.5f - 0.12f) + up * 0.45f, new Vector3(0.24f, 0.50f, length), rot, trim);
        CreateRotatedBox(rampRoot.transform, "Bordillo_R", mid + right * (width * 0.5f - 0.12f) + up * 0.45f, new Vector3(0.24f, 0.50f, length), rot, trim);
    }

    private static int SpawnCleanLootChests(Vector3 summitCenter)
    {
        GameObject root = new GameObject("CofresBotin");
        MarkNavMeshIgnored(root);

        // 6 Cofres POLY STYLE distintos que escalan visualmente con la rareza (Común -> Raro -> Épico)
        GameObject fallbackChest = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Animated PBR Chest Demo/Prefabs/Animated PBR Chest _Wood_Demo.prefab");
        RuntimeAnimatorController fallbackController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animated PBR Chest Demo/Animation/Animated PBR Chest _Demo.controller");
        int layer = LayerMask.NameToLayer("Interactuable");
        if (layer < 0) layer = 0;

        (string name, Vector3 pos, float rotY, LootChest.ChestRarity rarity, string chestFile)[] list =
        {
            ("Cofre_Hangar_Comun",     new Vector3(-28f, 0f, -10f),  90f, LootChest.ChestRarity.Comun, "Treasure_Chest_1a.prefab"),
            ("Cofre_Patio_Comun",      new Vector3(  0f, 0f, -13f), 180f, LootChest.ChestRarity.Comun, "Treasure_Chest_2a.prefab"),
            ("Cofre_Radio_Raro",       new Vector3( 28f, 0f, -10f), -90f, LootChest.ChestRarity.Raro,  "Treasure_Chest_3b.prefab"),
            ("Cofre_HQ_P1_Raro",       new Vector3( -7f, 4f,  32f), 135f, LootChest.ChestRarity.Raro,  "Treasure_Chest_4a.prefab"),
            ("Cofre_HQ_P2_Epico",      new Vector3(  7f, 8f,  20f), -45f, LootChest.ChestRarity.Epico, "Treasure_Chest_5a.prefab"),
            ("Cofre_Helipuerto_Epico", summitCenter + new Vector3(7.5f, 0f, 7.5f), -135f, LootChest.ChestRarity.Epico, "Treasure_Chest_5c.prefab")
        };

        foreach (var item in list)
        {
            GameObject holder = new GameObject(item.name);
            holder.transform.SetParent(root.transform, false);
            holder.transform.position = item.pos;
            holder.transform.rotation = Quaternion.Euler(0f, item.rotY, 0f);
            holder.layer = layer;

            BoxCollider col = holder.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.55f, 0f);
            col.size = new Vector3(1.5f, 1.15f, 1.2f);

            GameObject polyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FantasyChests + item.chestFile);
            GameObject chosenPrefab = polyPrefab != null ? polyPrefab : fallbackChest;
            bool isPolyStyle = polyPrefab != null;

            Animator anim = null;
            GameObject closedObj = null;
            GameObject openedObj = null;
            GameObject goldObj = null;

            if (chosenPrefab != null)
            {
                GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(chosenPrefab, holder.transform);
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                vis.transform.localScale = isPolyStyle
                    ? Vector3.one * (item.rarity == LootChest.ChestRarity.Epico ? 1.55f : (item.rarity == LootChest.ChestRarity.Raro ? 1.42f : 1.32f))
                    : Vector3.one * 0.65f;

                if (isPolyStyle)
                {
                    foreach (Transform t in vis.GetComponentsInChildren<Transform>(true))
                    {
                        if (t == vis.transform) continue;
                        string n = t.name.ToLowerInvariant();
                        if (n.StartsWith("closed")) { closedObj = t.gameObject; closedObj.SetActive(true); }
                        else if (n.StartsWith("opened")) { openedObj = t.gameObject; openedObj.SetActive(false); }
                        else if (n.StartsWith("gold")) { goldObj = t.gameObject; goldObj.SetActive(true); }
                    }

                    // Apoyar exactamente sobre el suelo (Y exacto, 0 flotación ni hundimiento)
                    Bounds cb = GetCombinedBounds(vis);
                    vis.transform.position += new Vector3(item.pos.x - cb.center.x, item.pos.y - cb.min.y, item.pos.z - cb.center.z);
                }

                SetLayerRecursively(vis, layer);
                foreach (Collider c in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

                anim = vis.GetComponentInChildren<Animator>(true);
                if (!isPolyStyle && anim != null && fallbackController != null)
                {
                    anim.runtimeAnimatorController = fallbackController;
                    EditorUtility.SetDirty(anim);
                }
            }

            Color colR = item.rarity == LootChest.ChestRarity.Epico ? new Color(1f, 0.82f, 0.2f)
                : (item.rarity == LootChest.ChestRarity.Raro ? new Color(0.22f, 0.72f, 1f) : new Color(0.24f, 0.90f, 0.48f));
            Light l = AddTacticalLight(holder.transform, "RarityLight", item.pos + Vector3.up * 1.15f, colR, 2.8f, 6.5f);

            // Haz de luz vertical limpio 100% URP Transparente
            Renderer beamRend = CreateGlowingBeaconCylinder(
                holder.transform,
                "RarityBeacon",
                new Vector3(0f, 1.55f, 0f),
                new Vector3(0.36f, 1.55f, 0.36f),
                $"Assets/Prefabs/Pickups/Mat_Beacon_{item.rarity}.mat",
                new Color(colR.r, colR.g, colR.b, 0.20f)
            );

            LootChest lc = holder.AddComponent<LootChest>();
            lc.rarity = item.rarity;
            lc.chestAnimator = anim;
            lc.closedLidObj = closedObj;
            lc.openedLidObj = openedObj;
            lc.goldPileObj = goldObj;
            lc.rarityLight = l;
            lc.beaconBeamRenderer = beamRend;
            lc.openFxPrefab = null;
        }
        return list.Length;
    }

    private static void SpawnCleanCoinsAndPickups(GameObject bronze, GameObject silver, GameObject gold, Vector3 summitCenter)
    {
        GameObject root = new GameObject("MonedasYPickups");
        MarkNavMeshIgnored(root);

        // Monedas Bronce (Planta 0 - Patio y Alas)
        Vector3[] bronzePos =
        {
            new Vector3(-6, 1.0f, -22), new Vector3(6, 1.0f, -22), new Vector3(-16, 1.0f, -6),
            new Vector3(16, 1.0f, -6),  new Vector3(-26, 1.0f, 4), new Vector3(26, 1.0f, 4)
        };
        for (int i = 0; i < bronzePos.Length; i++) SpawnCoin(bronze, bronzePos[i], 1, root.transform, $"Coin_B_{i + 1}");

        // Monedas Plata (Planta 1 y Planta 2 del Cuartel)
        Vector3[] silverPos =
        {
            new Vector3(-5, 5.0f, 22), new Vector3(5, 5.0f, 22), new Vector3(0, 5.0f, 30),
            new Vector3(-5, 9.0f, 30), new Vector3(5, 9.0f, 22)
        };
        for (int i = 0; i < silverPos.Length; i++) SpawnCoin(silver, silverPos[i], 3, root.transform, $"Coin_S_{i + 1}");

        // Monedas Oro (Helipuerto Cima)
        Vector3[] goldPos =
        {
            summitCenter + new Vector3(-6.5f, 1.0f,  6.5f),
            summitCenter + new Vector3( 6.5f, 1.0f, -6.5f),
            summitCenter + new Vector3(-6.5f, 1.0f, -6.5f),
            summitCenter + new Vector3( 0.0f, 1.0f,  7.5f)
        };
        for (int i = 0; i < goldPos.Length; i++) SpawnCoin(gold, goldPos[i], 5, root.transform, $"Coin_G_{i + 1}");

        // Botiquines y Cajas de Munición en puntos clave
        SpawnCleanPickup(root.transform, "Botiquin_Patio", new Vector3(-13f, 0.55f, -2f), PickupItem.PickupType.Botiquin);
        SpawnCleanPickup(root.transform, "Botiquin_P1", new Vector3(6f, 4.55f, 31f), PickupItem.PickupType.Botiquin);
        SpawnCleanPickup(root.transform, "Botiquin_Cima", summitCenter + new Vector3(-7.5f, 0.55f, 0f), PickupItem.PickupType.Botiquin);
        SpawnCleanPickup(root.transform, "Municion_Este", new Vector3(13f, 0.55f, -2f), PickupItem.PickupType.MunicionYGranada);
        SpawnCleanPickup(root.transform, "Municion_P2", new Vector3(-6f, 8.55f, 31f), PickupItem.PickupType.MunicionYGranada);
    }

    private static void SpawnCleanPickup(Transform parent, string name, Vector3 pos, PickupItem.PickupType type)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;

        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 1.4f;

        if (type == PickupItem.PickupType.Botiquin)
        {
            Material white = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MedkitWhite.mat", Color.white, 0.3f);
            Material red = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_MedkitRed.mat", new Color(0.9f, 0.15f, 0.15f), 0.3f);
            CreateDecal(go.transform, "Box", pos, new Vector3(0.55f, 0.35f, 0.4f), white);
            CreateDecal(go.transform, "Cross1", pos + Vector3.up * 0.19f, new Vector3(0.28f, 0.04f, 0.09f), red);
            CreateDecal(go.transform, "Cross2", pos + Vector3.up * 0.19f, new Vector3(0.09f, 0.04f, 0.28f), red);
        }
        else
        {
            Material green = GetOrCreateUrpMat("Assets/Prefabs/Pickups/Mat_AmmoGlow.mat", new Color(0.2f, 0.85f, 0.35f), 0.3f);
            CreateDecal(go.transform, "AmmoBox", pos, new Vector3(0.55f, 0.35f, 0.4f), green);
        }

        PickupItem pi = go.AddComponent<PickupItem>();
        pi.pickupType = type;
        pi.healAmount = 45f;
        pi.grenadeAmount = 1;
        pi.respawnTime = 22f;
    }

    private static SummitExtractionZone RebuildSummitExtraction(Vector3 summitCenter)
    {
        int layer = LayerMask.NameToLayer("Interactuable");
        if (layer < 0) layer = 0;

        GameObject zoneObj = new GameObject("ZonaExtraccion_Cima");
        zoneObj.transform.position = summitCenter + Vector3.up * 0.4f;
        zoneObj.layer = layer;
        MarkNavMeshIgnored(zoneObj);

        BoxCollider col = zoneObj.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.8f, 0f);
        col.size = new Vector3(11f, 4f, 11f);
        col.isTrigger = true;

        Light beaconLight = AddTacticalLight(zoneObj.transform, "BeaconLight", summitCenter + Vector3.up * 4.8f, new Color(1f, 0.25f, 0.15f), 3.0f, 18f);

        Renderer beamRend = CreateGlowingBeaconCylinder(
            zoneObj.transform,
            "BalizaExtraccion",
            new Vector3(0f, 5.5f, 0f),
            new Vector3(0.75f, 5.5f, 0.75f),
            "Assets/Prefabs/Pickups/Mat_Beacon_Extraction.mat",
            new Color(1f, 0.25f, 0.15f, 0.20f)
        );

        SummitExtractionZone zone = zoneObj.AddComponent<SummitExtractionZone>();
        zone.isExtractionReady = false;
        zone.beaconLight = beaconLight;
        zone.beaconRenderer = beamRend;
        GameObject heli = GameObject.Find("Cima_Helicoptero");
        if (heli != null) zone.helicopterTransform = heli.transform;
        return zone;
    }

    private static void BakeCleanNavMesh()
    {
        NavMeshSurface surface = Object.FindFirstObjectByType<NavMeshSurface>();
        if (surface == null)
        {
            GameObject go = new GameObject("NavMesh_Surface");
            surface = go.AddComponent<NavMeshSurface>();
        }

        // Centrar NavMesh_Surface en (0,0,0) y borrar por completo datos desplazados antiguos
        surface.transform.position = Vector3.zero;
        surface.transform.rotation = Quaternion.identity;
        surface.transform.localScale = Vector3.one;
        surface.RemoveData();
        surface.collectObjects = CollectObjects.All;
        surface.BuildNavMesh();
        EditorUtility.SetDirty(surface);
    }

    private static void FixCleanDaylightAndSky()
    {
        // Cielo azul POLYGON limpio con Skybox/Procedural (compatible 100% con NightmareAtmosphereController!)
        string skyPath = "Assets/Prefabs/Pickups/Mat_PolygonDaySky.mat";
        Material daySky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        Shader procSky = Shader.Find("Skybox/Procedural");
        if (procSky != null)
        {
            if (daySky == null)
            {
                daySky = new Material(procSky);
                AssetDatabase.CreateAsset(daySky, skyPath);
            }
            else if (daySky.shader != procSky)
            {
                daySky.shader = procSky;
            }

            if (daySky.HasProperty("_SunDisk")) daySky.SetFloat("_SunDisk", 2f);
            if (daySky.HasProperty("_SunSize")) daySky.SetFloat("_SunSize", 0.04f);
            if (daySky.HasProperty("_SunSizeConvergence")) daySky.SetFloat("_SunSizeConvergence", 6f);
            if (daySky.HasProperty("_AtmosphereThickness")) daySky.SetFloat("_AtmosphereThickness", 0.72f);
            if (daySky.HasProperty("_SkyTint")) daySky.SetColor("_SkyTint", new Color(0.32f, 0.56f, 0.92f));
            if (daySky.HasProperty("_GroundColor")) daySky.SetColor("_GroundColor", new Color(0.30f, 0.38f, 0.30f));
            if (daySky.HasProperty("_Exposure")) daySky.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(daySky);
            RenderSettings.skybox = daySky;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.66f, 0.80f, 0.94f);
        RenderSettings.fogDensity = 0.0026f;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.74f, 0.88f);
        RenderSettings.ambientEquatorColor = new Color(0.56f, 0.62f, 0.66f);
        RenderSettings.ambientGroundColor = new Color(0.30f, 0.34f, 0.28f);

        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l != null && l.type == LightType.Directional)
            {
                l.color = new Color(1.0f, 0.96f, 0.89f);
                l.intensity = 1.35f;
                l.transform.rotation = Quaternion.Euler(46f, -35f, 0f);
                RenderSettings.sun = l;
                EditorUtility.SetDirty(l);
                break;
            }
        }

        DynamicGI.UpdateEnvironment();
    }

    // --- Reutilización limpia de armas, HUD, monstruos y olas ---
    private static void SetupPolygonBloodFX()
    {
        BloodFXManager blood = Object.FindFirstObjectByType<BloodFXManager>();
        if (blood == null)
        {
            GameManager gm = Object.FindFirstObjectByType<GameManager>();
            if (gm != null) blood = gm.gameObject.AddComponent<BloodFXManager>();
        }
        if (blood != null)
        {
            EditorUtility.SetDirty(blood);
        }
    }

    private static GameObject CreateOrUpdateRocketPrefab(string targetPath)
    {
        GameObject baseBullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet_Sniper.prefab");
        if (baseBullet == null)
            baseBullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab");

        GameObject root = baseBullet != null
            ? (GameObject)PrefabUtility.InstantiatePrefab(baseBullet)
            : GameObject.CreatePrimitive(PrimitiveType.Sphere);

        if (PrefabUtility.IsPartOfPrefabInstance(root))
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        root.name = "Bullet_Rocket";
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        Bullet b = root.GetComponent<Bullet>();
        if (b == null) b = root.AddComponent<Bullet>();
        b.vidaUtil = 4.5f;
        b.damage = 145f;
        b.targetTag = "Enemy";
        b.sweepRadius = 0.22f;
        b.isExplosive = true;
        b.explosionRadius = 7.5f;
        b.explosionFxPrefab = null; // Usa BloodFXManager.SpawnExplosionFX 100% URP vibrante!
        b.playerBulletColor = new Color(1f, 0.45f, 0.1f);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, targetPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void SetupExpandedPlayerArsenalAndUpgrades(GameObject rocketPrefab)
    {
        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        if (player == null) return;
        if (player.GetComponent<PlayerUpgrades>() == null) player.gameObject.AddComponent<PlayerUpgrades>();

        PlayerInteraction pi = player.GetComponentInChildren<PlayerInteraction>(true);
        if (pi != null)
        {
            int interactLayer = LayerMask.NameToLayer("Interactuable");
            if (interactLayer >= 0)
                pi.interactableLayer = (1 << interactLayer) | (1 << 0);
            else
                pi.interactableLayer = ~0;
            EditorUtility.SetDirty(pi);
        }

        WeaponManager wm = player.GetComponent<WeaponManager>();
        Camera cam = Camera.main;
        Transform holder = cam != null ? cam.transform.Find("WeaponHolder") : null;
        if (wm == null || holder == null) return;

        GameObject bulletRifle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet_Rifle.prefab");
        EnsureExtraWeaponSlot(wm, holder, "CarabinaTactica", "Carabina", StylizedGuns + "Assult Rifel 2 .prefab",
            new Vector3(0.02f, -0.02f, 0.14f), Vector3.zero, Vector3.one * 0.42f, new Vector3(0f, 0.10f, 0.95f),
            bulletRifle, true, 0.10f, 34f, 90f, 32, 1.45f, 105f);
        EnsureExtraWeaponSlot(wm, holder, "M249", "M249 Pesada", "Assets/Low Poly Weapons VOL.1/Prefabs/M249.prefab",
            new Vector3(0.02f, -0.04f, 0.12f), new Vector3(0f, 180f, 0f), Vector3.one, new Vector3(0f, 0.08f, -0.85f),
            bulletRifle, true, 0.085f, 28f, 85f, 75, 2.3f, 98f);
        EnsureExtraWeaponSlot(wm, holder, "Launcher1", "Lanzacohetes", StylizedGuns + "Launcher 1 .prefab",
            new Vector3(0.04f, -0.05f, 0.16f), Vector3.zero, Vector3.one * 0.45f, new Vector3(0f, 0.12f, 1.0f),
            rocketPrefab, false, 1.45f, 145f, 120f, 3, 2.2f, 46f);

        for (int i = 0; i < wm.weapons.Count; i++)
            if (wm.weapons[i].modelObject != null) wm.weapons[i].modelObject.SetActive(i == 0);
        EditorUtility.SetDirty(wm);
    }

    private static void EnsureExtraWeaponSlot(
        WeaponManager wm, Transform holder, string id, string displayName, string prefabPath,
        Vector3 localPos, Vector3 localEuler, Vector3 localScale, Vector3 fpLocalPos,
        GameObject bulletPrefab, bool automatic, float fireRate, float damage, float range, int magSize, float reloadTime, float bulletSpeed)
    {
        if (wm.weapons.Exists(w => w.weaponId == id)) return;
        Transform existing = holder.Find(id);
        GameObject modelObj = existing != null ? existing.gameObject : null;
        if (modelObj == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;
            modelObj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            modelObj.name = id;
            modelObj.transform.localPosition = localPos;
            modelObj.transform.localRotation = Quaternion.Euler(localEuler);
            modelObj.transform.localScale = localScale;
            foreach (Collider c in modelObj.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        }
        Transform fp = modelObj.transform.Find("FirePoint");
        if (fp == null)
        {
            GameObject fpObj = new GameObject("FirePoint");
            fpObj.transform.SetParent(modelObj.transform, false);
            fpObj.transform.localPosition = fpLocalPos;
            fp = fpObj.transform;
        }
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = id, displayName = displayName, unlocked = false, modelObject = modelObj, firePoint = fp,
            bulletPrefab = bulletPrefab, automatic = automatic, fireRate = fireRate, damage = damage, range = range,
            magazineSize = magSize, reloadTime = reloadTime, pelletsPerShot = 1, spreadAngle = automatic ? 1.1f : 0f, bulletSpeed = bulletSpeed
        });
    }

    private static void SetupTacticalHUDAddon()
    {
        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        if (gm == null) return;
        TacticalHUDAddon addon = gm.GetComponent<TacticalHUDAddon>();
        if (addon == null) addon = gm.gameObject.AddComponent<TacticalHUDAddon>();
        addon.shieldIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Clean Vector Icons/T_1_shield_.png");
        addon.heartIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Clean Vector Icons/T_11_silhouette_heart_.png");
        addon.coinIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Clean Vector Icons/T_2_coin_.png");
        addon.fireIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Clean Vector Icons/T_1_fire_.png");
        addon.crownIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Clean Vector Icons/T_16_crown_.png");
        EditorUtility.SetDirty(addon);
    }

    private static List<GameObject> CreatePolygonNightmarePrefabs()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Enemies")) AssetDatabase.CreateFolder("Assets/Prefabs", "Enemies");
        List<GameObject> list = new List<GameObject>();
        GameObject c = CreatePolygonMonster("Assets/Prefabs/Enemies/Enemy_Polygon_Charred.prefab", "Calcinado POLYGON", SyntyChars + "SM_Gen_Chr_Charred_01.prefab", 1.18f, 240f, 6, 6.0f, 26f, new Color(1f, 0.25f, 0.1f));
        GameObject s = CreatePolygonMonster("Assets/Prefabs/Enemies/Enemy_Polygon_Skeleton.prefab", "Esqueleto Pesadilla", SyntyChars + "SM_Gen_Chr_Skeleton_01.prefab", 1.12f, 185f, 5, 6.8f, 22f, new Color(0.95f, 0.12f, 0.35f));
        GameObject r = CreatePolygonMonster("Assets/Prefabs/Enemies/Enemy_Polygon_RobotBoss.prefab", "Jefe Robot Pesadilla", SyntyChars + "SM_Gen_Chr_Robot_01.prefab", 1.42f, 420f, 12, 5.0f, 34f, new Color(1f, 0.15f, 0.05f));
        if (c != null) list.Add(c);
        if (s != null) list.Add(s);
        if (r != null) list.Add(r);
        return list;
    }

    private static GameObject CreatePolygonMonster(string savePath, string name, string modelPath, float scale, float hp, int reward, float speed, float dmg, Color aura)
    {
        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelPrefab == null) return null;

        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(savePath));
        root.tag = "Enemy";

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.speed = speed; agent.radius = 0.48f * scale; agent.height = 1.9f * scale; agent.stoppingDistance = 1.6f;

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 0.95f * scale, 0f); col.radius = 0.44f * scale; col.height = 1.9f * scale;

        GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
        vis.name = "Creep_Model";
        vis.transform.localPosition = Vector3.zero;
        vis.transform.localScale = Vector3.one * scale;
        foreach (Collider c in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        AddTacticalLight(root.transform, "Aura", Vector3.up * 1.4f * scale, aura, 2.8f, 6.5f);
        EnemyHealthBar bar = CreateWorldHealthBar(root.transform, 2.3f * scale);

        EnemyHealth eh = root.AddComponent<EnemyHealth>();
        eh.enemyName = name; eh.isHorrorCreature = true; eh.maxSalud = hp; eh.salud = hp; eh.coinReward = reward; eh.healthBar = bar;
        eh.deathEffectPrefab = null; // Usa los efectos URP de BloodFXManager sin shaders negros!

        HorrorCreatureAI ai = root.AddComponent<HorrorCreatureAI>();
        ai.agent = agent; ai.chaseSpeed = speed; ai.biteDamage = dmg; ai.punchDamage = dmg * 0.85f;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, savePath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void ConfigureWavesAndInitialSwat(List<Vector3> rawSpawns, List<GameObject> monsters, SummitExtractionZone extraction)
    {
        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm == null)
        {
            GameManager gm = Object.FindFirstObjectByType<GameManager>();
            if (gm != null) wm = gm.gameObject.AddComponent<WaveManager>();
            else wm = new GameObject("WaveManager").AddComponent<WaveManager>();
        }

        wm.totalWaves = 5;
        wm.swatWaves = 4;
        wm.initialPrepTime = 18f;
        wm.timeBetweenWaves = 18f;
        wm.bonusTimePerWave = 45f;
        wm.nightmareBonusTime = 90f;
        if (extraction != null) wm.extractionZone = extraction;
        if (monsters != null && monsters.Count > 0) wm.horrorCreaturePrefabs = monsters;

        GameManager gmCfg = Object.FindFirstObjectByType<GameManager>();
        if (gmCfg != null)
        {
            gmCfg.timeLimit = 300f;
            EditorUtility.SetDirty(gmCfg);
        }

        GameObject smg = wm.smgEnemyPrefab != null ? wm.smgEnemyPrefab : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_SWAT_SMG.prefab");
        GameObject rifle = wm.rifleEnemyPrefab != null ? wm.rifleEnemyPrefab : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_SWAT_Rifle.prefab");
        GameObject sniper = wm.sniperEnemyPrefab != null ? wm.sniperEnemyPrefab : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_SWAT_Sniper.prefab");
        wm.smgEnemyPrefab = smg;
        wm.rifleEnemyPrefab = rifle;
        wm.sniperEnemyPrefab = sniper;

        wm.spawnPoints.Clear();
        foreach (Vector3 pt in rawSpawns)
        {
            if (NavMesh.SamplePosition(pt, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                wm.spawnPoints.Add(hit.position);
        }

        if (wm.spawnPoints.Count == 0)
        {
            foreach (Vector3 pt in rawSpawns)
                wm.spawnPoints.Add(pt);
        }

        // Contenedor vacío: la Oleada 1 aparece automáticamente al acabar la Preparación Inicial en la Base!
        new GameObject("EnemigosSWAT");
        EditorUtility.SetDirty(wm);
    }

    // --- Helpers exactos ---
    private static void CreateWeaponStand(Transform parent, Vector3 pos, string id, string name, int cost, string modelPath, GameObject tablePrefab, int layer)
    {
        GameObject stand = new GameObject($"Stand_{id}");
        stand.transform.SetParent(parent, false);
        stand.transform.position = pos;
        stand.layer = layer;
        BoxCollider col = stand.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.65f, 0f); col.size = new Vector3(1.6f, 1.4f, 1.1f);

        float tableTopY = 0.85f;
        if (tablePrefab != null)
        {
            GameObject t = (GameObject)PrefabUtility.InstantiatePrefab(tablePrefab, stand.transform);
            t.transform.position = pos;
            t.transform.rotation = Quaternion.identity;
            Bounds tb = GetCombinedBounds(t);
            t.transform.position += new Vector3(pos.x - tb.center.x, pos.y - tb.min.y, pos.z - tb.center.z);
            tb = GetCombinedBounds(t);
            tableTopY = tb.max.y - pos.y;
            SetLayerRecursively(t, layer);
        }

        WeaponShopStand shop = stand.AddComponent<WeaponShopStand>();
        shop.weaponId = id; shop.weaponName = name; shop.coinCost = cost;
        GameObject wp = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (wp != null)
        {
            GameObject d = (GameObject)PrefabUtility.InstantiatePrefab(wp, stand.transform);
            d.transform.position = pos + Vector3.up * (tableTopY + 0.22f);
            d.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            d.transform.localScale = Vector3.one;

            // Normalizar tamaño por Bounds para que TODAS las armas se vean nítidas y centradas sobre su mesa!
            Bounds db = GetCombinedBounds(d);
            float maxDim = Mathf.Max(db.size.x, Mathf.Max(db.size.y, db.size.z));
            if (maxDim > 0.01f)
            {
                float targetLen = 0.95f;
                d.transform.localScale = Vector3.one * Mathf.Clamp(targetLen / maxDim, 0.25f, 2.2f);
                db = GetCombinedBounds(d);
            }
            d.transform.position += new Vector3(pos.x - db.center.x, (pos.y + tableTopY + 0.16f) - db.min.y, pos.z - db.center.z);

            SetLayerRecursively(d, layer);
            foreach (Collider c in d.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            shop.displayModel = d.transform;
        }
    }

    private static void CreatePerkStand(Transform parent, Vector3 pos, UpgradeShopStand.PerkType perk, int cost, string modelPath, GameObject tablePrefab, int layer)
    {
        GameObject stand = new GameObject($"Perk_{perk}");
        stand.transform.SetParent(parent, false);
        stand.transform.position = pos;
        stand.layer = layer;
        BoxCollider col = stand.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.65f, 0f); col.size = new Vector3(1.5f, 1.4f, 1.1f);

        float tableTopY = 0.85f;
        if (tablePrefab != null)
        {
            GameObject t = (GameObject)PrefabUtility.InstantiatePrefab(tablePrefab, stand.transform);
            t.transform.position = pos;
            t.transform.rotation = Quaternion.identity;
            Bounds tb = GetCombinedBounds(t);
            t.transform.position += new Vector3(pos.x - tb.center.x, pos.y - tb.min.y, pos.z - tb.center.z);
            tb = GetCombinedBounds(t);
            tableTopY = tb.max.y - pos.y;
            SetLayerRecursively(t, layer);
        }

        UpgradeShopStand shop = stand.AddComponent<UpgradeShopStand>();
        shop.perkType = perk; shop.baseCost = cost;
        GameObject m = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (m != null)
        {
            GameObject d = (GameObject)PrefabUtility.InstantiatePrefab(m, stand.transform);
            d.transform.position = pos + Vector3.up * (tableTopY + 0.22f);
            d.transform.rotation = Quaternion.identity;
            d.transform.localScale = Vector3.one;

            Bounds db = GetCombinedBounds(d);
            float maxDim = Mathf.Max(db.size.x, Mathf.Max(db.size.y, db.size.z));
            if (maxDim > 0.01f)
            {
                float targetLen = 0.62f;
                d.transform.localScale = Vector3.one * Mathf.Clamp(targetLen / maxDim, 0.25f, 2.5f);
                db = GetCombinedBounds(d);
            }
            d.transform.position += new Vector3(pos.x - db.center.x, (pos.y + tableTopY + 0.16f) - db.min.y, pos.z - db.center.z);

            SetLayerRecursively(d, layer);
            foreach (Collider c in d.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            shop.displayModel = d.transform;
        }
    }

    private static GameObject PlacePrefabBottomAt(string path, string name, Vector3 pos, Quaternion rot, Vector3 scale, Transform parent, bool addCollider)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) return null;
        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        obj.name = name;
        obj.transform.position = pos;
        obj.transform.rotation = rot;
        obj.transform.localScale = scale;
        Bounds b = GetCombinedBounds(obj);
        obj.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        if (addCollider)
        {
            foreach (MeshFilter mf in obj.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
        return obj;
    }

    private static void CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name; b.transform.SetParent(parent, false); b.transform.position = pos; b.transform.localScale = scale; b.isStatic = true;
        if (mat != null) b.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateRotatedBox(Transform parent, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name; b.transform.SetParent(parent, false); b.transform.position = pos; b.transform.rotation = rot; b.transform.localScale = scale; b.isStatic = true;
        if (mat != null) b.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateDecal(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name; b.transform.SetParent(parent, false); b.transform.position = pos; b.transform.localScale = scale; b.isStatic = true;
        Object.DestroyImmediate(b.GetComponent<Collider>());
        if (mat != null) b.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateInvisibleWall(Transform parent, string name, Vector3 pos, Vector3 scale)
    {
        GameObject w = new GameObject(name);
        w.transform.SetParent(parent, false); w.transform.position = pos; w.isStatic = true;
        w.AddComponent<BoxCollider>().size = scale;
    }

    private static Light AddTacticalLight(Transform parent, string name, Vector3 pos, Color col, float intensity, float range)
    {
        GameObject o = new GameObject(name); o.transform.SetParent(parent, false); o.transform.position = pos;
        Light l = o.AddComponent<Light>(); l.type = LightType.Point; l.color = col; l.intensity = intensity; l.range = range;
        return l;
    }

    private static GameObject FindOrCreateCoinTemplate(string groupName, string fallbackPrefabPath)
    {
        GameObject g = GameObject.Find(groupName);
        if (g != null)
        {
            Coin c = g.GetComponentInChildren<Coin>(true);
            if (c != null)
            {
                GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(c.gameObject);
                if (src != null) return src;
            }
        }
        GameObject fb = AssetDatabase.LoadAssetAtPath<GameObject>(fallbackPrefabPath);
        if (fb != null) return fb;
        return AssetDatabase.LoadAssetAtPath<GameObject>(SyntyStarter + "SM_PolygonPrototype_Icon_Coin_01.prefab");
    }

    private static void SpawnCoin(GameObject tpl, Vector3 pos, int val, Transform parent, string name)
    {
        if (tpl == null) return;
        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(tpl, parent);
        obj.name = name;
        obj.transform.position = pos;

        Coin c = obj.GetComponent<Coin>();
        if (c == null) c = obj.AddComponent<Coin>();
        c.value = val;
        c.respawnTime = 5f;

        SphereCollider sc = obj.GetComponent<SphereCollider>();
        if (sc == null) sc = obj.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.85f;
    }

    private static void MarkNavMeshIgnored(GameObject go)
    {
        if (go == null) return;
        NavMeshModifier mod = go.GetComponent<NavMeshModifier>();
        if (mod == null) mod = go.AddComponent<NavMeshModifier>();
        mod.ignoreFromBuild = true;
        mod.applyToChildren = true;
    }

    private static Renderer CreateGlowingBeaconCylinder(Transform parent, string name, Vector3 localPos, Vector3 localScale, string matPath, Color color)
    {
        GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cyl.name = name;
        cyl.transform.SetParent(parent, false);
        cyl.transform.localPosition = localPos;
        cyl.transform.localScale = localScale;
        Collider col = cyl.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);

        Renderer rend = cyl.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                if (mat == null)
                {
                    mat = new Material(unlit);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != unlit)
                {
                    mat.shader = unlit;
                }
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
                EditorUtility.SetDirty(mat);
                rend.sharedMaterial = mat;
            }
        }
        return rend;
    }

    private static EnemyHealthBar CreateWorldHealthBar(Transform parent, float height)
    {
        GameObject co = new GameObject("EnemyHealthCanvas");
        co.transform.SetParent(parent, false); co.transform.localPosition = new Vector3(0f, height, 0f); co.transform.localScale = Vector3.one * 0.01f;
        co.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        co.GetComponent<RectTransform>().sizeDelta = new Vector2(140f, 22f);
        GameObject bg = new GameObject("Bg", typeof(RectTransform)); bg.transform.SetParent(co.transform, false);
        RectTransform bRt = bg.GetComponent<RectTransform>(); bRt.anchorMin = Vector2.zero; bRt.anchorMax = Vector2.one; bRt.offsetMin = Vector2.zero; bRt.offsetMax = Vector2.zero;
        bg.AddComponent<UnityEngine.UI.Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
        GameObject fill = new GameObject("Fill", typeof(RectTransform)); fill.transform.SetParent(co.transform, false);
        RectTransform fRt = fill.GetComponent<RectTransform>(); fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one; fRt.offsetMin = new Vector2(3, 3); fRt.offsetMax = new Vector2(-3, -3);
        UnityEngine.UI.Image fImg = fill.AddComponent<UnityEngine.UI.Image>(); fImg.color = Color.red;
        UnityEngine.UI.Slider sl = co.AddComponent<UnityEngine.UI.Slider>(); sl.interactable = false; sl.transition = UnityEngine.UI.Selectable.Transition.None; sl.fillRect = fRt; sl.minValue = 0; sl.maxValue = 100; sl.value = 100;
        EnemyHealthBar bar = co.AddComponent<EnemyHealthBar>(); bar.slider = sl; bar.fillImage = fImg; bar.worldOffset = new Vector3(0f, height, 0f);
        return bar;
    }

    private static Transform CreateWp(Transform p, string n, Vector3 pos) { GameObject o = new GameObject(n); o.transform.SetParent(p, false); o.transform.position = pos; return o.transform; }

    private static Material GetOrCreateUrpMat(string path, Color col, float smooth)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) return null;
            m = new Material(s); m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    private static void EnsureIconsImportedAsSprites()
    {
        string[] paths = { "Assets/Clean Vector Icons/T_1_shield_.png", "Assets/Clean Vector Icons/T_11_silhouette_heart_.png", "Assets/Clean Vector Icons/T_2_coin_.png", "Assets/Clean Vector Icons/T_1_fire_.png", "Assets/Clean Vector Icons/T_16_crown_.png" };
        foreach (string p in paths)
        {
            TextureImporter imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp != null && imp.textureType != TextureImporterType.Sprite) { imp.textureType = TextureImporterType.Sprite; imp.SaveAndReimport(); }
        }
    }

    private static void ConvertLegacyMaterialsToURP()
    {
        Shader urp = Shader.Find("Universal Render Pipeline/Lit");
        Shader urpParticle = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (urp == null) return;

        // Reparar explícitamente los materiales de partículas del cofre (nunca deben ser Lit Opaco negro!)
        string[] chestParticleMats =
        {
            "Assets/Animated PBR Chest Demo/Materials/Light_D.mat",
            "Assets/Animated PBR Chest Demo/Materials/LightOrb_D.mat"
        };
        if (urpParticle != null)
        {
            foreach (string pmPath in chestParticleMats)
            {
                Material pm = AssetDatabase.LoadAssetAtPath<Material>(pmPath);
                if (pm == null) continue;
                Texture tex = pm.HasProperty("_BaseMap") ? pm.GetTexture("_BaseMap") : (pm.HasProperty("_MainTex") ? pm.GetTexture("_MainTex") : null);
                pm.shader = urpParticle;
                if (tex != null && pm.HasProperty("_BaseMap")) pm.SetTexture("_BaseMap", tex);
                if (pm.HasProperty("_BaseColor")) pm.SetColor("_BaseColor", new Color(1f, 0.88f, 0.45f, 0.85f));
                if (pm.HasProperty("_Surface")) pm.SetFloat("_Surface", 1f);
                if (pm.HasProperty("_Blend")) pm.SetFloat("_Blend", 2f); // Additive
                if (pm.HasProperty("_ZWrite")) pm.SetFloat("_ZWrite", 0f);
                pm.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                pm.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                pm.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                pm.renderQueue = 3000;
                EditorUtility.SetDirty(pm);
            }
        }

        string[] folders = { "Assets/Animated PBR Chest Demo/Materials", "Assets/Tiny Teacup Studio/Military Base Pack/Materials", "Assets/Low Poly Character Series 1_SWAT/Materials", "Assets/Low Poly Weapons VOL.1" };
        foreach (string f in folders)
        {
            if (!AssetDatabase.IsValidFolder(f)) continue;
            foreach (string g in AssetDatabase.FindAssets("t:Material", new[] { f }))
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                if (m == null || m.shader == null) continue;
                if (m.name.Contains("Light") || m.name.Contains("Orb") || m.name.Contains("FX") || m.name.Contains("Fx")) continue;
                if (m.shader.name.StartsWith("Universal Render Pipeline") || m.shader.name.Contains("Synty") || m.shader.name.StartsWith("Shader Graphs")) continue;
                Texture t = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Color c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                m.shader = urp; if (t != null) m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", c); EditorUtility.SetDirty(m);
            }
        }
    }

    private static Bounds GetCombinedBounds(GameObject obj)
    {
        Renderer[] r = obj.GetComponentsInChildren<Renderer>();
        if (r.Length == 0) return new Bounds(obj.transform.position, Vector3.one);
        Bounds b = r[0].bounds; for (int i = 1; i < r.Length; i++) b.Encapsulate(r[i].bounds); return b;
    }

    private static void SetLayerRecursively(GameObject o, int l) { o.layer = l; foreach (Transform c in o.transform) SetLayerRecursively(c.gameObject, l); }
}
