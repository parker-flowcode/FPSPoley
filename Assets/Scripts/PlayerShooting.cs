using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controla el arma del jugador: disparo (proyectil o raycast), cadencia,
/// munición/recarga manual con R, animación de recarga, retroceso y compensación en movimiento.
/// </summary>
[DefaultExecutionOrder(100)]
public class PlayerShooting : MonoBehaviour
{
    [Header("Arma Actual")]
    public string weaponName = "M1911";
    public bool useProjectiles = true;
    public bool automatic = false;
    public float fireRate = 0.2f;

    [Header("Daño, Alcance y Dispersión")]
    public float range = 60f;
    public float damage = 25f;
    public int pelletsPerShot = 1;
    public float spreadAngle = 0f;

    [Header("Munición y Recarga (Tecla R)")]
    public bool useAmmo = true;
    public bool autoReloadOnEmpty = false;
    public int magazineSize = 12;
    public float reloadTime = 1.3f;
    private int currentAmmo;
    private bool isReloading = false;

    [Header("Proyectil")]
    public GameObject bulletPrefab;
    public Transform firePoint;
    public float bulletSpeed = 80f;

    [Header("Arma 3D, Retroceso y Animación de Recarga")]
    public Transform weaponTransform;
    public float recoilKickback = 0.06f;
    public float recoilUpAngle = 4f;
    public float recoilReturnSpeed = 12f;
    public float reloadDropDistance = 0.07f;
    public float reloadTiltAngle = 22f;

    [Header("Feedback Visual y Audio")]
    public ParticleSystem muzzleFlash;
    public Light muzzleLight;
    public float muzzleLightDuration = 0.05f;
    public GameObject impactEffectPrefab;
    public float impactLifetime = 1.5f;
    public AudioSource audioSource;
    public AudioClip shootSound;
    public AudioClip reloadSound;
    public AudioClip emptyClickSound;

    private float nextFireTime = 0f;
    private Vector3 weaponInitialLocalPos;
    private Quaternion weaponInitialLocalRot = Quaternion.identity;
    private bool weaponPoseCached = false;
    private Coroutine muzzleLightCoroutine;
    private Coroutine reloadCoroutine;
    private CharacterController playerController;

    public int CurrentAmmo => currentAmmo;
    public bool IsReloading => isReloading;

    private void CacheWeaponPose()
    {
        if (!weaponPoseCached && weaponTransform != null)
        {
            weaponInitialLocalPos = weaponTransform.localPosition;
            weaponInitialLocalRot = weaponTransform.localRotation;
            weaponPoseCached = true;
        }
    }

    void Awake()
    {
        CacheWeaponPose();
    }

    public void ApplyWeaponStats(
        string newName,
        bool newAutomatic,
        float newFireRate,
        float newDamage,
        float newRange,
        int newMagSize,
        int savedAmmo,
        float newReloadTime,
        int newPellets,
        float newSpread,
        float newBulletSpeed,
        GameObject newBulletPrefab,
        Transform newFirePoint)
    {
        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }
        isReloading = false;

        CacheWeaponPose();
        if (weaponPoseCached && weaponTransform != null)
        {
            weaponTransform.localPosition = weaponInitialLocalPos;
            weaponTransform.localRotation = weaponInitialLocalRot;
        }

        weaponName = newName;
        automatic = newAutomatic;
        fireRate = newFireRate;
        damage = newDamage;
        range = newRange;
        magazineSize = newMagSize;
        currentAmmo = savedAmmo >= 0 ? Mathf.Clamp(savedAmmo, 0, newMagSize) : newMagSize;
        reloadTime = newReloadTime;
        pelletsPerShot = Mathf.Max(1, newPellets);
        spreadAngle = Mathf.Max(0f, newSpread);
        bulletSpeed = newBulletSpeed;

        if (newBulletPrefab != null)
            bulletPrefab = newBulletPrefab;
        if (newFirePoint != null)
            firePoint = newFirePoint;

