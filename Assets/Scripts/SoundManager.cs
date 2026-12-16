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
    private AudioSource nightmareAmbientSource;
    private AudioSource helicopterSource;
    private AudioSource[] spatialPool;
    private int spatialPoolCursor = 0;
    private bool nightmareAudioActive = false;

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
    private AudioClip headshotHitClip;
    private AudioClip headshotKillClip;
    private AudioClip bulletImpactClip;
    private AudioClip playerHurtClip;
    private AudioClip playerDeathClip;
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
    private AudioClip c4PlantClip;
    private AudioClip c4BeepClip;
    private AudioClip objectiveCompleteClip;
    private AudioClip helicopterRotorLoop;
    private AudioClip fleshImpactClip;
    private AudioClip bulletWhizClip;
    private AudioClip soldierPainA;
    private AudioClip soldierPainB;
    private AudioClip soldierDeathA;
    private AudioClip soldierDeathB;
    private AudioClip soldierAlertClip;
    private AudioClip monsterRoarClip;
    private AudioClip monsterGrowlClip;
    private AudioClip monsterAttackClip;
    private AudioClip monsterPainClip;
    private AudioClip monsterDeathClip;
    private AudioClip nightmareTickClip;
    private AudioClip nightmareSirenClip;
    private AudioClip nightmareDroneLoop;
    private AudioClip knifeSlashClip;
    private AudioClip knifeHitClip;
    private AudioClip bandageWrapClip;
    private AudioClip heartbeatClip;
    private AudioClip monsterEmergeClip;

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
        float windTarget = (gameplay ? ambientWindVolume : ambientWindVolume * 0.35f) * (nightmareAudioActive ? 0.25f : 1f) * masterVolume;
        ambientSource.volume = Mathf.Lerp(ambientSource.volume, windTarget, Time.unscaledDeltaTime * 4f);

        if (nightmareAmbientSource != null)
        {
            float nmTarget = nightmareAudioActive ? (gameplay ? 0.20f : 0.07f) * masterVolume : 0f;
            nightmareAmbientSource.volume = Mathf.Lerp(nightmareAmbientSource.volume, nmTarget, Time.unscaledDeltaTime * 2.2f);
        }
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

        nightmareAmbientSource = CreateChildSource("Ambient_Nightmare", spatial: false);
        nightmareAmbientSource.loop = true;
        nightmareAmbientSource.volume = 0f;

        helicopterSource = CreateChildSource("Helicopter_Takeoff", spatial: false);
        helicopterSource.loop = true;
        helicopterSource.volume = 0f;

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

        AudioSource src = null;
        for (int i = 0; i < spatialPool.Length; i++)
        {
            int idx = (spatialPoolCursor + i) % spatialPool.Length;
            AudioSource candidate = spatialPool[idx];
            if (candidate != null && !candidate.isPlaying)
            {
                src = candidate;
                spatialPoolCursor = (idx + 1) % spatialPool.Length;
                break;
            }
        }

        if (src == null)
        {
            src = spatialPool[spatialPoolCursor];
            spatialPoolCursor = (spatialPoolCursor + 1) % spatialPool.Length;
        }
        if (src == null) return;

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

    public void PlayHeadshotHit() => PlayUI(headshotHitClip, 0.78f, UnityEngine.Random.Range(0.98f, 1.04f));
    public void PlayHeadshotKill() => PlayUI(headshotKillClip, 0.90f, 1.0f);

    public void PlayBulletImpact(Vector3 pos) => Play3D(bulletImpactClip, pos, 0.52f, 0.85f, 1.22f, 40f);
    public void PlayFleshImpact(Vector3 pos) => Play3D(fleshImpactClip, pos, 0.65f, 0.88f, 1.14f, 42f);
    public void PlayBulletWhiz(Vector3 pos) => Play3D(bulletWhizClip, pos, 0.45f, 0.90f, 1.15f, 22f);

    public void PlaySoldierPain(Vector3 pos)
    {
        AudioClip clip = UnityEngine.Random.value < 0.5f ? soldierPainA : soldierPainB;
        Play3D(clip, pos, 0.78f, 0.86f, 1.14f, 55f);
    }

    public void PlaySoldierDeathScream(Vector3 pos)
    {
        AudioClip clip = UnityEngine.Random.value < 0.5f ? soldierDeathA : soldierDeathB;
        Play3D(clip, pos, 0.88f, 0.86f, 1.12f, 65f);
    }

    public void PlaySoldierAlert(Vector3 pos) => Play3D(soldierAlertClip, pos, 0.65f, 0.90f, 1.10f, 52f);

    public void PlayMonsterRoar(Vector3 pos) => Play3D(monsterRoarClip, pos, 1.0f, 0.88f, 1.08f, 100f);
    public void PlayMonsterGrowl(Vector3 pos) => Play3D(monsterGrowlClip, pos, 0.72f, 0.85f, 1.12f, 65f);
    public void PlayMonsterAttack(Vector3 pos) => Play3D(monsterAttackClip, pos, 0.88f, 0.90f, 1.12f, 48f);
    public void PlayMonsterPain(Vector3 pos) => Play3D(monsterPainClip, pos, 0.82f, 0.90f, 1.14f, 65f);
    public void PlayMonsterDeath(Vector3 pos) => Play3D(monsterDeathClip, pos, 0.96f, 0.86f, 1.06f, 85f);

    public void PlayNightmareCountdownTick(int secondsLeft)
    {
        float pitch = secondsLeft <= 2 ? 1.18f : 0.96f;
        PlayUI(nightmareTickClip, 0.82f, pitch);
    }

    public void PlayNightmareSiren() => PlayUI(nightmareSirenClip, 0.88f, 1.0f);

    public void SetNightmareAmbience(bool active)
    {
        nightmareAudioActive = active;
        if (active && nightmareAmbientSource != null && nightmareDroneLoop != null && !nightmareAmbientSource.isPlaying)
        {
            nightmareAmbientSource.clip = nightmareDroneLoop;
            nightmareAmbientSource.Play();
        }
    }
    public void PlayPlayerHurt() => Play2D(playerHurtClip, 0.78f, 0.94f, 1.05f);
    public void PlayPlayerDeath() => PlayUI(playerDeathClip, 0.92f, 1.0f);
    public void PlayPlayerRespawn() => Play2D(playerRespawnClip, 0.68f, 1.0f, 1.0f);
    public void PlayKnifeSlash() => Play2D(knifeSlashClip, 0.72f, 0.92f, 1.12f);
    public void PlayKnifeHit() => Play2D(knifeHitClip, 0.88f, 0.90f, 1.10f);
    public void PlayBandageWrap() => Play2D(bandageWrapClip, 0.65f, 0.95f, 1.06f);
    public void PlayBleedingHeartbeat() => Play2D(heartbeatClip, 0.50f, 0.95f, 1.04f);
    public void PlayMonsterEmerge(Vector3 pos) => Play3D(monsterEmergeClip, pos, 0.96f, 0.88f, 1.08f, 95f);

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

    public void PlayC4Plant() => Play2D(c4PlantClip, 0.78f, 0.98f, 1.02f);
    public void PlayC4Beep(Vector3 pos, float urgency01) =>
        Play3D(c4BeepClip, pos, 0.72f, Mathf.Lerp(0.95f, 1.45f, urgency01), Mathf.Lerp(0.98f, 1.48f, urgency01), 42f);
    public void PlayObjectiveComplete() => PlayUI(objectiveCompleteClip, 0.82f, 1.0f);

    public void StartHelicopterTakeoffSound()
    {
        if (helicopterSource == null || helicopterRotorLoop == null) return;
        helicopterSource.clip = helicopterRotorLoop;
        helicopterSource.volume = 0.45f * masterVolume;
        helicopterSource.pitch = 0.85f;
        if (!helicopterSource.isPlaying)
            helicopterSource.Play();
    }

    public void UpdateHelicopterTakeoffSound(float intensity01)
    {
        if (helicopterSource == null || !helicopterSource.isPlaying) return;
        helicopterSource.volume = Mathf.Clamp01(intensity01) * 0.58f * masterVolume;
        helicopterSource.pitch = Mathf.Lerp(0.85f, 1.28f, Mathf.Clamp01(intensity01));
    }

    public void StopHelicopterTakeoffSound()
    {
        if (helicopterSource != null && helicopterSource.isPlaying)
            helicopterSource.Stop();
    }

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
        headshotHitClip = BuildHeadshotSound(isKill: false);
        headshotKillClip = BuildHeadshotSound(isKill: true);
        bulletImpactClip = BuildBulletImpact();
        playerHurtClip = BuildPlayerHurt();
        playerDeathClip = BuildPlayerDeath();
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
        c4PlantClip = BuildC4Plant();
        c4BeepClip = BuildC4Beep();
        objectiveCompleteClip = extractionReadyClip;
        helicopterRotorLoop = BuildHelicopterRotorLoop(1.6f);

        fleshImpactClip = BuildFleshImpact();
        bulletWhizClip = BuildBulletWhiz();
        soldierPainA = BuildSoldierVocal("SoldierPain_A", 0.24f, 210f, 140f, 620f, 1280f, 501);
        soldierPainB = BuildSoldierVocal("SoldierPain_B", 0.26f, 185f, 118f, 540f, 1120f, 502);
        soldierDeathA = BuildSoldierVocal("SoldierDeath_A", 0.58f, 240f, 105f, 700f, 1360f, 503);
        soldierDeathB = BuildSoldierVocal("SoldierDeath_B", 0.64f, 215f, 92f, 640f, 1220f, 504);
        soldierAlertClip = BuildSoldierAlert();

        monsterRoarClip = BuildMonsterRoar();
        monsterGrowlClip = BuildMonsterGrowl();
        monsterAttackClip = BuildMonsterAttack();
        monsterPainClip = BuildMonsterPain();
        monsterDeathClip = BuildMonsterDeath();
        knifeSlashClip = BuildKnifeSlash();
        knifeHitClip = BuildKnifeHit();
        bandageWrapClip = BuildBandageWrap();
        heartbeatClip = BuildHeartbeat();
        monsterEmergeClip = BuildMonsterEmerge();

        nightmareTickClip = BuildNightmareTick();
        nightmareSirenClip = BuildNightmareSiren();
        nightmareDroneLoop = BuildNightmareDroneLoop(4.0f);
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

    private static AudioClip BuildHeadshotSound(bool isKill)
    {
        float dur = isKill ? 0.34f : 0.14f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            // "Dink" metálico de casco + timbre limpio agudo de confirmación de headshot
            float crunch = Mathf.Sin(2f * Mathf.PI * 1950f * t) * Mathf.Exp(-t / 0.014f) * 0.75f;
            float ring = Mathf.Sin(2f * Mathf.PI * 2637f * t) * Mathf.Exp(-t / 0.055f) * 0.55f;
            float finish = 0f;
            if (isKill && t > 0.045f)
            {
                float dt = t - 0.045f;
                finish = (Mathf.Sin(2f * Mathf.PI * 1318.5f * dt) * 0.45f +
                          Mathf.Sin(2f * Mathf.PI * 2093f * dt) * 0.40f) * Mathf.Exp(-dt / 0.11f);
            }
            buf[i] = SoftClip((crunch + ring + finish) * 1.2f);
        }
        FadeTail(buf, 0.02f);
        return CreateClip(isKill ? "HeadshotKill" : "HeadshotHit", buf);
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

    private static AudioClip BuildC4Plant()
    {
        int len = Mathf.CeilToInt(0.32f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float thud = Mathf.Sin(2f * Mathf.PI * 190f * t) * Mathf.Exp(-t / 0.032f) * 0.65f;
            float b1 = t > 0.08f && t < 0.14f ? Mathf.Sin(2f * Mathf.PI * 1620f * (t - 0.08f)) * 0.45f : 0f;
            float b2 = t > 0.17f && t < 0.24f ? Mathf.Sin(2f * Mathf.PI * 2140f * (t - 0.17f)) * 0.50f : 0f;
            buf[i] = SoftClip(thud + b1 + b2);
        }
        FadeTail(buf, 0.02f);
        return CreateClip("C4Plant", buf);
    }

    private static AudioClip BuildC4Beep()
    {
        int len = Mathf.CeilToInt(0.085f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t / 0.035f);
            buf[i] = (Mathf.Sin(2f * Mathf.PI * 2280f * t) * 0.72f + Mathf.Sin(2f * Mathf.PI * 4560f * t) * 0.20f) * env;
        }
        return CreateClip("C4Beep", buf);
    }

    private static AudioClip BuildHelicopterRotorLoop(float duration)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(707);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 320f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);

            // Golpe rítmico de palas (wop-wop-wop a 10 Hz) + turbina grave
            float chop = 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 10f * t), 2.2f);
            float turbine = Mathf.Sin(2f * Mathf.PI * 92f * t) * 0.24f + Mathf.Sin(2f * Mathf.PI * 184f * t) * 0.10f;
            buf[i] = SoftClip((lp * 2.4f * chop + turbine) * 0.85f);
        }

        int fade = Mathf.RoundToInt(0.08f * SampleRate);
        for (int i = 0; i < fade; i++)
        {
            float k = (float)i / fade;
            int tail = len - fade + i;
            buf[tail] = Mathf.Lerp(buf[tail], buf[i], k);
        }
        return CreateClip("HelicopterRotorLoop", buf);
    }

    private static AudioClip BuildFleshImpact()
    {
        int len = Mathf.CeilToInt(0.11f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(510);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 680f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(190f, 58f, t / 0.11f) * t) * Mathf.Exp(-t / 0.025f) * 0.95f;
            float wet = lp * Mathf.Exp(-t / 0.028f) * 1.15f;
            buf[i] = SoftClip((thud + wet) * 1.3f);
        }
        return CreateClip("FleshImpact", buf);
    }

    private static AudioClip BuildBulletWhiz()
    {
        int len = Mathf.CeilToInt(0.16f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(511);
        float lp = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / 0.16f;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float cut = Mathf.Lerp(3200f, 750f, k);
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cut / SampleRate);
            lp += a * (n - lp);
            float doppler = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1650f, 460f, k) * t) * 0.25f;
            float env = Mathf.Sin(Mathf.PI * k);
            buf[i] = SoftClip((lp * 1.1f + doppler) * env);
        }
        return CreateClip("BulletWhiz", buf);
    }

    private static AudioClip BuildSoldierVocal(string name, float duration, float fStart, float fEnd, float formant1, float formant2, int seed)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(seed);
        float phase = 0f;
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1400f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / duration;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);

            // Frecuencia glotal masculina con ligera vibración ronca + formantes vocales ("¡Agh!" / "¡Argh!")
            float f0 = Mathf.Lerp(fStart, fEnd, Mathf.Pow(k, 0.7f)) * (1f + 0.04f * Mathf.Sin(2f * Mathf.PI * 26f * t));
            phase += 2f * Mathf.PI * f0 / SampleRate;
            float glottal = Mathf.Sin(phase) + 0.55f * Mathf.Sin(phase * 2f) + 0.30f * Mathf.Sin(phase * 3f);

            float v1 = Mathf.Sin(2f * Mathf.PI * formant1 * t) * 0.45f;
            float v2 = Mathf.Sin(2f * Mathf.PI * formant2 * t) * 0.22f;
            float env = Mathf.Clamp01(t / 0.018f) * Mathf.Exp(-Mathf.Max(0f, t - duration * 0.22f) / (duration * 0.34f));

            float voice = (glottal * (0.45f + 0.55f * Mathf.Abs(v1 + v2)) + lp * 0.42f) * env;
            buf[i] = SoftClip(voice * 1.35f) * 0.88f;
        }
        FadeTail(buf, 0.03f);
        return CreateClip(name, buf);
    }

    private static AudioClip BuildSoldierAlert()
    {
        int len = Mathf.CeilToInt(0.28f * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(515);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 2200f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            // Chirp corto de radio SWAT + voz breve
            float radio = t < 0.06f ? Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.35f : 0f;
            float grunt = t >= 0.05f ? Mathf.Sin(2f * Mathf.PI * 195f * t) * Mathf.Exp(-(t - 0.05f) / 0.08f) * 0.55f : 0f;
            float staticBurst = lp * Mathf.Exp(-t / 0.10f) * 0.35f;
            buf[i] = SoftClip(radio + grunt + staticBurst);
        }
        return CreateClip("SoldierAlert", buf);
    }

    private static AudioClip BuildMonsterRoar()
    {
        float dur = 1.25f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(601);
        float lpLow = 0f, lpMid = 0f;
        float aLow = 1f - Mathf.Exp(-2f * Mathf.PI * 340f / SampleRate);
        float aMid = 1f - Mathf.Exp(-2f * Mathf.PI * 1150f / SampleRate);
        float phaseA = 0f, phaseB = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / dur;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lpLow += aLow * (n - lpLow);
            lpMid += aMid * (n - lpMid);

            float growlFreq = Mathf.Lerp(78f, 38f, k) * (1f + 0.14f * Mathf.Sin(2f * Mathf.PI * 34f * t));
            float screechFreq = Mathf.Lerp(520f, 240f, k) * (1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 42f * t));
            phaseA += 2f * Mathf.PI * growlFreq / SampleRate;
            phaseB += 2f * Mathf.PI * screechFreq / SampleRate;

            float env = Mathf.Clamp01(t / 0.09f) * Mathf.Exp(-Mathf.Max(0f, t - 0.38f) / 0.42f);
            float sub = (Mathf.Sin(phaseA) + 0.6f * Mathf.Sin(phaseA * 2f)) * 0.85f;
            float shriek = Mathf.Sin(phaseB) * (0.45f + 0.55f * Mathf.Sin(2f * Mathf.PI * 22f * t)) * 0.50f;
            float breath = (lpLow * 1.9f + lpMid * 0.9f);

            buf[i] = SoftClip((sub + shriek + breath) * env * 1.65f) * 0.94f;
        }
        FadeTail(buf, 0.09f);
        return CreateClip("MonsterRoar", buf);
    }

    private static AudioClip BuildMonsterGrowl()
    {
        float dur = 0.62f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(602);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 290f / SampleRate);
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float f = Mathf.Lerp(68f, 44f, t / dur) * (1f + 0.18f * Mathf.Sin(2f * Mathf.PI * 28f * t));
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Sin(Mathf.PI * t / dur);
            buf[i] = SoftClip((Mathf.Sin(phase) * 0.8f + lp * 2.1f) * env * 1.4f);
        }
        return CreateClip("MonsterGrowl", buf);
    }

    private static AudioClip BuildMonsterAttack()
    {
        float dur = 0.34f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(603);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1600f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float slash = lp * Mathf.Exp(-t / 0.065f) * 1.35f;
            float snarl = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 95f, t / dur) * t) * Mathf.Exp(-t / 0.12f) * 0.85f;
            buf[i] = SoftClip((slash + snarl) * 1.45f);
        }
        return CreateClip("MonsterAttack", buf);
    }

    private static AudioClip BuildMonsterPain()
    {
        float dur = 0.36f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(604);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1900f / SampleRate);
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float f = Mathf.Lerp(640f, 320f, t / dur) * (1f + 0.12f * Mathf.Sin(2f * Mathf.PI * 48f * t));
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t / 0.14f);
            buf[i] = SoftClip((Mathf.Sin(phase) * 0.75f + lp * 0.85f) * env * 1.4f);
        }
        return CreateClip("MonsterPain", buf);
    }

    private static AudioClip BuildMonsterDeath()
    {
        float dur = 1.15f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(605);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 750f / SampleRate);
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / dur;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float f = Mathf.Lerp(420f, 42f, Mathf.Pow(k, 0.75f)) * (1f + 0.10f * Mathf.Sin(2f * Mathf.PI * 30f * t));
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) / 0.42f);
            buf[i] = SoftClip((Mathf.Sin(phase) * 0.85f + lp * 1.5f) * env * 1.45f);
        }
        FadeTail(buf, 0.10f);
        return CreateClip("MonsterDeath", buf);
    }

    private static AudioClip BuildNightmareTick()
    {
        int len = Mathf.CeilToInt(0.32f * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 44f, t / 0.32f) * t) * Mathf.Exp(-t / 0.12f) * 0.95f;
            float bell = Mathf.Sin(2f * Mathf.PI * 466.16f * t) * Mathf.Exp(-t / 0.07f) * 0.35f;
            buf[i] = SoftClip((boom + bell) * 1.3f);
        }
        return CreateClip("NightmareTick", buf);
    }

    private static AudioClip BuildNightmareSiren()
    {
        float dur = 2.0f;
        int len = Mathf.CeilToInt(dur * SampleRate);
        float[] buf = new float[len];
        float p1 = 0f, p2 = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float k = t / dur;
            // Cuerno/sirena apocalíptica con intervalo tritono inquietante
            float f1 = Mathf.Lerp(110f, 92.5f, k);
            float f2 = f1 * 1.414f;
            p1 += 2f * Mathf.PI * f1 / SampleRate;
            p2 += 2f * Mathf.PI * f2 / SampleRate;
            float env = Mathf.Clamp01(t / 0.25f) * Mathf.Exp(-Mathf.Max(0f, t - 0.9f) / 0.55f);
            float brass = (Mathf.Sin(p1) + 0.5f * Mathf.Sin(p1 * 2f) + 0.45f * Mathf.Sin(p2)) * 0.55f;
            buf[i] = SoftClip(brass * env * 1.55f) * 0.90f;
        }
        FadeTail(buf, 0.15f);
        return CreateClip("NightmareSiren", buf);
    }

    private static AudioClip BuildNightmareDroneLoop(float duration)
    {
        int len = Mathf.CeilToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(666);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 165f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float pulse = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (t / duration) * 2f);
            float sub = Mathf.Sin(2f * Mathf.PI * 46f * t) * 0.45f + Mathf.Sin(2f * Mathf.PI * 69f * t) * 0.20f;
            buf[i] = SoftClip((sub + lp * 2.2f) * pulse * 0.85f);
        }
        int fade = Mathf.RoundToInt(0.25f * SampleRate);
        for (int i = 0; i < fade; i++)
        {
            float k = (float)i / fade;
            int tail = len - fade + i;
            buf[tail] = Mathf.Lerp(buf[tail], buf[i], k);
        }
        return CreateClip("NightmareDroneLoop", buf);
    }

    private static AudioClip BuildPlayerDeath()
    {
        float duration = 1.45f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(777);
        float lp = 0f;
        float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * 240f / SampleRate);

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += lpA * (n - lp);

            // Golpe pesado inicial al caer + latido apagado + pitido sutil de aturdimiento
            float thudEnv = Mathf.Exp(-t * 8.5f);
            float thudFreq = Mathf.Lerp(115f, 34f, Mathf.Clamp01(t / 0.28f));
            float thud = Mathf.Sin(2f * Mathf.PI * thudFreq * t) * thudEnv * 0.95f + lp * thudEnv * 0.65f;

            // Segundo golpe seco al impactar contra el suelo (~0.48s)
            float floorHit = 0f;
            if (t >= 0.44f)
            {
                float ft = t - 0.44f;
                floorHit = (Mathf.Sin(2f * Mathf.PI * 52f * ft) * 0.65f + lp * 0.9f) * Mathf.Exp(-ft * 11f);
            }

            // Latido grave ralentizado + eco dramático descendente
            float beat1 = Mathf.Exp(-Mathf.Pow((t - 0.72f) / 0.055f, 2f)) * Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.42f;
            float beat2 = Mathf.Exp(-Mathf.Pow((t - 1.08f) / 0.065f, 2f)) * Mathf.Sin(2f * Mathf.PI * 44f * t) * 0.30f;
            float ringEnv = Mathf.Clamp01(t / 0.12f) * Mathf.Exp(-t * 2.1f);
            float earRing = Mathf.Sin(2f * Mathf.PI * 1680f * t) * ringEnv * 0.07f;

            buf[i] = SoftClip((thud + floorHit + beat1 + beat2 + earRing) * 0.92f);
        }
        FadeTail(buf, 0.25f);
        return CreateClip("PlayerDeath", buf);
    }

    private static AudioClip BuildKnifeSlash()
    {
        float duration = 0.22f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(811);
        float lp = 0f;
        float prev = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float cutoff = Mathf.Lerp(900f, 4400f, Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI));
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SampleRate);
            lp += a * (n - lp);
            float hp = lp - prev * 0.65f;
            prev = lp;
            float env = Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI) * Mathf.Exp(-t * 3.5f);
            float ring = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(3200f, 1850f, t / duration) * t) * 0.14f * env;
            buf[i] = SoftClip((hp * 1.4f * env + ring) * 0.88f);
        }
        return CreateClip("KnifeSlash", buf);
    }

    private static AudioClip BuildKnifeHit()
    {
        float duration = 0.20f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(812);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1650f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float env = Mathf.Exp(-t * 22f);
            float punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 70f, Mathf.Clamp01(t / 0.08f)) * t) * 0.72f * env;
            float slice = lp * 1.35f * Mathf.Exp(-t * 16f);
            buf[i] = SoftClip((punch + slice) * 0.95f);
        }
        return CreateClip("KnifeHit", buf);
    }

    private static AudioClip BuildBandageWrap()
    {
        float duration = 0.42f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(813);
        float lp = 0f;
        float prev = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 1900f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float bp = lp - prev * 0.82f;
            prev = lp;
            float env = Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI);
            float rip = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 14f * t);
            buf[i] = SoftClip(bp * 1.8f * env * rip * 0.75f);
        }
        return CreateClip("BandageWrap", buf);
    }

    private static AudioClip BuildHeartbeat()
    {
        float duration = 0.55f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float lub = Mathf.Exp(-Mathf.Pow((t - 0.09f) / 0.036f, 2f)) * Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.85f;
            float dub = Mathf.Exp(-Mathf.Pow((t - 0.28f) / 0.042f, 2f)) * Mathf.Sin(2f * Mathf.PI * 44f * t) * 0.65f;
            buf[i] = SoftClip(lub + dub);
        }
        return CreateClip("BleedingHeartbeat", buf);
    }

    private static AudioClip BuildMonsterEmerge()
    {
        float duration = 1.35f;
        int len = Mathf.RoundToInt(duration * SampleRate);
        float[] buf = new float[len];
        System.Random rng = new System.Random(814);
        float lp = 0f;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * 380f / SampleRate);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (n - lp);
            float env = Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 1.45f);
            float rumble = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(78f, 36f, t / duration) * t) * 0.72f;
            float crack = Mathf.Exp(-Mathf.Pow((t - 0.18f) / 0.07f, 2f)) * n * 0.85f;
            buf[i] = SoftClip((rumble + lp * 2.1f + crack) * env * 0.95f);
        }
        FadeTail(buf, 0.25f);
        return CreateClip("MonsterEmerge", buf);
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
