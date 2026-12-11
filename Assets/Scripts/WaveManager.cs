using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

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
    public int totalWaves = 3;
    public int swatWaves = 2;
    public float timeBetweenWaves = 4f;
    public float bonusTimePerWave = 35f;

    [Header("Prefabs de Enemigos SWAT (Rondas 1 y 2)")]
    public GameObject smgEnemyPrefab;
    public GameObject rifleEnemyPrefab;
    public GameObject sniperEnemyPrefab;

    [Header("Ronda Final — Modo Pesadilla (Horror Creatures)")]
    public float nightmareCountdownDuration = 5f;
    public float nightmareBonusTime = 80f;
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
    private bool nightmareReinforcementsPending = false;
    private Transform squadContainer;

    public int CurrentWave => currentWave;
    public int TotalWaves => totalWaves;
    public int AliveEnemies => aliveEnemies;
    public bool AllWavesCleared => allWavesCleared;
    public bool ExtractionReady => extractionReady;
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
            GameManager.Instance.AddBonusTime(bonusTimePerWave);
            GameManager.Instance.ShowMessage(
                $"¡OLEADA SWAT {currentWave}/{swatWaves} SUPERADA! +{bonusTimePerWave:0}s\nSegundo escuadrón SWAT en camino...",
                timeBetweenWaves
            );
        }

        yield return new WaitForSeconds(timeBetweenWaves);

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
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

        if (GameManager.Instance != null)
            GameManager.Instance.AddBonusTime(nightmareBonusTime);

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

        int count = wave == 1 ? 9 : 11;

        for (int i = 0; i < count; i++)
        {
            int ptIdx = i % spawnPoints.Count;
            Vector3 basePos = spawnPoints[ptIdx];
            if (i >= spawnPoints.Count)
            {
                float angle = i * 1.7f;
                basePos += new Vector3(Mathf.Cos(angle) * 2.2f, 0f, Mathf.Sin(angle) * 2.2f);
            }

            GameObject prefab = ChooseSwatPrefabForWave(wave, i, count);
            if (prefab == null) continue;

            Vector3 spawnPos = basePos;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - basePos.y) <= 1.5f)
            {
                spawnPos = hit.position;
            }

            GameObject enemy = Instantiate(prefab, spawnPos, Quaternion.identity, squadContainer);
            enemy.name = $"SWAT_R{wave}_{i + 1}";

            // Oleada 2 más dura: +18% vida y ligera mayor agresividad para obligar a mejorar armas
            if (wave >= 2)
            {
                EnemyHealth eh = enemy.GetComponent<EnemyHealth>();
                if (eh != null)
                {
                    eh.maxSalud = Mathf.Round(eh.maxSalud * 1.18f);
                    eh.salud = eh.maxSalud;
                    eh.coinReward += 1;
                }
                EnemyAI eai = enemy.GetComponent<EnemyAI>();
                if (eai != null)
                {
                    eai.bulletDamage = Mathf.Round(eai.bulletDamage * 1.18f);
                    eai.fireInterval = Mathf.Max(0.75f, eai.fireInterval * 0.90f);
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
