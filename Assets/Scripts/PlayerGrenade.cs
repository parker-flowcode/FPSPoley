using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Permite al jugador lanzar granadas RGD-5 con la tecla G,
/// incluyendo animación en primera persona (bajada del arma + arco de lanzamiento 3D).
/// </summary>
public class PlayerGrenade : MonoBehaviour
{
    [Header("Granada RGD-5")]
    public GameObject grenadePrefab;
    public GameObject handGrenadeVisualPrefab;
    public int startingGrenades = 3;
    public int maxGrenades = 5;
    public float throwForce = 16.5f;
    public float upwardBoost = 3.8f;
    public float throwCooldown = 0.85f;

    [Header("Animación en Primera Persona")]
    public Transform weaponHolder;
    public float windupDuration = 0.14f;
    public float followThroughDuration = 0.18f;

    [Header("Audio (opcional)")]
    public AudioSource audioSource;
    public AudioClip throwSound;

    private int currentGrenades;
    private float nextThrowTime = 0f;
    private bool isThrowing = false;
    private CharacterController playerController;
    private PlayerShooting playerShooting;
    private PlayerHealth playerHealth;
    private PlayerKnife playerKnife;
    private Coroutine throwCoroutine;
    private GameObject activeHandVisual;

    public int CurrentGrenades => currentGrenades;
    public int MaxGrenades => maxGrenades;
    public bool IsThrowing => isThrowing;

