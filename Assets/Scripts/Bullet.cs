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
    [HideInInspector] public Vector3 spawnOrigin;
    [HideInInspector] public bool hasSpawnOrigin = false;

    private static MaterialPropertyBlock sharedPropBlock;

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

        // Comprobar primero si hay un muro o personaje entre la cámara/origen y la posición inicial de la bala
        if (hasSpawnOrigin)
        {
            Vector3 seg = transform.position - spawnOrigin;
            float segDist = seg.magnitude;
            if (segDist > 0.01f)
            {
                RaycastHit[] segHits = Physics.RaycastAll(spawnOrigin, seg / segDist, segDist, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(segHits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit h in segHits)
                {
                    if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                    if (shooterRoot != null && h.collider.transform.IsChildOf(shooterRoot)) continue;
                    if (h.collider.GetComponentInParent<Bullet>() != null || h.collider.GetComponentInParent<Grenade>() != null) continue;

                    HandleImpact(h.collider, h.point, h.normal);
                    return;
                }
            }
        }

        Collider[] overlaps = Physics.OverlapSphere(transform.position, sweepRadius + 0.08f, ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider col in overlaps)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (shooterRoot != null && col.transform.IsChildOf(shooterRoot)) continue;
            if (col.GetComponentInParent<Bullet>() != null) continue;

            HandleImpact(col, transform.position, -transform.forward);
            return;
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
                if (sharedPropBlock == null) sharedPropBlock = new MaterialPropertyBlock();
                rend.GetPropertyBlock(sharedPropBlock);
                sharedPropBlock.SetColor("_BaseColor", chosenColor);
                sharedPropBlock.SetColor("_Color", chosenColor);
                sharedPropBlock.SetColor("_EmissionColor", chosenColor * 2f);
                rend.SetPropertyBlock(sharedPropBlock);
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
            var damagedPlayers = new System.Collections.Generic.HashSet<PlayerHealth>();
            Vector3 blastOrigin = hitPoint + hitNormal * 0.12f;

            foreach (Collider col in blastHits)
            {
                EnemyHealth enemy = col.GetComponentInParent<EnemyHealth>();
                if (enemy != null && damaged.Add(enemy))
                {
                    Vector3 targetChest = enemy.transform.position + Vector3.up * 1.0f;
                    if (!IsBlastOccluded(blastOrigin, targetChest, enemy.transform))
                    {
                        float dist = Vector3.Distance(hitPoint, targetChest);
                        float falloff = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(dist / explosionRadius));
                        enemy.RecibirDaño(damage * falloff, false, false);
                        BloodFXManager.EnsureInstance().SpawnBloodBurst(targetChest, Vector3.up, 16, heavy: true);
                    }
                }

                PlayerHealth player = col.GetComponentInParent<PlayerHealth>();
                if (player != null && damagedPlayers.Add(player))
                {
                    Vector3 playerChest = player.transform.position + Vector3.up * 1.0f;
                    if (!IsBlastOccluded(blastOrigin, playerChest, player.transform))
                    {
                        float dist = Vector3.Distance(hitPoint, playerChest);
                        float falloff = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(dist / explosionRadius));
                        float selfDmg = damage * falloff * 0.30f;
                        if (selfDmg >= 1f)
                            player.RecibirDaño(selfDmg, bleedChance: 0.25f, damageSourcePos: hitPoint);
                    }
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
            if (h.collider.GetComponentInParent<Bullet>() != null || h.collider.GetComponentInParent<Grenade>() != null) continue;
            return true;
        }
        return false;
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
