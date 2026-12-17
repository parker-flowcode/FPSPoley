using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IA y sistema de animaciones fluidas para las Criaturas del Terror (Creep Horror Creature):
/// - Cero saltos raros: usa exclusivamente animaciones fluidas de suelo (Roar, Walk1, Walk2, Bite, Punch, Idle2, Death).
/// - Entrada dramática con Rugido completo al aparecer en el Modo Pesadilla.
/// - Persecución feroz y constante (Walk2 acelerado) que escala al entrar en Furia Pesadilla (<= 55% HP).
/// - Ataques brutales alternos (Mordisco / Zarpazo) con cadencia realista y transición suave al volver a correr.
/// - Reacción física limpia al recibir disparos (sin deformar la escala) + animación completa de muerte.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class HorrorCreatureAI : MonoBehaviour
{
    public enum CreatureArchetype
    {
        GenericMonster = 0,
        GiantSpider = 1,
        Zombie = 2
    }

    [Header("Arquetipo de Criatura")]
    public CreatureArchetype archetype = CreatureArchetype.GenericMonster;

    [Header("Referencias")]
    public NavMeshAgent agent;
    public Transform player;

    [Header("Movimiento y Persecución (Chetado)")]
    public float chaseSpeed = 6.2f;
    public float stalkSpeed = 3.2f;
    public float turnSpeed = 10.5f;
    public float repathInterval = 0.20f;

    [Header("Combate Cuerpo a Cuerpo (Letal)")]
    public float attackRange = 2.95f;
    public float attackHitReach = 3.75f;
    public float biteDamage = 34f;
    public float punchDamage = 26f;
    public float attackCooldown = 1.25f;
    public float attackHitDelay = 0.42f;
    public float attackAnimLock = 1.02f;

    [Header("Fase de Furia (<= 55% HP)")]
    public float enrageThreshold = 0.55f;
    public float enrageSpeedMultiplier = 1.22f;
    public float enrageDamageMultiplier = 1.20f;

    [Header("Audio, Emergencia del Suelo y Rugido")]
    public float emergeDuration = 0.95f;
    public float emergeDepth = 1.35f;
    public float introRoarDuration = 0.65f;
    public float minGrowlInterval = 4.0f;
    public float maxGrowlInterval = 7.5f;

    private Animator[] animators;
    private Transform visualRoot;
    private Vector3 visualBaseLocalPos;
    private Quaternion visualBaseLocalRot = Quaternion.identity;
    private Light auraLight;
    private float auraBaseIntensity = 2.4f;

    private string currentAnimState = string.Empty;
    private bool isDead = false;
    private bool isEnraged = false;

    private float emergeElapsed = 0f;
    private bool isEmerging = true;
    private float roarTimer = 0f;
    private float repathTimer = 0f;
    private float lastAttackTime = -10f;
    private float attackLockTimer = 0f;
    private bool pendingHitDamage = false;
    private float hitTriggerTimer = 0f;
    private float pendingDamageAmount = 30f;
    private bool alternateBite = true;
    private float nextGrowlTime = 0f;

    // Reacción de impacto limpia (sin deformar escala) + empuje sutil de ataque
    private float hitRecoilWeight = 0f;
    private float hitStaggerSlowTimer = 0f;
    private float hitRecoilSide = 1f;
    private bool hitRecoilHeadshot = false;
    private float attackLungeProgress = 0f;
    private float nextResolvePlayerTime = 0f;
    private readonly RaycastHit[] meleeLosBuffer = new RaycastHit[12];

    // Animación procedural multi-hueso para monstruos Synty POLYGON (sin AnimatorController)
    private bool useProceduralRig = false;
    private float rigWalkPhase = 0f;
    private float rigSmoothedSpeed = 0f;
    private float animPhaseOffset = 0f;
    private Transform rigSpine, rigChest, rigHead;
    private Transform rigShoulderL, rigElbowL, rigHandL;
    private Transform rigShoulderR, rigElbowR, rigHandR;
    private Transform rigThighL, rigShinL, rigFootL;
    private Transform rigThighR, rigShinR, rigFootR;
    private readonly List<Transform> rigBones = new List<Transform>();
    private readonly List<Quaternion> rigBindRots = new List<Quaternion>();

    public bool IsEnraged => isEnraged;

    void Start()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        visualRoot = transform.Find("Creep_Model");
        if (visualRoot == null && transform.childCount > 0)
            visualRoot = transform.GetChild(0);
        if (visualRoot != null)
        {
            visualBaseLocalPos = visualRoot.localPosition;
            visualBaseLocalRot = visualRoot.localRotation;
        }

        animPhaseOffset = Random.Range(0f, Mathf.PI * 2f);

        auraLight = GetComponentInChildren<Light>(true);
        if (auraLight != null)
            auraBaseIntensity = auraLight.intensity;

        animators = GetComponentsInChildren<Animator>(true);
        bool anyHasController = false;
        Animator primaryAnim = null;
        foreach (Animator anim in animators)
        {
            if (anim == null) continue;
            if (primaryAnim == null) primaryAnim = anim;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (anim.runtimeAnimatorController != null)
            {
                anyHasController = true;
                if (archetype == CreatureArchetype.GenericMonster &&
                    anim.runtimeAnimatorController.name.ToLowerInvariant().Contains("spider"))
                {
                    archetype = CreatureArchetype.GiantSpider;
                }
            }
        }

        if (!anyHasController)
        {
            CacheProceduralRigBones(primaryAnim);
            if (archetype == CreatureArchetype.GenericMonster && useProceduralRig)
            {
                string lowerName = gameObject.name.ToLowerInvariant();
                if (lowerName.Contains("zombie") || FindRigChild(transform, "upper_arm.L") != null)
                    archetype = CreatureArchetype.Zombie;
            }
            foreach (Animator anim in animators)
                if (anim != null && anim.runtimeAnimatorController == null)
                    anim.enabled = false;
        }

        if (archetype == CreatureArchetype.GiantSpider)
        {
            emergeDepth = Mathf.Min(emergeDepth, 1.15f);
            emergeDuration = Mathf.Min(emergeDuration, 0.90f);
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
        }

        if (agent != null)
        {
            agent.updatePosition = true;
            agent.updateRotation = true;
            agent.speed = chaseSpeed;
            agent.acceleration = 14f;
            agent.angularSpeed = 320f;
            agent.stoppingDistance = 1.95f;
            agent.autoBraking = true;

            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 10f, NavMesh.AllAreas))
                agent.Warp(hit.position);
        }

        ResolvePlayer();

        // Entrada épica: emerge lentamente rompiendo el suelo entre tierra y brillo carmesí mientras ruge
        isEmerging = true;
        emergeElapsed = 0f;
        roarTimer = introRoarDuration;
        nextGrowlTime = Time.time + Random.Range(minGrowlInterval, maxGrowlInterval);
        alternateBite = Random.value > 0.5f;

        if (visualRoot != null)
            visualRoot.localPosition = visualBaseLocalPos + Vector3.down * emergeDepth;

        BloodFXManager.EnsureInstance().SpawnGroundEruptionRift(transform.position);
        SoundManager.Instance?.PlayMonsterEmerge(transform.position);
        CrossFadeAll("Roar", 0.08f, 1.35f, forceRestart: true);
    }

    private void ResolvePlayer()
    {
        if (player != null) return;
        PlayerController pc = FindAnyObjectByType<PlayerController>();
        if (pc != null)
        {
            player = pc.transform;
            return;
        }
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null)
            player = playerObj.transform;
    }

    /// <summary>
    /// Reacción visceral al recibir daño + activación de Furia Pesadilla al bajar del 55% de vida.
    /// </summary>
    public void TriggerHitReaction(bool isHeadshot, float healthRatio)
    {
        if (isDead) return;

        hitRecoilWeight = isHeadshot ? 1.15f : 0.72f;
        hitRecoilHeadshot = isHeadshot;
        hitRecoilSide = Random.value > 0.5f ? 1f : -1f;
        hitStaggerSlowTimer = isHeadshot ? 0.22f : 0.10f;

        if (auraLight != null)
            auraLight.intensity = auraBaseIntensity * 2.8f;

        if (!isEnraged && healthRatio <= enrageThreshold && roarTimer <= 0f)
        {
            isEnraged = true;
            roarTimer = 1.05f;
            attackLockTimer = 0f;
            pendingHitDamage = false;
            CrossFadeAll("Roar", 0.10f, 1.45f, forceRestart: true);
            SoundManager.Instance?.PlayMonsterRoar(transform.position);
        }
        else if (isHeadshot && archetype == CreatureArchetype.GiantSpider && attackLockTimer <= 0f && roarTimer <= 0f)
        {
            CrossFadeAll("TakeDamage", 0.08f, 1.35f, forceRestart: true);
        }
    }

    void Update()
    {
        if (isDead)
        {
            UpdateVisualFeedbackAndAura(Time.deltaTime);
            return;
        }

        if (GameManager.Instance != null && !GameManager.Instance.IsGameplayActive)
        {
            if (agent != null && agent.isOnNavMesh && !agent.isStopped)
                agent.isStopped = true;
            return;
        }

        float dt = Time.deltaTime;

        // 0. Animación dramática de emerger desde debajo de la tierra con temblor y rugido
        if (isEmerging)
        {
            emergeElapsed += dt;
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            if (player != null) FacePlayer(turnSpeed * 0.9f);

            float k = Mathf.Clamp01(emergeElapsed / Mathf.Max(0.2f, emergeDuration));
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            float tremor = (1f - k) * 0.075f;
            Vector3 shake = new Vector3(Mathf.Sin(emergeElapsed * 44f) * tremor, 0f, Mathf.Cos(emergeElapsed * 38f) * tremor);

            if (visualRoot != null)
                visualRoot.localPosition = visualBaseLocalPos + Vector3.down * Mathf.Lerp(emergeDepth, 0f, ease) + shake;

            if (auraLight != null)
                auraLight.intensity = Mathf.Lerp(auraBaseIntensity * 3.2f, auraBaseIntensity, k);

            if (k >= 1f)
            {
                isEmerging = false;
                if (visualRoot != null) visualRoot.localPosition = visualBaseLocalPos;
                SoundManager.Instance?.PlayMonsterRoar(transform.position);
            }
            return;
        }

        if (player == null)
        {
            if (Time.time >= nextResolvePlayerTime)
            {
                nextResolvePlayerTime = Time.time + 0.5f;
                ResolvePlayer();
            }
            if (player == null)
            {
                if (agent != null && agent.isOnNavMesh && !agent.isStopped)
                    agent.isStopped = true;
                return;
            }
        }

        UpdateVisualFeedbackAndAura(dt);

        if (hitStaggerSlowTimer > 0f)
            hitStaggerSlowTimer = Mathf.Max(0f, hitStaggerSlowTimer - dt);

        // 1. Rugido inicial o de Furia Pesadilla
        if (roarTimer > 0f)
        {
            roarTimer -= dt;
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            FacePlayer(turnSpeed * 1.15f);
            return;
        }

        // 2. Gruñidos 3D constantes durante la cacería
        if (Time.time >= nextGrowlTime)
        {
            nextGrowlTime = Time.time + Random.Range(minGrowlInterval, maxGrowlInterval);
            SoundManager.Instance?.PlayMonsterGrowl(transform.position);
        }

        // 3. Ejecución fluida del ataque cuerpo a cuerpo (Mordisco / Zarpazo)
        if (attackLockTimer > 0f)
        {
            attackLockTimer -= dt;
            attackLungeProgress = Mathf.MoveTowards(attackLungeProgress, 0f, dt * 3.4f);
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            FacePlayer(turnSpeed * 1.45f);

            if (pendingHitDamage)
            {
                hitTriggerTimer -= dt;
                if (hitTriggerTimer <= 0f)
                {
                    pendingHitDamage = false;
                    TryDeliverMeleeHit();
                }
            }
            return;
        }

        float dist = Vector3.Distance(transform.position, player.position);
        float effectiveCooldown = isEnraged ? attackCooldown * 0.84f : attackCooldown;

        // 4. Si está a distancia de ataque Y hay línea libre (sin muros ni techos de por medio), golpear
        if (dist <= attackRange && HasClearMeleeLineToPlayer())
        {
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            FacePlayer(turnSpeed * 1.5f);

            if (Time.time - lastAttackTime >= effectiveCooldown)
                StartMeleeAttack();
            else
                CrossFadeAll("Idle2", 0.20f, 1.15f);
            return;
        }

        // 5. Persecución feroz y fluida por todo el NavMesh (siempre pegado al suelo, sin saltos raros)
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            float diffSpeed = GameManager.Instance != null ? GameManager.Instance.CreatureSpeedMultiplier : 1f;
            float rageMult = isEnraged ? enrageSpeedMultiplier : 1f;
            float staggerMult = hitStaggerSlowTimer > 0f ? 0.68f : 1f;
            // Acelerón final al acercarse a menos de 8m para meter presión real al jugador
            float closeBurst = dist < 8.0f ? 1.08f : 1.0f;
            float desiredSpeed = chaseSpeed * diffSpeed * rageMult * closeBurst * staggerMult;
            agent.speed = Mathf.MoveTowards(agent.speed, desiredSpeed, dt * 14f);

            repathTimer -= dt;
            if (repathTimer <= 0f)
            {
                repathTimer = repathInterval;
                agent.SetDestination(player.position);
            }

            float speed = agent.velocity.magnitude;
            if (speed > 2.4f)
            {
                float animSpd = Mathf.Clamp(speed / 3.45f, 1.20f, 2.05f);
                CrossFadeAll("Run", 0.18f, animSpd);
            }
            else if (speed > 0.25f)
            {
                float animSpd = Mathf.Clamp(speed / 1.90f, 0.95f, 1.45f);
                CrossFadeAll("Walk", 0.20f, animSpd);
            }
            else
            {
                CrossFadeAll("Idle2", 0.22f, 1.0f);
            }
        }
    }

    private void UpdateVisualFeedbackAndAura(float dt)
    {
        if (hitRecoilWeight > 0f)
            hitRecoilWeight = Mathf.MoveTowards(hitRecoilWeight, 0f, dt * 5.8f);

        if (visualRoot != null)
        {
            bool hasController = animators != null && animators.Length > 0 && animators[0] != null && animators[0].runtimeAnimatorController != null;
            if (isDead)
            {
                Quaternion deadRot = hasController ? visualBaseLocalRot : visualBaseLocalRot * Quaternion.Euler(-85f, 0f, 0f);
                Vector3 deadPos = hasController ? visualBaseLocalPos : visualBaseLocalPos + new Vector3(0f, 0.25f, 0f);
                visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, deadPos, dt * 6f);
                visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, deadRot, dt * 6f);
            }
            else
            {
                float moveSpeed = agent != null ? agent.velocity.magnitude : 0f;
                float procBobY = (!hasController && moveSpeed > 0.3f) ? Mathf.Abs(Mathf.Sin(Time.time * 10.5f)) * 0.14f : 0f;
                float procSwayZ = (!hasController && moveSpeed > 0.3f) ? Mathf.Sin(Time.time * 10.5f) * 6.5f : 0f;
                float procLeanX = (!hasController && moveSpeed > 0.3f) ? 10f : 0f;

                float pitchRecoil = -hitRecoilWeight * (hitRecoilHeadshot ? 14f : 8f);
                float rollRecoil = hitRecoilWeight * hitRecoilSide * (hitRecoilHeadshot ? 9f : 5f);
                float lungePitch = attackLungeProgress * (hasController ? 8f : 24f);
                Vector3 lungePos = new Vector3(0f, procBobY, attackLungeProgress * 0.30f - hitRecoilWeight * 0.08f);

                visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, visualBaseLocalPos + lungePos, dt * 16f);
                visualRoot.localRotation = Quaternion.Slerp(
                    visualRoot.localRotation,
                    visualBaseLocalRot * Quaternion.Euler(pitchRecoil + lungePitch + procLeanX, 0f, rollRecoil + procSwayZ),
                    dt * 16f
                );
            }
        }

        if (auraLight != null)
        {
            float targetIntensity = isDead
                ? 0f
                : (isEnraged ? auraBaseIntensity * (1.85f + 0.45f * Mathf.Sin(Time.time * 10f)) : auraBaseIntensity);
            auraLight.intensity = Mathf.Lerp(auraLight.intensity, targetIntensity, dt * (isDead ? 2.8f : 7f));
        }
    }

    private void StartMeleeAttack()
    {
        lastAttackTime = Time.time;
        float speedScale = isEnraged ? 1.15f : 1.0f;
        attackLockTimer = attackAnimLock / speedScale;
        attackLungeProgress = 1f;
        pendingHitDamage = true;
        hitTriggerTimer = attackHitDelay / speedScale;

        float dmgMult = isEnraged ? enrageDamageMultiplier : 1f;
        if (alternateBite)
        {
            pendingDamageAmount = biteDamage * dmgMult;
            CrossFadeAll("Bite", 0.12f, 1.90f * speedScale, forceRestart: true);
        }
        else
        {
            pendingDamageAmount = punchDamage * dmgMult;
            CrossFadeAll("Punch", 0.12f, 1.95f * speedScale, forceRestart: true);
        }
        alternateBite = !alternateBite;

        SoundManager.Instance?.PlayMonsterAttack(transform.position);
    }

    private void TryDeliverMeleeHit()
    {
        if (player == null || isDead) return;
        float dist = Vector3.Distance(transform.position, player.position);
        if (dist <= attackHitReach && HasClearMeleeLineToPlayer())
        {
            PlayerHealth ph = player.GetComponent<PlayerHealth>();
            if (ph == null) ph = player.GetComponentInParent<PlayerHealth>();
            if (ph != null)
            {
                ph.RecibirDaño(pendingDamageAmount, bleedChance: 0.68f, damageSourcePos: transform.position);
                GameManager.Instance?.FlashDamageOverlay(0.84f);
            }
        }
    }

    private bool HasClearMeleeLineToPlayer()
    {
        if (player == null) return false;
        if (Mathf.Abs(player.position.y - transform.position.y) > 2.4f)
            return false;

        Vector3 origin = transform.position + Vector3.up * 1.15f;
        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 delta = target - origin;
        float dist = delta.magnitude;
        if (dist <= 0.25f) return true;

        int hitCount = Physics.RaycastNonAlloc(origin, delta / dist, meleeLosBuffer, dist, ~0, QueryTriggerInteraction.Ignore);
        float closestDist = float.MaxValue;
        Collider closestCol = null;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = meleeLosBuffer[i];
            if (h.collider == null || h.transform.IsChildOf(transform))
                continue;
            if (h.distance < closestDist)
            {
                closestDist = h.distance;
                closestCol = h.collider;
            }
        }

        if (closestCol == null) return true;
        return closestCol.transform.IsChildOf(player.root) || closestCol.CompareTag("Player") || closestCol.GetComponentInParent<PlayerController>() != null;
    }

    private void FacePlayer(float speed)
    {
        if (player == null) return;
        Vector3 dir = player.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * speed);
        }
    }

    public void PlayDeathAnimation(bool byHeadshot = false)
    {
        isDead = true;
        pendingHitDamage = false;
        attackLockTimer = 0f;
        roarTimer = 0f;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        CrossFadeAll("Death", 0.10f, byHeadshot ? 1.10f : 0.95f, forceRestart: true);
        StartCoroutine(DeathSettleAndSinkRoutine(byHeadshot));
    }

    private IEnumerator DeathSettleAndSinkRoutine(bool byHeadshot)
    {
        // Fijar altura exacta del suelo firme bajo la criatura (nunca atravesar losas ni caer al vacío!)
        float groundY = transform.position.y;
        RaycastHit[] floorHits = Physics.RaycastAll(transform.position + Vector3.up * 1.4f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(floorHits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit fh in floorHits)
        {
            if (fh.collider == null || fh.transform.IsChildOf(transform)) continue;
            if (fh.collider.GetComponentInParent<EnemyHealth>() != null || fh.collider.GetComponentInParent<PlayerController>() != null) continue;
            groundY = fh.point.y;
            break;
        }

        // Comprobar si hay muro detrás antes de aplicar el ligero retroceso letal
        Vector3 pushDir = -transform.forward;
        pushDir.y = 0f;
        pushDir.Normalize();
        float pushDist = byHeadshot ? 0.35f : 0.20f;
        if (Physics.Raycast(new Vector3(transform.position.x, groundY + 1.0f, transform.position.z), pushDir, 1.35f, ~0, QueryTriggerInteraction.Ignore))
            pushDist = 0f;

        Vector3 startPos = new Vector3(transform.position.x, groundY, transform.position.z);
        float pushDur = 0.22f;
        float t = 0f;
        while (t < pushDur)
        {
            t += Time.deltaTime;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / pushDur), 2f);
            transform.position = startPos + pushDir * (pushDist * k);
            yield return null;
        }

        // Dejar la animación completa de muerte reposando SOBRE el suelo sin atravesarlo
        yield return new WaitForSeconds(2.40f);

        // Desvanecimiento limpio con nube carmesí oscura en su sitio (NUNCA se hunde a través del suelo!)
        BloodFXManager.EnsureInstance().SpawnDeathDissolvePuff(transform.position, isMonster: true);
        Vector3 origScale = transform.localScale;
        float vanishDur = 0.32f;
        t = 0f;
        while (t < vanishDur)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(1f, 0.01f, Mathf.Clamp01(t / vanishDur));
            transform.localScale = origScale * k;
            yield return null;
        }

        Destroy(gameObject);
    }

    private void CrossFadeAll(string stateName, float fadeDuration, float animSpeed, bool forceRestart = false)
    {
        if (animators == null || animators.Length == 0) return;

        bool stateChanged = forceRestart || currentAnimState != stateName;

        foreach (Animator anim in animators)
        {
            if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null)
                continue;

            int resolvedHash = ResolveAnimatorStateHash(anim, stateName, out float speedScale);
            if (resolvedHash == 0) continue;

            anim.speed = animSpeed * speedScale;
            if (stateChanged)
                anim.CrossFadeInFixedTime(resolvedHash, fadeDuration, 0, 0f);
        }

        if (stateChanged)
            currentAnimState = stateName;
    }

    private static int ResolveAnimatorStateHash(Animator anim, string logicalState, out float speedScale)
    {
        speedScale = 1f;
        int direct = Animator.StringToHash(logicalState);
        if (anim.HasState(0, direct))
            return direct;

        // Compatibilidad automática con SpiderAnimator.controller (Idle, Walk, Attack, TakeDamage, Death) y otros controllers
        switch (logicalState)
        {
            case "Idle2":
                return TryState(anim, "Idle");
            case "Run":
                speedScale = 1.35f;
                return TryState(anim, "Walk");
            case "Bite":
            case "Punch":
                speedScale = 0.85f;
                return TryState(anim, "Attack");
            case "Roar":
                int td = TryState(anim, "TakeDamage");
                if (td != 0) return td;
                int atk = TryState(anim, "Attack");
                return atk != 0 ? atk : TryState(anim, "Idle");
            case "TakeDamage":
                return TryState(anim, "TakeDamage");
            case "Death":
                return TryState(anim, "Death");
            default:
                return 0;
        }
    }

    private static int TryState(Animator anim, string candidate)
    {
        int h = Animator.StringToHash(candidate);
        return anim.HasState(0, h) ? h : 0;
    }

    private void CacheProceduralRigBones(Animator anim)
    {
        rigSpine = GetRigBone(anim, HumanBodyBones.Spine, "Spine_01", "spine.001", "spine.002", "spine");
        rigChest = GetRigBone(anim, HumanBodyBones.Chest, "Spine_02", "spine.003", "spine.002");
        rigHead = GetRigBone(anim, HumanBodyBones.Head, "Head", "spine.006", "head");

        rigShoulderL = GetRigBone(anim, HumanBodyBones.LeftUpperArm, "Shoulder_L", "upper_arm.L", "UpperArm_L");
        rigElbowL = GetRigBone(anim, HumanBodyBones.LeftLowerArm, "Elbow_L", "forearm.L", "LowerArm_L");
        rigHandL = GetRigBone(anim, HumanBodyBones.LeftHand, "Hand_L", "hand.L");

        rigShoulderR = GetRigBone(anim, HumanBodyBones.RightUpperArm, "Shoulder_R", "upper_arm.R", "UpperArm_R");
        rigElbowR = GetRigBone(anim, HumanBodyBones.RightLowerArm, "Elbow_R", "forearm.R", "LowerArm_R");
        rigHandR = GetRigBone(anim, HumanBodyBones.RightHand, "Hand_R", "hand.R");

        rigThighL = GetRigBone(anim, HumanBodyBones.LeftUpperLeg, "UpperLeg_L", "thigh.L");
        rigShinL = GetRigBone(anim, HumanBodyBones.LeftLowerLeg, "LowerLeg_L", "shin.L");
        rigFootL = GetRigBone(anim, HumanBodyBones.LeftFoot, "Foot_L", "foot.L");

        rigThighR = GetRigBone(anim, HumanBodyBones.RightUpperLeg, "UpperLeg_R", "thigh.R");
        rigShinR = GetRigBone(anim, HumanBodyBones.RightLowerLeg, "LowerLeg_R", "shin.R");
        rigFootR = GetRigBone(anim, HumanBodyBones.RightFoot, "Foot_R", "foot.R");

        RegisterRigBone(rigSpine); RegisterRigBone(rigChest); RegisterRigBone(rigHead);
        RegisterRigBone(rigShoulderL); RegisterRigBone(rigElbowL); RegisterRigBone(rigHandL);
        RegisterRigBone(rigShoulderR); RegisterRigBone(rigElbowR); RegisterRigBone(rigHandR);
        RegisterRigBone(rigThighL); RegisterRigBone(rigShinL); RegisterRigBone(rigFootL);
        RegisterRigBone(rigThighR); RegisterRigBone(rigShinR); RegisterRigBone(rigFootR);

        useProceduralRig = rigBones.Count >= 6;
    }

    private Transform GetRigBone(Animator anim, HumanBodyBones bone, params string[] fallbackNames)
    {
        if (anim != null && anim.isHuman)
        {
            Transform t = anim.GetBoneTransform(bone);
            if (t != null) return t;
        }
        if (fallbackNames != null)
        {
            for (int i = 0; i < fallbackNames.Length; i++)
            {
                Transform f = FindRigChild(transform, fallbackNames[i]);
                if (f != null) return f;
            }
        }
        return null;
    }

    private static Transform FindRigChild(Transform parent, string name)
    {
        foreach (Transform c in parent)
        {
            if (c.name == name) return c;
            Transform f = FindRigChild(c, name);
            if (f != null) return f;
        }
        return null;
    }

    private void RegisterRigBone(Transform b)
    {
        if (b != null && !rigBones.Contains(b))
        {
            rigBones.Add(b);
            rigBindRots.Add(b.localRotation);
        }
    }

    void LateUpdate()
    {
        if (!useProceduralRig) return;
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        for (int i = 0; i < rigBones.Count; i++)
            rigBones[i].localRotation = rigBindRots[i];

        if (isDead)
        {
            // Pose flácida de muerte articulada
            if (rigHead != null) RotateBoneAxis(rigHead, transform.right, -32f);
            if (rigShoulderL != null && rigElbowL != null) AimBone(rigShoulderL, rigElbowL, transform.TransformDirection(new Vector3(-0.85f, -0.35f, 0.25f)));
            if (rigShoulderR != null && rigElbowR != null) AimBone(rigShoulderR, rigElbowR, transform.TransformDirection(new Vector3(0.85f, -0.35f, 0.25f)));
            return;
        }

        float rawSpeed = (agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped) ? new Vector2(agent.velocity.x, agent.velocity.z).magnitude : 0f;
        rigSmoothedSpeed = Mathf.Lerp(rigSmoothedSpeed, rawSpeed, dt * 9f);
        float moveNorm = Mathf.Clamp01(rigSmoothedSpeed / Mathf.Max(2f, chaseSpeed));

        if (moveNorm > 0.05f)
            rigWalkPhase += Mathf.Clamp(rigSmoothedSpeed, 1f, 8f) * dt * 2.55f;

        bool isZombie = archetype == CreatureArchetype.Zombie;

        // 1. Piernas corriendo o en guardia monstruosa/zombie
        if (rigThighL != null && rigShinL != null && rigFootL != null && rigThighR != null && rigShinR != null && rigFootR != null)
        {
            float swing = moveNorm > 0.06f ? (isZombie ? 34f : 38f) * moveNorm * Mathf.Deg2Rad : 0.10f;
            float knee = moveNorm > 0.06f ? (isZombie ? 44f : 48f) * moveNorm * Mathf.Deg2Rad : 0.16f;
            PoseMonsterLeg(rigThighL, rigShinL, rigFootL, rigWalkPhase, swing, knee);
            PoseMonsterLeg(rigThighR, rigShinR, rigFootR, rigWalkPhase + Mathf.PI, swing, knee);
        }

        // 2. Torso encorvado, balanceo zombie, rugido y flinch de impacto
        float zombieTilt = isZombie ? Mathf.Sin(Time.time * 2.8f + animPhaseOffset) * 9f : 0f;
        float zombieHeadRoll = isZombie ? Mathf.Sin(Time.time * 3.4f + animPhaseOffset) * 14f + 8f : 0f;
        float hunch = isEmerging || roarTimer > 0f ? -18f : ((isZombie ? 20f : 14f) + moveNorm * 10f + attackLungeProgress * 18f);
        float roarHead = (isEmerging || roarTimer > 0f) ? -34f : (-hitRecoilWeight * 24f);
        if (rigSpine != null)
        {
            RotateBoneAxis(rigSpine, transform.right, hunch * 0.55f);
            if (isZombie) RotateBoneAxis(rigSpine, transform.forward, zombieTilt * 0.45f);
        }
        if (rigChest != null)
        {
            RotateBoneAxis(rigChest, transform.right, hunch * 0.45f - hitRecoilWeight * 16f);
            RotateBoneAxis(rigChest, transform.up, Mathf.Sin(rigWalkPhase) * (isZombie ? 14f : 10f) * moveNorm + hitRecoilWeight * hitRecoilSide * 18f);
            if (isZombie) RotateBoneAxis(rigChest, transform.forward, zombieTilt * 0.55f);
        }
        if (rigHead != null)
        {
            RotateBoneAxis(rigHead, transform.right, roarHead);
            if (isZombie) RotateBoneAxis(rigHead, transform.forward, zombieHeadRoll);
        }

        // 3. Brazos garras: zombies avanzan con brazos extendidos al frente listos para agarrar y dar zarpazos brutales
        float slashR = attackLungeProgress > 0.01f ? Mathf.Sin(attackLungeProgress * Mathf.PI) : 0f;
        float armCycle = Mathf.Sin(rigWalkPhase) * (isZombie ? 0.22f : 0.35f) * moveNorm;
        Vector3 lArmDir, rArmDir;
        if (isEmerging || roarTimer > 0f)
        {
            lArmDir = transform.TransformDirection(new Vector3(-0.75f, 0.55f, 0.45f));
            rArmDir = transform.TransformDirection(new Vector3(0.75f, 0.55f, 0.45f));
        }
        else if (slashR > 0.05f)
        {
            if (alternateBite)
            {
                lArmDir = transform.TransformDirection(new Vector3(-0.28f, 0.55f - slashR * 0.95f, 0.95f));
                rArmDir = transform.TransformDirection(new Vector3(0.32f, 0.10f + slashR * 0.30f, 0.88f));
            }
            else
            {
                lArmDir = transform.TransformDirection(new Vector3(-0.32f, 0.10f + slashR * 0.30f, 0.88f));
                rArmDir = transform.TransformDirection(new Vector3(0.28f, 0.55f - slashR * 0.95f, 0.95f));
            }
        }
        else if (isZombie)
        {
            // Pose clásica de zombie agresivo: brazos tendidos hacia delante con oscilación orgánica
            float reachWave = Mathf.Sin(Time.time * 4.2f + animPhaseOffset) * 0.08f;
            lArmDir = transform.TransformDirection(new Vector3(-0.22f, 0.08f + armCycle + reachWave, 0.96f));
            rArmDir = transform.TransformDirection(new Vector3(0.22f, 0.02f - armCycle - reachWave, 0.96f));
        }
        else
        {
            lArmDir = transform.TransformDirection(new Vector3(-0.30f, -0.30f + armCycle, 0.88f));
            rArmDir = transform.TransformDirection(new Vector3(0.30f, -0.30f - armCycle, 0.88f));
        }

        if (rigShoulderL != null && rigElbowL != null)
        {
            AimBone(rigShoulderL, rigElbowL, lArmDir);
            if (rigHandL != null) AimBone(rigElbowL, rigHandL, (lArmDir + transform.forward * 0.45f).normalized);
        }
        if (rigShoulderR != null && rigElbowR != null)
        {
            AimBone(rigShoulderR, rigElbowR, rArmDir);
            if (rigHandR != null) AimBone(rigElbowR, rigHandR, (rArmDir + transform.forward * 0.45f).normalized);
        }
    }

    private void PoseMonsterLeg(Transform thigh, Transform shin, Transform foot, float phase, float swingAmp, float kneeAmp)
    {
        float thighAng = Mathf.Sin(phase) * swingAmp;
        float kneeBend = Mathf.Clamp01(-Mathf.Cos(phase)) * kneeAmp + 0.08f;
        float shinAng = thighAng - kneeBend;
        AimBone(thigh, shin, transform.TransformDirection(new Vector3(0f, -Mathf.Cos(thighAng), Mathf.Sin(thighAng))));
        AimBone(shin, foot, transform.TransformDirection(new Vector3(0f, -Mathf.Cos(shinAng), Mathf.Sin(shinAng))));
    }

    private static void AimBone(Transform bone, Transform child, Vector3 worldDir)
    {
        if (bone == null || child == null || worldDir.sqrMagnitude < 0.0001f) return;
        Vector3 cur = child.position - bone.position;
        if (cur.sqrMagnitude < 0.0001f) return;
        bone.rotation = Quaternion.FromToRotation(cur.normalized, worldDir.normalized) * bone.rotation;
    }

    private static void RotateBoneAxis(Transform bone, Vector3 axis, float deg)
    {
        if (bone == null || Mathf.Abs(deg) < 0.01f) return;
        bone.rotation = Quaternion.AngleAxis(deg, axis) * bone.rotation;
    }
}
