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
    public float timeBetweenWaves = 15f;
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
            extractionZone = FindFirstObjectByType<SummitExtractionZone>();

        // Asegurar 2 oleadas SWAT + 1 Ronda Final Pesadilla
        if (swatWaves < 1) swatWaves = 2;
        if (totalWaves < swatWaves + 1) totalWaves = swatWaves + 1;

        EnemyHealth[] initialEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        aliveEnemies = initialEnemies.Length;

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

        UpdateHUD();

        if (aliveEnemies == 0 && spawnPoints.Count > 0)
        {
            StartCoroutine(SpawnSwatWaveRoutine(1, false));
        }
    }

    private void HandleEnemyDied(EnemyHealth deadEnemy)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            return;

        aliveEnemies = Mathf.Max(0, aliveEnemies - 1);
        UpdateHUD();

        if (aliveEnemies == 0 && !spawningNextWave && !nightmareReinforcementsPending && !extractionReady)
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
                CheckAndUnlockExtractionIfReady();

                // Si el modo Supervivencia Infinita está activo, reabastecer cofres y lanzar nueva oleada escalada
                if (endlessSurvivalMode)
                {
                    foreach (LootChest ch in FindObjectsByType<LootChest>(FindObjectsSortMode.None))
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

            float waitRemaining = Mathf.Max(5f, timeBetweenWaves);
            int lastShownSec = -1;
            while (waitRemaining > 0f)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
                {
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
                    int sec = Mathf.CeilToInt(waitRemaining);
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

            float prepWait = Mathf.Max(8f, timeBetweenWaves);
            int lastSec = -1;
            while (prepWait > 0f)
            {
                if (GameManager.Instance.IsGameOver)
                {
                    isIntermissionActive = false;
                    spawningNextWave = false;
                    yield break;
                }
                if (GameManager.Instance.IsGameplayActive)
                {
                    if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                    {
                        SoundManager.Instance?.PlayUIClick(1.2f);
                        break;
                    }
                    prepWait -= Time.deltaTime;
                    int s = Mathf.CeilToInt(prepWait);
                    if (s != lastSec && s > 0)
                    {
                        lastSec = s;
                        GameManager.Instance.ShowIntermissionHUD(totalWaves, totalWaves, s);
                        if (s <= 3) SoundManager.Instance?.PlayNightmareCountdownTick(s);
                    }
                }
                yield return null;
            }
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
        int totalNightmare = Mathf.Max(4, nightmareCreatureCount);
        int firstBatch = Mathf.CeilToInt(totalNightmare * 0.62f);
        int secondBatch = totalNightmare - firstBatch;

        SpawnNightmareCreatureBatch(firstBatch, 0);
        spawningNextWave = false;
        if (secondBatch > 0)
            nightmareReinforcementsPending = true;
        UpdateHUD();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowCombatCallout(
                "¡MODO PESADILLA!",
                $"CRIATURAS EMERGEN DEL SUELO  |  SOBREVIVE A LAS {totalNightmare} BESTIAS",
                crimson,
                3.2f
            );
            GameManager.Instance.ShowMessage($"¡RONDA FINAL PESADILLA! ({aliveEnemies} Criaturas emergiendo del suelo)", 3.5f);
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
        Transform playerTr = FindFirstObjectByType<PlayerController>()?.transform;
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
            foreach (LootChest ch in FindObjectsByType<LootChest>(FindObjectsSortMode.None))
                if (ch != null) ch.ResetChest();
        }

        int count = Mathf.Min(16, 7 + wave * 2);

        for (int i = 0; i < count; i++)
        {
            Vector3 basePos = shuffled[i % shuffled.Count];
            // Ligera variación aleatoria dentro de la zona para evitar posiciones robóticas
            float randAngle = Random.Range(0f, Mathf.PI * 2f);
            float randDist = Random.Range(0.5f, 2.4f);
            basePos += new Vector3(Mathf.Cos(randAngle) * randDist, 0f, Mathf.Sin(randAngle) * randDist);

            GameObject prefab = ChooseSwatPrefabForWave(wave, i, count);
            if (prefab == null) continue;

            Vector3 spawnPos = basePos;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - basePos.y) <= 1.8f)
            {
                spawnPos = hit.position;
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

        List<GameObject> validPrefabs = new List<GameObject>();
        if (horrorCreaturePrefabs != null)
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

        Transform playerTr = FindFirstObjectByType<PlayerController>()?.transform;
        List<Vector3> candidatePoints = new List<Vector3>();
        foreach (Vector3 pt in spawnPoints)
        {
            if (playerTr == null || Vector3.Distance(pt, playerTr.position) >= 10f)
                candidatePoints.Add(pt);
        }
        if (candidatePoints.Count == 0)
            candidatePoints.AddRange(spawnPoints);

        for (int i = 0; i < batchCount; i++)
        {
            int idx = indexOffset + i;
            Vector3 basePos = candidatePoints[(idx * 2) % candidatePoints.Count];
            if (idx >= candidatePoints.Count)
            {
                float angle = idx * 2.1f;
                basePos += new Vector3(Mathf.Cos(angle) * 3.2f, 0f, Mathf.Sin(angle) * 3.2f);
            }

            Vector3 spawnPos = basePos;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 7f, NavMesh.AllAreas))
                spawnPos = hit.position;

            GameObject prefab = validPrefabs[idx % validPrefabs.Count];
            GameObject creature = Instantiate(prefab, spawnPos, Quaternion.identity, squadContainer);
            creature.name = $"CriaturaPesadilla_{idx + 1}";
            aliveEnemies++;
        }
    }

    private GameObject ChooseSwatPrefabForWave(int wave, int index, int total)
    {
        if (wave == 2)
        {
            if (index >= total - 2 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
            if (index >= 3 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
            return smgEnemyPrefab ?? rifleEnemyPrefab ?? sniperEnemyPrefab;
        }

        if (index == total - 1 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
        if (index >= 3 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
        return smgEnemyPrefab ?? rifleEnemyPrefab ?? sniperEnemyPrefab;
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
