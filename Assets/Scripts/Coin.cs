using System.Collections;
using UnityEngine;

/// <summary>
/// Moneda coleccionable con recogida cilíndrica generosa (funciona independientemente del pivote),
/// atracción magnética suave y respawn automático.
/// </summary>
public class Coin : MonoBehaviour
{
    [Header("Configuración de Moneda")]
    public int value = 1;
    public float respawnTime = 5f;
    public float rotationSpeed = 100f;

    [Header("Rango de Recogida e Imán")]
    public float pickupRange = 2.2f;
    public float magnetRange = 4.4f;
    public float magnetSpeed = 18f;

    private Collider[] colliders;
    private Renderer[] renderers;
    private Vector3 initialPosition;
    private Transform playerTransform;
    private CharacterController playerController;
    private bool isCollected = false;

    void Awake()
    {
        colliders = GetComponentsInChildren<Collider>();
        renderers = GetComponentsInChildren<Renderer>();
        initialPosition = transform.position;
    }

    void Start()
    {
        FindPlayer();
    }

    private void FindPlayer()
    {
        if (playerTransform != null) return;
        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc != null)
        {
            playerTransform = pc.transform;
            playerController = pc.GetComponent<CharacterController>();
            return;
        }

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            playerTransform = p.transform;
            playerController = p.GetComponent<CharacterController>();
        }
    }

    void Update()
    {
        if (isCollected) return;

        transform.Rotate(Vector3.up * rotationSpeed * Time.deltaTime, Space.World);

        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        if (playerTransform == null)
            FindPlayer();

        if (playerTransform != null)
        {
            Vector3 playerMid = playerController != null
                ? playerTransform.TransformPoint(playerController.center)
                : playerTransform.position + Vector3.up * 0.6f;

            Vector3 diff = playerMid - transform.position;
            float horizDist = new Vector2(diff.x, diff.z).magnitude;
            float vertDist = Mathf.Abs(diff.y);

            if (horizDist <= pickupRange && vertDist <= 2.3f)
            {
                Collect();
                return;
            }

            if (horizDist <= magnetRange && vertDist <= 2.6f)
            {
                transform.position = Vector3.MoveTowards(transform.position, playerMid, magnetSpeed * Time.deltaTime);
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isCollected) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive) return;

        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerController>() != null)
            Collect();
    }

    private void Collect()
    {
        if (isCollected) return;

        if (GameManager.Instance != null)
            GameManager.Instance.AddCoin(value);

        SoundManager.Instance?.PlayCoinPickup();

        StartCoroutine(RespawnRoutine());
    }

    private IEnumerator RespawnRoutine()
    {
        isCollected = true;
        SetCoinActive(false);

        yield return new WaitForSeconds(respawnTime);

        transform.position = initialPosition;
        SetCoinActive(true);
        isCollected = false;
    }

    private void SetCoinActive(bool active)
    {
        foreach (Collider col in colliders)
            if (col != null) col.enabled = active;

        foreach (Renderer rend in renderers)
            if (rend != null) rend.enabled = active;
    }
}
