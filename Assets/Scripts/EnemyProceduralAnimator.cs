using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Animación procedural avanzada sobre el esqueleto Rigify/Humanoid del SWAT:
/// - Nunca modifica Hips.localPosition (el Root del FBX tiene escala 100x y rotación -90°!).
/// - Caminar/correr con cadencia natural, apuntado a dos manos y retroceso al disparar.
/// - Reacciones expresivas al recibir impactos (sacudida de torso/cabeza/hombros y golpe seco en headshot).
/// - Animación articulada completa de muerte (rodillas ceden, cabeza se echa atrás, brazos caen flácidos,
///   arma cae rodando al suelo y el cuerpo se desploma de forma natural antes de desaparecer).
/// </summary>
[DefaultExecutionOrder(50)]
public class EnemyProceduralAnimator : MonoBehaviour
{
    [Header("Referencias")]
    public Transform weaponMount;

    [Header("Ajustes de Animación")]
    public float strideFrequency = 2.6f;
    public float maxLegSwingDegrees = 32f;
    public float maxKneeBendDegrees = 44f;
    public float bodyBobMeters = 0.04f;
    public float recoilRecoverySpeed = 8f;

    private EnemyAI enemyAI;
    private NavMeshAgent agent;
    private Transform swatModelRoot;
    private Vector3 swatModelBaseLocalPos;

    // Huesos del rig SWAT
    private Transform spine01;
    private Transform spine02;
    private Transform spine03;
    private Transform head;

    private Transform shoulderL;
    private Transform elbowL;
    private Transform handL;

    private Transform shoulderR;
    private Transform elbowR;
    private Transform handR;

    private Transform thighL;
    private Transform shinL;
    private Transform footL;

    private Transform thighR;
    private Transform shinR;
    private Transform footR;

    private readonly List<Transform> trackedBones = new List<Transform>();
    private readonly List<Quaternion> bindLocalRots = new List<Quaternion>();

    private Vector3 lastWorldPos;
    private float walkPhase = 0f;
    private float smoothedSpeed = 0f;
    private float aimWeight = 0f;
    private float recoilKick = 0f;
    private float hitFlinch = 0f;
    private bool hitWasHeadshot = false;
    private float hitSideSign = 1f;
    private float idleOffset;
    private bool initialized = false;

    // Estado de animación articulada de muerte (0 traspasos de suelo ni muros!)
    private bool isDying = false;
    private float deathElapsed = 0f;
    private bool deathByHeadshot = false;
    private float deathSideSign = 1f;
    private Quaternion deathStartRootRot;
    private Quaternion deathTargetRootRot;
    private Vector3 deathStartRootPos;
    private Vector3 deathSlideOffset;
    private Vector3 deathInitialScale = Vector3.one;
    private Vector3 deathDropWeaponStartPos;
    private Quaternion deathDropWeaponStartRot;
    private Vector3 deathDropWeaponVelocity;
    private float deathGroundY;
    private bool deathPuffSpawned = false;

    public bool IsDying => isDying;
    public bool CanAnimateDeath => enabled && initialized;

    void Start()
    {
        enemyAI = GetComponent<EnemyAI>();
        agent = GetComponent<NavMeshAgent>();
        lastWorldPos = transform.position;
        idleOffset = Random.Range(0f, 10f);

        swatModelRoot = transform.Find("SWAT_Model");
        if (swatModelRoot != null)
            swatModelBaseLocalPos = swatModelRoot.localPosition;

        if (weaponMount == null)
        {
            Transform found = transform.Find("EnemyWeapon");
            if (found != null) weaponMount = found;
        }

        Animator anim = GetComponentInChildren<Animator>(true);
        CacheBones(anim);
        if (anim != null && anim.runtimeAnimatorController == null)
            anim.enabled = false;

        initialized = shoulderR != null && elbowR != null && handR != null;
        if (initialized)
        {
            ApplyPoseFrame(0f, false);
        }
    }

