using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Garantiza en tiempo de ejecución (sin mover ni rotar ninguna estructura del mapa)
/// que todos los edificios, contenedores y coberturas reales tengan colisionadores sólidos válidos,
/// SIN añadir colliders a montañas de fondo, nubes ni marcas pintadas en el suelo/muros,
/// y SIN tallar NavMeshObstacles que saquen a los enemigos del NavMesh.
/// </summary>
public static class ScenePhysicsFixer
{
    private static readonly string[] StructureRootNames =
    {
        "PatioCentral",
        "AlaOeste_Hangares",
        "AlaEste_RadioYTorre",
        "CuartelNorte_Vertical",
        "ArmeriaRefugio"
    };

    private static readonly string[] SkipNameTokens =
    {
        "decal",
        "beacon",
        "beam",
        "haz",
        "cloud",
        "nube",
        "montana",
        "mountain",
        "franja",
        "grass",
        "hierba",
        "light",
        "luz",
        "lamp",
        "particle",
        "fx",
        "paint",
        "strip",
        "line",
        "trigger",
        "zone",
        "zona",
        "spawn",
        "canvas",
        "hud",
        "h_left",
        "h_right",
        "h_mid",
        "h_border"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureSolidEnvironmentColliders()
    {
        int repairedMeshColliders = 0;
        int addedMeshColliders = 0;

        // 1. Reparar cualquier MeshCollider roto (sharedMesh == null) en toda la escena
        MeshCollider[] allMeshColliders = Object.FindObjectsByType<MeshCollider>();
        foreach (MeshCollider mc in allMeshColliders)
        {
            if (mc == null) continue;
            if (ShouldSkipByName(mc.gameObject.name)) continue;

            if (mc.sharedMesh == null)
            {
                MeshFilter mf = mc.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    mc.sharedMesh = mf.sharedMesh;
                    mc.enabled = true;
                    mc.isTrigger = false;
                    repairedMeshColliders++;
                }
            }
        }

        // 2. Asegurar que solo edificios, contenedores y props sólidos dentro de las zonas jugables tengan Collider
        // (NUNCA tocar MundoPolygon_Terreno -> montañas exteriores, nubes, franjas pintadas ni límites invisibles)
        HashSet<Transform> processedRoots = new HashSet<Transform>();
        foreach (string rootName in StructureRootNames)
        {
            GameObject rootObj = GameObject.Find(rootName);
            if (rootObj == null || !processedRoots.Add(rootObj.transform))
                continue;

            MeshFilter[] filters = rootObj.GetComponentsInChildren<MeshFilter>(false);
            foreach (MeshFilter mf in filters)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                GameObject go = mf.gameObject;

                // No tocar interactuables, pickups, monedas, enemigos ni jugador
                if (go.GetComponentInParent<LootChest>() != null ||
                    go.GetComponentInParent<Coin>() != null ||
                    go.GetComponentInParent<PickupItem>() != null ||
                    go.GetComponentInParent<PowerUpPickup>() != null ||
                    go.GetComponentInParent<WeaponShopStand>() != null ||
                    go.GetComponentInParent<UpgradeShopStand>() != null ||
                    go.GetComponentInParent<DepositBox>() != null ||
                    go.GetComponentInParent<SummitExtractionZone>() != null ||
                    go.GetComponentInParent<EnemyHealth>() != null ||
                    go.GetComponentInParent<PlayerController>() != null)
                {
                    continue;
                }

                if (ShouldSkipHierarchy(go.transform))
                    continue;

                Renderer rend = go.GetComponent<Renderer>();
                if (rend == null || !rend.enabled)
                    continue;

                // Ignorar marcas planas pintadas en el suelo/pared (ej. letras H del helipuerto, decals < 8cm de grosor)
                Bounds wb = rend.bounds;
                if (wb.size.y <= 0.08f)
                    continue;
                if (wb.size.x < 0.25f && wb.size.y < 0.25f && wb.size.z < 0.25f)
                    continue;

                Collider existingCol = go.GetComponent<Collider>();
                if (existingCol == null)
                {
                    MeshCollider newMc = go.AddComponent<MeshCollider>();
                    newMc.sharedMesh = mf.sharedMesh;
                    newMc.convex = false;
                    newMc.isTrigger = false;
                    addedMeshColliders++;
                }
                else if (existingCol is MeshCollider existingMc && existingMc.sharedMesh == null)
                {
                    existingMc.sharedMesh = mf.sharedMesh;
                    existingMc.enabled = true;
                    existingMc.isTrigger = false;
                    repairedMeshColliders++;
                }
            }
        }

        if (repairedMeshColliders > 0 || addedMeshColliders > 0)
        {
            Debug.Log($"[ScenePhysicsFixer] Colisiones verificadas: {repairedMeshColliders} MeshColliders reparados, {addedMeshColliders} añadidos.");
        }
    }

    private static bool ShouldSkipHierarchy(Transform tr)
    {
        Transform cur = tr;
        int depth = 0;
        while (cur != null && depth < 4)
        {
            if (ShouldSkipByName(cur.name))
                return true;
            cur = cur.parent;
            depth++;
        }
        return false;
    }

    private static bool ShouldSkipByName(string objName)
    {
        if (string.IsNullOrEmpty(objName)) return false;
        string lower = objName.ToLowerInvariant();
        for (int i = 0; i < SkipNameTokens.Length; i++)
        {
            if (lower.Contains(SkipNameTokens[i]))
                return true;
        }
        return false;
    }
}
