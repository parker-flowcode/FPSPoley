using UnityEngine;

/// <summary>
/// Proyectil físico con tiempo de vida limitado que aplica daño al impactar.
/// </summary>
public class Bullet : MonoBehaviour
{
    [Header("Configuración")]
    public float vidaUtil = 3f;
    public float damage = 25f;
    public string targetTag = "Enemy";

    void Start()
    {
        Destroy(gameObject, vidaUtil);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (targetTag == "Enemy")
        {
            EnemyHealth enemy = collision.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
                enemy.RecibirDaño(damage);
        }
        else if (targetTag == "Player")
        {
            PlayerHealth player = collision.collider.GetComponentInParent<PlayerHealth>();
            if (player != null)
                player.RecibirDaño(damage);
        }

        Destroy(gameObject);
    }
}
