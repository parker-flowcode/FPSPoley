using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Gestiona la salud del enemigo SWAT, flash visual de impacto, hitmarker/sonido al recibir daño,
/// recompensa por eliminación y animación suave de caída al morir.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    public static event Action<EnemyHealth> OnEnemyDied;

    [Header("Salud")]
    public string enemyName = "SWAT";
    public bool isHorrorCreature = false;
    public float maxSalud = 100f;
    public float salud = 100f;

    [Header("Recompensa al Eliminar")]
    public int coinReward = 2;

    [Header("Referencias y Efectos")]
    public EnemyHealthBar healthBar;
    public GameObject deathEffectPrefab;

    private bool isDead = false;
    private bool emissionEnabledForFlash = false;
    private float lastPainSoundTime = -10f;
    private float baseMaxSalud = -1f;
    private Renderer[] bodyRenderers;
    private Transform headBone;
    private MaterialPropertyBlock flashBlock;
    private Coroutine flashCoroutine;
    private readonly System.Collections.Generic.List<Material> instancedFlashMaterials = new System.Collections.Generic.List<Material>();
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static bool applicationQuitting = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticQuittingFlag()
    {
        applicationQuitting = false;
    }

    void OnApplicationQuit()
    {
        applicationQuitting = true;
    }

    void Start()
    {
        if (maxSalud <= 0f) maxSalud = salud;
        baseMaxSalud = maxSalud;

        if (healthBar == null)
            healthBar = GetComponentInChildren<EnemyHealthBar>(true);

        ApplyCurrentDifficultyScaling();

        bodyRenderers = GetComponentsInChildren<Renderer>(true);
        headBone = FindHeadBoneRecursive(transform);
        flashBlock = new MaterialPropertyBlock();
    }

    public void ApplyCurrentDifficultyScaling()
    {
        if (isDead) return;
        if (baseMaxSalud <= 0f) baseMaxSalud = Mathf.Max(1f, maxSalud);
        float mult = GameManager.Instance != null ? GameManager.Instance.EnemyHealthMultiplier : 1f;
        maxSalud = Mathf.Round(baseMaxSalud * mult);
        salud = maxSalud;
        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);
    }

    private static Transform FindHeadBoneRecursive(Transform parent)
    {
        foreach (Transform child in parent)
        {
            string lower = child.name.ToLowerInvariant();
            if (lower == "head" || lower.Contains("head") || lower == "spine.006" || lower.Contains("skull")) return child;
            Transform found = FindHeadBoneRecursive(child);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>
    /// Determina si un impacto ha alcanzado la cabeza del enemigo (usando el hueso Head o la zona superior).
    /// </summary>
    public bool IsHeadHit(Vector3 worldHitPoint)
    {
        if (headBone != null)
        {
            float headRadius = isHorrorCreature ? 0.50f : 0.42f;
            if (Vector3.Distance(worldHitPoint, headBone.position) <= headRadius)
                return true;
            if (worldHitPoint.y >= headBone.position.y - 0.14f)
                return true;
        }

        float fallbackHeight = isHorrorCreature ? 1.65f : 1.46f;
        return worldHitPoint.y >= transform.position.y + fallbackHeight;
    }

    public void RecibirDaño(float cantidad, bool isHeadshot = false, bool isSniperWeapon = false)
    {
        if (isDead) return;

        bool sniperHeadshot = isHeadshot && isSniperWeapon;
        float perkDmgMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.DamageMultiplier : 1f;
        float finalDamage = cantidad * perkDmgMult;
        if (sniperHeadshot && !isHorrorCreature)
            finalDamage = Mathf.Max(finalDamage * 2.5f, salud + 50f); // Baja instantánea de 1 tiro en la cabeza a SWAT con M107
        else if (sniperHeadshot && isHorrorCreature)
            finalDamage = finalDamage * 2.6f;
        else if (isHeadshot)
            finalDamage = finalDamage * 2.0f;

        salud = Mathf.Max(0f, salud - finalDamage);
        FloatingDamageText.Spawn(transform.position + Vector3.up * (isHeadshot ? 1.85f : 1.25f), finalDamage, isHeadshot || sniperHeadshot);

        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);

        if (salud <= 0f)
        {
            Morir(isHeadshot, sniperHeadshot);
        }
        else
        {
            GameManager.Instance?.TriggerHitmarker(isKill: false, isHeadshot: isHeadshot);
            if (isHeadshot)
                SoundManager.Instance?.PlayHeadshotHit();
            else
                SoundManager.Instance?.PlayHitmarker(isKill: false);

            if (Time.time - lastPainSoundTime >= 0.42f)
            {
                lastPainSoundTime = Time.time;
                if (isHorrorCreature)
                    SoundManager.Instance?.PlayMonsterPain(transform.position);
                else
                    SoundManager.Instance?.PlaySoldierPain(transform.position);
            }

            TriggerHitFlash();
            GetComponent<EnemyProceduralAnimator>()?.TriggerHitFlinch(isHeadshot);
            GetComponent<HorrorCreatureAI>()?.TriggerHitReaction(isHeadshot, maxSalud > 0f ? salud / maxSalud : 0f);

            EnemyAI ai = GetComponent<EnemyAI>();
            if (ai != null)
            {
                ai.AlertToPlayer();
                ai.TriggerHitStagger(isHeadshot ? 0.24f : 0.14f);
            }

            if (GameManager.Instance != null)
            {
                string prefix = isHeadshot ? "¡TIRO EN LA CABEZA (x2)! " : "";
                GameManager.Instance.ShowMessage($"{prefix}{enemyName}: {salud:0}/{maxSalud:0}", 1.2f);
            }
        }
    }

    private void TriggerHitFlash()
    {
        if (bodyRenderers == null || bodyRenderers.Length == 0) return;
        if (flashCoroutine != null) StopCoroutine(flashCoroutine);
        flashCoroutine = StartCoroutine(HitFlashRoutine());
    }

    private IEnumerator HitFlashRoutine()
    {
        Color flashCol = new Color(1.6f, 0.42f, 0.15f, 1f);
        ApplyEmissionFlash(flashCol);
        yield return new WaitForSeconds(0.085f);
        ApplyEmissionFlash(Color.black);
        flashCoroutine = null;
    }

    private void ApplyEmissionFlash(Color col)
    {
        if (bodyRenderers == null || flashBlock == null) return;
        foreach (Renderer r in bodyRenderers)
        {
            if (r == null) continue;
            if (!emissionEnabledForFlash)
            {
                foreach (Material mat in r.materials)
                {
                    if (mat != null)
                    {
                        mat.EnableKeyword("_EMISSION");
                        instancedFlashMaterials.Add(mat);
                    }
                }
            }
            r.GetPropertyBlock(flashBlock);
            flashBlock.SetColor(EmissionColorId, col);
            r.SetPropertyBlock(flashBlock);
        }
        emissionEnabledForFlash = true;
    }

    private void Morir(bool byHeadshot = false, bool instantSniperHeadshot = false)
    {
        isDead = true;

        GameManager.Instance?.TriggerHitmarker(isKill: true, isHeadshot: byHeadshot);
        if (byHeadshot)
            SoundManager.Instance?.PlayHeadshotKill();
        else
            SoundManager.Instance?.PlayHitmarker(isKill: true);

        if (isHorrorCreature)
            SoundManager.Instance?.PlayMonsterDeath(transform.position);
        else
            SoundManager.Instance?.PlaySoldierDeathScream(transform.position);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddKill();
            PlayerUpgrades.Instance?.RegisterKill();
            int coinMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.CoinMultiplier : 1;
            int headshotBonus = instantSniperHeadshot ? 2 : (byHeadshot ? 1 : 0);
            int totalReward = (coinReward + headshotBonus) * coinMult;
            if (totalReward > 0)
                GameManager.Instance.AddCoin(totalReward);

            // 28% de probabilidad de soltar un Orbe de Bonificación temporal (Doble Monedas, Furia, Adrenalina o Escudo)
            if (UnityEngine.Random.value <= 0.28f)
                PowerUpPickup.SpawnRandomDrop(transform.position);

            if (instantSniperHeadshot)
            {
                GameManager.Instance.ShowCombatCallout(
                    "¡BAJA INSTANTÁNEA!",
                    $"TIRO A LA CABEZA  |  FRANCOTIRADOR M107  (+{totalReward} MONEDAS)",
                    new Color(1f, 0.78f, 0.16f)
                );
            }
            else if (byHeadshot)
            {
                GameManager.Instance.ShowCombatCallout(
                    "¡TIRO A LA CABEZA!",
                    $"{enemyName.ToUpperInvariant()} ELIMINADO  (+{totalReward} MONEDAS)",
                    new Color(1f, 0.42f, 0.24f)
                );
            }
            else
            {
                string rewardMsg = totalReward > 0 ? $" (+{totalReward} monedas)" : "";
                GameManager.Instance.ShowMessage($"¡{enemyName} eliminado!{rewardMsg}", 2f);
            }
        }

        if (deathEffectPrefab != null)
        {
            GameObject fx = Instantiate(deathEffectPrefab, transform.position + Vector3.up, Quaternion.identity);
            Destroy(fx, 2f);
        }

        // Estallido y charco de sangre al morir el enemigo
        BloodFXManager.EnsureInstance().SpawnBloodBurst(transform.position + Vector3.up * 1.15f, -transform.forward + Vector3.up * 0.3f, byHeadshot ? 28 : 20, heavy: true);
        BloodFXManager.EnsureInstance().SpawnGroundBloodDrip(transform.position, isHorrorCreature ? 1.85f : 1.35f);

        OnEnemyDied?.Invoke(this);

        // Desactivar IA, navegación, barra de vida y colisionadores al instante para que no estorbe
        EnemyAI ai = GetComponent<EnemyAI>();
        if (ai != null) ai.enabled = false;

        HorrorCreatureAI creatureAI = GetComponent<HorrorCreatureAI>();
        if (creatureAI != null)
        {
            creatureAI.PlayDeathAnimation(byHeadshot);
        }

        EnemyProceduralAnimator procAnim = GetComponent<EnemyProceduralAnimator>();

        NavMeshAgent agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            agent.enabled = false;
        }

        foreach (Collider col in GetComponentsInChildren<Collider>(true))
            col.enabled = false;

        if (healthBar != null)
            healthBar.gameObject.SetActive(false);

        if (isHorrorCreature && creatureAI != null)
        {
            // HorrorCreatureAI gestiona su animación Death + retroceso + hundimiento + Destroy
        }
        else if (procAnim != null && procAnim.CanAnimateDeath)
        {
            // Mantener EnemyProceduralAnimator activo para reproducir el desplome articulado multi-hueso + caída del arma
            procAnim.StartArticulatedDeath(byHeadshot);
            StartCoroutine(DestroyAfterSwatArticulatedDeathRoutine());
        }
        else
        {
            StartCoroutine(DeathFallRoutine());
        }
    }

    private IEnumerator DestroyAfterSwatArticulatedDeathRoutine()
    {
        yield return new WaitForSeconds(2.62f);
        Destroy(gameObject);
    }

    private IEnumerator DeathFallRoutine()
    {
        Quaternion startRot = transform.rotation;
        Quaternion fallRot = startRot * Quaternion.Euler(-84f, UnityEngine.Random.Range(-14f, 14f), 0f);
        Vector3 startPos = transform.position;
        Vector3 endPos = new Vector3(startPos.x, startPos.y + 0.14f, startPos.z);

        float dur = 0.42f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float ease = k * k;
            transform.rotation = Quaternion.Slerp(startRot, fallRot, ease);
            transform.position = Vector3.Lerp(startPos, endPos, ease);
            yield return null;
        }

        yield return new WaitForSeconds(1.85f);
        BloodFXManager.EnsureInstance().SpawnDeathDissolvePuff(transform.position, isMonster: false);
        Destroy(gameObject);
    }

    public void SuppressDeathEvent()
    {
        isDead = true;
    }

    void OnDestroy()
    {
        for (int i = 0; i < instancedFlashMaterials.Count; i++)
        {
            if (instancedFlashMaterials[i] != null)
                Destroy(instancedFlashMaterials[i]);
        }
        instancedFlashMaterials.Clear();

        if (!isDead && !applicationQuitting && gameObject.scene.isLoaded)
        {
            isDead = true;
            OnEnemyDied?.Invoke(this);
        }
    }
}
