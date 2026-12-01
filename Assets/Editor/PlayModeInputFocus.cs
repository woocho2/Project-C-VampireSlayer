using UnityEditor;
using UnityEngine.InputSystem;

/// <summary>
/// 에디터에서 플레이할 때 Game 뷰에 포커스가 없어도 키보드 입력이 게임으로 들어가게 합니다.
/// Input System 기본값은 "Game 뷰에 포커스가 있을 때만 키보드 입력"이라,
/// 플레이 시작 타이밍에 따라 WASD가 먹지 않는 일이 있었습니다.
/// 원래대로 되돌리려면 이 파일을 삭제하면 됩니다. (빌드된 게임에는 영향 없음)
/// </summary>
[InitializeOnLoad]
public static class PlayModeInputFocus
{
    static PlayModeInputFocus()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && InputSystem.settings != null)
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        };
    }
}
