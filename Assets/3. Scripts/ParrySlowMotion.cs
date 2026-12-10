using DG.Tweening;
using UnityEngine;

/// <summary>
/// 반격 시작과 타격에 쓰는 슬로모션입니다.
/// 시작 배속을 기억했다가 현실 시간 기준으로 천천히 돌려놓거나, 정적 후 탄력 있게 가속(SnapSurge)합니다.
/// </summary>
public static class ParrySlowMotion
{
    private static Tween s_tween;
    private static float s_baseScale = 1f;
    private static float s_factor = 1f;

    public static bool IsPlaying => s_tween != null && s_tween.IsActive();

    /// <param name="slowScale">느려지는 정도 (기준 배속에 곱함, 0.1 = 10배 느리게)</param>
    /// <param name="hold">느린 시간이 유지되는 길이(현실 초)</param>
    /// <param name="recover">원래 속도로 돌아오는 데 걸리는 시간(현실 초)</param>
    public static void Play(float slowScale, float hold, float recover)
    {
        Stop();
        if (hold <= 0f && recover <= 0f) return;

        s_baseScale = Time.timeScale;
        s_factor = Mathf.Clamp01(slowScale);
        Apply();
        s_tween = DOTween.Sequence()
                         .AppendInterval(Mathf.Max(0f, hold))
                         .Append(DOTween.To(() => s_factor, f => { s_factor = f; Apply(); }, 1f, Mathf.Max(0f, recover)).SetEase(Ease.InOutSine))
                         .SetUpdate(true)
                         .OnKill(() =>
                         {
                             Time.timeScale = s_baseScale;
                             s_tween = null;
                         });
    }

    /// <summary>
    /// 극저속 정지(hold) 후 overshootScale(> 1.0)로 강하게 튕겨 가속했다가 원래 속도(1.0)로 안착합니다. (33원정대 스타일 시간 완급)
    /// </summary>
    public static void PlaySnapSurge(float slowScale, float hold, float surgeDuration, float overshootScale = 1.42f, float settleDuration = 0.16f)
    {
        Stop();
        if (hold <= 0f && surgeDuration <= 0f) return;

        s_baseScale = Time.timeScale;
        s_factor = Mathf.Clamp(slowScale, 0.005f, 1f);
        Apply();

        float targetOvershoot = Mathf.Max(1f, overshootScale);
        s_tween = DOTween.Sequence()
                         .AppendInterval(Mathf.Max(0f, hold))
                         .Append(DOTween.To(() => s_factor, f => { s_factor = f; Apply(); }, targetOvershoot, Mathf.Max(0.02f, surgeDuration)).SetEase(Ease.OutExpo))
                         .Append(DOTween.To(() => s_factor, f => { s_factor = f; Apply(); }, 1f, Mathf.Max(0.02f, settleDuration)).SetEase(Ease.InOutSine))
                         .SetUpdate(true)
                         .OnKill(() =>
                         {
                             Time.timeScale = s_baseScale;
                             s_tween = null;
                         });
    }

    /// <summary>진행 중이면 멈추고 기준 배속으로 되돌립니다. 다른 곳에서 배속을 바꾸기 전에 부릅니다.</summary>
    public static void Stop() => s_tween?.Kill();

    private static void Apply() => Time.timeScale = s_baseScale * s_factor;
}
