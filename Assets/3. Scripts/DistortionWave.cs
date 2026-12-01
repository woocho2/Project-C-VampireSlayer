using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 충격파 모양의 공간 뒤틀림. 고리가 퍼지면서 그 자리의 배경만 휘어 보입니다. (셰이더: Resources/Shaders/ShockwaveDistortion)
/// 카메라 화면(Opaque Texture)을 읽어서 휘게 하므로, 처음 쓸 때 메인 카메라의 Opaque Texture를 켭니다.
/// 셰이더를 찾지 못하면 화면 전체를 휘게 하는 SpaceWarpEffect.Ripple로 대신합니다.
/// 슬로우 모션·히트스톱 중에도 같은 속도로 보이도록 현실 시간으로 움직입니다.
/// </summary>
public static class DistortionWave
{
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int WidthId = Shader.PropertyToID("_Width");
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int TintId = Shader.PropertyToID("_Tint");

    private static Shader s_shader;
    private static bool s_warned;

    public enum Facing
    {
        Camera, // 카메라를 향한 고리 (입·타격 지점에서 터져 나옴)
        Ground  // 바닥에 누운 고리 (발밑에서 주변으로 퍼짐)
    }

    /// <param name="center">고리의 중심 (월드 위치)</param>
    /// <param name="maxRadius">고리가 퍼지는 최대 반지름(m)</param>
    /// <param name="duration">퍼지는 시간(현실 초)</param>
    /// <param name="strength">뒤틀림 세기 (화면 비율, 0.03 ~ 0.1 정도)</param>
    /// <param name="ringWidth">띠 두께 (0 ~ 0.5, 사각형 기준. 클수록 넓게 휨)</param>
    public static void Play(Vector3 center, Facing facing, float maxRadius, float duration, float strength,
                            float ringWidth = 0.08f, float delay = 0f, Color? tint = null)
    {
        Camera cam = Camera.main;
        if (!EnsureReady(cam))
        {
            SpaceWarpEffect.Ripple(cam, center, strength * 6f, duration);
            return;
        }

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "DistortionWave";
        Object.Destroy(go.GetComponent<Collider>());

        Quaternion rotation = facing == Facing.Ground
            ? Quaternion.Euler(90f, 0f, 0f)
            : Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
        go.transform.SetPositionAndRotation(center, rotation);
        go.transform.localScale = Vector3.one * maxRadius * 2f; // 사각형 반 변 = 최대 반지름

        Renderer renderer = go.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var material = new Material(s_shader) { name = "DistortionWave (runtime)" };
        material.SetFloat(WidthId, ringWidth);
        material.SetFloat(StrengthId, strength);
        material.SetFloat(RadiusId, 0.02f);
        material.SetFloat(FadeId, 0f);
        if (tint.HasValue) material.SetColor(TintId, tint.Value);
        renderer.sharedMaterial = material;

        float radius = 0.02f, fade = 0f;
        DOTween.Sequence()
               .AppendInterval(delay)
               .AppendCallback(() => { fade = 1f; material.SetFloat(FadeId, 1f); })
               .Append(DOTween.To(() => radius, r => { radius = r; material.SetFloat(RadiusId, r); }, 0.46f, duration).SetEase(Ease.OutCubic))
               .Join(DOTween.To(() => fade, f => { fade = f; material.SetFloat(FadeId, f); }, 0f, duration).SetEase(Ease.InQuad))
               .OnComplete(() =>
               {
                   Object.Destroy(material);
                   Object.Destroy(go);
               })
               .SetTarget(go)
               .SetUpdate(true);
    }

    private static bool EnsureReady(Camera cam)
    {
        if (cam == null) return false;

        if (s_shader == null) s_shader = Resources.Load<Shader>("Shaders/ShockwaveDistortion");
        if (s_shader == null || !s_shader.isSupported)
        {
            if (!s_warned) Debug.LogWarning("[DistortionWave] Resources/Shaders/ShockwaveDistortion 셰이더를 쓸 수 없어 화면 전체 뒤틀림으로 대신합니다.");
            s_warned = true;
            return false;
        }

        // 화면을 읽어서 휘게 하려면 카메라의 Opaque Texture가 필요합니다.
        if (cam.TryGetComponent(out UniversalAdditionalCameraData data) && !data.requiresColorTexture)
            data.requiresColorTexture = true;
        return true;
    }
}
