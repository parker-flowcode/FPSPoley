using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Cuchillo Táctico de combate en 1ª persona:
/// - Tecla [V]: Cuchillada rápida instantánea sin cambiar de arma.
/// - Tecla [9]: Equipar / guardar el cuchillo en mano (Clic Izq. corte rápido, Clic Der. estocada pesada).
/// Genera salpicaduras y manchas de sangre reales al impactar enemigos SWAT o Criaturas Pesadilla.
/// </summary>
public class PlayerKnife : MonoBehaviour
{
    [Header("Combate con Cuchillo")]
    public float slashDamage = 65f;
    public float heavyThrustDamage = 105f;
    public float meleeRange = 2.85f;
    public float slashCooldown = 0.52f;
    public float heavyCooldown = 0.78f;

    [Header("Modelo 3D (opcional, si falta se genera automáticamente)")]
    public GameObject knifePrefab;

    private Transform cameraTransform;
    private Transform weaponHolder;
    private Transform knifeRoot;
    private PlayerShooting playerShooting;
    private PlayerHealth playerHealth;
    private PlayerGrenade playerGrenade;

    private bool isKnifeEquipped = false;
    private bool isSlashing = false;
    private float nextSlashTime = 0f;
    private Coroutine slashCoroutine;

    private readonly Vector3 equipIdlePos = new Vector3(0.24f, -0.26f, 0.44f);
    private readonly Quaternion equipIdleRot = Quaternion.Euler(14f, -22f, 16f);

    public bool IsKnifeEquipped => isKnifeEquipped;
    public bool IsSlashing => isSlashing;
    public bool IsBlockingFirearm => isKnifeEquipped || isSlashing;

