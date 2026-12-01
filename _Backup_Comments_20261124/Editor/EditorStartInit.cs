using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
public class EditorStartInit
{
    static EditorStartInit()
    {
        // CLI(batchmode)에서 자동 테스트를 돌릴 때는 적용하지 않습니다.
        // 시작 씬을 강제로 바꾸면 테스트 러너가 자기 초기화 씬을 못 열어 멈추기 때문입니다.
        if (UnityEngine.Application.isBatchMode)
        {
            EditorSceneManager.playModeStartScene = null;
            return;
        }

        var pathOfFirstScene = EditorBuildSettings.scenes[0].path;
        var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(pathOfFirstScene);
        EditorSceneManager.playModeStartScene = sceneAsset;
    }
}