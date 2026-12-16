using UnityEngine;

/// <summary>
/// Baliza interactuable en el Helicóptero de la Planta 4 (Cima).
/// Cuando se despejan las oleadas SWAT, permite conquistar la cima pulsando E para ganar la partida.
/// </summary>
public class SummitExtractionZone : MonoBehaviour
{
    public static SummitExtractionZone ActivePlayerInsideZone { get; private set; }

    [Header("Estado y Referencias")]
    public bool isExtractionReady = false;
    public Transform helicopterTransform;

    [Header("Feedback Visual")]
    public Light beaconLight;
    public Renderer beaconRenderer;
    public Color lockedColor = new Color(1f, 0.25f, 0.15f);
    public Color readyColor = new Color(0.15f, 1f, 0.35f);

    private WaveManager waveManager;

    void Start()
    {
        waveManager = FindFirstObjectByType<WaveManager>();
        ApplyVisualState();
    }

    void Update()
    {
        if (beaconLight != null)
        {
            float pulse = isExtractionReady
                ? 4.5f + Mathf.Sin(Time.time * 5f) * 2.5f
                : 1.5f + Mathf.Sin(Time.time * 2f) * 0.5f;
            beaconLight.intensity = pulse;
        }
    }

    public void SetExtractionReady(bool ready)
    {
        isExtractionReady = ready;
        ApplyVisualState();
    }

    private void ApplyVisualState()
    {
        Color col = isExtractionReady ? readyColor : lockedColor;

        if (beaconLight != null)
            beaconLight.color = col;

        if (beaconRenderer != null && beaconRenderer.material != null)
        {
            if (beaconRenderer.material.HasProperty("_BaseColor"))
                beaconRenderer.material.SetColor("_BaseColor", col);
            else
                beaconRenderer.material.color = col;

            if (beaconRenderer.material.HasProperty("_EmissionColor"))
            {
                beaconRenderer.material.EnableKeyword("_EMISSION");
                beaconRenderer.material.SetColor("_EmissionColor", col * (isExtractionReady ? 2.8f : 1.2f));
            }
        }
    }

    public string GetPrompt()
    {
        if (isExtractionReady)
            return "Pulsa E: ¡Subir al Helicóptero y Escapar para Ganar!";

        GameManager gm = GameManager.Instance;
        bool coinsPending = gm != null && !gm.HasMetCoinGoal;
        int remaining = waveManager != null ? waveManager.AliveEnemies : 0;
        int currentWave = waveManager != null ? waveManager.CurrentWave : 1;
        int totalWaves = waveManager != null ? waveManager.TotalWaves : 3;

        if (waveManager != null && waveManager.AllWavesCleared && coinsPending)
            return $"Helicóptero bloqueado - Deposita {gm.targetBaseCoins} monedas en Base ({gm.totalCoinsDeposited}/{gm.targetBaseCoins})";

        int swatTotal = waveManager != null ? Mathf.Max(1, waveManager.swatWaves) : 4;
        bool isNightmare = waveManager != null && waveManager.IsNightmareWave;
        string unitLabel = isNightmare ? "Criaturas" : "SWAT";
        string roundLabel = isNightmare ? "Modo Pesadilla" : $"Oleada SWAT {currentWave}/{swatTotal}";
        return $"Helicóptero bloqueado - Despeja {roundLabel} ({remaining} {unitLabel}) y deposita {gm?.targetBaseCoins ?? 30} monedas";
    }

    public void Interact()
    {
        if (GameManager.Instance == null || GameManager.Instance.IsGameOver) return;

        if (!isExtractionReady)
        {
            if (waveManager != null && waveManager.AllWavesCleared && !GameManager.Instance.HasMetCoinGoal)
            {
                GameManager.Instance.ShowMessage(
                    $"Necesitas depositar {GameManager.Instance.targetBaseCoins} monedas en el Refugio ({GameManager.Instance.totalCoinsDeposited}/{GameManager.Instance.targetBaseCoins})",
                    2.6f
                );
                return;
            }

            int remaining = waveManager != null ? waveManager.AliveEnemies : 0;
            int swatTotal = waveManager != null ? Mathf.Max(1, waveManager.swatWaves) : 4;
            bool isNightmare = waveManager != null && waveManager.IsNightmareWave;
            string msg = isNightmare
                ? $"Aún quedan {remaining} Criaturas del Terror. ¡Sobrevive al Modo Pesadilla primero!"
                : $"Aún quedan {remaining} SWAT. ¡Supera las {swatTotal} oleadas SWAT y la Ronda Pesadilla!";
            GameManager.Instance.ShowMessage(msg, 2.5f);
            return;
        }

        int wavesCleared = waveManager != null ? waveManager.TotalWaves : 3;
        HelicopterVictoryCinematic.Play(helicopterTransform, wavesCleared);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null)
            ActivePlayerInsideZone = this;
    }

    private void OnTriggerExit(Collider other)
    {
        if (ActivePlayerInsideZone == this && (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null))
            ActivePlayerInsideZone = null;
    }

    private void OnDestroy()
    {
        if (ActivePlayerInsideZone == this)
            ActivePlayerInsideZone = null;
    }
}
