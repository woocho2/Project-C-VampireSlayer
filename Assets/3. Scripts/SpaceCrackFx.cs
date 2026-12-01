using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 공간이 유리처럼 금 가고 깨지는 타격 이펙트. (셰이더: Resources/Shaders/SpaceCrack, SpaceShard)
///  Parry  : 칼이 맞부딪힌 자리에 작은 금이 확 퍼졌다가 깨지지 않고 사라짐
///  Counter: 맞은 자리에 큰 금이 퍼지며 조각마다 뒤 화면이 어긋나 보이고 → 조각들이 깨져 흩어짐
/// 금이 퍼지는 동안은 현실 시간으로 움직여서, 히트스톱으로 시간이 멈춘 동안 금 간 화면이 걸려 있다가 시간이 풀리면 깨집니다.
/// 카메라 화면(Opaque Texture)을 읽으므로 처음 쓸 때 메인 카메라의 Opaque Texture를 켭니다.
/// </summary>
public static class SpaceCrackFx
{
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int ShiftId = Shader.PropertyToID("_Shift");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int SectorsId = Shader.PropertyToID("_Sectors");
    private static readonly int RingsId = Shader.PropertyToID("_Rings");
    private static readonly int WidthId = Shader.PropertyToID("_Width");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");

    private const float SpreadTime = 0.07f;  // 금이 퍼지는 시간(현실 초)
    private const float BreakTime = 0.22f;   // 깨지며 사라지는 시간(현실 초)
    private const float HealTime = 0.18f;    // 깨지지 않고 사라지는 시간(현실 초)

    private static Shader s_crackShader;
    private static Material s_shardMaterial;
    private static Mesh[] s_shardMeshes;
    private static bool s_warned;

    /// <param name="point">칼이 맞부딪힌 자리 (월드 위치)</param>
    public static void Parry(Vector3 point)
    {
        Play(point, sizeOfView: 0.24f, shift: 0.008f, sectors: Random.Range(7, 10), rings: 2f, width: 0.02f,
             hold: 0.1f, shardCount: 0);
    }

    /// <param name="point">맞은 자리 (월드 위치, 예: 몬스터의 가슴)</param>
    /// <param name="scale">전체 크기 배율 (협공처럼 큰 한 방은 1보다 크게)</param>
    public static void Counter(Vector3 point, float scale = 1f)
    {
        Play(point, sizeOfView: 0.6f * scale, shift: 0.022f, sectors: Random.Range(10, 14), rings: 3f, width: 0.014f,
             hold: 0.18f, shardCount: Mathf.RoundToInt(24 * scale));
    }

    /// <param name="sizeOfView">금 간 영역의 지름 (그 자리에서 보이는 화면 세로 높이에 대한 비율)</param>
    /// <param name="shift">조각이 어긋나는 세기 (화면 비율)</param>
    /// <param name="hold">금 간 채로 걸려 있는 시간(현실 초)</param>
    /// <param name="shardCount">깨져 흩어지는 조각 수. 0이면 깨지지 않고 사라짐</param>
    private static void Play(Vector3 point, float sizeOfView, float shift, int sectors, float rings, float width, float hold, int shardCount)
    {
        Camera cam = Camera.main;
        if (!EnsureReady(cam)) return;

        Vector3 p = HitSparkFx.Front(cam, point);
        float size = HitSparkFx.ViewHeight(cam, p) * sizeOfView;

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "SpaceCrack";
        Object.Destroy(go.GetComponent<Collider>());
        Renderer renderer = go.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        var material = new Material(s_crackShader) { name = "SpaceCrack (runtime)" };
        material.SetFloat(SectorsId, sectors);
        material.SetFloat(RingsId, rings);
        material.SetFloat(WidthId, width);
        material.SetFloat(SeedId, Random.Range(0f, 100f));
        renderer.sharedMaterial = material;

        float progress = 0f, currentShift = 0f, fade = 1f;
        void Apply()
        {
            Face(go.transform, p, size);
            material.SetFloat(ProgressId, progress);
            material.SetFloat(ShiftId, currentShift);
            material.SetFloat(FadeId, fade);
        }
        Apply();

        Sequence sequence = DOTween.Sequence()
            .Append(DOTween.To(() => progress, v => progress = v, 1f, SpreadTime).SetEase(Ease.OutQuad))
            .Join(DOTween.To(() => currentShift, v => currentShift = v, shift, SpreadTime).SetEase(Ease.OutQuad))
            .AppendInterval(hold);

        if (shardCount > 0)
        {
            sequence.AppendCallback(() => Shatter(p, size, shardCount, shift))
                    .Append(DOTween.To(() => currentShift, v => currentShift = v, shift * 3f, BreakTime).SetEase(Ease.InQuad))
                    .Join(DOTween.To(() => fade, v => fade = v, 0f, BreakTime).SetEase(Ease.InQuad));
        }
        else
        {
            sequence.Append(DOTween.To(() => fade, v => fade = v, 0f, HealTime).SetEase(Ease.InQuad));
        }

        sequence.OnUpdate(Apply)
                .OnKill(() =>
                {
                    Object.Destroy(material);
                    Object.Destroy(go);
                })
                .SetTarget(go)
                .SetUpdate(true);
    }

