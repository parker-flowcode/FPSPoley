using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Controlador de atmósfera de Modo Pesadilla: tiñe suavemente el cielo (Skybox),
/// el sol, la luz ambiental, la niebla y el post-procesado URP a un tono carmesí apocalíptico
/// durante la cuenta atrás y la Ronda Final contra las Criaturas del Terror.
/// Clona el material del Skybox y el VolumeProfile en ejecución para nunca ensuciar los assets del Editor.
/// </summary>
public class NightmareAtmosphereController : MonoBehaviour
{
    public static NightmareAtmosphereController Instance { get; private set; }

    [Header("Colores del Modo Pesadilla")]
    public Color nightmareSkyTint = new Color(0.52f, 0.04f, 0.06f);
    public Color nightmareGroundColor = new Color(0.14f, 0.02f, 0.03f);
    public float nightmareAtmosphereThickness = 2.75f;
    public float nightmareSkyExposure = 0.88f;

    public Color nightmareSunColor = new Color(1.0f, 0.18f, 0.14f);
    public float nightmareSunIntensity = 1.15f;

    public Color nightmareAmbientSky = new Color(0.46f, 0.05f, 0.07f);
    public Color nightmareAmbientEquator = new Color(0.32f, 0.05f, 0.06f);
    public Color nightmareAmbientGround = new Color(0.12f, 0.02f, 0.03f);

    public Color nightmareFogColor = new Color(0.36f, 0.04f, 0.06f);
    public float nightmareFogDensity = 0.0078f;

    private bool originalsCaptured = false;
    private float currentIntensity = 0f;
    private float targetIntensity = 0f;
    private float transitionSpeed = 0.25f;

    // Respaldo de valores originales del escenario
    private Material originalSkyboxMat;
    private Material runtimeSkyboxMat;
    private Color origSkyTint = new Color(0.26f, 0.48f, 0.88f);
    private Color origGroundColor = new Color(0.24f, 0.22f, 0.20f);
    private float origAtmosphere = 1.28f;
    private float origExposure = 1.26f;

    private Light sunLight;
    private Color origSunColor = new Color(1f, 0.90f, 0.74f);
    private float origSunIntensity = 1.6f;

    private Color origAmbientSky;
    private Color origAmbientEquator;
    private Color origAmbientGround;
    private bool origFogEnabled;
    private Color origFogColor;
    private float origFogDensity;

    // Respaldo del Volume URP
    private Volume globalVolume;
    private VolumeProfile originalProfile;
    private VolumeProfile runtimeProfile;
    private Vignette vigOverride;
    private Bloom bloomOverride;
    private ColorAdjustments colorAdjOverride;
    private WhiteBalance whiteBalOverride;

    private float origVigIntensity = 0.20f;
    private Color origVigColor = Color.black;
    private float origBloomIntensity = 0.42f;
    private float origContrast = 15f;
    private float origSaturation = 18f;
    private Color origColorFilter = Color.white;
    private float origPostExposure = 0.14f;
    private float origTemperature = 10f;

    public float CurrentIntensity => currentIntensity;
    public bool IsNightmareActive => targetIntensity > 0.2f || currentIntensity > 0.2f;

    public static NightmareAtmosphereController EnsureInstance()
    {
        if (Instance != null) return Instance;

        NightmareAtmosphereController existing = FindFirstObjectByType<NightmareAtmosphereController>();
        if (existing != null)
        {
            Instance = existing;
            return Instance;
        }

        GameObject host = GameManager.Instance != null
            ? GameManager.Instance.gameObject
            : new GameObject("NightmareAtmosphereController");
        Instance = host.AddComponent<NightmareAtmosphereController>();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        CaptureOriginals();
    }

