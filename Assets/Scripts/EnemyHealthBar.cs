using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Barra de vida flotante en espacio de mundo (Billboard) sobre la cabeza del enemigo.
/// </summary>
public class EnemyHealthBar : MonoBehaviour
{
    public Slider slider;
    public Image fillImage;
    public Vector3 worldOffset = new Vector3(0f, 2.35f, 0f);
    public bool hideWhenFull = false;

    private Transform target;
    private Camera mainCam;

    void Start()
    {
        target = transform.parent;
        mainCam = Camera.main;
    }

    public void UpdateHealth(float current, float max)
    {
        if (slider != null)
        {
            slider.maxValue = max;
            slider.value = current;
        }

        if (fillImage != null && max > 0f)
        {
            float ratio = Mathf.Clamp01(current / max);
            fillImage.color = ratio > 0.5f
                ? Color.Lerp(Color.yellow, Color.green, (ratio - 0.5f) * 2f)
                : Color.Lerp(Color.red, Color.yellow, ratio * 2f);
        }

        if (hideWhenFull && slider != null)
        {
            slider.gameObject.SetActive(current < max);
        }
    }

    void LateUpdate()
    {
        if (mainCam == null)
            mainCam = Camera.main;

        if (target != null)
            transform.position = target.position + worldOffset;

        if (mainCam != null)
        {
            Vector3 dir = transform.position - mainCam.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(dir);
        }
    }
}
