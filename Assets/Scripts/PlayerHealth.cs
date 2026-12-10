using UnityEngine;

/// <summary>
/// Gestiona la salud del jugador y su respawn al quedarse sin vida.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [Header("Salud")]
    public float maxHealth = 100f;
    public float currentHealth;

    [Header("Respawn")]
    public Transform respawnPoint;

    private Vector3 initialPosition;
    private CharacterController controller;

    void Start()
    {
        currentHealth = maxHealth;
        initialPosition = transform.position;
        controller = GetComponent<CharacterController>();

        if (GameManager.Instance != null)
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
    }

    public void RecibirDaño(float cantidad)
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        currentHealth = Mathf.Max(0f, currentHealth - cantidad);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.FlashDamageOverlay(Mathf.Clamp(cantidad / 35f, 0.35f, 0.85f));
        }

        SoundManager.Instance?.PlayPlayerHurt();

        if (currentHealth <= 0f)
        {
            Respawn();
        }
        else if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowMessage($"¡Impacto! Vida: {currentHealth:0}/{maxHealth:0}", 1.5f);
        }
    }

    public bool Curar(float cantidad)
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return false;
        if (cantidad <= 0f || currentHealth >= maxHealth)
            return false;

        currentHealth = Mathf.Min(maxHealth, currentHealth + cantidad);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.FlashHealOverlay();
        }

        return true;
    }

    public void Respawn()
    {
        Vector3 targetPos = respawnPoint != null ? respawnPoint.position : initialPosition;

        if (controller != null)
            controller.enabled = false;

        transform.position = targetPos;

        if (controller != null)
            controller.enabled = true;

        currentHealth = maxHealth;

        SoundManager.Instance?.PlayPlayerRespawn();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddDeath();
            GameManager.Instance.UpdateHealthHUD(currentHealth, maxHealth);
            GameManager.Instance.LoseCarriedCoins();
        }
    }
}
