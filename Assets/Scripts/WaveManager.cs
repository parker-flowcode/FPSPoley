using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sistema de oleadas/rondas SWAT progresivas (Rondas 1 a 3) conectado con
/// la condición de victoria al conquistar el Helicóptero de la Cima.
/// </summary>
public class WaveManager : MonoBehaviour
{
    [Header("Configuración de Oleadas")]
    public int totalWaves = 3;
    public float timeBetweenWaves = 4f;
    public float bonusTimePerWave = 35f;

    [Header("Prefabs de Enemigos SWAT")]
    public GameObject smgEnemyPrefab;
    public GameObject rifleEnemyPrefab;
    public GameObject sniperEnemyPrefab;

    [Header("Puntos de Aparición (Planta 0 a Planta 4 Cima)")]
    public List<Vector3> spawnPoints = new List<Vector3>();

    [Header("Zona de Victoria (Cima)")]
    public SummitExtractionZone extractionZone;

    private int currentWave = 1;
    private int aliveEnemies = 0;
    private bool extractionReady = false;
    private bool spawningNextWave = false;
    private Transform squadContainer;

    public int CurrentWave => currentWave;
    public int TotalWaves => totalWaves;
    public int AliveEnemies => aliveEnemies;
    public bool ExtractionReady => extractionReady;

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

        // Contar enemigos iniciales de Ronda 1 ya desplegados en la escena
        EnemyHealth[] initialEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        aliveEnemies = initialEnemies.Length;
        currentWave = 1;
        extractionReady = false;

        if (extractionZone != null)
            extractionZone.SetExtractionReady(false);

        UpdateHUD();

        if (aliveEnemies == 0 && spawnPoints.Count > 0)
        {
            StartCoroutine(SpawnWaveRoutine(1, false));
        }
    }

    private void HandleEnemyDied(EnemyHealth deadEnemy)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
            return;

        aliveEnemies = Mathf.Max(0, aliveEnemies - 1);
        UpdateHUD();

        if (aliveEnemies == 0 && !spawningNextWave && !extractionReady)
        {
            if (currentWave < totalWaves)
            {
                StartCoroutine(SpawnWaveRoutine(currentWave + 1, true));
            }
            else
            {
                UnlockSummitVictory();
            }
        }
    }

    private IEnumerator SpawnWaveRoutine(int nextWave, bool giveBonus)
    {
        spawningNextWave = true;

        if (giveBonus && GameManager.Instance != null)
        {
            GameManager.Instance.AddBonusTime(bonusTimePerWave);
            GameManager.Instance.ShowMessage(
                $"¡RONDA {currentWave} SUPERADA! +{bonusTimePerWave:0}s\nRefuerzos SWAT en camino (Ronda {nextWave}/{totalWaves})...",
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
        SpawnEnemiesForWave(currentWave);
        spawningNextWave = false;
        UpdateHUD();

        if (GameManager.Instance != null)
            GameManager.Instance.ShowMessage($"¡RONDA {currentWave}/{totalWaves} INICIADA! ({aliveEnemies} SWAT)", 2.8f);
        SoundManager.Instance?.PlayWaveStart();
    }

    private void SpawnEnemiesForWave(int wave)
    {
        if (spawnPoints.Count == 0) return;

        // Progresión de dificultad por ronda:
        // Ronda 2: 8 enemigos (Asalto, Comandos y 1 Francotirador en cima)
        // Ronda 3: 10 enemigos (Comandos reforzados y 2 Francotiradores en plantas altas)
        int count = wave == 1 ? 7 : (wave == 2 ? 8 : 10);

        for (int i = 0; i < count; i++)
        {
            int ptIdx = i % spawnPoints.Count;
            Vector3 basePos = spawnPoints[ptIdx];
            // Ligero desplazamiento si se reutiliza un punto de spawn en rondas grandes
            if (i >= spawnPoints.Count)
            {
                float angle = i * 1.7f;
                basePos += new Vector3(Mathf.Cos(angle) * 2.2f, 0f, Mathf.Sin(angle) * 2.2f);
            }

            GameObject prefab = ChoosePrefabForWave(wave, i, count);
            if (prefab == null) continue;

            Vector3 spawnPos = basePos;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - basePos.y) <= 1.5f)
            {
                spawnPos = hit.position;
            }

            GameObject enemy = Instantiate(prefab, spawnPos, Quaternion.identity, squadContainer);
            enemy.name = $"SWAT_R{wave}_{i + 1}";

            // Escalar ligeramente salud en Ronda 3 para sensación de oleada final
            if (wave >= 3)
            {
                EnemyHealth eh = enemy.GetComponent<EnemyHealth>();
                if (eh != null)
                {
                    eh.maxSalud = Mathf.Round(eh.maxSalud * 1.15f);
                    eh.salud = eh.maxSalud;
                    eh.coinReward += 1;
                }
            }

            aliveEnemies++;
        }
    }

    private GameObject ChoosePrefabForWave(int wave, int index, int total)
    {
        if (wave == 2)
        {
            if (index == total - 1 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
            if (index >= 3 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
            return smgEnemyPrefab ?? rifleEnemyPrefab ?? sniperEnemyPrefab;
        }
        else if (wave >= 3)
        {
            if (index >= total - 2 && sniperEnemyPrefab != null) return sniperEnemyPrefab;
            if (index >= 2 && rifleEnemyPrefab != null) return rifleEnemyPrefab;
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
            GameManager.Instance.AddBonusTime(30f);
            GameManager.Instance.ShowMessage(
                "¡TODAS LAS OLEADAS DESPEJADAS! (+30s)\nSube al Helicóptero de la Cima y pulsa E para conquistar la base",
                5f
            );
        }
    }

    private void UpdateHUD()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.UpdateWaveHUD(currentWave, totalWaves, aliveEnemies, extractionReady);
    }
}
