using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Animación procedural limpia sobre el esqueleto Rigify/Humanoid del SWAT:
/// - Nunca modifica Hips.localPosition (el Root del FBX tiene escala 100x y rotación -90°!).
/// - Usa el desplazamiento real en mundo para mover piernas con cadencia natural.
/// - Sujeta el arma a dos manos, apunta hacia el jugador y aplica retroceso al disparar.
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
    private float idleOffset;
    private bool initialized = false;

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
            // Aplicar postura táctica inicial en el Frame 0 (evita ver T-Pose durante el Menú de Inicio / Pausa!)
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

        // 2. Medir velocidad horizontal REAL desde el desplazamiento en mundo + velocidad del NavMeshAgent
        Vector3 delta = transform.position - lastWorldPos;
        lastWorldPos = transform.position;
        delta.y = 0f;
        float displacedSpeed = delta.magnitude / dt;

        float agentSpeed = 0f;
        if (agent != null && agent.enabled && !agent.isStopped)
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

        if (moveNorm > 0.05f)
            walkPhase += Mathf.Clamp(smoothedSpeed, 0.5f, 3.8f) * dt * strideFrequency;

        // 3. Animar piernas y ligero balanceo vertical en metros (escala 1:1 en SWAT_Model!)
        AnimateLegs(moveNorm, isAttacking);
        AnimateBodyAndHead(moveNorm, isAttacking);

        // 4. Apuntado real y agarre táctico a dos manos
        Vector3 aimDir = ComputeAimDirection(isAttacking);
        AnimateArmsAndWeapon(aimDir, moveNorm);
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
            float stanceL = isAttacking ? 9f * Mathf.Deg2Rad : 3f * Mathf.Deg2Rad;
            float stanceR = isAttacking ? -10f * Mathf.Deg2Rad : -3f * Mathf.Deg2Rad;
            float kneeFlex = isAttacking ? 10f * Mathf.Deg2Rad : 3f * Mathf.Deg2Rad;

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

        // Aplicar el ligero balanceo en SWAT_Model (escala 1:1 en metros, nunca en Hips!)
        if (swatModelRoot != null)
        {
            swatModelRoot.localPosition = swatModelBaseLocalPos + new Vector3(0f, walkBob, 0f);
        }

        float forwardLean = Mathf.Lerp(2f, 7f, moveNorm) + (isAttacking ? 4f : 0f) - recoilKick * 6f;
        float torsoYaw = isAttacking ? -9f : Mathf.Sin(walkPhase) * 4f * moveNorm;

        if (spine01 != null)
            RotateWorldAxis(spine01, transform.right, forwardLean * 0.45f);

        if (spine02 != null)
        {
            RotateWorldAxis(spine02, transform.right, forwardLean * 0.55f + breath * 1.2f);
            RotateWorldAxis(spine02, transform.up, torsoYaw);
        }

        if (spine03 != null && recoilKick > 0.01f)
            RotateWorldAxis(spine03, transform.right, -recoilKick * 7f);

        if (head != null)
        {
            RotateWorldAxis(head, transform.up, -torsoYaw * 0.85f);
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

        float finalPitch = pitchDeg + recoilKick * 8f;
        Vector3 dir = Quaternion.AngleAxis(-finalPitch, transform.right) * transform.forward;
        return dir.normalized;
    }

    private void AnimateArmsAndWeapon(Vector3 aimDir, float moveNorm)
    {
        float walkSway = Mathf.Sin(walkPhase) * 0.02f * moveNorm;
        Vector3 recoilOffset = -aimDir * (recoilKick * 0.08f);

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
