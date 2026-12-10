using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public static class FPSPoleySetup
{
    [MenuItem("Tools/FPSPoley/Configurar Juego Completo (Mapa Vertical, Colisiones, Refugio y SWAT)")]
    public static void ConfigureAll()
    {
        // 0. Convertir materiales Built-in a URP (nada rosa)
        int convertedMats = ConvertBuiltInMaterialsToURP();

        // 1. Crear / actualizar prefabs de balas 3D por calibre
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

        // 2. Limpiar elementos sobrantes (balas sueltas, cofre pirata, cubos sueltos, vieja cápsula)
        CleanupUnusedSceneObjects(out Vector3 oldChestPos);

        // 3. Asegurar colisiones sólidas en la geometría base existente
        EnsureBaseWorldColliders();

        // 4. Detectar referencias geométricas reales de la escena
        AnalyzeSceneLayout(oldChestPos, out Vector3 refugioAnchor, out Vector3 tunelCenter, out Bounds tunelBounds,
            out Vector3 stairsCenter, out float p1TopY, out Vector3 valleyForward, out Vector3 valleySide, out Material platformMat);

        // 5. Configurar HUD (AmmoText + InteractPromptText)
        SetupHUD();

        // 6. Configurar PlayerShooting + WeaponManager (5 armas + pistola más cómoda)
        SetupPlayerWeapons(bulletPistol, bulletShotgun, bulletRifle, bulletSniper);

        // 7. Montar Tienda de Campaña Refugio + Caja de Depósito + Armería (sin cofre pirata, sin meterse en la montaña)
        SetupShelterAndArmory(refugioAnchor, valleyForward);

        // 8. Construir Edificio Vertical hacia arriba (Plantas 2, 3 y 4 Helipuerto con rampas y pilares sólidos)
        List<Vector3> floorCenters = BuildVerticalFortress(stairsCenter, p1TopY, tunelCenter, valleyForward, valleySide, platformMat);

        // 9. Colocar props tácticos en suelo plano (NUNCA encima del túnel ni atravesables)
        SetupGroundMilitaryProps(tunelCenter, tunelBounds, refugioAnchor, stairsCenter, valleyForward, valleySide);

        // 10. Repartir monedas por todas las plantas (Bronce abajo -> Plata en medio -> Oro en la cima)
        DistributeCoinsAcrossFloors(tunelCenter, stairsCenter, p1TopY, floorCenters, valleyForward, valleySide);

        // 11. Re-hornear el NavMesh con TODAS las plantas, rampas y colisiones
        BakeNavMesh();

        // 12. Crear prefabs SWAT con armas visibles en mano + barra de vida flotante y desplegar escuadrón vertical
        SetupSwatEnemies(bulletPistol, bulletRifle, bulletSniper, tunelCenter, stairsCenter, p1TopY, floorCenters, valleySide);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "FPSPoley - Mapa Vertical y Tramo 4 Listos",
            "¡Mapa y juego configurados al completo!\n\n" +
            $"- {convertedMats} materiales convertidos a URP\n" +
            "- Cofre pirata eliminado; Refugio en tienda de campaña con Caja de Depósito + 4 mesas de Armería\n" +
            "- Colisiones sólidas añadidas a tienda, contenedores, vehículos, barreras, suelos y rampas (nada se traspasa)\n" +
            "- Hummer y coberturas recolocados en suelo plano (nada encima del túnel)\n" +
            "- Edificio vertical de 4 plantas con rampas anchas, pilares y Helipuerto con Helicóptero en la cima\n" +
            "- Monedas repartidas desde el valle hasta la cima\n" +
            "- 7 enemigos SWAT con armas visibles y barras de vida + NavMesh re-horneado\n\n" +
            "Pulsa Ctrl + S para guardar la escena y dale a Play.",
            "¡A probar!"
        );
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

    private static void CleanupUnusedSceneObjects(out Vector3 oldChestPos)
    {
        oldChestPos = Vector3.zero;

        // Guardar posición del cofre antes de eliminarlo
        GameObject chestObj = GameObject.Find("Animated PBR Chest _Wood_Demo");
        if (chestObj != null)
        {
            oldChestPos = chestObj.transform.position;
            Object.DestroyImmediate(chestObj);
        }
        else
        {
            DepositBox existingDeposit = Object.FindFirstObjectByType<DepositBox>();
            if (existingDeposit != null)
                oldChestPos = existingDeposit.transform.position;
        }

        // Eliminar balas sueltas en la escena
        foreach (Bullet b in Object.FindObjectsByType<Bullet>(FindObjectsSortMode.None))
        {
            if (b != null && b.gameObject.scene.IsValid())
                Object.DestroyImmediate(b.gameObject);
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
            if (go != null) AddSolidColliders(go);
        }
    }

    private static void AnalyzeSceneLayout(
        Vector3 oldChestPos,
        out Vector3 refugioAnchor,
        out Vector3 tunelCenter,
        out Bounds tunelBounds,
        out Vector3 stairsCenter,
        out float p1TopY,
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

        // Buscar material de las plataformas existentes y el techo de la plataforma elevada
        platformMat = null;
        if (plataformas != null)
        {
            Renderer[] rends = plataformas.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in rends)
            {
                if (platformMat == null && r.sharedMaterial != null)
                    platformMat = r.sharedMaterial;

                // Detectar la plataforma superior junto a las escaleras
                if (Vector3.Distance(new Vector3(r.bounds.center.x, 0, r.bounds.center.z), new Vector3(stairsCenter.x, 0, stairsCenter.z)) < 16f)
                {
                    if (r.bounds.max.y > p1TopY - 0.5f && r.bounds.max.y < p1TopY + 3f)
                    {
                        p1TopY = Mathf.Max(p1TopY, r.bounds.max.y);
                    }
                }
            }
        }

        // Posición del refugio: si había cofre, partimos de su plataforma pero desplazado hacia el centro abierto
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

        // Mover ligeramente el refugio hacia el centro de la plataforma derecha para que NUNCA toque la montaña
        refugioAnchor = SnapToGroundIgnoring(refugioAnchor + valleyForward * 4.5f, tunel);
    }

    private static void SetupShelterAndArmory(Vector3 refugioPos, Vector3 valleyForward)
    {
        GameObject oldArmory = GameObject.Find("ArmeriaRefugio");
        if (oldArmory != null) Object.DestroyImmediate(oldArmory);

        GameObject armory = new GameObject("ArmeriaRefugio");
        armory.transform.position = refugioPos;
        // La tienda mira hacia el centro del valle (valleyForward)
        armory.transform.rotation = Quaternion.LookRotation(valleyForward);

        int interactLayer = LayerMask.NameToLayer("Interactuable");
        if (interactLayer < 0) interactLayer = 0;

        // 1. Tienda de campaña militar (con MeshCollider sólido para que NO se traspasen sus paredes)
        GameObject tentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Military_Free/Prefabs/Buildings/Tent_010.prefab");
        if (tentPrefab != null)
        {
            GameObject tent = (GameObject)PrefabUtility.InstantiatePrefab(tentPrefab, armory.transform);
            tent.name = "Refugio_TiendaCampana";
            tent.transform.localPosition = new Vector3(0f, 0f, -1.0f);
            tent.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            tent.transform.localScale = new Vector3(1.55f, 1.35f, 1.45f);
            AddSolidColliders(tent);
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
            AddSolidColliders(crateVisual);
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
            AddSolidColliders(table);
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

            shop.displayModel = display.transform;
        }
    }

    private static List<Vector3> BuildVerticalFortress(
        Vector3 stairsCenter, float p1TopY, Vector3 tunelCenter,
        Vector3 valleyForward, Vector3 valleySide, Material platformMat)
    {
        GameObject oldVert = GameObject.Find("EdificioVertical");
        if (oldVert != null) Object.DestroyImmediate(oldVert);

        GameObject root = new GameObject("EdificioVertical");
        List<Vector3> floors = new List<Vector3>();

        // Dirección segura hacia el interior del valle (para subir sin acercarnos nunca a las montañas)
        Vector3 inward = (tunelCenter - stairsCenter);
        inward.y = 0f;
        if (inward.sqrMagnitude < 1f) inward = -valleyForward;
        inward.Normalize();
        Vector3 perp = Vector3.Cross(Vector3.up, inward).normalized;

        // Punto de partida sobre la Planta 1 existente (encima de las escaleras)
        float baseGroundY = GetTerrainY(stairsCenter);
        float floorStep = 4.2f;

        // --- PLANTA 2 (Y = p1TopY + 4.2m) ---
        float y2 = p1TopY + floorStep;
        Vector3 p2Center = new Vector3(stairsCenter.x, y2, stairsCenter.z) + inward * 9f + perp * 6f;
        CreateFloorWithPillarsAndRails(root.transform, "Planta_2", p2Center, new Vector3(13f, 0.6f, 13f), baseGroundY, platformMat, openNorth: true, openSouth: true, openEast: true, openWest: false);
        // Rampa desde Planta 1 -> Planta 2
        Vector3 r1Start = new Vector3(stairsCenter.x, p1TopY, stairsCenter.z) + perp * 2f;
        Vector3 r1End = p2Center - inward * 6.2f;
        CreateRampBetween(root.transform, "Rampa_P1_a_P2", r1Start, r1End, 3.8f, platformMat);

        // Coberturas encima de Planta 2
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab", "P2_Cobertura1", p2Center + new Vector3(2.5f, 0.3f, 2f), Quaternion.Euler(0f, 30f, 0f), Vector3.one, root.transform);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_005.prefab", "P2_Cajas", p2Center + new Vector3(-3f, 0.3f, -2f), Quaternion.Euler(0f, -15f, 0f), Vector3.one, root.transform);
        floors.Add(p2Center);

        // --- PASARELA AÉREA desde Planta 2 mirando por encima del valle ---
        Vector3 bridgeCenter = p2Center + inward * 11f;
        CreateSolidBlock(root.transform, "Pasarela_P2", bridgeCenter, new Vector3(4.5f, 0.5f, 10f), Quaternion.LookRotation(inward), platformMat);
        CreatePillarToGround(root.transform, "Pilar_Pasarela", bridgeCenter + inward * 4f, baseGroundY, platformMat);

        // --- PLANTA 3 (Y = y2 + 4.2m) ---
        float y3 = y2 + floorStep;
        Vector3 p3Center = new Vector3(p2Center.x, y3, p2Center.z) + inward * 10f - perp * 8f;
        CreateFloorWithPillarsAndRails(root.transform, "Planta_3", p3Center, new Vector3(13f, 0.6f, 13f), baseGroundY, platformMat, openNorth: true, openSouth: true, openEast: true, openWest: true);
        // Rampa desde Planta 2 -> Planta 3
        Vector3 r2Start = p2Center - perp * 5.8f + inward * 2f;
        Vector3 r2End = p3Center + perp * 5.8f - inward * 2f;
        CreateRampBetween(root.transform, "Rampa_P2_a_P3", r2Start, r2End, 3.8f, platformMat);

        // Contenedor táctico y cobertura en Planta 3
        SpawnSolidProp("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container2.prefab", "P3_Contenedor", p3Center + new Vector3(0f, 0.3f, 3.2f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.85f, 0.85f, 0.85f), root.transform);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_004.prefab", "P3_Barrera", p3Center + new Vector3(-3f, 0.3f, -2.5f), Quaternion.Euler(0f, 45f, 0f), Vector3.one, root.transform);
        floors.Add(p3Center);

        // --- PLANTA 4 — CIMA / HELIPUERTO (Y = y3 + 4.2m, por debajo de las montañas) ---
        float y4 = y3 + floorStep;
        Vector3 p4Center = new Vector3(tunelCenter.x, y4, tunelCenter.z) + perp * 3f;
        CreateFloorWithPillarsAndRails(root.transform, "Planta_4_Helipuerto", p4Center, new Vector3(16f, 0.7f, 16f), baseGroundY, platformMat, openNorth: true, openSouth: true, openEast: true, openWest: true);
        // Rampa desde Planta 3 -> Planta 4 Helipuerto
        Vector3 r3Start = p3Center + (p4Center - p3Center).normalized * 6.0f;
        r3Start.y = y3;
        Vector3 r3End = p4Center - (p4Center - p3Center).normalized * 7.5f;
        r3End.y = y4;
        CreateRampBetween(root.transform, "Rampa_P3_a_Cima", r3Start, r3End, 4.0f, platformMat);

        // Helicóptero militar en la cima + coberturas
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Helicopter_001.prefab", "Cima_Helicoptero", p4Center + new Vector3(0f, 0.4f, 0f), Quaternion.Euler(0f, 35f, 0f), Vector3.one, root.transform);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_003.prefab", "Cima_Suministros", p4Center + new Vector3(-5.5f, 0.35f, -5f), Quaternion.identity, Vector3.one, root.transform);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrel_005.prefab", "Cima_Barriles", p4Center + new Vector3(5.5f, 0.35f, 5f), Quaternion.identity, Vector3.one, root.transform);
        floors.Add(p4Center);

        return floors;
    }

    private static void CreateFloorWithPillarsAndRails(
        Transform parent, string floorName, Vector3 center, Vector3 size, float groundY, Material mat,
        bool openNorth, bool openSouth, bool openEast, bool openWest)
    {
        GameObject floorGroup = new GameObject(floorName);
        floorGroup.transform.SetParent(parent, false);

        // Suelo principal sólido
        CreateSolidBlock(floorGroup.transform, $"{floorName}_Suelo", center, size, Quaternion.identity, mat);

        // 4 pilares de hormigón bajando hasta el terreno
        float hx = size.x * 0.45f;
        float hz = size.z * 0.45f;
        CreatePillarToGround(floorGroup.transform, "Pilar_NE", center + new Vector3(hx, 0f, hz), groundY, mat);
        CreatePillarToGround(floorGroup.transform, "Pilar_NW", center + new Vector3(-hx, 0f, hz), groundY, mat);
        CreatePillarToGround(floorGroup.transform, "Pilar_SE", center + new Vector3(hx, 0f, -hz), groundY, mat);
        CreatePillarToGround(floorGroup.transform, "Pilar_SW", center + new Vector3(-hx, 0f, -hz), groundY, mat);

        // Muros bajos de cobertura en las esquinas (dejan huecos centrales para rampas/pasarelas)
        float railH = 1.15f;
        float railY = center.y + size.y * 0.5f + railH * 0.5f;
        float segX = size.x * 0.28f;
        float segZ = size.z * 0.28f;

        CreateSolidBlock(floorGroup.transform, "Muro_N1", new Vector3(center.x - size.x * 0.35f, railY, center.z + size.z * 0.48f), new Vector3(segX, railH, 0.4f), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_N2", new Vector3(center.x + size.x * 0.35f, railY, center.z + size.z * 0.48f), new Vector3(segX, railH, 0.4f), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_S1", new Vector3(center.x - size.x * 0.35f, railY, center.z - size.z * 0.48f), new Vector3(segX, railH, 0.4f), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_S2", new Vector3(center.x + size.x * 0.35f, railY, center.z - size.z * 0.48f), new Vector3(segX, railH, 0.4f), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_E1", new Vector3(center.x + size.x * 0.48f, railY, center.z - size.z * 0.35f), new Vector3(0.4f, railH, segZ), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_E2", new Vector3(center.x + size.x * 0.48f, railY, center.z + size.z * 0.35f), new Vector3(0.4f, railH, segZ), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_W1", new Vector3(center.x - size.x * 0.48f, railY, center.z - size.z * 0.35f), new Vector3(0.4f, railH, segZ), Quaternion.identity, mat);
        CreateSolidBlock(floorGroup.transform, "Muro_W2", new Vector3(center.x - size.x * 0.48f, railY, center.z + size.z * 0.35f), new Vector3(0.4f, railH, segZ), Quaternion.identity, mat);
    }

    private static void CreatePillarToGround(Transform parent, string name, Vector3 topPos, float groundY, Material mat)
    {
        float height = Mathf.Max(1f, topPos.y - groundY + 1.5f);
        Vector3 midPos = new Vector3(topPos.x, topPos.y - height * 0.5f, topPos.z);
        CreateSolidBlock(parent, name, midPos, new Vector3(0.9f, height, 0.9f), Quaternion.identity, mat);
    }

    private static void CreateRampBetween(Transform parent, string rampName, Vector3 startPos, Vector3 endPos, float width, Material mat)
    {
        Vector3 diff = endPos - startPos;
        float length = diff.magnitude + 0.8f;
        Vector3 mid = (startPos + endPos) * 0.5f - Vector3.up * 0.2f;
        Quaternion rot = Quaternion.LookRotation(diff.normalized, Vector3.up);

        CreateSolidBlock(parent, rampName, mid, new Vector3(width, 0.45f, length), rot, mat);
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

    private static void SetupGroundMilitaryProps(
        Vector3 tunelCenter, Bounds tunelBounds, Vector3 refugioPos, Vector3 stairsCenter,
        Vector3 valleyForward, Vector3 valleySide)
    {
        GameObject oldBase = GameObject.Find("BaseMilitarProps");
        if (oldBase != null) Object.DestroyImmediate(oldBase);

        GameObject tunelObj = GameObject.Find("Tunel");
        GameObject baseRoot = new GameObject("BaseMilitarProps");

        // Expandir bounds del túnel para asegurarnos de que NADA caiga encima ni pegado al túnel
        Bounds noSpawnTunel = tunelBounds;
        noSpawnTunel.Expand(new Vector3(5f, 20f, 5f));

        // 1. Hummer aparcado en el patio plano delantero (lejos del túnel!)
        Vector3 hummerPos = FindSafeGroundPoint(tunelCenter - valleySide * 12f - valleyForward * 4f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Vehicles/Hummer_003.prefab",
            "Hummer_Tactico", hummerPos, Quaternion.LookRotation(valleyForward + valleySide * 0.4f), Vector3.one, baseRoot.transform);

        // 2. Torre de vigilancia en la parte trasera abierta del valle (clara del túnel)
        Vector3 towerPos = FindSafeGroundPoint(tunelCenter + valleySide * 13f + valleyForward * 3f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Buildings/Tower_003.prefab",
            "TorreVigilancia_Valle", towerPos, Quaternion.LookRotation(-valleySide), Vector3.one, baseRoot.transform);

        // 3. Contenedor militar azul bien alineado en el suelo del patio delantero
        Vector3 contPos = FindSafeGroundPoint(tunelCenter - valleySide * 11f + valleyForward * 7f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/Tiny Teacup Studio/Military Base Pack/Prefabs/Props/Container1.prefab",
            "ContenedorMilitar_Patio", contPos, Quaternion.LookRotation(valleySide), Vector3.one, baseRoot.transform);

        // 4. Coberturas tácticas limpias en el suelo plano (nunca encima del túnel)
        Vector3 cov1 = FindSafeGroundPoint(tunelCenter - valleySide * 9f - valleyForward * 10f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab",
            "Cobertura_Patio1", cov1, Quaternion.LookRotation(valleyForward), Vector3.one, baseRoot.transform);

        Vector3 cov2 = FindSafeGroundPoint(tunelCenter + valleySide * 10f - valleyForward * 6f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrier_006.prefab",
            "Cobertura_Patio2", cov2, Quaternion.LookRotation(valleyForward), Vector3.one, baseRoot.transform);

        Vector3 boxesPos = FindSafeGroundPoint(tunelCenter - valleySide * 8f + valleyForward * 1f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Box_005.prefab",
            "CajasMunicion_Patio", boxesPos, Quaternion.Euler(0f, 30f, 0f), Vector3.one, baseRoot.transform);

        Vector3 barrelPos = FindSafeGroundPoint(tunelCenter + valleySide * 9f + valleyForward * 8f, noSpawnTunel, tunelObj);
        SpawnSolidProp("Assets/ithappy/Military_Free/Prefabs/Decorations/Barrel_005.prefab",
            "Barriles_Patio", barrelPos, Quaternion.identity, Vector3.one, baseRoot.transform);
    }

    private static Vector3 FindSafeGroundPoint(Vector3 desired, Bounds forbidden, GameObject tunelObj)
    {
        Vector3 candidate = desired;
        if (forbidden.Contains(new Vector3(candidate.x, forbidden.center.y, candidate.z)))
        {
            Vector3 pushDir = candidate - forbidden.center;
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude < 0.01f) pushDir = Vector3.forward;
            candidate = forbidden.center + pushDir.normalized * (Mathf.Max(forbidden.extents.x, forbidden.extents.z) + 3f);
        }
        return SnapToGroundIgnoring(candidate, tunelObj);
    }

    private static void DistributeCoinsAcrossFloors(
        Vector3 tunelCenter, Vector3 stairsCenter, float p1TopY,
        List<Vector3> floorCenters, Vector3 valleyForward, Vector3 valleySide)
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
        GameObject tunelObj = GameObject.Find("Tunel");

        // Planta 0 (Suelo del valle y salida del túnel) -> Bronce (1)
        SpawnCoin(bronzeTemplate, SnapToGroundIgnoring(tunelCenter - valleySide * 8f, tunelObj) + Vector3.up * 1.1f, 1, root.transform, "Coin_P0_1");
        SpawnCoin(bronzeTemplate, SnapToGroundIgnoring(tunelCenter + valleySide * 8f, tunelObj) + Vector3.up * 1.1f, 1, root.transform, "Coin_P0_2");
        SpawnCoin(bronzeTemplate, SnapToGroundIgnoring(tunelCenter - valleyForward * 7f - valleySide * 6f, tunelObj) + Vector3.up * 1.1f, 1, root.transform, "Coin_P0_3");
        SpawnCoin(bronzeTemplate, SnapToGroundIgnoring(tunelCenter + valleyForward * 7f - valleySide * 5f, tunelObj) + Vector3.up * 1.1f, 1, root.transform, "Coin_P0_4");

        // Planta 1 (Plataforma existente arriba de las escaleras) -> Bronce / Plata
        Vector3 p1Base = new Vector3(stairsCenter.x, p1TopY + 1.1f, stairsCenter.z);
        SpawnCoin(bronzeTemplate, p1Base + valleyForward * 2f, 1, root.transform, "Coin_P1_1");
        SpawnCoin(silverTemplate, p1Base + valleySide * 3f, 2, root.transform, "Coin_P1_2");
        SpawnCoin(silverTemplate, p1Base - valleySide * 3f, 2, root.transform, "Coin_P1_3");

        // Planta 2 -> Plata (2)
        if (floorCenters.Count >= 1)
        {
            Vector3 p2 = floorCenters[0] + Vector3.up * 1.2f;
            SpawnCoin(silverTemplate, p2 + new Vector3(-3.5f, 0f, 3.5f), 2, root.transform, "Coin_P2_1");
            SpawnCoin(silverTemplate, p2 + new Vector3(3.5f, 0f, -3.5f), 2, root.transform, "Coin_P2_2");
            SpawnCoin(silverTemplate, p2 + new Vector3(0f, 0f, 0f), 2, root.transform, "Coin_P2_3");
        }

        // Planta 3 -> Oro (4)
        if (floorCenters.Count >= 2)
        {
            Vector3 p3 = floorCenters[1] + Vector3.up * 1.2f;
            SpawnCoin(goldTemplate, p3 + new Vector3(-3.5f, 0f, -3.5f), 4, root.transform, "Coin_P3_1");
            SpawnCoin(goldTemplate, p3 + new Vector3(3.5f, 0f, -3.5f), 4, root.transform, "Coin_P3_2");
            SpawnCoin(goldTemplate, p3 + new Vector3(0f, 0f, -1f), 4, root.transform, "Coin_P3_3");
        }

        // Planta 4 Cima / Helipuerto -> Gran Botín de Oro (5)
        if (floorCenters.Count >= 3)
        {
            Vector3 p4 = floorCenters[2] + Vector3.up * 1.3f;
            SpawnCoin(goldTemplate, p4 + new Vector3(-5f, 0f, 5f), 5, root.transform, "Coin_Cima_1");
            SpawnCoin(goldTemplate, p4 + new Vector3(5f, 0f, 5f), 5, root.transform, "Coin_Cima_2");
            SpawnCoin(goldTemplate, p4 + new Vector3(-5f, 0f, -5f), 5, root.transform, "Coin_Cima_3");
            SpawnCoin(goldTemplate, p4 + new Vector3(5f, 0f, -5f), 5, root.transform, "Coin_Cima_4");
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
        if (coin != null) coin.value = value;
    }

    private static void SpawnSolidProp(string prefabPath, string objName, Vector3 pos, Quaternion rot, Vector3 scale, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;

        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        obj.name = objName;
        obj.transform.position = pos;
        obj.transform.rotation = rot;
        obj.transform.localScale = scale;
        AddSolidColliders(obj);
    }

    private static void AddSolidColliders(GameObject root)
    {
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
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

    private static void SetupSwatEnemies(
        GameObject bulletPistol, GameObject bulletRifle, GameObject bulletSniper,
        Vector3 tunelCenter, Vector3 stairsCenter, float p1TopY,
        List<Vector3> floorCenters, Vector3 valleySide)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Enemies"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Enemies");

        // Usamos las armas del propio pack SWAT (escala exacta para los soldados y muy visibles!)
        GameObject smgPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_SMG.prefab",
            "SWAT Asalto",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_1.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/SMG_Q.prefab",
            bulletPistol,
            maxHp: 75f, reward: 2, moveSpeed: 4.0f, vision: 28f, shootRange: 16f,
            fireInterval: 0.95f, bulletDamage: 10f, bulletSpeed: 42f, aimSpread: 3.5f, patrolRadius: 7f
        );

        GameObject riflePrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Rifle.prefab",
            "SWAT Comando",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_2.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/AR_W_Black.prefab",
            bulletRifle,
            maxHp: 110f, reward: 3, moveSpeed: 3.5f, vision: 34f, shootRange: 22f,
            fireInterval: 1.35f, bulletDamage: 16f, bulletSpeed: 50f, aimSpread: 2.2f, patrolRadius: 6f
        );

        GameObject sniperPrefab = CreateSwatEnemyPrefab(
            "Assets/Prefabs/Enemies/Enemy_SWAT_Sniper.prefab",
            "SWAT Francotirador",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Characters/Character_SWAT_A_3.prefab",
            "Assets/Low Poly Character Series 1_SWAT/Prefabs/Weapons/Recon_M.prefab",
            bulletSniper,
            maxHp: 90f, reward: 5, moveSpeed: 2.8f, vision: 48f, shootRange: 40f,
            fireInterval: 2.3f, bulletDamage: 26f, bulletSpeed: 72f, aimSpread: 0.8f, patrolRadius: 4f
        );

        GameObject oldSquad = GameObject.Find("EnemigosSWAT");
        if (oldSquad != null) Object.DestroyImmediate(oldSquad);

        GameObject squadRoot = new GameObject("EnemigosSWAT");
        GameObject tunelObj = GameObject.Find("Tunel");

        // Planta 0 (Suelo del valle, fuera del túnel)
        SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_Valle1", SnapToGroundIgnoring(tunelCenter - valleySide * 8f, tunelObj), squadRoot.transform);
        SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_Valle2", SnapToGroundIgnoring(tunelCenter + valleySide * 8f, tunelObj), squadRoot.transform);

        // Planta 1 (Plataforma de las escaleras)
        SpawnEnemyOnNavMesh(smgPrefab, "SWAT_Asalto_P1", new Vector3(stairsCenter.x, p1TopY + 0.2f, stairsCenter.z), squadRoot.transform);

        // Planta 2
        if (floorCenters.Count >= 1)
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Comando_P2", floorCenters[0] + new Vector3(2f, 0.5f, -2f), squadRoot.transform);

        // Planta 3
        if (floorCenters.Count >= 2)
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Comando_P3", floorCenters[1] + new Vector3(-2f, 0.5f, -2f), squadRoot.transform);

        // Planta 4 Cima / Helipuerto (Jefe Comando + Francotirador)
        if (floorCenters.Count >= 3)
        {
            SpawnEnemyOnNavMesh(riflePrefab, "SWAT_Jefe_Cima", floorCenters[2] + new Vector3(-4f, 0.6f, 4f), squadRoot.transform);
            SpawnEnemyOnNavMesh(sniperPrefab, "SWAT_Franco_Cima", floorCenters[2] + new Vector3(4f, 0.6f, -4f), squadRoot.transform);
        }
    }

    private static GameObject CreateSwatEnemyPrefab(
        string savePath,
        string displayName,
        string characterPrefabPath,
        string weaponPrefabPath,
        GameObject bulletPrefab,
        float maxHp, int reward, float moveSpeed, float vision, float shootRange,
        float fireInterval, float bulletDamage, float bulletSpeed, float aimSpread, float patrolRadius)
    {
        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(savePath));
        root.tag = "Enemy";

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.radius = 0.45f;
        agent.height = 1.9f;
        agent.stoppingDistance = 1.5f;

        CapsuleCollider bodyCol = root.AddComponent<CapsuleCollider>();
        bodyCol.center = new Vector3(0f, 0.95f, 0f);
        bodyCol.radius = 0.42f;
        bodyCol.height = 1.9f;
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

        EditorUtility.SetDirty(gm);
    }

    private static void SetupPlayerWeapons(GameObject bulletPistol, GameObject bulletShotgun, GameObject bulletRifle, GameObject bulletSniper)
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
        wm.weapons.Add(new WeaponManager.WeaponSlot
        {
            weaponId = "M107", displayName = "M107 Franco", unlocked = false,
            modelObject = snpObj, firePoint = snpFp, bulletPrefab = bulletSniper,
            automatic = false, fireRate = 1.1f, damage = 100f, range = 150f,
            magazineSize = 5, reloadTime = 2.0f, pelletsPerShot = 1, spreadAngle = 0f, bulletSpeed = 130f
        });

        if (m1911Fp != null) shooting.firePoint = m1911Fp;
        for (int i = 0; i < wm.weapons.Count; i++)
        {
            if (wm.weapons[i].modelObject != null)
                wm.weapons[i].modelObject.SetActive(i == 0);
        }

        EditorUtility.SetDirty(shooting);
        EditorUtility.SetDirty(wm);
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

    private static void SpawnEnemyOnNavMesh(GameObject prefab, string objName, Vector3 approxPos, Transform parent)
    {
        if (prefab == null) return;

        Vector3 spawnPos = approxPos;
        if (NavMesh.SamplePosition(approxPos, out NavMeshHit hit, 8f, NavMesh.AllAreas))
            spawnPos = hit.position;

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
