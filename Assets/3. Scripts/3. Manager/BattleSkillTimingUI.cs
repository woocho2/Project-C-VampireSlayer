using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>스킬 사용 중 두 원의 입력 타이밍을 순서대로 판정합니다.</summary>
public sealed class BattleSkillTimingUI : MonoBehaviour
{
    [Serializable]
    private class Beat
    {
        public GameObject root;
        public Image face;
        public SkillTimingRing successArc;
        public RectTransform needle;
        public TMP_Text label;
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

    private int hits;
    public bool Succeeded { get; private set; }

    internal IEnumerator Play()
    {
        Succeeded = false;
        hits = 0;
        if (!enabled) yield break;

        ResetBeat(first, "1");
        ResetBeat(second, "2");
        gameObject.SetActive(true);
        instruction.text = "금색 구간에서 SPACE";
        instruction.color = Text;

        yield return PlayBeat(first);
        if (!isActiveAndEnabled) yield break;
        yield return new WaitForSecondsRealtime(beatGap);
        if (!isActiveAndEnabled) yield break;
        first.root.SetActive(false);
        yield return PlayBeat(second);
        if (!isActiveAndEnabled) yield break;

        Succeeded = hits == 2;
        instruction.text = Succeeded ? "스킬 피해 1.5배" : $"적중 {hits} / 2";
        instruction.color = Succeeded ? Hit : Text;
        yield return new WaitForSecondsRealtime(resultDisplaySeconds);
        gameObject.SetActive(false);
    }

    internal void Cancel()
    {
        Succeeded = false;
        gameObject.SetActive(false);
    }

    private static void ResetBeat(Beat beat, string order)
    {
        beat.root.SetActive(false);
        beat.label.text = order;
        beat.label.color = Text;
    }

    private IEnumerator PlayBeat(Beat beat)
    {
        beat.face.color = Ready;
        beat.needle.localRotation = Quaternion.identity;
        beat.needle.gameObject.SetActive(true);
        beat.root.SetActive(true);
        float start = Time.unscaledTime;
        bool hit = false;
        while (isActiveAndEnabled)
        {
            float progress = Mathf.Clamp01((Time.unscaledTime - start) / secondsPerTurn);
            float degrees = progress * 360f;
            beat.needle.localRotation = Quaternion.Euler(0f, 0f, -degrees);
            bool pressed = Keyboard.current?.spaceKey.wasPressedThisFrame == true;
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
