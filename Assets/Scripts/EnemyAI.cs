using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IA del enemigo SWAT: patrulla calmada en su planta, detección estable al pecho del jugador,
/// histéresis de estados (evita frenazos/arranques bruscos), combate a distancia y cuerpo a cuerpo.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAI : MonoBehaviour
{
    public enum EnemyState
    {
        Patrullar,
        Perseguir,
        Atacar
    }

    [Header("Estado y Referencias")]
    public EnemyState currentState = EnemyState.Patrullar;
    public NavMeshAgent agent;
    public Transform player;
    public Transform eyePoint;

    [Header("Velocidades Suaves")]
    public float patrolSpeed = 1.65f;
    public float chaseSpeed = 3.85f;
    public float speedTransitionRate = 4f;

    [Header("Percepción (Raycast)")]
    public float visionRange = 52f;
    public float eyeHeightOffset = 1.55f;

    [Header("Patrulla")]
    public bool enablePatrol = true;
    public float patrolRadius = 5.5f;
    public float patrolWaitTime = 3.2f;

    [Header("Ataque Cuerpo a Cuerpo (Trigger)")]
    public float contactDamage = 20f;
    public float meleeCooldown = 1.5f;

    [Header("Ataque a Distancia (Arma 3D + Proyectil)")]
    public bool canShoot = true;
    public float shootRange = 30f;
    public float shootExitBuffer = 3.5f;
    public GameObject bulletPrefab;
    public Transform firePoint;
    public float bulletSpeed = 42f;
    public float bulletDamage = 15f;
    public float fireInterval = 1.4f;
    public float aimSpread = 2.5f;
    public Light muzzleLight;

    private Vector3 spawnPosition;
    private float patrolTimer = 0f;
    private float currentPatrolWait = 2.5f;
    private float lastMeleeTime = -999f;
    private float lastShootTime = -999f;
    private float loseSightTimer = 0f;
    private readonly RaycastHit[] visionHitsBuffer = new RaycastHit[16];
    private float timeSinceLostSight = 0f;
    private float repathTimer = 0f;
    private float patrolStuckTimer = 0f;
    private float lastAlertVoiceTime = -10f;
    private float hitStaggerTimer = 0f;
    private const float MemoryDuration = 4.5f;
    private const float AttackSightGrace = 0.85f;
    private EnemyProceduralAnimator proceduralAnimator;
    private CharacterController playerController;
    private float nextNavMeshRecoverTime = 0f;

    void Start()
    {
        // Garantizar detección y alcance efectivos incluso en prefabs previos
        visionRange = Mathf.Max(visionRange, 48f);
        shootRange = Mathf.Max(shootRange, bulletSpeed >= 65f ? 46f : (bulletSpeed >= 50f ? 32f : 26f));
        chaseSpeed = Mathf.Max(chaseSpeed, 3.6f);

        spawnPosition = transform.position;
        proceduralAnimator = GetComponent<EnemyProceduralAnimator>();
        // Empezar a patrullar pronto al iniciar la partida (no quedarse inmóvil varios segundos)
        currentPatrolWait = Random.Range(0.35f, 1.35f);

        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (agent != null)
        {
            agent.updatePosition = true;
            agent.updateRotation = true;

            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 6f, NavMesh.AllAreas))
            {
                agent.Warp(startHit.position);
                spawnPosition = startHit.position;
            }

            agent.acceleration = 5.5f;
            agent.angularSpeed = 200f;
            agent.autoBraking = true;
            agent.speed = patrolSpeed;
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            // CRÍTICO: Interpolate pelea con NavMeshAgent y causa congelamientos/vibraciones!
            rb.interpolation = RigidbodyInterpolation.None;
        }

        if (player == null)
        {
            PlayerController pc = FindAnyObjectByType<PlayerController>();
            if (pc != null)
            {
                player = pc.transform;
                playerController = pc.GetComponent<CharacterController>();
            }
            else
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null)
                {
                    player = playerObj.transform;
                    playerController = playerObj.GetComponent<CharacterController>();
                }
            }
        }
        else
        {
            playerController = player.GetComponent<CharacterController>();
        }

        if (muzzleLight != null)
            muzzleLight.enabled = false;
    }

    private Vector3 GetPlayerTargetCenter()
    {
        if (player == null) return transform.position + transform.forward * 5f;
        if (playerController != null)
            return player.TransformPoint(playerController.center) + Vector3.up * 0.15f;
        return player.position + Vector3.up * 1.0f;
    }

    void Update()
    {
        if (player == null)
        {
            if (agent != null && agent.isOnNavMesh && !agent.isStopped)
                agent.isStopped = true;
            return;
        }
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
        {
            if (agent != null && agent.isOnNavMesh && !agent.isStopped)
                agent.isStopped = true;
            return;
        }

        if (agent != null && agent.enabled && !agent.isOnNavMesh && Time.time >= nextNavMeshRecoverTime)
        {
            nextNavMeshRecoverTime = Time.time + 0.6f;
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit recoverHit, 8f, NavMesh.AllAreas))
                agent.Warp(recoverHit.position);
        }

        if (hitStaggerTimer > 0f)
        {
            hitStaggerTimer -= Time.deltaTime;
            if (agent != null && agent.isOnNavMesh)
                agent.isStopped = true;
            return;
        }

        EnemyState previousState = currentState;
        float distancia = Vector3.Distance(transform.position, player.position);
        bool veAlJugador = CanSeePlayer(distancia);

        if (veAlJugador)
        {
            loseSightTimer = MemoryDuration;
            timeSinceLostSight = 0f;

            // Histéresis para no alternar frenéticamente entre Atacar y Perseguir en el borde del rango
            float effectiveShootRange = currentState == EnemyState.Atacar
                ? shootRange + shootExitBuffer
                : shootRange;

            if (canShoot && distancia <= effectiveShootRange)
                currentState = EnemyState.Atacar;
            else
                currentState = EnemyState.Perseguir;

            if (previousState == EnemyState.Patrullar && Time.time - lastAlertVoiceTime >= 8f)
            {
                lastAlertVoiceTime = Time.time;
                SoundManager.Instance?.PlaySoldierAlert(transform.position);
            }
        }
        else
        {
            // Conciencia auditiva/táctica a corta distancia si está al mismo nivel
            if (distancia <= 13.5f && Mathf.Abs(player.position.y - transform.position.y) <= 3.2f)
            {
                loseSightTimer = Mathf.Max(loseSightTimer, 3.5f);
            }

            timeSinceLostSight += Time.deltaTime;

            // Mantener estado Atacar un instante si un poste/bordillo tapó la visión un frame
            if (currentState == EnemyState.Atacar && timeSinceLostSight < AttackSightGrace && distancia <= shootRange + shootExitBuffer)
            {
                // Mantener postura de combate mirando hacia el jugador
            }
            else if (loseSightTimer > 0f)
            {
                loseSightTimer -= Time.deltaTime;
                currentState = EnemyState.Perseguir;
            }
            else
            {
                currentState = EnemyState.Patrullar;
            }
        }

        switch (currentState)
        {
            case EnemyState.Patrullar:
                Patrullar();
                break;

            case EnemyState.Perseguir:
                PerseguirJugador();
                break;

            case EnemyState.Atacar:
                AtacarADistancia(veAlJugador);
                break;
        }
    }

    private bool CanSeePlayer(float distancia)
    {
        if (distancia >= visionRange) return false;

        Vector3 origin = eyePoint != null
            ? eyePoint.position
            : transform.position + Vector3.up * eyeHeightOffset;

        Vector3 headTarget = player.position + Vector3.up * 1.52f;
        if (HasSightLineTo(origin, headTarget, visionRange))
            return true;

        Vector3 chestTarget = GetPlayerTargetCenter();
        return HasSightLineTo(origin, chestTarget, visionRange);
    }

    private bool HasSightLineTo(Vector3 origin, Vector3 target, float maxDist)
    {
        Vector3 delta = target - origin;
        float dist = delta.magnitude;
        if (dist <= 0.1f) return true;
        if (dist > maxDist) return false;

        Vector3 direccion = delta / dist;
        int hitCount = Physics.RaycastNonAlloc(origin, direccion, visionHitsBuffer, maxDist, ~0, QueryTriggerInteraction.Ignore);
        float closestDist = float.MaxValue;
        int closestIdx = -1;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = visionHitsBuffer[i];
            if (hit.collider == null || hit.transform.IsChildOf(transform))
                continue;
            // Ignorar aliados y proyectiles para que no bloqueen la línea de visión del escuadrón
            if (hit.collider.GetComponentInParent<EnemyHealth>() != null ||
                hit.collider.GetComponentInParent<Bullet>() != null ||
                hit.collider.GetComponentInParent<Grenade>() != null)
                continue;

            if (hit.distance < closestDist)
            {
                closestDist = hit.distance;
                closestIdx = i;
            }
        }

        if (closestIdx >= 0)
        {
            RaycastHit hit = visionHitsBuffer[closestIdx];
            if (hit.collider.CompareTag("Player") || hit.collider.GetComponentInParent<PlayerController>() != null)
            {
                Debug.DrawLine(origin, hit.point, Color.green);
                return true;
            }

            Debug.DrawLine(origin, hit.point, Color.red);
            return false;
        }

        return false;
    }

    private void Patrullar()
    {
        if (!enablePatrol || agent == null || !agent.isOnNavMesh)
            return;

        agent.isStopped = false;
        // CRÍTICO: stoppingDistance corto al patrullar para que SIEMPRE alcance su destino y elija el siguiente
        agent.stoppingDistance = 0.25f;
        agent.speed = Mathf.MoveTowards(agent.speed, patrolSpeed, Time.deltaTime * speedTransitionRate);

        bool arrived = !agent.pathPending && (!agent.hasPath || agent.remainingDistance <= 0.65f);
        if (!arrived && agent.hasPath && !agent.pathPending && agent.velocity.sqrMagnitude < 0.02f)
        {
            patrolStuckTimer += Time.deltaTime;
            if (patrolStuckTimer > 2.0f)
            {
                patrolStuckTimer = 0f;
                agent.ResetPath();
                arrived = true;
            }
        }
        else
        {
            patrolStuckTimer = 0f;
        }

        if (arrived)
        {
            patrolTimer += Time.deltaTime;
            if (patrolTimer >= currentPatrolWait)
            {
                patrolTimer = 0f;
                currentPatrolWait = Random.Range(patrolWaitTime * 0.75f, patrolWaitTime * 1.35f);

                // Elegir un punto de patrulla alcanzable en el MISMO nivel/planta (sin atascos contra muros)
                NavMeshPath testPath = new NavMeshPath();
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    Vector2 rnd = Random.insideUnitCircle * patrolRadius;
                    if (rnd.sqrMagnitude < 0.01f) rnd = Vector2.right;
                    if (rnd.magnitude < 1.5f) rnd = rnd.normalized * 2.2f;
                    Vector3 candidate = spawnPosition + new Vector3(rnd.x, 0f, rnd.y);
                    if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
                    {
                        if (Mathf.Abs(navHit.position.y - spawnPosition.y) <= 1.6f &&
                            agent.CalculatePath(navHit.position, testPath) &&
                            testPath.status == NavMeshPathStatus.PathComplete)
                        {
                            agent.SetPath(testPath);
                            break;
                        }
                    }
                }
            }
        }
    }

    private void PerseguirJugador()
    {
        if (agent == null || !agent.isOnNavMesh) return;

        agent.isStopped = false;
        agent.stoppingDistance = 1.6f;
        agent.speed = Mathf.MoveTowards(agent.speed, chaseSpeed, Time.deltaTime * speedTransitionRate);

        // Recalcular ruta cada 0.25s en vez de cada frame para un movimiento estable sin tirones
        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = 0.25f;
            agent.SetDestination(player.position);
        }
    }

    private void AtacarADistancia(bool hasLineOfSight)
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.speed = Mathf.MoveTowards(agent.speed, patrolSpeed, Time.deltaTime * speedTransitionRate);
        }

        Vector3 lookDir = player.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 6.5f);
        }

        if (hasLineOfSight && Time.time - lastShootTime >= fireInterval)
        {
            lastShootTime = Time.time;
            DispararProyectil();
        }
    }

    public void AlertToPlayer(bool propagateToSquad = true)
    {
        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null) player = playerObj.transform;
        }

        loseSightTimer = Mathf.Max(loseSightTimer, 10f);
        timeSinceLostSight = 0f;
        if (currentState == EnemyState.Patrullar)
            currentState = EnemyState.Perseguir;

        if (propagateToSquad)
        {
            EnemyAI[] squad = FindObjectsByType<EnemyAI>();
            foreach (EnemyAI ally in squad)
            {
                if (ally == null || ally == this) continue;
                if (Vector3.Distance(transform.position, ally.transform.position) <= 20f)
                    ally.AlertToPlayer(false);
            }
        }
    }

    public void TriggerHitStagger(float duration)
    {
        hitStaggerTimer = Mathf.Max(hitStaggerTimer, duration);
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null) return;

        if (muzzleLight != null)
            StartCoroutine(FlashMuzzle());

        if (proceduralAnimator != null)
            proceduralAnimator.TriggerShootRecoil();

        SoundManager.Instance?.PlayEnemyShot(firePoint.position, isSniper: bulletSpeed >= 65f);

        Vector3 targetPos = GetPlayerTargetCenter();
        Vector3 dir = (targetPos - firePoint.position).normalized;

        if (aimSpread > 0.01f)
        {
            dir = (Quaternion.Euler(
                Random.Range(-aimSpread, aimSpread),
                Random.Range(-aimSpread, aimSpread),
                0f) * dir).normalized;
        }

        Quaternion rot = Quaternion.LookRotation(dir);
        GameObject currentBullet = Instantiate(bulletPrefab, firePoint.position + dir * 0.15f, rot);

        Collider[] enemyCols = GetComponentsInChildren<Collider>();
        Collider bulletCol = currentBullet.GetComponent<Collider>();
        if (bulletCol != null)
        {
            foreach (Collider enemyCol in enemyCols)
            {
                if (!enemyCol.isTrigger)
                    Physics.IgnoreCollision(enemyCol, bulletCol);
            }
        }

        Bullet bulletScript = currentBullet.GetComponent<Bullet>();
        if (bulletScript != null)
        {
            bulletScript.damage = bulletDamage;
            bulletScript.targetTag = "Player";
            bulletScript.shooterRoot = transform.root;
        }

        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = dir * bulletSpeed;
        }
    }

    void OnDisable()
    {
        if (muzzleLight != null)
            muzzleLight.enabled = false;
    }

    private IEnumerator FlashMuzzle()
    {
        muzzleLight.enabled = true;
        yield return new WaitForSeconds(0.06f);
        if (muzzleLight != null)
            muzzleLight.enabled = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        TryContactDamage(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryContactDamage(other);
    }

    private void TryContactDamage(Collider other)
    {
        if (!enabled) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive) return;
        if (Time.time - lastMeleeTime < meleeCooldown) return;

        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null)
        {
            lastMeleeTime = Time.time;
            PlayerHealth playerHealth = other.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null)
                playerHealth.RecibirDaño(contactDamage, bleedChance: 0.35f, damageSourcePos: transform.position);
        }
    }
}