    private void ApplyPoseFrame(float moveNorm, bool isAttacking)
    {
        for (int i = 0; i < trackedBones.Count; i++)
            trackedBones[i].localRotation = bindLocalRots[i];

        AnimateLegs(moveNorm, isAttacking);
        AnimateBodyAndHead(moveNorm, isAttacking);
        Vector3 aimDir = ComputeAimDirection(isAttacking);
        AnimateArmsAndWeapon(aimDir, moveNorm);
    }

    public void TriggerShootRecoil()
    {
        recoilKick = 1f;
    }

    public void TriggerHitFlinch(bool isHeadshot = false)
    {
        hitFlinch = isHeadshot ? 1.35f : 1.0f;
        hitWasHeadshot = isHeadshot;
        hitSideSign = Random.value > 0.5f ? 1f : -1f;
    }

    /// <summary>
    /// Inicia la animación articulada multi-hueso de desplome sobre el suelo real
    /// comprobando muros y bordes para no traspasar NUNCA suelos ni paredes.
    /// </summary>
    public void StartArticulatedDeath(bool byHeadshot)
    {
        if (isDying) return;
        isDying = true;
        deathElapsed = 0f;
        deathPuffSpawned = false;
        deathByHeadshot = byHeadshot;
        deathSideSign = Random.value > 0.5f ? 1f : -1f;
        deathStartRootRot = transform.rotation;
        deathStartRootPos = transform.position;
        deathInitialScale = transform.localScale;

        // 1. Medir la altura REAL del suelo firme bajo los pies (nunca hundirse por debajo!)
        deathGroundY = SampleSolidFloorY(transform.position);
        deathStartRootPos.y = deathGroundY;

        // 2. Comprobar qué dirección alrededor del soldado tiene espacio libre (sin muros ni vacío)
        float chosenPitch = byHeadshot ? -84f : -80f;
        float chosenRoll = deathSideSign * (byHeadshot ? 10f : 22f);
        float chosenYaw = deathSideSign * 14f;
        Vector3 slideDir = -transform.forward;
        float maxSlide = byHeadshot ? 0.32f : 0.20f;

        if (!IsFallDirectionClear(-transform.forward, deathGroundY))
        {
            if (IsFallDirectionClear(transform.right, deathGroundY))
            {
                // Caer hacia su costado derecho
                chosenPitch = -14f;
                chosenRoll = -82f;
                chosenYaw = 10f;
                slideDir = transform.right;
                maxSlide = 0.16f;
            }
            else if (IsFallDirectionClear(-transform.right, deathGroundY))
            {
                // Caer hacia su costado izquierdo
                chosenPitch = -14f;
                chosenRoll = 82f;
                chosenYaw = -10f;
                slideDir = -transform.right;
                maxSlide = 0.16f;
            }
            else if (IsFallDirectionClear(transform.forward, deathGroundY))
            {
                // Caer hacia delante si tiene un muro pegado detrás
                chosenPitch = 82f;
                chosenRoll = deathSideSign * 10f;
                chosenYaw = 0f;
                slideDir = transform.forward;
                maxSlide = 0.18f;
            }
            else
            {
                maxSlide = 0f;
            }
        }

        deathSlideOffset = slideDir.normalized * maxSlide;
        deathTargetRootRot = deathStartRootRot * Quaternion.Euler(chosenPitch, chosenYaw, chosenRoll);

        if (weaponMount != null)
        {
            deathDropWeaponStartPos = weaponMount.position;
            deathDropWeaponStartRot = weaponMount.rotation;
            deathDropWeaponVelocity = transform.right * (deathSideSign * 0.75f) + transform.up * (byHeadshot ? 1.0f : 0.45f) + transform.forward * 0.25f;
        }
    }

