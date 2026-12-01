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
    [FormerlySerializedAs("grantsCounterRune")]
    [SerializeField, Tooltip("플레이어가 이 대상과 상호작용하면 얻는 룬입니다.")]
    private RuneType rewardRune;
    [SerializeField, Tooltip("상호작용 시 파티 전원의 HP를 회복합니다.")]
    private bool restoresPartyHP;

    private static readonly List<FieldDialogueTarget> activeTargets = new();

    internal string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
    internal RuneType RewardRune => rewardRune;
    internal bool RestoresPartyHP => restoresPartyHP;
    internal string[] GetDialogueLines() => Array.FindAll(lines, HasText);

    private void OnEnable() => activeTargets.Add(this);
    private void OnDisable() => activeTargets.Remove(this);

    internal static FieldDialogueTarget FindClosest(Vector3 position)
    {
        FieldDialogueTarget closest = null;
        float closestDistanceSquared = float.PositiveInfinity;
        foreach (var target in activeTargets)
        {
            float distanceSquared = (target.transform.position - position).sqrMagnitude;
            if (distanceSquared >= closestDistanceSquared || !target.IsWithinRange(distanceSquared) ||
                !Array.Exists(target.lines, HasText)) continue;

            closest = target;
            closestDistanceSquared = distanceSquared;
        }

        return closest;
    }

    private bool IsWithinRange(float distanceSquared) => distanceSquared <= interactionDistance * interactionDistance;

    private static bool HasText(string line) => !string.IsNullOrWhiteSpace(line);
}
