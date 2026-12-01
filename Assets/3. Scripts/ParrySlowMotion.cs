using DG.Tweening;
using UnityEngine;

/// <summary>
/// 패링 순간 시간이 확 느려졌다가 원래 속도로 돌아오는 연출.
/// 처음 부를 때의 배속(예: 슬로우 패턴의 재생 속도)을 기억했다가 그 배속 기준으로 늦추고, 끝나면 그 배속으로 되돌립니다.
/// 느린 동안 다시 부르면 기준 배속은 그대로 두고 처음부터 다시 느려집니다. (연속 패링)
/// 길이는 현실 시간 기준입니다.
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
        if (!IsPlaying) s_baseScale = Time.timeScale;
        s_tween?.Kill();

        s_factor = slowScale;
        Apply();
        s_tween = DOTween.Sequence()
                         .AppendInterval(hold)
                         .Append(DOTween.To(() => s_factor, f => { s_factor = f; Apply(); }, 1f, recover).SetEase(Ease.InQuad))
                         .SetUpdate(true)
                         .OnKill(() => s_tween = null);
    }

    /// <summary>진행 중이면 멈추고 기준 배속으로 되돌립니다. 다른 곳에서 배속을 바꾸기 전에 부릅니다.</summary>
    public static void Stop()
    {
        if (!IsPlaying) return;
        s_tween.Kill();
        Time.timeScale = s_baseScale;
    }

    private static void Apply() => Time.timeScale = s_baseScale * s_factor;
}
