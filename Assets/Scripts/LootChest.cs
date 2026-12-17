using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cofre de Botín animado (Común / Raro / Épico) repartido por las plantas del cuartel.
/// Interactuable con tecla E: reproduce la animación de apertura del cofre PBR,
/// suelta partículas, otorga monedas, vendas, granadas, munición y curación, y puede reaparecer.
/// </summary>
public class LootChest : MonoBehaviour
{
    public enum ChestRarity
    {
        Comun,
        Raro,
        Epico
    }

    [Header("Rareza y Respawn")]
    public ChestRarity rarity = ChestRarity.Comun;
    public float respawnTime = 75f;
    public bool allowRespawn = true;

    [Header("Referencias Visuales")]
    public Animator chestAnimator;
    public Transform lidTransform;
    public float lidOpenAngle = -105f;
    public GameObject closedLidObj;
    public GameObject openedLidObj;
    public GameObject goldPileObj;
    public Light rarityLight;
    public Renderer beaconBeamRenderer;
    public GameObject openFxPrefab;

    private bool isOpened = false;
    private float baseLightIntensity = 2.4f;
    private Quaternion lidClosedLocalRot = Quaternion.identity;
    private bool lidRotCached = false;
    private Vector3 initialScale = Vector3.one;
    private static readonly Dictionary<ChestRarity, Material> CachedBurstMaterials = new Dictionary<ChestRarity, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetChestMaterialsCache()
    {
        CachedBurstMaterials.Clear();
    }

    public bool IsOpened => isOpened;

    void Awake()
    {
        RemoveLightBeacons();
    }

    void Start()
    {
        initialScale = transform.localScale;
        RemoveLightBeacons();

        if (chestAnimator == null)
            chestAnimator = GetComponentInChildren<Animator>(true);

        AutoResolvePolyStyleParts();

        if (lidTransform == null && closedLidObj == null)
            lidTransform = FindLidTransform(transform);
        if (lidTransform != null)
        {
            lidClosedLocalRot = lidTransform.localRotation;
            lidRotCached = true;
        }

        if (rarityLight != null)
            baseLightIntensity = rarityLight.intensity;

        ApplyRarityVisuals(opened: false);
        PlayIdleAnimation();
        AlignInteractionColliderToVisuals();
    }

