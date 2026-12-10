using UnityEngine;

/// <summary>
/// Proyectil físico con detección continua, efectos de impacto,
/// color diferenciado (jugador vs enemigo) y limpieza automática.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    [Header("Configuración")]
    public float vidaUtil = 3f;
    public float damage = 25f;
    public string targetTag = "Enemy";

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

    void Awake()
    {
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            // Evita que balas rápidas atraviesen paredes o enemigos (tunneling)
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
    }

    void Start()
    {
        ApplyTeamVisuals();
        Destroy(gameObject, vidaUtil);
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
        hasImpacted = true;

        bool hitCharacter = false;

        if (targetTag == "Enemy")
        {
            EnemyHealth enemy = collision.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                enemy.RecibirDaño(damage);
                hitCharacter = true;
            }
        }
        else if (targetTag == "Player")
        {
            PlayerHealth player = collision.collider.GetComponentInParent<PlayerHealth>();
            if (player != null)
            {
                player.RecibirDaño(damage);
                hitCharacter = true;
            }
        }

        SpawnImpactFeedback(collision, hitCharacter);
        Destroy(gameObject);
    }

    private void SpawnImpactFeedback(Collision collision, bool hitCharacter)
    {
        Vector3 hitPoint = transform.position;
        Vector3 hitNormal = -transform.forward;

        if (collision.contactCount > 0)
        {
            ContactPoint contact = collision.GetContact(0);
            hitPoint = contact.point;
            hitNormal = contact.normal;
        }

        GameObject prefabToSpawn = hitCharacter && enemyImpactEffectPrefab != null
            ? enemyImpactEffectPrefab
            : impactEffectPrefab;

        if (prefabToSpawn != null)
        {
            GameObject fx = Instantiate(prefabToSpawn, hitPoint, Quaternion.LookRotation(hitNormal));
            Destroy(fx, impactLifetime);
        }

        if (impactSound != null)
        {
            AudioSource.PlayClipAtPoint(impactSound, hitPoint, impactVolume);
        }
    }
}
