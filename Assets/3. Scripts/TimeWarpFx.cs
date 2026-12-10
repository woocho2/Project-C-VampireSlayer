using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 시공간이 잠깐 뒤틀리는 패링·반격 이펙트. (셰이더: Resources/Shaders/TimeWarp, AdditiveFx)
///  충격: 맞은 자리가 작고 날카롭게 번쩍이고 가로로 얇은 빛이 그어짐
///  정지: 세상이 흑백으로 빠지고, 맞은 자리로 공간이 소용돌이치며 빨려 들고 물결이 안쪽으로 흐르며 색이 갈라짐
///  복귀: 반대로 튕겨 나오며 굴절 충격파가 퍼지고, 색이 돌아오고, 시간 파편이 흩어짐
/// 화면 비틀기·섬광은 현실 시간으로 움직여 히트스톱·슬로우 중에도 보이고,
/// 시간 파편은 게임 시간으로 움직여 시간이 풀릴 때 흩어집니다.
/// 크기는 그 자리에서 보이는 화면 세로 높이 기준 비율이라 카메라 샷이 달라도 화면에서 같은 크기입니다.
/// </summary>
public static class TimeWarpFx
{
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int SwirlId = Shader.PropertyToID("_Swirl");
    private static readonly int PinchId = Shader.PropertyToID("_Pinch");
    private static readonly int ChromaId = Shader.PropertyToID("_Chroma");
    private static readonly int DesatId = Shader.PropertyToID("_Desat");
    private static readonly int FlashId = Shader.PropertyToID("_Flash");
    private static readonly int RippleId = Shader.PropertyToID("_Ripple");
    private static readonly int PhaseId = Shader.PropertyToID("_Phase");
    private static readonly int VignetteId = Shader.PropertyToID("_Vignette");
    private static readonly int RingRadiusId = Shader.PropertyToID("_RingRadius");
    private static readonly int RingWidthId = Shader.PropertyToID("_RingWidth");
    private static readonly int RingStrengthId = Shader.PropertyToID("_RingStrength");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private static readonly Color Cyan = new Color(0.55f, 0.9f, 1f);
    private static readonly Color Violet = new Color(0.75f, 0.45f, 1f);

    private static Shader s_warpShader;
    private static Material s_sparkMaterial, s_flareMaterial;
    private static bool s_warned;

    /// <summary>화면 비틀기 값 묶음 (트윈이 직접 바꿈)</summary>
    private sealed class Warp
    {
        public float swirl, pinch, chroma, desat, flash, vignette, ringRadius, ringStrength, ripple;
    }

