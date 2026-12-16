using System.Collections;
using UnityEngine;

/// <summary>
/// Terminal de Ascensor Táctico / Atajo Vertical del Cuartel de 6 Plantas.
/// Permite desplazarse rápidamente entre la Base (Planta 0), el Centro de Radio (Planta 3)
/// y el Puesto de Mando (Planta 5). Se desbloquea pagando monedas en Base o al llegar a pie.
/// </summary>
public class TacticalElevator : MonoBehaviour
{
    public static bool IsElevatorUnlocked = false;
    private static bool isPlayerRiding = false;

    [Header("Configuración del Terminal")]
    public string destinationLabel = "Centro de Radio (Planta 3)";
    public Transform destinationPoint;
    public int unlockCost = 8;
    public bool autoUnlockWhenApproached = false;
    public float rideDuration = 0.85f;

    [Header("Indicador Visual")]
    public Renderer statusLightRenderer;
    public Light terminalLight;

    private static readonly Color LockedColor = new Color(1f, 0.25f, 0.2f);
    private static readonly Color UnlockedColor = new Color(0.2f, 0.95f, 0.55f);

    void Start()
    {
        UpdateVisuals();
    }

    void Update()
    {
        if (autoUnlockWhenApproached && !IsElevatorUnlocked)
        {
            PlayerController pc = FindFirstObjectByType<PlayerController>();
            if (pc != null && Vector3.Distance(pc.transform.position, transform.position) <= 4.5f)
            {
                UnlockForAll(freeUnlock: true);
            }
        }
    }

    public string GetPrompt()
    {
        if (isPlayerRiding)
            return "Ascensor en movimiento...";

        if (!IsElevatorUnlocked)
        {
            if (autoUnlockWhenApproached)
                return "Pulsa E: Activar Ascensor Táctico (Gratis)";

            return $"Pulsa E: Desbloquear Ascensor ({unlockCost} monedas en Base) o sube a Planta 2";
        }

        return $"Pulsa E: Ir a {destinationLabel}";
    }

    public void Interact(GameObject playerObj)
    {
        if (isPlayerRiding || destinationPoint == null) return;

        if (!IsElevatorUnlocked)
        {
            if (autoUnlockWhenApproached)
            {
                UnlockForAll(freeUnlock: true);
            }
            else if (GameManager.Instance != null && GameManager.Instance.SpendDepositedCoins(unlockCost))
            {
                UnlockForAll(freeUnlock: false);
            }
            else if (GameManager.Instance != null)
            {
                GameManager.Instance.ShowMessage(
                    $"Necesitas {unlockCost} monedas en Base para desbloquearlo (o sube a pie hasta Planta 2)",
                    2.5f
                );
                return;
            }
        }

        PlayerController pc = playerObj != null
            ? playerObj.GetComponentInParent<PlayerController>()
            : FindFirstObjectByType<PlayerController>();

        if (pc != null)
        {
            StartCoroutine(RideCoroutine(pc));
        }
    }

    private void UnlockForAll(bool freeUnlock)
    {
        IsElevatorUnlocked = true;
        foreach (TacticalElevator term in FindObjectsByType<TacticalElevator>(FindObjectsSortMode.None))
        {
            if (term != null) term.UpdateVisuals();
        }

        SoundManager.Instance?.PlayObjectiveComplete();
        if (GameManager.Instance != null)
        {
            string sub = freeUnlock
                ? "ATAJO DESBLOQUEADO GRATIS AL CONQUISTAR PLANTA 2"
                : "ATAJO VERTICAL ACTIVO (BASE <-> PLANTA 2 <-> AZOTEA HELIPUERTO)";
            GameManager.Instance.ShowCombatCallout("¡ASCENSOR TÁCTICO ACTIVO!", sub, UnlockedColor, 2.8f);
        }
    }

    private IEnumerator RideCoroutine(PlayerController pc)
    {
        isPlayerRiding = true;
        CharacterController cc = pc.GetComponent<CharacterController>();
        Vector3 startPos = pc.transform.position;
        Vector3 endPos = destinationPoint.position + Vector3.up * 0.95f;

        SoundManager.Instance?.PlayUIClick(0.75f);
        if (GameManager.Instance != null)
            GameManager.Instance.ShowMessage($"Desplazando a {destinationLabel}...", rideDuration + 0.3f);

        if (cc != null) cc.enabled = false;

        float elapsed = 0f;
        float duration = Mathf.Max(0.35f, rideDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            pc.transform.position = Vector3.Lerp(startPos, endPos, t);
            yield return null;
        }

        pc.transform.position = endPos;
        if (cc != null) cc.enabled = true;

        SoundManager.Instance?.PlayUIClick(1.25f);
        isPlayerRiding = false;
    }

    public void UpdateVisuals()
    {
        Color c = IsElevatorUnlocked ? UnlockedColor : LockedColor;
        if (terminalLight != null)
            terminalLight.color = c;

        if (statusLightRenderer != null && statusLightRenderer.material != null)
        {
            if (statusLightRenderer.material.HasProperty("_BaseColor"))
                statusLightRenderer.material.SetColor("_BaseColor", c);
            if (statusLightRenderer.material.HasProperty("_EmissionColor"))
            {
                statusLightRenderer.material.EnableKeyword("_EMISSION");
                statusLightRenderer.material.SetColor("_EmissionColor", c * 2.2f);
            }
        }
    }

    public static void ResetForNewMatch()
    {
        IsElevatorUnlocked = false;
        isPlayerRiding = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ResetForNewMatch();
    }
}
