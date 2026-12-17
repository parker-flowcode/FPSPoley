using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Sistema de oleadas progresivas:
/// - Rondas 1 y 2: Escuadrones SWAT tácticos.
/// - Ronda Final (Modo Pesadilla): Cuenta atrás dramática, el cielo se tiñe de rojo
///   y aparecen múltiples Criaturas del Terror (Creep Horror Creature) con animaciones reales.
/// Al superar la Ronda Pesadilla y tener las monedas depositadas, se desbloquea el Helicóptero.
/// </summary>
public class WaveManager : MonoBehaviour
{
    [Header("Configuración de Oleadas")]
    public int totalWaves = 5;
    public int swatWaves = 4;
    public bool endlessSurvivalMode = false;
    public float initialPrepTime = 18f;
    public float timeBetweenWaves = 18f;
    public float bonusTimePerWave = 45f;

    [Header("Prefabs de Enemigos SWAT (Rondas 1 y 2)")]
    public GameObject smgEnemyPrefab;
    public GameObject rifleEnemyPrefab;
    public GameObject sniperEnemyPrefab;

    [Header("Ronda Final — Modo Pesadilla (Horror Creatures)")]
    public float nightmareCountdownDuration = 6f;
    public float nightmareBonusTime = 90f;
    public int nightmareCreatureCount = 8;
    public float nightmareReinforcementDelay = 9.5f;
    public List<GameObject> horrorCreaturePrefabs = new List<GameObject>();

    [Header("Puntos de Aparición (Planta 0 a Planta 4 Cima)")]
    public List<Vector3> spawnPoints = new List<Vector3>();

    [Header("Zona de Victoria (Cima)")]
    public SummitExtractionZone extractionZone;

    private int currentWave = 1;
    private int aliveEnemies = 0;
    private bool allWavesCleared = false;
    private bool extractionReady = false;
    private bool spawningNextWave = false;
    private bool isIntermissionActive = false;
    private bool nightmareReinforcementsPending = false;
    private Transform squadContainer;
    private Transform cachedPlayerTr;
    private LootChest[] cachedChests;

    public int CurrentWave => currentWave;
    public int TotalWaves => totalWaves;
    public int AliveEnemies => aliveEnemies;
    public bool AllWavesCleared => allWavesCleared;
    public bool ExtractionReady => extractionReady;
    public bool IsIntermission => isIntermissionActive;
    public bool IsNightmareWave => currentWave > swatWaves;

    void OnEnable()
    {
        EnemyHealth.OnEnemyDied += HandleEnemyDied;
    }

    void OnDisable()
    {
        EnemyHealth.OnEnemyDied -= HandleEnemyDied;
    }

    void Start()
    {
        GameObject existingSquad = GameObject.Find("EnemigosSWAT");
        squadContainer = existingSquad != null ? existingSquad.transform : new GameObject("EnemigosSWAT").transform;

        if (extractionZone == null)
            extractionZone = FindAnyObjectByType<SummitExtractionZone>();
        cachedPlayerTr = FindAnyObjectByType<PlayerController>()?.transform;
        cachedChests = FindObjectsByType<LootChest>();

        // Asegurar 2 oleadas SWAT + 1 Ronda Final Pesadilla
        if (swatWaves < 1) swatWaves = 2;
        if (totalWaves < swatWaves + 1) totalWaves = swatWaves + 1;

        EnemyHealth[] initialEnemies = FindObjectsByType<EnemyHealth>();

        // Respaldo: si se borraron spawnPoints manualmente, capturar las posiciones de los enemigos iniciales
        if (spawnPoints.Count == 0 && initialEnemies.Length > 0)
        {
            foreach (EnemyHealth eh in initialEnemies)
                if (eh != null) spawnPoints.Add(eh.transform.position);
        }

        currentWave = 1;
        extractionReady = false;

        if (extractionZone != null)
            extractionZone.SetExtractionReady(false);

        // Si hay fase de preparación inicial, limpiar enemigos pre-colocados para que la partida empiece en paz en la Base
        if (initialPrepTime > 0f && spawnPoints.Count > 0)
        {
            foreach (EnemyHealth eh in initialEnemies)
            {
                if (eh != null)
                {
                    eh.SuppressDeathEvent();
                    Destroy(eh.gameObject);
                }
            }
            aliveEnemies = 0;
            StartCoroutine(InitialPrepAndWaveOneRoutine());
            return;
        }

        aliveEnemies = initialEnemies.Length;
        UpdateHUD();

        if (aliveEnemies == 0 && spawnPoints.Count > 0)
        {
            StartCoroutine(SpawnSwatWaveRoutine(1, false));
        }
    }