    // ==========================================
    // 패링: 작고 빠르게 — 반쯤 흑백 + 맞부딪힌 점으로 빨려 들었다 튕김 + 가로 섬광
    // ==========================================
    /// <param name="point">칼이 맞부딪힌 자리 (월드 위치)</param>
    public static void Parry(Vector3 point)
    {
        Camera cam = Camera.main;
        if (!EnsureReady(cam)) return;

        Vector3 p = HitSparkFx.Front(cam, point);
        float view = HitSparkFx.ViewHeight(cam, p);

        // 패링 직후의 슬로우(현실 약 0.3초) 동안 공간이 맞부딪힌 점으로 확 빨려 들었다가 튕겨 돌아옴
        var w = new Warp { desat = 0.75f, chroma = 1f, vignette = 0.25f, flash = 1.4f, ripple = 0.004f };
        Sequence warp = PlayWarp(p, view, radius: 0.15f, ringWidth: 0.035f, w, length: 0.6f);
        warp.Insert(0f, To(() => w.flash, v => w.flash = v, 0f, 0.12f, Ease.OutQuad))
            .Insert(0f, To(() => w.pinch, v => w.pinch = v, 0.55f, 0.05f, Ease.OutCubic))
            .Insert(0f, To(() => w.swirl, v => w.swirl = v, 1.3f, 0.05f, Ease.OutCubic))
            .Insert(0.14f, To(() => w.pinch, v => w.pinch = v, -0.18f, 0.07f, Ease.OutQuad))
            .Insert(0.14f, To(() => w.swirl, v => w.swirl = v, -0.3f, 0.07f, Ease.OutQuad))
            .Insert(0.21f, To(() => w.pinch, v => w.pinch = v, 0f, 0.25f, Ease.OutQuad))
            .Insert(0.21f, To(() => w.swirl, v => w.swirl = v, 0f, 0.25f, Ease.OutQuad))
            .Insert(0.14f, To(() => w.ripple, v => w.ripple = v, 0f, 0.15f, Ease.InQuad))
            .Insert(0.14f, To(() => w.ringRadius, v => w.ringRadius = v, 0.45f, 0.35f, Ease.OutCubic))
            .Insert(0.14f, DOTween.To(v => w.ringStrength = v, 0.03f, 0f, 0.35f).SetEase(Ease.InQuad))
            .Insert(0.14f, To(() => w.chroma, v => w.chroma = v, 0f, 0.35f, Ease.InQuad))
            .Insert(0.18f, To(() => w.desat, v => w.desat = v, 0f, 0.35f, Ease.InQuad))
            .Insert(0.18f, To(() => w.vignette, v => w.vignette = v, 0f, 0.35f, Ease.InQuad));

        Flare(p, view, width: 0.45f, height: 0.01f, life: 0.12f, Color.white);
        Shards(p, view, count: 14, speed: (0.6f, 1.4f), life: (0.2f, 0.35f), size: 0.01f, delay: 0f);
    }

    // ==========================================
    // 반격: 번쩍 → 흑백 정지 + 소용돌이 → 튕기며 충격파·색 복귀·시간 파편
    // ==========================================
    /// <param name="point">맞은 자리 (월드 위치, 예: 몬스터의 가슴)</param>
    /// <param name="scale">전체 크기 배율 (협공처럼 큰 한 방은 1보다 크게)</param>
    /// <param name="holdSeconds">정지가 풀리며 파편·충격파가 튕겨 나오는 시점(현실 초)</param>
    public static void Counter(Vector3 point, float scale = 1f, float holdSeconds = 0.22f)
    {
        Camera cam = Camera.main;
        if (!EnsureReady(cam)) return;

        Vector3 p = HitSparkFx.Front(cam, point);
        float view = HitSparkFx.ViewHeight(cam, p);
        float release = Mathf.Max(0.10f, holdSeconds); // 정지가 풀리고 튕겨 나오는 순간(현실 초)

        var w = new Warp { desat = 1f, chroma = 1f, vignette = 0.38f, flash = 3.2f, ripple = 0.007f };
        Sequence warp = PlayWarp(p, view, radius: 0.32f * scale, ringWidth: 0.065f * scale, w, length: release + 0.65f);
        warp.Insert(0f, To(() => w.flash, v => w.flash = v, 0f, 0.1f, Ease.OutQuad))
            .Insert(0f, To(() => w.swirl, v => w.swirl = v, 1.85f, 0.1f, Ease.OutCubic))
            .Insert(0f, To(() => w.pinch, v => w.pinch = v, 0.52f, 0.1f, Ease.OutCubic))
            .Insert(release, To(() => w.swirl, v => w.swirl = v, -0.58f, 0.09f, Ease.OutQuad))
            .Insert(release, To(() => w.pinch, v => w.pinch = v, -0.3f, 0.08f, Ease.OutQuad))
            .Insert(release + 0.09f, To(() => w.swirl, v => w.swirl = v, 0f, 0.35f, Ease.OutQuad))
            .Insert(release + 0.08f, To(() => w.pinch, v => w.pinch = v, 0f, 0.35f, Ease.OutQuad))
            .Insert(release, To(() => w.ripple, v => w.ripple = v, 0f, 0.12f, Ease.InQuad))
            .Insert(release, To(() => w.ringRadius, v => w.ringRadius = v, 1.08f * scale, 0.48f, Ease.OutCubic))
            .Insert(release, DOTween.To(v => w.ringStrength = v, 0.07f, 0f, 0.48f).SetEase(Ease.InQuad))
            .Insert(release, To(() => w.chroma, v => w.chroma = v, 0f, 0.48f, Ease.InQuad))
            .Insert(release + 0.03f, To(() => w.desat, v => w.desat = v, 0f, 0.42f, Ease.InQuad))
            .Insert(release + 0.03f, To(() => w.vignette, v => w.vignette = v, 0f, 0.42f, Ease.InQuad));

        Flare(p, view, width: 0.65f * scale, height: 0.015f, life: 0.14f, Color.white);
        Shards(p, view, count: Mathf.RoundToInt(36 * scale), speed: (1.0f, 2.6f), life: (0.28f, 0.55f), size: 0.013f, delay: release);
    }

