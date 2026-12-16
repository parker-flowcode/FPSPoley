using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Gestiona todos los menús del juego sobre el Canvas HUD:
/// Menú Principal, Pausa (Esc / P), Controles y Pantalla Final (Victoria / Game Over con estadísticas).
/// Crea sus paneles automáticamente para funcionar en 1 clic sin configuración manual en Inspector.
/// </summary>
public class MenuManager : MonoBehaviour
{
    private Canvas hudCanvas;
    private TMP_FontAsset uiFont;
    private TutorialManager tutorialManager;

    private GameObject menuRoot;
    private GameObject mainMenuPanel;
    private GameObject pausePanel;
    private GameObject controlsPanel;
    private GameObject endScreenPanel;

    // Textos dinámicos de Pausa
    private TMP_Text pauseSummaryText;

    // Textos y estilos dinámicos de Pantalla Final (Victoria / Game Over)
    private Image endTopBar;
    private Outline endCardOutline;
    private TMP_Text endEyebrowText;
    private TMP_Text endTitleText;
    private TMP_Text endSubtitleText;
    private TMP_Text statCoinGoalValue;
    private TMP_Text statWavesValue;
    private TMP_Text statKillsValue;
    private TMP_Text statBaseCoinsValue;
    private TMP_Text statTotalCoinsValue;
    private TMP_Text statPlayTimeValue;
    private TMP_Text statTimeLeftValue;
    private TMP_Text statDeathsValue;
    private TMP_Text endRankText;

    private GameObject controlsReturnPanel;
    private bool subscribed = false;

    // Control de volumen maestro en Controles / Pausa + Selector de Dificultad en Menú Principal
    private Slider volumeSlider;
    private TMP_Text volumeValueText;
    private bool updatingVolumeUI = false;
    private Image[] difficultyBtnBgs;
    private TMP_Text difficultyDescText;

    private static readonly Color BackdropDark = new Color(0.02f, 0.04f, 0.08f, 0.78f);
    private static readonly Color CardBg = new Color(0.06f, 0.09f, 0.14f, 0.96f);
    private static readonly Color StatsBoxBg = new Color(0.04f, 0.06f, 0.10f, 0.92f);
    private static readonly Color GoldAccent = new Color(0.96f, 0.76f, 0.24f, 1f);
    private static readonly Color EmeraldBtn = new Color(0.16f, 0.66f, 0.37f, 1f);
    private static readonly Color BlueBtn = new Color(0.18f, 0.46f, 0.80f, 1f);
    private static readonly Color AmberBtn = new Color(0.80f, 0.54f, 0.14f, 1f);
    private static readonly Color SlateBtn = new Color(0.18f, 0.22f, 0.30f, 1f);
    private static readonly Color DangerBtn = new Color(0.66f, 0.18f, 0.20f, 1f);
    private static readonly Color SoftText = new Color(0.82f, 0.88f, 0.95f, 1f);

    void Start()
    {
        EnsureEventSystem();

        tutorialManager = GetComponent<TutorialManager>();
        if (tutorialManager == null)
            tutorialManager = FindFirstObjectByType<TutorialManager>();
        if (tutorialManager == null)
            tutorialManager = gameObject.AddComponent<TutorialManager>();

        EnsureUI();
        SubscribeAndSync();
    }

    void OnDestroy()
    {
        if (subscribed && GameManager.Instance != null)
        {
            GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
            subscribed = false;
        }
    }

    private void SubscribeAndSync()
    {
        if (GameManager.Instance == null) return;

        if (!subscribed)
        {
            GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
            subscribed = true;
        }

        HandleGameStateChanged(GameManager.Instance.CurrentState);
    }

    void Update()
    {
        if (GameManager.Instance == null || Keyboard.current == null)
            return;

        if (!subscribed)
            SubscribeAndSync();

        // Evitar doble disparo en el mismo instante que se cierra el tutorial con Esc
        if (Time.unscaledTime - TutorialManager.LastClosedUnscaledTime < 0.14f)
            return;

        bool escPressed = Keyboard.current.escapeKey.wasPressedThisFrame;
        bool pPressed = Keyboard.current.pKey.wasPressedThisFrame;

        if (controlsPanel != null && controlsPanel.activeSelf && (escPressed || pPressed))
        {
            CloseControlsPanel();
            return;
        }

        if (escPressed || pPressed)
        {
            GameManager.GameState state = GameManager.Instance.CurrentState;
            if (state == GameManager.GameState.Playing || state == GameManager.GameState.Paused)
            {
                GameManager.Instance.TogglePause();
            }
        }
    }

