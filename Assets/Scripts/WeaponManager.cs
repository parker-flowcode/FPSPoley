using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Gestiona el arsenal del jugador: armas desbloqueadas, cambio con teclas 1-5 o rueda del ratón,
/// y conexión con PlayerShooting.
/// </summary>
public class WeaponManager : MonoBehaviour
{
    [Serializable]
    public class WeaponSlot
    {
        public string weaponId = "M1911";
        public string displayName = "M1911";
        public bool unlocked = false;

        [Header("Objetos en cámara")]
        public GameObject modelObject;
        public Transform firePoint;
        public GameObject bulletPrefab;

        [Header("Estadísticas")]
        public bool automatic = false;
        public float fireRate = 0.2f;
        public float damage = 25f;
        public float range = 60f;
        public int magazineSize = 12;
        public float reloadTime = 1.2f;
        public int pelletsPerShot = 1;
        public float spreadAngle = 0f;
        public float bulletSpeed = 80f;

        [Header("Mira / Apuntado ADS (Clic Derecho)")]
        public bool canZoom = true;
        public bool useScopeOverlay = false;
        public float zoomFov = 48f;
        public float aimSensitivityMultiplier = 0.65f;
        public bool isSniper = false;

        [HideInInspector] public int savedAmmo = -1;
    }

    public PlayerShooting playerShooting;
    public List<WeaponSlot> weapons = new List<WeaponSlot>();

    private int currentIndex = -1;
    private PlayerKnife playerKnife;
    private PlayerHealth playerHealth;
    private PlayerGrenade playerGrenade;

    public int CurrentIndex => currentIndex;