    void Start()
    {
        Camera cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (cam != null)
        {
            cameraTransform = cam.transform;
            weaponHolder = cam.transform.Find("WeaponHolder");
        }

        playerShooting = GetComponent<PlayerShooting>();
        playerHealth = GetComponent<PlayerHealth>();
        playerGrenade = GetComponent<PlayerGrenade>();

        EnsureKnifeModel();
        if (knifeRoot != null)
            knifeRoot.gameObject.SetActive(false);
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsBandaging))
            return;

        if (playerGrenade != null && playerGrenade.IsThrowing)
            return;

        // Tecla 9: equipar / alternar cuchillo en mano (1..8 reservados al Arsenal de Armas)
        if (Keyboard.current != null && Keyboard.current.digit9Key.wasPressedThisFrame)
        {
            if (isKnifeEquipped)
                HolsterKnife();
            else
                EquipKnife();
            return;
        }

        // Tecla V: cuchillada rápida con cualquier arma equipada
        if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame && !isSlashing && Time.time >= nextSlashTime)
        {
            StartSlash(isHeavy: false, quickSlashFromGun: !isKnifeEquipped);
            return;
        }

        // Si el cuchillo está equipado en mano: Clic Izq. corte rápido, Clic Der. estocada pesada
        if (isKnifeEquipped && !isSlashing)
        {
            UpdateEquippedIdleSway();

            if (Mouse.current != null && Time.time >= nextSlashTime)
            {
                if (Mouse.current.leftButton.wasPressedThisFrame)
                    StartSlash(isHeavy: false, quickSlashFromGun: false);
                else if (Mouse.current.rightButton.wasPressedThisFrame)
                    StartSlash(isHeavy: true, quickSlashFromGun: false);
            }
        }
    }

    public void EquipKnife()
    {
        if (isKnifeEquipped) return;
        EnsureKnifeModel();

        if (playerShooting != null)
            playerShooting.ResetStateOnDeath();

        isKnifeEquipped = true;
        if (weaponHolder != null)
            weaponHolder.gameObject.SetActive(false);

        if (knifeRoot != null)
        {
            knifeRoot.gameObject.SetActive(true);
            knifeRoot.localPosition = equipIdlePos + new Vector3(0f, -0.14f, -0.08f);
            knifeRoot.localRotation = equipIdleRot;
        }

        SoundManager.Instance?.PlayKnifeSlash();
        if (GameManager.Instance != null)
            GameManager.Instance.UpdateAmmoHUD("Cuchillo Táctico", 1, 1, isReloading: false, isMelee: true);
    }

    public void HolsterKnife()
    {
        if (!isKnifeEquipped && !isSlashing) return;

        if (slashCoroutine != null)
        {
            StopCoroutine(slashCoroutine);
            slashCoroutine = null;
        }
        isSlashing = false;
        isKnifeEquipped = false;

        if (knifeRoot != null)
            knifeRoot.gameObject.SetActive(false);

        if (weaponHolder != null)
            weaponHolder.gameObject.SetActive(true);

        if (playerShooting != null)
            playerShooting.RefreshAmmoHUD();
    }

    private void StartSlash(bool isHeavy, bool quickSlashFromGun)
    {
        EnsureKnifeModel();
        nextSlashTime = Time.time + (isHeavy ? heavyCooldown : slashCooldown);

        if (slashCoroutine != null)
            StopCoroutine(slashCoroutine);
        slashCoroutine = StartCoroutine(SlashRoutine(isHeavy, quickSlashFromGun));
    }

    private IEnumerator SlashRoutine(bool isHeavy, bool quickSlashFromGun)
    {
        isSlashing = true;

        if (quickSlashFromGun && weaponHolder != null)
            weaponHolder.gameObject.SetActive(false);

        if (knifeRoot != null)
            knifeRoot.gameObject.SetActive(true);

        SoundManager.Instance?.PlayKnifeSlash();

        Vector3 windPos = isHeavy ? new Vector3(0.28f, -0.22f, 0.30f) : new Vector3(0.36f, -0.14f, 0.40f);
        Quaternion windRot = isHeavy ? Quaternion.Euler(78f, -8f, 6f) : Quaternion.Euler(28f, -55f, -35f);

        Vector3 strikePos = isHeavy ? new Vector3(0.02f, -0.14f, 0.68f) : new Vector3(-0.30f, -0.32f, 0.56f);
        Quaternion strikeRot = isHeavy ? Quaternion.Euler(84f, 8f, -10f) : Quaternion.Euler(64f, 62f, 74f);

        float windDur = isHeavy ? 0.14f : 0.08f;
        float strikeDur = isHeavy ? 0.14f : 0.13f;
        float recoverDur = isHeavy ? 0.24f : 0.19f;

        // 1. Preparación
        float t = 0f;
        while (t < windDur)
        {
            if (playerHealth != null && playerHealth.IsDead)
            {
                if (knifeRoot != null) knifeRoot.gameObject.SetActive(false);
                isSlashing = false;
                slashCoroutine = null;
                yield break;
            }
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / windDur);
            if (knifeRoot != null)
            {
                knifeRoot.localPosition = Vector3.Lerp(equipIdlePos, windPos, k);
                knifeRoot.localRotation = Quaternion.Slerp(equipIdleRot, windRot, k);
            }
            yield return null;
        }

        // 2. Corte / Estocada + registro de impacto en el punto álgido
        bool hitChecked = false;
        t = 0f;
        while (t < strikeDur)
        {
            if (playerHealth != null && playerHealth.IsDead)
            {
                if (knifeRoot != null) knifeRoot.gameObject.SetActive(false);
                isSlashing = false;
                slashCoroutine = null;
                yield break;
            }
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / strikeDur);
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            if (knifeRoot != null)
            {
                knifeRoot.localPosition = Vector3.Lerp(windPos, strikePos, ease);
                knifeRoot.localRotation = Quaternion.Slerp(windRot, strikeRot, ease);
            }

            if (!hitChecked && k >= 0.42f)
            {
                hitChecked = true;
                ApplyMeleeHit(isHeavy ? heavyThrustDamage : slashDamage, isHeavy);
            }
            yield return null;
        }

        // 3. Recuperación
        t = 0f;
        while (t < recoverDur)
        {
            if (playerHealth != null && playerHealth.IsDead)
            {
                if (knifeRoot != null) knifeRoot.gameObject.SetActive(false);
                isSlashing = false;
                slashCoroutine = null;
                yield break;
            }
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / recoverDur));
            if (knifeRoot != null)
            {
                knifeRoot.localPosition = Vector3.Lerp(strikePos, equipIdlePos, k);
                knifeRoot.localRotation = Quaternion.Slerp(strikeRot, equipIdleRot, k);
            }
            yield return null;
        }

        if (quickSlashFromGun)
        {
            if (knifeRoot != null) knifeRoot.gameObject.SetActive(false);
            if (weaponHolder != null && (playerHealth == null || !playerHealth.IsDead))
                weaponHolder.gameObject.SetActive(true);
        }

        isSlashing = false;
        slashCoroutine = null;
    }

    void OnDisable()
    {
        if (slashCoroutine != null)
        {
            StopCoroutine(slashCoroutine);
            slashCoroutine = null;
        }
        isSlashing = false;
        isKnifeEquipped = false;
        if (knifeRoot != null) knifeRoot.gameObject.SetActive(false);
    }

    private void ApplyMeleeHit(float damage, bool isHeavy)
    {
        if (cameraTransform == null) return;

        Vector3 origin = cameraTransform.position;
        Vector3 dir = cameraTransform.forward;

        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.34f, dir, meleeRange, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform))
                continue;

            EnemyHealth enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                bool isHead = enemy.IsHeadHit(hit.point);
                // Daño extra por la espalda (backstab)
                float dotBack = Vector3.Dot(dir.normalized, enemy.transform.forward);
                float finalDmg = dotBack > 0.45f ? damage * 1.45f : damage;

                enemy.RecibirDaño(finalDmg, isHead, isSniperWeapon: false);
                SoundManager.Instance?.PlayKnifeHit();
                BloodFXManager.EnsureInstance().SpawnBloodBurst(hit.point, hit.normal, isHeavy ? 22 : 16, heavy: true);
                GameManager.Instance?.PulseCrosshair(1.6f);
                return;
            }

            // Si golpeamos primero un muro u obstáculo sólido, no atravesar paredes
            return;
        }
    }

    private void UpdateEquippedIdleSway()
    {
        if (knifeRoot == null) return;
        float bob = Mathf.Sin(Time.time * 2.8f) * 0.008f;
        Vector3 targetPos = equipIdlePos + new Vector3(0f, bob, 0f);
        knifeRoot.localPosition = Vector3.Lerp(knifeRoot.localPosition, targetPos, Time.deltaTime * 10f);
        knifeRoot.localRotation = Quaternion.Slerp(knifeRoot.localRotation, equipIdleRot, Time.deltaTime * 10f);
    }

    private void EnsureKnifeModel()
    {
        if (knifeRoot != null) return;
        if (cameraTransform == null)
        {
            Camera cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (cam != null) cameraTransform = cam.transform;
        }
        if (cameraTransform == null) return;

        Transform existing = cameraTransform.Find("TacticalKnifeHolder");
        if (existing != null)
        {
            knifeRoot = existing;
            return;
        }

        GameObject holder = new GameObject("TacticalKnifeHolder");
        holder.transform.SetParent(cameraTransform, false);
        holder.transform.localPosition = equipIdlePos;
        holder.transform.localRotation = equipIdleRot;
        knifeRoot = holder.transform;

        if (knifePrefab != null)
        {
            GameObject visual = Instantiate(knifePrefab, knifeRoot);
            visual.name = "KnifeVisual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
                Destroy(c);
            return;
        }

        BuildProceduralKnifeVisual(knifeRoot);
    }

    public static void BuildProceduralKnifeVisual(Transform parent)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material gripMat = new Material(lit);
        if (gripMat.HasProperty("_BaseColor")) gripMat.SetColor("_BaseColor", new Color(0.10f, 0.11f, 0.12f));
        if (gripMat.HasProperty("_Smoothness")) gripMat.SetFloat("_Smoothness", 0.25f);

        Material steelMat = new Material(lit);
        if (steelMat.HasProperty("_BaseColor")) steelMat.SetColor("_BaseColor", new Color(0.24f, 0.27f, 0.30f));
        if (steelMat.HasProperty("_Metallic")) steelMat.SetFloat("_Metallic", 0.88f);
        if (steelMat.HasProperty("_Smoothness")) steelMat.SetFloat("_Smoothness", 0.72f);

        Material edgeMat = new Material(lit);
        if (edgeMat.HasProperty("_BaseColor")) edgeMat.SetColor("_BaseColor", new Color(0.76f, 0.80f, 0.84f));
        if (edgeMat.HasProperty("_Metallic")) edgeMat.SetFloat("_Metallic", 0.95f);
        if (edgeMat.HasProperty("_Smoothness")) edgeMat.SetFloat("_Smoothness", 0.88f);

        AddPart(parent, "Handle", PrimitiveType.Cube, new Vector3(0f, -0.07f, 0f), Vector3.zero, new Vector3(0.026f, 0.13f, 0.036f), gripMat);
        AddPart(parent, "Pommel", PrimitiveType.Cube, new Vector3(0f, -0.14f, 0f), Vector3.zero, new Vector3(0.030f, 0.022f, 0.040f), steelMat);
        AddPart(parent, "Guard", PrimitiveType.Cube, new Vector3(0f, 0.005f, 0f), Vector3.zero, new Vector3(0.032f, 0.016f, 0.074f), steelMat);
        AddPart(parent, "BladeBody", PrimitiveType.Cube, new Vector3(0f, 0.11f, 0.004f), Vector3.zero, new Vector3(0.009f, 0.195f, 0.038f), steelMat);
        AddPart(parent, "BladeEdge", PrimitiveType.Cube, new Vector3(0f, 0.11f, 0.024f), Vector3.zero, new Vector3(0.004f, 0.190f, 0.010f), edgeMat);
        AddPart(parent, "BladeTip", PrimitiveType.Cube, new Vector3(0f, 0.225f, 0.008f), new Vector3(26f, 0f, 0f), new Vector3(0.007f, 0.055f, 0.026f), edgeMat);
    }

    private static void AddPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }
}
