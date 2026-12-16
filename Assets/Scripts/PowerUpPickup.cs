using UnityEngine;

/// <summary>
/// Orbe de bonificación temporal (Power-up) soltado al azar al eliminar enemigos
/// o colocado en zonas estratégicas del mapa (Doble Monedas, Furia, Adrenalina, Escudo).
/// </summary>
public class PowerUpPickup : MonoBehaviour
{
    public enum PowerUpType
    {
        DobleMonedas,
        Furia,
        Adrenalina,
        EscudoExtra
    }

    public PowerUpType powerUpType = PowerUpType.DobleMonedas;
    public float lifeTime = 24f;
    public float pickupRadius = 2.2f;

    private Vector3 startPos;
    private float elapsed = 0f;
    private Transform playerTr;
    private static readonly System.Collections.Generic.Dictionary<PowerUpType, Material> CachedOrbMaterials
        = new System.Collections.Generic.Dictionary<PowerUpType, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOrbMaterialsCache()
    {
        CachedOrbMaterials.Clear();
    }

    public static void SpawnRandomDrop(Vector3 worldPos)
    {
        PowerUpType chosen = (PowerUpType)Random.Range(0, 4);
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Cube);
        orb.name = $"PowerUp_{chosen}";
        orb.transform.position = worldPos + Vector3.up * 0.9f;
        orb.transform.rotation = Quaternion.Euler(45f, 45f, 45f);
        orb.transform.localScale = Vector3.one * 0.36f;

        Collider c = orb.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Color col = GetColorForType(chosen);
        if (!CachedOrbMaterials.TryGetValue(chosen, out Material mat) || mat == null)
        {
            Shader urp = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            if (urp != null)
            {
                mat = new Material(urp);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", col * 2.4f);
                }
                CachedOrbMaterials[chosen] = mat;
            }
        }
        if (mat != null)
            orb.GetComponent<Renderer>().sharedMaterial = mat;

        GameObject lightObj = new GameObject("OrbLight");
        lightObj.transform.SetParent(orb.transform, false);
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = col;
        l.intensity = 2.4f;
        l.range = 5.5f;

        PowerUpPickup comp = orb.AddComponent<PowerUpPickup>();
        comp.powerUpType = chosen;
    }

    private static Color GetColorForType(PowerUpType t)
    {
        switch (t)
        {
            case PowerUpType.DobleMonedas: return new Color(1f, 0.85f, 0.15f);
            case PowerUpType.Furia: return new Color(1f, 0.25f, 0.15f);
            case PowerUpType.Adrenalina: return new Color(0.20f, 0.95f, 0.55f);
            default: return new Color(0.25f, 0.72f, 1f);
        }
    }

    void Start()
    {
        startPos = transform.position;
        playerTr = FindFirstObjectByType<PlayerController>()?.transform;
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= lifeTime)
        {
            Destroy(gameObject);
            return;
        }

        transform.Rotate(new Vector3(30f, 110f, 20f) * Time.deltaTime, Space.World);
        transform.position = startPos + Vector3.up * (Mathf.Sin(elapsed * 3.5f) * 0.16f);

        if (playerTr == null)
            playerTr = FindFirstObjectByType<PlayerController>()?.transform;

        if (playerTr != null && Vector3.Distance(playerTr.position, transform.position) <= pickupRadius)
        {
            if (ApplyEffect())
                Destroy(gameObject);
        }
    }

    private bool ApplyEffect()
    {
        PlayerUpgrades upg = PlayerUpgrades.Instance;
        if (upg == null) return false;

        switch (powerUpType)
        {
            case PowerUpType.DobleMonedas:
                upg.ActivateDoubleCoins(25f);
                break;
            case PowerUpType.Furia:
                upg.ActivateFury(20f);
                break;
            case PowerUpType.Adrenalina:
                upg.ActivateAdrenaline(15f);
                break;
            case PowerUpType.EscudoExtra:
                upg.AddShield(35f);
                SoundManager.Instance?.PlaySupplyPickup();
                GameManager.Instance?.ShowCombatCallout("¡ESCUDO +35!", $"ESCUDO ACTUAL: {upg.currentShield:0}/{upg.maxShield:0}", new Color(0.25f, 0.75f, 1f), 2f);
                break;
        }
        return true;
    }
}