    // ==========================================
    // 화면 비틀기 (현실 시간)
    // ==========================================
    /// <summary>화면을 다 덮는 사각형을 맞은 자리에 세우고, w 값을 매 프레임 머티리얼에 넣는 시퀀스를 돌려줍니다. 끝나면 스스로 지움</summary>
    private static Sequence PlayWarp(Vector3 p, float view, float radius, float ringWidth, Warp w, float length)
    {
        GameObject go = MakeQuad("TimeWarp");
        var material = new Material(s_warpShader) { name = "TimeWarp (runtime)" };
        material.renderQueue = 2501; // 불투명 물체 바로 다음: 체력바·다른 이펙트는 이 위에 그려져 흑백·비틀림을 받지 않음
        material.SetFloat(RadiusId, radius);
        material.SetFloat(RingWidthId, ringWidth);
        go.GetComponent<Renderer>().sharedMaterial = material;

        float startTime = Time.realtimeSinceStartup;
        void Apply()
        {
            Billboard(go.transform, p, view * 4f); // 화면을 넉넉히 덮음
            material.SetFloat(SwirlId, w.swirl);
            material.SetFloat(PinchId, w.pinch);
            material.SetFloat(ChromaId, w.chroma);
            material.SetFloat(DesatId, w.desat);
            material.SetFloat(FlashId, w.flash);
            material.SetFloat(RippleId, w.ripple);
            material.SetFloat(PhaseId, (Time.realtimeSinceStartup - startTime) * 35f); // 물결이 안쪽으로 흐름
            material.SetFloat(VignetteId, w.vignette);
            material.SetFloat(RingRadiusId, w.ringRadius);
            material.SetFloat(RingStrengthId, w.ringStrength);
        }
        Apply();

        Sequence sequence = DOTween.Sequence();
        sequence.AppendInterval(length)
                .OnUpdate(Apply)
                .OnKill(() =>
                {
                    Object.Destroy(material);
                    Object.Destroy(go);
                })
                .SetTarget(go)
                .SetUpdate(true);
        return sequence;
    }

    private static Tweener To(DG.Tweening.Core.DOGetter<float> getter, DG.Tweening.Core.DOSetter<float> setter, float end, float duration, Ease ease) =>
        DOTween.To(getter, setter, end, duration).SetEase(ease);

