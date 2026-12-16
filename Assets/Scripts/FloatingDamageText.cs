using TMPro;
using UnityEngine;

/// <summary>
/// Números de daño flotantes en 3D (estilo FPS táctico) sobre el punto de impacto.
/// Se elevan suavemente, miran siempre a la cámara y se desvanecen solos.
/// </summary>
public class FloatingDamageText : MonoBehaviour
{
    private TMP_Text label;
    private float lifetime = 0.85f;
    private float elapsed = 0f;
    private Vector3 driftVelocity;
    private Color baseColor;
    private Camera cachedCam;

    public static void Spawn(Vector3 worldPos, float amount, bool isCrit = false, string customLabel = null)
    {
        GameObject go = new GameObject("FloatingDamage");
        go.transform.position = worldPos + new Vector3(Random.Range(-0.22f, 0.22f), 0.25f, Random.Range(-0.22f, 0.22f));

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.text = !string.IsNullOrEmpty(customLabel)
            ? customLabel
            : (isCrit ? $"-{Mathf.RoundToInt(amount)}!" : $"-{Mathf.RoundToInt(amount)}");
        tmp.fontSize = isCrit ? 4.8f : 3.4f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = isCrit ? new Color(1f, 0.85f, 0.18f, 1f) : new Color(1f, 0.95f, 0.92f, 1f);
        tmp.outlineWidth = 0.25f;
        tmp.outlineColor = new Color(0f, 0f, 0f, 0.9f);

        FloatingDamageText comp = go.AddComponent<FloatingDamageText>();
        comp.label = tmp;
        comp.baseColor = tmp.color;
        comp.lifetime = isCrit ? 1.05f : 0.78f;
        comp.driftVelocity = new Vector3(Random.Range(-0.35f, 0.35f), isCrit ? 1.85f : 1.35f, Random.Range(-0.35f, 0.35f));
        comp.cachedCam = Camera.main;
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / lifetime);

        transform.position += driftVelocity * (1f - t * 0.55f) * Time.deltaTime;

        if (cachedCam == null) cachedCam = Camera.main;
        if (cachedCam != null)
        {
            Vector3 dir = transform.position - cachedCam.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(dir);
        }

        if (label != null)
        {
            float scale = t < 0.18f ? Mathf.Lerp(0.55f, 1.15f, t / 0.18f) : Mathf.Lerp(1.15f, 0.85f, (t - 0.18f) / 0.82f);
            transform.localScale = Vector3.one * scale;
            Color c = baseColor;
            c.a = t > 0.55f ? Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f) : 1f;
            label.color = c;
        }

        if (elapsed >= lifetime)
            Destroy(gameObject);
    }
}
