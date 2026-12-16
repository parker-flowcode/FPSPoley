using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controlador FPS con física ágil y realista: aceleración suave, gravedad de FPS (-26),
/// salto con Coyote Time y Jump Buffer, bajada suave por rampas y agachado limpio con cámara.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Movimiento FPS")]
    public CharacterController controller;
    public float walkSpeed = 7.5f;
    public float sprintSpeed = 11.5f;
    public float crouchSpeed = 4.2f;
    public float groundAcceleration = 16f;
    public float airAcceleration = 6f;

    [Header("Salto y Gravedad")]
    public float jumpHeight = 1.55f;
    public float gravity = -26f;
    public float coyoteTime = 0.12f;
    public float jumpBufferTime = 0.12f;

    [Header("Agacharse (Tecla Q)")]
    public float standingHeight = 1.8f;
    public float crouchHeight = 1.0f;
    public float crouchTransitionSpeed = 12f;
    public Transform cameraRoot;

    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private float coyoteTimer;
    private float jumpBufferTimer;
    private float initialControllerBottomY;
    private float standingCameraLocalY;
    private bool cameraRootCached = false;
    private bool wasGrounded = true;
    private float lastAirVerticalVelocity = 0f;
    private float stepDistanceAccum = 0f;
    private float landingCameraDip = 0f;

    public float HorizontalSpeed => new Vector2(horizontalVelocity.x, horizontalVelocity.z).magnitude;
    public bool IsGrounded => controller != null && controller.isGrounded;
    public bool IsSprinting { get; private set; }
    public bool IsCrouching { get; private set; }

    void Start()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        if (controller != null)
        {
            standingHeight = Mathf.Max(1.4f, controller.height);
            initialControllerBottomY = controller.center.y - controller.height * 0.5f;
            controller.slopeLimit = 48f;
            controller.stepOffset = 0.45f;
        }

        if (cameraRoot == null)
        {
            Transform found = transform.Find("CameraRoot");
            if (found != null) cameraRoot = found;
        }

        if (cameraRoot != null)
        {
            standingCameraLocalY = cameraRoot.localPosition.y;
            cameraRootCached = true;
        }

        if (GameManager.Instance == null || GameManager.Instance.IsGameplayActive)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        if (controller == null) return;

        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
            return;

        float dt = Time.deltaTime;
        bool isGrounded = controller.isGrounded;

        if (isGrounded)
        {
            if (!wasGrounded && lastAirVerticalVelocity < -4.5f)
            {
                float impactSpeed = Mathf.Abs(lastAirVerticalVelocity);
                landingCameraDip = Mathf.Clamp(impactSpeed * 0.012f, 0.04f, 0.16f);
                SoundManager.Instance?.PlayLand(impactSpeed);
            }

            coyoteTimer = coyoteTime;
            // Mantener pegado a las rampas al bajar (evita micro-rebotes)
            if (verticalVelocity < 0f)
                verticalVelocity = -6f;
        }
        else
        {
            lastAirVerticalVelocity = verticalVelocity;
            coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
        }
        wasGrounded = isGrounded;

        // Si la cabeza choca con un techo, anular impulso ascendente
        if ((controller.collisionFlags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
        }

        // Lectura de entrada (Nuevo Input System)
        float inputX = 0f;
        float inputZ = 0f;
        bool wantsSprint = false;
        bool wantsCrouch = false;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) inputZ += 1f;
            if (Keyboard.current.sKey.isPressed) inputZ -= 1f;
            if (Keyboard.current.aKey.isPressed) inputX -= 1f;
            if (Keyboard.current.dKey.isPressed) inputX += 1f;

            wantsSprint = Keyboard.current.leftShiftKey.isPressed && inputZ > 0.1f;
            wantsCrouch = Keyboard.current.qKey.isPressed || Keyboard.current.leftCtrlKey.isPressed;

            if (Keyboard.current.spaceKey.wasPressedThisFrame &&
                Time.unscaledTime - TutorialManager.LastClosedUnscaledTime > 0.14f)
                jumpBufferTimer = jumpBufferTime;
            else
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - dt);
        }

        // Agacharse suavemente manteniendo los pies fijos al suelo y comprobando techo al levantarse
        bool isCrouching = UpdateCrouch(wantsCrouch, dt);
        IsCrouching = isCrouching;
        IsSprinting = wantsSprint && !isCrouching && isGrounded && HorizontalSpeed > walkSpeed * 0.75f;

        // Velocidad horizontal objetivo con aceleración realista en suelo/aire
        Vector3 moveDir = (transform.right * inputX + transform.forward * inputZ);
        if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

        float speedMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.SpeedMultiplier : 1f;
        float targetSpeed = (isCrouching ? crouchSpeed : (wantsSprint ? sprintSpeed : walkSpeed)) * speedMult;
        Vector3 targetHorizVel = moveDir * targetSpeed;
        float accel = isGrounded ? groundAcceleration : airAcceleration;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetHorizVel, accel * targetSpeed * dt * 0.45f + accel * dt);

        // Pasos realistas sincronizados con distancia recorrida en el suelo
        float horizSpeed = HorizontalSpeed;
        if (isGrounded && horizSpeed > 0.7f)
        {
            float strideDist = isCrouching ? 1.55f : (IsSprinting ? 2.45f : 1.95f);
            stepDistanceAccum += horizSpeed * dt;
            if (stepDistanceAccum >= strideDist)
            {
                stepDistanceAccum = 0f;
                SoundManager.Instance?.PlayFootstep(IsSprinting, isCrouching);
            }
        }
        else
        {
            stepDistanceAccum = Mathf.Min(stepDistanceAccum, 0.8f);
        }

        if (GameManager.Instance != null)
            GameManager.Instance.SetCrosshairMovementSpread(Mathf.Clamp01(horizSpeed / sprintSpeed));

        // Salto reactivo con Coyote Time + Jump Buffer + mejora de Botas Tácticas
        if (jumpBufferTimer > 0f && coyoteTimer > 0f)
        {
            float jumpMult = PlayerUpgrades.Instance != null ? PlayerUpgrades.Instance.JumpMultiplier : 1f;
            verticalVelocity = Mathf.Sqrt(jumpHeight * jumpMult * -2f * gravity);
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            SoundManager.Instance?.PlayJump();
        }

        // Gravedad firme de FPS (caída ligeramente más ágil para sensación precisa)
        float gravScale = verticalVelocity < 0f ? 1.15f : 1f;
        verticalVelocity += gravity * gravScale * dt;
        verticalVelocity = Mathf.Max(verticalVelocity, -35f);

        Vector3 totalMove = horizontalVelocity + Vector3.up * verticalVelocity;
        controller.Move(totalMove * dt);
    }

    private bool UpdateCrouch(bool wantsCrouch, float dt)
    {
        float targetHeight = wantsCrouch ? crouchHeight : standingHeight;

        // Comprobar si hay techo encima antes de permitir levantarse (ignorando colliders propios)
        if (!wantsCrouch && controller.height < standingHeight - 0.05f)
        {
            float checkDist = standingHeight - controller.height + 0.15f;
            Vector3 origin = transform.position + controller.center + Vector3.up * (controller.height * 0.5f - controller.radius);
            RaycastHit[] ceilingHits = Physics.SphereCastAll(origin, controller.radius * 0.85f, Vector3.up, checkDist, ~0, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit ch in ceilingHits)
            {
                if (ch.collider != null && !ch.transform.IsChildOf(transform))
                {
                    targetHeight = crouchHeight;
                    break;
                }
            }
        }

        float newHeight = Mathf.Lerp(controller.height, targetHeight, dt * crouchTransitionSpeed);
        controller.height = newHeight;
        controller.center = new Vector3(0f, initialControllerBottomY + newHeight * 0.5f, 0f);

        landingCameraDip = Mathf.MoveTowards(landingCameraDip, 0f, dt * 1.1f);

        if (cameraRootCached && cameraRoot != null)
        {
            float heightDelta = standingHeight - newHeight;
            Vector3 camPos = cameraRoot.localPosition;
            camPos.y = standingCameraLocalY - heightDelta * 0.85f - landingCameraDip;
            cameraRoot.localPosition = camPos;
        }

        return newHeight < (standingHeight + crouchHeight) * 0.5f;
    }

    /// <summary>
    /// Limpia velocidades acumuladas e inputs de salto (al reaparecer o salir de ascensor/cinemática).
    /// </summary>
    public void ResetMovementState()
    {
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
        lastAirVerticalVelocity = 0f;
        coyoteTimer = 0f;
        jumpBufferTimer = 0f;
        stepDistanceAccum = 0f;
        wasGrounded = controller != null && controller.isGrounded;
    }
}
