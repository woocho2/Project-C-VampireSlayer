using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
public sealed class UIPanelTransition : MonoBehaviour
{
    public enum EffectKind
    {
        [InspectorName("페이드 인")] FadeIn,
        [InspectorName("페이드 아웃")] FadeOut,
        [InspectorName("슬라이드")] Slide,
        [InspectorName("스케일")] Scale,
        [InspectorName("깜빡임")] Blink,
        [InspectorName("커졌다 복귀")] Pulse,
        [InspectorName("펀치")] Punch,
        [InspectorName("흔들림")] Shake,
        [InspectorName("회전")] Rotate,
        [InspectorName("색상 강조")] Tint
    }

    [Serializable]
    public sealed class Effect
    {
        [SerializeField] internal EffectKind kind;
        [SerializeField] internal RectTransform target;
        [SerializeField, Min(0f)] internal float delay;
        [SerializeField, Min(0f)] internal float duration = .22f;
        [SerializeField] internal Ease ease = Ease.OutCubic;
        [SerializeField] internal float amount;
        [SerializeField] internal Vector2 offset = new Vector2(0f, -12f);
        [SerializeField, Min(1)] internal int repeats = 2;
        [SerializeField] internal Color color = new Color(1f, .83f, .64f);

        public Effect() { }

        internal Effect(EffectKind kind, float duration, Ease ease, float amount = 0f, Vector2 offset = default)
        {
            this.kind = kind;
            this.duration = duration;
            this.ease = ease;
            this.amount = amount;
            this.offset = offset;
        }
    }

    [SerializeField] private List<Effect> showEffects = new()
    {
        new(EffectKind.FadeIn, .22f, Ease.OutCubic),
        new(EffectKind.Slide, .22f, Ease.OutCubic, offset: new Vector2(0f, -12f))
    };
    [SerializeField] private List<Effect> hideEffects = new()
    {
        new(EffectKind.FadeOut, .16f, Ease.InCubic),
        new(EffectKind.Slide, .16f, Ease.InCubic, offset: new Vector2(0f, -12f))
    };
    [SerializeField] private List<Effect> emphasisEffects = new();

    private enum Phase { Show, Hide, Emphasis }
    private enum Channel { Opacity, Position, Scale, Rotation, Color }

    private sealed class Pose
    {
        internal readonly RectTransform rect;
        internal readonly CanvasGroup group;
        internal readonly Graphic graphic;
        internal readonly Vector2 position;
        internal readonly Vector3 scale;
        internal readonly Quaternion rotation;
        internal readonly float alpha;
        internal readonly Color tint;

        internal Pose(RectTransform rect)
        {
            this.rect = rect;
            group = rect.GetComponent<CanvasGroup>();
            graphic = rect.GetComponent<Graphic>();
            position = rect.anchoredPosition;
            scale = rect.localScale;
            rotation = rect.localRotation;
            alpha = group != null ? group.alpha : graphic != null ? graphic.color.a : 1f;
            tint = graphic != null ? graphic.color : Color.white;
        }

        internal float Opacity
        {
            get => group != null ? group.alpha : graphic != null ? graphic.color.a : alpha;
            set
            {
                if (group != null) group.alpha = value;
                else if (graphic != null)
                {
                    Color current = graphic.color;
                    current.a = value;
                    graphic.color = current;
                }
            }
        }

        internal void SetTint(Color value)
        {
            if (graphic == null) return;
            value.a = graphic.color.a;
            graphic.color = value;
        }

        internal void Restore(Channel channel)
        {
            if (rect == null) return;
            switch (channel)
            {
                case Channel.Opacity: Opacity = alpha; break;
                case Channel.Position: rect.anchoredPosition = position; break;
                case Channel.Scale: rect.localScale = scale; break;
                case Channel.Rotation: rect.localRotation = rotation; break;
                case Channel.Color: SetTint(tint); break;
            }
        }
    }

    private readonly Dictionary<RectTransform, Pose> poses = new();
    private readonly HashSet<(Pose pose, Channel channel)> changed = new();
    private readonly Dictionary<(Pose pose, Channel channel), float> trackEnds = new();
    private Pose root;
    private bool restInteractable;
    private bool restRaycasts;
    private bool wantsVisible;
    private bool queuedEmphasis;
    private Phase playing;
    private Tween motion;

    internal static bool WantsVisible(GameObject panel)
    {
        if (panel == null || !panel.activeSelf) return false;
        return !panel.TryGetComponent(out UIPanelTransition transition) ||
            !transition.enabled || transition.root == null || transition.wantsVisible;
    }

