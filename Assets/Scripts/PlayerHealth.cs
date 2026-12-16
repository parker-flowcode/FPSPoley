using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Gestiona la salud del jugador, sistema de SANGRADO con probabilidad al recibir impactos,
/// curación con VENDAS (Tecla H), manchas de sangre al terreno, animación cinematográfica de muerte
/// en 1ª persona con pantalla "HAS CAÍDO" y cuenta atrás de respawn.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [Header("Salud")]
    public float maxHealth = 100f;
    public float currentHealth;

    [Header("Sangrado y Vendas (Tecla H)")]
    public int startingBandages = 3;
    public int maxBandages = 5;
    public float bleedDamagePerSecond = 3.5f;
    public float bandageDuration = 1.45f;
    public float bandageHealAmount = 24f;
    public float bleedDripInterval = 0.90f;

    [Header("Respawn y Animación de Muerte")]
    public Transform respawnPoint;
    public float deathRespawnDelay = 4.0f;
    public float spawnProtectionDuration = 2.2f;

    private Vector3 initialPosition;
    private CharacterController controller;
    private bool isDying = false;
    private float invulnerableUntil = 0f;
    private Coroutine deathCoroutine;

    // Estado de sangrado y vendaje
    private bool isBleeding = false;
    private bool isBandaging = false;
    private int currentBandages = 3;
    private float bleedDripTimer = 0f;
    private float bleedHeartbeatTimer = 0f;
    private Coroutine bandageCoroutine;

    public bool IsDead => isDying;
    public bool IsBleeding => isBleeding;
    public bool IsBandaging => isBandaging;
    public int CurrentBandages => currentBandages;

    void Start()
    {
        currentHealth = maxHealth;
        currentBandages = Mathf.Clamp(startingBandages, 0, maxBandages);
        initialPosition = transform.position;
        controller = GetComponent<CharacterController>();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.UpdateBandageHUD(currentBandages, maxBandages, isBleeding: false);
        }
    }

    void Update()
    {
        if (isDying) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        // Usar Venda con tecla H (detiene el sangrado y cura +24 HP)
        if (!isBandaging && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
        {
            TryStartBandage();
        }

        // Daño continuo y rastro de sangre en el suelo mientras está sangrando
        if (isBleeding)
        {
            float dt = Time.deltaTime;
            currentHealth = Mathf.Max(0f, currentHealth - bleedDamagePerSecond * dt);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
                GameManager.Instance.SetBleedingOverlayState(true);
            }

            bleedDripTimer -= dt;
            if (bleedDripTimer <= 0f)
            {
                bleedDripTimer = bleedDripInterval;
                BloodFXManager.EnsureInstance().SpawnGroundBloodDrip(transform.position, 0.72f);
            }

            bleedHeartbeatTimer -= dt;
            if (bleedHeartbeatTimer <= 0f)
            {
                bleedHeartbeatTimer = 1.35f;
                SoundManager.Instance?.PlayBleedingHeartbeat();
            }

            if (currentHealth <= 0f)
            {
                StartDeathSequence();
            }
        }
    }

    public void RecibirDaño(float cantidad, float bleedChance = 0.30f, Vector3? damageSourcePos = null)
    {
        if (isDying) return;
        if (Time.time < invulnerableUntil) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        float dmgMult = GameManager.Instance != null ? GameManager.Instance.EnemyDamageMultiplier : 1f;
        float bleedMult = GameManager.Instance != null ? GameManager.Instance.BleedChanceMultiplier : 1f;
        float scaledDamage = cantidad * dmgMult;
        float scaledBleedChance = Mathf.Clamp01(bleedChance * bleedMult);

        // El Escudo Antibalas absorbe primero el daño y evita el sangrado mientras aguante
        bool shieldedHit = false;
        if (PlayerUpgrades.Instance != null && PlayerUpgrades.Instance.currentShield > 0f)
        {
            float remainingAfterShield = PlayerUpgrades.Instance.AbsorbDamageWithShield(scaledDamage);
            if (remainingAfterShield < scaledDamage)
            {
                shieldedHit = true;
                scaledDamage = remainingAfterShield;
                if (scaledDamage <= 0.01f) scaledBleedChance = 0f;
            }
        }

        currentHealth = Mathf.Max(0f, currentHealth - scaledDamage);

        if (scaledDamage > 0.5f)
            BloodFXManager.EnsureInstance().SpawnGroundBloodDrip(transform.position, Mathf.Clamp(scaledDamage / 26f, 0.65f, 1.35f));

        if (damageSourcePos.HasValue && GameManager.Instance != null)
            GameManager.Instance.ShowDamageDirection(damageSourcePos.Value);

        bool triggeredNewBleed = false;
        if (currentHealth > 0f && !isBleeding && scaledBleedChance > 0f && Random.value <= scaledBleedChance)
        {
            isBleeding = true;
            bleedDripTimer = 0.25f;
            bleedHeartbeatTimer = 0.35f;
            triggeredNewBleed = true;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            if (scaledDamage > 0.5f)
                GameManager.Instance.FlashDamageOverlay(Mathf.Clamp(scaledDamage / 28f, 0.45f, 0.95f));
            GameManager.Instance.SetBleedingOverlayState(isBleeding);
            GameManager.Instance.UpdateBandageHUD(currentBandages, maxBandages, isBleeding);
        }

        if (currentHealth <= 0f)
        {
            PlayerUpgrades.Instance?.ResetKillstreak();
            StartDeathSequence();
        }
        else
        {
            SoundManager.Instance?.PlayPlayerHurt();
            if (GameManager.Instance != null)
            {
                if (triggeredNewBleed)
                    GameManager.Instance.ShowMessage("¡ESTÁS SANGRANDO! Pulsa [H] para aplicarte una venda", 2.8f);
                else if (shieldedHit && scaledDamage <= 0.01f)
                    GameManager.Instance.ShowMessage($"Escudo absorbió el golpe ({PlayerUpgrades.Instance.currentShield:0}/{PlayerUpgrades.Instance.maxShield:0})", 1.2f);
                else
                    GameManager.Instance.ShowMessage($"¡Impacto! Vida: {currentHealth:0}/{maxHealth:0}", 1.4f);
            }
        }
    }

    public bool Curar(float cantidad, bool stopBleeding = true, bool showFlash = true)
    {
        if (isDying) return false;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return false;

        bool stoppedBleed = stopBleeding && isBleeding;
        bool healedHealth = cantidad > 0f && currentHealth < maxHealth;
        if (!stoppedBleed && !healedHealth)
            return false;

        if (healedHealth)
            currentHealth = Mathf.Min(maxHealth, currentHealth + cantidad);

        if (stoppedBleed)
            isBleeding = false;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.SetBleedingOverlayState(isBleeding);
            GameManager.Instance.UpdateBandageHUD(currentBandages, maxBandages, isBleeding);
            if (showFlash)
                GameManager.Instance.FlashHealOverlay();
        }

        return true;
    }

    public bool AddBandages(int amount)
    {
        if (amount <= 0 || currentBandages >= maxBandages) return false;
        currentBandages = Mathf.Min(maxBandages, currentBandages + amount);
        GameManager.Instance?.UpdateBandageHUD(currentBandages, maxBandages, isBleeding);
        return true;
    }

    private void TryStartBandage()
    {
        if (currentBandages <= 0)
        {
            GameManager.Instance?.ShowMessage("¡Sin vendas! Busca Botiquines o Cajas de Suministros", 1.8f);
            return;
        }

        if (!isBleeding && currentHealth >= maxHealth - 0.5f)
        {
            GameManager.Instance?.ShowMessage("No necesitas vendarte ahora", 1.3f);
            return;
        }

        if (bandageCoroutine != null)
            StopCoroutine(bandageCoroutine);
        bandageCoroutine = StartCoroutine(ApplyBandageRoutine());
    }

    private IEnumerator ApplyBandageRoutine()
    {
        isBandaging = true;

        PlayerKnife knife = GetComponent<PlayerKnife>();
        if (knife != null && knife.IsKnifeEquipped)
            knife.HolsterKnife();

        Camera mainCam = Camera.main;
        Transform weaponHolder = mainCam != null ? mainCam.transform.Find("WeaponHolder") : null;
        Vector3 startPos = weaponHolder != null ? weaponHolder.localPosition : Vector3.zero;
        Quaternion startRot = weaponHolder != null ? weaponHolder.localRotation : Quaternion.identity;

        SoundManager.Instance?.PlayBandageWrap();
        GameManager.Instance?.ShowMessage("Aplicando venda...", bandageDuration);

        float elapsed = 0f;
        while (elapsed < bandageDuration)
        {
            if (isDying || (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive))
            {
                isBandaging = false;
                if (weaponHolder != null)
                {
                    weaponHolder.localPosition = startPos;
                    weaponHolder.localRotation = startRot;
                }
                bandageCoroutine = null;
                yield break;
            }

            elapsed += Time.deltaTime;
            float k = Mathf.Sin(Mathf.Clamp01(elapsed / bandageDuration) * Mathf.PI);
            if (weaponHolder != null)
            {
                weaponHolder.localPosition = Vector3.Lerp(startPos, startPos + new Vector3(-0.08f, -0.22f, -0.05f), k);
                weaponHolder.localRotation = Quaternion.Slerp(startRot, startRot * Quaternion.Euler(34f, -15f, -18f), k);
            }
            yield return null;
        }

        if (weaponHolder != null)
        {
            weaponHolder.localPosition = startPos;
            weaponHolder.localRotation = startRot;
        }

        currentBandages = Mathf.Max(0, currentBandages - 1);
        bool wasBleeding = isBleeding;
        isBleeding = false;
        currentHealth = Mathf.Min(maxHealth, currentHealth + bandageHealAmount);
        isBandaging = false;
        bandageCoroutine = null;

        SoundManager.Instance?.PlayMedkit();
        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.SetBleedingOverlayState(false);
            GameManager.Instance.UpdateBandageHUD(currentBandages, maxBandages, isBleeding: false);
            GameManager.Instance.FlashHealOverlay();
            string msg = wasBleeding
                ? $"¡Sangrado detenido! (+{bandageHealAmount:0} Vida | Vendas: {currentBandages}/{maxBandages})"
                : $"Venda aplicada (+{bandageHealAmount:0} Vida | Vendas: {currentBandages}/{maxBandages})";
            GameManager.Instance.ShowMessage(msg, 2.2f);
        }
    }

    private void StartDeathSequence()
    {
        if (isDying) return;
        isDying = true;
        isBleeding = false;
        isBandaging = false;
        PlayerUpgrades.Instance?.ResetKillstreak();
        if (bandageCoroutine != null)
        {
            StopCoroutine(bandageCoroutine);
            bandageCoroutine = null;
        }

        // Charco de sangre al caer abatido
        BloodFXManager.EnsureInstance().SpawnGroundBloodDrip(transform.position, 1.45f);

        if (deathCoroutine != null)
            StopCoroutine(deathCoroutine);
        deathCoroutine = StartCoroutine(PlayerDeathAndRespawnRoutine());
    }

    private IEnumerator PlayerDeathAndRespawnRoutine()
    {
        GameManager gm = GameManager.Instance;
        int lostCoins = 0;
        if (gm != null)
        {
            gm.SetBleedingOverlayState(false);
            gm.AddDeath();
            lostCoins = gm.LoseCarriedCoins(showHudMessage: false);
            gm.SetGameState(GameManager.GameState.PlayerDying);
            gm.ShowPlayerDeathScreen(lostCoins, deathRespawnDelay);
        }

        SoundManager.Instance?.PlayPlayerDeath();

        PlayerKnife knife = GetComponent<PlayerKnife>();
        if (knife != null) knife.HolsterKnife();

        PlayerShooting shooter = GetComponent<PlayerShooting>();
        if (shooter != null) shooter.ResetStateOnDeath();

        Camera mainCam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        CinemachineBrain brain = mainCam != null ? mainCam.GetComponent<CinemachineBrain>() : null;
        if (brain != null) brain.enabled = false;

        Vector3 camStartPos = mainCam != null ? mainCam.transform.position : transform.position + Vector3.up * 1.55f;
        Quaternion camStartRot = mainCam != null ? mainCam.transform.rotation : transform.rotation;

        float floorY = transform.position.y;
        float bestFloorDist = float.MaxValue;
        RaycastHit[] floorHits = Physics.RaycastAll(camStartPos, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit fh in floorHits)
        {
            if (fh.collider != null && !fh.transform.IsChildOf(transform) && fh.distance < bestFloorDist)
            {
                bestFloorDist = fh.distance;
                floorY = fh.point.y;
            }
        }
        float fallSide = Random.value > 0.5f ? 1f : -1f;
        Vector3 camGroundPos = new Vector3(camStartPos.x, Mathf.Max(floorY + 0.28f, camStartPos.y - 1.25f), camStartPos.z)
            + (mainCam != null ? mainCam.transform.right * (fallSide * 0.42f) - mainCam.transform.forward * 0.25f : Vector3.zero);
        Quaternion camFallRot = camStartRot * Quaternion.Euler(-16f, fallSide * 14f, fallSide * 68f);

        Transform weaponHolder = mainCam != null ? mainCam.transform.Find("WeaponHolder") : null;
        Vector3 weaponStartPos = weaponHolder != null ? weaponHolder.localPosition : Vector3.zero;
        Quaternion weaponStartRot = weaponHolder != null ? weaponHolder.localRotation : Quaternion.identity;

        float totalWait = Mathf.Max(2.5f, deathRespawnDelay);
        float elapsed = 0f;
        float fallDuration = 1.15f;

        while (elapsed < totalWait)
        {
            if (gm != null && gm.IsGameOver)
            {
                deathCoroutine = null;
                yield break;
            }

            float dt = Time.unscaledDeltaTime;
            elapsed += dt;

            if (mainCam != null)
            {
                float f = Mathf.Clamp01(elapsed / fallDuration);
                float easeFall = f < 0.72f ? Mathf.Pow(f / 0.72f, 2.2f) : 1f;

                Vector3 shake = Vector3.zero;
                if (elapsed >= 0.75f && elapsed <= 1.15f)
                {
                    float s = 1f - (elapsed - 0.75f) / 0.40f;
                    shake = new Vector3(
                        Mathf.Sin(elapsed * 58f) * 0.045f * s,
                        Mathf.Cos(elapsed * 72f) * 0.035f * s,
                        0f
                    );
                }

                float bounceY = (elapsed >= 0.75f && elapsed <= 1.05f)
                    ? Mathf.Sin(((elapsed - 0.75f) / 0.30f) * Mathf.PI) * 0.09f
                    : 0f;

                mainCam.transform.position = Vector3.Lerp(camStartPos, camGroundPos, easeFall) + Vector3.up * bounceY + shake;
                mainCam.transform.rotation = Quaternion.Slerp(camStartRot, camFallRot, Mathf.SmoothStep(0f, 1f, f));
            }

            if (weaponHolder != null)
            {
                float wT = Mathf.Clamp01(elapsed / 0.55f);
                weaponHolder.localPosition = Vector3.Lerp(weaponStartPos, weaponStartPos + new Vector3(fallSide * 0.12f, -0.45f, -0.15f), wT * wT);
                weaponHolder.localRotation = Quaternion.Slerp(weaponStartRot, weaponStartRot * Quaternion.Euler(48f, 0f, fallSide * 55f), wT);
            }

            float overlayAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - 0.25f) / 0.65f));
            bool allowSkip = elapsed >= 1.60f;
            float remaining = Mathf.Max(0f, totalWait - elapsed);

            if (gm != null)
                gm.UpdatePlayerDeathScreen(overlayAlpha, remaining, totalWait, allowSkip);

            if (allowSkip && Keyboard.current != null &&
                (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
            {
                break;
            }

            yield return null;
        }

        float fadeOutDur = 0.35f;
        float ft = 0f;
        while (ft < fadeOutDur)
        {
            if (gm != null && gm.IsGameOver)
            {
                deathCoroutine = null;
                yield break;
            }

            ft += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(ft / fadeOutDur);
            if (gm != null)
            {
                gm.SetDeathBlackoutAlpha(a);
                gm.UpdatePlayerDeathScreen(1f - a, 0f, totalWait, allowSkip: false);
            }
            yield return null;
        }
        if (gm != null && gm.IsGameOver)
        {
            deathCoroutine = null;
            yield break;
        }
        if (gm != null) gm.SetDeathBlackoutAlpha(1f);

        PerformRespawnReset(brain, weaponHolder, weaponStartPos, weaponStartRot);

        if (gm != null)
        {
            if (gm.IsGameOver)
            {
                deathCoroutine = null;
                yield break;
            }
            gm.HidePlayerDeathScreen();
            gm.SetDeathBlackoutAlpha(1f);
            gm.SetGameState(GameManager.GameState.Playing);
            gm.UpdateHealthHUD(currentHealth, maxHealth);
            gm.SetBleedingOverlayState(false);
            gm.UpdateBandageHUD(currentBandages, maxBandages, isBleeding: false);
            if (lostCoins > 0)
                gm.ShowMessage($"Reaparecido en el Refugio (-{lostCoins} monedas sin depositar)", 3.0f);
            else
                gm.ShowMessage("Reaparecido en el Refugio — ¡Vuelve al combate!", 2.5f);
        }

        SoundManager.Instance?.PlayPlayerRespawn();

        float fadeInDur = 0.45f;
        ft = 0f;
        while (ft < fadeInDur)
        {
            ft += Time.unscaledDeltaTime;
            if (gm != null) gm.SetDeathBlackoutAlpha(1f - Mathf.Clamp01(ft / fadeInDur));
            yield return null;
        }
        if (gm != null) gm.SetDeathBlackoutAlpha(0f);

        deathCoroutine = null;
    }

    private void PerformRespawnReset(CinemachineBrain brain, Transform weaponHolder, Vector3 weaponStartPos, Quaternion weaponStartRot)
    {
        Vector3 targetPos = respawnPoint != null ? respawnPoint.position : initialPosition;

        if (controller != null)
            controller.enabled = false;

        transform.position = targetPos;

        if (controller != null)
            controller.enabled = true;

        PlayerController pc = GetComponent<PlayerController>();
        if (pc != null)
            pc.ResetMovementState();

        if (weaponHolder != null)
        {
            weaponHolder.localPosition = weaponStartPos;
            weaponHolder.localRotation = weaponStartRot;
        }

        if (brain != null)
            brain.enabled = true;

        currentHealth = maxHealth;
        currentBandages = Mathf.Max(currentBandages, startingBandages);
        isBleeding = false;
        isBandaging = false;
        isDying = false;
        invulnerableUntil = Time.time + spawnProtectionDuration;
    }

    public void Respawn()
    {
        if (deathCoroutine != null)
        {
            StopCoroutine(deathCoroutine);
            deathCoroutine = null;
        }
        PerformRespawnReset(null, null, Vector3.zero, Quaternion.identity);
        SoundManager.Instance?.PlayPlayerRespawn();
        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddDeath();
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.SetBleedingOverlayState(false);
            GameManager.Instance.UpdateBandageHUD(currentBandages, maxBandages, isBleeding: false);
            GameManager.Instance.LoseCarriedCoins(showHudMessage: true);
        }
    }

    void OnDestroy()
    {
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            CinemachineBrain brain = mainCam.GetComponent<CinemachineBrain>();
            if (brain != null) brain.enabled = true;
        }
    }
}
