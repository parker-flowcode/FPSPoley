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
        Victory,
        GameOver
    }

    public static GameManager Instance { get; private set; }
    public static bool SkipMainMenuOnReload = false;

    public event Action<GameState> OnGameStateChanged;

    [Header("Estado del Juego")]
    public bool startInMainMenu = true;
    public GameState CurrentState { get; private set; } = GameState.Playing;
    public bool IsGameplayActive => CurrentState == GameState.Playing;

    [Header("Monedas, Bajas y Estadísticas")]
    public int carriedCoins = 0;
    public int depositedCoins = 0;
    public int totalCoinsCollected = 0;
    public int kills = 0;
    public int deaths = 0;
    public int wavesCleared = 0;
    public float elapsedPlayTime = 0f;

    [Header("Contra el tiempo")]
    public float timeLimit = 180f;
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

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Time.timeScale = 1f;
        SoundManager.EnsureInstance();
    }

    void Start()
    {
        timeRemaining = timeLimit;
        elapsedPlayTime = 0f;
        totalCoinsCollected = 0;
        deaths = 0;
        wavesCleared = 0;
        isGameOver = false;
        isVictory = false;

        cameraInputControllers = FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None);

        if (statusMessageText != null)
            statusMessageText.text = string.Empty;

        EnsureHUDElements();
        ApplyCleanHUDLayout();
        EnsureCombatFeedbackUI();
        SetScopeOverlay(false);
        UpdateHUD();

        // Arrancar en Menú Principal si existe MenuManager (salvo recarga rápida "Jugar de nuevo")
        MenuManager menu = FindFirstObjectByType<MenuManager>();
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
        Time.timeScale = gameplay ? 1f : 0f;

        Cursor.lockState = gameplay ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !gameplay;

        if (cameraInputControllers == null || cameraInputControllers.Length == 0)
            cameraInputControllers = FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None);

        foreach (CinemachineInputAxisController ctrl in cameraInputControllers)
        {
            if (ctrl != null) ctrl.enabled = gameplay;
        }

        if (!gameplay)
        {
            SetScopeOverlay(false);
            SetInteractPrompt(string.Empty);
        }

        if (defaultCrosshair != null)
            defaultCrosshair.SetActive(gameplay);

        if (tacticalCrosshairRoot != null)
            tacticalCrosshairRoot.SetActive(gameplay);

        if (!gameplay && hitmarkerRoot != null)
            hitmarkerRoot.SetActive(false);

        OnGameStateChanged?.Invoke(newState);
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
        Canvas canvas = timerText != null ? timerText.canvas : FindFirstObjectByType<Canvas>();
        if (canvas != null)
        {
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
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

        // Arriba centro (pegado al borde superior, compacto para no tapar el juego)
        ConfigureHudText(waveText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -14f), new Vector2(560f, 34f), 24f, TextAlignmentOptions.Top, new Color(0.85f, 0.95f, 1f), noWrap: true);

        ConfigureHudText(statusMessageText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -54f), new Vector2(920f, 110f), 26f, TextAlignmentOptions.Top, new Color(1f, 0.96f, 0.78f), noWrap: false);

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
            new Vector2(0f, -70f), new Vector2(760f, 42f), 26f, TextAlignmentOptions.Center, new Color(1f, 0.92f, 0.4f), noWrap: true);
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
        timeRemaining -= Time.deltaTime;
        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            EndGame();
        }

        UpdateTimerUI();
    }

    public void TriggerHitmarker(bool isKill)
    {
        if (hitmarkerRoot == null || hitmarkerTicks == null) return;

        hitmarkerDuration = isKill ? 0.28f : 0.15f;
        hitmarkerTimer = hitmarkerDuration;
        hitmarkerBaseColor = isKill ? new Color(1f, 0.22f, 0.20f, 1f) : new Color(1f, 1f, 1f, 0.96f);
        hitmarkerRoot.transform.localScale = Vector3.one * (isKill ? 1.38f : 1.0f);
        hitmarkerRoot.SetActive(true);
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
        Canvas canvas = timerText != null ? timerText.canvas : FindFirstObjectByType<Canvas>();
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
        damageVignetteImage.sprite = CreateRadialVignetteSprite(128);
        damageVignetteImage.color = new Color(0.85f, 0.05f, 0.05f, 0f);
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

        Color pillBg = new Color(0.03f, 0.06f, 0.11f, 0.50f);
        Color pillAccent = new Color(0.96f, 0.76f, 0.24f, 0.72f);
        CreateHudPill(bdRoot.transform, "Pill_TopLeft", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(285f, 110f), pillBg, pillAccent);
        CreateHudPill(bdRoot.transform, "Pill_TopCenter", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(540f, 44f), pillBg, new Color(0.45f, 0.78f, 1f, 0.7f));
        CreateHudPill(bdRoot.transform, "Pill_TopRight", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -10f), new Vector2(220f, 52f), pillBg, pillAccent);
        CreateHudPill(bdRoot.transform, "Pill_BottomLeft", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(252f, 52f), pillBg, new Color(0.85f, 0.92f, 1f, 0.55f));
        CreateHudPill(bdRoot.transform, "Pill_BottomRight", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 12f), new Vector2(430f, 88f), pillBg, pillAccent);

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

        if (playerHealthBar != null && playerHealthBar.fillRect != null)
            healthBarFillImage = playerHealthBar.fillRect.GetComponent<Image>();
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

    private static Sprite CreateRadialVignetteSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size - 0.5f) * 2f;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 1.32f, dist));
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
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

        // 2. Viñeta de daño / vida baja / curación
        if (damageVignetteImage != null)
        {
            damageFlashAlpha = Mathf.MoveTowards(damageFlashAlpha, 0f, dt * 1.9f);
            healFlashAlpha = Mathf.MoveTowards(healFlashAlpha, 0f, dt * 1.4f);

            float lowHealthPulse = (IsGameplayActive && currentHealthRatio > 0f && currentHealthRatio <= 0.30f)
                ? (0.20f + 0.14f * Mathf.Sin(Time.unscaledTime * 5.2f))
                : 0f;

            float redAlpha = Mathf.Max(damageFlashAlpha, lowHealthPulse);
            if (!IsGameplayActive) redAlpha = 0f;

            if (redAlpha >= healFlashAlpha)
                damageVignetteImage.color = new Color(0.88f, 0.06f, 0.06f, redAlpha);
            else
                damageVignetteImage.color = new Color(0.14f, 0.85f, 0.38f, IsGameplayActive ? healFlashAlpha : 0f);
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

        SetGameState(GameState.Victory);
        SoundManager.Instance?.PlayVictory();

        // Si no hubiera MenuManager, mostrar resumen clásico en HUD
        if (FindFirstObjectByType<MenuManager>() == null)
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
        isVictory = false;
        UpdateTimerUI();

        WaveManager wm = FindFirstObjectByType<WaveManager>();
        if (wm != null)
            wavesCleared = wm.ExtractionReady ? wm.TotalWaves : Mathf.Max(0, wm.CurrentWave - 1);

        SetGameState(GameState.GameOver);
        SoundManager.Instance?.PlayGameOver();

        if (FindFirstObjectByType<MenuManager>() == null)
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

    public void UpdateGrenadeHUD(int current, int max)
    {
        if (grenadeText == null)
            EnsureHUDElements();
        if (grenadeText == null) return;

        grenadeText.text = $"[G] Granadas: {current}/{max}";
    }

    public void UpdateWaveHUD(int wave, int totalWaves, int enemiesLeft, bool extractionReady)
    {
        if (waveText == null)
            EnsureHUDElements();
        if (waveText == null) return;

        if (extractionReady)
        {
            waveText.color = new Color(0.35f, 1f, 0.45f);
            waveText.text = "¡CIMA DESPEJADA! Extrae en el Helicóptero (E)";
        }
        else
        {
            waveText.color = new Color(0.85f, 0.95f, 1f);
            waveText.text = $"Ronda {wave}/{totalWaves}  |  SWAT: {enemiesLeft}";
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
