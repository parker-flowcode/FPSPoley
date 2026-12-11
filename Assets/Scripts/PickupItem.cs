using System.Collections;
using UnityEngine;

/// <summary>
/// Objeto recogible en el mapa: Botiquín (recupera salud) o Caja de Suministros
/// (recarga munición de armas y añade granadas RGD-5). Recogida cilíndrica amplia y respawn.
/// </summary>
public class PickupItem : MonoBehaviour
{
    public enum PickupType
    {
        Botiquin,
        MunicionYGranada
    }

    [Header("Configuración")]
    public PickupType pickupType = PickupType.Botiquin;
    public float healAmount = 45f;
    public int grenadeAmount = 1;
    public float respawnTime = 22f;
    public float pickupRange = 2.4f;

    [Header("Animación Visual")]
    public float rotateSpeed = 60f;
    public float bobAmplitude = 0.12f;
    public float bobSpeed = 2.2f;

    [Header("Audio (opcional)")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 0.8f;

    private Collider[] colliders;
    private Renderer[] renderers;
    private Vector3 startPos;
    private Transform playerTransform;
    private CharacterController playerController;
    private bool isCollected = false;
    private float nextFullHintTime = 0f;

    void Awake()
    {
        colliders = GetComponentsInChildren<Collider>(true);
        renderers = GetComponentsInChildren<Renderer>(true);
        startPos = transform.position;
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

        transform.Rotate(Vector3.up * rotateSpeed * Time.deltaTime, Space.World);
        float offsetY = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
        transform.position = startPos + Vector3.up * offsetY;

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
                TryConsume(playerTransform.gameObject);
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isCollected) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive) return;

        if (!other.CompareTag("Player") && other.GetComponentInParent<PlayerController>() == null)
            return;

        TryConsume(other.gameObject);
    }

    private void TryConsume(GameObject playerObj)
    {
        bool consumed = false;

        if (pickupType == PickupType.Botiquin)
        {
            PlayerHealth health = playerObj.GetComponentInParent<PlayerHealth>();
            if (health != null)
            {
                bool healed = health.Curar(healAmount, stopBleeding: true);
                bool addedBandage = health.AddBandages(1);
                if (healed || addedBandage)
                {
                    consumed = true;
                    string extra = addedBandage ? " y +1 Venda" : "";
                    if (GameManager.Instance != null)
                        GameManager.Instance.ShowMessage($"Botiquín recogido (+{healAmount:0} Vida{extra})", 1.9f);
                }
                else if (Time.time >= nextFullHintTime && GameManager.Instance != null)
                {
                    nextFullHintTime = Time.time + 3.5f;
                    GameManager.Instance.ShowMessage("Salud y vendas al máximo", 1.2f);
                }
            }
        }
        else if (pickupType == PickupType.MunicionYGranada)
        {
            WeaponManager wm = playerObj.GetComponentInParent<WeaponManager>();
            PlayerGrenade pg = playerObj.GetComponentInParent<PlayerGrenade>();
            PlayerHealth health = playerObj.GetComponentInParent<PlayerHealth>();

            bool ammoRefilled = wm != null && wm.RefillAllWeaponsAmmo();
            bool grenadeAdded = pg != null && pg.AddGrenades(grenadeAmount);
            bool bandageAdded = health != null && health.AddBandages(1);

            if (ammoRefilled || grenadeAdded || bandageAdded)
            {
                consumed = true;
                string extra = bandageAdded ? " +1 Venda" : "";
                string msg = ammoRefilled && grenadeAdded
                    ? $"Suministros: munición llena, +{grenadeAmount} granada{extra}"
                    : (grenadeAdded ? $"Suministros: +{grenadeAmount} granada RGD-5{extra}" : $"Suministros: munición recargada{extra}");

                if (GameManager.Instance != null)
                    GameManager.Instance.ShowMessage(msg, 1.8f);
            }
            else if (Time.time >= nextFullHintTime && GameManager.Instance != null)
            {
                nextFullHintTime = Time.time + 3.5f;
                GameManager.Instance.ShowMessage("Munición, granadas y vendas al máximo", 1.2f);
            }
        }

        if (consumed)
        {
            if (pickupSound != null)
                AudioSource.PlayClipAtPoint(pickupSound, transform.position, pickupVolume);
            else if (pickupType == PickupType.Botiquin)
                SoundManager.Instance?.PlayMedkit();
            else
                SoundManager.Instance?.PlaySupplyPickup();

            StartCoroutine(RespawnRoutine());
        }
    }

    private IEnumerator RespawnRoutine()
    {
        isCollected = true;
        SetVisualsActive(false);

        yield return new WaitForSeconds(respawnTime);

        transform.position = startPos;
        SetVisualsActive(true);
        isCollected = false;
    }

    private void SetVisualsActive(bool active)
    {
        foreach (Collider col in colliders)
            if (col != null) col.enabled = active;

        foreach (Renderer rend in renderers)
            if (rend != null) rend.enabled = active;
    }
}
