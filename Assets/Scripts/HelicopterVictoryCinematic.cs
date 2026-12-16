using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Cinemática de victoria al pulsar [E] en el Helicóptero de la Cima:
/// activa bandas negras de cine (letterbox), cámara orbital exterior siguiendo al helicóptero,
/// rotores a máxima potencia con sonido de despegue y vuelo hacia el horizonte antes de mostrar la Pantalla de Victoria.
/// </summary>
public class HelicopterVictoryCinematic : MonoBehaviour
{
    private bool isPlaying = false;

    public static void Play(Transform helicopterTransform, int completedWaves)
    {
        HelicopterVictoryCinematic existing = FindFirstObjectByType<HelicopterVictoryCinematic>();
        if (existing == null)
        {
            GameObject host = GameManager.Instance != null ? GameManager.Instance.gameObject : new GameObject("HelicopterVictoryCinematic");
            existing = host.AddComponent<HelicopterVictoryCinematic>();
        }

        if (!existing.isPlaying)
            existing.StartCoroutine(existing.PlayRoutine(helicopterTransform, completedWaves));
    }

    private IEnumerator PlayRoutine(Transform heli, int completedWaves)
    {
        isPlaying = true;

        // 1. Pasar a estado Cinemática (Time.timeScale = 1, jugador/enemigos/cronómetro congelados)
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetBleedingOverlayState(false);
            GameManager.Instance.HidePlayerDeathScreen();
            GameManager.Instance.SetGameState(GameManager.GameState.Cinematic);
        }

        // Guardar cuchillo y ocultar arma en primera persona del jugador durante la cinemática exterior
        PlayerKnife knife = FindFirstObjectByType<PlayerKnife>();
        if (knife != null) knife.HolsterKnife();

        PlayerShooting ps = FindFirstObjectByType<PlayerShooting>();
        if (ps != null && ps.weaponTransform != null)
            ps.weaponTransform.gameObject.SetActive(false);

        // Localizar helicóptero si no se pasó explícitamente
        if (heli == null)
        {
            HelicopterRotorAnimator hra = FindFirstObjectByType<HelicopterRotorAnimator>();
            if (hra != null) heli = hra.transform;
        }

        HelicopterRotorAnimator rotorAnim = heli != null ? heli.GetComponent<HelicopterRotorAnimator>() : null;
        if (rotorAnim != null)
            rotorAnim.SetTakeoffBoost(true);

        // Desactivar colliders del helicóptero para que nada frene su despegue
        if (heli != null)
        {
            foreach (Collider c in heli.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
        }

        // Crear bandas negras letterbox y subtítulo cinematográfico
        GameObject letterboxRoot = CreateCinematicOverlay(out RectTransform topBar, out RectTransform bottomBar, out TMP_Text caption);

        // Tomar control temporal de la cámara principal
        Camera cam = Camera.main;
        CinemachineBrain brain = cam != null ? cam.GetComponent<CinemachineBrain>() : null;
        if (brain != null) brain.enabled = false;

        Vector3 startHeliPos = heli != null ? heli.position : transform.position;
        Quaternion startHeliRot = heli != null ? heli.rotation : Quaternion.identity;
        Vector3 flyForward = heli != null ? heli.forward : Vector3.forward;
        flyForward.y = 0f;
        if (flyForward.sqrMagnitude < 0.01f) flyForward = Vector3.forward;
        flyForward.Normalize();
        Vector3 flyRight = Vector3.Cross(Vector3.up, flyForward).normalized;

        Vector3 camStartPos = cam != null ? cam.transform.position : startHeliPos - flyForward * 10f + Vector3.up * 4f;
        Quaternion camStartRot = cam != null ? cam.transform.rotation : Quaternion.identity;

        SoundManager.Instance?.StartHelicopterTakeoffSound();

        float totalDuration = 4.6f;
        float elapsed = 0f;

        while (elapsed < totalDuration)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / totalDuration);