    private IEnumerator InitialPrepAndWaveOneRoutine()
    {
        spawningNextWave = true;
        isIntermissionActive = true;

        // Esperar a que el jugador salga del Menú Principal o del Tutorial
        while (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
        {
            if (GameManager.Instance.IsGameOver)
            {
                isIntermissionActive = false;
                spawningNextWave = false;
                yield break;
            }
            yield return null;
        }

        float totalPrep = Mathf.Max(5f, initialPrepTime);
        float waitRemaining = totalPrep;
        Color prepColor = new Color(0.32f, 0.86f, 1f);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowCombatCallout(
                "¡PREPARACIÓN INICIAL!",
                $"EXPLORA LA CASA BASE Y EQUÍPATE ({totalPrep:0}s)  |  PULSA [F] PARA EMPEZAR YA",
                prepColor,
                3.4f
            );
        }

        int lastShownSec = -1;
        while (waitRemaining > 0f)
        {
            if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            {
                GameManager.Instance.HideIntermissionBanner();
                isIntermissionActive = false;
                spawningNextWave = false;
                yield break;
            }

            if (GameManager.Instance == null || GameManager.Instance.IsGameplayActive)
            {
                if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                {
                    SoundManager.Instance?.PlayUIClick(1.2f);
                    break;
                }

                waitRemaining -= Time.deltaTime;
                int sec = Mathf.CeilToInt(Mathf.Max(0f, waitRemaining));
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.ShowIntermissionBanner(
                        $"PREPARACIÓN INICIAL — {sec}s",
                        $"Explora la Casa Base (armas, mejoras y suministros)  |  Pulsa [F] para iniciar Oleada 1/{swatWaves}",
                        waitRemaining,
                        totalPrep,
                        prepColor
                    );
                }

                if (sec != lastShownSec && sec > 0)
                {
                    lastShownSec = sec;
                    if (GameManager.Instance != null && GameManager.Instance.waveText != null)
                    {
                        GameManager.Instance.waveText.color = prepColor;
                        GameManager.Instance.waveText.text = $"PREPARACIÓN: {sec}s  |  Oleada 1/{swatWaves}  |  [F] Empezar ya";
                    }
                    if (sec <= 3)
                        SoundManager.Instance?.PlayNightmareCountdownTick(sec);
                }
            }
            yield return null;
        }

