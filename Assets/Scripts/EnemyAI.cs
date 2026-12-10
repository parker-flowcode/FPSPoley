using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IA del enemigo armado: patrulla en zona, detección por Raycast, persecución con NavMeshAgent,
/// combate a distancia con proyectiles y ataque cuerpo a cuerpo por Trigger.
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

    [Header("Percepción (Raycast)")]
    public float visionRange = 28f;
    public float eyeHeightOffset = 1.45f;

    [Header("Patrulla")]
    public bool enablePatrol = true;
    public float patrolRadius = 8f;
    public float patrolWaitTime = 2.5f;

    [Header("Ataque Cuerpo a Cuerpo (Trigger)")]
    public float contactDamage = 20f;
    public float meleeCooldown = 1.5f;

    [Header("Ataque a Distancia (Arma 3D + Proyectil)")]
    public bool canShoot = true;
    public float shootRange = 16f;
    public GameObject bulletPrefab;
    public Transform firePoint;
    public float bulletSpeed = 42f;
    public float bulletDamage = 15f;
    public float fireInterval = 1.4f;
    public float aimSpread = 2.5f;
    public Light muzzleLight;

    private Vector3 spawnPosition;
    private float patrolTimer = 0f;
    private float lastMeleeTime = -999f;
    private float lastShootTime = -999f;
    private float loseSightTimer = 0f;
    private const float MemoryDuration = 4f;

    void Start()
    {
        spawnPosition = transform.position;

        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
                player = playerObj.transform;
        }

        if (muzzleLight != null)
            muzzleLight.enabled = false;
    }

    void Update()
    {
        if (player == null) return;
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            if (agent != null && agent.isOnNavMesh)
                agent.ResetPath();
            return;
        }

        float distancia = Vector3.Distance(transform.position, player.position);
        bool veAlJugador = CanSeePlayer(distancia);

        if (veAlJugador)
        {
            loseSightTimer = MemoryDuration;
            if (canShoot && distancia <= shootRange)
                currentState = EnemyState.Atacar;
            else
                currentState = EnemyState.Perseguir;
        }
        else
        {
            if (loseSightTimer > 0f)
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
                AtacarADistancia();
                break;
        }
    }

    private bool CanSeePlayer(float distancia)
    {
        Vector3 origin = eyePoint != null
            ? eyePoint.position
            : transform.position + Vector3.up * eyeHeightOffset;
        Vector3 target = player.position;
        Vector3 direccion = (target - origin).normalized;

        if (distancia < visionRange)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, direccion, visionRange, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(transform))
                    continue;

                if (hit.collider.CompareTag("Player") || hit.collider.GetComponentInParent<PlayerController>() != null)
                {
                    Debug.DrawLine(origin, hit.point, Color.green);
                    return true;
                }

                Debug.DrawLine(origin, hit.point, Color.red);
                return false;
            }
        }

        Debug.DrawLine(origin, origin + direccion * Mathf.Min(distancia, visionRange), Color.red);
        return false;
    }

    private void Patrullar()
    {
        if (!enablePatrol || agent == null || !agent.isOnNavMesh)
            return;

        agent.isStopped = false;

        if (!agent.pathPending && agent.remainingDistance <= 0.6f)
        {
            patrolTimer += Time.deltaTime;
            if (patrolTimer >= patrolWaitTime)
            {
                patrolTimer = 0f;
                Vector3 randomDir = Random.insideUnitSphere * patrolRadius + spawnPosition;
                if (NavMesh.SamplePosition(randomDir, out NavMeshHit navHit, patrolRadius, NavMesh.AllAreas))
                {
                    agent.SetDestination(navHit.position);
                }
            }
        }
    }

    private void PerseguirJugador()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(player.position);
        }
    }

    private void AtacarADistancia()
    {
        if (agent != null && agent.isOnNavMesh)
            agent.isStopped = true;

        Vector3 lookDir = player.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 8f);
        }

        if (Time.time - lastShootTime >= fireInterval)
        {
            lastShootTime = Time.time;
            DispararProyectil();
        }
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null) return;

        if (muzzleLight != null)
            StartCoroutine(FlashMuzzle());

        Vector3 targetPos = player.position;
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
        }

        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = dir * bulletSpeed;
        }
    }

    private IEnumerator FlashMuzzle()
    {
        muzzleLight.enabled = true;
        yield return new WaitForSeconds(0.06f);
        muzzleLight.enabled = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (Time.time - lastMeleeTime < meleeCooldown) return;

        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null)
        {
            lastMeleeTime = Time.time;
            PlayerHealth playerHealth = other.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null)
                playerHealth.RecibirDaño(contactDamage);
        }
    }
}
