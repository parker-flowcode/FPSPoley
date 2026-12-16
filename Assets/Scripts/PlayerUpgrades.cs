using UnityEngine;

/// <summary>
/// Sistema de Mejoras Permanentes (Perks), Escudo Antibalas (barra azul),
/// Bonificaciones Temporales (Power-ups) y Racha de Bajas (Killstreak).
/// </summary>
public class PlayerUpgrades : MonoBehaviour
{
    public static PlayerUpgrades Instance { get; private set; }

    [Header("Escudo Antibalas")]
    public float maxShield = 0f;
    public float currentShield = 0f;

    [Header("Mejoras Permanentes (Perks comprables en el Refugio)")]
    public int shieldPerkLevel = 0;        // +50 escudo max por nivel (hasta 2 niveles = 100)
    public int damagePerkLevel = 0;        // +20% daño por nivel (hasta 2)
    public int mobilityPerkLevel = 0;      // +15% velocidad / +12% salto (hasta 2)
    public int fastHandsPerkLevel = 0;     // -22% recarga y +30% cargador (hasta 2)

    [Header("Racha de Bajas (Killstreak)")]
    public int currentKillstreak = 0;
    public int bestKillstreak = 0;

    // Bonificaciones temporales (segundos restantes)
    private float doubleCoinsTimer = 0f;
    private float furyTimer = 0f;
    private float adrenalineTimer = 0f;

    public bool IsDoubleCoinsActive => doubleCoinsTimer > 0f;
    public bool IsFuryActive => furyTimer > 0f;
    public bool IsAdrenalineActive => adrenalineTimer > 0f;

    public float DamageMultiplier => (1f + damagePerkLevel * 0.20f) * (IsFuryActive ? 1.50f : 1f);
    public float SpeedMultiplier => (1f + mobilityPerkLevel * 0.14f) * (IsAdrenalineActive ? 1.25f : 1f);
    public float JumpMultiplier => 1f + mobilityPerkLevel * 0.10f;
    public float ReloadTimeMultiplier => Mathf.Max(0.45f, 1f - fastHandsPerkLevel * 0.22f);
    public float MagSizeMultiplier => 1f + fastHandsPerkLevel * 0.30f;

    public int CoinMultiplier
    {
        get
        {
            int mult = IsDoubleCoinsActive ? 2 : 1;
            if (currentKillstreak >= 6) mult += 1;
            return mult;
        }
    }

    private PlayerHealth cachedPlayerHealth;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        cachedPlayerHealth = GetComponent<PlayerHealth>();
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        float dt = Time.deltaTime;
        if (doubleCoinsTimer > 0f) doubleCoinsTimer = Mathf.Max(0f, doubleCoinsTimer - dt);
        if (furyTimer > 0f) furyTimer = Mathf.Max(0f, furyTimer - dt);

        if (adrenalineTimer > 0f)
        {
            adrenalineTimer = Mathf.Max(0f, adrenalineTimer - dt);
            if (cachedPlayerHealth == null) cachedPlayerHealth = GetComponent<PlayerHealth>();
            if (cachedPlayerHealth != null && !cachedPlayerHealth.IsDead && cachedPlayerHealth.currentHealth < cachedPlayerHealth.maxHealth)
            {
                cachedPlayerHealth.Curar(5.5f * dt, stopBleeding: false, showFlash: false);
            }
        }
    }

    /// <summary>
    /// Absorbe daño con el escudo azul antes de afectar a la vida real. Devuelve el daño sobrante.
    /// </summary>
    public float AbsorbDamageWithShield(float incomingDamage)
    {
        if (currentShield <= 0f || incomingDamage <= 0f)
            return incomingDamage;

        float absorbed = Mathf.Min(currentShield, incomingDamage);
        currentShield = Mathf.Max(0f, currentShield - absorbed);
        return incomingDamage - absorbed;
    }

    public void AddShield(float amount)
    {
        if (maxShield < 50f) maxShield = 50f;
        currentShield = Mathf.Min(maxShield, currentShield + amount);
    }

    public void RegisterKill()
    {
        currentKillstreak++;
        if (currentKillstreak > bestKillstreak)
            bestKillstreak = currentKillstreak;

        if (currentKillstreak == 3 || currentKillstreak == 6 || currentKillstreak == 10)
        {
            string bonus = currentKillstreak >= 6 ? "BONO MONEDAS +1  |  ¡IMPARABLE!" : "PRECISIÓN TÁCTICA";
            GameManager.Instance?.ShowCombatCallout(
                $"¡RACHA DE {currentKillstreak} BAJAS!",
                bonus,
                new Color(1f, 0.78f, 0.22f),
                2.2f
            );
        }
    }

    public void ResetKillstreak()
    {
        currentKillstreak = 0;
    }

    public void ActivateDoubleCoins(float duration = 25f)
    {
        doubleCoinsTimer = Mathf.Max(doubleCoinsTimer, duration);
        SoundManager.Instance?.PlayObjectiveComplete();
        GameManager.Instance?.ShowCombatCallout("¡DOBLE MONEDAS (x2)!", $"DURANTE {duration:0} SEGUNDOS", new Color(1f, 0.85f, 0.2f), 2.3f);
    }

    public void ActivateFury(float duration = 20f)
    {
        furyTimer = Mathf.Max(furyTimer, duration);
        SoundManager.Instance?.PlayObjectiveComplete();
        GameManager.Instance?.ShowCombatCallout("¡MODO FURIA (+50% DAÑO)!", $"DURANTE {duration:0} SEGUNDOS", new Color(1f, 0.30f, 0.18f), 2.3f);
    }

    public void ActivateAdrenaline(float duration = 15f)
    {
        adrenalineTimer = Mathf.Max(adrenalineTimer, duration);
        SoundManager.Instance?.PlayMedkit();
        GameManager.Instance?.ShowCombatCallout("¡ADRENALINA ACTIVA!", $"+25% VELOCIDAD Y REGENERACIÓN ({duration:0}s)", new Color(0.22f, 0.92f, 0.65f), 2.3f);
    }

    public bool BuyShieldPerk()
    {
        if (shieldPerkLevel >= 2 && currentShield >= maxShield) return false;
        if (shieldPerkLevel < 2)
        {
            shieldPerkLevel++;
            maxShield = shieldPerkLevel * 50f;
        }
        currentShield = maxShield;
        return true;
    }

    public bool BuyDamagePerk()
    {
        if (damagePerkLevel >= 2) return false;
        damagePerkLevel++;
        return true;
    }

    public bool BuyMobilityPerk()
    {
        if (mobilityPerkLevel >= 2) return false;
        mobilityPerkLevel++;
        return true;
    }

    public bool BuyFastHandsPerk()
    {
        if (fastHandsPerkLevel >= 2) return false;
        fastHandsPerkLevel++;
        return true;
    }

    public string GetActiveBuffsText()
    {
        string txt = "";
        if (doubleCoinsTimer > 0f) txt += $"[x2 MONEDAS {doubleCoinsTimer:0}s] ";
        if (furyTimer > 0f) txt += $"[FURIA {furyTimer:0}s] ";
        if (adrenalineTimer > 0f) txt += $"[ADRENALINA {adrenalineTimer:0}s] ";
        if (currentKillstreak >= 3) txt += $"[RACHA x{currentKillstreak}]";
        return txt.Trim();
    }
}
