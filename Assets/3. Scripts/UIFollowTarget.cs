using UnityEngine;

/// <summary>
/// 월드 공간 UI(캔버스)를 대상 캐릭터 옆에 붙여 따라다니게 합니다. 카메라를 향하도록 돌릴 수도 있습니다(빌보드).
/// 현재 씬과 프리팹에서는 사용하지 않습니다. 캐릭터 머리 위 UI 등이 필요할 때 붙여 쓰면 됩니다.
/// </summary>
public class UIFollowTarget : MonoBehaviour
{
    [Header("대상")]
    [Tooltip("따라다닐 캐릭터")]
    public Transform targetCharacter;
    [Tooltip("캐릭터 위치 기준 오프셋 (월드 단위, m)")]
    public Vector3 worldOffset = new Vector3(1f, 1f, 0f);

    [Header("회전")]
    [Tooltip("항상 카메라와 같은 방향을 보게 해서 뒷면이 보이거나 찌그러지지 않게 합니다.")]
    public bool faceCamera = true;

    private Camera mainCam;

    private void Awake()
    {
        mainCam = Camera.main;
    }

    private void LateUpdate()
    {
        if (targetCharacter == null || mainCam == null) return;

        transform.position = targetCharacter.position + worldOffset;

        // 비스듬한 깊이감을 원하면 faceCamera를 끄고 회전을 직접 고정하면 됩니다.
        if (faceCamera) transform.forward = mainCam.transform.forward;
    }

    public void SetTarget(Transform newTarget)
    {
        targetCharacter = newTarget;
    }
}
