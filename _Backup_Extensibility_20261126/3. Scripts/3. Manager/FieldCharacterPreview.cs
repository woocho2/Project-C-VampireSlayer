using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>캐릭터 데이터의 모델과 Animator를 정보창 전용 카메라로 렌더링합니다.</summary>
public class FieldCharacterPreview : MonoBehaviour
{
    private static readonly Vector3 StudioPosition = new(0, -5000, 0);
    private RawImage image;
    private Camera view;
    private Transform modelRoot;
    private GameObject model;
    private RenderTexture texture;
    private Coroutine loading;

    public void Initialize(RawImage destination)
    {
        image = destination;
        transform.position = StudioPosition;
        modelRoot = new GameObject("Preview model root").transform;
        modelRoot.SetParent(transform, false);

        view = new GameObject("Preview camera").AddComponent<Camera>();
        view.transform.SetParent(transform, false);
        view.enabled = false;
        view.orthographic = true;
        view.nearClipPlane = .05f;
        view.farClipPlane = 20;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = new Color32(22, 17, 29, 255);
        view.cullingMask = 1 << FieldUIManager.PreviewLayer;
        view.allowHDR = false;
        view.allowMSAA = false;
        texture = new RenderTexture(600, 675, 24, RenderTextureFormat.ARGB32) { name = "Character portrait 3D" };
        view.targetTexture = texture;

        AddLight(new Vector3(-2, 4, 3), new Color32(255, 228, 202, 255), 4f);
        AddLight(new Vector3(2, 2, -1), new Color32(175, 166, 244, 255), 2f);
    }

    public void Show(PlayerDataSO character)
    {
        ResetModel();
        var prefab = character.fieldPlayerPrefab != null ? character.fieldPlayerPrefab : character.playerPrefab;
        if (prefab == null)
        {
            ShowPortrait(character.playerturnSprite);
            return;
        }

        // Keep the last rendered frame visible while the next model is prepared.
        if (image.texture != texture) image.enabled = false;

        modelRoot.gameObject.SetActive(false);
        model = Instantiate(prefab, modelRoot);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = FieldUIManager.PreviewLayer;
        foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))
            Destroy(behaviour);
        foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (var cloth in model.GetComponentsInChildren<Cloth>(true))
            cloth.enabled = false;
        var previewAnimator = model.GetComponentInChildren<Animator>(true);
        if (previewAnimator != null && character.previewAnimator != null)
            previewAnimator.runtimeAnimatorController = character.previewAnimator;

        foreach (var animator in model.GetComponentsInChildren<Animator>(true))
        {
            animator.applyRootMotion = false;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        loading = StartCoroutine(ActivatePreview(character.playerturnSprite));
    }

    private IEnumerator ActivatePreview(Sprite fallbackPortrait)
    {
        yield return null;
        loading = null;
        modelRoot.gameObject.SetActive(true);
        var animator = model.GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.Update(0f);

        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            ResetModel();
            ShowPortrait(fallbackPortrait);
            yield break;
        }

        var bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        var focus = bounds.center;
        view.transform.position = focus + new Vector3(1.8f, .12f, 6f);
        view.transform.LookAt(focus);
        view.orthographicSize = Mathf.Max(.5f, bounds.extents.y * 1.18f, bounds.extents.x * 1.35f);
        view.Render();
        view.enabled = true;
        image.texture = texture;
        image.enabled = true;
    }

    public void Clear()
    {
        ResetModel();
        image.enabled = false;
        image.texture = null;
    }

    private void ShowPortrait(Sprite portrait)
    {
        image.texture = portrait != null ? portrait.texture : null;
        image.enabled = image.texture != null;
    }

    private void ResetModel()
    {
        if (loading != null) StopCoroutine(loading);
        loading = null;
        view.enabled = false;
        modelRoot.gameObject.SetActive(false);
        if (model != null) Destroy(model);
        model = null;
    }

    private void AddLight(Vector3 position, Color color, float intensity)
    {
        var light = new GameObject("Preview light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.localPosition = position;
        light.type = LightType.Point;
        light.range = 10;
        light.intensity = intensity;
        light.color = color;
        light.cullingMask = 1 << FieldUIManager.PreviewLayer;
    }

    private void OnDestroy()
    {
        if (view != null) view.targetTexture = null;
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
    }
}
