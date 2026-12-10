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

        [Header("Mira / Zoom (Francotirador)")]
        public bool canZoom = false;
        public float zoomFov = 18f;

        [HideInInspector] public int savedAmmo = -1;
    }

    public PlayerShooting playerShooting;
    public List<WeaponSlot> weapons = new List<WeaponSlot>();

    private int currentIndex = -1;

    void Start()
    {
        if (playerShooting == null)
            playerShooting = GetComponent<PlayerShooting>();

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

        if (Keyboard.current != null)
        {
            if (Keyboard.current.digit1Key.wasPressedThisFrame) TryEquipIndex(0);
            if (Keyboard.current.digit2Key.wasPressedThisFrame) TryEquipIndex(1);
            if (Keyboard.current.digit3Key.wasPressedThisFrame) TryEquipIndex(2);
            if (Keyboard.current.digit4Key.wasPressedThisFrame) TryEquipIndex(3);
            if (Keyboard.current.digit5Key.wasPressedThisFrame) TryEquipIndex(4);
        }

        if (Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (scroll > 0.1f) SwitchRelative(1);
            else if (scroll < -0.1f) SwitchRelative(-1);
        }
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
        weapons[idx].savedAmmo = weapons[idx].magazineSize;
        EquipIndex(idx);
        return true;
    }

    public void EquipById(string weaponId)
    {
        int idx = weapons.FindIndex(w => w.weaponId == weaponId);
        if (idx >= 0) TryEquipIndex(idx);
    }

    public bool RefillAllWeaponsAmmo()
    {
        bool refilledAny = false;
        for (int i = 0; i < weapons.Count; i++)
        {
            if (!weapons[i].unlocked) continue;
            if (i == currentIndex && playerShooting != null)
            {
                if (playerShooting.RefillCurrentMagazine())
                    refilledAny = true;
            }
            else if (weapons[i].savedAmmo >= 0 && weapons[i].savedAmmo < weapons[i].magazineSize)
            {
                weapons[i].savedAmmo = weapons[i].magazineSize;
                refilledAny = true;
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
        if (index == currentIndex) return;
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
            playerShooting.ApplyWeaponStats(
                active.displayName,
                active.automatic,
                active.fireRate,
                active.damage,
                active.range,
                active.magazineSize,
                active.savedAmmo,
                active.reloadTime,
                active.pelletsPerShot,
                active.spreadAngle,
                active.bulletSpeed,
                active.bulletPrefab,
                active.firePoint,
                active.canZoom,
                active.zoomFov
            );
        }
    }
}