    private void CaptureOriginals()
    {
        if (originalsCaptured) return;
        originalsCaptured = true;

        // 1. Clonar material del Skybox en memoria para no modificar el asset guardado
        originalSkyboxMat = RenderSettings.skybox;
        if (originalSkyboxMat != null)
        {
            runtimeSkyboxMat = new Material(originalSkyboxMat);
            runtimeSkyboxMat.name = originalSkyboxMat.name + "_RuntimeClone";
            if (runtimeSkyboxMat.HasProperty("_SkyTint")) origSkyTint = runtimeSkyboxMat.GetColor("_SkyTint");
            if (runtimeSkyboxMat.HasProperty("_GroundColor")) origGroundColor = runtimeSkyboxMat.GetColor("_GroundColor");
            if (runtimeSkyboxMat.HasProperty("_AtmosphereThickness")) origAtmosphere = runtimeSkyboxMat.GetFloat("_AtmosphereThickness");
            if (runtimeSkyboxMat.HasProperty("_Exposure")) origExposure = runtimeSkyboxMat.GetFloat("_Exposure");
            RenderSettings.skybox = runtimeSkyboxMat;
        }

        // 2. Luz solar direccional
        sunLight = RenderSettings.sun;
        if (sunLight == null)
        {
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional)
                {
                    sunLight = l;
                    break;
                }
            }
        }
        if (sunLight != null)
        {
            origSunColor = sunLight.color;
            origSunIntensity = sunLight.intensity;
        }

        // 3. Ambiente y niebla
        origAmbientSky = RenderSettings.ambientSkyColor;
        origAmbientEquator = RenderSettings.ambientEquatorColor;
        origAmbientGround = RenderSettings.ambientGroundColor;
        origFogEnabled = RenderSettings.fog;
        origFogColor = RenderSettings.fogColor;
        origFogDensity = RenderSettings.fogDensity;

        // 4. Clonar VolumeProfile URP en ejecución
        GameObject volObj = GameObject.Find("FPSPoley_GlobalVolume");
        if (volObj != null) globalVolume = volObj.GetComponent<Volume>();
        if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();

        if (globalVolume != null && globalVolume.sharedProfile != null)
        {
            originalProfile = globalVolume.sharedProfile;
            runtimeProfile = Instantiate(originalProfile);
            globalVolume.profile = runtimeProfile;

            if (runtimeProfile.TryGet(out vigOverride))
            {
                origVigIntensity = vigOverride.intensity.value;
                origVigColor = vigOverride.color.value;
            }
            if (runtimeProfile.TryGet(out bloomOverride))
            {
                origBloomIntensity = bloomOverride.intensity.value;
            }
            if (runtimeProfile.TryGet(out colorAdjOverride))
            {
                origContrast = colorAdjOverride.contrast.value;
                origSaturation = colorAdjOverride.saturation.value;
                origColorFilter = colorAdjOverride.colorFilter.value;
                origPostExposure = colorAdjOverride.postExposure.value;
            }
            if (runtimeProfile.TryGet(out whiteBalOverride))
            {
                origTemperature = whiteBalOverride.temperature.value;
            }
        }
    }

    public void SetNightmareIntensity(float target01, float transitionSeconds = 4.5f)
    {
        CaptureOriginals();
        targetIntensity = Mathf.Clamp01(target01);
        transitionSpeed = transitionSeconds > 0.05f ? (1f / transitionSeconds) : 99f;

        SoundManager.Instance?.SetNightmareAmbience(targetIntensity > 0.25f);
    }

    void Update()
    {
        if (!originalsCaptured) return;

        bool needsUpdate = !Mathf.Approximately(currentIntensity, targetIntensity) || currentIntensity > 0.005f;
        if (!needsUpdate) return;

        currentIntensity = Mathf.MoveTowards(currentIntensity, targetIntensity, Time.unscaledDeltaTime * transitionSpeed);
        ApplyAtmosphere(currentIntensity);
    }

    private void ApplyAtmosphere(float t)
    {
        float smooth = t * t * (3f - 2f * t);
        float pulse = smooth > 0.05f ? (Mathf.Sin(Time.unscaledTime * 2.15f) * 0.045f * smooth) : 0f;

        if (runtimeSkyboxMat != null)
        {
            if (runtimeSkyboxMat.HasProperty("_SkyTint"))
                runtimeSkyboxMat.SetColor("_SkyTint", Color.Lerp(origSkyTint, nightmareSkyTint, smooth));
            if (runtimeSkyboxMat.HasProperty("_GroundColor"))
                runtimeSkyboxMat.SetColor("_GroundColor", Color.Lerp(origGroundColor, nightmareGroundColor, smooth));
            if (runtimeSkyboxMat.HasProperty("_AtmosphereThickness"))
                runtimeSkyboxMat.SetFloat("_AtmosphereThickness", Mathf.Lerp(origAtmosphere, nightmareAtmosphereThickness, smooth) + pulse * 1.8f);
            if (runtimeSkyboxMat.HasProperty("_Exposure"))
                runtimeSkyboxMat.SetFloat("_Exposure", Mathf.Lerp(origExposure, nightmareSkyExposure, smooth));
        }

        if (sunLight != null)
        {
            sunLight.color = Color.Lerp(origSunColor, nightmareSunColor, smooth);
            sunLight.intensity = Mathf.Lerp(origSunIntensity, nightmareSunIntensity, smooth);
        }

        RenderSettings.ambientSkyColor = Color.Lerp(origAmbientSky, nightmareAmbientSky, smooth);
        RenderSettings.ambientEquatorColor = Color.Lerp(origAmbientEquator, nightmareAmbientEquator, smooth);
        RenderSettings.ambientGroundColor = Color.Lerp(origAmbientGround, nightmareAmbientGround, smooth);

        RenderSettings.fog = origFogEnabled || smooth > 0.01f;
        RenderSettings.fogColor = Color.Lerp(origFogColor, nightmareFogColor, smooth);
        RenderSettings.fogDensity = Mathf.Lerp(origFogDensity, nightmareFogDensity, smooth) + pulse * 0.0012f;

        if (vigOverride != null)
        {
            vigOverride.intensity.Override(Mathf.Lerp(origVigIntensity, 0.40f, smooth) + pulse);
            vigOverride.color.Override(Color.Lerp(origVigColor, new Color(0.32f, 0.01f, 0.02f), smooth));
        }
        if (bloomOverride != null)
        {
            bloomOverride.intensity.Override(Mathf.Lerp(origBloomIntensity, 0.68f, smooth));
        }
        if (colorAdjOverride != null)
        {
            colorAdjOverride.contrast.Override(Mathf.Lerp(origContrast, 26f, smooth));
            colorAdjOverride.saturation.Override(Mathf.Lerp(origSaturation, 24f, smooth));
            colorAdjOverride.postExposure.Override(Mathf.Lerp(origPostExposure, -0.06f, smooth));
            colorAdjOverride.colorFilter.Override(Color.Lerp(origColorFilter, new Color(1.0f, 0.78f, 0.78f), smooth));
        }
        if (whiteBalOverride != null)
        {
            whiteBalOverride.temperature.Override(Mathf.Lerp(origTemperature, 28f, smooth));
        }
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (!originalsCaptured) return;

        // Restaurar completamente el escenario y destruir clones en memoria
        if (originalSkyboxMat != null)
            RenderSettings.skybox = originalSkyboxMat;
        if (runtimeSkyboxMat != null)
            Destroy(runtimeSkyboxMat);

        if (sunLight != null)
        {
            sunLight.color = origSunColor;
            sunLight.intensity = origSunIntensity;
        }

        RenderSettings.ambientSkyColor = origAmbientSky;
        RenderSettings.ambientEquatorColor = origAmbientEquator;
        RenderSettings.ambientGroundColor = origAmbientGround;
        RenderSettings.fog = origFogEnabled;
        RenderSettings.fogColor = origFogColor;
        RenderSettings.fogDensity = origFogDensity;

        if (globalVolume != null && originalProfile != null)
            globalVolume.sharedProfile = originalProfile;
        if (runtimeProfile != null)
            Destroy(runtimeProfile);
    }
}
