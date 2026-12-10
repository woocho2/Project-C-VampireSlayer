using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>스킬에 설정된 순서대로 원을 하나씩 표시하고 입력 타이밍을 판정합니다.</summary>
public sealed class BattleSkillTimingUI : MonoBehaviour
{
    [Serializable]
    private class Beat
    {
        public GameObject root = null;
        public Image face = null;
        public SkillTimingRing successArc = null;
        public RectTransform needle = null;
        public TMP_Text label = null;
    }

    [SerializeField] private Beat first;
    [SerializeField] private Beat second;
    [SerializeField] private TMP_Text instruction;
    [SerializeField, Min(.1f)] private float secondsPerTurn = 1.18f;
    [SerializeField, Min(0f)] private float beatGap = .19f;
    [SerializeField, Min(0f)] private float resultDisplaySeconds = .28f;

    private static readonly Color Ready = Color.white;
    private static readonly Color32 Hit = new(133, 222, 189, 255);
    private static readonly Color32 Miss = new(217, 126, 126, 255);
    private static readonly Color32 Text = new(247, 232, 218, 255);

    private Vector2 firstDefaultWindow;
    private Vector2 secondDefaultWindow;
    private int hits;
    public bool Succeeded { get; private set; }

    private void Awake()
    {
        firstDefaultWindow = first.successArc.Window;
        secondDefaultWindow = second.successArc.Window;
        if (instruction != null) instruction.text = "SPACE";
    }

    internal IEnumerator Play(BattleSkill skill)
    {
        Succeeded = false;
        hits = 0;
        if (!enabled) yield break;

        first.root.SetActive(false);
        second.root.SetActive(false);
        gameObject.SetActive(true);
        instruction.text = "SPACE";
        instruction.color = Text;

        SkillTimingBeat[] pattern = skill?.timingPattern;
        bool hasPattern = pattern is { Length: > 0 };
        int count = hasPattern ? pattern.Length : 2;
        for (int i = 0; i < count; i++)
        {
            bool useFirst = i % 2 == 0;
            Beat beat = useFirst ? first : second;
            Vector2 window = useFirst ? firstDefaultWindow : secondDefaultWindow;
            SkillTimingBeat entry = hasPattern ? pattern[i] : default;
            if (entry.sweepDegrees > 0f)
                window = new Vector2(entry.startDegrees, entry.sweepDegrees);

            beat.successArc.SetWindow(window.x, window.y);
            beat.label.text = $"{i + 1} / {count}";
            beat.label.color = Text;
            float duration = Mathf.Max(.1f, entry.secondsPerTurn > 0f ? entry.secondsPerTurn : secondsPerTurn);
            yield return PlayBeat(beat, duration, entry.counterclockwise);
            if (!isActiveAndEnabled) yield break;

            if (i + 1 < count)
            {
                yield return new WaitForSecondsRealtime(beatGap);
                if (!isActiveAndEnabled) yield break;
                beat.root.SetActive(false);
            }
        }

        Succeeded = hits == count;
        instruction.text = Succeeded ? (skill != null ? skill.GetPerfectBonusText() : "완벽 적중!") : $"적중 {hits} / {count}";
        instruction.color = Succeeded ? Hit : Text;
        yield return new WaitForSecondsRealtime(resultDisplaySeconds);
        gameObject.SetActive(false);
    }

    internal void Cancel()
    {
        Succeeded = false;
        gameObject.SetActive(false);
    }

    private IEnumerator PlayBeat(Beat beat, float duration, bool counterclockwise)
    {
        beat.face.color = Ready;
        beat.needle.localRotation = Quaternion.identity;
        beat.needle.gameObject.SetActive(true);
        beat.root.SetActive(true);
        float start = Time.unscaledTime;
        int openedFrame = Time.frameCount;
        float rotation = counterclockwise ? -360f : 360f;
        bool hit = false;
        while (isActiveAndEnabled)
        {
            float progress = Mathf.Clamp01((Time.unscaledTime - start) / duration);
            float degrees = progress * rotation;
            beat.needle.localRotation = Quaternion.Euler(0f, 0f, -degrees);
            bool pressed = Time.frameCount != openedFrame && Keyboard.current?.spaceKey.wasPressedThisFrame == true;
            if (pressed || progress >= 1f)
            {
                hit = pressed && progress < 1f && beat.successArc.ContainsAngle(degrees);
                break;
            }

            yield return null;
        }

        if (!isActiveAndEnabled) yield break;
        if (hit) hits++;
        Color feedback = hit ? Hit : Miss;
        beat.face.color = Color.Lerp(Ready, feedback, .55f);
        beat.label.color = feedback;
        beat.label.text = hit ? "적중" : "실패";
    }
}
