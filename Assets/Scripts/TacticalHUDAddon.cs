using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Complemento táctico del HUD con Sprites de Clean Vector Icons:
/// - Barra azul de Escudo Antibalas (con icono de escudo)
/// - Barra de Bonificaciones activas y Racha de bajas
/// - Radar táctico circular con indicadores de altura (enemigos, cofres, Refugio, Helicóptero)
/// - Barra inferior rápida del Arsenal (1..8)
/// </summary>
public class TacticalHUDAddon : MonoBehaviour
{
    [Header("Sprites de Clean Vector Icons (asignados por FPSPoleyPolygonBuilder)")]
    public Sprite shieldIcon;
    public Sprite heartIcon;
    public Sprite coinIcon;
    public Sprite fireIcon;
    public Sprite crownIcon;

    [Header("Radar Táctico")]
    public float radarRange = 45f;
    public float radarRadiusPx = 56f;

    private GameObject addonRoot;
    private GameObject shieldGroup;
    private GameObject buffsBgObj;
    private Image shieldFillImg;
    private TMP_Text shieldLabel;
    private TMP_Text buffsLabel;
    private TMP_Text weaponStripLabel;

    private RectTransform radarContainer;
    private readonly List<RectTransform> radarDots = new List<RectTransform>();
    private readonly List<Image> radarDotImages = new List<Image>();
    private readonly List<TMP_Text> radarDotArrows = new List<TMP_Text>();
    private Texture2D radarBgTex;
    private Sprite radarBgSprite;

    private Transform playerTr;
    private Transform refugeTr;
    private Transform heliTr;
    private WeaponManager weaponManager;
    private LootChest[] cachedChests;
    private float nextRadarScan = 0f;

    private readonly StringBuilder sb = new StringBuilder(192);
    private float lastShieldFill = -1f;
    private string lastShieldText = string.Empty;
    private string lastBuffsText = string.Empty;
    private string lastWeaponStrip = string.Empty;

    void Start()
    {
        BuildAddonUI();
    }

    void OnDestroy()
    {
        if (radarBgSprite != null) Destroy(radarBgSprite);
        if (radarBgTex != null) Destroy(radarBgTex);
    }

