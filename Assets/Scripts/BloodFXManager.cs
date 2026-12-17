using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sistema unificado y optimizado de efectos de sangre y erupciones del suelo:
/// - Partículas 3D de sangre al impactar disparos, cuchillo o explosiones.
/// - Manchas orgánicas de sangre proyectadas sobre el Terrain, suelos y muros (pool circular de 90 decals -> 0 lag).
/// - Grieta carmesí + explosión de tierra cuando las Criaturas Pesadilla emergen del suelo.
/// </summary>
public class BloodFXManager : MonoBehaviour
{
    public static BloodFXManager Instance { get; private set; }

    [Header("Rendimiento y VFX POLYGON")]
    public int maxGroundStains = 90;

    private Material bloodStainMat;
    private Material bloodParticleMat;
    private Material bloodChunkMat;
    private Material explosionParticleMat;
    private Material riftDecalMat;
    private Material dirtParticleMat;
    private Mesh quadMesh;
    private Mesh cubeMesh;

    private readonly Queue<GameObject> stainPool = new Queue<GameObject>();
    private Transform stainsContainer;

    public static BloodFXManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        BloodFXManager existing = FindAnyObjectByType<BloodFXManager>();
        if (existing != null)
        {
            Instance = existing;
            return Instance;
        }

        GameObject host = GameManager.Instance != null
            ? GameManager.Instance.gameObject
            : new GameObject("BloodFXManager");
        Instance = host.AddComponent<BloodFXManager>();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        InitializeResources();
    }

    private void InitializeResources()
    {
        if (stainsContainer == null)
        {
            GameObject c = new GameObject("BloodStains_Runtime");
            stainsContainer = c.transform;
        }

        if (quadMesh == null)
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quadMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }

        if (cubeMesh == null)
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }

        Shader unlitTrans = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default");

        if (bloodStainMat == null && unlitTrans != null)
        {
            bloodStainMat = CreateTransparentMaterial(unlitTrans, CreateOrganicSplatterTexture(128, new Color(0.42f, 0.015f, 0.02f, 0.94f), 901));
            bloodStainMat.name = "Mat_BloodStain_Runtime";
        }

        if (bloodParticleMat == null && unlitTrans != null)
        {
            bloodParticleMat = CreateTransparentMaterial(unlitTrans, CreateSoftCircleTexture(64, new Color(0.62f, 0.02f, 0.03f, 0.96f)));
            bloodParticleMat.name = "Mat_BloodParticle_Runtime";
        }

        if (bloodChunkMat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (lit != null)
            {
                bloodChunkMat = new Material(lit);
                bloodChunkMat.name = "Mat_BloodChunk_Runtime";
                if (bloodChunkMat.HasProperty("_BaseColor"))
                    bloodChunkMat.SetColor("_BaseColor", new Color(0.75f, 0.04f, 0.05f));
            }
        }

        if (explosionParticleMat == null && unlitTrans != null)
        {
            explosionParticleMat = CreateTransparentMaterial(unlitTrans, CreateSoftCircleTexture(64, Color.white));
            explosionParticleMat.name = "Mat_ExplosionParticle_Runtime";
        }

        if (riftDecalMat == null && unlitTrans != null)
        {
            riftDecalMat = CreateTransparentMaterial(unlitTrans, CreateEruptionRiftTexture(128));
            riftDecalMat.name = "Mat_GroundRift_Runtime";
        }

        if (dirtParticleMat == null && unlitTrans != null)
        {
            dirtParticleMat = CreateTransparentMaterial(unlitTrans, CreateSoftCircleTexture(64, new Color(0.24f, 0.14f, 0.10f, 0.95f)));
            dirtParticleMat.name = "Mat_DirtEruption_Runtime";
        }
    }

    private static Material CreateTransparentMaterial(Shader shader, Texture2D tex)
    {
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3005;
        return mat;
    }

    /// <summary>
    /// Estallido de sangre 3D al impactar un disparo/cuchillada + manchas en suelo y superficies cercanas.
    /// </summary>
    public void SpawnBloodBurst(Vector3 hitPos, Vector3 hitNormal, int dropletCount = 14, bool heavy = false)
    {
        InitializeResources();

        Vector3 dir = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up;

        // 1. Partículas de gotas de sangre URP + fragmentos POLYGON en 3D con gravedad
        GameObject fxObj = new GameObject("BloodBurstFX");
        fxObj.transform.position = hitPos;
        fxObj.transform.rotation = Quaternion.LookRotation(dir);

        ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.55f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, heavy ? 0.72f : 0.50f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 2.4f : 1.5f, heavy ? 6.8f : 4.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(heavy ? 0.11f : 0.07f, heavy ? 0.24f : 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.03f, 0.04f, 0.98f), new Color(0.32f, 0.01f, 0.015f, 0.95f));
        main.gravityModifier = 1.65f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = dropletCount + 12;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(dropletCount, 8, 40)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = heavy ? 46f : 34f;
        shape.radius = 0.08f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

        ParticleSystemRenderer rend = fxObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && bloodParticleMat != null)
            rend.sharedMaterial = bloodParticleMat;

        ps.Play();
        Destroy(fxObj, 1.3f);

        // 1b. Estallido extra de cubitos POLYGON rojos (100% URP, sin shaders negros)
        SpawnPolygonBloodChunks(hitPos, dir, heavy ? 9 : 4);

        // 2. Proyectar mancha de sangre en el suelo debajo del impacto
        Vector3 groundOrigin = hitPos + Vector3.up * 0.45f + new Vector3(Random.Range(-0.35f, 0.35f), 0f, Random.Range(-0.35f, 0.35f));
        TryProjectStain(groundOrigin, Vector3.down, 4.5f, heavy ? Random.Range(1.05f, 1.65f) : Random.Range(0.55f, 0.95f));

        // 3. Si es impacto fuerte / muerte, proyectar salpicadura adicional hacia atrás (muro o suelo detrás)
        if (heavy)
        {
            Vector3 sprayDir = (-dir + Vector3.down * 0.45f).normalized;
            TryProjectStain(hitPos, sprayDir, 3.8f, Random.Range(0.85f, 1.40f));
        }
    }

    /// <summary>
    /// Estallido de fragmentos geométricos POLYGON de sangre (cubos facetados en URP).
    /// </summary>
    private void SpawnPolygonBloodChunks(Vector3 hitPos, Vector3 dir, int count)
    {
        GameObject chunkFx = new GameObject("PolygonBloodChunks");
        chunkFx.transform.position = hitPos;
        chunkFx.transform.rotation = Quaternion.LookRotation(dir);

        ParticleSystem ps = chunkFx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.45f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        main.startRotation3D = true;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.82f, 0.05f, 0.06f), new Color(0.45f, 0.02f, 0.02f));
        main.gravityModifier = 2.0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 45f;
        shape.radius = 0.06f;

        var rend = chunkFx.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = ParticleSystemRenderMode.Mesh;
            if (cubeMesh != null) rend.mesh = cubeMesh;
            if (bloodChunkMat != null) rend.sharedMaterial = bloodChunkMat;
        }
        ps.Play();
        Destroy(chunkFx, 1.1f);
    }

    /// <summary>
    /// Explosión vibrante estilo POLYGON 100% URP para Lanzacohetes (fuego + humo + flash de luz).
    /// </summary>
    public void SpawnExplosionFX(Vector3 pos, float radius = 6.5f)
    {
        InitializeResources();

        GameObject root = new GameObject("PolygonExplosionFX");
        root.transform.position = pos;

        // Flash de luz naranja intenso en un GameObject hijo para destruirlo limpio en URP
        GameObject flashObj = new GameObject("ExplosionFlashLight");
        flashObj.transform.SetParent(root.transform, false);
        Light flash = flashObj.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(1f, 0.52f, 0.12f);
        flash.intensity = 15f;
        flash.range = radius * 2.5f;

        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.75f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 14.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.35f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.76f, 0.18f, 0.98f), new Color(1f, 0.22f, 0.05f, 0.96f));
        main.gravityModifier = 0.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 55) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.5f;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.25f), 0f), new GradientColorKey(new Color(1f, 0.30f, 0.06f), 0.45f), new GradientColorKey(new Color(0.18f, 0.16f, 0.16f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) }
        );
        colLife.color = g;

        var rend = root.GetComponent<ParticleSystemRenderer>();
        if (rend != null && explosionParticleMat != null)
            rend.sharedMaterial = explosionParticleMat;

        ps.Play();

        // Segunda columna de humo oscuro POLYGON ascendente
        GameObject smokeObj = new GameObject("ExplosionSmokePlume");
        smokeObj.transform.SetParent(root.transform, false);
        ParticleSystem smokePs = smokeObj.AddComponent<ParticleSystem>();
        smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var sMain = smokePs.main;
        sMain.duration = 1.1f;
        sMain.loop = false;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 6.0f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.65f);
        sMain.startColor = new ParticleSystem.MinMaxGradient(new Color(0.24f, 0.24f, 0.25f, 0.88f), new Color(0.12f, 0.12f, 0.13f, 0.82f));
        sMain.gravityModifier = -0.25f;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        var sEm = smokePs.emission;
        sEm.rateOverTime = 0f;
        sEm.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 28) });
        var sShape = smokePs.shape;
        sShape.shapeType = ParticleSystemShapeType.Sphere;
        sShape.radius = 0.75f;
        var sColLife = smokePs.colorOverLifetime;
        sColLife.enabled = true;
        Gradient sg = new Gradient();
        sg.SetKeys(
            new[] { new GradientColorKey(new Color(0.30f, 0.28f, 0.28f), 0f), new GradientColorKey(new Color(0.14f, 0.14f, 0.15f), 1f) },
            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.60f, 0.55f), new GradientAlphaKey(0f, 1f) }
        );
        sColLife.color = sg;
        var sRend = smokeObj.GetComponent<ParticleSystemRenderer>();
        if (sRend != null && explosionParticleMat != null)
            sRend.sharedMaterial = explosionParticleMat;
        smokePs.Play();

        // Esfera expansiva de fogonazo inicial estilo POLYGON
        GameObject coreSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        coreSphere.name = "ExplosionCoreFlash";
        coreSphere.transform.position = pos;
        coreSphere.transform.localScale = Vector3.one * 0.6f;
        Collider sphereCol = coreSphere.GetComponent<Collider>();
        if (sphereCol != null) Destroy(sphereCol);
        Renderer coreRend = coreSphere.GetComponent<Renderer>();
        if (coreRend != null)
        {
            Shader unlitSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            if (unlitSh != null)
            {
                Material coreMat = new Material(unlitSh);
                if (coreMat.HasProperty("_BaseColor")) coreMat.SetColor("_BaseColor", new Color(1f, 0.72f, 0.18f, 0.95f));
                coreRend.sharedMaterial = coreMat;
            }
        }
        StartCoroutine(AnimateExplosionFlashSphere(coreSphere, radius));

        Destroy(flashObj, 0.26f);
        Destroy(root, 2.4f);
    }

    private System.Collections.IEnumerator AnimateExplosionFlashSphere(GameObject sphere, float radius)
    {
        if (sphere == null) yield break;
        float dur = 0.18f;
        float t = 0f;
        float maxScale = Mathf.Clamp(radius * 0.65f, 3.2f, 6.2f);
        while (t < dur && sphere != null)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float ease = 1f - Mathf.Pow(1f - k, 2f);
            sphere.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, maxScale, ease);
            yield return null;
        }
        if (sphere != null) Destroy(sphere);
    }

    /// <summary>
    /// Mancha el suelo / Terrain justo debajo de un personaje que sangra o cae herido.
    /// </summary>
    public void SpawnGroundBloodDrip(Vector3 actorPosition, float size = 0.72f)
    {
        InitializeResources();
        Vector3 offset = new Vector3(Random.Range(-0.28f, 0.28f), 0.75f, Random.Range(-0.28f, 0.28f));
        TryProjectStain(actorPosition + offset, Vector3.down, 3.5f, size * Random.Range(0.82f, 1.25f));
    }

    /// <summary>
    /// Grieta carmesí + estallido de tierra y sangre al emerger una Criatura Pesadilla del suelo.
    /// </summary>
    public void SpawnGroundEruptionRift(Vector3 groundPos)
    {
        InitializeResources();

        // 1. Grieta oscura con brillo rojo en el punto de salida
        if (Physics.Raycast(groundPos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
        {
            SpawnDecalQuad(hit.point, hit.normal, 3.2f, riftDecalMat, destroyAfterSeconds: 18f);
        }

        // 2. Explosión vertical de tierra oscura y salpicadura carmesí
        GameObject fxObj = new GameObject("GroundEruptionFX");
        fxObj.transform.position = groundPos + Vector3.up * 0.15f;
        fxObj.transform.rotation = Quaternion.LookRotation(Vector3.up);

        ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1.1f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.48f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.26f, 0.14f, 0.10f, 0.96f), new Color(0.55f, 0.04f, 0.04f, 0.90f));
        main.gravityModifier = 1.45f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 48;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[]
        {
            new ParticleSystem.Burst(0f, 24),
            new ParticleSystem.Burst(0.35f, 16)
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 36f;
        shape.radius = 0.85f;

        ParticleSystemRenderer rend = fxObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && dirtParticleMat != null)
            rend.sharedMaterial = dirtParticleMat;

        ps.Play();
        Destroy(fxObj, 2.6f);
    }

    /// <summary>
    /// Nube limpia de ceniza/niebla oscura al desaparecer un cadáver tras morir
    /// (evita hundirlo atravesando el suelo o las losas de las plantas altas).
    /// </summary>
    public void SpawnDeathDissolvePuff(Vector3 worldPos, bool isMonster)
    {
        InitializeResources();

        GameObject fxObj = new GameObject("DeathDissolvePuff");
        fxObj.transform.position = worldPos + Vector3.up * 0.25f;

        ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.45f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(isMonster ? 0.35f : 0.22f, isMonster ? 0.85f : 0.55f);
        main.startColor = isMonster
            ? new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.04f, 0.05f, 0.82f), new Color(0.10f, 0.03f, 0.04f, 0.65f))
            : new ParticleSystem.MinMaxGradient(new Color(0.28f, 0.28f, 0.30f, 0.65f), new Color(0.14f, 0.14f, 0.16f, 0.45f));
        main.gravityModifier = -0.22f; // Se disipa suavemente hacia arriba, nunca hacia el suelo
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 28;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(isMonster ? 22 : 14)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = isMonster ? 0.75f : 0.48f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(0.5f, 1.1f), new Keyframe(1f, 0f));
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

        ParticleSystemRenderer rend = fxObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && dirtParticleMat != null)
            rend.sharedMaterial = dirtParticleMat;

        ps.Play();
        Destroy(fxObj, 1.5f);
    }

    private void TryProjectStain(Vector3 origin, Vector3 direction, float maxDist, float size)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxDist, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;
            // Nunca pegar manchas sobre jugadores, enemigos, balas o pickups flotantes
            if (hit.collider.GetComponentInParent<PlayerController>() != null) continue;
            if (hit.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            if (hit.collider.GetComponentInParent<Bullet>() != null) continue;
            if (hit.collider.GetComponentInParent<PickupItem>() != null) continue;

            SpawnDecalQuad(hit.point, hit.normal, size, bloodStainMat, destroyAfterSeconds: -1f);
            return;
        }
    }

    private void SpawnDecalQuad(Vector3 point, Vector3 normal, float size, Material mat, float destroyAfterSeconds)
    {
        if (mat == null || quadMesh == null) return;

        GameObject decal = new GameObject("BloodStain");
        if (stainsContainer != null)
            decal.transform.SetParent(stainsContainer, true);

        Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
        // Offset de 2.8cm + leve variación para evitar cualquier Z-fighting entre manchas superpuestas o sobre el Terrain
        float jitter = Random.Range(0.022f, 0.036f);
        decal.transform.position = point + n * jitter;
        // Quad mira hacia -Z, así que LookRotation(-n) orienta la cara visible hacia +n
        decal.transform.rotation = Quaternion.LookRotation(-n) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        decal.transform.localScale = new Vector3(size, size, 1f);

        MeshFilter mf = decal.AddComponent<MeshFilter>();
        mf.sharedMesh = quadMesh;
        MeshRenderer mr = decal.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;

        if (destroyAfterSeconds > 0f)
        {
            Destroy(decal, destroyAfterSeconds);
            return;
        }

        stainPool.Enqueue(decal);
        while (stainPool.Count > maxGroundStains)
        {
            GameObject oldest = stainPool.Dequeue();
            if (oldest != null) Destroy(oldest);
        }
    }

    private static Texture2D CreateOrganicSplatterTexture(int size, Color tint, int seed)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        System.Random rng = new System.Random(seed);
        // Centro irregular + 14 gotas satélite para forma orgánica de salpicadura real
        int blobCount = 15;
        Vector2[] centers = new Vector2[blobCount];
        float[] radii = new float[blobCount];
        centers[0] = new Vector2(0.5f, 0.5f);
        radii[0] = 0.25f;
        for (int b = 1; b < blobCount; b++)
        {
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = b < 6 ? (float)(0.12 + rng.NextDouble() * 0.16) : (float)(0.26 + rng.NextDouble() * 0.18);
            centers[b] = new Vector2(0.5f + Mathf.Cos(ang) * dist, 0.5f + Mathf.Sin(ang) * dist);
            radii[b] = b < 6 ? (float)(0.09 + rng.NextDouble() * 0.08) : (float)(0.025 + rng.NextDouble() * 0.045);
        }

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float field = 0f;
                for (int b = 0; b < blobCount; b++)
                {
                    float dx = nx - centers[b].x;
                    float dy = ny - centers[b].y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float contribution = Mathf.Clamp01(1f - d / radii[b]);
                    field = Mathf.Max(field, contribution);
                }

                float alpha = Mathf.SmoothStep(0.18f, 0.45f, field) * tint.a;
                float darkEdge = Mathf.Lerp(0.55f, 1.0f, field);
                pixels[y * size + x] = new Color(tint.r * darkEdge, tint.g * darkEdge, tint.b * darkEdge, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private static Texture2D CreateEruptionRiftTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float ang = Mathf.Atan2(ny, nx);
                float jagged = 0.14f * Mathf.Sin(ang * 7f) + 0.08f * Mathf.Cos(ang * 13f);
                float edge = r + jagged;

                if (edge > 0.92f)
                {
                    pixels[y * size + x] = new Color(0f, 0f, 0f, 0f);
                }
                else
                {
                    float rimGlow = Mathf.SmoothStep(0.32f, 0.72f, edge) * (1f - Mathf.SmoothStep(0.72f, 0.92f, edge));
                    float coreDark = 1f - Mathf.SmoothStep(0.25f, 0.70f, edge);
                    float alpha = Mathf.Clamp01((coreDark * 0.92f) + rimGlow * 0.85f);
                    Color c = Color.Lerp(new Color(0.05f, 0.01f, 0.01f, alpha), new Color(0.85f, 0.08f, 0.05f, alpha), rimGlow);
                    pixels[y * size + x] = c;
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private static Texture2D CreateSoftCircleTexture(int size, Color tint)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.SmoothStep(1f, 0.25f, r) * tint.a;
                pixels[y * size + x] = new Color(tint.r, tint.g, tint.b, a);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }
}