        UpdateAmmoUI();
    }

    void Start()
    {
        currentAmmo = magazineSize;
        playerController = GetComponentInParent<CharacterController>();
        CacheWeaponPose();

        if (muzzleLight != null)
            muzzleLight.enabled = false;

        UpdateAmmoUI();
    }

    void LateUpdate()
    {
        if (!isReloading)
            RecoverRecoil();

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            return;

        if (isReloading)
            return;

        // Recarga manual con R
        if (useAmmo && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && currentAmmo < magazineSize)
        {
            reloadCoroutine = StartCoroutine(ReloadRoutine());
            return;
        }

        bool firePressed = Mouse.current != null && (automatic
            ? Mouse.current.leftButton.isPressed
            : Mouse.current.leftButton.wasPressedThisFrame);

        if (firePressed && Time.time >= nextFireTime)
        {
            if (useAmmo && currentAmmo <= 0)
            {
                if (autoReloadOnEmpty)
                {
                    reloadCoroutine = StartCoroutine(ReloadRoutine());
                }
                else
                {
                    if (emptyClickSound != null && audioSource != null)
                        audioSource.PlayOneShot(emptyClickSound);
                    if (GameManager.Instance != null)
                        GameManager.Instance.ShowMessage("Sin balas - Pulsa R para recargar", 1.2f);
                }
                return;
            }

            nextFireTime = Time.time + fireRate;
            Fire();
        }
    }

    private void Fire()
    {
        if (useAmmo)
        {
            currentAmmo--;
            UpdateAmmoUI();
        }

        PlayWeaponFeedback();

        if (useProjectiles)
            DispararProyectil();
        else
            DispararRaycast();

        if (useAmmo && currentAmmo <= 0)
        {
            if (autoReloadOnEmpty)
                StartCoroutine(ReloadRoutine());
            else if (GameManager.Instance != null)
                GameManager.Instance.ShowMessage("Cargador vacío - Pulsa R para recargar", 1.8f);
        }
    }

    private void UpdateAmmoUI()
    {
        if (GameManager.Instance != null && useAmmo)
            GameManager.Instance.UpdateAmmoHUD(weaponName, currentAmmo, magazineSize, isReloading);
    }

    private void PlayWeaponFeedback()
    {
        if (muzzleFlash != null)
            muzzleFlash.Play();

        if (muzzleLight != null)
        {
            if (muzzleLightCoroutine != null)
                StopCoroutine(muzzleLightCoroutine);
            muzzleLightCoroutine = StartCoroutine(FlashMuzzleLight());
        }

        if (weaponTransform != null)
        {
            weaponTransform.localPosition = weaponInitialLocalPos - Vector3.forward * recoilKickback;
            weaponTransform.localRotation = weaponInitialLocalRot * Quaternion.Euler(-recoilUpAngle, 0f, 0f);
        }

        if (shootSound != null)
        {
            if (audioSource != null)
                audioSource.PlayOneShot(shootSound);
            else
                AudioSource.PlayClipAtPoint(shootSound, transform.position);
        }
    }

    private void RecoverRecoil()
    {
        if (weaponTransform == null) return;

        weaponTransform.localPosition = Vector3.Lerp(
            weaponTransform.localPosition,
            weaponInitialLocalPos,
            Time.deltaTime * recoilReturnSpeed
        );

        weaponTransform.localRotation = Quaternion.Slerp(
            weaponTransform.localRotation,
            weaponInitialLocalRot,
            Time.deltaTime * recoilReturnSpeed
        );
    }

    private IEnumerator FlashMuzzleLight()
    {
        muzzleLight.enabled = true;
        yield return new WaitForSeconds(muzzleLightDuration);
        muzzleLight.enabled = false;
    }

    private IEnumerator ReloadRoutine()
    {
        isReloading = true;
        UpdateAmmoUI();

        if (reloadSound != null && audioSource != null)
            audioSource.PlayOneShot(reloadSound);

        float safeDrop = Mathf.Min(reloadDropDistance, 0.08f);
        float safeTilt = Mathf.Min(reloadTiltAngle, 25f);
        Vector3 loweredPos = weaponInitialLocalPos + new Vector3(0f, -safeDrop, -0.03f);
        Quaternion tiltedRot = weaponInitialLocalRot * Quaternion.Euler(safeTilt, 0f, -18f);

        float halfTime = reloadTime * 0.35f;
        float holdTime = reloadTime * 0.30f;

        // 1. Bajar e inclinar el arma
        float elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / halfTime);
            if (weaponTransform != null)
            {
                weaponTransform.localPosition = Vector3.Lerp(weaponInitialLocalPos, loweredPos, t);
                weaponTransform.localRotation = Quaternion.Slerp(weaponInitialLocalRot, tiltedRot, t);
            }
            yield return null;
        }

        // 2. Pausa simulando cambio de cargador
        yield return new WaitForSeconds(holdTime);

        // 3. Subir el arma de nuevo
        elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / halfTime);
            if (weaponTransform != null)
            {
                weaponTransform.localPosition = Vector3.Lerp(loweredPos, weaponInitialLocalPos, t);
                weaponTransform.localRotation = Quaternion.Slerp(tiltedRot, weaponInitialLocalRot, t);
            }
            yield return null;
        }

        CacheWeaponPose();
        if (weaponPoseCached && weaponTransform != null)
        {
            weaponTransform.localPosition = weaponInitialLocalPos;
            weaponTransform.localRotation = weaponInitialLocalRot;
        }

        currentAmmo = magazineSize;
        isReloading = false;
        UpdateAmmoUI();
    }

    private void DispararRaycast()
    {
        if (Camera.main == null) return;

        Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        Debug.DrawRay(ray.origin, ray.direction * range, Color.yellow, 0.25f);

        if (Physics.Raycast(ray, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (impactEffectPrefab != null)
            {
                GameObject impact = Instantiate(
                    impactEffectPrefab,
                    hit.point,
                    Quaternion.LookRotation(hit.normal)
                );
                Destroy(impact, impactLifetime);
            }

            EnemyHealth enemigo = hit.transform.GetComponentInParent<EnemyHealth>();
            if (enemigo != null)
            {
                enemigo.RecibirDaño(damage);
            }
        }
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null) return;

        Vector3 playerVel = playerController != null ? playerController.velocity : Vector3.zero;
        Vector3 spawnPos = firePoint.position + playerVel * Time.deltaTime;

        Vector3 shootDir = firePoint.forward;
        if (Camera.main != null)
        {
            Ray aimRay = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            Vector3 targetPoint = aimRay.GetPoint(range);

            RaycastHit[] hits = Physics.RaycastAll(aimRay, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(transform.root))
                    continue;

                targetPoint = hit.point;
                break;
            }

            shootDir = (targetPoint - spawnPos).normalized;
        }

        int count = Mathf.Max(1, pelletsPerShot);
        for (int i = 0; i < count; i++)
        {
            Vector3 pelletDir = shootDir;
            if (spreadAngle > 0.01f)
            {
                float spreadX = Random.Range(-spreadAngle, spreadAngle);
                float spreadY = Random.Range(-spreadAngle, spreadAngle);
                pelletDir = (Quaternion.Euler(spreadX, spreadY, 0f) * shootDir).normalized;
            }

            Quaternion shootRot = Quaternion.LookRotation(pelletDir);
            GameObject currentBullet = Instantiate(bulletPrefab, spawnPos + pelletDir * 0.1f, shootRot);

            Collider[] playerCols = transform.root.GetComponentsInChildren<Collider>();
            Collider bulletCol = currentBullet.GetComponent<Collider>();
            if (bulletCol != null)
            {
                foreach (Collider col in playerCols)
                {
                    if (!col.isTrigger)
                        Physics.IgnoreCollision(col, bulletCol);
                }
            }

            Bullet bulletScript = currentBullet.GetComponent<Bullet>();
            if (bulletScript != null)
            {
                bulletScript.damage = damage;
                bulletScript.targetTag = "Enemy";
            }

            Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.linearVelocity = pelletDir * bulletSpeed + playerVel;
            }
        }
    }
}
