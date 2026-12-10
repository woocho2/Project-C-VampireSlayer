using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 마지막 적 처치 순간(Killing Blow)의 피격 폭발 이펙트를 생성합니다.
/// 파티클과 방전 볼트가 게임 시간(Time.timeScale)에 맞춰 퍼지므로,
/// 직후 슬로우/정지 프레임에 들어가면 폭발이 공중에 정지한 듯한 연출이 만들어집니다.
/// </summary>
internal static class BattleVictoryFx
{
    private static readonly Color VoidViolet = new Color(0.72f, 0.24f, 1f);
    private static readonly Color VioletCore = new Color(0.96f, 0.86f, 1f);
    private static readonly Color GoldAccent = new Color(1f, 0.82f, 0.36f);

    private static Material s_additiveMat;
    private static Material s_particleMat;
    private static Texture2D s_glowTex;

    internal static void PlayKillingBlowImpact(Transform target)
    {
        if (target == null || !EnsureMaterials()) return;

        Vector3 impact = target.position + Vector3.up * 1.15f;

        // 1. 현실 시간 기준 공간 굴절 충격파 + 카메라 줌 펀치
        DistortionWave.Play(impact, DistortionWave.Facing.Camera,
            maxRadius: 3.6f, duration: 0.42f, strength: 0.085f, ringWidth: 0.14f, tint: VoidViolet);
        DistortionWave.Play(target.position + Vector3.up * 0.08f, DistortionWave.Facing.Ground,
            maxRadius: 3.8f, duration: 0.48f, strength: 0.055f, ringWidth: 0.09f, tint: VoidViolet);
        BattleCameraManager.Instance?.Shake(0.24f, 0.36f);
        BattleCameraManager.Instance?.PulseFov(-3.8f, 0.28f);

        // 2. 타격 지점을 감싸며 공중에 멈출 보라빛-금빛 방전 아크
        Vector3 lateral = Camera.main != null ? Camera.main.transform.right : Vector3.right;
        var noise = new System.Random();
        var root = new GameObject("KillingBlowImpact");
        root.transform.position = impact;

        for (int i = 0; i < 11; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            float len = Random.Range(0.9f, 2.25f);
            Vector3 start = impact + dir * 0.08f;
            Vector3 end = impact + dir * len;
            Color col = i % 3 == 0 ? GoldAccent : (i % 2 == 0 ? VioletCore : VoidViolet);
            SpawnArc(root.transform, start, end, lateral, i == 0 ? 0.11f : 0.055f, col, noise);
        }

        // 3. 피격 섬광 포인트 라이트
        var light = root.AddComponent<Light>();
        light.type = LightType.Point;
        light.shadows = LightShadows.None;
        light.color = VoidViolet;
        light.range = 7.2f;
        light.intensity = 9.5f;
        light.DOIntensity(2.6f, 0.55f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(root);

        // 4. 게임 시간으로 퍼지는 방사형 에너지 스트릭 & 부유 파편 (서서히 느려지다 정지 프레임에서 공중에 정지)
        EmitFreezeParticles(root.transform, impact, "KillingBlowStreaks", 42,
            VioletCore, VoidViolet, GoldAccent,
            speedMin: 3.6f, speedMax: 10.5f, sizeMin: 0.11f, sizeMax: 0.25f,
            lifeMin: 1.0f, lifeMax: 1.8f, stretched: true);
        EmitFreezeParticles(root.transform, impact, "KillingBlowEmbers", 28,
            GoldAccent, VoidViolet, new Color(0.28f, 0.08f, 0.55f),
            speedMin: 1.6f, speedMax: 5.0f, sizeMin: 0.14f, sizeMax: 0.34f,
            lifeMin: 1.2f, lifeMax: 2.0f, stretched: false);
    }

    private static void SpawnArc(Transform parent, Vector3 start, Vector3 end, Vector3 lateral,
        float width, Color color, System.Random noise)
    {
        var line = new GameObject("KillingArc").AddComponent<LineRenderer>();
        line.transform.SetParent(parent, true);
        line.sharedMaterial = s_additiveMat;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startWidth = width;
        line.endWidth = width * 0.18f;

        const int count = 9;
        var pts = new Vector3[count];
        pts[0] = start;
        pts[^1] = end;
        Vector3 depth = Vector3.Cross(lateral, Vector3.up);
        Vector3 perp = Vector3.Cross(depth, end - start).normalized;
        if (perp.sqrMagnitude < 0.001f) perp = Vector3.up;

        for (int i = 1; i < count - 1; i++)
        {
            float t = i / (float)(count - 1);
            float w = 0.24f * Mathf.Sin(t * Mathf.PI);
            pts[i] = Vector3.Lerp(start, end, t)
                + perp * (((float)noise.NextDouble() * 2f - 1f) * w)
                + depth * (((float)noise.NextDouble() * 2f - 1f) * w * 0.4f);
        }
        line.positionCount = count;
        line.SetPositions(pts);
        line.startColor = VioletCore;
        line.endColor = color;
    }

    private static void EmitFreezeParticles(Transform parent, Vector3 center, string name, int count,
        Color coreColor, Color midColor, Color fadeColor,
        float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax, bool stretched)
    {
        if (s_particleMat == null) return;
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.SetParent(parent, true);
        go.transform.position = center;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = lifeMax + 0.1f;
        main.useUnscaledTime = false; // 정지 프레임(timeScale ~ 0)에서 폭발 형상을 공중에 그대로 고정
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, midColor);
        main.gravityModifier = 0.08f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count + 4;

        var em = ps.emission;
        em.enabled = false;
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.22f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(midColor, 0.45f), new GradientColorKey(fadeColor, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = s_particleMat;
        if (stretched)
        {
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.048f;
            pr.lengthScale = 2.8f;
        }
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    private static bool EnsureMaterials()
    {
        if (s_additiveMat != null) return true;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported) return false;

        s_additiveMat = new Material(shader) { name = "Victory Additive (runtime)" };
        s_additiveMat.SetFloat("_Intensity", 2.3f);

        if (s_glowTex == null) s_glowTex = CreateSoftGlowTexture();
        s_particleMat = new Material(shader)
        {
            name = "Victory Particle (runtime)",
            mainTexture = s_glowTex
        };
        s_particleMat.SetFloat("_Intensity", 2.1f);
        return true;
    }

    private static Texture2D CreateSoftGlowTexture()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r2 = dx * dx + dy * dy;
                float a = Mathf.Exp(-r2 * 5f) * Mathf.Clamp01(1f - Mathf.Sqrt(r2));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }
}
