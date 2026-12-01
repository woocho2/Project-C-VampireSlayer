using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// "공간이 뒤틀리는" 화면 효과 (URP 포스트 프로세싱). 두 가지 형태가 있습니다.
///  Play   (반격 타격): 타격 지점으로 화면이 확 빨려 들어갔다가(−) 튕겨 나온 뒤(+) 원래대로,
///                     가장자리 색이 갈라지고(색수차), 순간 흑백에 가깝게 빠졌다가 돌아옴
///  Ripple (포효 등): 중심에서 공간이 물결처럼 여러 번 출렁이며 잦아듦. 색수차만 쓰고 채도는 건드리지 않음
/// 씬에 따로 설정할 것 없이, 처음 호출될 때 전역 Volume을 하나 만들어 재사용합니다. (히트스톱 중에도 움직이도록 현실 시간 기준)
/// </summary>
public static class SpaceWarpEffect
{
    private static Volume s_volume;
    private static LensDistortion s_lens;
    private static ChromaticAberration s_chroma;
    private static ColorAdjustments s_color;

    /// <param name="worldCenter">왜곡의 중심이 될 월드 위치 (예: 맞은 몬스터의 가슴)</param>
    /// <param name="strength">렌즈 왜곡 세기 (0~1)</param>
    /// <param name="duration">전체 길이 (현실 초)</param>
    public static void Play(Camera cam, Vector3 worldCenter, float strength = 0.6f, float duration = 0.5f)
    {
        EnsureVolume(cam);

        Vector3 vp = cam != null ? cam.WorldToViewportPoint(worldCenter) : new Vector3(0.5f, 0.5f, 1f);
        s_lens.center.Override(new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y)));

        DOTween.Kill(s_volume);
        float t = 0f;
        DOTween.To(() => t, x => { t = x; Apply(x, strength); }, 1f, duration)
               .SetEase(Ease.Linear)
               .SetUpdate(true)
               .SetTarget(s_volume)
               .OnComplete(() => Apply(1f, strength));
    }

    /// <summary>
    /// 물결처럼 출렁이는 뒤틀림. 빨려 들어감과 튕겨 나옴을 waves번 반복하며 점점 약해집니다.
    /// </summary>
    /// <param name="worldCenter">물결의 중심 (예: 포효하는 몬스터의 입)</param>
    /// <param name="strength">처음 출렁임의 세기 (0~1)</param>
    /// <param name="duration">전체 길이 (현실 초)</param>
    /// <param name="waves">출렁이는 횟수</param>
    public static void Ripple(Camera cam, Vector3 worldCenter, float strength = 0.35f, float duration = 0.7f, int waves = 3)
    {
        EnsureVolume(cam);

        Vector3 vp = cam != null ? cam.WorldToViewportPoint(worldCenter) : new Vector3(0.5f, 0.5f, 1f);
        s_lens.center.Override(new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y)));

        DOTween.Kill(s_volume);
        float t = 0f;
        DOTween.To(() => t, x => { t = x; ApplyRipple(x, strength, waves); }, 1f, duration)
               .SetEase(Ease.Linear)
               .SetUpdate(true)
               .SetTarget(s_volume)
               .OnComplete(() => ApplyRipple(1f, strength, waves));
    }

    private static void ApplyRipple(float t, float strength, int waves)
    {
        if (s_volume == null) return;

        float decay = (1f - t) * (1f - t); // 처음이 가장 세고 빠르게 잦아듦
        float lens = -strength * Mathf.Sin(t * waves * Mathf.PI * 2f) * decay;

        s_lens.intensity.Override(lens);
        s_lens.scale.Override(1f - Mathf.Abs(lens) * 0.25f);
        s_chroma.intensity.Override(Mathf.Clamp01(decay * 0.8f));
        s_color.saturation.Override(0f);
    }

    private static void Apply(float t, float strength)
    {
        if (s_volume == null) return;

        // 0~15%: 빨려 들어감 → 15~40%: 반대로 튕김 → 40~100%: 서서히 원래대로
        float lens;
        if (t < 0.15f) lens = Mathf.Lerp(0f, -strength, t / 0.15f);
        else if (t < 0.4f) lens = Mathf.Lerp(-strength, strength * 0.4f, (t - 0.15f) / 0.25f);
        else lens = Mathf.Lerp(strength * 0.4f, 0f, (t - 0.4f) / 0.6f);

        s_lens.intensity.Override(lens);
        s_lens.scale.Override(1f - Mathf.Abs(lens) * 0.25f); // 왜곡 때 화면 가장자리의 빈 곳이 보이지 않게 살짝 확대
        s_chroma.intensity.Override(Mathf.Clamp01(1f - t) * 1f);
        s_color.saturation.Override(Mathf.Lerp(-70f, 0f, Mathf.Clamp01(t / 0.6f)));
    }

    private static void EnsureVolume(Camera cam)
    {
        // 카메라에서 포스트 프로세싱이 꺼져 있으면 켭니다.
        if (cam != null && cam.TryGetComponent(out UniversalAdditionalCameraData data)) data.renderPostProcessing = true;

        if (s_volume != null) return; // 씬이 바뀌면 파괴되어 다시 만듦

        var go = new GameObject("SpaceWarpVolume");
        s_volume = go.AddComponent<Volume>();
        s_volume.isGlobal = true;
        s_volume.priority = 100f; // 기존 전역 볼륨보다 우선

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        s_volume.profile = profile;
        s_lens = profile.Add<LensDistortion>(true);
        s_chroma = profile.Add<ChromaticAberration>(true);
        s_color = profile.Add<ColorAdjustments>(true);

        // ColorAdjustments의 다른 값은 기존 볼륨 설정을 덮어쓰지 않도록 채도만 사용
        s_color.postExposure.overrideState = false;
        s_color.contrast.overrideState = false;
        s_color.colorFilter.overrideState = false;
        s_color.hueShift.overrideState = false;

        Apply(1f, 0f);
    }
}
