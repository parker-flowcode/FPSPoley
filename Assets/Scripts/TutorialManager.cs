using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Tutorial interactivo paso a paso con efecto de foco (spotlight):
/// oscurece el resto de la pantalla dejando iluminado el elemento del HUD explicado,
/// con marco dorado pulsante, tarjeta táctica y botones Siguiente / Anterior / Saltar.
/// </summary>
public class TutorialManager : MonoBehaviour
{
    public const string TutorialDonePrefKey = "FPSPoley_TutorialDone";

    public static float LastClosedUnscaledTime = -10f;

    private struct TutorialStep
    {
        public string title;
        public string body;
        public Func<RectTransform[]> getTargets;
        public Vector2 cardAnchorOffset;
    }

    private Canvas hudCanvas;
    private RectTransform canvasRt;
    private TMP_FontAsset uiFont;

    private GameObject overlayRoot;
    private RectTransform shadeTop;
    private RectTransform shadeBottom;
    private RectTransform shadeLeft;
    private RectTransform shadeRight;

    private RectTransform borderTop;
    private RectTransform borderBottom;
    private RectTransform borderLeft;
    private RectTransform borderRight;
    private Image[] borderImages;

    private RectTransform glowTop;
    private RectTransform glowBottom;
    private RectTransform glowLeft;
    private RectTransform glowRight;
    private Image[] glowImages;

    private RectTransform cardRt;
    private TMP_Text stepBadgeText;
    private TMP_Text titleText;
    private TMP_Text bodyText;
    private Button prevButton;
    private Button nextButton;
    private TMP_Text nextButtonLabel;
    private Image nextButtonBg;
    private Button skipButton;
    private Image[] progressDots;

    private readonly List<TutorialStep> steps = new List<TutorialStep>();
    private int currentStepIndex = 0;
    private bool isOpen = false;
    private GameManager.GameState returnStateOnClose = GameManager.GameState.Playing;
    private float inputUnlockTime = 0f;

    private Rect currentFocusRect;
    private Rect targetFocusRect;
    private bool focusInitialized = false;

    public bool IsOpen => isOpen;
    public bool HasCompletedBefore => PlayerPrefs.GetInt(TutorialDonePrefKey, 0) == 1;

    private static readonly Color ShadeColor = new Color(0.02f, 0.04f, 0.08f, 0.78f);
    private static readonly Color GoldAccent = new Color(0.96f, 0.76f, 0.24f, 1f);
    private static readonly Color EmeraldFinish = new Color(0.16f, 0.68f, 0.38f, 1f);
    private static readonly Color PrimaryBlue = new Color(0.18f, 0.48f, 0.82f, 1f);
    private static readonly Color CardBg = new Color(0.06f, 0.09f, 0.15f, 0.96f);
    private static readonly Color SecondaryBtnBg = new Color(0.16f, 0.20f, 0.28f, 1f);

    void Awake()
    {
        BuildStepDefinitions();
    }

    private void BuildStepDefinitions()
    {
        steps.Clear();

        steps.Add(new TutorialStep
        {
            title = "MISIÓN: MONEDAS, PESADILLA Y EXTRACCIÓN",
            body =
                "Arriba ves la <color=#7DD3FC><b>oleada actual</b></color> y tu <color=#FFD166><b>brújula táctica</b></color> que te guía al enemigo más cercano, el Refugio o el Helicóptero.\n\n" +
                "- <b>1.</b> Deposita <color=#FFD166><b>30 monedas</b></color> en la Base del Refugio (puedes gastarlas en armas sin perder el progreso).\n" +
                "- <b>2.</b> Supera las <b>2 oleadas SWAT</b> y sobrevive a la <color=#FF6B6B><b>Ronda Final Pesadilla</b></color> (cielo rojo y Criaturas del Terror) para escapar en el <b>Helicóptero</b> (<color=#FFD166><b>[E]</b></color>).",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                return gm != null && gm.waveText != null ? new[] { gm.waveText.rectTransform } : Array.Empty<RectTransform>();
            },
            cardAnchorOffset = new Vector2(0f, -45f)
        });