    internal static void Show(GameObject panel) => SetVisible(panel, true, false, null);

    internal static void Hide(GameObject panel, Action onHidden = null) => SetVisible(panel, false, false, onHidden);

    internal static void HideImmediately(GameObject panel) => SetVisible(panel, false, true, null);

    internal static void Emphasize(GameObject panel)
    {
        if (panel != null && panel.TryGetComponent(out UIPanelTransition transition))
            transition.PlayEmphasis();
    }

    /// <summary>표시된 UI의 강조 리스트를 재생합니다. 버튼의 UnityEvent에도 연결할 수 있습니다.</summary>
    public void PlayEmphasis()
    {
        if (!isActiveAndEnabled || emphasisEffects == null || emphasisEffects.Count == 0) return;
        Initialize();
        if (!wantsVisible) return;
        if (motion != null && playing == Phase.Show)
        {
            queuedEmphasis = true;
            return;
        }

        StopMotion();
        RestorePose();
        Play(emphasisEffects, Phase.Emphasis, null);
    }

    private static void SetVisible(GameObject panel, bool visible, bool immediate, Action onHidden)
    {
        if (panel == null) return;
        if (panel.TryGetComponent(out UIPanelTransition transition) && transition.enabled)
        {
            transition.Apply(visible, immediate, onHidden);
            return;
        }
        panel.SetActive(visible);
        if (!visible) onHidden?.Invoke();
    }

    private void Apply(bool visible, bool immediate, Action onHidden)
    {
        Initialize();
        if (!immediate && wantsVisible == visible && (motion != null || gameObject.activeSelf == visible))
            return;

        StopMotion();
        if (!visible) queuedEmphasis = false;
        wantsVisible = visible;
        root.group.interactable = visible && restInteractable;
        root.group.blocksRaycasts = visible && restRaycasts;

        Phase phase = visible ? Phase.Show : Phase.Hide;
        bool openingFromHidden = visible && !gameObject.activeSelf;
        if (openingFromHidden && !immediate) PrimeShowPose();
        if (visible) gameObject.SetActive(true);

        if (immediate || !gameObject.activeInHierarchy)
        {
            Finish(phase, onHidden);
            return;
        }

        Play(visible ? showEffects : hideEffects, phase, onHidden);
    }

    private void Initialize()
    {
        if (root != null) return;
        root = GetPose((RectTransform)transform);
        restInteractable = root.group.interactable;
        restRaycasts = root.group.blocksRaycasts;
        wantsVisible = gameObject.activeSelf;
    }

    private Pose GetPose(RectTransform target)
    {
        if (!poses.TryGetValue(target, out Pose pose))
        {
            pose = new Pose(target);
            poses.Add(target, pose);
        }
        return pose;
    }

    private void PrimeShowPose()
    {
        if (showEffects == null) return;
        trackEnds.Clear();
        foreach (Effect effect in showEffects)
        {
            if (effect == null) continue;
            Pose pose = effect.target != null ? GetPose(effect.target) : root;
            var track = (pose, GetChannel(effect.kind));
            if (trackEnds.ContainsKey(track)) continue;
            trackEnds.Add(track, 0f);
            switch (effect.kind)
            {
                case EffectKind.FadeIn: pose.Opacity = pose.alpha * Mathf.Clamp01(effect.amount); break;
                case EffectKind.Slide: pose.rect.anchoredPosition = pose.position + effect.offset; break;
                case EffectKind.Scale: pose.rect.localScale = pose.scale * ScaleFactor(effect.amount); break;
                case EffectKind.Rotate: pose.rect.localRotation = RotatedPose(pose, effect.amount); break;
                default: continue;
            }
            changed.Add(track);
        }
    }

    private void Play(List<Effect> effects, Phase phase, Action onHidden)
    {
        trackEnds.Clear();
        Sequence sequence = null;
        if (effects != null)
        {
            foreach (Effect effect in effects)
            {
                if (effect == null) continue;
                Pose pose = effect.target != null ? GetPose(effect.target) : root;
                Channel channel = GetChannel(effect.kind);
                var track = (pose, channel);
                trackEnds.TryGetValue(track, out float lastEnd);
                float start = Mathf.Max(effect.delay, lastEnd);
                Tween tween = BuildTween(effect, pose, phase);
                if (tween == null) continue;
                tween.SetEase(effect.ease);
                sequence ??= DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
                trackEnds[track] = start + tween.Duration();
                sequence.Insert(start, tween);
                changed.Add(track);
            }
        }
        if (sequence == null)
        {
            Finish(phase, onHidden);
            return;
        }
        if (phase == Phase.Show)
        {
            changed.RemoveWhere(track =>
            {
                if (trackEnds.ContainsKey(track)) return false;
                track.pose.Restore(track.channel);
                return true;
            });
        }
        playing = phase;
        motion = sequence.OnComplete(() => Finish(phase, onHidden));
    }

