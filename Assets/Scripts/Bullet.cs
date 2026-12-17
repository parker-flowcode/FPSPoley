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
    private Rigidbody cachedRb;
    private ParticleSystem rocketExhaustParticles;

    void Awake()
    {
        cachedRb = GetComponent<Rigidbody>();
        if (cachedRb != null)
        {
            cachedRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            cachedRb.interpolation = RigidbodyInterpolation.Interpolate;
        }
        previousPosition = transform.position;
    }

    void Start()
    {
        previousPosition = transform.position;
        if (isExplosive)
        {
            sweepRadius = Mathf.Max(sweepRadius, 0.26f);
            explosionRadius = Mathf.Max(explosionRadius, 8.0f);
            damage = Mathf.Max(damage, 210f);
            SphereCollider sc = GetComponent<SphereCollider>();
            if (sc != null) sc.radius = Mathf.Max(sc.radius, 0.18f);
            if (cachedRb != null) cachedRb.useGravity = false;
            EnsurePolygonRocketVisuals();
        }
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

        if (isExplosive && cachedRb != null)
        {
            // Trayectoria balística pesada realista para el cohete RPG + alineación en vuelo
            cachedRb.linearVelocity += Vector3.down * (3.2f * Time.fixedDeltaTime);
            if (cachedRb.linearVelocity.sqrMagnitude > 0.5f)
                transform.forward = cachedRb.linearVelocity.normalized;
        }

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
            DetachRocketExhaust();

            Collider[] blastHits = Physics.OverlapSphere(hitPoint, explosionRadius, ~0, QueryTriggerInteraction.Ignore);
            var damaged = new System.Collections.Generic.HashSet<EnemyHealth>();
            var damagedPlayers = new System.Collections.Generic.HashSet<PlayerHealth>();
            Vector3 blastOrigin = hitPoint + hitNormal * 0.14f;

            // Impacto directo garantizado al enemigo alcanzado sin chequeo de oclusión
            if (hitCollider != null)
            {
                EnemyHealth directEnemy = hitCollider.GetComponentInParent<EnemyHealth>();
                if (directEnemy != null && damaged.Add(directEnemy))
                {
                    Vector3 targetChest = directEnemy.transform.position + Vector3.up * 1.0f;
                    directEnemy.RecibirDaño(damage, false, false);
                    BloodFXManager.EnsureInstance().SpawnBloodBurst(targetChest, Vector3.up, 20, heavy: true);
                }
            }

            foreach (Collider col in blastHits)
            {
                EnemyHealth enemy = col.GetComponentInParent<EnemyHealth>();
                if (enemy != null && damaged.Add(enemy))
                {
                    Vector3 targetChest = enemy.transform.position + Vector3.up * 1.0f;
                    if (!IsBlastOccluded(blastOrigin, targetChest, enemy.transform))
                    {
                        float dist = Vector3.Distance(hitPoint, targetChest);
                        float falloff = Mathf.Lerp(1f, 0.40f, Mathf.Clamp01(dist / explosionRadius));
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
            if (h.collider.GetComponentInParent<Bullet>() != null ||
                h.collider.GetComponentInParent<Grenade>() != null ||
                h.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            return true;
        }
        return false;
    }

    private void DetachRocketExhaust()
    {
        if (rocketExhaustParticles == null)
        {
            Transform ex = transform.Find("PolygonRocketVisual/RocketExhaust");
            if (ex != null) rocketExhaustParticles = ex.GetComponent<ParticleSystem>();
        }
        if (rocketExhaustParticles != null)
        {
            GameObject exhaustObj = rocketExhaustParticles.gameObject;
            exhaustObj.transform.SetParent(null, true);
            rocketExhaustParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(exhaustObj, 2.0f);
            rocketExhaustParticles = null;
        }
    }

    private void EnsurePolygonRocketVisuals()
    {
        Transform existingVisual = transform.Find("PolygonRocketVisual");
        if (existingVisual != null)
        {
            Transform ex = existingVisual.Find("RocketExhaust");
            if (ex != null) rocketExhaustParticles = ex.GetComponent<ParticleSystem>();
            return;
        }

        // Ocultar cualquier malla heredada de bala normal (ej. SM_Bullet_01)
        foreach (MeshRenderer mr in GetComponentsInChildren<MeshRenderer>(true))
            mr.enabled = false;
        foreach (TrailRenderer tr in GetComponentsInChildren<TrailRenderer>(true))
            tr.enabled = false;

        GameObject visualRoot = new GameObject("PolygonRocketVisual");
        visualRoot.transform.SetParent(transform, false);
        visualRoot.transform.localPosition = Vector3.zero;
        visualRoot.transform.localRotation = Quaternion.identity;

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? litShader;
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlitShader;

        Material oliveMat = CreateRocketMat(litShader, new Color(0.24f, 0.30f, 0.18f), 0.28f, false);
        Material metalMat = CreateRocketMat(litShader, new Color(0.20f, 0.22f, 0.25f), 0.55f, false);
        Material redMat = CreateRocketMat(litShader, new Color(0.76f, 0.15f, 0.12f), 0.35f, false);
        Material flameMat = CreateRocketMat(unlitShader, new Color(1f, 0.58f, 0.12f), 0f, true);

        // Cuerpo cilíndrico militar
        CreateRocketPart(visualRoot.transform, "RocketBody", PrimitiveType.Cylinder,
            Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.14f, 0.34f, 0.14f), oliveMat);

        // Collarín metálico
        CreateRocketPart(visualRoot.transform, "RocketCollar", PrimitiveType.Cylinder,
            new Vector3(0f, 0f, 0.28f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.16f, 0.05f, 0.16f), metalMat);

        // Ojiva roja explosiva
        CreateRocketPart(visualRoot.transform, "RocketWarhead", PrimitiveType.Sphere,
            new Vector3(0f, 0f, 0.40f), Quaternion.identity, new Vector3(0.18f, 0.18f, 0.30f), redMat);

        // 4 aletas estabilizadoras traseras
        CreateRocketPart(visualRoot.transform, "RocketFins_H", PrimitiveType.Cube,
            new Vector3(0f, 0f, -0.28f), Quaternion.identity, new Vector3(0.34f, 0.025f, 0.16f), metalMat);
        CreateRocketPart(visualRoot.transform, "RocketFins_V", PrimitiveType.Cube,
            new Vector3(0f, 0f, -0.28f), Quaternion.identity, new Vector3(0.025f, 0.34f, 0.16f), metalMat);

        // Núcleo de llama trasera + luz dinámica
        CreateRocketPart(visualRoot.transform, "RocketFlame", PrimitiveType.Sphere,
            new Vector3(0f, 0f, -0.42f), Quaternion.identity, new Vector3(0.13f, 0.13f, 0.24f), flameMat);

        GameObject lightObj = new GameObject("RocketThrusterLight");
        lightObj.transform.SetParent(visualRoot.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 0f, -0.45f);
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.56f, 0.16f);
        l.intensity = 5.5f;
        l.range = 8f;

        // Estela gruesa naranja -> humo
        GameObject trailObj = new GameObject("RocketTrail");
        trailObj.transform.SetParent(visualRoot.transform, false);
        trailObj.transform.localPosition = new Vector3(0f, 0f, -0.42f);
        TrailRenderer trail = trailObj.AddComponent<TrailRenderer>();
        trail.time = 0.42f;
        trail.startWidth = 0.24f;
        trail.endWidth = 0.02f;
        trail.minVertexDistance = 0.08f;
        if (particleShader != null)
        {
            Material trailMat = new Material(particleShader);
            if (trailMat.HasProperty("_BaseColor")) trailMat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f, 0.85f));
            trail.sharedMaterial = trailMat;
        }
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.65f, 0.15f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 0.4f), new GradientColorKey(new Color(0.25f, 0.25f, 0.25f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) }
        );
        trail.colorGradient = tg;

        // Estela continua de humo y chispas en espacio mundial
        GameObject exhaustObj = new GameObject("RocketExhaust");
        exhaustObj.transform.SetParent(visualRoot.transform, false);
        exhaustObj.transform.localPosition = new Vector3(0f, 0f, -0.46f);
        ParticleSystem ps = exhaustObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 5f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.12f, 0.9f), new Color(0.32f, 0.32f, 0.32f, 0.78f));
        main.gravityModifier = -0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 55f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.05f;
        shape.rotation = new Vector3(0f, 180f, 0f);
        var rend = exhaustObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && particleShader != null)
        {
            Material pMat = new Material(particleShader);
            if (pMat.HasProperty("_BaseColor")) pMat.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.85f, 0.8f));
            rend.sharedMaterial = pMat;
        }
        ps.Play();
        rocketExhaustParticles = ps;
    }

    private static void CreateRocketPart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = localRot;
        part.transform.localScale = localScale;
        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Material CreateRocketMat(Shader shader, Color col, float smoothness, bool emissive)
    {
        if (shader == null) return null;
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emissive)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", col * 2.5f);
        }
        return m;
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
