using System;
using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public enum GameState
    {
        MainMenu,
        Tutorial,
        Playing,
        Paused,
        PlayerDying,
        Cinematic,
        Victory,
        GameOver
    }

    public enum DifficultyLevel
    {
        Normal = 0,
        Veterano = 1,
        Pesadilla = 2
    }

    public const string DifficultyPrefKey = "FPSPoley_Difficulty";

    public static GameManager Instance { get; private set; }
    public static bool SkipMainMenuOnReload = false;

    public event Action<GameState> OnGameStateChanged;

    [Header("Estado del Juego y Dificultad")]
    public bool startInMainMenu = true;
    public DifficultyLevel currentDifficulty = DifficultyLevel.Veterano;
    public GameState CurrentState { get; private set; } = GameState.Playing;
    public bool IsGameplayActive => CurrentState == GameState.Playing;

    public float EnemyDamageMultiplier => currentDifficulty == DifficultyLevel.Normal ? 0.76f : (currentDifficulty == DifficultyLevel.Pesadilla ? 1.35f : 1.0f);
    public float EnemyHealthMultiplier => currentDifficulty == DifficultyLevel.Normal ? 0.84f : (currentDifficulty == DifficultyLevel.Pesadilla ? 1.32f : 1.0f);
    public float BleedChanceMultiplier => currentDifficulty == DifficultyLevel.Normal ? 0.65f : (currentDifficulty == DifficultyLevel.Pesadilla ? 1.35f : 1.0f);
    public float CreatureSpeedMultiplier => currentDifficulty == DifficultyLevel.Normal ? 0.90f : (currentDifficulty == DifficultyLevel.Pesadilla ? 1.15f : 1.0f);
    public int NightmareWaveCreatureCount => currentDifficulty == DifficultyLevel.Normal ? 10 : (currentDifficulty == DifficultyLevel.Pesadilla ? 18 : 14);
    public string DifficultyDisplayName => currentDifficulty == DifficultyLevel.Normal ? "Normal" : (currentDifficulty == DifficultyLevel.Pesadilla ? "Pesadilla" : "Veterano");

    [Header("Monedas, Bajas y Estadísticas")]
    public int targetBaseCoins = 30;
    public int carriedCoins = 0;
    public int depositedCoins = 0;
    public int totalCoinsDeposited = 0;
    public int totalCoinsCollected = 0;
    public int kills = 0;
    public int deaths = 0;
    public int wavesCleared = 0;
    public float elapsedPlayTime = 0f;

    public bool HasMetCoinGoal => targetBaseCoins <= 0 || totalCoinsDeposited >= targetBaseCoins;

    [Header("Contra el tiempo")]
    public float timeLimit = 270f;
    private float timeRemaining;
    private bool isGameOver = false;
    private bool isVictory = false;
    public bool IsGameOver => isGameOver;
    public bool IsVictory => isVictory;
    public float TimeRemaining => timeRemaining;

    [Header("HUD (TextMeshPro)")]
    public TMP_Text carriedCoinsText;
    public TMP_Text depositedCoinsText;
    public TMP_Text timerText;
    public TMP_Text statusMessageText;

    [Header("Salud del Jugador (HUD)")]
    public Slider playerHealthBar;
    public TMP_Text playerHealthText;

    [Header("Arma, Granadas, Rondas e Interacción (HUD)")]
    public TMP_Text ammoText;
    public TMP_Text grenadeText;
    public TMP_Text waveText;
    public TMP_Text interactPromptText;

    [Header("Mira Telescópica (M107)")]
    public GameObject scopeOverlay;
    public Sprite circularScopeSprite;
    public GameObject defaultCrosshair;

    private Coroutine messageCoroutine;
    private CinemachineInputAxisController[] cameraInputControllers;

    // Feedback táctico de combate en HUD (Tramo 7)
    private Image damageVignetteImage;
    private Image healthBarFillImage;
    private TMP_Text bandageText;
    private TMP_Text bleedingAlertText;
    private bool isPlayerBleeding = false;
    private float damageFlashAlpha = 0f;
    private float healFlashAlpha = 0f;
    private float currentHealthRatio = 1f;

    private GameObject tacticalCrosshairRoot;
    private RectTransform chTop, chBottom, chLeft, chRight;
    private float crosshairShotSpread = 0f;
    private float crosshairMoveSpread = 0f;

    private GameObject hitmarkerRoot;
    private Image[] hitmarkerTicks;
    private float hitmarkerTimer = 0f;
    private float hitmarkerDuration = 0.16f;
    private Color hitmarkerBaseColor = Color.white;

    // Banner animado de bajas especiales (¡BAJA INSTANTÁNEA! / ¡TIRO A LA CABEZA!)
    private GameObject calloutRoot;
    private CanvasGroup calloutGroup;
    private Image calloutAccentBar;
    private TMP_Text calloutTitleText;
    private TMP_Text calloutSubText;
    private float calloutTimer = 0f;
    private float calloutDuration = 2.1f;

    // Banner persistente de Preparación Inicial y Descanso Táctico entre rondas
    private GameObject intermissionBannerRoot;
    private Image intermissionAccentBar;
    private Image intermissionFillImg;
    private TMP_Text intermissionTitleText;
    private TMP_Text intermissionSubText;
    private GameObject statusToastBg;
    private GameObject interactPromptBg;

    // Pantalla táctica de muerte del jugador (caída en 1ª persona + cuenta atrás + fundido a negro)
    private GameObject deathScreenRoot;
    private CanvasGroup deathScreenGroup;
    private TMP_Text deathDetailsText;
    private TMP_Text deathCountdownText;
    private TMP_Text deathSkipHintText;
    private Image deathProgressFill;
    private Image deathBlackoutImage;

    // Indicadores direccionales de daño (hasta 3 arcos rojos simultáneos alrededor de la mirilla)
    private struct DamageArcSlot
    {
        public RectTransform rt;
        public Image img;
        public Vector3 worldSourcePos;
        public float timer;
        public float duration;
    }
    private GameObject damageDirectionRoot;
    private DamageArcSlot[] damageArcSlots;
    private int damageArcCursor = 0;

    // Brújula táctica, panel de misión y ocultación en Cinemática
    private GameObject hudBackdropsRoot;
    private TMP_Text compassText;
    private TMP_Text missionObjectivesText;
    private int cachedWave = 1;
    private int cachedTotalWaves = 3;
    private bool cachedWavesCleared = false;
    private bool cachedExtractionReady = false;
    private bool cachedIsNightmare = false;
    private Transform cachedPlayerTransform;
    private Transform cachedRefugeTransform;
    private Transform cachedHeliZoneTransform;
    private Camera cachedMainCamera;
    private bool searchedSceneRefs = false;
    private float nextCompassEnemyScanTime = 0f;
    private Transform cachedNearestEnemy;
    private WaveManager cachedWaveManager;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Time.timeScale = 1f;
        int savedDiff = PlayerPrefs.GetInt(DifficultyPrefKey, (int)DifficultyLevel.Veterano);
        currentDifficulty = (DifficultyLevel)Mathf.Clamp(savedDiff, 0, 2);
        SoundManager.EnsureInstance();
    }

    void Start()
    {
        timeRemaining = GetEffectiveTimeLimit();
        elapsedPlayTime = 0f;
        totalCoinsDeposited = 0;
        totalCoinsCollected = 0;
        deaths = 0;
        wavesCleared = 0;
        isGameOver = false;
        isVictory = false;

        cameraInputControllers = FindObjectsByType<CinemachineInputAxisController>();
        cachedWaveManager = FindAnyObjectByType<WaveManager>();
        cachedMainCamera = Camera.main;

        if (statusMessageText != null)
            statusMessageText.text = string.Empty;

        EnsureHUDElements();
        ApplyCleanHUDLayout();
        EnsureCombatFeedbackUI();
        SetScopeOverlay(false);
        UpdateHUD();

        // Arrancar en Menú Principal si existe MenuManager (salvo recarga rápida "Jugar de nuevo")
        MenuManager menu = FindAnyObjectByType<MenuManager>();
        if (startInMainMenu && menu != null && !SkipMainMenuOnReload)
        {
            SetGameState(GameState.MainMenu);
        }
        else
        {
            SkipMainMenuOnReload = false;
            SetGameState(GameState.Playing);
        }
    }

    public void SetGameState(GameState newState)
    {
        CurrentState = newState;

        bool gameplay = newState == GameState.Playing;
        bool isCinematic = newState == GameState.Cinematic;
        bool isDying = newState == GameState.PlayerDying;
        Time.timeScale = isDying ? 0.55f : ((gameplay || isCinematic) ? 1f : 0f);

        Cursor.lockState = (gameplay || isCinematic || isDying) ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !(gameplay || isCinematic || isDying);

        if (cameraInputControllers == null || cameraInputControllers.Length == 0)
            cameraInputControllers = FindObjectsByType<CinemachineInputAxisController>();
        cachedWaveManager = FindAnyObjectByType<WaveManager>();
        cachedMainCamera = Camera.main;

        foreach (CinemachineInputAxisController ctrl in cameraInputControllers)
        {
            if (ctrl != null) ctrl.enabled = gameplay;
        }

        if (!gameplay)
        {
            SetScopeOverlay(false);
            SetInteractPrompt(string.Empty);
        }

        SetHudVisibility(!isCinematic && !isDying);

        if (defaultCrosshair != null && defaultCrosshair != tacticalCrosshairRoot)
            defaultCrosshair.SetActive(gameplay);

        if (tacticalCrosshairRoot != null)
            tacticalCrosshairRoot.SetActive(gameplay);

        if (!gameplay && hitmarkerRoot != null)
            hitmarkerRoot.SetActive(false);

        if (!gameplay && calloutRoot != null)
            calloutRoot.SetActive(false);

        if (!gameplay && intermissionBannerRoot != null)
            intermissionBannerRoot.SetActive(false);

        if (!gameplay && statusToastBg != null)
            statusToastBg.SetActive(false);

        if (!gameplay && interactPromptBg != null)
            interactPromptBg.SetActive(false);

        OnGameStateChanged?.Invoke(newState);
    }

    private void SetHudVisibility(bool visible)
    {
        if (hudBackdropsRoot != null) hudBackdropsRoot.SetActive(visible);
        if (carriedCoinsText != null) carriedCoinsText.gameObject.SetActive(visible);
        if (depositedCoinsText != null) depositedCoinsText.gameObject.SetActive(visible);
        if (timerText != null) timerText.gameObject.SetActive(visible);
        if (statusMessageText != null) statusMessageText.gameObject.SetActive(visible);
        if (playerHealthBar != null) playerHealthBar.gameObject.SetActive(visible);
        if (playerHealthText != null) playerHealthText.gameObject.SetActive(visible);
        if (ammoText != null) ammoText.gameObject.SetActive(visible);
        if (grenadeText != null) grenadeText.gameObject.SetActive(visible);
        if (waveText != null) waveText.gameObject.SetActive(visible);
        if (interactPromptText != null) interactPromptText.gameObject.SetActive(visible);
        if (compassText != null) compassText.gameObject.SetActive(visible);
        if (missionObjectivesText != null) missionObjectivesText.gameObject.SetActive(visible);
        if (bandageText != null) bandageText.gameObject.SetActive(visible);
        if (bleedingAlertText != null) bleedingAlertText.gameObject.SetActive(visible && isPlayerBleeding);
        if (damageDirectionRoot != null) damageDirectionRoot.SetActive(visible);
    }

    public float GetEffectiveTimeLimit()
    {
        if (currentDifficulty == DifficultyLevel.Normal) return timeLimit + 50f;
        if (currentDifficulty == DifficultyLevel.Pesadilla) return Mathf.Max(180f, timeLimit - 20f);
        return timeLimit;
    }

    public void SetDifficulty(DifficultyLevel level)
    {
        currentDifficulty = level;
        PlayerPrefs.SetInt(DifficultyPrefKey, (int)level);
        PlayerPrefs.Save();

        // Si aún estamos en el Menú Principal (antes de empezar), actualizar el reloj y enemigos iniciales
        if (CurrentState == GameState.MainMenu && elapsedPlayTime <= 0.1f)
        {
            timeRemaining = GetEffectiveTimeLimit();
            UpdateTimerUI();
            foreach (EnemyHealth eh in FindObjectsByType<EnemyHealth>())
            {
                if (eh != null) eh.ApplyCurrentDifficultyScaling();
            }
        }
    }

    public void ShowDamageDirection(Vector3 attackerWorldPos)
    {
        if (damageArcSlots == null || damageArcSlots.Length == 0) return;

        int idx = damageArcCursor;
        damageArcCursor = (damageArcCursor + 1) % damageArcSlots.Length;

        damageArcSlots[idx].worldSourcePos = attackerWorldPos;
        damageArcSlots[idx].duration = 0.95f;
        damageArcSlots[idx].timer = 0.95f;
        if (damageArcSlots[idx].rt != null)
            damageArcSlots[idx].rt.gameObject.SetActive(true);
    }

    public void StartPlaying()
    {
        if (isGameOver) return;
        SetGameState(GameState.Playing);
    }

    public void TogglePause()
    {
        if (CurrentState == GameState.Playing)
            SetGameState(GameState.Paused);
        else if (CurrentState == GameState.Paused)
            SetGameState(GameState.Playing);
    }

    public void RestartScene(bool skipMainMenu)
    {
        SkipMainMenuOnReload = skipMainMenu;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void AddDeath()
    {
        deaths++;
    }

    private void EnsureHUDElements()
    {
        Canvas canvas = timerText != null ? timerText.canvas : FindAnyObjectByType<Canvas>();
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

        if (grenadeText == null)
        {
            Transform existing = canvas.transform.Find("GrenadeText");
            GameObject grenObj = existing != null ? existing.gameObject : new GameObject("GrenadeText", typeof(RectTransform));
            grenObj.transform.SetParent(canvas.transform, false);
            RectTransform rt = grenObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-25f, 68f);
            rt.sizeDelta = new Vector2(360f, 40f);

            grenadeText = grenObj.GetComponent<TextMeshProUGUI>();
            if (grenadeText == null) grenadeText = grenObj.AddComponent<TextMeshProUGUI>();
            if (defaultFont != null) grenadeText.font = defaultFont;
            grenadeText.fontSize = 22f;
            grenadeText.color = new Color(0.95f, 0.85f, 0.45f);
            grenadeText.alignment = TextAlignmentOptions.BottomRight;
            grenadeText.textWrappingMode = TextWrappingModes.NoWrap;
            grenadeText.raycastTarget = false;
            grenadeText.text = "Granadas (G): 3/5";
        }

        if (waveText == null)
        {
            Transform existing = canvas.transform.Find("WaveText");
            GameObject waveObj = existing != null ? existing.gameObject : new GameObject("WaveText", typeof(RectTransform));
            waveObj.transform.SetParent(canvas.transform, false);
            RectTransform rt = waveObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -62f);
            rt.sizeDelta = new Vector2(540f, 40f);

            waveText = waveObj.GetComponent<TextMeshProUGUI>();
            if (waveText == null) waveText = waveObj.AddComponent<TextMeshProUGUI>();
            if (defaultFont != null) waveText.font = defaultFont;
            waveText.fontSize = 24f;
            waveText.color = new Color(0.85f, 0.95f, 1f);
            waveText.alignment = TextAlignmentOptions.Center;
            waveText.textWrappingMode = TextWrappingModes.NoWrap;
            waveText.raycastTarget = false;
            waveText.text = "Ronda 1/3  |  SWAT: 7";
        }

        if (defaultCrosshair == null)
        {
            string[] crosshairNames = { "Mirilla", "Crosshair", "Reticle" };
            foreach (string cname in crosshairNames)
            {
                Transform found = canvas.transform.Find(cname);
                if (found != null)
                {
                    defaultCrosshair = found.gameObject;
                    break;
                }
            }
        }

        if (scopeOverlay == null)
        {
            Transform existingScope = canvas.transform.Find("SniperScopeOverlay");
            scopeOverlay = existingScope != null
                ? existingScope.gameObject
                : BuildScopeOverlayUI(canvas.transform, circularScopeSprite);
        }
        else
        {
            Transform circleTr = scopeOverlay.transform.Find("ScopeCircle");
            if (circleTr != null)
            {
                Image circleImg = circleTr.GetComponent<Image>();
                if (circleImg != null && circleImg.sprite == null)
                    circleImg.sprite = circularScopeSprite != null ? circularScopeSprite : CreateRuntimeCircularScopeSprite();
            }
        }
    }

    /// <summary>
    /// Aplica una maquetación HUD limpia, compacta y sin solapes ni saltos de línea feos
    /// usando referencia 1920x1080 en el CanvasScaler.
    /// </summary>
    public void ApplyCleanHUDLayout()
    {
        Canvas canvas = timerText != null ? timerText.canvas : FindAnyObjectByType<Canvas>();
        if (canvas != null)
        {
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Asegurar que todos los textos principales y barra de vida cuelguen directamente del Canvas
            // (evita que Vida: 100/100 se desplace abajo sobre Objetivos de Misión si estaba anidado en el Slider!)
            ReparentToCanvas(carriedCoinsText, canvas.transform);
            ReparentToCanvas(playerHealthText, canvas.transform);
            ReparentToCanvas(playerHealthBar, canvas.transform);
            ReparentToCanvas(depositedCoinsText, canvas.transform);
            ReparentToCanvas(waveText, canvas.transform);
            ReparentToCanvas(statusMessageText, canvas.transform);
            ReparentToCanvas(timerText, canvas.transform);
            ReparentToCanvas(ammoText, canvas.transform);
            ReparentToCanvas(grenadeText, canvas.transform);
            ReparentToCanvas(interactPromptText, canvas.transform);
        }

        // Arriba izquierda: Monedas (1 sola línea) + Vida compacta debajo
        ConfigureHudText(carriedCoinsText, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -18f), new Vector2(380f, 40f), 30f, TextAlignmentOptions.TopLeft, Color.white, noWrap: true);

        ConfigureHudText(playerHealthText, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -62f), new Vector2(260f, 28f), 22f, TextAlignmentOptions.TopLeft, new Color(0.92f, 1f, 0.92f), noWrap: true);

        if (playerHealthBar != null)
        {
            RectTransform barRt = playerHealthBar.GetComponent<RectTransform>();
            if (barRt != null)
            {
                barRt.anchorMin = new Vector2(0f, 1f);
                barRt.anchorMax = new Vector2(0f, 1f);
                barRt.pivot = new Vector2(0f, 1f);
                barRt.anchoredPosition = new Vector2(28f, -92f);
                barRt.sizeDelta = new Vector2(240f, 18f);
            }
        }

        // Arriba centro (dentro de Pill_TopCenter 680x76, limpio y sin desbordar jamás)
        ConfigureHudText(waveText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -17f), new Vector2(650f, 30f), 20f, TextAlignmentOptions.Center, new Color(0.88f, 0.96f, 1f), noWrap: true);
        if (waveText != null)
        {
            waveText.fontStyle = FontStyles.Bold;
            waveText.enableAutoSizing = true;
            waveText.fontSizeMin = 14f;
            waveText.fontSizeMax = 20f;
            waveText.overflowMode = TextOverflowModes.Truncate;
        }

        // Notificación flotante tipo toast abajo-centro (sobre la barra de armas -> 0 solapes arriba!)
        ConfigureHudText(statusMessageText, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 48f), new Vector2(660f, 38f), 17.5f, TextAlignmentOptions.Center, new Color(1f, 0.96f, 0.82f), noWrap: false);
        if (statusMessageText != null)
        {
            statusMessageText.fontStyle = FontStyles.Bold;
            statusMessageText.enableAutoSizing = true;
            statusMessageText.fontSizeMin = 13f;
            statusMessageText.fontSizeMax = 18f;
            statusMessageText.overflowMode = TextOverflowModes.Truncate;
        }

        // Arriba derecha (pegado a la esquina derecha)
        ConfigureHudText(depositedCoinsText, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-28f, -18f), new Vector2(320f, 40f), 30f, TextAlignmentOptions.TopRight, Color.white, noWrap: true);

        // Abajo izquierda: Temporizador
        ConfigureHudText(timerText, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(28f, 22f), new Vector2(320f, 40f), 30f, TextAlignmentOptions.BottomLeft, Color.white, noWrap: true);

        // Abajo derecha: Arma/munición y granadas justo debajo en orden limpio
        ConfigureHudText(ammoText, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-28f, 52f), new Vector2(480f, 40f), 30f, TextAlignmentOptions.BottomRight, Color.white, noWrap: true);

        ConfigureHudText(grenadeText, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-28f, 20f), new Vector2(380f, 30f), 22f, TextAlignmentOptions.BottomRight, new Color(0.96f, 0.86f, 0.45f), noWrap: true);

        // Aviso de interacción debajo de la mirilla
        ConfigureHudText(interactPromptText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -72f), new Vector2(620f, 34f), 19f, TextAlignmentOptions.Center, new Color(1f, 0.94f, 0.48f), noWrap: true);
        if (interactPromptText != null)
        {
            interactPromptText.fontStyle = FontStyles.Bold;
            interactPromptText.enableAutoSizing = true;
            interactPromptText.fontSizeMin = 14f;
            interactPromptText.fontSizeMax = 19f;
        }
    }

    private static void ReparentToCanvas(Component comp, Transform canvasTr)
    {
        if (comp == null || canvasTr == null) return;
        if (comp.transform.parent != canvasTr)
            comp.transform.SetParent(canvasTr, false);
    }

    private static void ConfigureHudText(
        TMP_Text tmp,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 sizeDelta,
        float fontSize, TextAlignmentOptions alignment, Color color, bool noWrap)
    {
        if (tmp == null) return;
        RectTransform rt = tmp.rectTransform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = false;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.textWrappingMode = noWrap ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
    }

    /// <summary>
    /// Genera una textura circular real 512x512 de mira telescópica (exterior negro,
    /// viñeta óptica circular, retícula Duplex Mil-Dot y punto rojo central).
    /// </summary>
    public static Texture2D CreateCircularScopeTexture(int size = 512)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        Color black = new Color(0.01f, 0.01f, 0.015f, 1f);
        Color lensTint = new Color(0.04f, 0.12f, 0.07f, 0.07f);
        Color lineCol = new Color(0f, 0f, 0f, 0.94f);
        Color redDot = new Color(1f, 0.12f, 0.12f, 0.96f);

        float outerR = 0.455f;
        float vignetteInner = 0.405f;
        float[] tickOffsets = { 0.075f, 0.15f, 0.225f, 0.30f };

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size - 0.5f;
            float ay = Mathf.Abs(ny);

            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size - 0.5f;
                float ax = Mathf.Abs(nx);
                float r = Mathf.Sqrt(nx * nx + ny * ny);

                Color c;
                if (r >= outerR)
                {
                    c = black;
                }
                else
                {
                    c = lensTint;
                    if (r > vignetteInner)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, (r - vignetteInner) / (outerR - vignetteInner));
                        c = Color.Lerp(lensTint, black, t);
                    }

                    // Retícula Duplex (fina en el centro, gruesa hacia los bordes)
                    bool thickZone = ax > 0.23f || ay > 0.23f;
                    float halfWidth = thickZone ? 0.0052f : 0.0018f;
                    bool onH = ay <= halfWidth;
                    bool onV = ax <= halfWidth;

                    // Marcas Mil-Dot a lo largo de ambos ejes
                    bool onTick = false;
                    if (!onH && !onV)
                    {
                        foreach (float off in tickOffsets)
                        {
                            if (Mathf.Abs(ax - off) <= 0.0022f && ay <= 0.011f) { onTick = true; break; }
                            if (Mathf.Abs(ay - off) <= 0.0022f && ax <= 0.011f) { onTick = true; break; }
                        }
                    }

                    if (onH || onV || onTick)
                        c = Color.Lerp(c, lineCol, lineCol.a);

                    if (r <= 0.0055f)
                        c = redDot;
                }

                pixels[y * size + x] = c;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    public static Sprite CreateRuntimeCircularScopeSprite()
    {
        Texture2D tex = CreateCircularScopeTexture(512);
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    public static GameObject BuildScopeOverlayUI(Transform canvasParent, Sprite scopeSprite = null)
    {
        GameObject root = new GameObject("SniperScopeOverlay", typeof(RectTransform));
        root.transform.SetParent(canvasParent, false);
        root.transform.SetAsFirstSibling();

        RectTransform rootRt = root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        Color maskColor = new Color(0.01f, 0.01f, 0.015f, 1f);

        // Cuadrado 1:1 central (misma altura que la pantalla) para que el círculo sea SIEMPRE perfectamente redondo
        GameObject circleObj = new GameObject("ScopeCircle", typeof(RectTransform));
        circleObj.transform.SetParent(root.transform, false);
        RectTransform circleRt = circleObj.GetComponent<RectTransform>();
        circleRt.anchorMin = new Vector2(0.5f, 0f);
        circleRt.anchorMax = new Vector2(0.5f, 1f);
        circleRt.pivot = new Vector2(0.5f, 0.5f);
        circleRt.offsetMin = Vector2.zero;
        circleRt.offsetMax = Vector2.zero;

        AspectRatioFitter fitter = circleObj.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        fitter.aspectRatio = 1f;

        Image circleImg = circleObj.AddComponent<Image>();
        circleImg.sprite = scopeSprite != null ? scopeSprite : CreateRuntimeCircularScopeSprite();
        circleImg.color = Color.white;
        circleImg.preserveAspect = false;
        circleImg.raycastTarget = false;

        // Bandas negras laterales pegadas exactamente al borde izquierdo y derecho del cuadrado central
        CreateScopeSidePanel(circleObj.transform, "SideMaskLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0.5f), new Vector2(2800f, 0f), maskColor);
        CreateScopeSidePanel(circleObj.transform, "SideMaskRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(2800f, 0f), maskColor);

        root.SetActive(false);
        return root;
    }

    private static void CreateScopeSidePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = sizeDelta;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    void Update()
    {
        UpdateCombatFeedbackVisuals();

        if (isGameOver)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                RestartScene(skipMainMenu: true);
            }
            return;
        }

        if (CurrentState != GameState.Playing)
            return;

        elapsedPlayTime += Time.deltaTime;
        bool pauseTimerForIntermission = cachedWaveManager != null && cachedWaveManager.IsIntermission;
        if (!pauseTimerForIntermission)
        {
            timeRemaining -= Time.deltaTime;
            if (timeRemaining <= 0f)
            {
                timeRemaining = 0f;
                EndGame();
            }
        }

        UpdateTimerUI();
    }

    public void TriggerHitmarker(bool isKill, bool isHeadshot = false)
    {
        if (hitmarkerRoot == null || hitmarkerTicks == null) return;

        hitmarkerDuration = isKill ? 0.30f : (isHeadshot ? 0.22f : 0.15f);
        hitmarkerTimer = hitmarkerDuration;
        if (isKill && isHeadshot)
            hitmarkerBaseColor = new Color(1f, 0.78f, 0.12f, 1f);
        else if (isKill)
            hitmarkerBaseColor = new Color(1f, 0.22f, 0.20f, 1f);
        else if (isHeadshot)
            hitmarkerBaseColor = new Color(1f, 0.86f, 0.25f, 1f);
        else
            hitmarkerBaseColor = new Color(1f, 1f, 1f, 0.96f);

        hitmarkerRoot.transform.localScale = Vector3.one * (isKill ? (isHeadshot ? 1.55f : 1.38f) : (isHeadshot ? 1.22f : 1.0f));
        hitmarkerRoot.SetActive(true);
    }

    public void ShowCombatCallout(string title, string subtitle, Color accentColor, float duration = 2.25f)
    {
        if (calloutRoot == null) return;

        calloutDuration = Mathf.Max(0.4f, duration);
        calloutTimer = calloutDuration;
        if (calloutAccentBar != null) calloutAccentBar.color = accentColor;
        if (calloutTitleText != null)
        {
            calloutTitleText.text = title;
            calloutTitleText.color = accentColor;
        }
        if (calloutSubText != null)
            calloutSubText.text = subtitle;

        calloutRoot.SetActive(true);
        calloutRoot.transform.localScale = Vector3.one * 1.28f;
        if (calloutGroup != null) calloutGroup.alpha = 1f;
    }

    public void FlashDamageOverlay(float intensity = 0.55f)
    {
        damageFlashAlpha = Mathf.Clamp(Mathf.Max(damageFlashAlpha, intensity), 0f, 0.85f);
    }

    public void FlashHealOverlay()
    {
        healFlashAlpha = 0.42f;
    }

    public void PulseCrosshair(float amount = 1f)
    {
        crosshairShotSpread = Mathf.Clamp(crosshairShotSpread + amount * 11f, 0f, 26f);
    }

    public void SetCrosshairMovementSpread(float normalizedSpeed)
    {
        crosshairMoveSpread = Mathf.Clamp01(normalizedSpeed) * 9f;
    }

    private void EnsureCombatFeedbackUI()
    {
        Canvas canvas = timerText != null ? timerText.canvas : FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        // 1. Viñeta radial de daño / salud baja / curación
        Transform oldVig = canvas.transform.Find("CombatDamageVignette");
        if (oldVig != null) Destroy(oldVig.gameObject);

        GameObject vigObj = new GameObject("CombatDamageVignette", typeof(RectTransform), typeof(Image));
        vigObj.transform.SetParent(canvas.transform, false);
        RectTransform vRt = vigObj.GetComponent<RectTransform>();
        vRt.anchorMin = Vector2.zero;
        vRt.anchorMax = Vector2.one;
        vRt.offsetMin = Vector2.zero;
        vRt.offsetMax = Vector2.zero;
        damageVignetteImage = vigObj.GetComponent<Image>();
        damageVignetteImage.sprite = CreateBloodSplatterScreenSprite(256);
        damageVignetteImage.color = new Color(0.85f, 0.04f, 0.04f, 0f);
        damageVignetteImage.raycastTarget = false;
        vigObj.transform.SetSiblingIndex(scopeOverlay != null ? 1 : 0);

        // 2. Fondos tácticos oscuros discretos detrás de las esquinas del HUD para máxima legibilidad
        Transform oldBackdrops = canvas.transform.Find("HudBackdrops");
        if (oldBackdrops != null) Destroy(oldBackdrops.gameObject);

        GameObject bdRoot = new GameObject("HudBackdrops", typeof(RectTransform));
        bdRoot.transform.SetParent(canvas.transform, false);
        RectTransform bdRt = bdRoot.GetComponent<RectTransform>();
        bdRt.anchorMin = Vector2.zero;
        bdRt.anchorMax = Vector2.one;
        bdRt.offsetMin = Vector2.zero;
        bdRt.offsetMax = Vector2.zero;
        bdRoot.transform.SetSiblingIndex(vigObj.transform.GetSiblingIndex() + 1);
        hudBackdropsRoot = bdRoot;

        Color pillBg = new Color(0.03f, 0.06f, 0.11f, 0.68f);
        Color pillAccent = new Color(0.96f, 0.76f, 0.24f, 0.80f);
        CreateHudPill(bdRoot.transform, "Pill_TopLeft", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(285f, 110f), pillBg, pillAccent);
        CreateHudPill(bdRoot.transform, "Pill_MissionObj", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -154f), new Vector2(285f, 108f), pillBg, new Color(1f, 0.58f, 0.16f, 0.80f));
        CreateHudPill(bdRoot.transform, "Pill_TopCenter", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(680f, 74f), new Color(0.03f, 0.06f, 0.12f, 0.76f), new Color(0.38f, 0.80f, 1f, 0.85f));
        CreateHudPill(bdRoot.transform, "Pill_TopRight", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -10f), new Vector2(220f, 52f), pillBg, pillAccent);
        CreateHudPill(bdRoot.transform, "Pill_BottomLeft", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(252f, 52f), pillBg, new Color(0.85f, 0.92f, 1f, 0.60f));
        CreateHudPill(bdRoot.transform, "Pill_BottomRight", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 12f), new Vector2(445f, 114f), pillBg, pillAccent);

        // 2b. Brújula táctica superior + Lista de Objetivos de Misión + Indicador de Vendas/Sangrado
        TMP_FontAsset font = timerText != null ? timerText.font : TMP_Settings.defaultFontAsset;
        bandageText = CreateOverlayHudText(canvas.transform, "BandageText", font,
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-28f, 92f), new Vector2(400f, 26f), 19f, TextAlignmentOptions.BottomRight, new Color(0.75f, 0.96f, 0.82f));
        bandageText.text = "[H] Vendas: 3/5  |  [V/9] Cuchillo";

        bleedingAlertText = CreateOverlayHudText(canvas.transform, "BleedingAlertText", font,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 96f), new Vector2(640f, 32f), 20f, TextAlignmentOptions.Center, new Color(1f, 0.25f, 0.22f));
        bleedingAlertText.fontStyle = FontStyles.Bold;
        bleedingAlertText.text = "¡SANGRANDO! Pulsa [H] para usar Venda";
        bleedingAlertText.gameObject.SetActive(false);

        compassText = CreateOverlayHudText(canvas.transform, "CompassText", font,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -49f), new Vector2(650f, 26f), 16f, TextAlignmentOptions.Center, new Color(1f, 0.88f, 0.46f));
        compassText.fontStyle = FontStyles.Bold;
        compassText.enableAutoSizing = true;
        compassText.fontSizeMin = 12.5f;
        compassText.fontSizeMax = 16.5f;

        missionObjectivesText = CreateOverlayHudText(canvas.transform, "MissionObjectivesText", font,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(26f, -162f), new Vector2(268f, 94f), 16f, TextAlignmentOptions.TopLeft, new Color(0.90f, 0.94f, 0.98f));
        missionObjectivesText.textWrappingMode = TextWrappingModes.Normal;

        // Fondo glass para los avisos flotantes (abajo-centro) y el aviso [E] bajo la mirilla
        Transform oldToast = canvas.transform.Find("StatusToastBg");
        if (oldToast != null) Destroy(oldToast.gameObject);
        statusToastBg = new GameObject("StatusToastBg", typeof(RectTransform), typeof(Image));
        statusToastBg.transform.SetParent(canvas.transform, false);
        RectTransform stBgRt = statusToastBg.GetComponent<RectTransform>();
        stBgRt.anchorMin = new Vector2(0.5f, 0f);
        stBgRt.anchorMax = new Vector2(0.5f, 0f);
        stBgRt.pivot = new Vector2(0.5f, 0f);
        stBgRt.anchoredPosition = new Vector2(0f, 46f);
        stBgRt.sizeDelta = new Vector2(680f, 42f);
        Image stBgImg = statusToastBg.GetComponent<Image>();
        stBgImg.color = new Color(0.03f, 0.06f, 0.12f, 0.78f);
        stBgImg.raycastTarget = false;
        statusToastBg.transform.SetSiblingIndex(bdRoot.transform.GetSiblingIndex() + 1);
        statusToastBg.SetActive(false);

        Transform oldPromptBg = canvas.transform.Find("InteractPromptBg");
        if (oldPromptBg != null) Destroy(oldPromptBg.gameObject);
        interactPromptBg = new GameObject("InteractPromptBg", typeof(RectTransform), typeof(Image));
        interactPromptBg.transform.SetParent(canvas.transform, false);
        RectTransform ipBgRt = interactPromptBg.GetComponent<RectTransform>();
        ipBgRt.anchorMin = new Vector2(0.5f, 0.5f);
        ipBgRt.anchorMax = new Vector2(0.5f, 0.5f);
        ipBgRt.pivot = new Vector2(0.5f, 0.5f);
        ipBgRt.anchoredPosition = new Vector2(0f, -72f);
        ipBgRt.sizeDelta = new Vector2(560f, 38f);
        Image ipBgImg = interactPromptBg.GetComponent<Image>();
        ipBgImg.color = new Color(0.03f, 0.06f, 0.12f, 0.76f);
        ipBgImg.raycastTarget = false;
        interactPromptBg.transform.SetSiblingIndex(bdRoot.transform.GetSiblingIndex() + 1);
        interactPromptBg.SetActive(false);

        if (statusMessageText != null)
            statusMessageText.rectTransform.anchoredPosition = new Vector2(0f, 48f);

        RefreshObjectivesPanelText();

        // 3. Mirilla táctica dinámica de 4 barras + punto central (reemplaza visualmente el punto rojo estático)
        if (defaultCrosshair != null)
            defaultCrosshair.SetActive(false);

        Transform oldCh = canvas.transform.Find("TacticalCrosshair");
        if (oldCh != null) Destroy(oldCh.gameObject);

        tacticalCrosshairRoot = new GameObject("TacticalCrosshair", typeof(RectTransform));
        tacticalCrosshairRoot.transform.SetParent(canvas.transform, false);
        RectTransform chRt = tacticalCrosshairRoot.GetComponent<RectTransform>();
        chRt.anchorMin = new Vector2(0.5f, 0.5f);
        chRt.anchorMax = new Vector2(0.5f, 0.5f);
        chRt.pivot = new Vector2(0.5f, 0.5f);
        chRt.anchoredPosition = Vector2.zero;
        chRt.sizeDelta = new Vector2(64f, 64f);

        Color chColor = new Color(1f, 1f, 1f, 0.88f);
        chTop = CreateCrosshairBar(tacticalCrosshairRoot.transform, "Top", new Vector2(2.5f, 10f), new Vector2(0f, 11f), chColor);
        chBottom = CreateCrosshairBar(tacticalCrosshairRoot.transform, "Bottom", new Vector2(2.5f, 10f), new Vector2(0f, -11f), chColor);
        chLeft = CreateCrosshairBar(tacticalCrosshairRoot.transform, "Left", new Vector2(10f, 2.5f), new Vector2(-11f, 0f), chColor);
        chRight = CreateCrosshairBar(tacticalCrosshairRoot.transform, "Right", new Vector2(10f, 2.5f), new Vector2(11f, 0f), chColor);
        CreateCrosshairBar(tacticalCrosshairRoot.transform, "CenterDot", new Vector2(3.5f, 3.5f), Vector2.zero, new Color(1f, 0.25f, 0.22f, 0.95f));
        defaultCrosshair = tacticalCrosshairRoot;

        // 4. Hitmarker táctico en X (4 trazos a 45°)
        Transform oldHm = canvas.transform.Find("CombatHitmarker");
        if (oldHm != null) Destroy(oldHm.gameObject);

        hitmarkerRoot = new GameObject("CombatHitmarker", typeof(RectTransform));
        hitmarkerRoot.transform.SetParent(canvas.transform, false);
        RectTransform hmRt = hitmarkerRoot.GetComponent<RectTransform>();
        hmRt.anchorMin = new Vector2(0.5f, 0.5f);
        hmRt.anchorMax = new Vector2(0.5f, 0.5f);
        hmRt.pivot = new Vector2(0.5f, 0.5f);
        hmRt.anchoredPosition = Vector2.zero;
        hmRt.sizeDelta = new Vector2(48f, 48f);

        hitmarkerTicks = new Image[4];
        Vector2[] dirs = { new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) };
        float[] angles = { 45f, -45f, -45f, 45f };
        for (int i = 0; i < 4; i++)
        {
            RectTransform tRt = CreateCrosshairBar(hitmarkerRoot.transform, $"Tick_{i}", new Vector2(13f, 2.8f), dirs[i] * 11f, Color.white);
            tRt.localRotation = Quaternion.Euler(0f, 0f, angles[i]);
            hitmarkerTicks[i] = tRt.GetComponent<Image>();
        }
        hitmarkerRoot.SetActive(false);

        // 5. Banner animado de Baja Instantánea / Tiro a la Cabeza (debajo del banner de descanso -> 0 solapes!)
        Transform oldCallout = canvas.transform.Find("CombatCalloutBanner");
        if (oldCallout != null) Destroy(oldCallout.gameObject);

        calloutRoot = new GameObject("CombatCalloutBanner", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        calloutRoot.transform.SetParent(canvas.transform, false);
        RectTransform cRt = calloutRoot.GetComponent<RectTransform>();
        cRt.anchorMin = new Vector2(0.5f, 1f);
        cRt.anchorMax = new Vector2(0.5f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.anchoredPosition = new Vector2(0f, -204f);
        cRt.sizeDelta = new Vector2(540f, 74f);
        Image cBg = calloutRoot.GetComponent<Image>();
        cBg.color = new Color(0.04f, 0.06f, 0.10f, 0.86f);
        cBg.raycastTarget = false;
        calloutGroup = calloutRoot.GetComponent<CanvasGroup>();
        calloutGroup.blocksRaycasts = false;
        calloutGroup.interactable = false;

        GameObject barObj = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
        barObj.transform.SetParent(calloutRoot.transform, false);
        RectTransform bRt = barObj.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0f, 1f);
        bRt.anchorMax = new Vector2(1f, 1f);
        bRt.pivot = new Vector2(0.5f, 1f);
        bRt.anchoredPosition = Vector2.zero;
        bRt.sizeDelta = new Vector2(0f, 4f);
        calloutAccentBar = barObj.GetComponent<Image>();
        calloutAccentBar.raycastTarget = false;

        calloutTitleText = CreateOverlayHudText(calloutRoot.transform, "CalloutTitle", font,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -10f), new Vector2(-24f, 38f), 32f, TextAlignmentOptions.Center, new Color(1f, 0.80f, 0.18f));
        calloutTitleText.fontStyle = FontStyles.Bold;

        calloutSubText = CreateOverlayHudText(calloutRoot.transform, "CalloutSub", font,
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 10f), new Vector2(-24f, 26f), 17f, TextAlignmentOptions.Center, new Color(0.92f, 0.95f, 0.98f));

        calloutRoot.SetActive(false);

        // 6. Banner persistente de Preparación Inicial y Descanso Táctico
        EnsureIntermissionBannerUI(canvas.transform, font);

        // 7. Pantalla táctica de muerte del jugador ("HAS CAÍDO") + Fundido a negro al reaparecer
        EnsurePlayerDeathScreenUI(canvas.transform, font);

        // 8. Indicadores direccionales de daño (arcos curvos rojos alrededor de la mirilla)
        EnsureDamageDirectionArcsUI(canvas.transform);

        if (playerHealthBar != null && playerHealthBar.fillRect != null)
            healthBarFillImage = playerHealthBar.fillRect.GetComponent<Image>();
    }

    private void EnsureIntermissionBannerUI(Transform canvasParent, TMP_FontAsset font)
    {
        Transform old = canvasParent.Find("IntermissionBanner");
        if (old != null) Destroy(old.gameObject);

        intermissionBannerRoot = new GameObject("IntermissionBanner", typeof(RectTransform), typeof(Image));
        intermissionBannerRoot.transform.SetParent(canvasParent, false);
        RectTransform rt = intermissionBannerRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -122f);
        rt.sizeDelta = new Vector2(660f, 72f);

        Image bg = intermissionBannerRoot.GetComponent<Image>();
        bg.color = new Color(0.04f, 0.08f, 0.14f, 0.86f);
        bg.raycastTarget = false;

        GameObject topBar = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(intermissionBannerRoot.transform, false);
        RectTransform tbRt = topBar.GetComponent<RectTransform>();
        tbRt.anchorMin = new Vector2(0f, 1f);
        tbRt.anchorMax = new Vector2(1f, 1f);
        tbRt.pivot = new Vector2(0.5f, 1f);
        tbRt.anchoredPosition = Vector2.zero;
        tbRt.sizeDelta = new Vector2(0f, 4f);
        intermissionAccentBar = topBar.GetComponent<Image>();
        intermissionAccentBar.color = new Color(0.28f, 0.92f, 0.56f);
        intermissionAccentBar.raycastTarget = false;

        intermissionTitleText = CreateOverlayHudText(intermissionBannerRoot.transform, "IntermissionTitle", font,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -8f), new Vector2(-24f, 32f), 24f, TextAlignmentOptions.Center, new Color(0.45f, 1f, 0.70f));
        intermissionTitleText.fontStyle = FontStyles.Bold;

        intermissionSubText = CreateOverlayHudText(intermissionBannerRoot.transform, "IntermissionSub", font,
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 13f), new Vector2(-24f, 24f), 15.5f, TextAlignmentOptions.Center, new Color(0.92f, 0.96f, 1f));

        // Barra de progreso inferior
        GameObject track = new GameObject("ProgressTrack", typeof(RectTransform), typeof(Image));
        track.transform.SetParent(intermissionBannerRoot.transform, false);
        RectTransform trRt = track.GetComponent<RectTransform>();
        trRt.anchorMin = new Vector2(0f, 0f);
        trRt.anchorMax = new Vector2(1f, 0f);
        trRt.pivot = new Vector2(0.5f, 0f);
        trRt.anchoredPosition = new Vector2(0f, 3f);
        trRt.sizeDelta = new Vector2(-24f, 6f);
        Image trImg = track.GetComponent<Image>();
        trImg.color = new Color(1f, 1f, 1f, 0.14f);
        trImg.raycastTarget = false;

        GameObject fill = new GameObject("ProgressFill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(track.transform, false);
        RectTransform flRt = fill.GetComponent<RectTransform>();
        flRt.anchorMin = Vector2.zero;
        flRt.anchorMax = Vector2.one;
        flRt.offsetMin = Vector2.zero;
        flRt.offsetMax = Vector2.zero;
        intermissionFillImg = fill.GetComponent<Image>();
        intermissionFillImg.color = new Color(0.28f, 0.92f, 0.56f);
        intermissionFillImg.type = Image.Type.Filled;
        intermissionFillImg.fillMethod = Image.FillMethod.Horizontal;
        intermissionFillImg.raycastTarget = false;

        intermissionBannerRoot.SetActive(false);
    }

    private void EnsureDamageDirectionArcsUI(Transform canvasParent)
    {
        Transform old = canvasParent.Find("DamageDirectionArcs");
        if (old != null) Destroy(old.gameObject);

        damageDirectionRoot = new GameObject("DamageDirectionArcs", typeof(RectTransform));
        damageDirectionRoot.transform.SetParent(canvasParent, false);
        RectTransform rootRt = damageDirectionRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = new Vector2(0.5f, 0.5f);
        rootRt.anchorMax = new Vector2(0.5f, 0.5f);
        rootRt.pivot = new Vector2(0.5f, 0.5f);
        rootRt.anchoredPosition = Vector2.zero;
        rootRt.sizeDelta = new Vector2(300f, 300f);

        Sprite arcSprite = CreateDamageArcSprite(128);
        damageArcSlots = new DamageArcSlot[3];
        for (int i = 0; i < damageArcSlots.Length; i++)
        {
            GameObject slotObj = new GameObject($"DamageArc_{i}", typeof(RectTransform), typeof(Image));
            slotObj.transform.SetParent(damageDirectionRoot.transform, false);
            RectTransform rt = slotObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(270f, 270f);

            Image img = slotObj.GetComponent<Image>();
            img.sprite = arcSprite;
            img.color = new Color(1f, 0.14f, 0.12f, 0f);
            img.raycastTarget = false;
            slotObj.SetActive(false);

            damageArcSlots[i] = new DamageArcSlot { rt = rt, img = img, timer = 0f, duration = 0.95f };
        }
    }

    private static Sprite CreateDamageArcSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        // Arco curvo superior centrado en +Y (0° = enemigo enfrente; al rotar Z apunta en cualquier dirección!)
        for (int y = 0; y < size; y++)
        {
            float ny = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float angleFromTop = Mathf.Atan2(Mathf.Abs(nx), ny) * Mathf.Rad2Deg; // 0° arriba (+Y)

                float radialBand = 1f - Mathf.Clamp01(Mathf.Abs(r - 0.80f) / 0.11f);
                float angularMask = 1f - Mathf.SmoothStep(16f, 44f, angleFromTop);
                float chevronTip = (angleFromTop < 12f && r > 0.78f && r < 0.94f) ? (1f - angleFromTop / 12f) * 0.45f : 0f;

                float alpha = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, radialBand) * angularMask + chevronTip * angularMask);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private void EnsurePlayerDeathScreenUI(Transform canvasParent, TMP_FontAsset font)
    {
        Transform oldDeath = canvasParent.Find("PlayerDeathOverlay");
        if (oldDeath != null) Destroy(oldDeath.gameObject);

        deathScreenRoot = new GameObject("PlayerDeathOverlay", typeof(RectTransform), typeof(CanvasGroup));
        deathScreenRoot.transform.SetParent(canvasParent, false);
        RectTransform rootRt = deathScreenRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        deathScreenGroup = deathScreenRoot.GetComponent<CanvasGroup>();
        deathScreenGroup.alpha = 0f;
        deathScreenGroup.blocksRaycasts = false;
        deathScreenGroup.interactable = false;

        // Fondo carmesí oscuro translúcido para dejar ver la caída de cámara detrás
        GameObject bg = new GameObject("CrimsonBackdrop", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(deathScreenRoot.transform, false);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bgImg = bg.GetComponent<Image>();
        bgImg.color = new Color(0.20f, 0.015f, 0.025f, 0.62f);
        bgImg.raycastTarget = false;

        // Banda táctica central
        GameObject band = new GameObject("DeathBanner", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(deathScreenRoot.transform, false);
        RectTransform bandRt = band.GetComponent<RectTransform>();
        bandRt.anchorMin = new Vector2(0f, 0.5f);
        bandRt.anchorMax = new Vector2(1f, 0.5f);
        bandRt.pivot = new Vector2(0.5f, 0.5f);
        bandRt.anchoredPosition = Vector2.zero;
        bandRt.sizeDelta = new Vector2(0f, 250f);
        Image bandImg = band.GetComponent<Image>();
        bandImg.color = new Color(0.04f, 0.015f, 0.02f, 0.84f);
        bandImg.raycastTarget = false;

        CreateHudPill(band.transform, "TopRedBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 4f), new Color(0.95f, 0.14f, 0.16f, 0.95f), new Color(1f, 0.3f, 0.25f, 0.95f));
        CreateHudPill(band.transform, "BotRedBar", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 4f), new Color(0.95f, 0.14f, 0.16f, 0.95f), new Color(1f, 0.3f, 0.25f, 0.95f));

        TMP_Text eyebrow = CreateOverlayHudText(band.transform, "DeathEyebrow", font,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -18f), new Vector2(680f, 26f), 18f, TextAlignmentOptions.Center, new Color(1f, 0.52f, 0.48f));
        eyebrow.text = "BAJA EN COMBATE";

        TMP_Text title = CreateOverlayHudText(band.transform, "DeathTitle", font,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -44f), new Vector2(920f, 76f), 64f, TextAlignmentOptions.Center, new Color(1f, 0.20f, 0.18f));
        title.fontStyle = FontStyles.Bold;
        title.text = "HAS CAÍDO";

        deathDetailsText = CreateOverlayHudText(band.transform, "DeathDetails", font,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -124f), new Vector2(980f, 34f), 22f, TextAlignmentOptions.Center, new Color(0.95f, 0.88f, 0.86f));

        // Barra de progreso del respawn
        GameObject barBg = new GameObject("RespawnBarBg", typeof(RectTransform), typeof(Image));
        barBg.transform.SetParent(band.transform, false);
        RectTransform barBgRt = barBg.GetComponent<RectTransform>();
        barBgRt.anchorMin = new Vector2(0.5f, 0f);
        barBgRt.anchorMax = new Vector2(0.5f, 0f);
        barBgRt.pivot = new Vector2(0.5f, 0f);
        barBgRt.anchoredPosition = new Vector2(0f, 62f);
        barBgRt.sizeDelta = new Vector2(460f, 10f);
        barBg.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);
        barBg.GetComponent<Image>().raycastTarget = false;

        GameObject barFill = new GameObject("RespawnBarFill", typeof(RectTransform), typeof(Image));
        barFill.transform.SetParent(barBg.transform, false);
        RectTransform fillRt = barFill.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        deathProgressFill = barFill.GetComponent<Image>();
        deathProgressFill.color = new Color(1f, 0.26f, 0.22f, 0.95f);
        deathProgressFill.type = Image.Type.Filled;
        deathProgressFill.fillMethod = Image.FillMethod.Horizontal;
        deathProgressFill.fillOrigin = 0;
        deathProgressFill.fillAmount = 1f;
        deathProgressFill.raycastTarget = false;

        deathCountdownText = CreateOverlayHudText(band.transform, "DeathCountdown", font,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 30f), new Vector2(680f, 28f), 21f, TextAlignmentOptions.Center, new Color(1f, 0.86f, 0.42f));

        deathSkipHintText = CreateOverlayHudText(band.transform, "DeathSkipHint", font,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 8f), new Vector2(560f, 22f), 16f, TextAlignmentOptions.Center, new Color(0.80f, 0.84f, 0.90f));
        deathSkipHintText.text = "";

        // Capa de fundido a negro suave para el transporte al Refugio
        Transform oldBlack = canvasParent.Find("DeathBlackoutFade");
        if (oldBlack != null) Destroy(oldBlack.gameObject);
        GameObject blackObj = new GameObject("DeathBlackoutFade", typeof(RectTransform), typeof(Image));
        blackObj.transform.SetParent(canvasParent, false);
        RectTransform bkRt = blackObj.GetComponent<RectTransform>();
        bkRt.anchorMin = Vector2.zero;
        bkRt.anchorMax = Vector2.one;
        bkRt.offsetMin = Vector2.zero;
        bkRt.offsetMax = Vector2.zero;
        deathBlackoutImage = blackObj.GetComponent<Image>();
        deathBlackoutImage.color = new Color(0f, 0f, 0f, 0f);
        deathBlackoutImage.raycastTarget = false;
        blackObj.SetActive(false);

        deathScreenRoot.SetActive(false);
    }

    public void ShowPlayerDeathScreen(int coinsLost, float totalRespawnSeconds)
    {
        if (deathScreenRoot == null) return;

        deathScreenRoot.SetActive(true);
        deathScreenRoot.transform.SetAsLastSibling();
        if (deathBlackoutImage != null)
            deathBlackoutImage.transform.SetAsLastSibling();

        if (deathDetailsText != null)
        {
            deathDetailsText.text = coinsLost > 0
                ? $"Has perdido {coinsLost} monedas sin depositar  |  Base a salvo: {depositedCoins}"
                : $"Tus {depositedCoins} monedas guardadas en el Refugio siguen a salvo";
        }
        UpdatePlayerDeathScreen(1f, totalRespawnSeconds, totalRespawnSeconds, allowSkip: false);
    }

    public void UpdatePlayerDeathScreen(float overlayAlpha, float remainingSeconds, float totalSeconds, bool allowSkip)
    {
        if (deathScreenRoot == null) return;
        if (deathScreenGroup != null)
            deathScreenGroup.alpha = Mathf.Clamp01(overlayAlpha);

        if (deathProgressFill != null)
            deathProgressFill.fillAmount = totalSeconds > 0.01f ? Mathf.Clamp01(remainingSeconds / totalSeconds) : 0f;

        if (deathCountdownText != null)
            deathCountdownText.text = $"Reapareciendo en el Refugio en {Mathf.CeilToInt(Mathf.Max(0f, remainingSeconds))}s...";

        if (deathSkipHintText != null)
            deathSkipHintText.text = allowSkip ? "Pulsa [ESPACIO] para reaparecer ahora" : "";
    }

    public void SetDeathBlackoutAlpha(float alpha)
    {
        if (deathBlackoutImage == null) return;
        float a = Mathf.Clamp01(alpha);
        deathBlackoutImage.gameObject.SetActive(a > 0.005f);
        deathBlackoutImage.color = new Color(0f, 0f, 0f, a);
        if (a > 0.005f)
            deathBlackoutImage.transform.SetAsLastSibling();
    }

    public void HidePlayerDeathScreen()
    {
        if (deathScreenRoot != null)
            deathScreenRoot.SetActive(false);
        SetDeathBlackoutAlpha(0f);
    }

    private static void CreateHudPill(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 pos, Vector2 size, Color bgColor, Color accentColor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.GetComponent<Image>();
        img.color = bgColor;
        img.raycastTarget = false;

        GameObject bar = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(go.transform, false);
        RectTransform bRt = bar.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0f, 1f);
        bRt.anchorMax = new Vector2(1f, 1f);
        bRt.pivot = new Vector2(0.5f, 1f);
        bRt.anchoredPosition = Vector2.zero;
        bRt.sizeDelta = new Vector2(0f, 2.5f);
        Image bImg = bar.GetComponent<Image>();
        bImg.color = accentColor;
        bImg.raycastTarget = false;
    }

    private static RectTransform CreateCrosshairBar(Transform parent, string name, Vector2 size, Vector2 pos, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    private static Sprite CreateBloodSplatterScreenSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        // Generar salpicaduras orgánicas de sangre repartidas por los bordes de la pantalla (centro despejado!)
        System.Random rng = new System.Random(404);
        int splatCount = 34;
        Vector2[] centers = new Vector2[splatCount];
        float[] radii = new float[splatCount];
        for (int i = 0; i < splatCount; i++)
        {
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = (float)(0.74 + rng.NextDouble() * 0.48);
            centers[i] = new Vector2(Mathf.Cos(ang) * dist, Mathf.Sin(ang) * dist);
            radii[i] = (float)(0.10 + rng.NextDouble() * 0.22);
        }

        for (int y = 0; y < size; y++)
        {
            float ny = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size - 0.5f) * 2f;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float baseVig = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.32f, dist)) * 0.72f;

                float splat = 0f;
                if (dist > 0.42f)
                {
                    for (int i = 0; i < splatCount; i++)
                    {
                        float dx = nx - centers[i].x;
                        float dy = ny - centers[i].y;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d < radii[i])
                        {
                            float k = 1f - d / radii[i];
                            splat = Mathf.Max(splat, Mathf.SmoothStep(0f, 1f, k * 1.45f));
                        }
                    }
                }

                float alpha = Mathf.Clamp01(Mathf.Max(baseVig, splat * 0.95f));
                // Bordes arteriales más oscuros donde hay gota concentrada
                float shade = Mathf.Lerp(1.0f, 0.58f, splat);
                pixels[y * size + x] = new Color(shade, shade * 0.85f, shade * 0.85f, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private void UpdateCombatFeedbackVisuals()
    {
        float dt = Time.unscaledDeltaTime;

        // 1. Hitmarker
        if (hitmarkerTimer > 0f && hitmarkerRoot != null && hitmarkerTicks != null)
        {
            hitmarkerTimer = Mathf.Max(0f, hitmarkerTimer - dt);
            float alpha = Mathf.Clamp01(hitmarkerTimer / Mathf.Max(0.01f, hitmarkerDuration));
            Color c = new Color(hitmarkerBaseColor.r, hitmarkerBaseColor.g, hitmarkerBaseColor.b, alpha);
            foreach (Image img in hitmarkerTicks)
                if (img != null) img.color = c;

            if (hitmarkerTimer <= 0f)
                hitmarkerRoot.SetActive(false);
        }

        // 2. Viñeta ensangrentada de daño / sangrado / vida baja / curación
        if (damageVignetteImage != null)
        {
            damageFlashAlpha = Mathf.MoveTowards(damageFlashAlpha, 0f, dt * 1.45f);
            healFlashAlpha = Mathf.MoveTowards(healFlashAlpha, 0f, dt * 1.4f);

            float lowHealthPulse = (IsGameplayActive && currentHealthRatio > 0f && currentHealthRatio <= 0.35f)
                ? (0.26f + 0.16f * Mathf.Sin(Time.unscaledTime * 5.2f))
                : 0f;

            float bleedPulse = (IsGameplayActive && isPlayerBleeding)
                ? (0.42f + 0.22f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.8f)))
                : 0f;

            float redAlpha = Mathf.Max(damageFlashAlpha, Mathf.Max(lowHealthPulse, bleedPulse));
            if (!IsGameplayActive) redAlpha = 0f;

            if (redAlpha >= healFlashAlpha)
                damageVignetteImage.color = new Color(0.76f, 0.025f, 0.03f, redAlpha);
            else
                damageVignetteImage.color = new Color(0.14f, 0.85f, 0.38f, IsGameplayActive ? healFlashAlpha : 0f);
        }

        if (bleedingAlertText != null && bleedingAlertText.gameObject.activeSelf)
        {
            float p = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7.5f);
            bleedingAlertText.color = new Color(1f, 0.20f, 0.18f, p);
        }

        // 2b. Indicadores direccionales de daño girando en tiempo real hacia el atacante
        if (damageArcSlots != null)
        {
            if (cachedMainCamera == null) cachedMainCamera = Camera.main;
            Transform camTr = cachedMainCamera != null ? cachedMainCamera.transform : cachedPlayerTransform;
            Vector3 flatFwd = camTr != null ? new Vector3(camTr.forward.x, 0f, camTr.forward.z).normalized : Vector3.forward;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;

            for (int i = 0; i < damageArcSlots.Length; i++)
            {
                if (damageArcSlots[i].timer <= 0f || damageArcSlots[i].rt == null) continue;
                damageArcSlots[i].timer = Mathf.Max(0f, damageArcSlots[i].timer - dt);

                if (damageArcSlots[i].timer <= 0f || !IsGameplayActive)
                {
                    damageArcSlots[i].rt.gameObject.SetActive(false);
                    continue;
                }

                if (camTr != null)
                {
                    Vector3 toSrc = damageArcSlots[i].worldSourcePos - camTr.position;
                    toSrc.y = 0f;
                    if (toSrc.sqrMagnitude > 0.001f)
                    {
                        float signedDeg = Vector3.SignedAngle(flatFwd, toSrc.normalized, Vector3.up);
                        damageArcSlots[i].rt.localRotation = Quaternion.Euler(0f, 0f, -signedDeg);
                    }
                }

                float alpha = Mathf.Clamp01(damageArcSlots[i].timer / Mathf.Max(0.01f, damageArcSlots[i].duration));
                damageArcSlots[i].img.color = new Color(1f, 0.14f, 0.12f, alpha * 0.92f);
            }
        }

        // 3. Expansión dinámica de la mirilla táctica
        if (chTop != null && chBottom != null && chLeft != null && chRight != null)
        {
            crosshairShotSpread = Mathf.Lerp(crosshairShotSpread, 0f, dt * 12f);
            float gap = 10f + crosshairMoveSpread + crosshairShotSpread;
            chTop.anchoredPosition = new Vector2(0f, gap);
            chBottom.anchoredPosition = new Vector2(0f, -gap);
            chLeft.anchoredPosition = new Vector2(-gap, 0f);
            chRight.anchoredPosition = new Vector2(gap, 0f);
        }

        // 4. Brújula táctica superior apuntando al objetivo activo
        UpdateCompassHUD();

        // 5. Animación del banner de Baja Instantánea / Headshot
        if (calloutTimer > 0f && calloutRoot != null)
        {
            calloutTimer = Mathf.Max(0f, calloutTimer - dt);
            calloutRoot.transform.localScale = Vector3.Lerp(calloutRoot.transform.localScale, Vector3.one, dt * 14f);
            if (calloutGroup != null)
            {
                float fade = calloutTimer < 0.45f ? Mathf.Clamp01(calloutTimer / 0.45f) : 1f;
                calloutGroup.alpha = fade;
            }
            if (calloutTimer <= 0f)
                calloutRoot.SetActive(false);
        }
    }

    private static TMP_Text CreateOverlayHudText(Transform parent, string name, TMP_FontAsset font,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size,
        float fontSize, TextAlignmentOptions align, Color color)
    {
        Transform existing = parent.Find(name);
        if (existing != null) Destroy(existing.gameObject);

        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void RefreshObjectivesPanelText()
    {
        if (missionObjectivesText == null) return;

        int shownCoins = Mathf.Min(totalCoinsDeposited, targetBaseCoins);
        string coinLine = HasMetCoinGoal
            ? $"<color=#6EE7B7>[OK] Base: {shownCoins}/{targetBaseCoins} monedas</color>"
            : $"<color=#FFD166>[ ] Base: {shownCoins}/{targetBaseCoins} monedas</color>";

        int swatTotal = Mathf.Max(1, cachedTotalWaves - 1);
        string waveLine;
        if (cachedWavesCleared)
            waveLine = $"<color=#6EE7B7>[OK] {swatTotal} Oleadas SWAT + Pesadilla</color>";
        else if (cachedIsNightmare)
            waveLine = "<color=#FF5A5A><b>[!] RONDA PESADILLA: Eliminar Criaturas</b></color>";
        else
            waveLine = $"<color=#93C5FD>[ ] Oleadas SWAT ({cachedWave}/{swatTotal}) + Pesadilla</color>";

        string heliLine = cachedExtractionReady
            ? "<color=#4ADE80><b>[>] EXTRAER EN HELICÓPTERO (E)</b></color>"
            : "<color=#94A3B8>[ ] Escapar en Helicóptero</color>";

        missionObjectivesText.text = $"<b>OBJETIVOS DE MISIÓN</b>\n{coinLine}\n{waveLine}\n{heliLine}";
    }

    private void UpdateCompassHUD()
    {
        if (compassText == null || !IsGameplayActive) return;

        if (!searchedSceneRefs)
        {
            searchedSceneRefs = true;
            if (cachedPlayerTransform == null)
            {
                PlayerController pc = FindAnyObjectByType<PlayerController>();
                if (pc != null) cachedPlayerTransform = pc.transform;
            }
            if (cachedRefugeTransform == null)
            {
                DepositBox box = FindAnyObjectByType<DepositBox>();
                if (box != null) cachedRefugeTransform = box.transform;
            }
            if (cachedHeliZoneTransform == null)
            {
                SummitExtractionZone zone = FindAnyObjectByType<SummitExtractionZone>();
                if (zone != null) cachedHeliZoneTransform = zone.transform;
            }
        }

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        Transform refTr = cachedMainCamera != null ? cachedMainCamera.transform : cachedPlayerTransform;
        if (refTr == null) return;

        float yaw = Mathf.Repeat(refTr.eulerAngles.y, 360f);
        string[] dirs = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };
        string cardinal = dirs[Mathf.RoundToInt(yaw / 45f) % 8];

        Vector3 targetPos = Vector3.zero;
        string label = string.Empty;
        Color col = new Color(0.85f, 0.92f, 1f);
        bool hasTarget = false;

        if (cachedWaveManager != null && cachedWaveManager.IsIntermission && cachedRefugeTransform != null)
        {
            targetPos = cachedRefugeTransform.position;
            label = "CASA BASE (Reabastecerse / Tienda)";
            col = new Color(0.32f, 0.96f, 0.62f);
            hasTarget = true;
        }
        else if (cachedExtractionReady && cachedHeliZoneTransform != null)
        {
            targetPos = cachedHeliZoneTransform.position;
            label = "HELICÓPTERO EXTRACCIÓN";
            col = new Color(0.35f, 1f, 0.48f);
            hasTarget = true;
        }
        else if (!HasMetCoinGoal && carriedCoins >= 5 && cachedRefugeTransform != null)
        {
            targetPos = cachedRefugeTransform.position;
            label = $"REFUGIO (Depositar +{carriedCoins})";
            col = new Color(1f, 0.85f, 0.35f);
            hasTarget = true;
        }
        else if (!cachedWavesCleared)
        {
            // Escanear el SWAT vivo más cercano cada 0.4s para guiar sin perder tiempo buscándolo
            if (Time.time >= nextCompassEnemyScanTime)
            {
                nextCompassEnemyScanTime = Time.time + 0.4f;
                cachedNearestEnemy = FindNearestAliveEnemy(refTr.position);
            }

            if (cachedNearestEnemy != null)
            {
                targetPos = cachedNearestEnemy.position;
                label = cachedIsNightmare ? "CRIATURA CERCANA" : "SWAT CERCANO";
                col = cachedIsNightmare ? new Color(1f, 0.22f, 0.20f) : new Color(1f, 0.56f, 0.42f);
                hasTarget = true;
            }
        }
        else if (!HasMetCoinGoal && cachedRefugeTransform != null)
        {
            targetPos = cachedRefugeTransform.position;
            label = $"REFUGIO ({totalCoinsDeposited}/{targetBaseCoins})";
            col = new Color(1f, 0.85f, 0.35f);
            hasTarget = true;
        }

        if (hasTarget)
        {
            Vector3 toTarget = targetPos - refTr.position;
            float dist = toTarget.magnitude;
            Vector3 flatFwd = new Vector3(refTr.forward.x, 0f, refTr.forward.z).normalized;
            Vector3 flatTo = new Vector3(toTarget.x, 0f, toTarget.z).normalized;
            float signedAngle = Vector3.SignedAngle(flatFwd, flatTo, Vector3.up);

            string arrow;
            if (Mathf.Abs(signedAngle) <= 22f) arrow = "^";
            else if (signedAngle > 22f && signedAngle < 135f) arrow = ">";
            else if (signedAngle < -22f && signedAngle > -135f) arrow = "<";
            else arrow = "v";

            compassText.color = col;
            compassText.text = $"{cardinal} · {yaw:000}°    {arrow}  {label}  ({dist:0} m)";
        }
        else
        {
            compassText.color = col;
            compassText.text = $"RUMBO  {cardinal} · {yaw:000}°";
        }
    }

    private static Transform FindNearestAliveEnemy(Vector3 fromPos)
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>();
        Transform best = null;
        float bestSqr = float.MaxValue;
        foreach (EnemyHealth e in enemies)
        {
            if (e == null || e.salud <= 0f) continue;
            float sqr = (e.transform.position - fromPos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = e.transform;
            }
        }
        return best;
    }

    public void AddCoin(int amount = 1)
    {
        if (!IsGameplayActive) return;

        carriedCoins += amount;
        totalCoinsCollected += amount;
        UpdateHUD();
    }

    public int DepositAllCoins()
    {
        if (isGameOver || carriedCoins <= 0) return 0;

        bool wasGoalMet = HasMetCoinGoal;
        int amount = carriedCoins;
        depositedCoins += amount;
        totalCoinsDeposited += amount;
        carriedCoins = 0;
        UpdateHUD();
        RefreshObjectivesPanelText();

        if (!wasGoalMet && HasMetCoinGoal)
        {
            SoundManager.Instance?.PlayObjectiveComplete();
            ShowMessage($"¡OBJETIVO DE MONEDAS COMPLETADO ({totalCoinsDeposited}/{targetBaseCoins})!\nPuedes gastar tus monedas en la Armería", 3.2f);
        }
        else
        {
            ShowMessage($"+{amount} monedas guardadas en el Refugio ({totalCoinsDeposited}/{targetBaseCoins})");
        }

        WaveManager wm = FindAnyObjectByType<WaveManager>();
        if (wm != null)
            wm.CheckAndUnlockExtractionIfReady();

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

    public void AddBonusTime(float seconds)
    {
        if (isGameOver || seconds <= 0f) return;
        timeRemaining += seconds;
        UpdateTimerUI();
    }

    public void SetScopeOverlay(bool active)
    {
        if (scopeOverlay != null)
            scopeOverlay.SetActive(active);

        if (defaultCrosshair != null)
            defaultCrosshair.SetActive(!active);
    }

    public void TriggerVictory(int completedWaves)
    {
        if (isGameOver) return;

        wavesCleared = completedWaves;
        isGameOver = true;
        isVictory = true;
        UpdateTimerUI();

        SetBleedingOverlayState(false);
        HidePlayerDeathScreen();
        SetGameState(GameState.Victory);
        NightmareAtmosphereController.Instance?.SetNightmareIntensity(0f, 1.8f);
        SoundManager.Instance?.PlayVictory();

        // Si no hubiera MenuManager, mostrar resumen clásico en HUD
        if (FindAnyObjectByType<MenuManager>() == null)
        {
            int totalScoreCoins = depositedCoins + carriedCoins;
            int secsLeft = Mathf.CeilToInt(timeRemaining);
            ShowMessage(
                $"¡VICTORIA! CIMA CONQUISTADA\n" +
                $"Oleadas superadas: {completedWaves}  |  Bajas SWAT: {kills}\n" +
                $"Monedas totales: {totalScoreCoins} (Base: {depositedCoins})  |  Tiempo sobrante: {secsLeft}s\n" +
                $"Pulsa R para volver a jugar"
            );
        }
        else if (statusMessageText != null)
        {
            statusMessageText.text = string.Empty;
        }
    }

    public void SetInteractPrompt(string prompt)
    {
        bool hasPrompt = !string.IsNullOrEmpty(prompt) && IsGameplayActive;
        if (interactPromptBg != null && interactPromptBg.activeSelf != hasPrompt)
            interactPromptBg.SetActive(hasPrompt);
        if (interactPromptText != null)
            interactPromptText.text = hasPrompt ? prompt : string.Empty;
    }

    public int LoseCarriedCoins(bool showHudMessage = true)
    {
        if (isGameOver) return 0;

        int lost = carriedCoins;
        carriedCoins = 0;
        UpdateHUD();

        if (showHudMessage)
        {
            if (lost > 0)
                ShowMessage($"¡Te han atrapado! Has perdido {lost} monedas sin depositar");
            else
                ShowMessage("¡Te han atrapado! Has vuelto al inicio");
        }
        return lost;
    }

    public void ShowMessage(string message, float duration = 2.5f)
    {
        if (statusMessageText == null) return;

        if (messageCoroutine != null)
            StopCoroutine(messageCoroutine);

        statusMessageText.text = message;
        if (statusToastBg != null)
            statusToastBg.SetActive(!string.IsNullOrEmpty(message) && IsGameplayActive);

        if (!isGameOver)
            messageCoroutine = StartCoroutine(ClearMessageAfterDelay(duration));
    }

    private IEnumerator ClearMessageAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (statusMessageText != null && !isGameOver)
            statusMessageText.text = string.Empty;
        if (statusToastBg != null && !isGameOver)
            statusToastBg.SetActive(false);
    }

    private void EndGame()
    {
        isGameOver = true;
        isVictory = false;
        UpdateTimerUI();

        WaveManager wm = FindAnyObjectByType<WaveManager>();
        if (wm != null)
            wavesCleared = wm.ExtractionReady ? wm.TotalWaves : Mathf.Max(0, wm.CurrentWave - 1);

        SetBleedingOverlayState(false);
        HidePlayerDeathScreen();
        SetGameState(GameState.GameOver);
        SoundManager.Instance?.PlayGameOver();

        if (FindAnyObjectByType<MenuManager>() == null)
            ShowMessage($"¡TIEMPO AGOTADO!\nMonedas en Refugio: {depositedCoins}  |  Bajas: {kills}\nPulsa R para reiniciar");
        else if (statusMessageText != null)
            statusMessageText.text = string.Empty;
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
        currentHealthRatio = max > 0f ? Mathf.Clamp01(current / max) : 0f;

        if (playerHealthBar != null)
        {
            playerHealthBar.maxValue = max;
            playerHealthBar.value = current;

            if (healthBarFillImage == null && playerHealthBar.fillRect != null)
                healthBarFillImage = playerHealthBar.fillRect.GetComponent<Image>();

            if (healthBarFillImage != null)
            {
                if (currentHealthRatio <= 0.30f)
                    healthBarFillImage.color = new Color(0.95f, 0.22f, 0.20f);
                else if (currentHealthRatio <= 0.60f)
                    healthBarFillImage.color = new Color(0.96f, 0.76f, 0.18f);
                else
                    healthBarFillImage.color = new Color(0.24f, 0.88f, 0.38f);
            }
        }

        if (playerHealthText != null)
        {
            playerHealthText.text = $"Vida: {current:0}/{max:0}";
        }
    }

    public void SetBleedingOverlayState(bool bleeding)
    {
        isPlayerBleeding = bleeding;
        if (bleedingAlertText != null)
            bleedingAlertText.gameObject.SetActive(bleeding && IsGameplayActive);
    }

    public void UpdateBandageHUD(int current, int max, bool isBleeding)
    {
        isPlayerBleeding = isBleeding;
        if (bandageText != null)
        {
            bandageText.color = isBleeding
                ? new Color(1f, 0.36f, 0.32f)
                : (current > 0 ? new Color(0.75f, 0.96f, 0.82f) : new Color(0.75f, 0.60f, 0.60f));
            bandageText.text = $"[H] Vendas: {current}/{max}  |  [V/9] Cuchillo";
        }
        if (bleedingAlertText != null)
        {
            bleedingAlertText.gameObject.SetActive(isBleeding && IsGameplayActive);
            bleedingAlertText.text = current > 0
                ? $"¡SANGRANDO! Pulsa [H] para usar Venda ({current}/{max})"
                : "¡SANGRANDO! ¡Busca un Botiquín urgente!";
        }
    }

    public void UpdateAmmoHUD(string weaponName, int current, int max, bool isReloading = false, bool isMelee = false)
    {
        if (ammoText == null)
            EnsureHUDElements();
        if (ammoText == null) return;

        if (isMelee)
            ammoText.text = $"{weaponName}  |  Cuerpo a Cuerpo";
        else if (isReloading)
            ammoText.text = $"{weaponName}  |  Recargando...";
        else if (current <= 0)
            ammoText.text = $"{weaponName}  |  0/{max} (Pulsa R)";
        else
            ammoText.text = $"{weaponName}  |  {current}/{max}";
    }

    public void UpdateGrenadeHUD(int current, int max)
    {
        if (grenadeText == null)
            EnsureHUDElements();
        if (grenadeText == null) return;

        grenadeText.text = $"[G] Granadas: {current}/{max}";
    }

    public void ShowIntermissionHUD(int nextWave, int swatTotal, int secondsLeft)
    {
        if (waveText == null)
            EnsureHUDElements();
        if (waveText == null) return;

        waveText.color = new Color(0.45f, 1f, 0.65f);
        waveText.text = $"DESCANSO: {secondsLeft}s  |  Sig. Oleada {nextWave}/{swatTotal}  |  [F] Listo";
    }

    public void ShowIntermissionBanner(string title, string subtitle, float remainingSeconds, float totalSeconds, Color accentColor)
    {
        if (intermissionBannerRoot == null || !IsGameplayActive) return;

        if (!intermissionBannerRoot.activeSelf)
            intermissionBannerRoot.SetActive(true);

        if (intermissionAccentBar != null) intermissionAccentBar.color = accentColor;
        if (intermissionTitleText != null)
        {
            intermissionTitleText.color = accentColor;
            intermissionTitleText.text = title;
        }
        if (intermissionSubText != null)
            intermissionSubText.text = subtitle;
        if (intermissionFillImg != null)
        {
            intermissionFillImg.color = accentColor;
            intermissionFillImg.fillAmount = totalSeconds > 0.01f ? Mathf.Clamp01(remainingSeconds / totalSeconds) : 0f;
        }
    }

    public void HideIntermissionBanner()
    {
        if (intermissionBannerRoot != null && intermissionBannerRoot.activeSelf)
            intermissionBannerRoot.SetActive(false);
    }

    public void ShowNightmareCountdownHUD(int secondsLeft)
    {
        if (waveText == null)
            EnsureHUDElements();
        if (waveText == null) return;

        cachedIsNightmare = true;
        RefreshObjectivesPanelText();
        waveText.color = new Color(1f, 0.20f, 0.18f);
        waveText.text = $"¡ALERTA! MODO PESADILLA EN {secondsLeft}s...";
    }

    public void UpdateWaveHUD(int wave, int totalWaves, int enemiesLeft, bool extractionReady, bool isNightmare = false)
    {
        if (waveText == null)
            EnsureHUDElements();
        if (waveText == null) return;

        cachedWave = wave;
        cachedTotalWaves = totalWaves;
        cachedExtractionReady = extractionReady;
        cachedWavesCleared = extractionReady || (wave >= totalWaves && enemiesLeft <= 0);
        cachedIsNightmare = isNightmare && !cachedWavesCleared;
        RefreshObjectivesPanelText();

        if (extractionReady)
        {
            waveText.color = new Color(0.35f, 1f, 0.45f);
            waveText.text = "¡EXTRACCIÓN LISTA! Sube al Helicóptero (E)";
        }
        else if (cachedWavesCleared)
        {
            waveText.color = new Color(1f, 0.78f, 0.35f);
            waveText.text = $"Pesadilla superada  |  Deposita {totalCoinsDeposited}/{targetBaseCoins} en Base";
        }
        else if (isNightmare)
        {
            waveText.color = new Color(1f, 0.22f, 0.20f);
            waveText.text = $"¡MODO PESADILLA!  |  Criaturas: {enemiesLeft}";
        }
        else
        {
            int swatTotal = Mathf.Max(1, totalWaves - 1);
            waveText.color = new Color(0.85f, 0.95f, 1f);
            waveText.text = $"Oleada SWAT {wave}/{swatTotal}  |  SWAT: {enemiesLeft}";
        }
    }

    private void UpdateTimerUI()
    {
        if (timerText == null) return;

        int seconds = Mathf.CeilToInt(timeRemaining);
        int mins = seconds / 60;
        int secs = seconds % 60;
        timerText.text = $"Tiempo: {mins:00}:{secs:00}";

        if (seconds <= 20)
            timerText.color = Color.Lerp(new Color(1f, 0.30f, 0.26f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f));
        else if (seconds <= 45)
            timerText.color = new Color(1f, 0.82f, 0.32f);
        else
            timerText.color = Color.white;
    }
}
