using System;
using UnityEngine;

/// <summary>
/// Gestor de audio táctico 100% autónomo con síntesis DSP en PCM 44.1 kHz:
/// - 5 disparos únicos por arma (M1911, Uzi, Bennelli M4, AK74, M107) + disparos SWAT 3D.
/// - Recarga, cargador vacío, cambio de arma, zoom óptico, granada (lanzar, rebote, explosión 3D).
/// - Hitmarker y baja confirmada, impacto de bala, daño al jugador, pasos/salto/aterrizaje.
/// - Monedas, Refugio, Armería, Botiquín, Suministros, Oleadas, Victoria, Game Over, UI y viento ambiental.
/// - Control de Volumen Maestro guardado en PlayerPrefs y pool de emisores 3D sin basura en escena.
/// </summary>
public class SoundManager : MonoBehaviour
{
    public const string MasterVolumePrefKey = "FPSPoley_MasterVolume";
    private const int SampleRate = 44100;
    private const int SpatialPoolSize = 14;

    public static SoundManager Instance { get; private set; }

    [Header("Volumen")]
    [Range(0f, 1f)] public float masterVolume = 0.85f;
    [Range(0f, 0.3f)] public float ambientWindVolume = 0.08f;

    private AudioSource sfx2DSource;
    private AudioSource uiSource;
    private AudioSource ambientSource;
    private AudioSource[] spatialPool;
    private int spatialPoolCursor = 0;

    // Clips sintetizados una sola vez al arrancar
    private AudioClip shotPistol;
    private AudioClip shotSmg;
    private AudioClip shotShotgun;
    private AudioClip shotRifle;
    private AudioClip shotSniper;
    private AudioClip shotEnemy;
    private AudioClip reloadStart;
    private AudioClip reloadEnd;
    private AudioClip emptyClick;
    private AudioClip weaponSwitch;
    private AudioClip scopeToggle;
    private AudioClip grenadeThrow;
    private AudioClip grenadeBounce;
    private AudioClip explosionClip;
    private AudioClip hitmarkerClip;
    private AudioClip killConfirmClip;
    private AudioClip bulletImpactClip;
    private AudioClip playerHurtClip;
    private AudioClip playerRespawnClip;
    private AudioClip footstepA;
    private AudioClip footstepB;
    private AudioClip jumpClip;
    private AudioClip landClip;
    private AudioClip coinPickupClip;
    private AudioClip depositClip;
    private AudioClip buyWeaponClip;
    private AudioClip medkitClip;
    private AudioClip supplyClip;
    private AudioClip waveStartClip;
    private AudioClip extractionReadyClip;
    private AudioClip victoryClip;
    private AudioClip gameOverClip;
    private AudioClip uiClickClip;
    private AudioClip valleyWindLoop;

    private bool footstepToggle = false;

    public float MasterVolume => masterVolume;

    public static SoundManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        SoundManager existing = FindFirstObjectByType<SoundManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject host = GameManager.Instance != null ? GameManager.Instance.gameObject : new GameObject("SoundManager");
        Instance = host.AddComponent<SoundManager>();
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

        masterVolume = PlayerPrefs.GetFloat(MasterVolumePrefKey, masterVolume);
        EnsureAudioListener();
        SetupAudioSources();
        SynthesizeAllClips();
        ApplyMasterVolume();

