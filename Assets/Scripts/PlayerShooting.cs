using System.Collections;
using Unity.Cinemachine;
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
    public bool autoReloadOnEmpty = true;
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

    [Header("Apuntado ADS y Mira Telescópica (Clic Derecho)")]
    public bool canZoom = true;
    public bool useScopeOverlay = false;
    public float zoomFov = 48f;
    public float zoomLerpSpeed = 12f;
    [Range(0.1f, 1f)] public float aimSensitivityMultiplier = 0.65f;
    public Vector3 adsTargetLocalPos = new Vector3(0f, -0.16f, 0.42f);
    public bool isSniperWeapon = false;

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
    private float fireBufferTimer = 0f;
    private float resumeFireBlockUntil = 0f;
    private bool wasGameplayActive = false;
    private Vector3 weaponInitialLocalPos;
    private Quaternion weaponInitialLocalRot = Quaternion.identity;
    private bool weaponPoseCached = false;
    private Coroutine muzzleLightCoroutine;
    private Coroutine reloadCoroutine;
    private CharacterController playerController;
    private PlayerController playerMovement;
    private PlayerGrenade playerGrenade;
    private PlayerKnife playerKnife;
    private PlayerHealth playerHealth;
    private CinemachineCamera cinemachineCam;
    private CinemachineInputAxisController[] axisControllers;
    private float[][] baseAxisGains;
#if ENABLE_LEGACY_INPUT_MANAGER
    private float[][] baseAxisLegacyGains;
