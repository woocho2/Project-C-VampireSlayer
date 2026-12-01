using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 필드 화면 UI. 현재 조작 중인 캐릭터의 초상화만 켜 줍니다. (PartyManager가 캐릭터를 바꿀 때 호출)
/// </summary>
public class FieldUIManager : MonoBehaviour
{
    public static FieldUIManager Instance { get; private set; }

    [SerializeField] GameObject m_gameInfoPanel;
    [SerializeField] Image m_DavidMask;
    [SerializeField] Image m_TeresMask;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        if (m_gameInfoPanel != null) m_gameInfoPanel.SetActive(true);
    }

    /// <summary>
    /// 조작 중인 캐릭터의 초상화만 켭니다.
    /// activeIndex는 GameManager.partyMembers 기준 인덱스 (0 = David, 1 = Teres). 파티 구성이 바뀌면 여기도 맞춰야 합니다.
    /// </summary>
    public void UpdatePartyUI(int activeIndex)
    {
        if (m_DavidMask != null) m_DavidMask.gameObject.SetActive(activeIndex == 0);
        if (m_TeresMask != null) m_TeresMask.gameObject.SetActive(activeIndex == 1);
    }
}