    void Start()
    {
        if (playerShooting == null)
            playerShooting = GetComponent<PlayerShooting>();
        playerKnife = GetComponent<PlayerKnife>();
        playerHealth = GetComponent<PlayerHealth>();
        playerGrenade = GetComponent<PlayerGrenade>();

        // Asegurar que la primera arma esté desbloqueada
        if (weapons.Count > 0)
        {
            weapons[0].unlocked = true;
            EquipIndex(0);
        }
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsBandaging))
            return;

        if (playerGrenade != null && playerGrenade.IsThrowing)
            return;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.digit1Key.wasPressedThisFrame) TryEquipIndex(0);
            if (Keyboard.current.digit2Key.wasPressedThisFrame) TryEquipIndex(1);
            if (Keyboard.current.digit3Key.wasPressedThisFrame) TryEquipIndex(2);
            if (Keyboard.current.digit4Key.wasPressedThisFrame) TryEquipIndex(3);
            if (Keyboard.current.digit5Key.wasPressedThisFrame) TryEquipIndex(4);
            if (Keyboard.current.digit6Key.wasPressedThisFrame) TryEquipIndex(5);
            if (Keyboard.current.digit7Key.wasPressedThisFrame) TryEquipIndex(6);
            if (Keyboard.current.digit8Key.wasPressedThisFrame) TryEquipIndex(7);
        }

        if (Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (scroll > 0.1f) SwitchRelative(1);
            else if (scroll < -0.1f) SwitchRelative(-1);
        }
    }

    public bool HasWeaponSlot(string weaponId)
    {
        return weapons.Exists(w => w.weaponId == weaponId);
    }

    public bool HasWeapon(string weaponId)
    {
        WeaponSlot slot = weapons.Find(w => w.weaponId == weaponId);
        return slot != null && slot.unlocked;
    }

    public bool UnlockAndEquip(string weaponId)
    {
        int idx = weapons.FindIndex(w => w.weaponId == weaponId);
        if (idx < 0) return false;

        weapons[idx].unlocked = true;
        weapons[idx].savedAmmo = -1; // Cargador lleno con bonificador de Manos Ágiles
        EquipIndex(idx);
        return true;
    }

    public void RefreshCurrentWeaponStats()
    {
        if (currentIndex >= 0 && currentIndex < weapons.Count)
        {
            weapons[currentIndex].savedAmmo = -1;
            EquipIndex(currentIndex);
        }
    }

    public void EquipById(string weaponId)
    {
        int idx = weapons.FindIndex(w => w.weaponId == weaponId);
        if (idx >= 0) TryEquipIndex(idx);
    }

    public bool RefillAllWeaponsAmmo()
    {
        bool refilledAny = false;
        float magMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.MagSizeMultiplier : 1f;
        for (int i = 0; i < weapons.Count; i++)
        {
            if (!weapons[i].unlocked) continue;
            if (i == currentIndex && playerShooting != null)
            {
                if (playerShooting.RefillCurrentMagazine())
                    refilledAny = true;
            }
            else
            {
                int effectiveMag = Mathf.Max(1, Mathf.RoundToInt(weapons[i].magazineSize * magMult));
                if (weapons[i].savedAmmo >= 0 && weapons[i].savedAmmo < effectiveMag)
                {
                    weapons[i].savedAmmo = effectiveMag;
                    refilledAny = true;
                }
            }
        }
        return refilledAny;
    }

    private void TryEquipIndex(int index)
    {
        if (index < 0 || index >= weapons.Count) return;
        if (!weapons[index].unlocked)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.ShowMessage($"{weapons[index].displayName} bloqueada - Cómprala en la Armería", 1.5f);
            return;
        }
        if (index == currentIndex)
        {
            if (playerKnife != null && playerKnife.IsBlockingFirearm)
                playerKnife.HolsterKnife();
            return;
        }
        EquipIndex(index);
    }

    private void SwitchRelative(int delta)
    {
        if (weapons.Count <= 1 || currentIndex < 0) return;

        for (int step = 1; step <= weapons.Count; step++)
        {
            int next = (currentIndex + delta * step + weapons.Count * 10) % weapons.Count;
            if (weapons[next].unlocked)
            {
                if (next != currentIndex)
                    EquipIndex(next);
                return;
            }
        }
    }

    private void EquipIndex(int index)
    {
        if (playerKnife != null && playerKnife.IsBlockingFirearm)
            playerKnife.HolsterKnife();

        if (currentIndex >= 0 && currentIndex < weapons.Count && playerShooting != null)
        {
            weapons[currentIndex].savedAmmo = playerShooting.CurrentAmmo;
        }

        currentIndex = index;

        for (int i = 0; i < weapons.Count; i++)
        {
            if (weapons[i].modelObject != null)
                weapons[i].modelObject.SetActive(i == currentIndex);
        }

        WeaponSlot active = weapons[currentIndex];
        if (playerShooting != null)
        {
            // Resolver parámetros ADS / francotirador de forma segura incluso en escenas previas
            string idLower = (active.weaponId ?? active.displayName ?? "").ToLowerInvariant();
            bool isSniperWeapon = active.isSniper || idLower.Contains("m107") || idLower.Contains("sniper");
            bool scopeOverlay = active.useScopeOverlay || isSniperWeapon;
            float resolvedAimFov = isSniperWeapon
                ? 18f
                : (idLower.Contains("ak") ? 40f : (idLower.Contains("uzi") ? 46f : (idLower.Contains("bennelli") || idLower.Contains("m4") ? 50f : 47f)));
            float resolvedAimSens = isSniperWeapon
                ? 0.22f
                : (idLower.Contains("ak") ? 0.55f : 0.65f);

            float magMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.MagSizeMultiplier : 1f;
            float reloadMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.ReloadTimeMultiplier : 1f;
            int effectiveMag = Mathf.Max(1, Mathf.RoundToInt(active.magazineSize * magMult));
            float effectiveReload = Mathf.Max(0.45f, active.reloadTime * reloadMult);

            playerShooting.ApplyWeaponStats(
                active.displayName,
                active.automatic,
                active.fireRate,
                active.damage,
                active.range,
                effectiveMag,
                active.savedAmmo,
                effectiveReload,
                active.pelletsPerShot,
                active.spreadAngle,
                active.bulletSpeed,
                active.bulletPrefab,
                active.firePoint,
                newCanZoom: true,
                newZoomFov: resolvedAimFov,
                newUseScopeOverlay: scopeOverlay,
                newAimSensitivityMult: resolvedAimSens,
                newIsSniper: isSniperWeapon
            );
        }
    }
}