            // Animar barras letterbox entrando suavemente
            float barT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.55f));
            if (topBar != null) topBar.sizeDelta = new Vector2(0f, Mathf.Lerp(0f, 108f, barT));
            if (bottomBar != null) bottomBar.sizeDelta = new Vector2(0f, Mathf.Lerp(0f, 108f, barT));

            if (caption != null)
            {
                if (u < 0.45f)
                    caption.text = "EXTRACCIÓN CONFIRMADA  —  DESPEGANDO DE LA CIMA...";
                else
                    caption.text = "BASE CONQUISTADA  —  MISIÓN CUMPLIDA";
            }

            // Vuelo realista del helicóptero en 3 fases: elevación -> inclinación -> aceleración al horizonte
            if (heli != null)
            {
                float climbT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.35f));
                float cruiseT = Mathf.Pow(Mathf.Clamp01((u - 0.24f) / 0.76f), 1.85f);

                float upOffset = climbT * 6.5f + cruiseT * 22f;
                float fwdOffset = cruiseT * 58f;
                float sideOffset = Mathf.Sin(u * Mathf.PI) * 3.5f;

                heli.position = startHeliPos + Vector3.up * upOffset + flyForward * fwdOffset + flyRight * sideOffset;

                float pitch = Mathf.SmoothStep(0f, 16f, Mathf.Clamp01((u - 0.20f) / 0.45f));
                float roll = Mathf.Sin(u * Mathf.PI * 1.1f) * -12f;
                float yaw = cruiseT * 18f;
                heli.rotation = startHeliRot * Quaternion.Euler(pitch, yaw, roll);
            }

            // Cámara orbital exterior siguiendo el despegue del helicóptero
            if (cam != null && heli != null)
            {
                float orbitAngle = Mathf.Lerp(-38f, 32f, Mathf.SmoothStep(0f, 1f, u));
                Vector3 orbitOffset = Quaternion.Euler(0f, orbitAngle, 0f) * (-flyForward * Mathf.Lerp(14f, 22f, u));
                Vector3 desiredCamPos = startHeliPos + orbitOffset + Vector3.up * Mathf.Lerp(4.2f, 11.5f, u);

                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.85f));
                cam.transform.position = Vector3.Lerp(camStartPos, desiredCamPos, blend);

                Vector3 lookTarget = heli.position + Vector3.up * 1.8f;
                Quaternion desiredRot = Quaternion.LookRotation((lookTarget - cam.transform.position).normalized, Vector3.up);
                cam.transform.rotation = Quaternion.Slerp(camStartRot, desiredRot, blend);
            }

            float audioIntensity = u < 0.75f ? Mathf.Lerp(0.55f, 1f, u / 0.75f) : Mathf.Lerp(1f, 0.25f, (u - 0.75f) / 0.25f);
            SoundManager.Instance?.UpdateHelicopterTakeoffSound(audioIntensity);

            yield return null;
        }

        SoundManager.Instance?.StopHelicopterTakeoffSound();

        if (letterboxRoot != null)
            Destroy(letterboxRoot);

        isPlaying = false;

        if (GameManager.Instance != null)
            GameManager.Instance.TriggerVictory(completedWaves);
    }

    private static GameObject CreateCinematicOverlay(out RectTransform topBar, out RectTransform bottomBar, out TMP_Text caption)
    {
        topBar = null;
        bottomBar = null;
        caption = null;

        Canvas canvas = null;
        if (GameManager.Instance != null && GameManager.Instance.timerText != null)
            canvas = GameManager.Instance.timerText.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c != null && c.renderMode == RenderMode.ScreenSpaceOverlay && c.name != "EnemyHealthCanvas")
                {
                    canvas = c;
                    break;
                }
            }
        }
        if (canvas == null) return null;

        GameObject root = new GameObject("VictoryCinematicOverlay", typeof(RectTransform));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        topBar = CreateBar(root.transform, "TopLetterbox", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
        bottomBar = CreateBar(root.transform, "BottomLetterbox", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));

        GameObject capObj = new GameObject("CinematicCaption", typeof(RectTransform));
        capObj.transform.SetParent(bottomBar, false);
        RectTransform cRt = capObj.GetComponent<RectTransform>();
        cRt.anchorMin = Vector2.zero;
        cRt.anchorMax = Vector2.one;
        cRt.offsetMin = new Vector2(40f, 10f);
        cRt.offsetMax = new Vector2(-40f, -10f);

        caption = capObj.AddComponent<TextMeshProUGUI>();
        if (GameManager.Instance != null && GameManager.Instance.timerText != null)
            caption.font = GameManager.Instance.timerText.font;
        caption.fontSize = 26f;
        caption.fontStyle = FontStyles.Bold;
        caption.color = new Color(0.96f, 0.84f, 0.42f, 1f);
        caption.alignment = TextAlignmentOptions.Center;
        caption.raycastTarget = false;

        return root;
    }

    private static RectTransform CreateBar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
    {
        GameObject bar = new GameObject(name, typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(parent, false);
        RectTransform rt = bar.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, 0f);
        Image img = bar.GetComponent<Image>();
        img.color = new Color(0.01f, 0.01f, 0.02f, 0.96f);
        img.raycastTarget = false;
        return rt;
    }
}
