using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>씬 Canvas에 배치된 상호작용 안내와 대화창에 내용을 표시합니다.</summary>
public sealed class FieldDialogueUI : MonoBehaviour
{
    [SerializeField] private RectTransform prompt;
    [SerializeField] private TMP_Text promptName;
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text speaker;
    [SerializeField] private TMP_Text body;
    [SerializeField] private TMP_Text progress;
    [SerializeField] private Button nextButton;
    [SerializeField] private TMP_Text nextLabel;
    [SerializeField] private Button closeButton;

    private FieldDialogueTarget nearbyTarget;
    private FieldDialogueLine[] currentLines;
    private string defaultSpeaker;
    private int lineIndex;
    private Action closed;

    public bool IsOpen => panel != null && panel.gameObject.activeSelf;

    internal void Initialize(Action onClosed)
    {
        closed = onClosed;
        UIPanelTransition.HideImmediately(prompt.gameObject);
        UIPanelTransition.HideImmediately(panel.gameObject);
        nextButton.onClick.AddListener(Advance);
        closeButton.onClick.AddListener(Close);
    }

    internal void RefreshTarget(Transform player)
    {
        var target = player != null ? FieldDialogueTarget.FindClosest(player.position) : null;
        if (ReferenceEquals(nearbyTarget, target)) return;

        nearbyTarget = target;
        if (target == null) UIPanelTransition.Hide(prompt.gameObject);
        else
        {
            promptName.text = target.DisplayName;
            UIPanelTransition.Show(prompt.gameObject);
        }
    }

    internal FieldDialogueTarget OpenNearbyDialogue()
    {
        var target = nearbyTarget;
        if (target == null) return null;

        var lines = target.GetDialogueLines();
        if (lines.Length == 0) return null;

        defaultSpeaker = target.DisplayName;
        currentLines = lines;
        lineIndex = 0;
        ShowLine();
        RefreshTarget(null);
        UIPanelTransition.Show(panel.gameObject);
        return target;
    }

    internal void Advance()
    {
        if (!IsOpen || currentLines == null) return;
        if (++lineIndex == currentLines.Length) Close();
        else ShowLine();
    }

    internal void Close()
    {
        if (!IsOpen || currentLines == null) return;
        currentLines = null;
        UIPanelTransition.Hide(panel.gameObject, closed);
    }

    internal void CloseImmediately()
    {
        if (!IsOpen) return;
        currentLines = null;
        UIPanelTransition.HideImmediately(panel.gameObject);
        closed?.Invoke();
    }

    private void ShowLine()
    {
        var line = currentLines[lineIndex];
        speaker.text = string.IsNullOrEmpty(line.Speaker) ? defaultSpeaker : line.Speaker;
        body.text = line.Text;
        progress.text = $"{lineIndex + 1} / {currentLines.Length}";
        nextLabel.text = lineIndex == currentLines.Length - 1 ? "F  닫기" : "F  다음";
    }
}
