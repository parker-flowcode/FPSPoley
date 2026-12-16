using UnityEngine;

/// <summary>
/// Expositor de arma en la Armería del Refugio.
/// Permite comprar con monedas del baúl (o equipar si ya la tienes) pulsando E.
/// </summary>
public class WeaponShopStand : MonoBehaviour
{
    [Header("Producto")]
    public string weaponId = "Uzi";
    public string weaponName = "Uzi";
    public int coinCost = 5;
    public int requiredKills = 0;

    [Header("Exhibición Visual")]
    public Transform displayModel;
    public float rotateSpeed = 40f;

    void Update()
    {
        if (displayModel != null)
            displayModel.Rotate(Vector3.up * rotateSpeed * Time.deltaTime, Space.World);
    }

    public string GetPrompt(WeaponManager wm)
    {
        if (wm != null && wm.HasWeapon(weaponId))
            return $"Pulsa E: Equipar {weaponName}";

        if (requiredKills > 0)
            return $"Pulsa E: Comprar {weaponName} ({coinCost} monedas | {requiredKills} bajas)";

        return $"Pulsa E: Comprar {weaponName} ({coinCost} monedas en Base)";
    }

    public void Interact(WeaponManager wm)
    {
        if (wm == null || GameManager.Instance == null) return;

        if (wm.HasWeapon(weaponId))
        {
            wm.EquipById(weaponId);
            SoundManager.Instance?.PlayWeaponSwitch();
            GameManager.Instance.ShowMessage($"Equipada: {weaponName}", 1.5f);
            return;
        }

        if (GameManager.Instance.kills < requiredKills)
        {
            GameManager.Instance.ShowMessage($"Necesitas {requiredKills} eliminaciones (tienes {GameManager.Instance.kills})", 2f);
            return;
        }

        if (!wm.HasWeaponSlot(weaponId))
        {
            GameManager.Instance.ShowMessage($"Arma no disponible en el arsenal: {weaponName}", 2f);
            return;
        }

        if (GameManager.Instance.SpendDepositedCoins(coinCost))
        {
            if (wm.UnlockAndEquip(weaponId))
            {
                SoundManager.Instance?.PlayBuyWeapon();
                GameManager.Instance.ShowMessage($"¡Comprada y equipada: {weaponName}!", 2.2f);
            }
        }
        else
        {
            GameManager.Instance.ShowMessage($"Necesitas {coinCost} monedas en Base (tienes {GameManager.Instance.depositedCoins})", 2f);
        }
    }
}
