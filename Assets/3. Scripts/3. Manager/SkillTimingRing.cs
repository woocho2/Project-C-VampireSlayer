using UnityEngine;
using UnityEngine.UI;

/// <summary>Canvas에 시계 방향 원과 원호를 그립니다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SkillTimingRing : MaskableGraphic
{
    [SerializeField, Range(0f, .99f)] private float innerRadiusRatio = .88f;
    [SerializeField, Range(0f, 360f)] private float startDegrees;
    [SerializeField, Range(0f, 360f)] private float sweepDegrees = 360f;

    internal Vector2 Window => new Vector2(startDegrees, sweepDegrees);

    internal void SetWindow(float start, float sweep)
    {
        startDegrees = Mathf.Repeat(start, 360f);
        sweepDegrees = Mathf.Clamp(sweep, 0f, 360f);
        SetVerticesDirty();
    }

    internal bool ContainsAngle(float clockwiseDegrees) =>
        sweepDegrees > 0f && Mathf.Repeat(clockwiseDegrees - startDegrees, 360f) <= sweepDegrees;

    protected override void OnPopulateMesh(VertexHelper vertices)
    {
        vertices.Clear();
        if (sweepDegrees <= 0f) return;

        Rect rect = GetPixelAdjustedRect();
        float radius = Mathf.Min(rect.width, rect.height) * .5f;
        int segments = Mathf.CeilToInt(96f * sweepDegrees / 360f);
        for (int i = 0; i <= segments; i++)
        {
            float angle = (startDegrees + sweepDegrees * i / segments) * Mathf.Deg2Rad;
            Vector2 rim = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            vertices.AddVert(rect.center + rim, color, Vector2.zero);
            vertices.AddVert(rect.center + rim * innerRadiusRatio, color, Vector2.zero);
        }

        for (int i = 0; i < segments; i++)
        {
            int outer = i * 2;
            int nextOuter = outer + 2;
            vertices.AddTriangle(outer, nextOuter, outer + 1);
            vertices.AddTriangle(nextOuter, nextOuter + 1, outer + 1);
        }
    }
}
