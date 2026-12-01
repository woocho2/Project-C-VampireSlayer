using DG.Tweening;
using UnityEngine;

/// <summary>
/// 적 공격 직전에 몬스터 앞쪽을 번쩍 비추는 예고 섬광입니다. ("지금 온다" 신호)
/// 대상 아래에 포인트 라이트를 하나 만들어 재사용하며, 슬로우 모션 중에도 같은 속도로 번쩍이도록 현실 시간으로 움직입니다.
/// </summary>
public static class TelegraphFlash
{
    private const string LightName = "TelegraphLight";

    public static void Play(Transform target, Color color, float peakIntensity = 8f, float range = 5f, float rise = 0.06f, float fall = 0.32f)
    {
        if (target == null) return;

        Light light = GetOrCreateLight(target, range);
        light.color = color;
        light.DOKill();
        light.enabled = true;
        light.intensity = 0f;

        DOTween.Sequence()
               .Append(light.DOIntensity(peakIntensity, rise).SetEase(Ease.OutQuad))
               .Append(light.DOIntensity(0f, fall).SetEase(Ease.InQuad))
               .OnComplete(() => { if (light != null) light.enabled = false; })
               .SetTarget(light)
               .SetUpdate(true);
    }

    private static Light GetOrCreateLight(Transform target, float range)
    {
        Transform existing = target.Find(LightName);
        if (existing != null && existing.TryGetComponent(out Light found)) return found;

        var go = new GameObject(LightName);
        go.transform.SetParent(target, false);
        go.transform.localPosition = new Vector3(0f, 1.3f, 0.8f); // 몬스터 가슴 높이, 정면 쪽
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = range;
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
    }
}
