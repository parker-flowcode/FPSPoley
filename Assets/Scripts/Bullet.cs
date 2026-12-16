using UnityEngine;

/// <summary>
/// Proyectil físico con detección continua + barrido SphereCast en FixedUpdate
/// (evita atravesar enemigos a alta velocidad), efectos de impacto y color por bando.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    [Header("Configuración")]
    public float vidaUtil = 3f;
    public float damage = 25f;
    public string targetTag = "Enemy";
    public float sweepRadius = 0.12f;

    [HideInInspector] public Transform shooterRoot;
    [HideInInspector] public bool isSniperBullet = false;

    [Header("Explosivo (Lanzacohetes)")]
    public bool isExplosive = false;
    public float explosionRadius = 6.5f;
    public GameObject explosionFxPrefab;

    [Header("Efectos de Impacto (opcionales)")]
    public GameObject impactEffectPrefab;
    public GameObject enemyImpactEffectPrefab;
    public float impactLifetime = 1.5f;
    public AudioClip impactSound;
    [Range(0f, 1f)] public float impactVolume = 0.7f;

    [Header("Color según origen (opcional)")]
    public bool tintByTeam = true;
    public bool tintMesh = false;
    public Color playerBulletColor = new Color(1f, 0.85f, 0.2f);
    public Color enemyBulletColor = new Color(1f, 0.2f, 0.2f);

    private bool hasImpacted = false;
    private bool playedWhiz = false;
    private Vector3 previousPosition;

    void Awake()
    {
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
        previousPosition = transform.position;
    }

    void Start()
    {
        previousPosition = transform.position;
        ApplyTeamVisuals();
        CheckPointBlankOverlap();
        Destroy(gameObject, vidaUtil);
    }

    private void CheckPointBlankOverlap()
    {
        if (hasImpacted) return;
        Collider[] overlaps = Physics.OverlapSphere(transform.position, sweepRadius + 0.08f, ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider col in overlaps)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (shooterRoot != null && col.transform.IsChildOf(shooterRoot)) continue;
            if (col.GetComponentInParent<Bullet>() != null) continue;

            // Solo resolver en Overlap inicial si ya nace dentro de un enemigo/jugador (disparo a quemarropa)
            if ((targetTag == "Enemy" && col.GetComponentInParent<EnemyHealth>() != null) ||
                (targetTag == "Player" && col.GetComponentInParent<PlayerHealth>() != null))
            {
                HandleImpact(col, transform.position, -transform.forward);
                return;
            }
        }
    }

    void FixedUpdate()
    {
        if (hasImpacted) return;

        Vector3 currentPos = transform.position;
        Vector3 delta = currentPos - previousPosition;
        float dist = delta.magnitude;

        if (dist > 0.001f)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                previousPosition,
                sweepRadius,
                delta.normalized,
                dist,
                ~0,
                QueryTriggerInteraction.Ignore
            );

            if (hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider == null || hit.collider.transform.IsChildOf(transform))
                        continue;
                    if (shooterRoot != null && hit.collider.transform.IsChildOf(shooterRoot))
                        continue;
                    if (hit.collider.GetComponentInParent<Bullet>() != null)
                        continue;

                    HandleImpact(hit.collider, hit.point, hit.normal);
                    return;
                }
            }
        }

        if (!playedWhiz && targetTag == "Player" && Camera.main != null)
        {
            if ((currentPos - Camera.main.transform.position).sqrMagnitude <= 2.6f * 2.6f)
            {
                playedWhiz = true;
                SoundManager.Instance?.PlayBulletWhiz(currentPos);
            }
        }

        previousPosition = currentPos;
    }

    private void ApplyTeamVisuals()
    {
        if (!tintByTeam) return;

        Color chosenColor = targetTag == "Player" ? enemyBulletColor : playerBulletColor;

        if (tintMesh)
        {
            Renderer rend = GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                rend.material.color = chosenColor;
                if (rend.material.HasProperty("_EmissionColor"))
                {
                    rend.material.EnableKeyword("_EMISSION");
                    rend.material.SetColor("_EmissionColor", chosenColor * 2f);
                }
            }
        }

        TrailRenderer trail = GetComponentInChildren<TrailRenderer>();
        if (trail != null)
        {
            trail.startColor = chosenColor;
            trail.endColor = new Color(chosenColor.r, chosenColor.g, chosenColor.b, 0f);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (hasImpacted) return;
        if (shooterRoot != null && collision.collider.transform.IsChildOf(shooterRoot))
            return;
        if (collision.collider.GetComponentInParent<Bullet>() != null)
            return;

        Vector3 hitPoint = transform.position;
        Vector3 hitNormal = -transform.forward;
        if (collision.contactCount > 0)
        {
            ContactPoint contact = collision.GetContact(0);
            hitPoint = contact.point;
            hitNormal = contact.normal;
        }

        HandleImpact(collision.collider, hitPoint, hitNormal);
    }

    private void HandleImpact(Collider hitCollider, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (hasImpacted) return;
        hasImpacted = true;

        bool hitCharacter = false;

        if (isExplosive)
        {
            Collider[] blastHits = Physics.OverlapSphere(hitPoint, explosionRadius, ~0, QueryTriggerInteraction.Ignore);
            var damaged = new System.Collections.Generic.HashSet<EnemyHealth>();
            foreach (Collider col in blastHits)
            {
                EnemyHealth enemy = col.GetComponentInParent<EnemyHealth>();
                if (enemy != null && damaged.Add(enemy))
                {
                    float dist = Vector3.Distance(hitPoint, enemy.transform.position + Vector3.up);
                    float falloff = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(dist / explosionRadius));
                    enemy.RecibirDaño(damage * falloff, false, false);
                    BloodFXManager.EnsureInstance().SpawnBloodBurst(enemy.transform.position + Vector3.up, Vector3.up, 16, heavy: true);
                    hitCharacter = true;
                }
            }
            BloodFXManager.EnsureInstance().SpawnExplosionFX(hitPoint, explosionRadius);
            if (explosionFxPrefab != null)
            {
                GameObject blast = Instantiate(explosionFxPrefab, hitPoint, Quaternion.identity);
                blast.transform.localScale = Vector3.one * 2.0f;
                Destroy(blast, 2.5f);
            }
            SoundManager.Instance?.PlayExplosion(hitPoint);
            Destroy(gameObject);
            return;
        }

        if (targetTag == "Enemy")
        {
            EnemyHealth enemy = hitCollider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                bool isHead = enemy.IsHeadHit(hitPoint);
                enemy.RecibirDaño(damage, isHead, isSniperBullet);
                BloodFXManager.EnsureInstance().SpawnBloodBurst(hitPoint, hitNormal, isHead ? 20 : 12, heavy: isHead || isSniperBullet);
                hitCharacter = true;
            }
        }
        else if (targetTag == "Player")
        {
            PlayerHealth player = hitCollider.GetComponentInParent<PlayerHealth>();
            if (player != null)
            {
                Vector3 srcPos = shooterRoot != null ? shooterRoot.position : hitPoint;
                player.RecibirDaño(damage, bleedChance: 0.30f, damageSourcePos: srcPos);
                hitCharacter = true;
            }
        }

        SpawnImpactFeedback(hitPoint, hitNormal, hitCharacter);
        Destroy(gameObject);
    }

    private void SpawnImpactFeedback(Vector3 hitPoint, Vector3 hitNormal, bool hitCharacter)
    {
        GameObject prefabToSpawn = hitCharacter && enemyImpactEffectPrefab != null
            ? enemyImpactEffectPrefab
            : impactEffectPrefab;

        if (prefabToSpawn != null)
        {
            Vector3 safeNormal = hitNormal.sqrMagnitude > 0.001f ? hitNormal : -transform.forward;
            GameObject fx = Instantiate(prefabToSpawn, hitPoint, Quaternion.LookRotation(safeNormal));
            Destroy(fx, impactLifetime);
        }

        if (impactSound != null)
        {
            AudioSource.PlayClipAtPoint(impactSound, hitPoint, impactVolume);
        }
        else if (hitCharacter)
        {
            SoundManager.Instance?.PlayFleshImpact(hitPoint);
        }
        else
        {
            SoundManager.Instance?.PlayBulletImpact(hitPoint);
        }
    }
}
