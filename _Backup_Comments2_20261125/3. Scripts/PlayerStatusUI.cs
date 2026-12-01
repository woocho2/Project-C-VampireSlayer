using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 전투 화면 하단의 아군 상태창 한 칸 (초상화, 이름, HP 바, AP 바).
/// BattleManager가 전투 시작 때 아군 유닛과 연결(UnitController.LinkUI)하고, 이후 값이 바뀔 때마다 갱신됩니다.
/// </summary>
public class PlayerStatusUI : MonoBehaviour
{
    [Header("UI 연결")]
    public Image portraitImage;
    public Slider hpSlider;
    public Slider apSlider;
    public TextMeshProUGUI txt_Name;

    /// <summary>유닛이 전투에 배치될 때 한 번 호출되어 기본값을 채우고 상태창을 켭니다.</summary>
    public void SetupUI(Sprite portrait, int maxHP, int currentHP, int maxAP, int currentAP, string name)
    {
        if (portraitImage != null) portraitImage.sprite = portrait;
        if (txt_Name != null) txt_Name.text = name;

        if (hpSlider != null)
        {
            hpSlider.maxValue = maxHP;
            hpSlider.value = currentHP;
        }

        if (apSlider != null)
        {
            apSlider.maxValue = maxAP;
            apSlider.value = currentAP;
        }

        gameObject.SetActive(true);
    }

    public void UpdateHP(int currentHP)
    {
        if (hpSlider != null) hpSlider.value = currentHP;
    }

    public void UpdateAP(int currentAP)
    {
        if (apSlider != null) apSlider.value = currentAP;
    }
}
