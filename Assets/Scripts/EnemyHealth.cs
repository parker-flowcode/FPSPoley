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
    public float maxSalud = 100f;
    public float salud = 100f;

    [Header("Recompensa al Eliminar")]
    public int coinReward = 2;

    [Header("Referencias y Efectos")]
    public EnemyHealthBar healthBar;
    public GameObject deathEffectPrefab;

    private bool isDead = false;
    private bool emissionEnabledForFlash = false;
    private Renderer[] bodyRenderers;
    private MaterialPropertyBlock flashBlock;
    private Coroutine flashCoroutine;
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    void Start()
    {
        if (maxSalud <= 0f) maxSalud = salud;
        salud = maxSalud;

        if (healthBar == null)
            healthBar = GetComponentInChildren<EnemyHealthBar>(true);

        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);

        bodyRenderers = GetComponentsInChildren<Renderer>(true);
        flashBlock = new MaterialPropertyBlock();
    }

    public void RecibirDaño(float cantidad)
    {
        if (isDead) return;

        salud = Mathf.Max(0f, salud - cantidad);

        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);

        if (salud <= 0f)
        {
            Morir();
        }
        else
        {
            GameManager.Instance?.TriggerHitmarker(isKill: false);
            SoundManager.Instance?.PlayHitmarker(isKill: false);
            TriggerHitFlash();

            EnemyAI ai = GetComponent<EnemyAI>();
            if (ai != null) ai.AlertToPlayer();

            if (GameManager.Instance != null)
                GameManager.Instance.ShowMessage($"¡{enemyName} herido! ({salud:0}/{maxSalud:0})", 1.1f);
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
                    if (mat != null) mat.EnableKeyword("_EMISSION");
            }
            r.GetPropertyBlock(flashBlock);
            flashBlock.SetColor(EmissionColorId, col);
            r.SetPropertyBlock(flashBlock);
        }
        emissionEnabledForFlash = true;
    }

    private void Morir()
    {
        isDead = true;

        GameManager.Instance?.TriggerHitmarker(isKill: true);
        SoundManager.Instance?.PlayHitmarker(isKill: true);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddKill();
            if (coinReward > 0)
                GameManager.Instance.AddCoin(coinReward);

            string rewardMsg = coinReward > 0 ? $" (+{coinReward} monedas)" : "";
            GameManager.Instance.ShowMessage($"¡{enemyName} eliminado!{rewardMsg}", 2f);
        }

        if (deathEffectPrefab != null)
        {
            GameObject fx = Instantiate(deathEffectPrefab, transform.position + Vector3.up, Quaternion.identity);
            Destroy(fx, 2f);
        }

        OnEnemyDied?.Invoke(this);

        // Desactivar IA, navegación, barra de vida y colisionadores al instante para que no estorbe
        EnemyAI ai = GetComponent<EnemyAI>();
        if (ai != null) ai.enabled = false;

        EnemyProceduralAnimator procAnim = GetComponent<EnemyProceduralAnimator>();
        if (procAnim != null) procAnim.enabled = false;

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

        StartCoroutine(DeathFallRoutine());
    }

    private IEnumerator DeathFallRoutine()
    {
        Quaternion startRot = transform.rotation;
        Quaternion fallRot = startRot * Quaternion.Euler(-84f, UnityEngine.Random.Range(-18f, 18f), 0f);
        Vector3 startPos = transform.position;
        Vector3 endPos = startPos + Vector3.down * 0.22f - transform.forward * 0.45f;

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

        yield return new WaitForSeconds(0.35f);
        Destroy(gameObject);
    }
}