        GameManager.Instance?.HideIntermissionBanner();
        isIntermissionActive = false;

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            spawningNextWave = false;
            yield break;
        }

        currentWave = 1;
        SpawnSwatEnemiesForWave(1);
        spawningNextWave = false;
        UpdateHUD();

        if (aliveEnemies == 0)
        {
            Debug.LogWarning("[WaveManager] No se pudo generar ningún enemigo SWAT en Oleada 1. Avanzando fase.");
            HandleEnemyDied(null);
            yield break;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowCombatCallout(
                $"¡OLEADA SWAT 1/{swatWaves}!",
                $"{aliveEnemies} SOLDADOS EN CAMINO  |  DEFIENDE LA POSICIÓN Y RECOGE MONEDAS",
                new Color(1f, 0.56f, 0.24f),
                2.8f
            );
        }
        SoundManager.Instance?.PlayWaveStart();
    }

    private void HandleEnemyDied(EnemyHealth deadEnemy)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            return;

        aliveEnemies = Mathf.Max(0, aliveEnemies - 1);
        UpdateHUD();

        if (aliveEnemies == 0 && !spawningNextWave && !nightmareReinforcementsPending && (!extractionReady || endlessSurvivalMode))
        {
            if (currentWave < swatWaves)
            {
                StartCoroutine(SpawnSwatWaveRoutine(currentWave + 1, true));
            }
            else if (currentWave < totalWaves)
            {
                StartCoroutine(NightmareCountdownAndSpawnRoutine());
            }
            else
            {
                // ¡Modo Pesadilla superado! Devolver el cielo a la normalidad
                NightmareAtmosphereController.Instance?.SetNightmareIntensity(0f, 3.2f);
                allWavesCleared = true;
                if (!extractionReady)
                    CheckAndUnlockExtractionIfReady();

                // Si el modo Supervivencia Infinita está activo, reabastecer cofres y lanzar nueva oleada escalada
                if (endlessSurvivalMode)
                {
                    if (cachedChests == null) cachedChests = FindObjectsByType<LootChest>();
                    foreach (LootChest ch in cachedChests)
                        if (ch != null) ch.ResetChest();
                    StartCoroutine(SpawnSwatWaveRoutine(currentWave + 1, true));
                }
            }
        }
    }

    public void CheckAndUnlockExtractionIfReady()
    {
        if (extractionReady || !allWavesCleared) return;

        GameManager gm = GameManager.Instance;
        if (gm != null && !gm.HasMetCoinGoal)
        {
            UpdateHUD();
            gm.ShowMessage(
                $"¡MODO PESADILLA SUPERADO!\nDeposita {gm.targetBaseCoins} monedas en el Refugio ({gm.totalCoinsDeposited}/{gm.targetBaseCoins}) para desbloquear el Helicóptero",
                4.5f
            );
            return;
        }

        UnlockSummitVictory();
    }

    private IEnumerator SpawnSwatWaveRoutine(int nextWave, bool giveBonus)
    {
        spawningNextWave = true;

        if (giveBonus && GameManager.Instance != null)
        {
            isIntermissionActive = true;
            GameManager.Instance.AddBonusTime(bonusTimePerWave);
            GameManager.Instance.ShowCombatCallout(
                $"¡OLEADA SWAT {currentWave}/{swatWaves} SUPERADA!",
                $"+{bonusTimePerWave:0}s DE TIEMPO  |  DESCANSO TÁCTICO: REABASTÉCETE EN EL REFUGIO",
                new Color(0.28f, 0.92f, 0.56f),
                3.4f
            );
            GameManager.Instance.ShowMessage(
                $"Descanso táctico ({timeBetweenWaves:0}s): deposita monedas, compra armas/mejoras y cúrate. Pulsa [F] para empezar ya.",
                4.2f
            );

            float totalWait = Mathf.Max(5f, timeBetweenWaves);
            float waitRemaining = totalWait;
            Color restColor = new Color(0.28f, 0.92f, 0.56f);
            int lastShownSec = -1;
            while (waitRemaining > 0f)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
                {
                    GameManager.Instance.HideIntermissionBanner();
                    isIntermissionActive = false;
                    spawningNextWave = false;
                    yield break;
                }

                if (GameManager.Instance == null || GameManager.Instance.IsGameplayActive)
                {
                    if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                    {
                        SoundManager.Instance?.PlayUIClick(1.2f);
                        break;
                    }

                    waitRemaining -= Time.deltaTime;
                    int sec = Mathf.CeilToInt(Mathf.Max(0f, waitRemaining));
                    GameManager.Instance?.ShowIntermissionBanner(
                        $"DESCANSO TÁCTICO — {sec}s  (Sig. Oleada {nextWave}/{swatWaves})",
                        "Vuelve a la Casa Base: deposita monedas, compra armas/mejoras y cúrate  |  Pulsa [F] para empezar ya",
                        waitRemaining,
                        totalWait,
                        restColor
                    );
                    if (sec != lastShownSec && sec > 0)
                    {
                        lastShownSec = sec;
                        GameManager.Instance?.ShowIntermissionHUD(nextWave, swatWaves, sec);
                        if (sec <= 3)
                            SoundManager.Instance?.PlayNightmareCountdownTick(sec);
                    }
                }
                yield return null;
            }
            GameManager.Instance?.HideIntermissionBanner();
            isIntermissionActive = false;
        }
        else
        {
            yield return new WaitForSeconds(1.5f);
        }

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            isIntermissionActive = false;
            spawningNextWave = false;
            yield break;
        }

        currentWave = nextWave;
        SpawnSwatEnemiesForWave(currentWave);
        spawningNextWave = false;
        UpdateHUD();

        if (aliveEnemies == 0)
        {
            Debug.LogWarning("[WaveManager] No se pudo generar ningún enemigo SWAT en esta oleada (revisa prefabs o spawnPoints). Avanzando fase.");
            HandleEnemyDied(null);
            yield break;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.ShowMessage($"¡OLEADA SWAT {currentWave}/{swatWaves} INICIADA! ({aliveEnemies} SWAT)", 2.8f);
        SoundManager.Instance?.PlayWaveStart();
    }

    private IEnumerator NightmareCountdownAndSpawnRoutine()
    {
        spawningNextWave = true;

        // Descanso táctico previo al Modo Pesadilla para reabastecerse y equiparse antes de la ronda final
        if (GameManager.Instance != null)
        {
            isIntermissionActive = true;
            GameManager.Instance.AddBonusTime(nightmareBonusTime);
            GameManager.Instance.ShowCombatCallout(
                "¡TODAS LAS OLEADAS SWAT SUPERADAS!",
                $"+{nightmareBonusTime:0}s  |  PREPÁRATE PARA EL MODO PESADILLA ({timeBetweenWaves:0}s)  |  [F] LISTO",
                new Color(1f, 0.72f, 0.22f),
                3.6f
            );

            float totalPrep = Mathf.Max(8f, timeBetweenWaves);
            float prepWait = totalPrep;
            Color nightmarePrepColor = new Color(1f, 0.72f, 0.22f);
            int lastSec = -1;
            while (prepWait > 0f)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
                {
                    GameManager.Instance.HideIntermissionBanner();
                    isIntermissionActive = false;
                    spawningNextWave = false;
                    yield break;
                }
                if (GameManager.Instance == null || GameManager.Instance.IsGameplayActive)
                {
                    if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                    {
                        SoundManager.Instance?.PlayUIClick(1.2f);
                        break;
                    }
                    prepWait -= Time.deltaTime;
                    int s = Mathf.CeilToInt(Mathf.Max(0f, prepWait));
                    GameManager.Instance?.ShowIntermissionBanner(
                        $"PREPARACIÓN MODO PESADILLA — {s}s",
                        "¡Última oportunidad en la Casa Base! Compra escudo, armas pesadas y suministros  |  [F] Listo",
                        prepWait,
                        totalPrep,
                        nightmarePrepColor
                    );
                    if (s != lastSec && s > 0)
                    {
                        lastSec = s;
                        GameManager.Instance?.ShowIntermissionHUD(totalWaves, totalWaves, s);
                        if (s <= 3) SoundManager.Instance?.PlayNightmareCountdownTick(s);
                    }
                }
                yield return null;
            }
            GameManager.Instance?.HideIntermissionBanner();
            isIntermissionActive = false;
        }

        // Activar transformación roja del cielo, niebla, sol y post-procesado durante la cuenta atrás
        NightmareAtmosphereController.EnsureInstance().SetNightmareIntensity(1f, nightmareCountdownDuration);
        SoundManager.Instance?.PlayNightmareSiren();

        int countdownSecs = Mathf.Max(3, Mathf.RoundToInt(nightmareCountdownDuration));
        Color crimson = new Color(1f, 0.16f, 0.14f);

        for (int sec = countdownSecs; sec >= 1; sec--)
        {
            if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            {
                spawningNextWave = false;
                yield break;
            }

            SoundManager.Instance?.PlayNightmareCountdownTick(sec);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.ShowNightmareCountdownHUD(sec);
                GameManager.Instance.ShowCombatCallout(
                    $"¡MODO PESADILLA EN {sec}!",
                    $"EL CIELO SE TIÑE DE ROJO  |  +{nightmareBonusTime:0}s  |  CRIATURAS EN CAMINO",
                    crimson,
                    1.08f
                );
            }

            yield return new WaitForSeconds(1f);
        }

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            spawningNextWave = false;
            yield break;
        }

        currentWave = totalWaves;
        int totalNightmare = GameManager.Instance != null
            ? GameManager.Instance.NightmareWaveCreatureCount
            : Mathf.Max(12, nightmareCreatureCount);
        int firstBatch = Mathf.CeilToInt(totalNightmare * 0.58f);
        int secondBatch = totalNightmare - firstBatch;

        SpawnNightmareCreatureBatch(firstBatch, 0);
        spawningNextWave = false;
        if (secondBatch > 0)
            nightmareReinforcementsPending = true;
        UpdateHUD();

        if (aliveEnemies == 0 && !nightmareReinforcementsPending)
        {
            Debug.LogWarning("[WaveManager] No se pudo generar ninguna Criatura Pesadilla. Avanzando a extracción.");
            HandleEnemyDied(null);
            yield break;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowCombatCallout(
                "¡MODO PESADILLA!",
                $"ARAÑAS GIGANTES Y HORDAS ZOMBIE  |  SOBREVIVE A LAS {totalNightmare} BESTIAS",
                crimson,
                3.2f
            );
            GameManager.Instance.ShowMessage($"¡RONDA FINAL PESADILLA! ({aliveEnemies} Bestias emergiendo del suelo)", 3.5f);
        }

        // Segunda erupción subterránea para acorralar al jugador durante la Ronda Pesadilla
        if (secondBatch > 0)
        {
            yield return new WaitForSeconds(Mathf.Max(5f, nightmareReinforcementDelay));
            if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            {
                nightmareReinforcementsPending = false;
                yield break;
            }

            SpawnNightmareCreatureBatch(secondBatch, firstBatch);
            nightmareReinforcementsPending = false;
            UpdateHUD();
            if (aliveEnemies == 0)
            {
                HandleEnemyDied(null);
                yield break;
            }
            SoundManager.Instance?.PlayNightmareSiren();

            if (GameManager.Instance != null)
            {
                GameManager.Instance.ShowCombatCallout(
                    "¡MÁS CRIATURAS EMERGEN!",
                    $"+{secondBatch} BESTIAS SALEN DE LA TIERRA  |  TOTAL ACTIVAS: {aliveEnemies}",
                    crimson,
                    2.8f
                );
            }
        }
    }

    private void SpawnSwatEnemiesForWave(int wave)
    {
        if (spawnPoints.Count == 0) return;

        // Barajado aleatorio Fisher-Yates + filtro de distancia al jugador (>= 12m) para que NUNCA salgan en el mismo sitio
        if (cachedPlayerTr == null) cachedPlayerTr = FindAnyObjectByType<PlayerController>()?.transform;
        Transform playerTr = cachedPlayerTr;
        List<Vector3> shuffled = new List<Vector3>();
        foreach (Vector3 pt in spawnPoints)
        {
            if (playerTr == null || Vector3.Distance(pt, playerTr.position) >= 12f)
                shuffled.Add(pt);
        }
        if (shuffled.Count == 0)
            shuffled.AddRange(spawnPoints);

        for (int k = shuffled.Count - 1; k > 0; k--)
        {
            int swapIdx = Random.Range(0, k + 1);
            Vector3 tmp = shuffled[k];
            shuffled[k] = shuffled[swapIdx];
            shuffled[swapIdx] = tmp;
        }

        // Reabastecer cofres de botín cada 2 rondas para incentivar la exploración
        if (wave % 2 == 1 && wave > 1)
        {
            if (cachedChests == null) cachedChests = FindObjectsByType<LootChest>();
            foreach (LootChest ch in cachedChests)
                if (ch != null) ch.ResetChest();
        }

        int count = Mathf.Min(16, 7 + wave * 2);

        for (int i = 0; i < count; i++)
        {
            Vector3 rawPt = shuffled[i % shuffled.Count];
            // Ligera variación aleatoria dentro de la zona para evitar posiciones robóticas
            float randAngle = Random.Range(0f, Mathf.PI * 2f);
            float randDist = Random.Range(0.5f, 2.4f);
            Vector3 basePos = rawPt + new Vector3(Mathf.Cos(randAngle) * randDist, 0f, Mathf.Sin(randAngle) * randDist);

            GameObject prefab = ChooseSwatPrefabForWave(wave, i, count);
            if (prefab == null) continue;

            Vector3 spawnPos = rawPt;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - basePos.y) <= 1.8f &&
                !Physics.CheckCapsule(hit.position + Vector3.up * 0.45f, hit.position + Vector3.up * 1.65f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos = hit.position;
            }
            else if (NavMesh.SamplePosition(rawPt, out NavMeshHit rawHit, 5f, NavMesh.AllAreas))
            {
                spawnPos = rawHit.position;
            }

            GameObject enemy = Instantiate(prefab, spawnPos, Quaternion.identity, squadContainer);
            enemy.name = $"SWAT_R{wave}_{i + 1}";

            if (wave >= 2)
            {
                float waveScale = 1f + (wave - 1) * 0.14f;
                EnemyHealth eh = enemy.GetComponent<EnemyHealth>();
                if (eh != null)
                {
                    eh.maxSalud = Mathf.Round(eh.maxSalud * waveScale);
                    eh.salud = eh.maxSalud;
                    eh.coinReward += (wave - 1);
                }
                EnemyAI eai = enemy.GetComponent<EnemyAI>();
                if (eai != null)
                {
                    eai.bulletDamage = Mathf.Round(eai.bulletDamage * (1f + (wave - 1) * 0.10f));
                    eai.fireInterval = Mathf.Max(0.70f, eai.fireInterval * Mathf.Pow(0.93f, wave - 1));
                }
            }

            aliveEnemies++;
        }
    }

    private void SpawnNightmareCreatureBatch(int batchCount, int indexOffset)
    {
        if (spawnPoints.Count == 0 || batchCount <= 0) return;

        // Cargar automáticamente el roster definitivo del Modo Pesadilla (Araña Gigante + Zombies Hospital/Ciudad)
        GameObject spiderPrefab = null;
        GameObject zombieHospitalPrefab = null;
        GameObject zombieCityPrefab = null;
        GameObject[] resourcePrefabs = Resources.LoadAll<GameObject>("NightmareEnemies");
        if (resourcePrefabs != null)
        {
            foreach (GameObject rp in resourcePrefabs)
            {
                if (rp == null) continue;
                string lower = rp.name.ToLowerInvariant();
                if (lower.Contains("spider")) spiderPrefab = rp;
                else if (lower.Contains("hospital")) zombieHospitalPrefab = rp;
                else if (lower.Contains("city")) zombieCityPrefab = rp;
            }
        }

        List<GameObject> validPrefabs = new List<GameObject>();
        if (spiderPrefab != null || zombieHospitalPrefab != null || zombieCityPrefab != null)
        {
            // Patrón equilibrado: Araña Gigante cada 4 enemigos + mezcla constante de Zombie Hospital y Zombie Ciudad
            if (zombieHospitalPrefab != null) validPrefabs.Add(zombieHospitalPrefab);
            if (zombieCityPrefab != null) validPrefabs.Add(zombieCityPrefab);
            if (zombieHospitalPrefab != null) validPrefabs.Add(zombieHospitalPrefab);
            if (spiderPrefab != null) validPrefabs.Add(spiderPrefab);
            if (zombieCityPrefab != null) validPrefabs.Add(zombieCityPrefab);
        }
        else if (horrorCreaturePrefabs != null)
        {
            foreach (GameObject p in horrorCreaturePrefabs)
                if (p != null) validPrefabs.Add(p);
        }

        if (validPrefabs.Count == 0)
        {
            if (rifleEnemyPrefab != null) validPrefabs.Add(rifleEnemyPrefab);
            else if (smgEnemyPrefab != null) validPrefabs.Add(smgEnemyPrefab);
        }
        if (validPrefabs.Count == 0) return;

        if (cachedPlayerTr == null) cachedPlayerTr = FindAnyObjectByType<PlayerController>()?.transform;
        Transform playerTr = cachedPlayerTr;
        List<Vector3> candidatePoints = new List<Vector3>();
        foreach (Vector3 pt in spawnPoints)
        {
            if (playerTr == null || Vector3.Distance(pt, playerTr.position) >= 11f)
                candidatePoints.Add(pt);
        }
        if (candidatePoints.Count == 0)
            candidatePoints.AddRange(spawnPoints);

        // Barajar puntos de aparición para que no salgan amontonados
        for (int k = candidatePoints.Count - 1; k > 0; k--)
        {
            int swapIdx = Random.Range(0, k + 1);
            Vector3 tmp = candidatePoints[k];
            candidatePoints[k] = candidatePoints[swapIdx];
            candidatePoints[swapIdx] = tmp;
        }

        for (int i = 0; i < batchCount; i++)
        {
            int idx = indexOffset + i;
            GameObject prefab = validPrefabs[idx % validPrefabs.Count];
            bool isSpider = prefab == spiderPrefab;
            float checkRadius = isSpider ? 1.05f : 0.48f;

            Vector3 rawPt = candidatePoints[idx % candidatePoints.Count];
            float angle = idx * 2.39996f;
            float jitterDist = (idx >= candidatePoints.Count) ? Random.Range(2.2f, 4.4f) : Random.Range(0.4f, 1.8f);
            Vector3 basePos = rawPt + new Vector3(Mathf.Cos(angle) * jitterDist, 0f, Mathf.Sin(angle) * jitterDist);

            Vector3 spawnPos = rawPt;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 7f, NavMesh.AllAreas) &&
                !Physics.CheckCapsule(hit.position + Vector3.up * 0.55f, hit.position + Vector3.up * 2.0f, checkRadius, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos = hit.position;
            }
            else if (NavMesh.SamplePosition(rawPt, out NavMeshHit rawHit, 7f, NavMesh.AllAreas))
            {
                spawnPos = rawHit.position;
            }

            Quaternion spawnRot = Quaternion.identity;
            if (playerTr != null)
            {
                Vector3 toPlayer = playerTr.position - spawnPos;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.01f)
                    spawnRot = Quaternion.LookRotation(toPlayer.normalized);
            }

            GameObject creature = Instantiate(prefab, spawnPos, spawnRot, squadContainer);
            creature.name = isSpider ? $"AranaPesadilla_{idx + 1}" : $"ZombiePesadilla_{idx + 1}";
            aliveEnemies++;
        }
    }

    private GameObject ChooseSwatPrefabForWave(int wave, int index, int total)
    {
        if (wave >= 2)
        {
            if (index >= total - 2 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
            if (index >= 3 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
            if (smgEnemyPrefab != null) return smgEnemyPrefab;
            if (rifleEnemyPrefab != null) return rifleEnemyPrefab;
            return sniperEnemyPrefab;
        }

        if (index == total - 1 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
        if (index >= 3 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
        if (smgEnemyPrefab != null) return smgEnemyPrefab;
        if (rifleEnemyPrefab != null) return rifleEnemyPrefab;
        return sniperEnemyPrefab;
    }

    private void UnlockSummitVictory()
    {
        extractionReady = true;
        if (extractionZone != null)
            extractionZone.SetExtractionReady(true);

        UpdateHUD();
        SoundManager.Instance?.PlayExtractionReady();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AddBonusTime(35f);
            GameManager.Instance.ShowMessage(
                "¡PESADILLA SUPERADA! EL CIELO SE DESPEJA (+35s)\nSube al Helicóptero de la Cima y pulsa E para escapar",
                5.5f
            );
        }
    }

    private void UpdateHUD()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.UpdateWaveHUD(currentWave, totalWaves, aliveEnemies, extractionReady, IsNightmareWave);
    }
}