    /// <summary>
    /// Centra el BoxCollider exactamente sobre la malla visible del cofre (excluyendo haces de luz/partículas)
    /// para que la interacción con E coincida con el cofre y no quede desplazada hacia delante.
    /// </summary>
    private void AlignInteractionColliderToVisuals()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col == null) col = gameObject.AddComponent<BoxCollider>();

        Renderer[] renderers = GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        Bounds localBounds = default;

        foreach (Renderer r in renderers)
        {
            if (r == null || r == beaconBeamRenderer || r is ParticleSystemRenderer)
                continue;
            string n = r.gameObject.name.ToLowerInvariant();
            if (n.Contains("beacon") || n.Contains("beam") || n.Contains("fx") || n.Contains("light"))
                continue;

            Bounds wb = r.bounds;
            if (wb.size.sqrMagnitude < 0.0001f) continue;

            Vector3 c = wb.center;
            Vector3 e = wb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 cornerLocal = transform.InverseTransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                if (!hasBounds)
                {
                    localBounds = new Bounds(cornerLocal, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(cornerLocal);
                }
            }
        }

        if (hasBounds)
        {
            col.center = localBounds.center;
            col.size = new Vector3(
                Mathf.Max(0.95f, localBounds.size.x + 0.16f),
                Mathf.Max(0.85f, localBounds.size.y + 0.12f),
                Mathf.Max(0.95f, localBounds.size.z + 0.16f)
            );
        }

        if (beaconBeamRenderer != null)
        {
            Destroy(beaconBeamRenderer.gameObject);
            beaconBeamRenderer = null;
        }
    }

    private void RemoveLightBeacons()
    {
        if (beaconBeamRenderer != null)
        {
            Destroy(beaconBeamRenderer.gameObject);
            beaconBeamRenderer = null;
        }

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child == null) continue;
            string lower = child.name.ToLowerInvariant();
            if (lower.Contains("beacon") || lower.Contains("beam"))
            {
                Destroy(child.gameObject);
            }
        }
    }

    private void AutoResolvePolyStyleParts()
    {
        if (closedLidObj != null && openedLidObj != null) return;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLowerInvariant();
            if (closedLidObj == null && n.StartsWith("closed")) closedLidObj = t.gameObject;
            else if (openedLidObj == null && n.StartsWith("opened")) openedLidObj = t.gameObject;
            else if (goldPileObj == null && n.StartsWith("gold")) goldPileObj = t.gameObject;
        }
    }

    void Update()
    {
        if (!isOpened && rarityLight != null)
        {
            float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 3.2f);
            rarityLight.intensity = baseLightIntensity * pulse;
        }
    }

    public string GetPrompt()
    {
        if (isOpened)
            return $"Cofre {GetRarityLabel()} abierto";

        return $"Pulsa E: Abrir Cofre {GetRarityLabel()}";
    }

    public void Interact(GameObject playerObj)
    {
        if (isOpened) return;

        isOpened = true;
        ApplyRarityVisuals(opened: true);

        if (closedLidObj != null && openedLidObj != null)
        {
            StartCoroutine(AnimatePolyStyleOpenRoutine());
        }
        else if (chestAnimator != null && chestAnimator.runtimeAnimatorController != null)
        {
            chestAnimator.speed = 1f;
            chestAnimator.Play("Animated PBR Chest _Opening_UnCommon", 0, 0f);
        }
        else if (lidTransform != null && lidRotCached)
        {
            StartCoroutine(AnimateLidRoutine(open: true));
        }

        SpawnOpenBurstFX();

        if (openFxPrefab != null)
        {
            GameObject fx = Instantiate(openFxPrefab, transform.position + Vector3.up * 0.65f, Quaternion.identity);
            Destroy(fx, 3.2f);
        }

        GiveLoot(playerObj);

        if (allowRespawn && respawnTime > 5f)
        {
            StartCoroutine(RespawnRoutine());
        }
    }

    public void ResetChest()
    {
        StopAllCoroutines();
        isOpened = false;
        ApplyRarityVisuals(opened: false);
        PlayIdleAnimation();
    }

    private void PlayIdleAnimation()
    {
        if (closedLidObj != null && openedLidObj != null)
        {
            closedLidObj.SetActive(true);
            openedLidObj.SetActive(false);
            if (goldPileObj != null)
            {
                goldPileObj.SetActive(true);
                goldPileObj.transform.localScale = Vector3.one;
            }
            transform.localScale = initialScale;
            return;
        }

        if (chestAnimator != null && chestAnimator.runtimeAnimatorController != null)
        {
            chestAnimator.speed = 1f;
            chestAnimator.Play("Animated PBR Chest _Idle", 0, 0f);
        }
        else if (lidTransform != null && lidRotCached)
        {
            lidTransform.localRotation = lidClosedLocalRot;
        }
    }

    private IEnumerator AnimatePolyStyleOpenRoutine()
    {
        // Pequeño salto elástico de apertura + cambio instantáneo a tapa abierta + el oro brilla y se recoge
        float t = 0f;
        float popDur = 0.22f;
        while (t < popDur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / popDur);
            float bounce = 1f + Mathf.Sin(k * Mathf.PI) * 0.14f;
            transform.localScale = new Vector3(initialScale.x * bounce, initialScale.y * (1f + Mathf.Sin(k * Mathf.PI) * 0.20f), initialScale.z * bounce);
            if (k >= 0.40f && closedLidObj.activeSelf)
            {
                closedLidObj.SetActive(false);
                openedLidObj.SetActive(true);
                if (goldPileObj != null) goldPileObj.SetActive(true);
            }
            yield return null;
        }

        transform.localScale = initialScale;
        closedLidObj.SetActive(false);
        openedLidObj.SetActive(true);

        // El botín dorado interior permanece visible un momento y luego se recoge suavemente
        if (goldPileObj != null)
        {
            yield return new WaitForSeconds(0.55f);
            float gt = 0f;
            float gDur = 0.35f;
            while (gt < gDur)
            {
                gt += Time.deltaTime;
                float s = Mathf.SmoothStep(1f, 0.01f, Mathf.Clamp01(gt / gDur));
                if (goldPileObj != null) goldPileObj.transform.localScale = Vector3.one * s;
                yield return null;
            }
            if (goldPileObj != null) goldPileObj.SetActive(false);
        }
    }

    private IEnumerator AnimateLidRoutine(bool open)
    {
        Quaternion startRot = lidTransform.localRotation;
        Quaternion targetRot = open ? lidClosedLocalRot * Quaternion.Euler(lidOpenAngle, 0f, 0f) : lidClosedLocalRot;
        float t = 0f;
        float dur = 0.45f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
            if (lidTransform != null)
                lidTransform.localRotation = Quaternion.Slerp(startRot, targetRot, k);
            yield return null;
        }
        if (lidTransform != null)
            lidTransform.localRotation = targetRot;
    }

    private static Transform FindLidTransform(Transform root)
    {
        foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
        {
            if (c == root) continue;
            string n = c.name.ToLowerInvariant();
            if (n.Contains("lid") || n.Contains("top") || n.Contains("cap") || n.Contains("tapa") || n.Contains("cover"))
                return c;
        }
        return null;
    }

    private void SpawnOpenBurstFX()
    {
        Color col = GetRarityColor();
        GameObject fxObj = new GameObject("ChestOpenBurstFX");
        fxObj.transform.position = transform.position + Vector3.up * 0.72f;

        ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.8f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        main.startColor = new ParticleSystem.MinMaxGradient(col, Color.white);
        main.gravityModifier = 0.45f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 36f;
        shape.radius = 0.35f;

        var rend = fxObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            if (!CachedBurstMaterials.TryGetValue(rarity, out Material mat) || mat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (sh != null)
                {
                    mat = new Material(sh);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    CachedBurstMaterials[rarity] = mat;
                }
            }
            if (mat != null)
                rend.sharedMaterial = mat;
        }

        ps.Play();
        Destroy(fxObj, 1.8f);
    }

    private void GiveLoot(GameObject playerObj)
    {
        GameManager gm = GameManager.Instance;
        PlayerHealth health = playerObj != null ? playerObj.GetComponentInParent<PlayerHealth>() : FindAnyObjectByType<PlayerHealth>();
        PlayerGrenade grenade = playerObj != null ? playerObj.GetComponentInParent<PlayerGrenade>() : FindAnyObjectByType<PlayerGrenade>();
        WeaponManager wm = playerObj != null ? playerObj.GetComponentInParent<WeaponManager>() : FindAnyObjectByType<WeaponManager>();

        List<string> rewards = new List<string>();
        int coins = 0;

        switch (rarity)
        {
            case ChestRarity.Comun:
                coins = Random.Range(5, 9);
                if (gm != null) gm.AddCoin(coins);
                rewards.Add($"+{coins} monedas");

                if (health != null && health.AddBandages(1))
                    rewards.Add("+1 Venda");
                if (wm != null && wm.RefillAllWeaponsAmmo())
                    rewards.Add("Munición");
                SoundManager.Instance?.PlaySupplyPickup();
                break;

            case ChestRarity.Raro:
                coins = Random.Range(10, 15);
                if (gm != null) gm.AddCoin(coins);
                rewards.Add($"+{coins} monedas");

                if (grenade != null && grenade.AddGrenades(1))
                    rewards.Add("+1 Granada");
                if (health != null)
                {
                    if (health.AddBandages(1)) rewards.Add("+1 Venda");
                    if (health.Curar(30f, stopBleeding: true)) rewards.Add("+30 HP");
                }
                if (wm != null && wm.RefillAllWeaponsAmmo())
                    rewards.Add("Munición");
                SoundManager.Instance?.PlayBuyWeapon();
                break;

            case ChestRarity.Epico:
                coins = Random.Range(18, 25);
                if (gm != null)
                {
                    gm.AddCoin(coins);
                    gm.AddBonusTime(15f);
                }
                rewards.Add($"+{coins} monedas");
                rewards.Add("+15s");

                if (grenade != null && grenade.AddGrenades(2))
                    rewards.Add("+2 Granadas");
                if (health != null)
                {
                    if (health.AddBandages(2)) rewards.Add("+2 Vendas");
                    if (health.Curar(65f, stopBleeding: true)) rewards.Add("+65 HP");
                }
                if (wm != null && wm.RefillAllWeaponsAmmo())
                    rewards.Add("Munición Full");
                SoundManager.Instance?.PlayObjectiveComplete();
                break;
        }

        string summary = string.Join("  |  ", rewards);
        if (gm != null)
        {
            gm.ShowCombatCallout(
                $"¡COFRE {GetRarityLabel().ToUpperInvariant()}!",
                summary,
                GetRarityColor(),
                2.8f
            );
            gm.ShowMessage($"Cofre {GetRarityLabel()}: {summary}", 3.0f);
        }
    }

    private IEnumerator RespawnRoutine()
    {
        yield return new WaitForSeconds(respawnTime);
        isOpened = false;
        ApplyRarityVisuals(opened: false);
        PlayIdleAnimation();
    }

    private void ApplyRarityVisuals(bool opened)
    {
        Color col = GetRarityColor();
        if (rarityLight != null)
        {
            rarityLight.color = col;
            rarityLight.enabled = !opened;
        }
    }

    public Color GetRarityColor()
    {
        switch (rarity)
        {
            case ChestRarity.Epico: return new Color(1f, 0.82f, 0.22f);
            case ChestRarity.Raro: return new Color(0.22f, 0.72f, 1f);
            default: return new Color(0.24f, 0.90f, 0.48f);
        }
    }

    public string GetRarityLabel()
    {
        switch (rarity)
        {
            case ChestRarity.Epico: return "Épico";
            case ChestRarity.Raro: return "Raro";
            default: return "Común";
        }
    }
}
