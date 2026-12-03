using UnityEditor;
using UnityEngine;
using Kind = UIPanelTransition.EffectKind;

[CustomEditor(typeof(UIPanelTransition))]
[CanEditMultipleObjects]
public sealed class UIPanelTransitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.HelpBox("다른 속성은 동시에 재생됩니다. 같은 대상의 같은 속성은 리스트 순서로 이어서 재생됩니다. "
            + "대상을 비워 두면 이 패널에 적용됩니다.", MessageType.Info);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("showEffects"), new GUIContent("열기 효과"), true);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("hideEffects"), new GUIContent("닫기 효과"), true);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("emphasisEffects"), new GUIContent("강조 효과"), true);
        serializedObject.ApplyModifiedProperties();
    }
}

[CustomPropertyDrawer(typeof(UIPanelTransition.Effect))]
public sealed class UIPanelEffectDrawer : PropertyDrawer
{
    private static float Line => EditorGUIUtility.singleLineHeight;
    private static float Spacing => EditorGUIUtility.standardVerticalSpacing;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (!property.isExpanded) return Line;

        Kind kind = ReadKind(property);
        int rows = 6 + (kind is Kind.Blink or Kind.Pulse or Kind.Punch or Kind.Shake or Kind.Tint ? 2 : 1);
        return rows * Line + (rows - 1) * Spacing;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        SerializedProperty kindProp = property.FindPropertyRelative("kind");
        SerializedProperty seconds = property.FindPropertyRelative("duration");
        Kind kind = ReadKind(property);
        Rect row = new Rect(position.x, position.y, position.width, Line);
        string kindLabel = kindProp.hasMultipleDifferentValues || kindProp.enumValueIndex < 0 ? "효과" : kindProp.enumDisplayNames[kindProp.enumValueIndex];
        property.isExpanded = EditorGUI.Foldout(row, property.isExpanded, $"{kindLabel}  ·  {seconds.floatValue:0.##}초", true);
        if (property.isExpanded)
        {
            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();
            Draw(ref row, property, "kind", "효과 종류");
            if (EditorGUI.EndChangeCheck()) SetTypeDefaults(property, ReadKind(property));
            Draw(ref row, property, "target", "대상", "비워 두면 이 패널. 자식의 페이드는 CanvasGroup 또는 Image 같은 Graphic을 사용합니다.");
            Draw(ref row, property, "delay", "시작 지연 (초)");
            Draw(ref row, property, "duration", "지속 시간 (초)", "반복 효과는 모든 반복을 포함한 총 시간입니다.");
            Draw(ref row, property, "ease", "속도 곡선");

            switch (kind)
            {
                case Kind.FadeIn: Draw(ref row, property, "amount", "시작 투명도", "0은 투명, 1은 원래 투명도입니다."); break;
                case Kind.FadeOut: Draw(ref row, property, "amount", "끝 투명도", "0은 투명, 1은 원래 투명도입니다."); break;
                case Kind.Slide: Draw(ref row, property, "offset", "이동 거리", "열기에서는 시작 위치, 닫기에서는 도착 위치의 오프셋입니다."); break;
                case Kind.Scale: Draw(ref row, property, "amount", "크기 배율", "0.98은 원래 크기의 98%입니다."); break;
                case Kind.Blink:
                    Draw(ref row, property, "amount", "최저 투명도");
                    Draw(ref row, property, "repeats", "깜빡임 횟수");
                    break;
                case Kind.Pulse:
                    Draw(ref row, property, "amount", "정점 크기 배율", "1.05는 5% 커졌다가 돌아옵니다.");
                    Draw(ref row, property, "repeats", "반복 횟수");
                    break;
                case Kind.Punch:
                    Draw(ref row, property, "amount", "크기 변화량", "0.08은 원래 크기의 8%만큼 튑니다.");
                    Draw(ref row, property, "repeats", "진동 횟수");
                    break;
                case Kind.Shake:
                    Draw(ref row, property, "offset", "흔들림 강도 X / Y");
                    Draw(ref row, property, "repeats", "진동 횟수");
                    break;
                case Kind.Rotate: Draw(ref row, property, "amount", "회전 각도"); break;
                case Kind.Tint:
                    Draw(ref row, property, "color", "강조 색상", "대상에 Image 또는 TMP 텍스트 같은 Graphic이 있어야 합니다.");
                    Draw(ref row, property, "repeats", "반복 횟수");
                    break;
            }
            EditorGUI.indentLevel--;
        }
        EditorGUI.EndProperty();
    }

    private static void SetTypeDefaults(SerializedProperty property, Kind kind)
    {
        property.FindPropertyRelative("amount").floatValue = kind switch
        {
            Kind.Scale => .98f,
            Kind.Blink => .35f,
            Kind.Pulse => 1.05f,
            Kind.Punch => .07f,
            Kind.Rotate => 8f,
            _ => 0f
        };
        if (kind is Kind.Slide or Kind.Shake)
            property.FindPropertyRelative("offset").vector2Value = kind == Kind.Shake ? new Vector2(6f, 4f) : new Vector2(0f, -12f);
        property.FindPropertyRelative("repeats").intValue = kind switch
        {
            Kind.Blink => 2,
            Kind.Shake or Kind.Punch => 7,
            _ => 1
        };
    }

    private static Kind ReadKind(SerializedProperty property) => (Kind)property.FindPropertyRelative("kind").enumValueIndex;

    private static void Draw(ref Rect row, SerializedProperty property, string name, string label, string tooltip = "")
    {
        row.y += Line + Spacing;
        EditorGUI.PropertyField(row, property.FindPropertyRelative(name), new GUIContent(label, tooltip));
    }
}
