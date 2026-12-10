using UnityEngine;

/// <summary>
/// Gestiona la salud del enemigo, su barra de vida flotante, recompensa por eliminación y muerte.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    [Header("Salud")]
    public string enemyName = "SWAT";
    public float maxSalud = 100f;
    public float salud = 100f;

    [Header("Recompensa al Eliminar")]
    public int coinReward = 2;

    [Header("Referencias y Efectos")]
    public EnemyHealthBar healthBar;
    public GameObject deathEffectPrefab;

    private bool isDead = false;

    void Start()
    {
        if (maxSalud <= 0f) maxSalud = salud;
        salud = maxSalud;

        if (healthBar == null)
            healthBar = GetComponentInChildren<EnemyHealthBar>(true);

        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);
    }

    public void RecibirDaño(float cantidad)
    {
        if (isDead) return;

        salud = Mathf.Max(0f, salud - cantidad);

        if (healthBar != null)
            healthBar.UpdateHealth(salud, maxSalud);

        if (salud <= 0f)
        {
            Morir();
        }
        else if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowMessage($"¡{enemyName} herido! ({salud:0}/{maxSalud:0})", 1.2f);
        }
    }

    private void Morir()
    {
        isDead = true;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddKill();
            if (coinReward > 0)
                GameManager.Instance.AddCoin(coinReward);

            string rewardMsg = coinReward > 0 ? $" (+{coinReward} monedas)" : "";
            GameManager.Instance.ShowMessage($"¡{enemyName} eliminado!{rewardMsg}", 2f);
        }

        if (deathEffectPrefab != null)
        {
            GameObject fx = Instantiate(deathEffectPrefab, transform.position + Vector3.up, Quaternion.identity);
            Destroy(fx, 2f);
        }

        Destroy(gameObject);
    }
}
