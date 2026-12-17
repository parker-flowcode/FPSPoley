using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Granada explosiva RGD-5 con mecha temporizada, luz parpadeante,
/// daño en área con atenuación por distancia y empuje físico.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Grenade : MonoBehaviour
{
    [Header("Explosión")]
    public float fuseTime = 2.4f;
    public float explosionRadius = 11f;
    public float maxDamage = 175f;
    [Range(0f, 1f)] public float selfDamageMultiplier = 0.30f;
    public float explosionForce = 16f;

    [Header("Feedback Visual y Audio")]
    public GameObject explosionEffectPrefab;
    public float explosionFxScale = 3.2f;
    public Light fuseLight;
    public AudioClip explosionSound;
    [Range(0f, 1f)] public float explosionVolume = 0.9f;

    private float elapsed = 0f;
    private bool hasExploded = false;

    void Awake()
    {
        if (explosionRadius < 10.5f) explosionRadius = 11f;
        if (maxDamage < 165f) maxDamage = 175f;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    void Update()
    {
        if (hasExploded) return;

        elapsed += Time.deltaTime;

        if (fuseLight != null)
        {
            // Parpadeo progresivamente más rápido al acercarse la detonación
            float progress = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, fuseTime));
            float freq = Mathf.Lerp(5f, 22f, progress);
            fuseLight.enabled = Mathf.Sin(elapsed * freq * Mathf.PI) > 0f;
        }

        if (elapsed >= fuseTime)
        {
            Explode();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (hasExploded) return;
        SoundManager.Instance?.PlayGrenadeBounce(transform.position, collision.relativeVelocity.magnitude);
    }

    public void Explode()
    {
        if (hasExploded) return;
        hasExploded = true;

        Vector3 center = transform.position;
        Vector3 blastOrigin = center + Vector3.up * 0.25f;
        Collider[] hits = Physics.OverlapSphere(center, explosionRadius, ~0, QueryTriggerInteraction.Ignore);

        HashSet<EnemyHealth> damagedEnemies = new HashSet<EnemyHealth>();
        HashSet<PlayerHealth> damagedPlayers = new HashSet<PlayerHealth>();
        int enemiesHit = 0;

        foreach (Collider col in hits)
        {
            Vector3 closest = (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
                ? col.ClosestPoint(center)
                : col.bounds.ClosestPoint(center);
            float dist = Vector3.Distance(center, closest);
            // Daño en área dependiente de la distancia: letal en el epicentro (<= 2.6m) y caída progresiva hasta el borde
            float innerKillRadius = 2.6f;
            float distNorm = Mathf.InverseLerp(innerKillRadius, explosionRadius, dist);
            float falloff = Mathf.Lerp(1f, 0.18f, distNorm * distNorm * 0.55f + distNorm * 0.45f);
            float dmg = maxDamage * falloff;

            EnemyHealth enemy = col.GetComponentInParent<EnemyHealth>();
            if (enemy != null && damagedEnemies.Add(enemy))
            {
                if (!IsBlastOccluded(blastOrigin, enemy.transform.position + Vector3.up * 1.0f, enemy.transform))
                {
                    enemy.RecibirDaño(dmg);
                    enemiesHit++;
                }
            }

            PlayerHealth player = col.GetComponentInParent<PlayerHealth>();
            if (player != null && damagedPlayers.Add(player))
            {
                if (!IsBlastOccluded(blastOrigin, player.transform.position + Vector3.up * 1.0f, player.transform))
                {
                    float selfDmg = dmg * selfDamageMultiplier;
                    if (selfDmg >= 1f)
                        player.RecibirDaño(selfDmg, bleedChance: 0.35f, damageSourcePos: center);
                }
            }

            Rigidbody rb = col.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.gameObject != gameObject)
            {
                rb.AddExplosionForce(explosionForce, center, explosionRadius, 1.2f, ForceMode.Impulse);
            }
        }

        BloodFXManager.EnsureInstance().SpawnExplosionFX(center, explosionRadius * 0.85f);

        if (explosionEffectPrefab != null)
        {
            GameObject fx = Instantiate(explosionEffectPrefab, center, Quaternion.identity);
            fx.transform.localScale = Vector3.one * explosionFxScale;
            Destroy(fx, 2.5f);
        }

        SpawnExplosionFlash(center);

        if (explosionSound != null)
            AudioSource.PlayClipAtPoint(explosionSound, center, explosionVolume);
        else
            SoundManager.Instance?.PlayExplosion(center);

        if (enemiesHit > 0 && GameManager.Instance != null)
            GameManager.Instance.ShowMessage($"¡Granada impactó a {enemiesHit} enemigos!", 1.8f);

        Destroy(gameObject);
    }

    private bool IsBlastOccluded(Vector3 origin, Vector3 targetPos, Transform targetRoot)
    {
        Vector3 dir = targetPos - origin;
        float dist = dir.magnitude;
        if (dist <= 0.15f) return false;

        RaycastHit[] hits = Physics.RaycastAll(origin, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (targetRoot != null && h.collider.transform.IsChildOf(targetRoot)) continue;
            if (h.collider.GetComponentInParent<Bullet>() != null ||
                h.collider.GetComponentInParent<Grenade>() != null ||
                h.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            return true;
        }
        return false;
    }

    private void SpawnExplosionFlash(Vector3 pos)
    {
        GameObject flashObj = new GameObject("GrenadeExplosionFlash");
        flashObj.transform.position = pos + Vector3.up * 0.4f;
        Light flash = flashObj.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(1f, 0.55f, 0.15f);
        flash.intensity = 18f;
        flash.range = explosionRadius * 1.6f;
        Destroy(flashObj, 0.22f);
    }
}
