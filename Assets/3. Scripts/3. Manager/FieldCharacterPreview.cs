using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>캐릭터 정보창 무대에 파티원 전체를 세우고, 선택된 캐릭터에 조명을 비춥니다.</summary>
public class FieldCharacterPreview : MonoBehaviour
{
    private sealed class StageMember
    {
        public int partyIndex;
        public int slotOrder;
        public GameObject model;
        public float baseX;
        public float baseYOffset;
        public Vector3 focusOffset;
    }

    private sealed class StageClickRelay : MonoBehaviour, IPointerClickHandler
    {
        public Action<PointerEventData> Clicked;
        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(eventData);
    }

    private static readonly Vector3 StudioPosition = new(0f, -5000f, 0f);
    private const float MemberSpacing = 1.18f;
    private const float SelectedForwardZ = 0.42f;
    private const float UnselectedBackZ = -0.38f;
    private const float StageFieldOfView = 26f;

    private RawImage image;
    private Camera view;
    private Transform modelRoot;
    private RenderTexture texture;
    private Coroutine loading;

    private Light ambientRimLight;
    private Light keySpotLight;
    private Light keyFillLight;

    private static readonly Color BaseSpotColor = new Color32(255, 234, 198, 255);
    private static readonly Color BaseFillColor = new Color32(255, 224, 178, 255);
    private const float BaseSpotIntensity = 16f;
    private const float BaseFillIntensity = 3.6f;
    private const float UpgradePulseDuration = 0.42f;

    private readonly List<StageMember> members = new();
    private int selectedPartyIndex = -1;
    private Vector3 targetSpotPos;
    private Vector3 targetSpotLook;
    private Vector3 targetFillPos;
    private bool hasLightingTarget;
    private float upgradePulseTimer;
    private Color upgradePulseColor = Color.white;
    private Action<int> stageClickCallback;
    private Action framedCallback;

    public void Initialize(RawImage destination)
    {
        image = destination;
        transform.position = StudioPosition;

        modelRoot = new GameObject("Preview model root").transform;
        modelRoot.SetParent(transform, false);

        view = new GameObject("Preview camera").AddComponent<Camera>();
        view.transform.SetParent(transform, false);
        view.enabled = false;
        view.orthographic = false;
        view.fieldOfView = StageFieldOfView;
        view.nearClipPlane = 0.1f;
        view.farClipPlane = 30f;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = Color.clear;
        view.cullingMask = 1 << FieldUIManager.PreviewLayer;
        view.allowHDR = false;
        view.allowMSAA = false;

        texture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32) { name = "Character lineup 3D" };
        view.targetTexture = texture;

        // 비선택 캐릭터 실루엣만 은은히 남겨 주는 쿨톤 림라이트
        ambientRimLight = CreateLight("Stage Ambient Rim", LightType.Point, new Vector3(-1.5f, 3.6f, -3.5f),
            new Color32(105, 118, 170, 255), 1.35f, 18f);

        // 선택된 캐릭터를 정면/상단에서 비추는 스포트라이트 + 근접 필라이트
        keySpotLight = CreateLight("Selected Spotlight", LightType.Spot, new Vector3(0.4f, 2.8f, 4.2f),
            BaseSpotColor, BaseSpotIntensity, 16f);
        keySpotLight.spotAngle = 36f;
        keySpotLight.innerSpotAngle = 14f;

        keyFillLight = CreateLight("Selected Key Fill", LightType.Point, new Vector3(0f, 1.2f, 1.8f),
            BaseFillColor, BaseFillIntensity, 2.1f);

