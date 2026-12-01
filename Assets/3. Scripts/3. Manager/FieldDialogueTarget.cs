using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>필드 오브젝트에 붙이면 정해 둔 거리 안에서 대화를 열 수 있습니다.</summary>
[DisallowMultipleComponent]
public sealed class FieldDialogueTarget : MonoBehaviour
{
    [SerializeField] private string displayName;
    [SerializeField, Min(0.1f)] private float interactionDistance = 2.5f;
    [SerializeField, TextArea(2, 5)] private string[] lines = Array.Empty<string>();
    [SerializeField, Tooltip("UTF-8 대화 CSV 파일")]
    private TextAsset dialogueCsv;
    [SerializeField, Tooltip("CSV의 dialogue_id와 같은 값")]
    private string dialogueId;
    [FormerlySerializedAs("grantsCounterRune")]
    [SerializeField, Tooltip("플레이어가 이 대상과 상호작용하면 얻는 룬입니다.")]
    private RuneType rewardRune;
    [SerializeField, Tooltip("룬을 얻기 전까지 표시할 필드 이펙트입니다.")]
    private GameObject runeGlow;
    [SerializeField, Tooltip("상호작용 시 파티 전원의 HP를 회복합니다.")]
    private bool restoresPartyHP;

    private static readonly List<FieldDialogueTarget> activeTargets = new();

    private FieldDialogueLine[] dialogueLines;

    internal string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
    internal RuneType RewardRune => rewardRune;
    internal bool RestoresPartyHP => restoresPartyHP;
    internal FieldDialogueLine[] GetDialogueLines() => dialogueLines ??= LoadDialogueLines();

    private void OnEnable()
    {
        dialogueLines = null;
        activeTargets.Add(this);
        if (runeGlow != null)
            runeGlow.SetActive(rewardRune != RuneType.None && GameManager.Instance?.HasRune(rewardRune) != true);
    }

    internal static void HideCollectedRuneGlow(RuneType rune)
    {
        foreach (var target in activeTargets)
        {
            if (target.rewardRune == rune && target.runeGlow != null)
                target.runeGlow.SetActive(false);
        }
    }

    private void OnValidate() => dialogueLines = null;

    private FieldDialogueLine[] LoadDialogueLines()
    {
        bool hasId = !string.IsNullOrWhiteSpace(dialogueId);
        if (dialogueCsv != null && hasId)
        {
            try
            {
                string id = dialogueId.Trim();
                var csvLines = FieldDialogueCsv.ReadDialogue(dialogueCsv.text, id);
                if (csvLines.Length > 0) return csvLines;
                Debug.LogWarning($"'{dialogueCsv.name}' CSV에 대화 ID '{id}'가 없습니다.", this);
            }
            catch (FormatException error)
            {
                Debug.LogWarning($"'{dialogueCsv.name}' CSV를 읽을 수 없습니다. {error.Message}", this);
            }
        }
        else if (dialogueCsv != null || hasId)
        {
            Debug.LogWarning("대화를 연결하려면 Dialogue Csv와 Dialogue Id를 모두 지정하세요.", this);
        }

        if (lines == null) return Array.Empty<FieldDialogueLine>();
        var fallback = new List<FieldDialogueLine>(lines.Length);
        foreach (string line in lines)
        {
            if (!string.IsNullOrWhiteSpace(line)) fallback.Add(new FieldDialogueLine(null, line));
        }
        return fallback.ToArray();
    }

    private void OnDisable() => activeTargets.Remove(this);

    internal static FieldDialogueTarget FindClosest(Vector3 position)
    {
        FieldDialogueTarget closest = null;
        float closestDistanceSquared = float.PositiveInfinity;
        foreach (var target in activeTargets)
        {
            float distanceSquared = (target.transform.position - position).sqrMagnitude;
            if (distanceSquared >= closestDistanceSquared || !target.IsWithinRange(distanceSquared) ||
                target.GetDialogueLines().Length == 0) continue;

            closest = target;
            closestDistanceSquared = distanceSquared;
        }

        return closest;
    }

    private bool IsWithinRange(float distanceSquared) => distanceSquared <= interactionDistance * interactionDistance;
}
