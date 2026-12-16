using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    public float range = 4f;
    public LayerMask interactableLayer;

    private WeaponManager weaponManager;
    private Camera cachedMainCamera;

    void Start()
    {
        weaponManager = GetComponentInParent<WeaponManager>();
        if (weaponManager == null)
            weaponManager = FindFirstObjectByType<WeaponManager>();
        cachedMainCamera = Camera.main;
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
        {
            GameManager.Instance.SetInteractPrompt(string.Empty);
            return;
        }

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        Transform rayOrigin = cachedMainCamera != null ? cachedMainCamera.transform : transform;
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        Debug.DrawRay(ray.origin, ray.direction * range, Color.red);

        RaycastHit[] hits = Physics.RaycastAll(ray, range, interactableLayer, QueryTriggerInteraction.Collide);
        if (hits.Length > 1)
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        bool ePressed = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform.root))
                continue;

            DepositBox box = hit.collider.GetComponentInParent<DepositBox>();
            if (box != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt("Pulsa E: Guardar monedas en el Refugio");

                if (ePressed)
                    box.DepositCoins();
                return;
            }

            WeaponShopStand stand = hit.collider.GetComponentInParent<WeaponShopStand>();
            if (stand != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(stand.GetPrompt(weaponManager));

                if (ePressed)
                    stand.Interact(weaponManager);
                return;
            }

            SummitExtractionZone extraction = hit.collider.GetComponentInParent<SummitExtractionZone>();
            if (extraction != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(extraction.GetPrompt());

                if (ePressed)
                    extraction.Interact();
                return;
            }

            LootChest chest = hit.collider.GetComponentInParent<LootChest>();
            if (chest != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(chest.GetPrompt());

                if (ePressed)
                    chest.Interact(gameObject);
                return;
            }

            UpgradeShopStand upgradeStand = hit.collider.GetComponentInParent<UpgradeShopStand>();
            if (upgradeStand != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(upgradeStand.GetPrompt());

                if (ePressed)
                    upgradeStand.Interact();
                return;
            }
        }

        // Si el jugador ya está junto al Helicóptero de la Cima, permitir interacción directa con E
        if (SummitExtractionZone.ActivePlayerInsideZone != null)
        {
            SummitExtractionZone zone = SummitExtractionZone.ActivePlayerInsideZone;
            if (GameManager.Instance != null)
                GameManager.Instance.SetInteractPrompt(zone.GetPrompt());

            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                zone.Interact();
            return;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.SetInteractPrompt(string.Empty);
    }
}