    private float SampleSolidFloorY(Vector3 worldPos)
    {
        RaycastHit[] hits = Physics.RaycastAll(worldPos + Vector3.up * 1.1f, Vector3.down, 4.5f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            if (hit.collider.GetComponentInParent<PlayerController>() != null) continue;
            return hit.point.y;
        }
        return worldPos.y;
    }

    private bool IsFallDirectionClear(Vector3 worldDir, float floorY)
    {
        Vector3 dir = new Vector3(worldDir.x, 0f, worldDir.z);
        if (dir.sqrMagnitude < 0.001f) return false;
        dir.Normalize();

        // Comprobar que no hay muro/caja/pilar a menos de 1.55m en la dirección de caída
        Vector3 waistOrigin = new Vector3(transform.position.x, floorY + 0.85f, transform.position.z);
        RaycastHit[] wallHits = Physics.RaycastAll(waistOrigin, dir, 1.55f, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in wallHits)
        {
            if (h.collider == null || h.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            return false;
        }

        // Comprobar que existe suelo firme donde va a apoyar la espalda/cabeza (no colgar en el aire!)
        Vector3 checkFloorPos = new Vector3(transform.position.x, floorY, transform.position.z) + dir * 1.25f;
        float farFloorY = SampleSolidFloorY(checkFloorPos);
        return Mathf.Abs(farFloorY - floorY) <= 0.45f;
    }

    private void CacheBones(Animator anim)
    {
        spine01 = GetBone(anim, HumanBodyBones.Spine, "Spine_01");
        spine02 = GetBone(anim, HumanBodyBones.Chest, "Spine_02");
        spine03 = GetBone(anim, HumanBodyBones.UpperChest, "Spine_03");
        head = GetBone(anim, HumanBodyBones.Head, "Head");

        shoulderL = GetBone(anim, HumanBodyBones.LeftUpperArm, "Shoulder_L");
        elbowL = GetBone(anim, HumanBodyBones.LeftLowerArm, "Elbow_L");
        handL = GetBone(anim, HumanBodyBones.LeftHand, "Hand_L");

        shoulderR = GetBone(anim, HumanBodyBones.RightUpperArm, "Shoulder_R");
        elbowR = GetBone(anim, HumanBodyBones.RightLowerArm, "Elbow_R");
        handR = GetBone(anim, HumanBodyBones.RightHand, "Hand_R");

        thighL = GetBone(anim, HumanBodyBones.LeftUpperLeg, "thigh_stretch.l");
        shinL = GetBone(anim, HumanBodyBones.LeftLowerLeg, "leg_stretch.l");
        footL = GetBone(anim, HumanBodyBones.LeftFoot, "foot.l");

        thighR = GetBone(anim, HumanBodyBones.RightUpperLeg, "thigh_stretch.r");
        shinR = GetBone(anim, HumanBodyBones.RightLowerLeg, "leg_stretch.r");
        footR = GetBone(anim, HumanBodyBones.RightFoot, "foot.r");

        RegisterBone(spine01);
        RegisterBone(spine02);
        RegisterBone(spine03);
        RegisterBone(head);
        RegisterBone(shoulderL);
        RegisterBone(elbowL);
        RegisterBone(handL);
        RegisterBone(shoulderR);
        RegisterBone(elbowR);
        RegisterBone(handR);
        RegisterBone(thighL);
        RegisterBone(shinL);
        RegisterBone(footL);
        RegisterBone(thighR);
        RegisterBone(shinR);
        RegisterBone(footR);
    }

    private Transform GetBone(Animator anim, HumanBodyBones humanBone, string fallbackName)
    {
        if (anim != null && anim.isHuman)
        {
            Transform t = anim.GetBoneTransform(humanBone);
            if (t != null) return t;
        }
        return FindChildRecursive(transform, fallbackName);
    }

    private Transform FindChildRecursive(Transform parent, string targetName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == targetName) return child;
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }

    private void RegisterBone(Transform bone)
    {
        if (bone != null && !trackedBones.Contains(bone))
        {
            trackedBones.Add(bone);
            bindLocalRots.Add(bone.localRotation);
        }
    }

