using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Monedas y Eliminaciones")]
    public int carriedCoins = 0;
    public int depositedCoins = 0;
    public int kills = 0;

    [Header("Contra el tiempo")]
    public float timeLimit = 60f;
    private float timeRemaining;
    private bool isGameOver = false;
    public bool IsGameOver => isGameOver;

    [Header("HUD (TextMeshPro)")]
    public TMP_Text carriedCoinsText;
    public TMP_Text depositedCoinsText;
    public TMP_Text timerText;
    public TMP_Text statusMessageText;

    [Header("Salud del Jugador (HUD)")]
    public Slider playerHealthBar;
    public TMP_Text playerHealthText;

    [Header("Arma e Interacción (HUD)")]
    public TMP_Text ammoText;
    public TMP_Text interactPromptText;

    private Coroutine messageCoroutine;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        timeRemaining = timeLimit;
        isGameOver = false;
        if (statusMessageText != null)
            statusMessageText.text = string.Empty;

        EnsureHUDElements();
        UpdateHUD();
    }

    private void EnsureHUDElements()
    {
        Canvas canvas = timerText != null ? timerText.canvas : FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        TMP_FontAsset defaultFont = timerText != null ? timerText.font : null;

        if (ammoText == null)
        {
            GameObject ammoObj = new GameObject("AmmoText", typeof(RectTransform));
            ammoObj.transform.SetParent(canvas.transform, false);
            RectTransform rt = ammoObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-30f, 25f);
            rt.sizeDelta = new Vector2(460f, 50f);

            ammoText = ammoObj.AddComponent<TextMeshProUGUI>();
            if (defaultFont != null) ammoText.font = defaultFont;
            ammoText.fontSize = 28f;
            ammoText.color = Color.white;
            ammoText.alignment = TextAlignmentOptions.BottomRight;
            ammoText.textWrappingMode = TextWrappingModes.NoWrap;
            ammoText.raycastTarget = false;
        }

        if (interactPromptText == null)
        {
            GameObject promptObj = new GameObject("InteractPromptText", typeof(RectTransform));
            promptObj.transform.SetParent(canvas.transform, false);
            RectTransform rt = promptObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -65f);
            rt.sizeDelta = new Vector2(600f, 45f);

            interactPromptText = promptObj.AddComponent<TextMeshProUGUI>();
            if (defaultFont != null) interactPromptText.font = defaultFont;
            interactPromptText.fontSize = 24f;
            interactPromptText.color = new Color(1f, 0.92f, 0.4f);
            interactPromptText.alignment = TextAlignmentOptions.Center;
            interactPromptText.textWrappingMode = TextWrappingModes.NoWrap;
            interactPromptText.raycastTarget = false;
            interactPromptText.text = string.Empty;
        }
    }

    void Update()
    {
        if (isGameOver)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            return;
        }

        timeRemaining -= Time.deltaTime;
        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            EndGame();
        }

        UpdateTimerUI();
    }

    public void AddCoin(int amount = 1)
    {
        if (isGameOver) return;

        carriedCoins += amount;
        UpdateHUD();
    }

    public int DepositAllCoins()
    {
        if (isGameOver || carriedCoins <= 0) return 0;

        int amount = carriedCoins;
        depositedCoins += amount;
        carriedCoins = 0;
        UpdateHUD();
        ShowMessage($"+{amount} monedas guardadas en el Refugio");
        return amount;
    }

    public bool SpendDepositedCoins(int cost)
    {
        if (depositedCoins < cost) return false;
        depositedCoins -= cost;
        UpdateHUD();
        return true;
    }

    public void AddKill()
    {
        kills++;
    }

    public void SetInteractPrompt(string prompt)
    {
        if (interactPromptText != null)
            interactPromptText.text = prompt;
    }

    public void LoseCarriedCoins()
    {
        if (isGameOver) return;

        int lost = carriedCoins;
        carriedCoins = 0;
        UpdateHUD();

        if (lost > 0)
            ShowMessage($"¡Te han atrapado! Has perdido {lost} monedas sin depositar");
        else
            ShowMessage("¡Te han atrapado! Has vuelto al inicio");
    }

    public void ShowMessage(string message, float duration = 2.5f)
    {
        if (statusMessageText == null) return;

        if (messageCoroutine != null)
            StopCoroutine(messageCoroutine);

        statusMessageText.text = message;
        if (!isGameOver)
            messageCoroutine = StartCoroutine(ClearMessageAfterDelay(duration));
    }

    private IEnumerator ClearMessageAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (statusMessageText != null && !isGameOver)
            statusMessageText.text = string.Empty;
    }

    private void EndGame()
    {
        isGameOver = true;
        UpdateTimerUI();
        ShowMessage($"¡TIEMPO AGOTADO!\nMonedas en Refugio: {depositedCoins}  |  Bajas: {kills}\nPulsa R para reiniciar");
    }

    private void UpdateHUD()
    {
        if (carriedCoinsText != null)
            carriedCoinsText.text = $"Monedas: {carriedCoins}";

        if (depositedCoinsText != null)
            depositedCoinsText.text = $"Base: {depositedCoins}";

        UpdateTimerUI();
    }

    public void UpdateHealthHUD(float current, float max)
    {
        if (playerHealthBar != null)
        {
            playerHealthBar.maxValue = max;
            playerHealthBar.value = current;
        }

        if (playerHealthText != null)
        {
            playerHealthText.text = $"Vida: {current:0}/{max:0}";
        }
    }

    public void UpdateAmmoHUD(string weaponName, int current, int max, bool isReloading = false)
    {
        if (ammoText == null)
            EnsureHUDElements();
        if (ammoText == null) return;

        if (isReloading)
            ammoText.text = $"{weaponName}  |  Recargando...";
        else if (current <= 0)
            ammoText.text = $"{weaponName}  |  0/{max} (Pulsa R)";
        else
            ammoText.text = $"{weaponName}  |  {current}/{max}";
    }

    private void UpdateTimerUI()
    {
        if (timerText == null) return;

        int seconds = Mathf.CeilToInt(timeRemaining);
        int mins = seconds / 60;
        int secs = seconds % 60;
        timerText.text = $"Tiempo: {mins:00}:{secs:00}";
    }
}
