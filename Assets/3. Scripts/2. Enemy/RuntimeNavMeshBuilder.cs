using System;
using Unity.AI.Navigation;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[RequireComponent(typeof(NavMeshSurface))]
public class RuntimeNavMeshBuilder : MonoBehaviour
{
#if UNITY_EDITOR
    [NonSerialized] private bool hasBuiltEditorPreview;
#endif

    private void Awake()
    {
        if (!Application.isPlaying) return;

        NavMeshSurface surface = GetComponent<NavMeshSurface>();
        if (surface != null)
        {
            surface.BuildNavMesh();
        }
    }

#if UNITY_EDITOR
    private void OnEnable()
    {
        if (Application.isPlaying) return;

        hasBuiltEditorPreview = false;
        EditorApplication.delayCall += EnsureEditorPreviewNavMesh;
    }

    private void OnDisable()
    {
        EditorApplication.delayCall -= EnsureEditorPreviewNavMesh;
    }

    private void EnsureEditorPreviewNavMesh()
    {
        if (this == null || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || hasBuiltEditorPreview)
            return;

        NavMeshSurface surface = GetComponent<NavMeshSurface>();
        if (surface == null) return;

        bool needsBuild = surface.navMeshData == null ||
            Mathf.Abs(surface.navMeshData.sourceBounds.size.x - surface.size.x) > 1f ||
            Mathf.Abs(surface.navMeshData.sourceBounds.size.z - surface.size.z) > 1f;

        hasBuiltEditorPreview = true;
        if (needsBuild)
        {
            surface.BuildNavMesh();
            SceneView.RepaintAll();
        }
    }
#endif
}
