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
        Transform rayOrigin = Camera.main != null ? Camera.main.transform : transform;
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        Debug.DrawRay(ray.origin, ray.direction * range, Color.red);

        if (Physics.Raycast(ray, out RaycastHit hit, range, interactableLayer))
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
        }

        if (GameManager.Instance != null)
            GameManager.Instance.SetInteractPrompt(string.Empty);
    }
}