#endif
    private float normalFov = 60f;
    private bool isZooming = false;
    private float adsBlend = 0f;
    private float currentSensitivityMult = 1f;

    // Composición unificada de animaciones en primera persona (sway, bob, sprint, desenfunde, retroceso)
    private Vector3 recoilPosOffset = Vector3.zero;
    private Vector3 recoilEulerOffset = Vector3.zero;
    private Vector3 swayPosOffset = Vector3.zero;
    private Vector3 swayEulerOffset = Vector3.zero;
    private float walkBobPhase = 0f;
    private float sprintBlend = 0f;
    private float equipAnimProgress = 1f;
    private float reloadPosWeight = 0f;
    private bool hasEquippedOnce = false;

    public int CurrentAmmo => currentAmmo;
    public bool IsReloading => isReloading;
    public bool IsZooming => isZooming;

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
        Transform newFirePoint,
        bool newCanZoom = true,
        float newZoomFov = 48f,
        bool newUseScopeOverlay = false,
        float newAimSensitivityMult = 0.65f,
        bool newIsSniper = false)
    {
        SetZoomState(false, immediateFov: true);

        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }
        if (muzzleLightCoroutine != null)
        {
            StopCoroutine(muzzleLightCoroutine);
            muzzleLightCoroutine = null;
        }
        if (muzzleLight != null)
            muzzleLight.enabled = false;
        isReloading = false;
        reloadPosWeight = 0f;

        CacheWeaponPose();
        recoilPosOffset = Vector3.zero;
        recoilEulerOffset = Vector3.zero;
        equipAnimProgress = hasEquippedOnce ? 0f : 1f;
        if (hasEquippedOnce)
            SoundManager.Instance?.PlayWeaponSwitch();
        hasEquippedOnce = true;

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
        canZoom = newCanZoom;
        zoomFov = newZoomFov;
        useScopeOverlay = newUseScopeOverlay;
        aimSensitivityMultiplier = Mathf.Clamp(newAimSensitivityMult, 0.12f, 1f);
        isSniperWeapon = newIsSniper;

        // Posición ADS centrada exacta (X = 0) según la altura de mira de cada arma para que NUNCA se ponga de lado
        string lower = (newName ?? "").ToLowerInvariant();
        if (lower.Contains("m1911"))
            adsTargetLocalPos = new Vector3(0f, -0.145f, 0.40f);
        else if (lower.Contains("uzi"))
            adsTargetLocalPos = new Vector3(0f, -0.165f, 0.40f);
        else if (lower.Contains("bennelli") || lower.Contains("m4") || lower.Contains("escopeta"))
            adsTargetLocalPos = new Vector3(0f, -0.140f, 0.42f);
        else if (lower.Contains("ak"))
            adsTargetLocalPos = new Vector3(0f, -0.145f, 0.40f);
        else
            adsTargetLocalPos = new Vector3(0f, -0.150f, 0.40f);

        if (newBulletPrefab != null)
            bulletPrefab = newBulletPrefab;
        if (newFirePoint != null)
            firePoint = newFirePoint;

        UpdateAmmoUI();
    }

    public bool RefillCurrentMagazine()
    {
        if (currentAmmo >= magazineSize && !isReloading)
            return false;

        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }

        isReloading = false;
        currentAmmo = magazineSize;
        if (weaponPoseCached && weaponTransform != null)
        {
            weaponTransform.localPosition = weaponInitialLocalPos;
            weaponTransform.localRotation = weaponInitialLocalRot;
        }

        UpdateAmmoUI();
        return true;
    }

    public void ResetStateOnDeath()
    {
        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }
        if (muzzleLightCoroutine != null)
        {
            StopCoroutine(muzzleLightCoroutine);
            muzzleLightCoroutine = null;
        }
        if (muzzleLight != null)
            muzzleLight.enabled = false;
        isReloading = false;
        reloadPosWeight = 0f;
        fireBufferTimer = 0f;
        recoilPosOffset = Vector3.zero;
        recoilEulerOffset = Vector3.zero;
        SetZoomState(false, immediateFov: true);
        if (weaponPoseCached && weaponTransform != null)
        {
            weaponTransform.localPosition = weaponInitialLocalPos;
            weaponTransform.localRotation = weaponInitialLocalRot;
        }
        UpdateAmmoUI();
    }

    void Start()
    {
        currentAmmo = magazineSize;
        playerController = GetComponentInParent<CharacterController>();
        playerMovement = GetComponentInParent<PlayerController>();
        playerGrenade = GetComponentInParent<PlayerGrenade>();
        playerKnife = GetComponentInParent<PlayerKnife>();
        playerHealth = GetComponentInParent<PlayerHealth>();
        cinemachineCam = FindAnyObjectByType<CinemachineCamera>();
        if (cinemachineCam != null)
            normalFov = cinemachineCam.Lens.FieldOfView;
        else if (Camera.main != null)
            normalFov = Camera.main.fieldOfView;

        CacheCameraAxisGains();
        CacheWeaponPose();

        if (muzzleLight != null)
            muzzleLight.enabled = false;

        UpdateAmmoUI();
    }

    void LateUpdate()
    {
        bool gameplayActive = GameManager.Instance == null || GameManager.Instance.IsGameplayActive;
        if (!gameplayActive)
        {
            wasGameplayActive = false;
            fireBufferTimer = 0f;
            if (isZooming) SetZoomState(false, immediateFov: true);
            return;
        }

        if (!wasGameplayActive)
        {
            wasGameplayActive = true;
            // Evitar tiro accidental en el mismo clic con el que se pulsa Jugar/Reanudar en el menú
            resumeFireBlockUntil = Time.unscaledTime + 0.12f;
        }

        // Blindaje: nunca permitir quedarse bloqueado en recarga si la corrutina no está activa
        if (isReloading && reloadCoroutine == null)
        {
            isReloading = false;
            reloadPosWeight = 0f;
            UpdateAmmoUI();
        }

        if (playerKnife != null && playerKnife.IsBlockingFirearm)
        {
            if (isZooming) SetZoomState(false, immediateFov: true);
            return;
        }

        if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsBandaging))
        {
            if (isZooming) SetZoomState(false, immediateFov: true);
            return;
        }

        if (playerGrenade != null && playerGrenade.IsThrowing)
        {
            if (isZooming) SetZoomState(false, immediateFov: false);
            UpdateZoomFov();
            UpdateAimSensitivity();
            return;
        }

        UpdateWeaponViewAnimation();

        // Apuntado ADS con clic derecho en TODAS las armas (y mira telescópica circular en el M107)
        bool wantsZoom = canZoom && !isReloading && Mouse.current != null && Mouse.current.rightButton.isPressed;
        if (wantsZoom != isZooming)
        {
            SetZoomState(wantsZoom, immediateFov: false);
            SoundManager.Instance?.PlayScopeToggle(wantsZoom);
        }
        UpdateZoomFov();
        UpdateAimSensitivity();

        if (isReloading)
            return;

        // Recarga manual con R
        if (useAmmo && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && currentAmmo < magazineSize)
        {
            StartReload();
            return;
        }

        if (Time.unscaledTime < resumeFireBlockUntil)
            return;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            fireBufferTimer = 0.12f;
        else
            fireBufferTimer = Mathf.Max(0f, fireBufferTimer - Time.deltaTime);

        bool firePressed = Mouse.current != null && (automatic
            ? Mouse.current.leftButton.isPressed
            : (Mouse.current.leftButton.wasPressedThisFrame || fireBufferTimer > 0f));

        if (firePressed && Time.time >= nextFireTime)
        {
            fireBufferTimer = 0f;

            if (useAmmo && currentAmmo <= 0)
            {
                // Siempre recargar automáticamente al intentar disparar con el cargador vacío
                StartReload();
                return;
            }

            nextFireTime = Time.time + fireRate;
            Fire();
        }
    }

    private void StartReload()
    {
        if (isReloading) return;
        if (reloadCoroutine != null)
            StopCoroutine(reloadCoroutine);
        reloadCoroutine = StartCoroutine(ReloadRoutine());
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
                StartReload();
            else if (GameManager.Instance != null)
                GameManager.Instance.ShowMessage("Cargador vacío - Pulsa R para recargar", 1.8f);
        }
    }

    public void RefreshAmmoHUD()
    {
        UpdateAmmoUI();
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
        else if (firePoint != null)
        {
            SpawnDynamicMuzzleFlash(firePoint.position);
        }

        // Retroceso aditivo escalado según calibre del arma
        float powerMult = 1f;
        string lower = (weaponName ?? "").ToLowerInvariant();
        if (lower.Contains("m107")) powerMult = 2.1f;
        else if (lower.Contains("lanzacohetes") || lower.Contains("launcher") || lower.Contains("rpg")) powerMult = 2.4f;
        else if (lower.Contains("bennelli") || lower.Contains("m4")) powerMult = 1.85f;
        else if (lower.Contains("ak")) powerMult = 1.25f;
        else if (lower.Contains("uzi")) powerMult = 0.72f;

        recoilPosOffset += new Vector3(
            Random.Range(-0.004f, 0.004f) * powerMult,
            0.006f * powerMult,
            -recoilKickback * powerMult
        );
        recoilPosOffset.z = Mathf.Clamp(recoilPosOffset.z, -0.15f, 0.02f);
        recoilEulerOffset += new Vector3(
            -recoilUpAngle * powerMult,
            Random.Range(-0.9f, 0.9f) * powerMult,
            Random.Range(-1.4f, 1.4f) * powerMult
        );
        recoilEulerOffset.x = Mathf.Clamp(recoilEulerOffset.x, -16f, 2f);

        GameManager.Instance?.PulseCrosshair(0.75f * powerMult);

        if (shootSound != null)
        {
            if (audioSource != null)
                audioSource.PlayOneShot(shootSound);
            else
                AudioSource.PlayClipAtPoint(shootSound, transform.position);
        }
        else
        {
            SoundManager.Instance?.PlayWeaponShot(weaponName);
        }
    }

    private void SpawnDynamicMuzzleFlash(Vector3 worldPos)
    {
        GameObject flashObj = new GameObject("MuzzleFlashLight");
        flashObj.transform.position = worldPos;
        Light l = flashObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.72f, 0.25f);
        l.intensity = 7.5f;
        l.range = 6.5f;
        Destroy(flashObj, 0.055f);
    }

    private void UpdateWeaponViewAnimation()
    {
        if (weaponTransform == null) return;
        if (playerGrenade != null && playerGrenade.IsThrowing) return;

        CacheWeaponPose();
        float dt = Time.deltaTime;

        // 1. Recuperación suave del retroceso
        float recSpeed = recoilReturnSpeed;
        recoilPosOffset = Vector3.Lerp(recoilPosOffset, Vector3.zero, dt * recSpeed);
        recoilEulerOffset = Vector3.Lerp(recoilEulerOffset, Vector3.zero, dt * recSpeed);

        // 2. Desenfunde suave al cambiar de arma
        equipAnimProgress = Mathf.MoveTowards(equipAnimProgress, 1f, dt * 4.4f);
        float equipEase = 1f - Mathf.Pow(1f - equipAnimProgress, 3f);
        Vector3 equipPos = new Vector3(0f, -0.16f * (1f - equipEase), -0.06f * (1f - equipEase));
        Vector3 equipEuler = new Vector3(24f * (1f - equipEase), -10f * (1f - equipEase), 0f);

        // 3. Inercia de ratón (Weapon Sway)
        Vector2 mouseDelta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        Vector3 targetSwayPos = new Vector3(
            Mathf.Clamp(-mouseDelta.x * 0.00055f, -0.022f, 0.022f),
            Mathf.Clamp(-mouseDelta.y * 0.00045f, -0.018f, 0.018f),
            0f
        );
        Vector3 targetSwayEuler = new Vector3(
            Mathf.Clamp(mouseDelta.y * 0.09f, -3.5f, 3.5f),
            Mathf.Clamp(-mouseDelta.x * 0.11f, -4.5f, 4.5f),
            Mathf.Clamp(mouseDelta.x * 0.08f, -3.5f, 3.5f)
        );
        if (isZooming)
        {
            targetSwayPos *= 0.2f;
            targetSwayEuler *= 0.2f;
        }
        swayPosOffset = Vector3.Lerp(swayPosOffset, targetSwayPos, dt * 10f);
        swayEulerOffset = Vector3.Lerp(swayEulerOffset, targetSwayEuler, dt * 10f);

        // 4. Respiración en reposo + balanceo de pasos + inclinación de sprint
        float speed = playerMovement != null ? playerMovement.HorizontalSpeed : 0f;
        bool grounded = playerMovement == null || playerMovement.IsGrounded;
        bool sprinting = playerMovement != null && playerMovement.IsSprinting && !isZooming && !isReloading;

        float moveFactor = grounded ? Mathf.Clamp01(speed / 7.5f) : 0f;
        float bobFreq = sprinting ? 13.5f : 9.2f;
        if (moveFactor > 0.05f)
            walkBobPhase += dt * bobFreq * Mathf.Lerp(0.65f, 1.15f, moveFactor);

        float bobAmp = (sprinting ? 0.015f : 0.0085f) * moveFactor * (isZooming ? 0.15f : 1f);
        float idleBreath = Mathf.Sin(Time.time * 2.1f) * 0.0028f * (1f - moveFactor * 0.6f);
        Vector3 bobPos = new Vector3(
            Mathf.Cos(walkBobPhase * 0.5f) * bobAmp,
            Mathf.Abs(Mathf.Sin(walkBobPhase)) * -bobAmp * 1.1f + idleBreath,
            0f
        );
        Vector3 bobEuler = new Vector3(
            Mathf.Sin(walkBobPhase) * 0.9f * moveFactor,
            0f,
            Mathf.Cos(walkBobPhase * 0.5f) * (sprinting ? 2.6f : 1.1f) * moveFactor
        );

        sprintBlend = Mathf.Lerp(sprintBlend, sprinting ? 1f : 0f, dt * 8f);
        Vector3 sprintPos = new Vector3(-0.025f, -0.028f, -0.015f) * sprintBlend;
        Vector3 sprintEuler = new Vector3(8f, -14f, 9f) * sprintBlend;

        // 5. Apuntado ADS centrado exacto (X=0, rotación recta 0°, amortiguando sprint/sway/bob para que NUNCA quede de lado!)
        adsBlend = Mathf.Lerp(adsBlend, (isZooming && !useScopeOverlay) ? 1f : 0f, dt * 13f);
        float hipFactor = 1f - adsBlend;

        // 6. Offset de recarga suave si estamos recargando
        float safeDrop = Mathf.Min(reloadDropDistance, 0.08f);
        float safeTilt = Mathf.Min(reloadTiltAngle, 25f);
        Vector3 reloadPos = new Vector3(0f, -safeDrop, -0.03f) * reloadPosWeight;
        Vector3 reloadEuler = new Vector3(safeTilt, 0f, -18f) * reloadPosWeight;

        Vector3 hipBasePos = weaponInitialLocalPos + (swayPosOffset + bobPos + sprintPos) * hipFactor;
        Vector3 adsBasePos = adsTargetLocalPos + (swayPosOffset + bobPos) * 0.12f;
        Vector3 composedPos = Vector3.Lerp(hipBasePos, adsBasePos, adsBlend) + equipPos + recoilPosOffset * Mathf.Lerp(1f, 0.55f, adsBlend) + reloadPos;

        Vector3 hipEuler = (swayEulerOffset + bobEuler + sprintEuler) * hipFactor;
        Vector3 adsEuler = swayEulerOffset * 0.10f;
        Vector3 composedEuler = Vector3.Lerp(hipEuler, adsEuler, adsBlend) + equipEuler + recoilEulerOffset * Mathf.Lerp(1f, 0.50f, adsBlend) + reloadEuler;

        Quaternion baseRot = Quaternion.Slerp(weaponInitialLocalRot, Quaternion.identity, adsBlend);
        weaponTransform.localPosition = composedPos;
        weaponTransform.localRotation = baseRot * Quaternion.Euler(composedEuler);
    }

    private IEnumerator FlashMuzzleLight()
    {
        muzzleLight.enabled = true;
        yield return new WaitForSeconds(muzzleLightDuration);
        muzzleLight.enabled = false;
    }

    private IEnumerator ReloadRoutine()
    {
        SetZoomState(false, immediateFov: false);
        isReloading = true;
        UpdateAmmoUI();

        if (reloadSound != null && audioSource != null)
            audioSource.PlayOneShot(reloadSound);
        else
            SoundManager.Instance?.PlayReloadStart();

        float halfTime = reloadTime * 0.35f;
        float holdTime = reloadTime * 0.30f;

        // 1. Bajar e inclinar el arma
        float elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            reloadPosWeight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / halfTime));
            yield return null;
        }
        reloadPosWeight = 1f;

        // 2. Pausa simulando cambio de cargador
        yield return new WaitForSeconds(holdTime);

        if (reloadSound == null)
            SoundManager.Instance?.PlayReloadEnd();

        // 3. Subir el arma de nuevo
        elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            reloadPosWeight = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(elapsed / halfTime));
            yield return null;
        }
        reloadPosWeight = 0f;

        currentAmmo = magazineSize;
        isReloading = false;
        reloadCoroutine = null;
        UpdateAmmoUI();
    }

    private void DispararRaycast()
    {
        if (Camera.main == null) return;

        Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        Debug.DrawRay(ray.origin, ray.direction * range, Color.yellow, 0.25f);

        RaycastHit[] hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore);
        if (hits.Length == 0) return;
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.transform.IsChildOf(transform.root))
                continue;
            if (hit.collider.GetComponentInParent<Bullet>() != null || hit.collider.GetComponentInParent<Grenade>() != null)
                continue;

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
                bool isHead = enemigo.IsHeadHit(hit.point);
                enemigo.RecibirDaño(damage, isHead, isSniperWeapon);
            }
            return;
        }
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null)
        {
            // Fallback seguro para jamás disparar balas vacías sin daño
            DispararRaycast();
            return;
        }

        Vector3 playerVel = playerController != null ? playerController.velocity : Vector3.zero;
        Vector3 spawnPos = firePoint.position + playerVel * Time.deltaTime;
        Vector3 shootDir = firePoint.forward;
        Vector3 camOrigin = spawnPos;
        bool hasCamOrigin = false;

        if (Camera.main != null)
        {
            Transform camTr = Camera.main.transform;
            camOrigin = camTr.position;
            hasCamOrigin = true;
            Ray aimRay = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            Vector3 targetPoint = aimRay.GetPoint(range);
            float nearestDist = range;

            RaycastHit[] hits = Physics.RaycastAll(aimRay, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.transform.IsChildOf(transform.root))
                    continue;
                if (hit.collider.GetComponentInParent<Bullet>() != null || hit.collider.GetComponentInParent<Grenade>() != null)
                    continue;

                targetPoint = hit.point;
                nearestDist = hit.distance;
                break;
            }

            // Si el cañón está metido en una pared/enemigo muy cerca, limitar avance para no atravesar muros
            bool barrelBlocked = Physics.Linecast(camTr.position, spawnPos, out RaycastHit blockHit, ~0, QueryTriggerInteraction.Ignore)
                && !blockHit.transform.IsChildOf(transform.root)
                && blockHit.collider.GetComponentInParent<Bullet>() == null;

            if (nearestDist < 1.5f || barrelBlocked)
            {
                float safeAdvance = Mathf.Min(0.45f, Mathf.Max(0.05f, nearestDist - 0.15f));
                spawnPos = camTr.position + aimRay.direction * safeAdvance;
                shootDir = aimRay.direction;
            }
            else
            {
                Vector3 toTarget = targetPoint - spawnPos;
                shootDir = toTarget.sqrMagnitude > 0.25f ? toTarget.normalized : aimRay.direction;
            }
        }

        int count = Mathf.Max(1, pelletsPerShot);
        Collider[] playerCols = transform.root.GetComponentsInChildren<Collider>();
        Collider[] spawnedBulletCols = new Collider[count];

        float effectiveSpread = isZooming ? spreadAngle * 0.45f : spreadAngle;
        for (int i = 0; i < count; i++)
        {
            Vector3 pelletDir = shootDir;
            if (effectiveSpread > 0.01f)
            {
                float spreadX = Random.Range(-effectiveSpread, effectiveSpread);
                float spreadY = Random.Range(-effectiveSpread, effectiveSpread);
                pelletDir = (Quaternion.Euler(spreadX, spreadY, 0f) * shootDir).normalized;
            }

            Quaternion shootRot = Quaternion.LookRotation(pelletDir);
            float forwardJitter = hasCamOrigin ? 0.02f : 0.1f;
            GameObject currentBullet = Instantiate(bulletPrefab, spawnPos + pelletDir * forwardJitter, shootRot);

            Collider bulletCol = currentBullet.GetComponent<Collider>();
            spawnedBulletCols[i] = bulletCol;
            if (bulletCol != null)
            {
                foreach (Collider col in playerCols)
                {
                    if (!col.isTrigger)
                        Physics.IgnoreCollision(col, bulletCol);
                }

                // Evitar que los perdigones de la escopeta choquen entre sí al salir del cañón
                for (int prev = 0; prev < i; prev++)
                {
                    if (spawnedBulletCols[prev] != null)
                        Physics.IgnoreCollision(spawnedBulletCols[prev], bulletCol);
                }
            }

            Bullet bulletScript = currentBullet.GetComponent<Bullet>();
            bool isRocket = bulletScript != null && bulletScript.isExplosive;
            if (isRocket && !Physics.Linecast(camOrigin, spawnPos + pelletDir * 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                currentBullet.transform.position = spawnPos + pelletDir * 0.35f;
            }

            if (bulletScript != null)
            {
                bulletScript.damage = damage;
                bulletScript.targetTag = "Enemy";
                bulletScript.shooterRoot = transform.root;
                bulletScript.isSniperBullet = isSniperWeapon;
                if (hasCamOrigin)
                {
                    bulletScript.spawnOrigin = camOrigin;
                    bulletScript.hasSpawnOrigin = true;
                }
            }

            Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                if (isRocket)
                {
                    rb.useGravity = false;
                    float launchSpeed = Mathf.Clamp(bulletSpeed, 26f, 34f);
                    rb.linearVelocity = pelletDir * launchSpeed + playerVel * 0.35f;
                }
                else
                {
                    rb.linearVelocity = pelletDir * bulletSpeed + playerVel;
                }
            }
        }
    }

    private void SetZoomState(bool active, bool immediateFov)
    {
        isZooming = active;
        bool showScope = active && useScopeOverlay;

        // Ocultar el modelo 3D del arma SOLO cuando usamos mira telescópica circular (M107)
        if (weaponTransform != null)
        {
            foreach (Renderer r in weaponTransform.GetComponentsInChildren<Renderer>(true))
                r.enabled = !showScope;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.SetScopeOverlay(showScope);

        if (immediateFov)
        {
            ApplyCameraFov(active ? zoomFov : normalFov);
            ApplyCameraSensitivityMultiplier(active ? aimSensitivityMultiplier : 1f);
        }
    }

    private void CacheCameraAxisGains()
    {
        axisControllers = FindObjectsByType<CinemachineInputAxisController>();
        if (axisControllers == null || axisControllers.Length == 0) return;

        baseAxisGains = new float[axisControllers.Length][];
#if ENABLE_LEGACY_INPUT_MANAGER
        baseAxisLegacyGains = new float[axisControllers.Length][];
#endif
        for (int i = 0; i < axisControllers.Length; i++)
        {
            var ctrl = axisControllers[i];
            if (ctrl == null || ctrl.Controllers == null) continue;
            int n = ctrl.Controllers.Count;
            baseAxisGains[i] = new float[n];
#if ENABLE_LEGACY_INPUT_MANAGER
            baseAxisLegacyGains[i] = new float[n];
#endif
            for (int j = 0; j < n; j++)
            {
                if (ctrl.Controllers[j] == null) continue;
                baseAxisGains[i][j] = ctrl.Controllers[j].Input.Gain;
#if ENABLE_LEGACY_INPUT_MANAGER
                baseAxisLegacyGains[i][j] = ctrl.Controllers[j].Input.LegacyGain;
#endif
            }
        }
    }

    private void UpdateAimSensitivity()
    {
        float targetMult = isZooming ? aimSensitivityMultiplier : 1f;
        if (Mathf.Abs(currentSensitivityMult - targetMult) > 0.003f)
        {
            currentSensitivityMult = Mathf.Lerp(currentSensitivityMult, targetMult, Time.deltaTime * zoomLerpSpeed);
            ApplyCameraSensitivityMultiplier(currentSensitivityMult);
        }
    }

    private void ApplyCameraSensitivityMultiplier(float mult)
    {
        currentSensitivityMult = mult;
        if (axisControllers == null || baseAxisGains == null) return;

        for (int i = 0; i < axisControllers.Length; i++)
        {
            var ctrl = axisControllers[i];
            if (ctrl == null || ctrl.Controllers == null || baseAxisGains[i] == null) continue;
            int n = Mathf.Min(ctrl.Controllers.Count, baseAxisGains[i].Length);
            for (int j = 0; j < n; j++)
            {
                if (ctrl.Controllers[j] == null) continue;
                ctrl.Controllers[j].Input.Gain = baseAxisGains[i][j] * mult;
#if ENABLE_LEGACY_INPUT_MANAGER
                ctrl.Controllers[j].Input.LegacyGain = baseAxisLegacyGains[i][j] * mult;
#endif
            }
        }
    }

    private void UpdateZoomFov()
    {
        float targetFov = isZooming ? zoomFov : normalFov;
        float currentFov = GetCurrentCameraFov();
        if (Mathf.Abs(currentFov - targetFov) > 0.05f)
        {
            ApplyCameraFov(Mathf.Lerp(currentFov, targetFov, Time.deltaTime * zoomLerpSpeed));
        }
    }

    private float GetCurrentCameraFov()
    {
        if (cinemachineCam != null)
            return cinemachineCam.Lens.FieldOfView;
        return Camera.main != null ? Camera.main.fieldOfView : normalFov;
    }

    private void ApplyCameraFov(float fov)
    {
        if (cinemachineCam != null)
        {
            LensSettings lens = cinemachineCam.Lens;
            lens.FieldOfView = fov;
            cinemachineCam.Lens = lens;
        }
        else if (Camera.main != null)
        {
            Camera.main.fieldOfView = fov;
        }
    }

    private void OnDisable()
    {
        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }
        if (muzzleLightCoroutine != null)
        {
            StopCoroutine(muzzleLightCoroutine);
            muzzleLightCoroutine = null;
        }
        if (muzzleLight != null)
            muzzleLight.enabled = false;
        isReloading = false;
        reloadPosWeight = 0f;

        if (isZooming)
            SetZoomState(false, immediateFov: true);
        else
            ApplyCameraSensitivityMultiplier(1f);
    }
}