        if (image != null)
        {
            image.raycastTarget = true;
            var relay = image.GetComponent<StageClickRelay>() ?? image.gameObject.AddComponent<StageClickRelay>();
            relay.Clicked = HandleStageClick;
        }
    }

    public void Show(PlayerDataSO character)
    {
        if (character == null)
        {
            Clear();
            return;
        }
        ShowLineup(new[] { character }, 0, null, null);
    }

    public void ShowLineup(PlayerDataSO[] party, int initialSelectedIndex, Action<int> onStageClicked, Action onFramed)
    {
        ResetModels();
        stageClickCallback = onStageClicked;
        framedCallback = onFramed;
        selectedPartyIndex = initialSelectedIndex;

        if (party == null || party.Length == 0)
        {
            Clear();
            return;
        }

        var validEntries = new List<(int index, PlayerDataSO data)>();
        for (int i = 0; i < party.Length; i++)
        {
            if (party[i] != null) validEntries.Add((i, party[i]));
        }

        if (validEntries.Count == 0)
        {
            Clear();
            return;
        }

        if (image != null && image.texture != texture) image.enabled = false;
        modelRoot.gameObject.SetActive(false);

        int count = validEntries.Count;
        Sprite fallback = null;
        for (int s = 0; s < count; s++)
        {
            (int pIdx, PlayerDataSO data) = validEntries[s];
            if (fallback == null) fallback = data.playerturnSprite;

            var prefab = data.fieldPlayerPrefab != null ? data.fieldPlayerPrefab : data.playerPrefab;
            if (prefab == null) continue;

            // 카메라(+Z -> -Z) 기준 화면 좌측이 +X, 우측이 -X
            float x = ((count - 1) * 0.5f - s) * MemberSpacing;
            float z = pIdx == selectedPartyIndex ? SelectedForwardZ : UnselectedBackZ;
            float yaw = count > 1 ? ((count - 1) * 0.5f - s) * -10f : 0f;

            GameObject go = Instantiate(prefab, modelRoot);
            go.transform.localPosition = new Vector3(x, 0f, z);
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            PreparePreviewModel(go, data);

            members.Add(new StageMember
            {
                partyIndex = pIdx,
                slotOrder = s,
                model = go,
                baseX = x
            });
        }

        if (members.Count == 0)
        {
            ShowPortrait(fallback);
            return;
        }

        loading = StartCoroutine(ActivateLineup(fallback));
    }

    public void SetSelectedIndex(int partyIndex)
    {
        selectedPartyIndex = partyIndex;
        UpdateLightingTargets();
    }

    public float GetViewportX(int partyIndex)
    {
        if (view == null) return 0.5f;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].partyIndex != partyIndex || members[i].model == null) continue;
            Vector3 worldPos = members[i].model.transform.position + members[i].focusOffset;
            return Mathf.Clamp01(view.WorldToViewportPoint(worldPos).x);
        }
        return 0.5f;
    }

    public void Clear()
    {
        ResetModels();
        hasLightingTarget = false;
        if (image != null)
        {
            image.enabled = false;
            image.texture = null;
        }
    }

    private IEnumerator ActivateLineup(Sprite fallbackPortrait)
    {
        yield return null;
        loading = null;

        EnsureTextureMatchesImage();
        modelRoot.gameObject.SetActive(true);

        var combinedBounds = new Bounds();
        bool hasBounds = false;

        for (int i = 0; i < members.Count; i++)
        {
            StageMember m = members[i];
            if (m.model == null) continue;

            Animator anim = m.model.GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null)
                anim.Update(0f);

            Renderer[] renderers = m.model.GetComponentsInChildren<Renderer>();
            if (!TryComputeMeshBounds(renderers, out Bounds b)) continue;

            // 파티원 간 키 차이가 과도하지 않도록 무대 표준 키(1.80m)로 통일 정규화
            const float TargetLineupHeight = 1.80f;
            if (b.size.y > 0.2f)
            {
                float normScale = TargetLineupHeight / b.size.y;
                m.model.transform.localScale *= normScale;
                TryComputeMeshBounds(renderers, out b);
            }

            // 발끝 높이를 무대 기준면(StudioPosition.y)으로 통일
            float liftY = StudioPosition.y - b.min.y;
            m.model.transform.position += new Vector3(0f, liftY, 0f);
            m.baseYOffset = m.model.transform.localPosition.y;
            b.center += new Vector3(0f, liftY, 0f);
            m.focusOffset = b.center - m.model.transform.position;

            if (!hasBounds)
            {
                combinedBounds = b;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(b);
            }
        }

        if (!hasBounds)
        {
            ResetModels();
            ShowPortrait(fallbackPortrait);
            yield break;
        }

        float aspect = texture != null && texture.height > 0 ? (float)texture.width / texture.height : 1.5f;
        float halfFovRad = StageFieldOfView * 0.5f * Mathf.Deg2Rad;
        float tanHalfV = Mathf.Tan(halfFovRad);
        float tanHalfH = tanHalfV * Mathf.Max(0.45f, aspect);

        // 캐릭터 발끝이 하단 이름바 바로 위에 꽉 차도록 카메라 거리 계산 (화면 높이 ~82%)
        float halfH = Mathf.Max(0.7f, combinedBounds.extents.y);
        float halfW = Mathf.Max(0.55f, combinedBounds.extents.x);
        float distV = (halfH * 1.18f) / tanHalfV;
        float distH = (halfW * 1.18f) / tanHalfH;
        float camDist = Mathf.Max(distV, distH) + 0.55f;

        Vector3 center = new(combinedBounds.center.x, StudioPosition.y + halfH * 0.96f, StudioPosition.z);
        view.transform.position = center + new Vector3(0.18f, 0.04f, camDist);
        view.transform.LookAt(center);

        UpdateLightingTargets(snapImmediately: true);
        view.Render();
        view.enabled = true;

        if (image != null)
        {
            image.texture = texture;
            image.enabled = true;
        }

        framedCallback?.Invoke();
    }

    private void Update()
    {
        if (view == null || !view.enabled || members.Count == 0) return;

        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime) * 9f;
        for (int i = 0; i < members.Count; i++)
        {
            StageMember m = members[i];
            if (m.model == null) continue;

            float targetZ = m.partyIndex == selectedPartyIndex ? SelectedForwardZ : UnselectedBackZ;
            Vector3 lp = m.model.transform.localPosition;
            if (Mathf.Abs(lp.z - targetZ) > 0.0005f)
            {
                lp.z = Mathf.Lerp(lp.z, targetZ, dt);
                m.model.transform.localPosition = lp;
            }
        }

        if (hasLightingTarget)
        {
            bool lightsMoving = false;
            if (keySpotLight != null)
            {
                Transform st = keySpotLight.transform;
                if ((st.position - targetSpotPos).sqrMagnitude > 0.00001f)
                {
                    st.position = Vector3.Lerp(st.position, targetSpotPos, dt);
                    lightsMoving = true;
                }
                Quaternion desired = Quaternion.LookRotation((targetSpotLook - st.position).normalized);
                if (Quaternion.Angle(st.rotation, desired) > 0.05f)
                {
                    st.rotation = Quaternion.Slerp(st.rotation, desired, dt);
                    lightsMoving = true;
                }
            }
            if (keyFillLight != null)
            {
                Transform ft = keyFillLight.transform;
                if ((ft.position - targetFillPos).sqrMagnitude > 0.00001f)
                {
                    ft.position = Vector3.Lerp(ft.position, targetFillPos, dt);
                    lightsMoving = true;
                }
            }
            if (!lightsMoving) hasLightingTarget = false;
        }

        if (upgradePulseTimer > 0f)
        {
            upgradePulseTimer = Mathf.Max(0f, upgradePulseTimer - Time.unscaledDeltaTime);
            float t = upgradePulseTimer / UpgradePulseDuration;
            float ease = t * t;
            if (keySpotLight != null)
            {
                keySpotLight.intensity = BaseSpotIntensity + 14f * ease;
                keySpotLight.color = Color.Lerp(BaseSpotColor, upgradePulseColor, ease * 0.45f);
            }
            if (keyFillLight != null)
            {
                keyFillLight.intensity = BaseFillIntensity + 4.2f * ease;
                keyFillLight.color = Color.Lerp(BaseFillColor, upgradePulseColor, ease * 0.72f);
            }
        }
    }

    /// <summary>스탯 강화 시 선택된 캐릭터의 무대 조명을 순간적으로 밝힙니다.</summary>
    public void PulseStatUpgrade(CharacterStatType statType)
    {
        upgradePulseColor = statType switch
        {
            CharacterStatType.Vitality => new Color(0.42f, 0.96f, 0.66f, 1f),
            CharacterStatType.Power => new Color(1.0f, 0.72f, 0.34f, 1f),
            CharacterStatType.Defense => new Color(0.58f, 0.82f, 1.0f, 1f),
            CharacterStatType.Luck => new Color(1.0f, 0.90f, 0.46f, 1f),
            _ => Color.white
        };
        upgradePulseTimer = UpgradePulseDuration;
    }

    private static bool TryComputeMeshBounds(Renderer[] renderers, out Bounds bounds)
    {
        bounds = default;
        bool hasMesh = false;
        for (int r = 0; r < renderers.Length; r++)
        {
            Renderer rend = renderers[r];
            if (rend is not SkinnedMeshRenderer && rend is not MeshRenderer) continue;
            if (rend.bounds.size.sqrMagnitude < 0.0001f) continue;
            if (!hasMesh) { bounds = rend.bounds; hasMesh = true; }
            else bounds.Encapsulate(rend.bounds);
        }
        return hasMesh;
    }

    private void UpdateLightingTargets(bool snapImmediately = false)
    {
        StageMember chosen = null;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].partyIndex == selectedPartyIndex)
            {
                chosen = members[i];
                break;
            }
        }
        if (chosen == null && members.Count > 0) chosen = members[0];
        if (chosen == null || chosen.model == null) return;

        Vector3 charCenter = StudioPosition + new Vector3(chosen.baseX, chosen.focusOffset.y, SelectedForwardZ);
        targetSpotLook = charCenter + new Vector3(0f, 0.25f, 0f);
        targetSpotPos = charCenter + new Vector3(0.35f, 2.35f, 3.35f);
        targetFillPos = charCenter + new Vector3(-0.22f, 0.35f, 1.35f);
        hasLightingTarget = true;

        if (snapImmediately)
        {
            if (keySpotLight != null)
            {
                keySpotLight.transform.position = targetSpotPos;
                keySpotLight.transform.LookAt(targetSpotLook);
            }
            if (keyFillLight != null)
                keyFillLight.transform.position = targetFillPos;
        }
    }

    private void HandleStageClick(PointerEventData eventData)
    {
        if (image == null || view == null || members.Count == 0 || stageClickCallback == null) return;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                image.rectTransform, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            return;

        Rect r = image.rectTransform.rect;
        if (r.width <= 1f || r.height <= 1f) return;

        float clickU = (localPt.x - r.x) / r.width;
        float bestDist = float.MaxValue;
        int bestPartyIndex = -1;

        for (int i = 0; i < members.Count; i++)
        {
            float vx = GetViewportX(members[i].partyIndex);
            float dist = Mathf.Abs(vx - clickU);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestPartyIndex = members[i].partyIndex;
            }
        }

        if (bestPartyIndex >= 0 && bestDist <= 0.28f)
            stageClickCallback.Invoke(bestPartyIndex);
    }

    private void EnsureTextureMatchesImage()
    {
        if (image == null || view == null) return;
        Rect r = image.rectTransform.rect;
        if (r.width < 10f || r.height < 10f) return;

        int targetW = Mathf.Clamp(Mathf.RoundToInt(r.width * 1.25f), 640, 1280);
        int targetH = Mathf.Clamp(Mathf.RoundToInt(r.height * 1.25f), 480, 960);
        if (texture != null && Mathf.Abs(texture.width - targetW) < 24 && Mathf.Abs(texture.height - targetH) < 24)
            return;

        view.targetTexture = null;
        if (texture != null)
        {
            texture.Release();
            Destroy(texture);
        }
        texture = new RenderTexture(targetW, targetH, 24, RenderTextureFormat.ARGB32) { name = "Character lineup 3D" };
        view.targetTexture = texture;
    }

    private static void PreparePreviewModel(GameObject model, PlayerDataSO data)
    {
        foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = FieldUIManager.PreviewLayer;
        foreach (MonoBehaviour behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))
            Destroy(behaviour);
        foreach (Collider col in model.GetComponentsInChildren<Collider>(true))
            col.enabled = false;
        foreach (Cloth cloth in model.GetComponentsInChildren<Cloth>(true))
            cloth.enabled = false;

        Animator previewAnimator = model.GetComponentInChildren<Animator>(true);
        if (previewAnimator != null && data.previewAnimator != null)
            previewAnimator.runtimeAnimatorController = data.previewAnimator;

        foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
        {
            animator.applyRootMotion = false;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
    }

    private void ShowPortrait(Sprite portrait)
    {
        if (image == null) return;
        image.texture = portrait != null ? portrait.texture : null;
        image.enabled = image.texture != null;
    }

    private void ResetModels()
    {
        if (loading != null) StopCoroutine(loading);
        loading = null;
        if (view != null) view.enabled = false;
        if (modelRoot != null) modelRoot.gameObject.SetActive(false);
        upgradePulseTimer = 0f;
        if (keySpotLight != null) { keySpotLight.intensity = BaseSpotIntensity; keySpotLight.color = BaseSpotColor; }
        if (keyFillLight != null) { keyFillLight.intensity = BaseFillIntensity; keyFillLight.color = BaseFillColor; }

        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].model != null) Destroy(members[i].model);
        }
        members.Clear();
    }

    private Light CreateLight(string lightName, LightType type, Vector3 localPos, Color color, float intensity, float range)
    {
        var light = new GameObject(lightName).AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.localPosition = localPos;
        light.type = type;
        light.range = range;
        light.intensity = intensity;
        light.color = color;
        light.cullingMask = 1 << FieldUIManager.PreviewLayer;
        return light;
    }

    private void OnDestroy()
    {
        if (view != null) view.targetTexture = null;
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
    }
}