    private void HandleGameStateChanged(GameManager.GameState state)
    {
        EnsureUI();
        if (menuRoot == null) return;

        // Mantener los menús encima del HUD (el Tutorial se coloca por encima cuando se abre)
        if (state != GameManager.GameState.Tutorial)
            menuRoot.transform.SetAsLastSibling();

        HideAllPanels();

        switch (state)
        {
            case GameManager.GameState.MainMenu:
                if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
                RefreshDifficultyUI();
                break;

            case GameManager.GameState.Paused:
                RefreshPauseSummary();
                if (pausePanel != null) pausePanel.SetActive(true);
                break;

            case GameManager.GameState.Victory:
                PopulateEndScreen(isVictory: true);
                if (endScreenPanel != null) endScreenPanel.SetActive(true);
                break;

            case GameManager.GameState.GameOver:
                PopulateEndScreen(isVictory: false);
                if (endScreenPanel != null) endScreenPanel.SetActive(true);
                break;

            case GameManager.GameState.Playing:
            case GameManager.GameState.Tutorial:
            case GameManager.GameState.Cinematic:
            default:
                break;
        }
    }

    private void HideAllPanels()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (endScreenPanel != null) endScreenPanel.SetActive(false);
    }

    private void RefreshPauseSummary()
    {
        if (pauseSummaryText == null || GameManager.Instance == null) return;

        GameManager gm = GameManager.Instance;
        WaveManager wm = FindFirstObjectByType<WaveManager>();
        string waveInfo = wm != null
            ? (wm.ExtractionReady
                ? "Cima despejada"
                : (wm.IsNightmareWave ? "Modo Pesadilla" : $"Oleada SWAT {wm.CurrentWave}/{Mathf.Max(1, wm.swatWaves)}"))
            : "En combate";

        string diffLabel = gm.DifficultyDisplayName;
        pauseSummaryText.text = $"{waveInfo}  |  {diffLabel}  |  Bajas: {gm.kills}  |  Base: {gm.depositedCoins}";
    }

    private void PopulateEndScreen(bool isVictory)
    {
        GameManager gm = GameManager.Instance;
        WaveManager wm = FindFirstObjectByType<WaveManager>();

        int targetCoins = gm != null ? gm.targetBaseCoins : 30;
        int depositedTotal = gm != null ? gm.totalCoinsDeposited : 0;
        int totalWaves = wm != null ? wm.TotalWaves : 3;
        int cleared = gm != null ? gm.wavesCleared : 0;
        int kills = gm != null ? gm.kills : 0;
        int baseCoins = gm != null ? gm.depositedCoins : 0;
        int totalCoins = gm != null ? gm.totalCoinsCollected : 0;
        int deaths = gm != null ? gm.deaths : 0;
        float playTime = gm != null ? gm.elapsedPlayTime : 0f;
        float timeLeft = gm != null ? gm.TimeRemaining : 0f;

        Color accent = isVictory ? EmeraldBtn : DangerBtn;
        Color titleCol = isVictory ? new Color(0.55f, 1f, 0.70f, 1f) : new Color(1f, 0.56f, 0.56f, 1f);

        if (endTopBar != null) endTopBar.color = accent;
        if (endCardOutline != null) endCardOutline.effectColor = new Color(accent.r, accent.g, accent.b, 0.7f);

        if (endEyebrowText != null)
        {
            endEyebrowText.color = accent;
            string diff = gm != null ? gm.DifficultyDisplayName.ToUpperInvariant() : "VETERANO";
            endEyebrowText.text = isVictory ? $"MISIÓN COMPLETADA  |  DIFICULTAD: {diff}" : $"MISIÓN FALLIDA  |  DIFICULTAD: {diff}";
        }

        if (endTitleText != null)
        {
            endTitleText.color = titleCol;
            endTitleText.text = isVictory ? "¡VICTORIA! CIMA CONQUISTADA" : "TIEMPO AGOTADO";
        }

        if (endSubtitleText != null)
        {
            int swatWaves = wm != null ? Mathf.Max(1, wm.swatWaves) : 4;
            endSubtitleText.text = isVictory
                ? $"Has derrotado las {swatWaves} oleadas SWAT, sobrevivido al Modo Pesadilla y asegurado el helicóptero de extracción."
                : "La contrarreloj ha llegado a cero antes de completar la extracción en la cima.";
        }

        if (statCoinGoalValue != null) statCoinGoalValue.text = $"{depositedTotal} / {targetCoins}";
        if (statWavesValue != null) statWavesValue.text = $"{cleared} / {totalWaves}";
        if (statKillsValue != null) statKillsValue.text = $"{kills}";
        if (statBaseCoinsValue != null) statBaseCoinsValue.text = $"{baseCoins}";
        if (statTotalCoinsValue != null) statTotalCoinsValue.text = $"{totalCoins}";
        if (statPlayTimeValue != null) statPlayTimeValue.text = FormatTime(playTime);
        if (statTimeLeftValue != null) statTimeLeftValue.text = FormatTime(timeLeft);
        if (statDeathsValue != null) statDeathsValue.text = $"{deaths}";

        if (endRankText != null)
        {
            string rank;
            Color rankCol;
            if (isVictory && deaths == 0 && timeLeft >= 45f)
            {
                rank = "RANGO TÁCTICO:  S  (ASALTO PERFECTO)";
                rankCol = GoldAccent;
            }
            else if (isVictory && deaths <= 1)
            {
                rank = "RANGO TÁCTICO:  A  (COMANDO DE ÉLITE)";
                rankCol = new Color(0.55f, 1f, 0.70f, 1f);
            }
            else if (isVictory)
            {
                rank = "RANGO TÁCTICO:  B  (OPERACIÓN SUPERADA)";
                rankCol = new Color(0.56f, 0.84f, 1f, 1f);
            }
            else
            {
                rank = "RANGO TÁCTICO:  C  (INTÉNTALO DE NUEVO)";
                rankCol = new Color(1f, 0.72f, 0.45f, 1f);
            }

            endRankText.text = rank;
            endRankText.color = rankCol;
        }
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        int mins = total / 60;
        int secs = total % 60;
        return $"{mins:00}:{secs:00}";
    }

    // ---- Acciones de botones ----

    private void OnPlayClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.08f);
        if (tutorialManager != null && !tutorialManager.HasCompletedBefore)
        {
            HideAllPanels();
            tutorialManager.StartTutorial(GameManager.GameState.Playing);
            return;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.StartPlaying();
    }

    private void OnTutorialFromMainMenuClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.04f);
        HideAllPanels();
        if (tutorialManager != null)
            tutorialManager.StartTutorial(GameManager.GameState.Playing);
        else if (GameManager.Instance != null)
            GameManager.Instance.StartPlaying();
    }

    private void OnTutorialFromPauseClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.04f);
        HideAllPanels();
        if (tutorialManager != null)
            tutorialManager.StartTutorial(GameManager.GameState.Paused);
    }

    private void OpenControlsPanel(GameObject returnToPanel)
    {
        SoundManager.Instance?.PlayUIClick(1.0f);
        controlsReturnPanel = returnToPanel;
        HideAllPanels();
        RefreshVolumeUI();
        if (controlsPanel != null) controlsPanel.SetActive(true);
    }

    private void CloseControlsPanel()
    {
        SoundManager.Instance?.PlayUIClick(0.92f);
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (controlsReturnPanel != null)
            controlsReturnPanel.SetActive(true);
    }

    private void OnResumeClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.08f);
        if (GameManager.Instance != null)
            GameManager.Instance.SetGameState(GameManager.GameState.Playing);
    }

    private void OnRestartMatchClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.0f);
        if (GameManager.Instance != null)
            GameManager.Instance.RestartScene(skipMainMenu: true);
    }

    private void OnReturnToMainMenuClicked()
    {
        SoundManager.Instance?.PlayUIClick(0.90f);
        if (GameManager.Instance != null)
            GameManager.Instance.RestartScene(skipMainMenu: false);
    }

    private void OnVolumeSliderChanged(float value)
    {
        if (updatingVolumeUI) return;
        SoundManager sm = SoundManager.EnsureInstance();
        sm.SetMasterVolume(value);
        RefreshVolumeUI();
    }

    private void AdjustVolumeStep(float delta)
    {
        SoundManager sm = SoundManager.EnsureInstance();
        sm.SetMasterVolume(Mathf.Clamp01(sm.MasterVolume + delta));
        RefreshVolumeUI();
        sm.PlayUIClick(1.0f);
    }

    private void RefreshVolumeUI()
    {
        SoundManager sm = SoundManager.Instance;
        float vol = sm != null ? sm.MasterVolume : PlayerPrefs.GetFloat(SoundManager.MasterVolumePrefKey, 0.85f);
        updatingVolumeUI = true;
        if (volumeSlider != null) volumeSlider.value = vol;
        if (volumeValueText != null) volumeValueText.text = vol <= 0.005f ? "SILENCIO" : $"{Mathf.RoundToInt(vol * 100f)}%";
        updatingVolumeUI = false;
    }

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---- Infraestructura EventSystem y creación de UI ----

    public static void EnsureEventSystem()
    {
        EventSystem es = FindFirstObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esObj = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es = esObj.GetComponent<EventSystem>();
        }
        else
        {
            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null)
                Destroy(legacy);

            InputSystemUIInputModule inputMod = es.GetComponent<InputSystemUIInputModule>();
            if (inputMod == null)
                inputMod = es.gameObject.AddComponent<InputSystemUIInputModule>();
            inputMod.enabled = true;
        }
    }

    private void EnsureUI()
    {
        if (menuRoot != null) return;

        GameManager gm = GameManager.Instance;
        if (gm != null && gm.timerText != null)
        {
            hudCanvas = gm.timerText.canvas;
            uiFont = gm.timerText.font;
        }

        if (hudCanvas == null)
            hudCanvas = FindFirstObjectByType<Canvas>();
        if (hudCanvas == null) return;

        if (hudCanvas.GetComponent<GraphicRaycaster>() == null)
            hudCanvas.gameObject.AddComponent<GraphicRaycaster>();

        if (uiFont == null)
            uiFont = TMP_Settings.defaultFontAsset;

        Transform existing = hudCanvas.transform.Find("MenuOverlayRoot");
        if (existing != null)
            Destroy(existing.gameObject);

        menuRoot = new GameObject("MenuOverlayRoot", typeof(RectTransform));
        menuRoot.transform.SetParent(hudCanvas.transform, false);
        StretchFull(menuRoot.GetComponent<RectTransform>());

        BuildMainMenuPanel();
        BuildPausePanel();
        BuildControlsPanel();
        BuildEndScreenPanel();

        HideAllPanels();
    }

    private void BuildMainMenuPanel()
    {
        mainMenuPanel = CreateBackdropPanel(menuRoot.transform, "MainMenuPanel", BackdropDark);
        RectTransform card = CreateCard(mainMenuPanel.transform, "MainMenuCard", new Vector2(610f, 650f), GoldAccent, out _, out _);

        TMP_Text eyebrow = CreateText(card, "Eyebrow", "OPERACIÓN TÁCTICA 3D  |  EDICIÓN FERIA", 17f, GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(eyebrow.rectTransform, -26f, 26f, 40f);

        TMP_Text title = CreateText(card, "Title", "FPS POLEY", 54f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(title.rectTransform, -56f, 62f, 40f);

        TMP_Text subtitle = CreateText(card, "Subtitle", "ASALTO VERTICAL Y MODO PESADILLA", 19f, new Color(0.68f, 0.84f, 0.98f, 1f), TextAlignmentOptions.Center, FontStyles.Normal);
        PlaceTop(subtitle.rectTransform, -120f, 28f, 40f);

        CreateDivider(card, -156f, 55f);

        // Selector de dificultad (Normal / Veterano / Pesadilla)
        TMP_Text diffHeader = CreateText(card, "DifficultyHeader", "SELECCIONA DIFICULTAD", 15f, new Color(0.75f, 0.82f, 0.90f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(diffHeader.rectTransform, -168f, 22f, 40f);

        difficultyBtnBgs = new Image[3];
        string[] diffLabels = { "NORMAL", "VETERANO", "PESADILLA" };
        float diffBtnW = 146f;
        float diffGap = 12f;
        float startX = -(diffBtnW + diffGap);
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            Button dBtn = CreateMenuButton(card, $"DiffBtn_{diffLabels[i]}", diffLabels[i], SlateBtn, 16f);
            RectTransform dRt = dBtn.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(0.5f, 1f);
            dRt.anchorMax = new Vector2(0.5f, 1f);
            dRt.pivot = new Vector2(0.5f, 1f);
            dRt.anchoredPosition = new Vector2(startX + i * (diffBtnW + diffGap), -194f);
            dRt.sizeDelta = new Vector2(diffBtnW, 40f);
            difficultyBtnBgs[i] = dBtn.GetComponent<Image>();
            dBtn.onClick.AddListener(() => OnDifficultySelected((GameManager.DifficultyLevel)idx));
        }

        difficultyDescText = CreateText(card, "DifficultyDesc", "", 15f, GoldAccent, TextAlignmentOptions.Center, FontStyles.Normal);
        PlaceTop(difficultyDescText.rectTransform, -240f, 24f, 36f);
        RefreshDifficultyUI();

        float btnY = -282f;
        float btnH = 54f;
        float gap = 14f;

        Button playBtn = CreateMenuButton(card, "PlayButton", "JUGAR", EmeraldBtn, 24f);
        PlaceCenteredButton(playBtn.GetComponent<RectTransform>(), btnY, 440f, btnH);
        playBtn.onClick.AddListener(OnPlayClicked);

        Button tutBtn = CreateMenuButton(card, "TutorialButton", "TUTORIAL INTERACTIVO", BlueBtn, 21f);
        PlaceCenteredButton(tutBtn.GetComponent<RectTransform>(), btnY - (btnH + gap), 440f, btnH);
        tutBtn.onClick.AddListener(OnTutorialFromMainMenuClicked);

        Button ctrlBtn = CreateMenuButton(card, "ControlsButton", "CONTROLES Y AUDIO", SlateBtn, 21f);
        PlaceCenteredButton(ctrlBtn.GetComponent<RectTransform>(), btnY - (btnH + gap) * 2f, 440f, btnH);
        ctrlBtn.onClick.AddListener(() => OpenControlsPanel(mainMenuPanel));

        Button quitBtn = CreateMenuButton(card, "QuitButton", "SALIR", DangerBtn, 21f);
        PlaceCenteredButton(quitBtn.GetComponent<RectTransform>(), btnY - (btnH + gap) * 3f, 440f, btnH);
        quitBtn.onClick.AddListener(OnQuitClicked);

        TMP_Text tip = CreateText(card, "FooterTip", "Guarda monedas en el Refugio [E], usa Vendas [H] si sangras y domina el Cuchillo [V/6].",
            15f, new Color(0.66f, 0.72f, 0.80f, 1f), TextAlignmentOptions.Center, FontStyles.Normal);
        tip.textWrappingMode = TextWrappingModes.Normal;
        RectTransform tipRt = tip.rectTransform;
        tipRt.anchorMin = new Vector2(0f, 0f);
        tipRt.anchorMax = new Vector2(1f, 0f);
        tipRt.pivot = new Vector2(0.5f, 0f);
        tipRt.anchoredPosition = new Vector2(0f, 18f);
        tipRt.sizeDelta = new Vector2(-70f, 40f);
    }

    private void OnDifficultySelected(GameManager.DifficultyLevel level)
    {
        SoundManager.Instance?.PlayUIClick(level == GameManager.DifficultyLevel.Pesadilla ? 0.86f : 1.05f);
        if (GameManager.Instance != null)
            GameManager.Instance.SetDifficulty(level);
        RefreshDifficultyUI();
    }

    private void RefreshDifficultyUI()
    {
        if (difficultyBtnBgs == null || difficultyBtnBgs.Length < 3) return;
        GameManager.DifficultyLevel current = GameManager.Instance != null
            ? GameManager.Instance.currentDifficulty
            : GameManager.DifficultyLevel.Veterano;

        Color[] activeColors = { EmeraldBtn, AmberBtn, DangerBtn };
        for (int i = 0; i < 3; i++)
        {
            if (difficultyBtnBgs[i] != null)
                difficultyBtnBgs[i].color = ((int)current == i) ? activeColors[i] : SlateBtn;
        }

        if (difficultyDescText != null)
        {
            switch (current)
            {
                case GameManager.DifficultyLevel.Normal:
                    difficultyDescText.color = new Color(0.55f, 1f, 0.70f);
                    difficultyDescText.text = "Normal: +50s extra, menor daño enemigo y menos sangrado (ideal para probar)";
                    break;
                case GameManager.DifficultyLevel.Pesadilla:
                    difficultyDescText.color = new Color(1f, 0.45f, 0.42f);
                    difficultyDescText.text = "Pesadilla: +32% daño enemigo, sangrado frecuente y criaturas más rápidas";
                    break;
                default:
                    difficultyDescText.color = GoldAccent;
                    difficultyDescText.text = "Veterano: desafío táctico completo — mejora armas para sobrevivir al final";
                    break;
            }
        }
    }

    private void BuildPausePanel()
    {
        pausePanel = CreateBackdropPanel(menuRoot.transform, "PausePanel", BackdropDark);
        RectTransform card = CreateCard(pausePanel.transform, "PauseCard", new Vector2(540f, 555f), GoldAccent, out _, out _);

        TMP_Text title = CreateText(card, "Title", "JUEGO EN PAUSA", 40f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(title.rectTransform, -32f, 50f, 36f);

        pauseSummaryText = CreateText(card, "Summary", "Ronda 1/3   |   Bajas SWAT: 0   |   Base: 0", 19f, GoldAccent, TextAlignmentOptions.Center, FontStyles.Normal);
        PlaceTop(pauseSummaryText.rectTransform, -88f, 30f, 36f);

        CreateDivider(card, -130f, 50f);

        float btnY = -160f;
        float btnH = 54f;
        float gap = 14f;

        Button resumeBtn = CreateMenuButton(card, "ResumeButton", "REANUDAR  [Esc]", EmeraldBtn, 22f);
        PlaceCenteredButton(resumeBtn.GetComponent<RectTransform>(), btnY, 390f, btnH);
        resumeBtn.onClick.AddListener(OnResumeClicked);

        Button tutBtn = CreateMenuButton(card, "PauseTutorialButton", "VER TUTORIAL", BlueBtn, 20f);
        PlaceCenteredButton(tutBtn.GetComponent<RectTransform>(), btnY - (btnH + gap), 390f, btnH);
        tutBtn.onClick.AddListener(OnTutorialFromPauseClicked);

        Button ctrlBtn = CreateMenuButton(card, "PauseControlsButton", "CONTROLES Y AUDIO", SlateBtn, 20f);
        PlaceCenteredButton(ctrlBtn.GetComponent<RectTransform>(), btnY - (btnH + gap) * 2f, 390f, btnH);
        ctrlBtn.onClick.AddListener(() => OpenControlsPanel(pausePanel));

        Button restartBtn = CreateMenuButton(card, "RestartButton", "REINICIAR PARTIDA", AmberBtn, 20f);
        PlaceCenteredButton(restartBtn.GetComponent<RectTransform>(), btnY - (btnH + gap) * 3f, 390f, btnH);
        restartBtn.onClick.AddListener(OnRestartMatchClicked);

        Button menuBtn = CreateMenuButton(card, "MainMenuButton", "MENÚ PRINCIPAL", DangerBtn, 20f);
        PlaceCenteredButton(menuBtn.GetComponent<RectTransform>(), btnY - (btnH + gap) * 4f, 390f, btnH);
        menuBtn.onClick.AddListener(OnReturnToMainMenuClicked);
    }

    private void BuildControlsPanel()
    {
        controlsPanel = CreateBackdropPanel(menuRoot.transform, "ControlsPanel", BackdropDark);
        RectTransform card = CreateCard(controlsPanel.transform, "ControlsCard", new Vector2(840f, 620f), BlueBtn, out _, out _);

        TMP_Text title = CreateText(card, "Title", "CONTROLES Y AUDIO", 36f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(title.rectTransform, -26f, 46f, 40f);

        CreateDivider(card, -82f, 48f);

        // Columna Izquierda: Movimiento y Combate
        TMP_Text leftCol = CreateText(card, "LeftControls",
            "<color=#FFD166><b>MOVIMIENTO Y COMBATE</b></color>\n\n" +
            "<b>[W A S D]</b>   Moverse\n" +
            "<b>[Shift]</b>       Correr (Sprint)\n" +
            "<b>[Espacio]</b>   Saltar\n" +
            "<b>[Q] / [Ctrl]</b>  Agacharse\n" +
            "<b>[Clic Izq.]</b>   Disparar (Cabeza x2 / M107 1 tiro)\n" +
            "<b>[Clic Der.]</b>   Apuntar (todas las armas / Mira M107)",
            20f, SoftText, TextAlignmentOptions.TopLeft, FontStyles.Normal);
        leftCol.lineSpacing = 16f;
        RectTransform lRt = leftCol.rectTransform;
        lRt.anchorMin = new Vector2(0f, 0f);
        lRt.anchorMax = new Vector2(0.5f, 1f);
        lRt.offsetMin = new Vector2(48f, 190f);
        lRt.offsetMax = new Vector2(-16f, -104f);

        // Columna Derecha: Armas, Equipo y Sistema
        TMP_Text rightCol = CreateText(card, "RightControls",
            "<color=#FFD166><b>ARMAS, EQUIPO Y MENÚ</b></color>\n\n" +
            "<b>[1 - 8] / Rueda</b>  Cambiar arma\n" +
            "<b>[V] / [9]</b>          Cuchillo táctico\n" +
            "<b>[H]</b>                 Usar venda (detiene sangrado)\n" +
            "<b>[R] / [G]</b>          Recargar / Granada RGD-5\n" +
            "<b>[E] / [Esc]</b>       Interactuar / Pausa",
            20f, SoftText, TextAlignmentOptions.TopLeft, FontStyles.Normal);
        rightCol.lineSpacing = 16f;
        RectTransform rRt = rightCol.rectTransform;
        rRt.anchorMin = new Vector2(0.5f, 0f);
        rRt.anchorMax = new Vector2(1f, 1f);
        rRt.offsetMin = new Vector2(16f, 190f);
        rRt.offsetMax = new Vector2(-48f, -104f);

        // Barra de Volumen Maestro
        GameObject audioBox = new GameObject("AudioBox", typeof(RectTransform), typeof(Image));
        audioBox.transform.SetParent(card, false);
        RectTransform abRt = audioBox.GetComponent<RectTransform>();
        abRt.anchorMin = new Vector2(0f, 0f);
        abRt.anchorMax = new Vector2(1f, 0f);
        abRt.pivot = new Vector2(0.5f, 0f);
        abRt.anchoredPosition = new Vector2(0f, 102f);
        abRt.sizeDelta = new Vector2(-96f, 68f);
        audioBox.GetComponent<Image>().color = StatsBoxBg;

        TMP_Text volLbl = CreateText(audioBox.transform, "VolLabel", "VOLUMEN MAESTRO", 19f, GoldAccent, TextAlignmentOptions.Left, FontStyles.Bold);
        RectTransform vlRt = volLbl.rectTransform;
        vlRt.anchorMin = new Vector2(0f, 0.5f);
        vlRt.anchorMax = new Vector2(0f, 0.5f);
        vlRt.pivot = new Vector2(0f, 0.5f);
        vlRt.anchoredPosition = new Vector2(22f, 0f);
        vlRt.sizeDelta = new Vector2(215f, 34f);

        Button minusBtn = CreateMenuButton(audioBox.transform, "VolMinus", "-", SlateBtn, 24f);
        RectTransform mRt = minusBtn.GetComponent<RectTransform>();
        mRt.anchorMin = new Vector2(0f, 0.5f);
        mRt.anchorMax = new Vector2(0f, 0.5f);
        mRt.pivot = new Vector2(0.5f, 0.5f);
        mRt.anchoredPosition = new Vector2(262f, 0f);
        mRt.sizeDelta = new Vector2(40f, 38f);
        minusBtn.onClick.AddListener(() => AdjustVolumeStep(-0.1f));

        volumeSlider = CreateVolumeSlider(audioBox.transform, new Vector2(422f, 0f), new Vector2(240f, 22f));
        volumeSlider.onValueChanged.AddListener(OnVolumeSliderChanged);

        Button plusBtn = CreateMenuButton(audioBox.transform, "VolPlus", "+", SlateBtn, 24f);
        RectTransform pRt = plusBtn.GetComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0f, 0.5f);
        pRt.anchorMax = new Vector2(0f, 0.5f);
        pRt.pivot = new Vector2(0.5f, 0.5f);
        pRt.anchoredPosition = new Vector2(578f, 0f);
        pRt.sizeDelta = new Vector2(40f, 38f);
        plusBtn.onClick.AddListener(() => AdjustVolumeStep(0.1f));

        volumeValueText = CreateText(audioBox.transform, "VolValue", "85%", 20f, Color.white, TextAlignmentOptions.Right, FontStyles.Bold);
        RectTransform vvRt = volumeValueText.rectTransform;
        vvRt.anchorMin = new Vector2(1f, 0.5f);
        vvRt.anchorMax = new Vector2(1f, 0.5f);
        vvRt.pivot = new Vector2(1f, 0.5f);
        vvRt.anchoredPosition = new Vector2(-20f, 0f);
        vvRt.sizeDelta = new Vector2(115f, 34f);

        RefreshVolumeUI();

        Button backBtn = CreateMenuButton(card, "BackButton", "<  VOLVER", SlateBtn, 21f);
        RectTransform bRt = backBtn.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0.5f, 0f);
        bRt.anchorMax = new Vector2(0.5f, 0f);
        bRt.pivot = new Vector2(0.5f, 0f);
        bRt.anchoredPosition = new Vector2(0f, 26f);
        bRt.sizeDelta = new Vector2(260f, 52f);
        backBtn.onClick.AddListener(CloseControlsPanel);
    }

    private Slider CreateVolumeSlider(Transform parent, Vector2 anchoredPos, Vector2 size)
    {
        GameObject root = new GameObject("VolumeSlider", typeof(RectTransform), typeof(Slider));
        root.transform.SetParent(parent, false);
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        GameObject bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(root.transform, false);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.25f);
        bgRt.anchorMax = new Vector2(1f, 0.75f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        bg.GetComponent<Image>().color = new Color(0.20f, 0.25f, 0.34f, 1f);

        GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(root.transform, false);
        RectTransform faRt = fillArea.GetComponent<RectTransform>();
        faRt.anchorMin = new Vector2(0f, 0.25f);
        faRt.anchorMax = new Vector2(1f, 0.75f);
        faRt.offsetMin = Vector2.zero;
        faRt.offsetMax = Vector2.zero;

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fRt = fill.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;
        fill.GetComponent<Image>().color = GoldAccent;

        GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(root.transform, false);
        StretchFull(handleArea.GetComponent<RectTransform>());

        GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform hRt = handle.GetComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(18f, 26f);
        handle.GetComponent<Image>().color = Color.white;

        Slider slider = root.GetComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.fillRect = fRt;
        slider.handleRect = hRt;
        slider.targetGraphic = handle.GetComponent<Image>();
        return slider;
    }

    private void BuildEndScreenPanel()
    {
        endScreenPanel = CreateBackdropPanel(menuRoot.transform, "EndScreenPanel", new Color(0.02f, 0.04f, 0.07f, 0.85f));
        RectTransform card = CreateCard(endScreenPanel.transform, "EndScreenCard", new Vector2(720f, 640f), EmeraldBtn, out endTopBar, out endCardOutline);

        endEyebrowText = CreateText(card, "Eyebrow", "MISIÓN COMPLETADA", 18f, EmeraldBtn, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(endEyebrowText.rectTransform, -26f, 26f, 40f);

        endTitleText = CreateText(card, "Title", "¡VICTORIA! CIMA CONQUISTADA", 36f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(endTitleText.rectTransform, -56f, 46f, 32f);

        endSubtitleText = CreateText(card, "Subtitle", "", 19f, SoftText, TextAlignmentOptions.Center, FontStyles.Normal);
        endSubtitleText.textWrappingMode = TextWrappingModes.Normal;
        PlaceTop(endSubtitleText.rectTransform, -106f, 48f, 48f);

        // Caja interna de estadísticas de la partida
        GameObject statsBox = new GameObject("StatsBox", typeof(RectTransform), typeof(Image));
        statsBox.transform.SetParent(card, false);
        RectTransform sbRt = statsBox.GetComponent<RectTransform>();
        sbRt.anchorMin = new Vector2(0f, 1f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(0.5f, 1f);
        sbRt.anchoredPosition = new Vector2(0f, -166f);
        sbRt.sizeDelta = new Vector2(-84f, 305f);
        statsBox.GetComponent<Image>().color = StatsBoxBg;

        float rowY = -14f;
        float rowStep = 36f;
        statCoinGoalValue = CreateStatRow(statsBox.transform, "Objetivo monedas en Base", "0 / 30", rowY);
        statWavesValue = CreateStatRow(statsBox.transform, "Oleadas superadas", "0 / 3", rowY - rowStep);
        statKillsValue = CreateStatRow(statsBox.transform, "Bajas SWAT", "0", rowY - rowStep * 2f);
        statBaseCoinsValue = CreateStatRow(statsBox.transform, "Monedas guardadas en Base", "0", rowY - rowStep * 3f);
        statTotalCoinsValue = CreateStatRow(statsBox.transform, "Monedas totales recogidas", "0", rowY - rowStep * 4f);
        statPlayTimeValue = CreateStatRow(statsBox.transform, "Tiempo de combate", "00:00", rowY - rowStep * 5f);
        statTimeLeftValue = CreateStatRow(statsBox.transform, "Tiempo restante", "00:00", rowY - rowStep * 6f);
        statDeathsValue = CreateStatRow(statsBox.transform, "Reapariciones", "0", rowY - rowStep * 7f);

        endRankText = CreateText(card, "RankText", "RANGO TÁCTICO:  A", 22f, GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold);
        PlaceTop(endRankText.rectTransform, -488f, 34f, 40f);

        // Dos botones inferiores lado a lado
        Button retryBtn = CreateMenuButton(card, "RetryButton", "JUGAR DE NUEVO  [R]", EmeraldBtn, 20f);
        RectTransform retryRt = retryBtn.GetComponent<RectTransform>();
        retryRt.anchorMin = new Vector2(0.5f, 0f);
        retryRt.anchorMax = new Vector2(0.5f, 0f);
        retryRt.pivot = new Vector2(1f, 0f);
        retryRt.anchoredPosition = new Vector2(-12f, 30f);
        retryRt.sizeDelta = new Vector2(280f, 54f);
        retryBtn.onClick.AddListener(OnRestartMatchClicked);

        Button homeBtn = CreateMenuButton(card, "HomeButton", "MENÚ PRINCIPAL", SlateBtn, 20f);
        RectTransform homeRt = homeBtn.GetComponent<RectTransform>();
        homeRt.anchorMin = new Vector2(0.5f, 0f);
        homeRt.anchorMax = new Vector2(0.5f, 0f);
        homeRt.pivot = new Vector2(0f, 0f);
        homeRt.anchoredPosition = new Vector2(12f, 30f);
        homeRt.sizeDelta = new Vector2(280f, 54f);
        homeBtn.onClick.AddListener(OnReturnToMainMenuClicked);
    }

    private TMP_Text CreateStatRow(Transform parent, string label, string initialValue, float topOffset)
    {
        TMP_Text lbl = CreateText(parent, $"Lbl_{label}", label, 20f, new Color(0.76f, 0.82f, 0.90f, 1f),
            TextAlignmentOptions.Left, FontStyles.Normal);
        RectTransform lRt = lbl.rectTransform;
        lRt.anchorMin = new Vector2(0f, 1f);
        lRt.anchorMax = new Vector2(0.7f, 1f);
        lRt.pivot = new Vector2(0f, 1f);
        lRt.anchoredPosition = new Vector2(26f, topOffset);
        lRt.sizeDelta = new Vector2(-26f, 34f);

        TMP_Text val = CreateText(parent, $"Val_{label}", initialValue, 22f, Color.white,
            TextAlignmentOptions.Right, FontStyles.Bold);
        RectTransform vRt = val.rectTransform;
        vRt.anchorMin = new Vector2(0.65f, 1f);
        vRt.anchorMax = new Vector2(1f, 1f);
        vRt.pivot = new Vector2(1f, 1f);
        vRt.anchoredPosition = new Vector2(-26f, topOffset);
        vRt.sizeDelta = new Vector2(-26f, 34f);

        return val;
    }

    // ---- Helpers de construcción UI ----

    private GameObject CreateBackdropPanel(Transform parent, string name, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        StretchFull(panel.GetComponent<RectTransform>());
        Image img = panel.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = true;
        return panel;
    }

    private RectTransform CreateCard(Transform parent, string name, Vector2 size, Color accentColor,
        out Image topBarImage, out Outline cardOutline)
    {
        GameObject cardObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
        cardObj.transform.SetParent(parent, false);
        RectTransform rt = cardObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        cardObj.GetComponent<Image>().color = CardBg;

        cardOutline = cardObj.GetComponent<Outline>();
        cardOutline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.55f);
        cardOutline.effectDistance = new Vector2(2f, -2f);

        GameObject topBar = new GameObject("TopAccentBar", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(cardObj.transform, false);
        RectTransform barRt = topBar.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 1f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(0.5f, 1f);
        barRt.anchoredPosition = Vector2.zero;
        barRt.sizeDelta = new Vector2(0f, 6f);
        topBarImage = topBar.GetComponent<Image>();
        topBarImage.color = accentColor;

        return rt;
    }

    private void CreateDivider(Transform parent, float topOffset, float sideMargin)
    {
        GameObject div = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        div.transform.SetParent(parent, false);
        RectTransform rt = div.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, topOffset);
        rt.sizeDelta = new Vector2(-sideMargin * 2f, 2f);
        div.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);
    }

    private TMP_Text CreateText(Transform parent, string name, string content, float fontSize, Color color,
        TextAlignmentOptions align, FontStyles style)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.fontStyle = style;
        tmp.raycastTarget = false;
        return tmp;
    }

    private Button CreateMenuButton(Transform parent, string name, string label, Color bgColor, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = bgColor;

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
        cb.pressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
        btn.colors = cb;

        TMP_Text lbl = CreateText(go.transform, "Label", label, fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        StretchFull(lbl.rectTransform);
        return btn;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void PlaceTop(RectTransform rt, float topOffset, float height, float sideMargin)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, topOffset);
        rt.sizeDelta = new Vector2(-sideMargin * 2f, height);
    }

    private static void PlaceCenteredButton(RectTransform rt, float topOffset, float width, float height)
    {
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, topOffset);
        rt.sizeDelta = new Vector2(width, height);
    }
}
