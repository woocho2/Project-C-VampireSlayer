using DG.Tweening;
using UnityEngine;

/// <summary>
/// 포효의 음파 연출.
///  - 공간 뒤틀림(DistortionWave): 입 앞에서 터져 나오는 굴절 고리 3겹 + 발밑에서 주변으로 퍼지는 굴절 고리
///  - 옅은 선 고리(LineRenderer): 굴절 고리의 테두리를 살짝 보이게 해서 음파의 모양을 읽히게 함
///     입 앞: 카메라를 향한 고리가 빠르게 터져 나옴 / 발밑: 바닥에 붙은 고리가 넓게 퍼짐
/// 씬에 따로 설정할 것 없이 Play만 부르면 됩니다. 슬로우 모션 중에도 같은 속도로 보이도록 현실 시간으로 움직입니다.
/// </summary>
public static class RoarShockwave
{
    private const int Segments = 64;
    private static Material s_material;

    /// <param name="mouth">입 앞 위치 (카메라를 향한 고리의 중심)</param>
    /// <param name="ground">발밑 위치 (바닥 고리의 중심)</param>
    /// <param name="groundRadius">바닥 고리가 퍼지는 최대 반지름(m). 아군이 서 있는 거리보다 크게</param>
    public static void Play(Vector3 mouth, Vector3 ground, Color color, float groundRadius = 9f)
    {
        Camera cam = Camera.main;
        Quaternion facing = cam != null ? Quaternion.LookRotation(cam.transform.position - mouth) : Quaternion.identity;

        // 공간 뒤틀림: 입 앞 3겹(시간차) + 발밑 1겹
        for (int i = 0; i < 3; i++)
            DistortionWave.Play(mouth, DistortionWave.Facing.Camera, maxRadius: 2.6f + i * 0.9f, duration: 0.55f,
                                strength: 0.06f - i * 0.012f, ringWidth: 0.1f, delay: i * 0.1f);
        DistortionWave.Play(ground + Vector3.up * 0.05f, DistortionWave.Facing.Ground, maxRadius: groundRadius, duration: 0.8f,
                            strength: 0.04f, ringWidth: 0.06f, delay: 0.05f);

        color.a *= 0.35f; // 선 고리는 테두리만 살짝

        // 입 앞: 세 겹이 시간차를 두고 터져 나옴
        for (int i = 0; i < 3; i++)
            Spawn(mouth, facing, vertical: true, color, startRadius: 0.15f, endRadius: 1.6f + i * 0.5f,
                  startWidth: 0.12f, duration: 0.45f, delay: i * 0.08f);

        // 발밑: 두 겹이 넓게 퍼짐
        Quaternion flat = Quaternion.Euler(90f, 0f, 0f);
        for (int i = 0; i < 2; i++)
            Spawn(ground + Vector3.up * 0.08f, flat, vertical: false, color, startRadius: 0.5f, endRadius: groundRadius * (1f - i * 0.25f),
                  startWidth: 0.35f, duration: 0.75f, delay: 0.05f + i * 0.12f);
    }

    private static void Spawn(Vector3 center, Quaternion rotation, bool vertical, Color color,
                              float startRadius, float endRadius, float startWidth, float duration, float delay)
    {
        var go = new GameObject(vertical ? "RoarWave_Mouth" : "RoarWave_Ground");
        go.transform.SetPositionAndRotation(center, rotation);
        go.transform.localScale = Vector3.one * startRadius;

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = Segments;
        line.alignment = LineAlignment.TransformZ; // 고리 평면에 납작하게 그림
        line.numCapVertices = 0;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = GetMaterial();
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f)); // 반지름 1 원 → 크기로 반지름 조절
        }

        Color clear = new Color(color.r, color.g, color.b, 0f);
        line.startColor = line.endColor = clear;
        line.widthMultiplier = startWidth;

        float alpha = 0f;
        DOTween.Sequence()
               .AppendInterval(delay)
               .AppendCallback(() => alpha = color.a)
               .Append(go.transform.DOScale(endRadius, duration).SetEase(Ease.OutCubic))
               .Join(DOTween.To(() => line.widthMultiplier, w => line.widthMultiplier = w, startWidth * 0.15f, duration).SetEase(Ease.InQuad))
               .Join(DOTween.To(() => alpha, a => { alpha = a; line.startColor = line.endColor = new Color(color.r, color.g, color.b, a); }, 0f, duration)
                            .SetEase(Ease.InQuad))
               .OnComplete(() => Object.Destroy(go))
               .SetTarget(go)
               .SetUpdate(true);
    }

    private static Material GetMaterial()
    {
        if (s_material != null) return s_material;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        s_material = new Material(shader) { name = "RoarWave (runtime)" };
        return s_material;
    }
}