    /// <summary>카메라를 향하게 세웁니다. (흔들림·샷 전환 중에도 둥글게 보이도록 매 프레임)</summary>
    private static void Face(Transform quad, Vector3 p, float size)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        quad.SetPositionAndRotation(p, Quaternion.LookRotation(cam.transform.forward, cam.transform.up));
        quad.localScale = new Vector3(size, size, 1f);
    }

    /// <summary>
    /// 금 간 자리에서 조각들이 바깥으로 튀며 돌다가 떨어져 사라짐 (게임 시간).
    /// 조각마다 어긋나는 방향을 파티클 색의 R·G에 담아 셰이더로 넘깁니다.
    /// </summary>
    private static void Shatter(Vector3 p, float size, int count, float shift)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        var go = new GameObject("SpaceShards");
        go.SetActive(false);
        go.transform.position = p;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.maxParticles = count + 8;
        main.startRotation3D = true;
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = gradient; // 색(R·G)은 그대로 두고 알파만 줄임

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.SetMeshes(s_shardMeshes);
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.sharedMaterial = s_shardMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        s_shardMaterial.SetFloat(ShiftId, shift * 2f);

        go.SetActive(true);
        ps.Play();

        Vector3 right = cam.transform.right, up = cam.transform.up, toCamera = -cam.transform.forward;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            Vector3 dir = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            var emit = new ParticleSystem.EmitParams
            {
                position = p + dir * (Random.Range(0.05f, 0.4f) * size * 0.5f),
                velocity = (dir * Random.Range(0.8f, 2.2f) + toCamera * Random.Range(0.2f, 0.8f) + up * 0.3f) * size * 0.9f,
                startSize = Random.Range(0.06f, 0.16f) * size,
                startLifetime = Random.Range(0.35f, 0.6f),
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)),
                angularVelocity3D = Random.insideUnitSphere * 540f,
                startColor = new Color(Random.value, Random.value, 1f, 1f)
            };
            ps.Emit(emit, 1);
        }
    }

    private static bool EnsureReady(Camera cam)
    {
        if (cam == null) return false;

        if (s_crackShader == null) s_crackShader = Resources.Load<Shader>("Shaders/SpaceCrack");
        Shader shardShader = s_shardMaterial != null ? s_shardMaterial.shader : Resources.Load<Shader>("Shaders/SpaceShard");
        if (s_crackShader == null || !s_crackShader.isSupported || shardShader == null || !shardShader.isSupported)
        {
            if (!s_warned) Debug.LogWarning("[SpaceCrackFx] Resources/Shaders/SpaceCrack·SpaceShard 셰이더를 쓸 수 없어 금 가는 이펙트를 건너뜁니다.");
            s_warned = true;
            return false;
        }

        if (s_shardMaterial == null) s_shardMaterial = new Material(shardShader) { name = "SpaceShard (runtime)" };
        if (s_shardMeshes == null)
        {
            s_shardMeshes = new[]
            {
                MakeShard(new Vector2(-0.5f, -0.35f), new Vector2(0.55f, -0.25f), new Vector2(-0.1f, 0.6f)),
                MakeShard(new Vector2(-0.3f, -0.5f), new Vector2(0.4f, 0.1f), new Vector2(-0.45f, 0.45f)),
                MakeShard(new Vector2(-0.6f, 0f), new Vector2(0.5f, -0.2f), new Vector2(0.2f, 0.35f))
            };
        }

        // 화면을 읽어서 다시 그리려면 카메라의 Opaque Texture가 필요합니다.
        if (cam.TryGetComponent(out UniversalAdditionalCameraData data) && !data.requiresColorTexture)
            data.requiresColorTexture = true;
        return true;
    }

    /// <summary>찌그러진 삼각형 조각. UV는 셰이더가 가장자리를 찾도록 (0,0) (1,0) (0,1)</summary>
    private static Mesh MakeShard(Vector2 a, Vector2 b, Vector2 c)
    {
        var mesh = new Mesh { name = "SpaceShard" };
        mesh.vertices = new Vector3[] { a, b, c };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 1, 2 };
        mesh.RecalculateBounds();
        return mesh;
    }
}