    // ==========================================
    // 파티클: 가로 렌즈 섬광 / 시간 파편
    // ==========================================
    /// <summary>가로로 길고 얇은 렌즈 섬광 (현실 시간)</summary>
    private static void Flare(Vector3 p, float view, float width, float height, float life, Color color)
    {
        ParticleSystem ps = CreateParticles("TimeFlare", p, s_flareMaterial, unscaled: true);
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = life;
        main.startSize3D = true;
        main.startSizeX = width * view;
        main.startSizeY = height * view * 6f; // 그림 안에서 실제 선은 가운데 1/6 정도
        main.startSizeZ = 1f;
        main.startColor = color;

        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.separateAxes = true;
        size.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f, 8f, 8f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1.15f)));
        size.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.2f)));
        size.z = new ParticleSystem.MinMaxCurve(1f);
        FadeOut(ps, 0.2f);
        Emit(ps, 1);
    }

    /// <summary>
    /// 시간 파편: 맞은 자리에서 날카로운 빛 조각이 튀었다가 급히 멈추며 사라짐.
    /// 나오는 순간은 현실 시간 delay초 뒤(정지가 풀리는 순간), 움직임은 게임 시간
    /// </summary>
    private static void Shards(Vector3 p, float view, int count, (float min, float max) speed, (float min, float max) life, float size, float delay)
    {
        if (delay > 0f)
        {
            DOVirtual.DelayedCall(delay, () => Shards(p, view, count, speed, life, size, 0f), ignoreTimeScale: true);
            return;
        }
        if (Camera.main == null) return;

        ParticleSystem ps = CreateParticles("TimeShards", p, s_sparkMaterial, unscaled: false);
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.min, life.max);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.min * view, speed.max * view);
        main.startSize = new ParticleSystem.MinMaxCurve(size * view * 0.6f, size * view);
        main.startColor = new ParticleSystem.MinMaxGradient(Cyan, Violet);

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle; // 화면과 나란한 원판 방향으로 퍼짐
        shape.radius = 0.02f * view;
        shape.rotation = Quaternion.LookRotation(Camera.main.transform.forward, Camera.main.transform.up).eulerAngles;

        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, -6f, -6f), new Keyframe(0.35f, 0.15f), new Keyframe(1f, 0.05f)));

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.06f;
        renderer.lengthScale = 3f;

        FadeOut(ps, 0.4f);
        ps.gameObject.SetActive(true);
        ps.Play();
    }

    private static ParticleSystem CreateParticles(string name, Vector3 position, Material material, bool unscaled)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = position;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.startSpeed = 0f;
        main.useUnscaledTime = unscaled;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    private static void FadeOut(ParticleSystem ps, float holdUntil)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdUntil), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = gradient;
    }

    private static void Emit(ParticleSystem ps, int count)
    {
        ps.gameObject.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    // ==========================================
    // 공용
    // ==========================================
    private static GameObject MakeQuad(string name)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        Renderer renderer = go.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go;
    }

    /// <summary>카메라를 향하게 세웁니다. (흔들림·샷 전환 중에도 매 프레임)</summary>
    private static void Billboard(Transform t, Vector3 p, float size)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        t.SetPositionAndRotation(p, Quaternion.LookRotation(cam.transform.forward, cam.transform.up));
        t.localScale = new Vector3(size, size, size);
    }

    private static bool EnsureReady(Camera cam)
    {
        if (cam == null) return false;
        if (s_warpShader != null && s_sparkMaterial != null) { RequireOpaqueTexture(cam); return true; }

        s_warpShader = Resources.Load<Shader>("Shaders/TimeWarp");
        Shader additive = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (s_warpShader == null || !s_warpShader.isSupported || additive == null || !additive.isSupported)
        {
            if (!s_warned) Debug.LogWarning("[TimeWarpFx] Resources/Shaders의 TimeWarp·AdditiveFx 셰이더를 쓸 수 없어 이펙트를 건너뜁니다.");
            s_warned = true;
            s_warpShader = null;
            return false;
        }

        s_sparkMaterial = MakeAdditive(additive, FxTextures.Spark(64), 2.2f, "TimeShard");
        s_flareMaterial = MakeAdditive(additive, FxTextures.Flare(128), 2.5f, "TimeFlare");
        RequireOpaqueTexture(cam);
        return true;
    }

    private static void RequireOpaqueTexture(Camera cam)
    {
        if (cam.TryGetComponent(out UniversalAdditionalCameraData data) && !data.requiresColorTexture)
            data.requiresColorTexture = true;
    }

    private static Material MakeAdditive(Shader shader, Texture2D texture, float intensity, string name)
    {
        var material = new Material(shader) { name = name + " (runtime)" };
        material.SetTexture(MainTexId, texture);
        material.SetFloat(IntensityId, intensity);
        material.renderQueue = 3030; // 화면 비틀기(2501) 위에
        return material;
    }
}
