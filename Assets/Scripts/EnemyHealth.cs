using UnityEngine;

/// <summary>
/// Gestiona la salud del enemigo y su muerte al llegar a cero.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    [Header("Salud")]
    public float salud = 100f;

    [Header("Efectos opcionales")]
    public GameObject deathEffectPrefab;

    private bool isDead = false;

    public void RecibirDaño(float cantidad)
    {
        if (isDead) return;

        salud -= cantidad;
        if (salud <= 0f)
        {
            Morir();
        }
        else if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowMessage($"¡Enemigo herido! Salud: {salud:0}", 1.5f);
        }
    }

    private void Morir()
    {
        isDead = true;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowMessage("¡Enemigo eliminado!", 2f);
        }

        if (deathEffectPrefab != null)
        {
            Instantiate(deathEffectPrefab, transform.position, Quaternion.identity);
        }

        Destroy(gameObject);
    }
}