    private static Canvas FindMainHudCanvas()
    {
        if (GameManager.Instance != null && GameManager.Instance.timerText != null)
        {
            Canvas c = GameManager.Instance.timerText.GetComponentInParent<Canvas>();
            if (c != null) return c;
        }

        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (c != null && c.renderMode == RenderMode.ScreenSpaceOverlay && c.name != "EnemyHealthCanvas")
                return c;
        }
        return null;
    }

    private void BuildAddonUI()
    {
        Canvas canvas = FindMainHudCanvas();
        if (canvas == null) return;

        TMP_FontAsset font = GameManager.Instance != null && GameManager.Instance.timerText != null
            ? GameManager.Instance.timerText.font
            : null;

        addonRoot = new GameObject("TacticalHUD_Addon", typeof(RectTransform));
        addonRoot.transform.SetParent(canvas.transform, false);
        RectTransform rootRt = addonRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // 1. Barra azul de Escudo Antibalas (arriba izquierda, bajo la barra de vida)
        shieldGroup = new GameObject("ShieldBarGroup", typeof(RectTransform));
        shieldGroup.transform.SetParent(addonRoot.transform, false);
        RectTransform sgRt = shieldGroup.GetComponent<RectTransform>();
        sgRt.anchorMin = new Vector2(0f, 1f);
        sgRt.anchorMax = new Vector2(0f, 1f);
        sgRt.pivot = new Vector2(0f, 1f);
        sgRt.anchoredPosition = new Vector2(18f, -124f);
        sgRt.sizeDelta = new Vector2(280f, 24f);

        Image sgBg = shieldGroup.AddComponent<Image>();
        sgBg.color = new Color(0.06f, 0.12f, 0.22f, 0.78f);
        sgBg.raycastTarget = false;

        if (shieldIcon != null)
        {
            GameObject ic = new GameObject("ShieldIcon", typeof(RectTransform));
            ic.transform.SetParent(shieldGroup.transform, false);
            RectTransform icRt = ic.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0f, 0.5f);
            icRt.anchorMax = new Vector2(0f, 0.5f);
            icRt.pivot = new Vector2(0f, 0.5f);
            icRt.anchoredPosition = new Vector2(4f, 0f);
            icRt.sizeDelta = new Vector2(18f, 18f);
            Image icImg = ic.AddComponent<Image>();
            icImg.sprite = shieldIcon;
            icImg.color = new Color(0.32f, 0.80f, 1f);
            icImg.raycastTarget = false;
        }

        GameObject fillBg = new GameObject("ShieldFill", typeof(RectTransform));
        fillBg.transform.SetParent(shieldGroup.transform, false);
        RectTransform fRt = fillBg.GetComponent<RectTransform>();
        fRt.anchorMin = new Vector2(0f, 0f);
        fRt.anchorMax = new Vector2(1f, 1f);
        fRt.offsetMin = new Vector2(26f, 4f);
        fRt.offsetMax = new Vector2(-4f, -4f);
        shieldFillImg = fillBg.AddComponent<Image>();
        shieldFillImg.color = new Color(0.22f, 0.72f, 1f, 0.95f);
        shieldFillImg.type = Image.Type.Filled;
        shieldFillImg.fillMethod = Image.FillMethod.Horizontal;
        shieldFillImg.raycastTarget = false;

        GameObject shTxtObj = new GameObject("ShieldText", typeof(RectTransform));
        shTxtObj.transform.SetParent(shieldGroup.transform, false);
        RectTransform stRt = shTxtObj.GetComponent<RectTransform>();
        stRt.anchorMin = Vector2.zero;
        stRt.anchorMax = Vector2.one;
        stRt.offsetMin = new Vector2(28f, 0f);
        stRt.offsetMax = Vector2.zero;
        shieldLabel = shTxtObj.AddComponent<TextMeshProUGUI>();
        if (font != null) shieldLabel.font = font;
        shieldLabel.fontSize = 14f;
        shieldLabel.fontStyle = FontStyles.Bold;
        shieldLabel.color = Color.white;
        shieldLabel.alignment = TextAlignmentOptions.MidlineLeft;
        shieldLabel.raycastTarget = false;

        // 2. Barra compacta de Buffs activos y Racha (carril limpio justo debajo de la brújula: Y=-90)
        buffsBgObj = new GameObject("ActiveBuffsPill", typeof(RectTransform), typeof(Image));
        buffsBgObj.transform.SetParent(addonRoot.transform, false);
        RectTransform bBgRt = buffsBgObj.GetComponent<RectTransform>();
        bBgRt.anchorMin = new Vector2(0.5f, 1f);
        bBgRt.anchorMax = new Vector2(0.5f, 1f);
        bBgRt.pivot = new Vector2(0.5f, 1f);
        bBgRt.anchoredPosition = new Vector2(0f, -90f);
        bBgRt.sizeDelta = new Vector2(560f, 26f);
        Image bBgImg = buffsBgObj.GetComponent<Image>();
        bBgImg.color = new Color(0.04f, 0.07f, 0.13f, 0.72f);
        bBgImg.raycastTarget = false;
        buffsBgObj.SetActive(false);

        GameObject buffsObj = new GameObject("ActiveBuffsText", typeof(RectTransform));
        buffsObj.transform.SetParent(buffsBgObj.transform, false);
        RectTransform bRt = buffsObj.GetComponent<RectTransform>();
        bRt.anchorMin = Vector2.zero;
        bRt.anchorMax = Vector2.one;
        bRt.offsetMin = new Vector2(10f, 0f);
        bRt.offsetMax = new Vector2(-10f, 0f);
        buffsLabel = buffsObj.AddComponent<TextMeshProUGUI>();
        if (font != null) buffsLabel.font = font;
        buffsLabel.fontSize = 14.5f;
        buffsLabel.fontStyle = FontStyles.Bold;
        buffsLabel.color = new Color(1f, 0.88f, 0.30f);
        buffsLabel.alignment = TextAlignmentOptions.Center;
        buffsLabel.raycastTarget = false;
        buffsLabel.text = string.Empty;

        // 3. Barra compacta del Arsenal (abajo centro con fondo glass discreto)
        GameObject wsBg = new GameObject("WeaponStripBg", typeof(RectTransform), typeof(Image));
        wsBg.transform.SetParent(addonRoot.transform, false);
        RectTransform wsBgRt = wsBg.GetComponent<RectTransform>();
        wsBgRt.anchorMin = new Vector2(0.5f, 0f);
        wsBgRt.anchorMax = new Vector2(0.5f, 0f);
        wsBgRt.pivot = new Vector2(0.5f, 0f);
        wsBgRt.anchoredPosition = new Vector2(0f, 8f);
        wsBgRt.sizeDelta = new Vector2(860f, 28f);
        Image wsBgImg = wsBg.GetComponent<Image>();
        wsBgImg.color = new Color(0.03f, 0.06f, 0.11f, 0.65f);
        wsBgImg.raycastTarget = false;

        GameObject wsObj = new GameObject("WeaponStripText", typeof(RectTransform));
        wsObj.transform.SetParent(wsBg.transform, false);
        RectTransform wsRt = wsObj.GetComponent<RectTransform>();
        wsRt.anchorMin = Vector2.zero;
        wsRt.anchorMax = Vector2.one;
        wsRt.offsetMin = new Vector2(10f, 0f);
        wsRt.offsetMax = new Vector2(-10f, 0f);
        weaponStripLabel = wsObj.AddComponent<TextMeshProUGUI>();
        if (font != null) weaponStripLabel.font = font;
        weaponStripLabel.fontSize = 13.5f;
        weaponStripLabel.color = new Color(0.92f, 0.94f, 0.98f, 0.92f);
        weaponStripLabel.alignment = TextAlignmentOptions.Center;
        weaponStripLabel.raycastTarget = false;

        // 4. Radar Táctico Circular (arriba derecha, debajo del contador de Base)
        GameObject radarObj = new GameObject("TacticalRadar", typeof(RectTransform));
        radarObj.transform.SetParent(addonRoot.transform, false);
        radarContainer = radarObj.GetComponent<RectTransform>();
        radarContainer.anchorMin = new Vector2(1f, 1f);
        radarContainer.anchorMax = new Vector2(1f, 1f);
        radarContainer.pivot = new Vector2(1f, 1f);
        radarContainer.anchoredPosition = new Vector2(-24f, -118f);
        radarContainer.sizeDelta = new Vector2(radarRadiusPx * 2f, radarRadiusPx * 2f);

        Image radarBg = radarObj.AddComponent<Image>();
        radarBgSprite = CreateCircleSprite(128, new Color(0.05f, 0.08f, 0.12f, 0.72f), new Color(0.32f, 0.78f, 1f, 0.55f), out radarBgTex);
        radarBg.sprite = radarBgSprite;
        radarBg.raycastTarget = false;

        // Punto blanco central del jugador
        GameObject centerDot = new GameObject("PlayerDot", typeof(RectTransform));
        centerDot.transform.SetParent(radarContainer, false);
        RectTransform cdRt = centerDot.GetComponent<RectTransform>();
        cdRt.sizeDelta = new Vector2(8f, 8f);
        Image cdImg = centerDot.AddComponent<Image>();
        cdImg.color = Color.white;
        cdImg.raycastTarget = false;

        // Pool de 24 puntos en el radar (enemigos, cofres, Refugio, Helicóptero)
        for (int i = 0; i < 24; i++)
        {
            GameObject d = new GameObject($"RadarDot_{i}", typeof(RectTransform));
            d.transform.SetParent(radarContainer, false);
            RectTransform dRt = d.GetComponent<RectTransform>();
            dRt.sizeDelta = new Vector2(7f, 7f);
            Image dImg = d.AddComponent<Image>();
            dImg.raycastTarget = false;

            GameObject arrObj = new GameObject("Elev", typeof(RectTransform));
            arrObj.transform.SetParent(d.transform, false);
            RectTransform aRt = arrObj.GetComponent<RectTransform>();
            aRt.anchoredPosition = new Vector2(0f, 8f);
            aRt.sizeDelta = new Vector2(14f, 12f);
            TMP_Text aTxt = arrObj.AddComponent<TextMeshProUGUI>();
            if (font != null) aTxt.font = font;
            aTxt.fontSize = 9f;
            aTxt.alignment = TextAlignmentOptions.Center;
            aTxt.raycastTarget = false;

            d.SetActive(false);
            radarDots.Add(dRt);
            radarDotImages.Add(dImg);
            radarDotArrows.Add(aTxt);
        }
    }

    void Update()
    {
        if (addonRoot == null) return;

        bool visible = GameManager.Instance == null || GameManager.Instance.IsGameplayActive;
        if (addonRoot.activeSelf != visible)
            addonRoot.SetActive(visible);
        if (!visible) return;

        // Actualizar Escudo y Buffs
        PlayerUpgrades upg = PlayerUpgrades.Instance;
        if (upg != null)
        {
            bool showShield = upg.maxShield > 0f;
            if (shieldGroup != null && shieldGroup.activeSelf != showShield)
                shieldGroup.SetActive(showShield);
            if (showShield)
            {
                float fill = Mathf.Clamp01(upg.currentShield / upg.maxShield);
                if (shieldFillImg != null && !Mathf.Approximately(fill, lastShieldFill))
                {
                    lastShieldFill = fill;
                    shieldFillImg.fillAmount = fill;
                }
                if (shieldLabel != null)
                {
                    string sTxt = $"ESCUDO: {upg.currentShield:0}/{upg.maxShield:0}";
                    if (sTxt != lastShieldText)
                    {
                        lastShieldText = sTxt;
                        shieldLabel.text = sTxt;
                    }
                }
            }

            if (buffsLabel != null)
            {
                string bTxt = upg.GetActiveBuffsText();
                if (bTxt != lastBuffsText)
                {
                    lastBuffsText = bTxt;
                    buffsLabel.text = bTxt;
                    if (buffsBgObj != null)
                        buffsBgObj.SetActive(!string.IsNullOrEmpty(bTxt));
                }
            }
        }
        else if (shieldGroup != null && shieldGroup.activeSelf)
        {
            shieldGroup.SetActive(false);
        }

        // Actualizar barra rápida del arsenal
        if (weaponManager == null) weaponManager = FindFirstObjectByType<WeaponManager>();
        if (weaponManager != null && weaponStripLabel != null)
        {
            sb.Clear();
            int activeIdx = weaponManager.CurrentIndex;
            for (int i = 0; i < weaponManager.weapons.Count; i++)
            {
                var w = weaponManager.weapons[i];
                if (!w.unlocked) continue;
                if (sb.Length > 0) sb.Append("   ");
                if (i == activeIdx)
                    sb.Append("<color=#FFD84A><b>[").Append(i + 1).Append("] ").Append(w.displayName).Append("</b></color>");
                else
                    sb.Append('[').Append(i + 1).Append("] ").Append(w.displayName);
            }
            string strip = sb.ToString();
            if (strip != lastWeaponStrip)
            {
                lastWeaponStrip = strip;
                weaponStripLabel.text = strip;
            }
        }

        // Actualizar Radar cada 0.12s (0 lag)
        if (Time.time >= nextRadarScan)
        {
            nextRadarScan = Time.time + 0.12f;
            UpdateRadar();
        }
    }

    private void UpdateRadar()
    {
        if (playerTr == null) playerTr = FindFirstObjectByType<PlayerController>()?.transform;
        if (playerTr == null) return;

        if (refugeTr == null) refugeTr = FindFirstObjectByType<DepositBox>()?.transform;
        if (heliTr == null) heliTr = FindFirstObjectByType<SummitExtractionZone>()?.transform;

        int dotIdx = 0;

        // 1. Refugio (Verde)
        if (refugeTr != null && dotIdx < radarDots.Count)
            PlaceDot(dotIdx++, refugeTr.position, new Color(0.25f, 0.95f, 0.45f), 8.5f);

        // 2. Helicóptero Cima (Cian)
        if (heliTr != null && dotIdx < radarDots.Count)
            PlaceDot(dotIdx++, heliTr.position, new Color(0.25f, 0.85f, 1f), 9f);

        float safeRange = Mathf.Max(1f, radarRange);

        // 3. Cofres sin abrir (Dorado)
        if (cachedChests == null)
            cachedChests = FindObjectsByType<LootChest>(FindObjectsSortMode.None);

        foreach (LootChest ch in cachedChests)
        {
            if (ch == null || ch.IsOpened || dotIdx >= radarDots.Count) continue;
            if (Vector3.Distance(playerTr.position, ch.transform.position) <= safeRange)
                PlaceDot(dotIdx++, ch.transform.position, new Color(1f, 0.82f, 0.2f), 6.5f);
        }

        // 4. Enemigos activos (Rojo)
        foreach (EnemyHealth eh in FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None))
        {
            if (eh == null || eh.salud <= 0f || dotIdx >= radarDots.Count) continue;
            if (Vector3.Distance(playerTr.position, eh.transform.position) <= safeRange)
                PlaceDot(dotIdx++, eh.transform.position, new Color(1f, 0.22f, 0.2f), 7f);
        }

        for (int i = dotIdx; i < radarDots.Count; i++)
            radarDots[i].gameObject.SetActive(false);
    }

    private void PlaceDot(int idx, Vector3 worldPos, Color col, float size)
    {
        Vector3 delta = worldPos - playerTr.position;
        Vector3 localDelta = Quaternion.Euler(0f, -playerTr.eulerAngles.y, 0f) * delta;

        float safeRange = Mathf.Max(1f, radarRange);
        Vector2 planar = new Vector2(localDelta.x, localDelta.z) / safeRange * (radarRadiusPx - 8f);
        if (planar.magnitude > radarRadiusPx - 7f)
            planar = planar.normalized * (radarRadiusPx - 7f);

        RectTransform rt = radarDots[idx];
        rt.gameObject.SetActive(true);
        rt.anchoredPosition = planar;
        rt.sizeDelta = new Vector2(size, size);
        radarDotImages[idx].color = col;

        // Indicador vertical si está en planta superior o inferior
        float dy = delta.y;
        radarDotArrows[idx].color = col;
        radarDotArrows[idx].text = dy > 2.4f ? "▲" : (dy < -2.4f ? "▼" : "");
    }

    private static Sprite CreateCircleSprite(int size, Color fill, Color border, out Texture2D tex)
    {
        tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                if (d > r) tex.SetPixel(x, y, Color.clear);
                else if (d > r - 3f) tex.SetPixel(x, y, border);
                else tex.SetPixel(x, y, fill);
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
