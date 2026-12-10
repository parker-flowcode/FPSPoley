using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    public float range = 4f;
    public LayerMask interactableLayer;

    private WeaponManager weaponManager;

    void Start()
    {
        weaponManager = GetComponentInParent<WeaponManager>();
        if (weaponManager == null)
            weaponManager = FindFirstObjectByType<WeaponManager>();
    }

    void Update()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
        {
            GameManager.Instance.SetInteractPrompt(string.Empty);
            return;
        }

        Transform rayOrigin = Camera.main != null ? Camera.main.transform : transform;
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        Debug.DrawRay(ray.origin, ray.direction * range, Color.red);

        if (Physics.Raycast(ray, out RaycastHit hit, range, interactableLayer, QueryTriggerInteraction.Collide))
        {
            DepositBox box = hit.collider.GetComponentInParent<DepositBox>();
            if (box != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt("Pulsa E: Guardar monedas en el Refugio");

                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                    box.DepositCoins();
                return;
            }

            WeaponShopStand stand = hit.collider.GetComponentInParent<WeaponShopStand>();
            if (stand != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(stand.GetPrompt(weaponManager));

                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                    stand.Interact(weaponManager);
                return;
            }

            SummitExtractionZone extraction = hit.collider.GetComponentInParent<SummitExtractionZone>();
            if (extraction != null)
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.SetInteractPrompt(extraction.GetPrompt());

                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                    extraction.Interact();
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