    private static Channel GetChannel(EffectKind kind) => kind switch
    {
        EffectKind.Slide or EffectKind.Shake => Channel.Position,
        EffectKind.Scale or EffectKind.Pulse or EffectKind.Punch => Channel.Scale,
        EffectKind.Rotate => Channel.Rotation,
        EffectKind.Tint => Channel.Color,
        _ => Channel.Opacity
    };

    private static Tween BuildTween(Effect effect, Pose pose, Phase phase)
    {
        bool emphasis = phase == Phase.Emphasis;
        bool hiding = phase == Phase.Hide;
        float duration = Mathf.Max(.0001f, effect.duration);
        int repeats = Mathf.Clamp(effect.repeats, 1, int.MaxValue / 2);
        float leg = duration / (2f * repeats);
        float opacity = pose.alpha * Mathf.Clamp01(effect.amount);
        var rect = pose.rect;

        switch (effect.kind)
        {
            case EffectKind.FadeIn:
                var fade = DOTween.To(() => pose.Opacity, value => pose.Opacity = value, pose.alpha, duration);
                return emphasis ? fade.From(opacity, false) : fade;
            case EffectKind.FadeOut:
                return DOTween.To(() => pose.Opacity, value => pose.Opacity = value, opacity, emphasis ? duration * .5f : duration)
                    .SetLoops(emphasis ? 2 : 1, LoopType.Yoyo);
            case EffectKind.Slide:
                return rect.DOAnchorPos(pose.position + (hiding || emphasis ? effect.offset : Vector2.zero), emphasis ? duration * .5f : duration)
                    .SetLoops(emphasis ? 2 : 1, LoopType.Yoyo);
            case EffectKind.Scale:
                return rect.DOScale(pose.scale * (hiding || emphasis ? ScaleFactor(effect.amount) : 1f), emphasis ? duration * .5f : duration)
                    .SetLoops(emphasis ? 2 : 1, LoopType.Yoyo);
            case EffectKind.Blink:
                return DOTween.To(() => pose.Opacity, value => pose.Opacity = value, opacity, leg).SetLoops(repeats * 2, LoopType.Yoyo);
            case EffectKind.Pulse:
                return rect.DOScale(pose.scale * ScaleFactor(effect.amount), leg).SetLoops(repeats * 2, LoopType.Yoyo);
            case EffectKind.Punch:
                return effect.amount == 0f ? null : rect.DOPunchScale(pose.scale * effect.amount, duration, repeats, .45f);
            case EffectKind.Shake:
                return effect.offset == Vector2.zero ? null : rect.DOShakeAnchorPos(duration, effect.offset, repeats);
            case EffectKind.Rotate:
                return rect.DOLocalRotateQuaternion(hiding || emphasis ? RotatedPose(pose, effect.amount) : pose.rotation, emphasis ? duration * .5f : duration)
                    .SetLoops(emphasis ? 2 : 1, LoopType.Yoyo);
            case EffectKind.Tint:
                if (pose.graphic == null) return null;
                return DOTween.To(() => pose.graphic.color, pose.SetTint, effect.color, leg).SetLoops(repeats * 2, LoopType.Yoyo);
            default:
                return null;
        }
    }

    private static float ScaleFactor(float amount) => Mathf.Max(.001f, amount);

    private static Quaternion RotatedPose(Pose pose, float degrees) => pose.rotation * Quaternion.Euler(0f, 0f, degrees);

    private void Finish(Phase phase, Action onHidden)
    {
        motion = null;
        RestorePose();
        if (phase == Phase.Hide)
        {
            gameObject.SetActive(false);
            onHidden?.Invoke();
        }
        else if (queuedEmphasis)
        {
            queuedEmphasis = false;
            PlayEmphasis();
        }
    }

    private void OnDisable()
    {
        StopMotion();
        queuedEmphasis = false;
        RestorePose();
        if (root != null && !wantsVisible && gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void StopMotion()
    {
        motion?.Kill();
        motion = null;
    }

    private void RestorePose()
    {
        foreach (var track in changed) track.pose.Restore(track.channel);
        changed.Clear();
    }
}