        steps.Add(new TutorialStep
        {
            title = "MONEDAS Y REFUGIO",
            body =
                "Recoge las <color=#FFD166><b>monedas doradas</b></color> por el escenario y al eliminar enemigos SWAT.\n\n" +
                "- <color=#FCA5A5><b>¡Cuidado!</b></color> Si mueres, perderás las monedas que lleves encima.\n" +
                "- Acércate a la <b>Caja Militar</b> dentro de la tienda del Refugio y pulsa <color=#FFD166><b>[E]</b></color> para depositarlas a salvo.",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                return gm != null && gm.carriedCoinsText != null ? new[] { gm.carriedCoinsText.rectTransform } : Array.Empty<RectTransform>();
            },
            cardAnchorOffset = new Vector2(165f, -35f)
        });

        steps.Add(new TutorialStep
        {
            title = "ARMERÍA DE LA BASE",
            body =
                "Aquí ves tus <color=#FFD166><b>monedas guardadas</b></color> en la Base (nunca se pierden al morir).\n\n" +
                "- Gástalas en las <b>mesas de la Armería</b> del Refugio pulsando <color=#FFD166><b>[E]</b></color>.\n" +
                "- Desbloquea armas más potentes: <b>Uzi</b>, <b>Escopeta M4</b>, <b>Fusil AK-74</b> y el <b>Francotirador M107</b>.",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                return gm != null && gm.depositedCoinsText != null ? new[] { gm.depositedCoinsText.rectTransform } : Array.Empty<RectTransform>();
            },
            cardAnchorOffset = new Vector2(-165f, -35f)
        });

        steps.Add(new TutorialStep
        {
            title = "SALUD, SANGRADO Y VENDAS",
            body =
                "Vigila tu <color=#86EFAC><b>barra de vida (100 HP)</b></color>. Los impactos pueden provocarte <color=#FF5A5A><b>SANGRADO</b></color> continuo (manchando la pantalla y el suelo).\n\n" +
                "- Pulsa <color=#FFD166><b>[H]</b></color> para usar una <b>Venda</b>: detiene el sangrado al instante y cura vida.\n" +
                "- Recoge <b>Botiquines</b> y <b>Cajas de Suministros</b> para reponer salud, munición, granadas y vendas.",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                List<RectTransform> list = new List<RectTransform>();
                if (gm != null)
                {
                    if (gm.playerHealthText != null) list.Add(gm.playerHealthText.rectTransform);
                    if (gm.playerHealthBar != null) list.Add(gm.playerHealthBar.GetComponent<RectTransform>());
                }
                return list.ToArray();
            },
            cardAnchorOffset = new Vector2(165f, -35f)
        });

        steps.Add(new TutorialStep
        {
            title = "ARMAS, CUCHILLO Y GRANADAS",
            body =
                "Tu pistola inicial <b>M1911</b> es limitada: deposita monedas y compra armas más potentes en la Armería.\n\n" +
                "- Cambia con <color=#FFD166><b>[1-5]</b></color> o <b>Rueda</b>, recarga con <color=#FFD166><b>[R]</b></color> y apunta con <color=#FFD166><b>Clic Derecho</b></color>.\n" +
                "- Usa el <b>Cuchillo Táctico</b> con <color=#FFD166><b>[V]</b></color> (corte rápido) o <color=#FFD166><b>[6]</b></color> (equipar), y lanza <b>granadas RGD-5</b> con <color=#FFD166><b>[G]</b></color>.",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                List<RectTransform> list = new List<RectTransform>();
                if (gm != null)
                {
                    if (gm.ammoText != null) list.Add(gm.ammoText.rectTransform);
                    if (gm.grenadeText != null) list.Add(gm.grenadeText.rectTransform);
                }
                return list.ToArray();
            },
            cardAnchorOffset = new Vector2(-160f, 55f)
        });

        steps.Add(new TutorialStep
        {
            title = "CONTRARRELOJ Y CONTROLES",
            body =
                "Tienes un <color=#FCA5A5><b>tiempo límite</b></color> para completar la misión. Superar cada oleada suma <b>tiempo extra</b>.\n\n" +
                "- <b>Movimiento:</b> <color=#FFD166>[WASD]</color> moverte | <color=#FFD166>[Shift]</color> correr | <color=#FFD166>[Espacio]</color> saltar | <color=#FFD166>[Q/Ctrl]</color> agacharse.\n" +
                "- Pulsa <color=#FFD166><b>[Esc]</b></color> o <color=#FFD166><b>[P]</b></color> en cualquier momento para pausar o repetir este tutorial.",
            getTargets = () =>
            {
                GameManager gm = GameManager.Instance;
                return gm != null && gm.timerText != null ? new[] { gm.timerText.rectTransform } : Array.Empty<RectTransform>();
            },
            cardAnchorOffset = new Vector2(160f, 55f)
        });
    }

    public void StartTutorial(GameManager.GameState returnState)
    {
        returnStateOnClose = returnState;
        EnsureUI();
        if (overlayRoot == null)
        {
            CloseTutorial(markCompleted: true);
            return;
        }

        isOpen = true;
        currentStepIndex = 0;
        focusInitialized = false;
        inputUnlockTime = Time.unscaledTime + 0.18f;

        overlayRoot.SetActive(true);
        overlayRoot.transform.SetAsLastSibling();

        if (GameManager.Instance != null)
            GameManager.Instance.SetGameState(GameManager.GameState.Tutorial);

        Canvas.ForceUpdateCanvases();
        ShowStep(0, snapSpotlight: true);
    }

    public void CloseTutorial(bool markCompleted = true)
    {
        if (!isOpen && (overlayRoot == null || !overlayRoot.activeSelf))
            return;

        isOpen = false;
        LastClosedUnscaledTime = Time.unscaledTime;

        if (markCompleted)
        {
            PlayerPrefs.SetInt(TutorialDonePrefKey, 1);
            PlayerPrefs.Save();
        }

        if (overlayRoot != null)
            overlayRoot.SetActive(false);

        if (GameManager.Instance != null && !GameManager.Instance.IsGameOver)
            GameManager.Instance.SetGameState(returnStateOnClose);
    }

    void Update()
    {
        if (!isOpen || overlayRoot == null || !overlayRoot.activeSelf)
            return;

        // Mantener foco actualizado (por si cambia la resolucion o se redimensiona la ventana)
        targetFocusRect = ComputeStepFocusRect(steps[currentStepIndex]);

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (!focusInitialized)
        {
            currentFocusRect = targetFocusRect;
            focusInitialized = true;
        }
        else
        {
            float t = 1f - Mathf.Exp(-14f * dt);
            currentFocusRect = Rect.MinMaxRect(
                Mathf.Lerp(currentFocusRect.xMin, targetFocusRect.xMin, t),
                Mathf.Lerp(currentFocusRect.yMin, targetFocusRect.yMin, t),
                Mathf.Lerp(currentFocusRect.xMax, targetFocusRect.xMax, t),
                Mathf.Lerp(currentFocusRect.yMax, targetFocusRect.yMax, t)
            );
        }

        ApplySpotlightGeometry(currentFocusRect);
        AnimateSpotlightPulse();

        // Atajos de teclado rapidos dentro del tutorial
        if (Time.unscaledTime >= inputUnlockTime && Keyboard.current != null)
        {
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CloseTutorial(markCompleted: true);
            }
            else if (Keyboard.current.enterKey.wasPressedThisFrame ||
                     Keyboard.current.numpadEnterKey.wasPressedThisFrame ||
                     Keyboard.current.spaceKey.wasPressedThisFrame ||
                     Keyboard.current.rightArrowKey.wasPressedThisFrame)
            {
                OnNextClicked();
            }
            else if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
            {
                OnPrevClicked();
            }
        }
    }

    private void OnNextClicked()
    {
        SoundManager.Instance?.PlayUIClick(1.06f);
        if (currentStepIndex < steps.Count - 1)
        {
            ShowStep(currentStepIndex + 1, snapSpotlight: false);
        }
        else
        {
            CloseTutorial(markCompleted: true);
        }
    }

    private void OnPrevClicked()
    {
        SoundManager.Instance?.PlayUIClick(0.92f);
        if (currentStepIndex > 0)
        {
            ShowStep(currentStepIndex - 1, snapSpotlight: false);
        }
    }

    private void ShowStep(int index, bool snapSpotlight)
    {
        currentStepIndex = Mathf.Clamp(index, 0, steps.Count - 1);
        TutorialStep step = steps[currentStepIndex];

        if (stepBadgeText != null)
            stepBadgeText.text = $"TUTORIAL TÁCTICO  |  PASO {currentStepIndex + 1} DE {steps.Count}";

        if (titleText != null)
            titleText.text = step.title;

        if (bodyText != null)
            bodyText.text = step.body;

        if (prevButton != null)
            prevButton.interactable = currentStepIndex > 0;

        bool isLast = currentStepIndex == steps.Count - 1;
        if (nextButtonLabel != null)
            nextButtonLabel.text = isLast
                ? (returnStateOnClose == GameManager.GameState.Paused ? "VOLVER A PAUSA" : "¡EMPEZAR MISIÓN!")
                : "SIGUIENTE  >";

        if (nextButtonBg != null)
            nextButtonBg.color = isLast ? EmeraldFinish : PrimaryBlue;

        if (progressDots != null)
        {
            for (int i = 0; i < progressDots.Length; i++)
            {
                if (progressDots[i] == null) continue;
                if (i == currentStepIndex)
                    progressDots[i].color = GoldAccent;
                else if (i < currentStepIndex)
                    progressDots[i].color = new Color(0.45f, 0.78f, 0.55f, 0.9f);
                else
                    progressDots[i].color = new Color(0.30f, 0.36f, 0.46f, 0.7f);
            }
        }

        if (cardRt != null)
            cardRt.anchoredPosition = step.cardAnchorOffset;

        Canvas.ForceUpdateCanvases();
        targetFocusRect = ComputeStepFocusRect(step);
        if (snapSpotlight)
        {
            currentFocusRect = targetFocusRect;
            focusInitialized = true;
        }
        ApplySpotlightGeometry(currentFocusRect);
    }

    private Rect ComputeStepFocusRect(TutorialStep step)
    {
        if (canvasRt == null)
            return new Rect(-150f, -60f, 300f, 120f);

        Rect canvasRect = canvasRt.rect;
        RectTransform[] targets = step.getTargets != null ? step.getTargets() : Array.Empty<RectTransform>();

        bool hasBounds = false;
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minY = float.MaxValue;
        float maxY = float.MinValue;

        Vector3[] worldCorners = new Vector3[4];

        foreach (RectTransform rt in targets)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) continue;

            rt.GetWorldCorners(worldCorners);

            float tMinX = float.MaxValue;
            float tMaxX = float.MinValue;
            float tMinY = float.MaxValue;
            float tMaxY = float.MinValue;

            for (int i = 0; i < 4; i++)
            {
                Vector3 localPt = canvasRt.InverseTransformPoint(worldCorners[i]);
                tMinX = Mathf.Min(tMinX, localPt.x);
                tMaxX = Mathf.Max(tMaxX, localPt.x);
                tMinY = Mathf.Min(tMinY, localPt.y);
                tMaxY = Mathf.Max(tMaxY, localPt.y);
            }

            // Ajustar el ancho al contenido real si es un texto TMP para que el foco quede cenido
            TMP_Text tmp = rt.GetComponent<TMP_Text>();
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
            {
                float prefW = tmp.preferredWidth;
                if (prefW > 5f)
                {
                    float tightW = Mathf.Clamp(prefW + 18f, 150f, tMaxX - tMinX);
                    TextAlignmentOptions align = tmp.alignment;

                    bool isRight = align == TextAlignmentOptions.TopRight || align == TextAlignmentOptions.Right || align == TextAlignmentOptions.BottomRight;
                    bool isCenter = align == TextAlignmentOptions.Top || align == TextAlignmentOptions.Center || align == TextAlignmentOptions.Bottom;

                    if (isRight)
                    {
                        tMinX = tMaxX - tightW;
                    }
                    else if (isCenter)
                    {
                        float cx = (tMinX + tMaxX) * 0.5f;
                        tMinX = cx - tightW * 0.5f;
                        tMaxX = cx + tightW * 0.5f;
                    }
                    else
                    {
                        tMaxX = tMinX + tightW;
                    }
                }
            }

            minX = Mathf.Min(minX, tMinX);
            maxX = Mathf.Max(maxX, tMaxX);
            minY = Mathf.Min(minY, tMinY);
            maxY = Mathf.Max(maxY, tMaxY);
            hasBounds = true;
        }

        if (!hasBounds)
        {
            return new Rect(-180f, -60f, 360f, 120f);
        }

        float padX = 20f;
        float padY = 14f;
        minX = Mathf.Clamp(minX - padX, canvasRect.xMin + 4f, canvasRect.xMax - 4f);
        maxX = Mathf.Clamp(maxX + padX, canvasRect.xMin + 4f, canvasRect.xMax - 4f);
        minY = Mathf.Clamp(minY - padY, canvasRect.yMin + 4f, canvasRect.yMax - 4f);
        maxY = Mathf.Clamp(maxY + padY, canvasRect.yMin + 4f, canvasRect.yMax - 4f);

        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    private void ApplySpotlightGeometry(Rect focus)
    {
        if (canvasRt == null) return;
        Rect cr = canvasRt.rect;

        // 4 paneles de sombra rodeando el recorte iluminado
        SetRectLocalBounds(shadeTop, cr.xMin, focus.yMax, cr.xMax, cr.yMax);
        SetRectLocalBounds(shadeBottom, cr.xMin, cr.yMin, cr.xMax, focus.yMin);
        SetRectLocalBounds(shadeLeft, cr.xMin, focus.yMin, focus.xMin, focus.yMax);
        SetRectLocalBounds(shadeRight, focus.xMax, focus.yMin, cr.xMax, focus.yMax);

        // Marco dorado interior preciso
        float b = 3.5f;
        SetRectLocalBounds(borderTop, focus.xMin - b, focus.yMax, focus.xMax + b, focus.yMax + b);
        SetRectLocalBounds(borderBottom, focus.xMin - b, focus.yMin - b, focus.xMax + b, focus.yMin);
        SetRectLocalBounds(borderLeft, focus.xMin - b, focus.yMin, focus.xMin, focus.yMax);
        SetRectLocalBounds(borderRight, focus.xMax, focus.yMin, focus.xMax + b, focus.yMax);

        // Halo luminoso exterior
        float g = 10f;
        SetRectLocalBounds(glowTop, focus.xMin - g, focus.yMax + b, focus.xMax + g, focus.yMax + g);
        SetRectLocalBounds(glowBottom, focus.xMin - g, focus.yMin - g, focus.xMax + g, focus.yMin - b);
        SetRectLocalBounds(glowLeft, focus.xMin - g, focus.yMin - b, focus.xMin - b, focus.yMax + b);
        SetRectLocalBounds(glowRight, focus.xMax + b, focus.yMin - b, focus.xMax + g, focus.yMax + b);
    }

    private void AnimateSpotlightPulse()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.5f);

        if (borderImages != null)
        {
            Color bCol = Color.Lerp(new Color(0.95f, 0.72f, 0.18f, 0.85f), new Color(1f, 0.92f, 0.52f, 1f), pulse);
            foreach (Image img in borderImages)
                if (img != null) img.color = bCol;
        }

        if (glowImages != null)
        {
            Color gCol = new Color(1f, 0.82f, 0.28f, Mathf.Lerp(0.14f, 0.40f, pulse));
            foreach (Image img in glowImages)
                if (img != null) img.color = gCol;
        }
    }

    private static void SetRectLocalBounds(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, xMax - xMin);
        float h = Mathf.Max(0f, yMax - yMin);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
    }

    private void EnsureUI()
    {
        if (overlayRoot != null) return;

        GameManager gm = GameManager.Instance;
        if (gm != null && gm.timerText != null)
        {
            hudCanvas = gm.timerText.canvas;
            uiFont = gm.timerText.font;
        }

        if (hudCanvas == null)
            hudCanvas = FindFirstObjectByType<Canvas>();

        if (hudCanvas == null) return;

        canvasRt = hudCanvas.GetComponent<RectTransform>();
        if (uiFont == null)
            uiFont = TMP_Settings.defaultFontAsset;

        // Reutilizar o limpiar si existiera uno previo
        Transform existing = hudCanvas.transform.Find("TutorialOverlay");
        if (existing != null)
            Destroy(existing.gameObject);

        overlayRoot = new GameObject("TutorialOverlay", typeof(RectTransform));
        overlayRoot.transform.SetParent(hudCanvas.transform, false);
        RectTransform rootRt = overlayRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // 1. Cuatro paneles oscuros que forman la ventana de foco (spotlight)
        shadeTop = CreateColorPanel(overlayRoot.transform, "ShadeTop", ShadeColor, raycastTarget: true);
        shadeBottom = CreateColorPanel(overlayRoot.transform, "ShadeBottom", ShadeColor, raycastTarget: true);
        shadeLeft = CreateColorPanel(overlayRoot.transform, "ShadeLeft", ShadeColor, raycastTarget: true);
        shadeRight = CreateColorPanel(overlayRoot.transform, "ShadeRight", ShadeColor, raycastTarget: true);

        // 2. Halo luminoso exterior del foco
        glowTop = CreateColorPanel(overlayRoot.transform, "GlowTop", new Color(1f, 0.82f, 0.28f, 0.28f), raycastTarget: false);
        glowBottom = CreateColorPanel(overlayRoot.transform, "GlowBottom", new Color(1f, 0.82f, 0.28f, 0.28f), raycastTarget: false);
        glowLeft = CreateColorPanel(overlayRoot.transform, "GlowLeft", new Color(1f, 0.82f, 0.28f, 0.28f), raycastTarget: false);
        glowRight = CreateColorPanel(overlayRoot.transform, "GlowRight", new Color(1f, 0.82f, 0.28f, 0.28f), raycastTarget: false);
        glowImages = new[]
        {
            glowTop.GetComponent<Image>(), glowBottom.GetComponent<Image>(),
            glowLeft.GetComponent<Image>(), glowRight.GetComponent<Image>()
        };

        // 3. Marco dorado interior del foco
        borderTop = CreateColorPanel(overlayRoot.transform, "BorderTop", GoldAccent, raycastTarget: false);
        borderBottom = CreateColorPanel(overlayRoot.transform, "BorderBottom", GoldAccent, raycastTarget: false);
        borderLeft = CreateColorPanel(overlayRoot.transform, "BorderLeft", GoldAccent, raycastTarget: false);
        borderRight = CreateColorPanel(overlayRoot.transform, "BorderRight", GoldAccent, raycastTarget: false);
        borderImages = new[]
        {
            borderTop.GetComponent<Image>(), borderBottom.GetComponent<Image>(),
            borderLeft.GetComponent<Image>(), borderRight.GetComponent<Image>()
        };

        // 4. Tarjeta tactica de explicacion
        GameObject cardObj = new GameObject("TutorialCard", typeof(RectTransform), typeof(Image), typeof(Outline));
        cardObj.transform.SetParent(overlayRoot.transform, false);
        cardRt = cardObj.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(760f, 390f);

        Image cardImg = cardObj.GetComponent<Image>();
        cardImg.color = CardBg;

        Outline cardOutline = cardObj.GetComponent<Outline>();
        cardOutline.effectColor = new Color(0.96f, 0.76f, 0.24f, 0.55f);
        cardOutline.effectDistance = new Vector2(2f, -2f);

        // Barra dorada superior de acento
        GameObject topBar = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(cardObj.transform, false);
        RectTransform barRt = topBar.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 1f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(0.5f, 1f);
        barRt.anchoredPosition = Vector2.zero;
        barRt.sizeDelta = new Vector2(0f, 6f);
        topBar.GetComponent<Image>().color = GoldAccent;

        // Etiqueta de paso (arriba izquierda)
        stepBadgeText = CreateText(cardObj.transform, "StepBadge", "TUTORIAL TACTICO  |  PASO 1 DE 6", 17f, GoldAccent,
            TextAlignmentOptions.Left, FontStyles.Bold);
        RectTransform badgeRt = stepBadgeText.rectTransform;
        badgeRt.anchorMin = new Vector2(0f, 1f);
        badgeRt.anchorMax = new Vector2(0.75f, 1f);
        badgeRt.pivot = new Vector2(0f, 1f);
        badgeRt.anchoredPosition = new Vector2(30f, -24f);
        badgeRt.sizeDelta = new Vector2(-30f, 28f);

        // Boton Saltar (arriba derecha)
        skipButton = CreateButton(cardObj.transform, "SkipButton", "Saltar [Esc]", SecondaryBtnBg, Color.white, 16f, out _);
        RectTransform skipRt = skipButton.GetComponent<RectTransform>();
        skipRt.anchorMin = new Vector2(1f, 1f);
        skipRt.anchorMax = new Vector2(1f, 1f);
        skipRt.pivot = new Vector2(1f, 1f);
        skipRt.anchoredPosition = new Vector2(-24f, -18f);
        skipRt.sizeDelta = new Vector2(138f, 34f);
        skipButton.onClick.AddListener(() =>
        {
            SoundManager.Instance?.PlayUIClick(0.88f);
            CloseTutorial(markCompleted: true);
        });

        // Titulo del paso
        titleText = CreateText(cardObj.transform, "Title", "OBJETIVO", 30f, Color.white,
            TextAlignmentOptions.Left, FontStyles.Bold);
        RectTransform titleRt = titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -58f);
        titleRt.sizeDelta = new Vector2(-60f, 44f);

        // Linea divisoria sutil
        GameObject divObj = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        divObj.transform.SetParent(cardObj.transform, false);
        RectTransform divRt = divObj.GetComponent<RectTransform>();
        divRt.anchorMin = new Vector2(0f, 1f);
        divRt.anchorMax = new Vector2(1f, 1f);
        divRt.pivot = new Vector2(0.5f, 1f);
        divRt.anchoredPosition = new Vector2(0f, -106f);
        divRt.sizeDelta = new Vector2(-60f, 2f);
        divObj.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);

        // Cuerpo de explicacion
        bodyText = CreateText(cardObj.transform, "Body", "", 21f, new Color(0.88f, 0.92f, 0.97f, 1f),
            TextAlignmentOptions.TopLeft, FontStyles.Normal);
        bodyText.textWrappingMode = TextWrappingModes.Normal;
        RectTransform bodyRt = bodyText.rectTransform;
        bodyRt.anchorMin = new Vector2(0f, 0f);
        bodyRt.anchorMax = new Vector2(1f, 1f);
        bodyRt.offsetMin = new Vector2(30f, 94f);
        bodyRt.offsetMax = new Vector2(-30f, -122f);

        // Indicadores de progreso (puntos centrados abajo)
        progressDots = new Image[steps.Count];
        float dotSpacing = 22f;
        float totalDotsW = (steps.Count - 1) * dotSpacing;
        for (int i = 0; i < steps.Count; i++)
        {
            GameObject dotObj = new GameObject($"Dot_{i + 1}", typeof(RectTransform), typeof(Image));
            dotObj.transform.SetParent(cardObj.transform, false);
            RectTransform dRt = dotObj.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(0.5f, 0f);
            dRt.anchorMax = new Vector2(0.5f, 0f);
            dRt.pivot = new Vector2(0.5f, 0.5f);
            dRt.anchoredPosition = new Vector2(-totalDotsW * 0.5f + i * dotSpacing, 50f);
            dRt.sizeDelta = new Vector2(12f, 12f);
            progressDots[i] = dotObj.GetComponent<Image>();
        }

        // Boton Anterior (abajo izquierda)
        prevButton = CreateButton(cardObj.transform, "PrevButton", "<  ANTERIOR", SecondaryBtnBg, Color.white, 19f, out _);
        RectTransform prevRt = prevButton.GetComponent<RectTransform>();
        prevRt.anchorMin = new Vector2(0f, 0f);
        prevRt.anchorMax = new Vector2(0f, 0f);
        prevRt.pivot = new Vector2(0f, 0f);
        prevRt.anchoredPosition = new Vector2(30f, 24f);
        prevRt.sizeDelta = new Vector2(175f, 50f);
        prevButton.onClick.AddListener(OnPrevClicked);

        // Boton Siguiente / Empezar (abajo derecha)
        nextButton = CreateButton(cardObj.transform, "NextButton", "SIGUIENTE  >", PrimaryBlue, Color.white, 20f, out nextButtonLabel);
        nextButtonBg = nextButton.GetComponent<Image>();
        RectTransform nextRt = nextButton.GetComponent<RectTransform>();
        nextRt.anchorMin = new Vector2(1f, 0f);
        nextRt.anchorMax = new Vector2(1f, 0f);
        nextRt.pivot = new Vector2(1f, 0f);
        nextRt.anchoredPosition = new Vector2(-30f, 24f);
        nextRt.sizeDelta = new Vector2(235f, 50f);
        nextButton.onClick.AddListener(OnNextClicked);

        overlayRoot.SetActive(false);
    }

    private RectTransform CreateColorPanel(Transform parent, string name, Color color, bool raycastTarget)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = raycastTarget;
        return go.GetComponent<RectTransform>();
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

    private Button CreateButton(Transform parent, string name, string label, Color bgColor, Color textColor,
        float fontSize, out TMP_Text labelTmp)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        Image img = go.GetComponent<Image>();
        img.color = bgColor;

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
        btn.colors = cb;

        labelTmp = CreateText(go.transform, "Label", label, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
        RectTransform lRt = labelTmp.rectTransform;
        lRt.anchorMin = Vector2.zero;
        lRt.anchorMax = Vector2.one;
        lRt.offsetMin = Vector2.zero;
        lRt.offsetMax = Vector2.zero;

        return btn;
    }
}
