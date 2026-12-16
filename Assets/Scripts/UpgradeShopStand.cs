using UnityEngine;

/// <summary>
/// Mesa de Mejoras Permanentes (Perks) en el Refugio:
/// Escudo Antibalas, Munición Perforante, Botas Tácticas y Manos Ágiles.
/// </summary>
public class UpgradeShopStand : MonoBehaviour
{
    public enum PerkType
    {
        EscudoAntibalas,
        MunicionPerforante,
        BotasTacticas,
        ManosAgiles
    }

    public PerkType perkType = PerkType.EscudoAntibalas;
    public int baseCost = 8;
    public Transform displayModel;
    public float rotateSpeed = 48f;

    void Update()
    {
        if (displayModel != null)
            displayModel.Rotate(Vector3.up * rotateSpeed * Time.deltaTime, Space.World);
    }

    public string GetPrompt()
    {
        PlayerUpgrades upg = PlayerUpgrades.Instance;
        int level = GetCurrentLevel(upg);
        int cost = GetCost(level);

        if (perkType == PerkType.EscudoAntibalas && level >= 2)
        {
            if (upg != null && upg.currentShield >= upg.maxShield)
                return "Escudo Antibalas al MÁXIMO (100/100)";
            return $"Pulsa E: Recargar Escudo 100% ({GetShieldRefillCost()} monedas)";
        }

        if (level >= 2)
            return $"{GetPerkName()} al MÁXIMO (Nv.2)";

        return $"Pulsa E: {GetPerkName()} Nv.{level + 1} ({cost} monedas en Base)";
    }

    public void Interact()
    {
        GameManager gm = GameManager.Instance;
        PlayerUpgrades upg = PlayerUpgrades.Instance;
        if (gm == null || upg == null) return;

        int level = GetCurrentLevel(upg);
        int cost = (perkType == PerkType.EscudoAntibalas && level >= 2) ? GetShieldRefillCost() : GetCost(level);

        if (perkType == PerkType.EscudoAntibalas && level >= 2 && upg.currentShield >= upg.maxShield)
        {
            gm.ShowMessage("Tu escudo ya está al máximo", 1.5f);
            return;
        }
        if (perkType != PerkType.EscudoAntibalas && level >= 2)
        {
            gm.ShowMessage($"{GetPerkName()} ya está al nivel máximo", 1.5f);
            return;
        }

        if (gm.depositedCoins < cost)
        {
            gm.ShowMessage($"Necesitas {cost} monedas en Base (tienes {gm.depositedCoins})", 2f);
            return;
        }

        bool ok = false;
        switch (perkType)
        {
            case PerkType.EscudoAntibalas: ok = upg.BuyShieldPerk(); break;
            case PerkType.MunicionPerforante: ok = upg.BuyDamagePerk(); break;
            case PerkType.BotasTacticas: ok = upg.BuyMobilityPerk(); break;
            case PerkType.ManosAgiles:
                ok = upg.BuyFastHandsPerk();
                if (ok) FindFirstObjectByType<WeaponManager>()?.RefreshCurrentWeaponStats();
                break;
        }

        if (ok && gm.SpendDepositedCoins(cost))
        {
            SoundManager.Instance?.PlayBuyWeapon();
            gm.ShowCombatCallout($"¡MEJORA: {GetPerkName().ToUpperInvariant()}!", GetBenefitDescription(GetCurrentLevel(upg)), new Color(0.28f, 0.78f, 1f), 2.3f);
        }
    }

    private int GetCurrentLevel(PlayerUpgrades upg)
    {
        if (upg == null) return 0;
        switch (perkType)
        {
            case PerkType.EscudoAntibalas: return upg.shieldPerkLevel;
            case PerkType.MunicionPerforante: return upg.damagePerkLevel;
            case PerkType.BotasTacticas: return upg.mobilityPerkLevel;
            case PerkType.ManosAgiles: return upg.fastHandsPerkLevel;
            default: return 0;
        }
    }

    private int GetShieldRefillCost() => Mathf.Max(3, baseCost / 2);

    private int GetCost(int currentLevel) => baseCost + currentLevel * 6;

    private string GetPerkName()
    {
        switch (perkType)
        {
            case PerkType.EscudoAntibalas: return "Chaleco Antibalas";
            case PerkType.MunicionPerforante: return "Munición Perforante";
            case PerkType.BotasTacticas: return "Botas Tácticas";
            case PerkType.ManosAgiles: return "Manos Ágiles";
            default: return "Mejora";
        }
    }

    private string GetBenefitDescription(int newLevel)
    {
        switch (perkType)
        {
            case PerkType.EscudoAntibalas: return $"ESCUDO AZUL MAX: {newLevel * 50} (ABSORBE DAÑO Y SANGRADO)";
            case PerkType.MunicionPerforante: return $"+{newLevel * 20}% DAÑO EN TODAS LAS ARMAS";
            case PerkType.BotasTacticas: return $"+{newLevel * 14}% VELOCIDAD DE CARRERA Y SALTO";
            case PerkType.ManosAgiles: return $"RECARGA -{newLevel * 22}% Y CARGADOR +{newLevel * 30}%";
            default: return "";
        }
    }
}