    void Start()
    {
        // Ajustar fuerza de lanzamiento controlada incluso si la escena anterior tenía valores muy altos serializados
        if (throwForce > 20f || throwForce < 8f) throwForce = 16.5f;
        if (upwardBoost > 4.6f || upwardBoost < 1.5f) upwardBoost = 3.8f;

        currentGrenades = Mathf.Clamp(startingGrenades, 0, maxGrenades);
        playerController = GetComponent<CharacterController>();
        playerShooting = GetComponent<PlayerShooting>();
        playerHealth = GetComponent<PlayerHealth>();
        playerKnife = GetComponent<PlayerKnife>();
        if (weaponHolder == null && playerShooting != null)
            weaponHolder = playerShooting.weaponTransform;

        UpdateGrenadeUI();
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsBandaging))
            return;

        if (playerKnife != null && playerKnife.IsBlockingFirearm)
            return;

        if (!isThrowing && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame && Time.time >= nextThrowTime)
        {
            TryThrowGrenade();
        }
    }

    private void TryThrowGrenade()
    {
        if (grenadePrefab == null) return;

        if (currentGrenades <= 0)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.ShowMessage("Sin granadas - Recoge suministros en el mapa", 1.5f);
            return;
        }

        nextThrowTime = Time.time + throwCooldown;
        if (throwCoroutine != null)
            StopCoroutine(throwCoroutine);
        throwCoroutine = StartCoroutine(ThrowAnimationRoutine());
    }

    private IEnumerator ThrowAnimationRoutine()
    {
        isThrowing = true;
        Transform cam = Camera.main != null ? Camera.main.transform : transform;

        // Guardar pose del WeaponHolder para apartarlo ligeramente durante el lanzamiento
        Vector3 holderStartPos = weaponHolder != null ? weaponHolder.localPosition : Vector3.zero;
        Quaternion holderStartRot = weaponHolder != null ? weaponHolder.localRotation : Quaternion.identity;
        Vector3 holderDipPos = holderStartPos + new Vector3(0.08f, -0.14f, -0.05f);
        Quaternion holderDipRot = holderStartRot * Quaternion.Euler(18f, 0f, -12f);

        // Crear visual temporal de la granada RGD-5 haciendo el arco de lanzamiento frente a la cámara
        activeHandVisual = CreateTempHandGrenade(cam);
        Vector3 startLocal = new Vector3(-0.22f, -0.22f, 0.36f);
        Vector3 windupLocal = new Vector3(-0.18f, -0.06f, 0.24f);
        Vector3 releaseLocal = new Vector3(0.02f, -0.04f, 0.72f);

        // Fase 1: Preparar lanzamiento (pull-back + bajar ligeramente el arma)
        float t = 0f;
        while (t < windupDuration)
        {
            if (playerHealth != null && playerHealth.IsDead)
            {
                CleanupTempThrowVisual();
                isThrowing = false;
                throwCoroutine = null;
                yield break;
            }
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, windupDuration));
            if (weaponHolder != null)
            {
                weaponHolder.localPosition = Vector3.Lerp(holderStartPos, holderDipPos, k);
                weaponHolder.localRotation = Quaternion.Slerp(holderStartRot, holderDipRot, k);
            }
            if (activeHandVisual != null)
            {
                activeHandVisual.transform.localPosition = Vector3.Lerp(startLocal, windupLocal, k);
                activeHandVisual.transform.localRotation = Quaternion.Euler(-25f * k, 35f * k, 15f * k);
            }
            yield return null;
        }

        // Fase 2: Impulso rápido hacia adelante hasta el punto de suelta
        float swingTime = 0.09f;
        t = 0f;
        while (t < swingTime)
        {
            if (playerHealth != null && playerHealth.IsDead)
            {
                CleanupTempThrowVisual();
                isThrowing = false;
                throwCoroutine = null;
                yield break;
            }
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / swingTime);
            if (activeHandVisual != null)
            {
                activeHandVisual.transform.localPosition = Vector3.Lerp(windupLocal, releaseLocal, k);
                activeHandVisual.transform.localRotation = Quaternion.Euler(Mathf.Lerp(-25f, 45f, k), 20f, 0f);
            }
            yield return null;
        }

        CleanupTempThrowVisual();

        // Soltar la granada real
        bool aliveAndPlaying = (GameManager.Instance == null || GameManager.Instance.IsGameplayActive)
            && (playerHealth == null || !playerHealth.IsDead);
        if (aliveAndPlaying)
        {
            SpawnLiveGrenade(cam);
        }

        // Fase 3: Recuperar pose normal del arma
        t = 0f;
        while (t < followThroughDuration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, followThroughDuration));
            if (weaponHolder != null)
            {
                weaponHolder.localPosition = Vector3.Lerp(holderDipPos, holderStartPos, k);
                weaponHolder.localRotation = Quaternion.Slerp(holderDipRot, holderStartRot, k);
            }
            yield return null;
        }

        if (weaponHolder != null)
        {
            weaponHolder.localPosition = holderStartPos;
            weaponHolder.localRotation = holderStartRot;
        }

        isThrowing = false;
        throwCoroutine = null;
    }

    private void CleanupTempThrowVisual()
    {
        if (activeHandVisual != null)
        {
            Destroy(activeHandVisual);
            activeHandVisual = null;
        }
    }

    void OnDisable()
    {
        if (throwCoroutine != null)
        {
            StopCoroutine(throwCoroutine);
            throwCoroutine = null;
        }
        CleanupTempThrowVisual();
        isThrowing = false;
    }

    private GameObject CreateTempHandGrenade(Transform cam)
    {
        GameObject source = handGrenadeVisualPrefab != null ? handGrenadeVisualPrefab : grenadePrefab;
        if (source == null || cam == null) return null;

        GameObject visual = Instantiate(source, cam);
        visual.name = "TempHandGrenade";
        visual.transform.localScale = Vector3.one * 1.15f;

        // Desactivar física/lógica del prefab temporal
        foreach (Grenade g in visual.GetComponentsInChildren<Grenade>(true))
            Destroy(g);
        foreach (Rigidbody rb in visual.GetComponentsInChildren<Rigidbody>(true))
            Destroy(rb);
        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
            Destroy(c);
        foreach (Light l in visual.GetComponentsInChildren<Light>(true))
            l.enabled = false;

        return visual;
    }

    private void SpawnLiveGrenade(Transform cam)
    {
        currentGrenades = Mathf.Max(0, currentGrenades - 1);
        UpdateGrenadeUI();

        Vector3 playerVel = playerController != null ? playerController.velocity : Vector3.zero;
        Vector3 desiredPos = cam.position + cam.forward * 0.85f + cam.right * 0.1f - cam.up * 0.05f;
        Vector3 toDesired = desiredPos - cam.position;
        float desiredDist = toDesired.magnitude;
        Vector3 spawnPos = desiredPos;
        if (desiredDist > 0.05f)
        {
            RaycastHit[] blockHits = Physics.SphereCastAll(cam.position, 0.12f, toDesired / desiredDist, desiredDist, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(blockHits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit h in blockHits)
            {
                if (h.collider != null && !h.transform.IsChildOf(transform.root))
                {
                    spawnPos = cam.position + (toDesired / desiredDist) * Mathf.Max(0.1f, h.distance - 0.14f);
                    break;
                }
            }
        }

        GameObject grenadeObj = Instantiate(grenadePrefab, spawnPos, cam.rotation);

        Collider[] playerCols = transform.root.GetComponentsInChildren<Collider>();
        Collider[] grenadeCols = grenadeObj.GetComponentsInChildren<Collider>();
        foreach (Collider gCol in grenadeCols)
        {
            if (gCol.isTrigger) continue;
            foreach (Collider pCol in playerCols)
            {
                if (!pCol.isTrigger)
                    Physics.IgnoreCollision(pCol, gCol);
            }
        }

        Rigidbody rb = grenadeObj.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = cam.forward * throwForce + Vector3.up * upwardBoost + playerVel * 0.35f;
            rb.angularVelocity = cam.right * 9f + cam.up * 3.5f;
        }

        if (throwSound != null)
        {
            if (audioSource != null)
                audioSource.PlayOneShot(throwSound);
            else
                AudioSource.PlayClipAtPoint(throwSound, spawnPos);
        }
        else
        {
            SoundManager.Instance?.PlayGrenadeThrow();
        }
    }

    public bool AddGrenades(int amount)
    {
        if (amount <= 0 || currentGrenades >= maxGrenades) return false;

        currentGrenades = Mathf.Min(maxGrenades, currentGrenades + amount);
        UpdateGrenadeUI();
        return true;
    }

    public void RefillGrenades()
    {
        currentGrenades = maxGrenades;
        UpdateGrenadeUI();
    }

    private void UpdateGrenadeUI()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.UpdateGrenadeHUD(currentGrenades, maxGrenades);
    }
}
