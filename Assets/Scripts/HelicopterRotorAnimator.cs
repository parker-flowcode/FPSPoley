using UnityEngine;

/// <summary>
/// Anima los rotores del Helicóptero de la Cima (Blade_001 principal y Blade_002 de cola)
/// y las balizas de aterrizaje del Helipuerto: giran al ralentí durante el combate y
/// aceleran a potencia de despegue cuando se desbloquea la extracción.
/// </summary>
public class HelicopterRotorAnimator : MonoBehaviour
{
    [Header("Rotores")]
    public Transform mainRotor;
    public Transform tailRotor;
    public float idleMainSpeed = 85f;
    public float readyMainSpeed = 680f;
    public float idleTailSpeed = 190f;
    public float readyTailSpeed = 1220f;
    public float spoolAcceleration = 1.6f;

    [Header("Balizas del Helipuerto (opcional)")]
    public Renderer[] cornerBeaconRenderers;
    public Light[] cornerBeaconLights;

    private SummitExtractionZone extractionZone;
    private float currentMainSpeed;
    private float currentTailSpeed;
    private bool takeoffBoost = false;
    private MaterialPropertyBlock propBlock;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    void Start()
    {
        if (mainRotor == null) mainRotor = FindChildRecursive(transform, "Blade_001");
        if (tailRotor == null) tailRotor = FindChildRecursive(transform, "Blade_002");

        extractionZone = FindFirstObjectByType<SummitExtractionZone>();
        currentMainSpeed = idleMainSpeed;
        currentTailSpeed = idleTailSpeed;
        propBlock = new MaterialPropertyBlock();
    }

    public void SetTakeoffBoost(bool boost)
    {
        takeoffBoost = boost;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        bool ready = takeoffBoost || (extractionZone != null && extractionZone.isExtractionReady);

        float targetMain = takeoffBoost ? 1380f : (ready ? readyMainSpeed : idleMainSpeed);
        float targetTail = takeoffBoost ? 2100f : (ready ? readyTailSpeed : idleTailSpeed);
        currentMainSpeed = Mathf.Lerp(currentMainSpeed, targetMain, dt * (takeoffBoost ? 4f : spoolAcceleration));
        currentTailSpeed = Mathf.Lerp(currentTailSpeed, targetTail, dt * (takeoffBoost ? 4f : spoolAcceleration));

        if (mainRotor != null)
            mainRotor.Rotate(Vector3.up, currentMainSpeed * dt, Space.Self);

        if (tailRotor != null)
            tailRotor.Rotate(Vector3.right, currentTailSpeed * dt, Space.Self);

        UpdateCornerBeacons(ready);
    }

    private void UpdateCornerBeacons(bool ready)
    {
        if ((cornerBeaconRenderers == null || cornerBeaconRenderers.Length == 0) &&
            (cornerBeaconLights == null || cornerBeaconLights.Length == 0))
            return;

        float freq = ready ? 5.5f : 1.8f;
        float pulse = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.time * freq));
        Color col = ready ? new Color(0.16f, 1f, 0.38f) : new Color(1f, 0.52f, 0.12f);

        if (cornerBeaconRenderers != null && propBlock != null)
        {
            foreach (Renderer r in cornerBeaconRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(propBlock);
                propBlock.SetColor(BaseColorId, col);
                propBlock.SetColor(EmissionColorId, col * (ready ? 3.2f : 1.8f) * pulse);
                r.SetPropertyBlock(propBlock);
            }
        }

        if (cornerBeaconLights != null)
        {
            foreach (Light l in cornerBeaconLights)
            {
                if (l == null) continue;
                l.color = col;
                l.intensity = (ready ? 4.2f : 1.8f) * pulse;
            }
        }
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindChildRecursive(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
