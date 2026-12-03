using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IA del enemigo con percepción por Raycast, persecución con NavMeshAgent
/// y ataque cuerpo a cuerpo o a distancia mediante proyectiles.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAI : MonoBehaviour
{
    public enum EnemyState
    {
        Idle,
        Perseguir,
        Atacar
    }

    [Header("Estado y Referencias")]
    public EnemyState currentState = EnemyState.Idle;
    public NavMeshAgent agent;
    public Transform player;
    public Transform eyePoint;

    [Header("Percepción (Raycast)")]
    public float visionRange = 15f;
    public float eyeHeightOffset = 1.2f;

    [Header("Ataque Cuerpo a Cuerpo (Trigger)")]
    public float contactDamage = 25f;
    public float meleeCooldown = 1.5f;

    [Header("Ataque a Distancia (Proyectil)")]
    public bool canShoot = false;
    public float shootRange = 12f;
    public GameObject bulletPrefab;
    public Transform firePoint;
    public float shotForce = 1500f;
    public float fireInterval = 2f;

    private float lastMeleeTime = -999f;
    private float lastShootTime = -999f;

    void Start()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
                player = playerObj.transform;
        }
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
            if (canShoot && distancia <= shootRange)
                currentState = EnemyState.Atacar;
            else
                currentState = EnemyState.Perseguir;
        }
        else if (currentState == EnemyState.Atacar)
        {
            currentState = EnemyState.Perseguir;
        }

        switch (currentState)
        {
            case EnemyState.Idle:
                if (agent != null && agent.isOnNavMesh && agent.hasPath)
                    agent.ResetPath();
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

                // Choca con una pared u obstáculo antes de llegar al jugador
                Debug.DrawLine(origin, hit.point, Color.red);
                return false;
            }
        }

        Debug.DrawLine(origin, origin + direccion * Mathf.Min(distancia, visionRange), Color.red);
        return false;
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
        {
            agent.isStopped = true;
        }

        Vector3 lookPos = new Vector3(player.position.x, transform.position.y, player.position.z);
        transform.LookAt(lookPos);

        if (Time.time - lastShootTime >= fireInterval)
        {
            lastShootTime = Time.time;
            DispararProyectil();
        }
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null) return;

        Vector3 targetPos = player.position;
        Vector3 dir = (targetPos - firePoint.position).normalized;
        Quaternion rot = Quaternion.LookRotation(dir);

        GameObject currentBullet = Instantiate(bulletPrefab, firePoint.position, rot);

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
            bulletScript.targetTag = "Player";

        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        if (rb != null)
            rb.AddForce(dir * shotForce);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (Time.time - lastMeleeTime < meleeCooldown) return;

        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null)
        {
            lastMeleeTime = Time.time;
            PlayerHealth playerHealth = other.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null)
            {
                playerHealth.RecibirDaño(contactDamage);
            }
        }
    }
}
