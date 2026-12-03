using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Permite al jugador disparar mediante Raycast (instantáneo) o Proyectiles físicos.
/// </summary>
public class PlayerShooting : MonoBehaviour
{
    [Header("Modo de Disparo")]
    public bool useProjectiles = false;

    [Header("Disparo Raycast")]
    public float range = 50f;
    public float damage = 25f;

    [Header("Feedback Visual")]
    public ParticleSystem muzzleFlash;
    public GameObject impactEffectPrefab;
    public float impactLifetime = 1.5f;

    [Header("Disparo con Proyectil")]
    public GameObject bulletPrefab;
    public Transform firePoint;
    public float shotForce = 1500f;

    void Update()
    {
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            return;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (useProjectiles)
                DispararProyectil();
            else
                DispararRaycast();
        }
    }

    private void DispararRaycast()
    {
        if (Camera.main == null) return;

        if (muzzleFlash != null)
            muzzleFlash.Play();

        Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        Debug.DrawRay(ray.origin, ray.direction * range, Color.yellow, 0.25f);

        if (Physics.Raycast(ray, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (impactEffectPrefab != null)
            {
                GameObject impact = Instantiate(
                    impactEffectPrefab,
                    hit.point,
                    Quaternion.LookRotation(hit.normal)
                );
                Destroy(impact, impactLifetime);
            }

            EnemyHealth enemigo = hit.transform.GetComponentInParent<EnemyHealth>();
            if (enemigo != null)
            {
                enemigo.RecibirDaño(damage);
            }
        }
    }

    private void DispararProyectil()
    {
        if (bulletPrefab == null || firePoint == null) return;

        if (muzzleFlash != null)
            muzzleFlash.Play();

        Vector3 shootDir = Camera.main != null ? Camera.main.transform.forward : firePoint.forward;
        Quaternion shootRot = Quaternion.LookRotation(shootDir);
        GameObject currentBullet = Instantiate(bulletPrefab, firePoint.position, shootRot);

        Collider playerCol = GetComponentInParent<Collider>();
        Collider bulletCol = currentBullet.GetComponent<Collider>();
        if (playerCol != null && bulletCol != null)
            Physics.IgnoreCollision(playerCol, bulletCol);

        Bullet bulletScript = currentBullet.GetComponent<Bullet>();
        if (bulletScript != null)
        {
            bulletScript.damage = damage;
            bulletScript.targetTag = "Enemy";
        }

        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        if (rb != null)
            rb.AddForce(shootDir * shotForce);
    }
}
