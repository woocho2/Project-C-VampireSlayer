using System.Collections.Generic;
using UnityEngine;
using Unity.Cinemachine;
using UnityEngine.InputSystem;

/// <summary>
/// 필드 플레이어 루트(컨트롤러들이 붙은 오브젝트)에 붙어, 파티원의 모델을 자식으로 만들고 교체합니다.
/// 컨트롤러(이동/전투/애니메이션)는 루트에 하나만 있고, 교체 시 캐릭터 데이터와 Animator만 바꿔 끼웁니다.
/// </summary>
public class PartyManager : MonoBehaviour
{
    [System.Serializable]
    public class PartyMember
    {
        public PlayerDataSO data;
        public GameObject visualInstance; // 생성된 자식 모델
        public int partyIndex;            // GameManager.partyMembers 안에서의 인덱스
    }

    [Header("카메라 설정")]
    public CinemachineCamera freeLookCamera;

    [Header("디버그용 (인스펙터 확인용)")]
    public List<PartyMember> spawnedParty = new List<PartyMember>();

    private PlayerMoveController m_moveController;
    private PlayerCombatController m_combatController;
    private PlayerAniController m_aniController;
    private PlayerInputController m_inputController;

    private int m_activeSlot = -1; // spawnedParty 안에서의 인덱스

    /// <summary>액션 중이거나 공중에 있으면 교체하지 않습니다. (모션이 끊기거나 칼 상태가 꼬이는 것 방지)</summary>
    public bool CanSwap =>
        spawnedParty.Count > 1 &&
        (m_combatController == null || !m_combatController.IsBusy) &&
        (m_moveController == null || m_moveController.IsGrounded);

    private void Start()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.partyMembers == null || gm.partyMembers.Length == 0)
        {
            Debug.LogError("[PartyManager] GameManager에 파티 데이터가 없습니다.", this);
            return;
        }

        m_moveController = GetComponent<PlayerMoveController>();
        m_combatController = GetComponent<PlayerCombatController>();
        m_aniController = GetComponent<PlayerAniController>();
        m_inputController = GetComponent<PlayerInputController>();

        // 전투에서 이기고 돌아왔다면 전투를 시작했던 자리로 이동합니다.
        // CharacterController가 켜져 있으면 위치 지정이 무시될 수 있어 잠깐 끄고 옮깁니다.
        bool returnedFromBattle = gm.TryConsumeReturnPoint(out Vector3 returnPos, out Quaternion returnRot);
        if (returnedFromBattle && TryGetComponent(out CharacterController movingCC))
        {
            movingCC.enabled = false;
            transform.SetPositionAndRotation(returnPos, returnRot);
            movingCC.enabled = true;
        }

        // CharacterController는 바닥에서 Skin Width만큼 떠서 멈춥니다. (현재 0.08 = 8cm)
        // 모델을 그만큼 내려서 발이 실제 바닥에 닿게 합니다. 캡슐 설정을 바꿔도 자동으로 맞춰집니다.
        Vector3 visualOffset = Vector3.zero;
        if (TryGetComponent(out CharacterController cc))
            visualOffset.y = cc.center.y - cc.height * 0.5f - cc.skinWidth;

        // 1. 파티원 모델을 자식으로 생성 (빈 슬롯이나 프리팹이 없는 데이터는 건너뜀)
        PlayerDataSO[] party = gm.partyMembers;
        for (int i = 0; i < party.Length; i++)
        {
            if (party[i] == null) continue;
            if (party[i].fieldPlayerPrefab == null)
            {
                Debug.LogError($"[PartyManager] {party[i].playerName}의 fieldPlayerPrefab이 비어 있습니다.", party[i]);
                continue;
            }

            GameObject visual = Instantiate(party[i].fieldPlayerPrefab, transform);
            visual.transform.localPosition = visualOffset;
            visual.transform.localRotation = Quaternion.identity;
            visual.SetActive(false);

            spawnedParty.Add(new PartyMember { data = party[i], visualInstance = visual, partyIndex = i });
        }

        if (spawnedParty.Count == 0)
        {
            Debug.LogError("[PartyManager] 생성할 수 있는 파티원이 없습니다.", this);
            return;
        }

        // 2. 카메라 추적 대상은 루트이므로 한 번만 지정합니다.
        if (freeLookCamera != null)
        {
            freeLookCamera.Target.TrackingTarget = transform;
            // 순간이동한 경우 카메라가 시작 위치에서 날아오지 않고 바로 붙도록 이전 상태를 버립니다.
            if (returnedFromBattle) freeLookCamera.PreviousStateIsValid = false;
        }

        // 3. GameManager에 저장된 캐릭터로 시작 (null 슬롯이 있어도 인덱스가 어긋나지 않게 partyIndex로 찾음)
        int startSlot = spawnedParty.FindIndex(m => m.partyIndex == gm.currentPartyIndex);
        ActivateSlot(startSlot >= 0 ? startSlot : 0, gm.ConsumeBattlePartyPopup());
    }

    private void Update()
    {
        if (Keyboard.current == null || FieldUIManager.Instance?.IsFieldInputBlocked == true) return;

        // T 키: 다음 캐릭터로 교체
        if (Keyboard.current.tKey.wasPressedThisFrame) SwapToNextCharacter();
    }

    public void SwapToNextCharacter()
    {
        if (m_activeSlot < 0 || !CanSwap) return;
        ActivateSlot((m_activeSlot + 1) % spawnedParty.Count);
    }

    private void ActivateSlot(int slot, bool showPartyPopup = true)
    {
        // 기존 캐릭터를 먼저 끄고 새 캐릭터를 켭니다. (GetComponentInChildren이 새 캐릭터만 찾도록)
        if (m_activeSlot >= 0 && m_activeSlot != slot) spawnedParty[m_activeSlot].visualInstance.SetActive(false);
        m_activeSlot = slot;

        PartyMember member = spawnedParty[slot];
        member.visualInstance.SetActive(true);
        IgnoreSelfCollision(member.visualInstance);

        // 순서 중요: Animator를 먼저 연결해야 Setup에서 새 캐릭터의 모션에 값을 넣을 수 있습니다.
        if (m_aniController != null) m_aniController.BindAnimator();
        if (m_inputController != null) m_inputController.ClearBufferedInput();
        if (m_moveController != null) m_moveController.Setup(member.data);
        if (m_combatController != null) m_combatController.Setup(member.data);

        GameManager.Instance.currentPartyIndex = member.partyIndex;
        GameManager.Instance.playerData = member.data;

        if (FieldUIManager.Instance != null) FieldUIManager.Instance.UpdatePartyUI(member.partyIndex, showPartyPopup);
    }

    /// <summary>
    /// 캐릭터 모델 안의 콜라이더(예: David의 옷 시뮬레이션용 다리 캡슐 5개)와
    /// 루트의 CharacterController가 서로 부딪히지 않게 합니다.
    /// 부딪히면 CharacterController가 자기 다리에 걸려 움직이지 못합니다.
    /// 비활성 콜라이더에는 적용할 수 없으므로, 모델을 켤 때마다 호출합니다.
    /// </summary>
    private void IgnoreSelfCollision(GameObject visual)
    {
        if (!TryGetComponent(out CharacterController cc)) return;
        foreach (Collider col in visual.GetComponentsInChildren<Collider>())
        {
            if (col != cc) Physics.IgnoreCollision(cc, col, true);
        }
    }
}