    void LateUpdate()
    {
        if (!initialized) return;

        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        // 1. Restaurar rotaciones base cada frame (sin tocar NUNCA Hips.localPosition!)
        for (int i = 0; i < trackedBones.Count; i++)
            trackedBones[i].localRotation = bindLocalRots[i];

        // Si está ejecutando la animación articulada de muerte, animar desplome y caída del arma
        if (isDying)
        {
            UpdateArticulatedDeathPose(dt);
            return;
        }

        // 2. Medir velocidad horizontal REAL desde el desplazamiento en mundo + velocidad del NavMeshAgent
        Vector3 delta = transform.position - lastWorldPos;
        lastWorldPos = transform.position;
        delta.y = 0f;
        float displacedSpeed = delta.magnitude / dt;

        float agentSpeed = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped)
        {
            Vector3 v = agent.velocity;
            v.y = 0f;
            agentSpeed = v.magnitude;
        }

        float rawSpeed = Mathf.Clamp(Mathf.Max(displacedSpeed, agentSpeed), 0f, 4.2f);
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, rawSpeed, dt * 8f);

        float refMaxSpeed = enemyAI != null ? Mathf.Max(1.6f, enemyAI.chaseSpeed) : 3.2f;
        float moveNorm = Mathf.Clamp01(smoothedSpeed / refMaxSpeed);

        bool isAttacking = enemyAI != null && enemyAI.currentState == EnemyAI.EnemyState.Atacar;
        bool isChasing = enemyAI != null && enemyAI.currentState == EnemyAI.EnemyState.Perseguir;
        float targetAim = isAttacking ? 1f : (isChasing ? 0.65f : 0.15f);
        aimWeight = Mathf.Lerp(aimWeight, targetAim, dt * 7f);
        recoilKick = Mathf.MoveTowards(recoilKick, 0f, dt * recoilRecoverySpeed);
        hitFlinch = Mathf.MoveTowards(hitFlinch, 0f, dt * 4.8f);

        if (moveNorm > 0.05f)
            walkPhase += Mathf.Clamp(smoothedSpeed, 0.5f, 3.8f) * dt * strideFrequency;

        // 3. Animar piernas y ligero balanceo vertical en metros
        AnimateLegs(moveNorm, isAttacking);
        AnimateBodyAndHead(moveNorm, isAttacking);

        // 4. Apuntado real y agarre táctico a dos manos
        Vector3 aimDir = ComputeAimDirection(isAttacking);
        AnimateArmsAndWeapon(aimDir, moveNorm);
    }

    private void UpdateArticulatedDeathPose(float dt)
    {
        deathElapsed += dt;

        // Fase 1 (0..0.28s): rodillas ceden | Fase 2 (0.14..0.72s): desplome limpio SOBRE el suelo
        float buckle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(deathElapsed / 0.28f));
        float fallT = Mathf.Clamp01((deathElapsed - 0.14f) / 0.58f);
        float fallEase = fallT * fallT * (3f - 2f * fallT);
        float bounce = (deathElapsed >= 0.72f && deathElapsed <= 0.92f)
            ? Mathf.Sin(((deathElapsed - 0.72f) / 0.20f) * Mathf.PI) * 4.0f
            : 0f;

        // Fase 3 (2.25s..2.58s): desvanecimiento limpio en el sitio con nube de ceniza (NUNCA se hunde por el suelo!)
        if (deathElapsed >= 2.25f)
        {
            if (!deathPuffSpawned)
            {
                deathPuffSpawned = true;
                BloodFXManager.EnsureInstance().SpawnDeathDissolvePuff(transform.position, isMonster: false);
            }
            float vanishT = Mathf.Clamp01((deathElapsed - 2.25f) / 0.30f);
            float scaleFactor = Mathf.SmoothStep(1f, 0.01f, vanishT);
            transform.localScale = deathInitialScale * scaleFactor;
        }

        // Rotación del cuerpo al desplomarse hacia la dirección libre verificada
        Quaternion bounceRot = deathTargetRootRot * Quaternion.Euler(bounce, 0f, 0f);
        transform.rotation = Quaternion.Slerp(deathStartRootRot, bounceRot, fallEase);

        // Mantener el cuerpo SIEMPRE apoyado ENCIMA de deathGroundY (+0.15m al estar tumbado = cero traspaso de suelo!)
        float restingY = deathGroundY + Mathf.Lerp(0.0f, 0.16f, fallEase);
        transform.position = new Vector3(
            deathStartRootPos.x + deathSlideOffset.x * fallEase,
            restingY,
            deathStartRootPos.z + deathSlideOffset.z * fallEase
        );

        if (swatModelRoot != null)
        {
            // Solo bajar rodillas ligeramente mientras aún está de pie, volver a 0 al tocar el suelo
            float kneeDrop = -0.10f * buckle * (1f - fallEase);
            swatModelRoot.localPosition = swatModelBaseLocalPos + new Vector3(0f, kneeDrop, 0f);
        }

        // Torso y cabeza articulados: cabeza se echa atrás violentamente, pecho se arquea y luego reposa
        float headSnap = (deathByHeadshot ? -44f : -24f) * buckle;
        float headSide = deathSideSign * (deathByHeadshot ? 28f : 20f) * fallEase;
        float spineArch = Mathf.Lerp(-22f * buckle, 6f, fallEase);

        if (spine01 != null) RotateWorldAxis(spine01, transform.right, spineArch * 0.45f);
        if (spine02 != null)
        {
            RotateWorldAxis(spine02, transform.right, spineArch * 0.55f);
            RotateWorldAxis(spine02, transform.forward, deathSideSign * 12f * fallEase);
        }
        if (spine03 != null) RotateWorldAxis(spine03, transform.right, headSnap * 0.3f);
        if (head != null)
        {
            RotateWorldAxis(head, transform.right, headSnap);
            RotateWorldAxis(head, transform.up, headSide);
        }

        // Piernas doblándose orgánicamente (una rodilla flexionada, la otra estirada)
        if (thighL != null && shinL != null && footL != null && thighR != null && shinR != null && footR != null)
        {
            float lThigh = Mathf.Lerp(0.55f, 0.34f, fallEase);
            float lKnee = Mathf.Lerp(1.05f, 0.62f, fallEase);
            float rThigh = Mathf.Lerp(0.35f, 0.14f, fallEase);
            float rKnee = Mathf.Lerp(0.75f, 0.25f, fallEase);

            Vector3 tDirL = transform.TransformDirection(new Vector3(-0.18f * fallEase, -Mathf.Cos(lThigh), Mathf.Sin(lThigh)));
            Vector3 sDirL = transform.TransformDirection(new Vector3(-0.22f * fallEase, -Mathf.Cos(lThigh - lKnee), Mathf.Sin(lThigh - lKnee)));
            AimBoneToward(thighL, shinL, tDirL);
            AimBoneToward(shinL, footL, sDirL);

            Vector3 tDirR = transform.TransformDirection(new Vector3(0.22f * fallEase, -Mathf.Cos(rThigh), Mathf.Sin(rThigh)));
            Vector3 sDirR = transform.TransformDirection(new Vector3(0.18f * fallEase, -Mathf.Cos(rThigh - rKnee), Mathf.Sin(rThigh - rKnee)));
            AimBoneToward(thighR, shinR, tDirR);
            AimBoneToward(shinR, footR, sDirR);
        }

        // Brazos flácidos cayendo abiertos a los lados del cuerpo
        if (shoulderR != null && elbowR != null && handR != null)
        {
            Vector3 rArm = transform.TransformDirection(Vector3.Lerp(new Vector3(0.55f, -0.35f, 0.65f), new Vector3(0.85f, -0.45f, 0.18f), fallEase));
            Vector3 rFore = transform.TransformDirection(Vector3.Lerp(new Vector3(0.60f, -0.20f, 0.70f), new Vector3(0.75f, -0.60f, 0.30f), fallEase));
            AimBoneToward(shoulderR, elbowR, rArm);
            AimBoneToward(elbowR, handR, rFore);
        }
        if (shoulderL != null && elbowL != null && handL != null)
        {
            Vector3 lArm = transform.TransformDirection(Vector3.Lerp(new Vector3(-0.55f, -0.30f, 0.65f), new Vector3(-0.82f, -0.35f, 0.32f), fallEase));
            Vector3 lFore = transform.TransformDirection(Vector3.Lerp(new Vector3(-0.45f, -0.25f, 0.75f), new Vector3(-0.68f, -0.58f, 0.45f), fallEase));
            AimBoneToward(shoulderL, elbowL, lArm);
            AimBoneToward(elbowL, handL, lFore);
        }

        // Arma 3D se suelta y reposa limpiamente SOBRE el suelo (deathGroundY + 0.06m)
        if (weaponMount != null)
        {
            float wt = Mathf.Min(deathElapsed, 1.4f);
            float floorWeaponY = deathGroundY + 0.06f;
            Vector3 pos = deathDropWeaponStartPos + deathDropWeaponVelocity * wt + 0.5f * Vector3.down * 11.5f * wt * wt;
            if (pos.y < floorWeaponY)
            {
                pos.y = floorWeaponY;
                float tHit = Mathf.Clamp(wt, 0.01f, 0.45f);
                pos.x = deathDropWeaponStartPos.x + deathDropWeaponVelocity.x * tHit;
                pos.z = deathDropWeaponStartPos.z + deathDropWeaponVelocity.z * tHit;
            }
            weaponMount.position = pos;
            float spinT = Mathf.Clamp01(deathElapsed / 0.52f);
            weaponMount.rotation = deathDropWeaponStartRot * Quaternion.Euler(20f * spinT, 55f * deathSideSign * spinT, 88f * deathSideSign * spinT);
        }
    }

    private void AnimateLegs(float moveNorm, bool isAttacking)
    {
        if (thighL == null || shinL == null || footL == null || thighR == null || shinR == null || footR == null)
            return;

        if (moveNorm > 0.06f)
        {
            float swingAmp = maxLegSwingDegrees * Mathf.Lerp(0.4f, 1f, moveNorm) * Mathf.Deg2Rad;
            float kneeAmp = maxKneeBendDegrees * Mathf.Lerp(0.45f, 1f, moveNorm) * Mathf.Deg2Rad;

            ApplyLegPose(thighL, shinL, footL, walkPhase, swingAmp, kneeAmp);
            ApplyLegPose(thighR, shinR, footR, walkPhase + Mathf.PI, swingAmp, kneeAmp);
        }
        else
        {
            float flinchDip = hitFlinch * 0.16f;
            float stanceL = (isAttacking ? 9f : 3f) * Mathf.Deg2Rad + flinchDip;
            float stanceR = (isAttacking ? -10f : -3f) * Mathf.Deg2Rad - flinchDip * 0.6f;
            float kneeFlex = (isAttacking ? 10f : 3f) * Mathf.Deg2Rad + flinchDip * 1.4f;

            Vector3 thighDirL = transform.TransformDirection(new Vector3(-0.04f, -Mathf.Cos(stanceL), Mathf.Sin(stanceL)));
            Vector3 shinDirL = transform.TransformDirection(new Vector3(-0.04f, -Mathf.Cos(stanceL - kneeFlex), Mathf.Sin(stanceL - kneeFlex)));
            AimBoneToward(thighL, shinL, thighDirL);
            AimBoneToward(shinL, footL, shinDirL);

            Vector3 thighDirR = transform.TransformDirection(new Vector3(0.04f, -Mathf.Cos(stanceR), Mathf.Sin(stanceR)));
            Vector3 shinDirR = transform.TransformDirection(new Vector3(0.04f, -Mathf.Cos(stanceR - kneeFlex), Mathf.Sin(stanceR - kneeFlex)));
            AimBoneToward(thighR, shinR, thighDirR);
            AimBoneToward(shinR, footR, shinDirR);
        }
    }

    private void ApplyLegPose(Transform thigh, Transform shin, Transform foot, float phase, float swingAmp, float kneeAmp)
    {
        float thighAngle = Mathf.Sin(phase) * swingAmp;
        float kneeBend = Mathf.Clamp01(-Mathf.Cos(phase)) * kneeAmp + 0.06f;
        float shinAngle = thighAngle - kneeBend;

        Vector3 thighDir = transform.TransformDirection(new Vector3(0f, -Mathf.Cos(thighAngle), Mathf.Sin(thighAngle)));
        Vector3 shinDir = transform.TransformDirection(new Vector3(0f, -Mathf.Cos(shinAngle), Mathf.Sin(shinAngle)));

        AimBoneToward(thigh, shin, thighDir);
        AimBoneToward(shin, foot, shinDir);
    }

    private void AnimateBodyAndHead(float moveNorm, bool isAttacking)
    {
        float breath = Mathf.Sin(Time.time * 2.4f + idleOffset);
        float walkBob = moveNorm > 0.06f ? Mathf.Abs(Mathf.Sin(walkPhase)) * bodyBobMeters * moveNorm : 0f;
        float flinchDipY = -hitFlinch * 0.055f;

        if (swatModelRoot != null)
        {
            swatModelRoot.localPosition = swatModelBaseLocalPos + new Vector3(0f, walkBob + flinchDipY, -hitFlinch * 0.06f);
        }

        float flinchBack = hitFlinch * (hitWasHeadshot ? 24f : 28f);
        float forwardLean = Mathf.Lerp(2f, 7f, moveNorm) + (isAttacking ? 4f : 0f) - recoilKick * 6f - flinchBack;
        float torsoYaw = (isAttacking ? -9f : Mathf.Sin(walkPhase) * 4f * moveNorm) + hitFlinch * hitSideSign * 18f;
        float flinchRoll = hitFlinch * hitSideSign * 15f;

        if (spine01 != null)
            RotateWorldAxis(spine01, transform.right, forwardLean * 0.45f);

        if (spine02 != null)
        {
            RotateWorldAxis(spine02, transform.right, forwardLean * 0.55f + breath * 1.2f);
            RotateWorldAxis(spine02, transform.up, torsoYaw);
            if (hitFlinch > 0.01f)
                RotateWorldAxis(spine02, transform.forward, flinchRoll);
        }

        if (spine03 != null && (recoilKick > 0.01f || hitFlinch > 0.01f))
            RotateWorldAxis(spine03, transform.right, -recoilKick * 7f - hitFlinch * 15f);

        if (head != null)
        {
            float patrolScanYaw = (!isAttacking && aimWeight < 0.35f) ? Mathf.Sin(Time.time * 0.85f + idleOffset) * 22f : 0f;
            float headHitPitch = -hitFlinch * (hitWasHeadshot ? 42f : 18f);
            float headHitYaw = hitFlinch * hitSideSign * (hitWasHeadshot ? 28f : 12f);

            RotateWorldAxis(head, transform.up, -torsoYaw * 0.85f + patrolScanYaw + headHitYaw);
            if (Mathf.Abs(headHitPitch) > 0.05f)
                RotateWorldAxis(head, transform.right, headHitPitch);

            if (isAttacking && enemyAI != null && enemyAI.player != null)
            {
                Vector3 toPlayer = (enemyAI.player.position + Vector3.up * 0.8f) - head.position;
                float horiz = new Vector2(toPlayer.x, toPlayer.z).magnitude;
                float pitch = Mathf.Clamp(-Mathf.Atan2(toPlayer.y, Mathf.Max(0.2f, horiz)) * Mathf.Rad2Deg, -26f, 26f);
                RotateWorldAxis(head, transform.right, pitch * 0.6f);
            }
        }
    }

    private Vector3 ComputeAimDirection(bool isAttacking)
    {
        float pitchDeg = Mathf.Lerp(-20f, -3f, aimWeight);

        if (isAttacking && enemyAI != null && enemyAI.player != null)
        {
            Vector3 origin = transform.position + Vector3.up * 1.38f;
            Vector3 toTarget = (enemyAI.player.position + Vector3.up * 0.5f) - origin;
            float horiz = new Vector2(toTarget.x, toTarget.z).magnitude;
            pitchDeg = Mathf.Clamp(Mathf.Atan2(toTarget.y, Mathf.Max(0.2f, horiz)) * Mathf.Rad2Deg, -35f, 40f);
        }

        float finalPitch = pitchDeg + recoilKick * 8f + hitFlinch * 14f;
        Vector3 dir = Quaternion.AngleAxis(-finalPitch, transform.right) * transform.forward;
        if (hitFlinch > 0.01f)
            dir = Quaternion.AngleAxis(hitFlinch * hitSideSign * 14f, transform.up) * dir;
        return dir.normalized;
    }

    private void AnimateArmsAndWeapon(Vector3 aimDir, float moveNorm)
    {
        float walkSway = Mathf.Sin(walkPhase) * 0.02f * moveNorm;
        Vector3 recoilOffset = -aimDir * (recoilKick * 0.08f + hitFlinch * 0.07f) + transform.up * (hitFlinch * 0.06f);

        Vector3 gripLocal = Vector3.Lerp(
            new Vector3(0.20f, 1.15f, 0.34f + walkSway),
            new Vector3(0.18f, 1.32f, 0.40f),
            aimWeight
        );
        Vector3 gripWorld = transform.TransformPoint(gripLocal) + recoilOffset;
        Vector3 foregripWorld = gripWorld + aimDir * 0.28f - transform.right * 0.05f;

        Vector3 rightUpperDir = transform.TransformDirection(Vector3.Lerp(
            new Vector3(0.22f, -0.78f, 0.58f),
            new Vector3(0.26f, -0.45f, 0.85f),
            aimWeight
        ));
        AimBoneToward(shoulderR, elbowR, rightUpperDir);
        AimBoneToward(elbowR, handR, (gripWorld - elbowR.position).normalized);

        if (shoulderL != null && elbowL != null && handL != null)
        {
            Vector3 leftUpperDir = transform.TransformDirection(Vector3.Lerp(
                new Vector3(-0.12f, -0.72f, 0.68f),
                new Vector3(0.08f, -0.42f, 0.90f),
                aimWeight
            ));
            AimBoneToward(shoulderL, elbowL, leftUpperDir);
            AimBoneToward(elbowL, handL, (foregripWorld - elbowL.position).normalized);
        }

        if (weaponMount != null)
        {
            weaponMount.position = handR.position + aimDir * 0.04f + transform.up * 0.03f;
            weaponMount.rotation = Quaternion.LookRotation(aimDir, transform.up);
        }
    }

    private static void AimBoneToward(Transform bone, Transform childBone, Vector3 desiredWorldDir)
    {
        if (bone == null || childBone == null || desiredWorldDir.sqrMagnitude < 0.0001f)
            return;

        Vector3 currentDir = childBone.position - bone.position;
        if (currentDir.sqrMagnitude < 0.0001f) return;

        Quaternion delta = Quaternion.FromToRotation(currentDir.normalized, desiredWorldDir.normalized);
        bone.rotation = delta * bone.rotation;
    }

    private static void RotateWorldAxis(Transform bone, Vector3 worldAxis, float degrees)
    {
        if (bone == null || Mathf.Abs(degrees) < 0.001f) return;
        bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
    }
}