        if (ambientSource != null && valleyWindLoop != null)
        {
            ambientSource.clip = valleyWindLoop;
            ambientSource.Play();
        }
    }

    void Update()
    {
        if (ambientSource == null) return;

        bool gameplay = GameManager.Instance == null || GameManager.Instance.IsGameplayActive;
        float targetVol = (gameplay ? ambientWindVolume : ambientWindVolume * 0.35f) * masterVolume;
        ambientSource.volume = Mathf.Lerp(ambientSource.volume, targetVol, Time.unscaledDeltaTime * 4f);
    }

    public void SetMasterVolume(float volume)
    {
        masterVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(MasterVolumePrefKey, masterVolume);
        PlayerPrefs.Save();
        ApplyMasterVolume();
    }

    private void ApplyMasterVolume()
    {
        AudioListener.volume = masterVolume;
    }

    private void EnsureAudioListener()
    {
        AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
        if (listeners.Length == 0)
        {
            Camera cam = Camera.main;
            if (cam != null)
                cam.gameObject.AddComponent<AudioListener>();
            else
                gameObject.AddComponent<AudioListener>();
        }
        else if (listeners.Length > 1)
        {
            // Evitar advertencia de múltiples AudioListener activos
            Camera mainCam = Camera.main;
            AudioListener keep = mainCam != null ? mainCam.GetComponent<AudioListener>() : listeners[0];
            if (keep == null) keep = listeners[0];
            foreach (AudioListener l in listeners)
            {
                if (l != keep) l.enabled = false;
            }
        }
    }

    private void SetupAudioSources()
    {
        sfx2DSource = CreateChildSource("SFX_2D", spatial: false);
        uiSource = CreateChildSource("UI_2D", spatial: false);
        uiSource.ignoreListenerPause = true;

        ambientSource = CreateChildSource("Ambient_Wind", spatial: false);
        ambientSource.loop = true;
        ambientSource.volume = 0f;

        spatialPool = new AudioSource[SpatialPoolSize];
        for (int i = 0; i < SpatialPoolSize; i++)
        {
            AudioSource src = CreateChildSource($"SFX_3D_{i}", spatial: true);
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 4.5f;
            src.maxDistance = 72f;
            src.dopplerLevel = 0.25f;
            spatialPool[i] = src;
        }
    }

    private AudioSource CreateChildSource(string childName, bool spatial)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = spatial ? 1f : 0f;
        return src;
    }

    private void Play2D(AudioClip clip, float volume = 0.8f, float pitchMin = 0.96f, float pitchMax = 1.04f)
    {
        if (clip == null || sfx2DSource == null) return;
        sfx2DSource.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
        sfx2DSource.PlayOneShot(clip, volume);
    }

    private void PlayUI(AudioClip clip, float volume = 0.7f, float pitch = 1f)
    {
        if (clip == null || uiSource == null) return;
        uiSource.pitch = pitch;
        uiSource.PlayOneShot(clip, volume);
    }

    private void Play3D(AudioClip clip, Vector3 position, float volume = 0.85f, float pitchMin = 0.94f, float pitchMax = 1.06f, float maxDist = 72f)
    {
        if (clip == null || spatialPool == null || spatialPool.Length == 0) return;
        AudioSource src = spatialPool[spatialPoolCursor];
        spatialPoolCursor = (spatialPoolCursor + 1) % spatialPool.Length;

        src.transform.position = position;
        src.maxDistance = maxDist;
        src.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
        src.PlayOneShot(clip, volume);
    }

    // ---- API Pública por evento de juego ----

    public void PlayWeaponShot(string weaponName)
    {
        string key = (weaponName ?? "").ToLowerInvariant();
        if (key.Contains("m107") || key.Contains("sniper") || key.Contains("franco"))
            Play2D(shotSniper, 0.92f, 0.97f, 1.02f);
        else if (key.Contains("bennelli") || key.Contains("m4") || key.Contains("escopeta") || key.Contains("shotgun"))
            Play2D(shotShotgun, 0.90f, 0.95f, 1.04f);
        else if (key.Contains("ak") || key.Contains("rifle") || key.Contains("fusil"))
            Play2D(shotRifle, 0.78f, 0.95f, 1.05f);
        else if (key.Contains("uzi") || key.Contains("smg"))
            Play2D(shotSmg, 0.65f, 0.94f, 1.07f);
        else
            Play2D(shotPistol, 0.76f, 0.95f, 1.05f);
    }

    public void PlayEnemyShot(Vector3 position, bool isSniper = false)
    {
        if (isSniper)
            Play3D(shotSniper, position, 0.75f, 0.92f, 1.02f, 95f);
        else
            Play3D(shotEnemy, position, 0.65f, 0.90f, 1.10f, 65f);
    }

    public void PlayReloadStart() => Play2D(reloadStart, 0.62f, 0.96f, 1.04f);
    public void PlayReloadEnd() => Play2D(reloadEnd, 0.68f, 0.97f, 1.03f);
    public void PlayEmptyClick() => Play2D(emptyClick, 0.65f, 0.96f, 1.04f);
    public void PlayWeaponSwitch() => Play2D(weaponSwitch, 0.55f, 0.95f, 1.06f);
    public void PlayScopeToggle(bool entering) => Play2D(scopeToggle, 0.48f, entering ? 1.04f : 0.88f, entering ? 1.08f : 0.92f);

    public void PlayGrenadeThrow() => Play2D(grenadeThrow, 0.72f, 0.95f, 1.05f);
    public void PlayGrenadeBounce(Vector3 pos, float impactSpeed)
    {
        float vol = Mathf.Clamp01((impactSpeed - 1.2f) / 10f) * 0.55f;
        if (vol > 0.06f)
            Play3D(grenadeBounce, pos, vol, 0.88f, 1.15f, 32f);
    }

    public void PlayExplosion(Vector3 pos) => Play3D(explosionClip, pos, 1.0f, 0.94f, 1.04f, 110f);

    public void PlayHitmarker(bool isKill)
    {
        if (isKill)
            PlayUI(killConfirmClip, 0.72f, UnityEngine.Random.Range(0.98f, 1.03f));
        else
            PlayUI(hitmarkerClip, 0.58f, UnityEngine.Random.Range(0.95f, 1.06f));
    }

    public void PlayBulletImpact(Vector3 pos) => Play3D(bulletImpactClip, pos, 0.42f, 0.85f, 1.20f, 36f);
    public void PlayPlayerHurt() => Play2D(playerHurtClip, 0.78f, 0.94f, 1.05f);
    public void PlayPlayerRespawn() => Play2D(playerRespawnClip, 0.68f, 1.0f, 1.0f);

    public void PlayFootstep(bool sprinting, bool crouching)
    {
        footstepToggle = !footstepToggle;
        AudioClip clip = footstepToggle ? footstepA : footstepB;
        float vol = crouching ? 0.14f : (sprinting ? 0.34f : 0.24f);
        float pitchBase = sprinting ? 1.08f : (crouching ? 0.88f : 1.0f);
        Play2D(clip, vol, pitchBase - 0.08f, pitchBase + 0.08f);
    }

    public void PlayJump() => Play2D(jumpClip, 0.34f, 0.95f, 1.05f);
    public void PlayLand(float fallSpeed)
    {
        float vol = Mathf.Clamp(fallSpeed / 16f, 0.20f, 0.58f);
        Play2D(landClip, vol, 0.90f, 1.06f);
    }

    public void PlayCoinPickup() => Play2D(coinPickupClip, 0.56f, 0.94f, 1.08f);
    public void PlayDepositCoins() => Play2D(depositClip, 0.72f, 0.98f, 1.03f);
    public void PlayBuyWeapon() => Play2D(buyWeaponClip, 0.76f, 1.0f, 1.0f);
    public void PlayMedkit() => Play2D(medkitClip, 0.68f, 1.0f, 1.0f);
    public void PlaySupplyPickup() => Play2D(supplyClip, 0.66f, 0.97f, 1.03f);

    public void PlayWaveStart() => PlayUI(waveStartClip, 0.68f, 1.0f);
    public void PlayExtractionReady() => PlayUI(extractionReadyClip, 0.78f, 1.0f);
    public void PlayVictory() => PlayUI(victoryClip, 0.82f, 1.0f);
    public void PlayGameOver() => PlayUI(gameOverClip, 0.78f, 1.0f);
    public void PlayUIClick(float pitch = 1f) => PlayUI(uiClickClip, 0.42f, pitch);

    // ---- Motor de síntesis DSP (44.1 kHz, limpio, sin clipping ni dependencias externas) ----

    private void SynthesizeAllClips()
    {
        shotPistol = BuildGunshot("Shot_Pistol", 0.19f, 240f, 58f, 0.055f, 0.065f, 2600f, 1.8f, 101);
        shotSmg = BuildGunshot("Shot_SMG", 0.13f, 330f, 95f, 0.038f, 0.045f, 3400f, 1.7f, 102);
        shotShotgun = BuildGunshot("Shot_Shotgun", 0.38f, 145f, 34f, 0.12f, 0.15f, 1450f, 2.4f, 103, addEcho: false, extraPumpClick: true);
        shotRifle = BuildGunshot("Shot_Rifle", 0.24f, 210f, 52f, 0.07f, 0.085f, 2400f, 2.1f, 104);
        shotSniper = BuildGunshot("Shot_Sniper", 0.62f, 120f, 28f, 0.14f, 0.18f, 2100f, 2.6f, 105, addEcho: true);
        shotEnemy = BuildGunshot("Shot_Enemy", 0.20f, 230f, 68f, 0.055f, 0.075f, 2100f, 1.9f, 106);

        reloadStart = BuildReloadStart();
        reloadEnd = BuildReloadEnd();
        emptyClick = BuildMetalClick("EmptyClick", 0.038f, 2250f, 3400f, 201);
        weaponSwitch = BuildWeaponSwitch();
        scopeToggle = BuildMetalClick("ScopeToggle", 0.055f, 1450f, 2600f, 202);

        grenadeThrow = BuildGrenadeThrow();
        grenadeBounce = BuildMetalClick("GrenadeBounce", 0.085f, 1720f, 2940f, 203);
        explosionClip = BuildExplosion();

        hitmarkerClip = BuildHitmarker(isKill: false);
        killConfirmClip = BuildHitmarker(isKill: true);
        bulletImpactClip = BuildBulletImpact();
        playerHurtClip = BuildPlayerHurt();
        playerRespawnClip = BuildRespawnSweep();

        footstepA = BuildFootstep("Footstep_A", 92f, 820f, 301);
        footstepB = BuildFootstep("Footstep_B", 104f, 960f, 302);
        jumpClip = BuildJump();
        landClip = BuildLand();

        coinPickupClip = BuildCoinPickup();
        depositClip = BuildDepositCoins();
        buyWeaponClip = BuildBuyWeapon();
        medkitClip = BuildMedkit();
        supplyClip = BuildSupplyPickup();

        waveStartClip = BuildWaveHorn();
        extractionReadyClip = BuildExtractionBeacon();
        victoryClip = BuildVictoryFanfare();
        gameOverClip = BuildGameOverChord();
        uiClickClip = BuildUIClick();
        valleyWindLoop = BuildValleyWindLoop(4.0f);
    }

    private static AudioClip CreateClip(string name, float[] samples)
    {
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static float SoftClip(float x)
    {
        return (float)Math.Tanh(x);
    }

    private static AudioClip BuildGunshot(
        string name, float duration, float fStart, float fEnd, float bodyDecay, float noiseDecay,
        float noiseCutoffHz, float drive, int seed, bool addEcho = false, bool extraPumpClick = false)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(seed);

        float lpAlpha = 1f - Mathf.Exp(-2f * Mathf.PI * noiseCutoffHz / SampleRate);
        float lp = 0f;
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += lpAlpha * (n - lp);

            // Transitorio inicial (crack supersónico 0..6ms)
            float snapEnv = Mathf.Exp(-t / 0.0055f);
            float snap = n * snapEnv * 1.15f;

            // Cuerpo grave con barrido de frecuencia
            float freq = fEnd + (fStart - fEnd) * Mathf.Exp(-t / 0.024f);
            phase += 2f * Mathf.PI * freq / SampleRate;
            float bodyEnv = Mathf.Exp(-t / bodyDecay);
            float body = Mathf.Sin(phase) * bodyEnv * 0.95f;

            // Ruido de pólvora filtrado
            float blastEnv = Mathf.Exp(-t / noiseDecay);
            float blast = lp * blastEnv * 1.35f;

            float sample = SoftClip((snap + body + blast) * drive) * 0.92f;

            if (extraPumpClick && t > 0.20f && t < 0.34f)
            {
                float ct = t - 0.20f;
                float c1 = Mathf.Exp(-ct / 0.012f) * Mathf.Sin(2f * Mathf.PI * 1280f * ct) * 0.22f;
                float c2 = ct > 0.065f ? Mathf.Exp(-(ct - 0.065f) / 0.014f) * Mathf.Sin(2f * Mathf.PI * 1650f * (ct - 0.065f)) * 0.25f : 0f;
                sample += c1 + c2;
            }

            buf[i] = sample;
        }

        // Eco seco de valle montañoso para el francotirador M107
        if (addEcho)
        {
            int d1 = Mathf.RoundToInt(0.155f * SampleRate);
            int d2 = Mathf.RoundToInt(0.305f * SampleRate);
            float echoLp = 0f;
            float eAlpha = 1f - Mathf.Exp(-2f * Mathf.PI * 950f / SampleRate);
            for (int i = d1; i < len; i++)
            {
                float src = buf[i - d1] * 0.34f + (i >= d2 ? buf[i - d2] * 0.18f : 0f);
                echoLp += eAlpha * (src - echoLp);
                buf[i] = SoftClip(buf[i] + echoLp);
            }
        }

        FadeTail(buf, 0.015f);
        return CreateClip(name, buf);
    }

    private static AudioClip BuildExplosion()
    {
        float duration = 1.25f;
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(404);

        float lpSub = 0f;
        float lpMid = 0f;
        float aSub = 1f - Mathf.Exp(-2f * Mathf.PI * 160f / SampleRate);
        float aMid = 1f - Mathf.Exp(-2f * Mathf.PI * 820f / SampleRate);
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lpSub += aSub * (n - lpSub);
            lpMid += aMid * (n - lpMid);

            float freq = 22f + 68f * Mathf.Exp(-t / 0.11f);
            phase += 2f * Mathf.PI * freq / SampleRate;
            float sub = Mathf.Sin(phase) * Mathf.Exp(-t / 0.26f) * 1.15f;

            float crack = n * Mathf.Exp(-t / 0.012f) * 1.1f;
            float rumble = lpSub * Mathf.Exp(-t / 0.42f) * 2.6f;
            float blast = lpMid * Mathf.Exp(-t / 0.24f) * 1.4f;

            // Pequeña metralla/escombros tras el estallido
            float debris = t > 0.12f ? n * Mathf.Exp(-(t - 0.12f) / 0.35f) * 0.18f * (0.5f + 0.5f * Mathf.Sin(t * 73f)) : 0f;

            buf[i] = SoftClip((sub + crack + rumble + blast + debris) * 1.35f) * 0.96f;
        }

        FadeTail(buf, 0.08f);
        return CreateClip("Explosion_RGD5", buf);
    }

    private static AudioClip BuildReloadStart()
    {
        int len = Mathf.CeilToInt(0.24f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(210);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1900f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);

            // Clic liberación de cargador + deslizamiento metálico
            float click = Mathf.Sin(2f * Mathf.PI * 1550f * t) * Mathf.Exp(-t / 0.011f) * 0.55f;
            float slide = t > 0.04f ? lp * Mathf.Exp(-(t - 0.04f) / 0.055f) * 0.45f : 0f;
            buf[i] = SoftClip(click + slide);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("Reload_Start", buf);
    }

    private static AudioClip BuildReloadEnd()
    {
        int len = Mathf.CeilToInt(0.32f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(211);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 2400f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);

            // 1. Inserción de cargador (t=0)
            float magIn = (Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.45f + lp * 0.4f) * Mathf.Exp(-t / 0.025f);
            // 2. Cerrojo atrás (t=0.11s)
            float bolt1 = t > 0.11f ? (Mathf.Sin(2f * Mathf.PI * 1680f * (t - 0.11f)) * 0.5f + lp * 0.55f) * Mathf.Exp(-(t - 0.11f) / 0.018f) : 0f;
            // 3. Cerrojo adelante (t=0.19s)
            float bolt2 = t > 0.19f ? (Mathf.Sin(2f * Mathf.PI * 2150f * (t - 0.19f)) * 0.55f + lp * 0.5f) * Mathf.Exp(-(t - 0.19f) / 0.022f) : 0f;

            buf[i] = SoftClip((magIn + bolt1 + bolt2) * 1.1f);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("Reload_End", buf);
    }

    private static AudioClip BuildMetalClick(string name, float duration, float f1, float f2, int seed)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(seed);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float env = Mathf.Exp(-t / (duration * 0.24f));
            float tone = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.35f;
            buf[i] = SoftClip((tone + n * 0.25f) * env);
        }
        FadeTail(buf, 0.008f);
        return CreateClip(name, buf);
    }

    private static AudioClip BuildWeaponSwitch()
    {
        int len = Mathf.CeilToInt(0.15f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(215);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1200f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float rustle = lp * Mathf.Sin(Mathf.PI * t / 0.15f) * 0.45f;
            float latch = t > 0.075f ? Mathf.Sin(2f * Mathf.PI * 1450f * (t - 0.075f)) * Mathf.Exp(-(t - 0.075f) / 0.015f) * 0.4f : 0f;
            buf[i] = SoftClip(rustle + latch);
        }
        FadeTail(buf, 0.015f);
        return CreateClip("WeaponSwitch", buf);
    }

    private static AudioClip BuildGrenadeThrow()
    {
        int len = Mathf.CeilToInt(0.22f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(220);
        float lp = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float cutoff = Mathf.Lerp(900f, 260f, t / 0.22f);
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SampleRate);
            lp += a * (n - lp);

            float pin = Mathf.Sin(2f * Mathf.PI * 2800f * t) * Mathf.Exp(-t / 0.012f) * 0.35f;
            float whoosh = lp * Mathf.Sin(Mathf.PI * t / 0.22f) * 0.85f;
            buf[i] = SoftClip(pin + whoosh);
        }
        return CreateClip("GrenadeThrow", buf);
    }

    private static AudioClip BuildHitmarker(bool isKill)
    {
        float dur = isKill ? 0.16f : 0.055f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(isKill ? 231 : 230);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float tick = (Mathf.Sin(2f * Mathf.PI * 1750f * t) * 0.6f + n * 0.35f) * Mathf.Exp(-t / 0.009f);
            float bonus = 0f;
            if (isKill)
            {
                float f = t < 0.055f ? 980f : 1480f;
                bonus = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t / 0.055f) * 0.55f;
            }
            buf[i] = SoftClip((tick + bonus) * 1.15f);
        }
        FadeTail(buf, 0.01f);
        return CreateClip(isKill ? "KillConfirm" : "Hitmarker", buf);
    }

    private static AudioClip BuildBulletImpact()
    {
        int len = Mathf.CeilToInt(0.095f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(240);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1800f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float thud = Mathf.Sin(2f * Mathf.PI * (340f - 220f * t * 8f) * t) * Mathf.Exp(-t / 0.018f) * 0.45f;
            buf[i] = SoftClip(lp * Mathf.Exp(-t / 0.024f) * 1.1f + thud);
        }
        return CreateClip("BulletImpact", buf);
    }

    private static AudioClip BuildPlayerHurt()
    {
        int len = Mathf.CeilToInt(0.20f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(250);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 420f / SampleRate);
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float f = 135f * Mathf.Exp(-t / 0.06f) + 38f;
            phase += 2f * Mathf.PI * f / SampleRate;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t / 0.075f) * 0.95f;
            buf[i] = SoftClip((thump + lp * Mathf.Exp(-t / 0.055f) * 0.8f) * 1.25f);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("PlayerHurt", buf);
    }

    private static AudioClip BuildRespawnSweep()
    {
        int len = Mathf.CeilToInt(0.36f * SampleRate);
        float[] buf = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / 0.36f;
            float f = Mathf.Lerp(260f, 620f, k);
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Sin(Mathf.PI * k) * 0.55f;
            buf[i] = Mathf.Sin(phase) * env + Mathf.Sin(phase * 1.5f) * env * 0.25f;
        }
        return CreateClip("PlayerRespawn", buf);
    }

    private static AudioClip BuildFootstep(string name, float thudFreq, float gravelCut, int seed)
    {
        int len = Mathf.CeilToInt(0.09f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(seed);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * gravelCut / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float env = Mathf.Exp(-t / 0.022f) * Mathf.Clamp01(t / 0.004f);
            float thud = Mathf.Sin(2f * Mathf.PI * thudFreq * t) * Mathf.Exp(-t / 0.026f) * 0.55f;
            buf[i] = SoftClip((lp * 1.25f + thud) * env);
        }
        return CreateClip(name, buf);
    }

    private static AudioClip BuildJump()
    {
        int len = Mathf.CeilToInt(0.11f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(305);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 520f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float env = Mathf.Sin(Mathf.PI * t / 0.11f);
            float push = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 175f, t / 0.11f) * t) * 0.4f;
            buf[i] = SoftClip((lp * 0.7f + push) * env);
        }
        return CreateClip("Jump", buf);
    }

    private static AudioClip BuildLand()
    {
        int len = Mathf.CeilToInt(0.14f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(306);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 460f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float thud = Mathf.Sin(2f * Mathf.PI * 76f * t) * Mathf.Exp(-t / 0.038f) * 0.9f;
            buf[i] = SoftClip(thud + lp * Mathf.Exp(-t / 0.032f) * 0.9f);
        }
        return CreateClip("Land", buf);
    }

    private static AudioClip BuildCoinPickup()
    {
        int len = Mathf.CeilToInt(0.24f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n1 = Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * Mathf.Exp(-t / 0.065f) * 0.55f;
            float n2 = t > 0.055f ? Mathf.Sin(2f * Mathf.PI * 1760f * (t - 0.055f)) * Mathf.Exp(-(t - 0.055f) / 0.085f) * 0.55f : 0f;
            float shimmer = t > 0.055f ? Mathf.Sin(2f * Mathf.PI * 3520f * (t - 0.055f)) * Mathf.Exp(-(t - 0.055f) / 0.045f) * 0.16f : 0f;
            buf[i] = SoftClip(n1 + n2 + shimmer);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("CoinPickup", buf);
    }

    private static AudioClip BuildDepositCoins()
    {
        int len = Mathf.CeilToInt(0.42f * SampleRate);
        float[] buf = new float[len];
        float[] times = { 0.0f, 0.07f, 0.14f, 0.21f };
        float[] freqs = { 1046.5f, 1318.5f, 1568f, 2093f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float s = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t / 0.035f) * 0.35f;
            for (int k = 0; k < times.Length; k++)
            {
                if (t >= times[k])
                {
                    float dt = t - times[k];
                    s += Mathf.Sin(2f * Mathf.PI * freqs[k] * dt) * Mathf.Exp(-dt / 0.085f) * 0.32f;
                }
            }
            buf[i] = SoftClip(s);
        }
        FadeTail(buf, 0.03f);
        return CreateClip("DepositCoins", buf);
    }

    private static AudioClip BuildBuyWeapon()
    {
        int len = Mathf.CeilToInt(0.36f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float chord = (Mathf.Sin(2f * Mathf.PI * 523.25f * t) + Mathf.Sin(2f * Mathf.PI * 659.25f * t) + Mathf.Sin(2f * Mathf.PI * 783.99f * t))
                * Mathf.Exp(-t / 0.13f) * 0.22f;
            float rack = t > 0.10f ? Mathf.Sin(2f * Mathf.PI * 1850f * (t - 0.10f)) * Mathf.Exp(-(t - 0.10f) / 0.016f) * 0.45f : 0f;
            buf[i] = SoftClip(chord + rack);
        }
        FadeTail(buf, 0.025f);
        return CreateClip("BuyWeapon", buf);
    }

    private static AudioClip BuildMedkit()
    {
        int len = Mathf.CeilToInt(0.34f * SampleRate);
        float[] buf = new float[len];
        float[] freqs = { 523.25f, 659.25f, 783.99f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float s = 0f;
            for (int k = 0; k < freqs.Length; k++)
            {
                float start = k * 0.075f;
                if (t >= start)
                {
                    float dt = t - start;
                    s += Mathf.Sin(2f * Mathf.PI * freqs[k] * dt) * Mathf.Exp(-dt / 0.11f) * 0.32f;
                }
            }
            buf[i] = SoftClip(s);
        }
        FadeTail(buf, 0.03f);
        return CreateClip("Medkit", buf);
    }

    private static AudioClip BuildSupplyPickup()
    {
        int len = Mathf.CeilToInt(0.28f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float latch = Mathf.Sin(2f * Mathf.PI * 310f * t) * Mathf.Exp(-t / 0.03f) * 0.45f;
            float clink1 = t > 0.06f ? Mathf.Sin(2f * Mathf.PI * 1420f * (t - 0.06f)) * Mathf.Exp(-(t - 0.06f) / 0.025f) * 0.4f : 0f;
            float clink2 = t > 0.13f ? Mathf.Sin(2f * Mathf.PI * 1880f * (t - 0.13f)) * Mathf.Exp(-(t - 0.13f) / 0.035f) * 0.38f : 0f;
            buf[i] = SoftClip(latch + clink1 + clink2);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("SupplyPickup", buf);
    }

    private static AudioClip BuildWaveHorn()
    {
        int len = Mathf.CeilToInt(0.68f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float env = Mathf.Clamp01(t / 0.06f) * Mathf.Exp(-Mathf.Max(0f, t - 0.22f) / 0.22f);
            float baseTone = Mathf.Sin(2f * Mathf.PI * 174.6f * t) * 0.55f +
                             Mathf.Sin(2f * Mathf.PI * 261.6f * t) * 0.35f +
                             Mathf.Sin(2f * Mathf.PI * 349.2f * t) * 0.18f;
            buf[i] = SoftClip(baseTone * env * 1.15f) * 0.82f;
        }
        FadeTail(buf, 0.05f);
        return CreateClip("WaveStart", buf);
    }

    private static AudioClip BuildExtractionBeacon()
    {
        int len = Mathf.CeilToInt(0.62f * SampleRate);
        float[] buf = new float[len];
        float[] freqs = { 523.25f, 659.25f, 1046.5f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float s = 0f;
            for (int k = 0; k < freqs.Length; k++)
            {
                float start = k * 0.12f;
                if (t >= start)
                {
                    float dt = t - start;
                    s += Mathf.Sin(2f * Mathf.PI * freqs[k] * dt) * Mathf.Exp(-dt / 0.18f) * 0.35f;
                }
            }
            buf[i] = SoftClip(s);
        }
        FadeTail(buf, 0.04f);
        return CreateClip("ExtractionReady", buf);
    }

    private static AudioClip BuildVictoryFanfare()
    {
        int len = Mathf.CeilToInt(1.35f * SampleRate);
        float[] buf = new float[len];
        float[] times = { 0.0f, 0.16f, 0.32f, 0.52f };
        float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float s = 0f;
            for (int k = 0; k < freqs.Length; k++)
            {
                if (t >= times[k])
                {
                    float dt = t - times[k];
                    float dec = k == 3 ? 0.45f : 0.22f;
                    float env = Mathf.Clamp01(dt / 0.015f) * Mathf.Exp(-dt / dec);
                    s += (Mathf.Sin(2f * Mathf.PI * freqs[k] * dt) * 0.65f +
                          Mathf.Sin(2f * Mathf.PI * freqs[k] * 0.5f * dt) * 0.30f) * env * 0.34f;
                }
            }
            buf[i] = SoftClip(s * 1.1f);
        }
        FadeTail(buf, 0.08f);
        return CreateClip("VictoryFanfare", buf);
    }

    private static AudioClip BuildGameOverChord()
    {
        int len = Mathf.CeilToInt(1.15f * SampleRate);
        float[] buf = new float[len];
        float[] times = { 0.0f, 0.24f, 0.50f };
        float[] freqs = { 261.63f, 220.0f, 164.81f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float s = 0f;
            for (int k = 0; k < freqs.Length; k++)
            {
                if (t >= times[k])
                {
                    float dt = t - times[k];
                    float env = Mathf.Clamp01(dt / 0.02f) * Mathf.Exp(-dt / 0.36f);
                    s += (Mathf.Sin(2f * Mathf.PI * freqs[k] * dt) * 0.7f +
                          Mathf.Sin(2f * Mathf.PI * freqs[k] * 1.5f * dt) * 0.2f) * env * 0.38f;
                }
            }
            buf[i] = SoftClip(s);
        }
        FadeTail(buf, 0.08f);
        return CreateClip("GameOverChord", buf);
    }

    private static AudioClip BuildUIClick()
    {
        int len = Mathf.CeilToInt(0.032f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float env = Mathf.Exp(-t / 0.007f);
            buf[i] = (Mathf.Sin(2f * Mathf.PI * 1050f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * 2100f * t) * 0.25f) * env;
        }
        return CreateClip("UIClick", buf);
    }

    private static AudioClip BuildValleyWindLoop(float duration)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] raw = new float[len];
        System.Random rng = new System.Random(909);

        float lp1 = 0f, lp2 = 0f;
        float a1 = 1f - Mathf.Exp(-2f * Mathf.PI * 260f / SampleRate);
        float a2 = 1f - Mathf.Exp(-2f * Mathf.PI * 140f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += a1 * (n - lp1);
            lp2 += a2 * (lp1 - lp2);
            float gust = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (t / duration) * 2f);
            raw[i] = lp2 * 2.8f * gust;
        }

        // Crossfade suave entre el final y el principio para loop 100% sin saltos
        int fadeSamples = Mathf.RoundToInt(0.25f * SampleRate);
        for (int i = 0; i < fadeSamples; i++)
        {
            float k = (float)i / fadeSamples;
            int tailIdx = len - fadeSamples + i;
            raw[tailIdx] = Mathf.Lerp(raw[tailIdx], raw[i], k);
        }

        return CreateClip("ValleyWindLoop", raw);
    }

    private static void FadeTail(float[] buf, float fadeSeconds)
    {
        int fadeSamples = Mathf.Min(buf.Length, Mathf.RoundToInt(fadeSeconds * SampleRate));
        int start = buf.Length - fadeSamples;
        for (int i = 0; i < fadeSamples; i++)
        {
            float k = 1f - (float)i / fadeSamples;
            buf[start + i] *= k;
        }
    }
}
