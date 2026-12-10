using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 전투 자유 조준 시 화면 중앙의 원형 점 크로스헤어, 적중 링 피드백, AP 안내를 표시합니다.
/// 씬 Canvas 아래의 Free Aim Overlay 오브젝트에 연결되어 동작합니다.
/// </summary>
public sealed class BattleFreeAimUI : MonoBehaviour
{
    private static readonly Color DefaultDot = new Color(0.95f, 0.92f, 0.86f, 0.95f);
    private static readonly Color TargetDot = new Color(0.86f, 0.24f, 0.28f, 1f);
    private static readonly Color IceTargetDot = new Color(0.42f, 0.84f, 0.96f, 1f);
    private static readonly Color EmptyApDot = new Color(0.56f, 0.54f, 0.58f, 0.65f);
    private static readonly Color HitRingColor = new Color(0.87f, 0.75f, 0.46f, 1f);

    private static Sprite s_dotSprite;
    private static Sprite s_ringSprite;

    [SerializeField] private Image m_centerDot;
    [SerializeField] private Image m_hitRing;
    [SerializeField] private TMP_Text m_apReadout;
    [SerializeField] private TMP_Text m_hintText;

    private float m_shotPop;
    private float m_hitRingProgress = 1f;
    private float m_warningTimer;
    private bool m_hasTarget;
    private bool m_hasEnoughAp = true;
    private FreeAimStyle m_style = FreeAimStyle.Gun;

    /// <summary>Canvas 아래에 기본 점 크로스헤어 UI를 구성합니다.</summary>
    public static BattleFreeAimUI CreateInCanvas(Transform canvasParent, TMP_FontAsset font) => CreateRuntime(canvasParent, font);

    internal static BattleFreeAimUI CreateRuntime(Transform canvasParent, TMP_FontAsset font)
    {
        var rootGo = new GameObject("Free Aim Overlay", typeof(RectTransform));
        rootGo.transform.SetParent(canvasParent, false);
        var rootRect = rootGo.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        var ui = rootGo.AddComponent<BattleFreeAimUI>();
        ui.BuildLayout(rootRect, font);
        rootGo.SetActive(false);
        return ui;
    }

    private void Awake()
    {
        EnsureRuntimeSpritesAssigned();
    }

    private void EnsureRuntimeSpritesAssigned()
    {
        EnsureSprites();
        if (m_hitRing != null && m_hitRing.sprite == null) m_hitRing.sprite = s_ringSprite;
        if (m_centerDot != null && m_centerDot.sprite == null) m_centerDot.sprite = s_dotSprite;
    }

    private void BuildLayout(RectTransform root, TMP_FontAsset font)
    {
        EnsureSprites();

        // 적중 시 잠깐 퍼지는 얇은 원형 링
        m_hitRing = CreateCircleImage(root, "HitRing", s_ringSprite, new Vector2(22f, 22f), Color.clear);

        // 중앙 원형 점 (어두운 외곽선 포함)
        m_centerDot = CreateCircleImage(root, "CenterDot", s_dotSprite, new Vector2(10f, 10f), DefaultDot);

        // 크로스헤어 하단 AP 표시
        m_apReadout = CreateLabel(root, "ApReadout", font, new Vector2(0f, -34f), new Vector2(220f, 28f), 17f, HitRingColor);

        // 화면 하단 다크 판타지 조작 힌트 바
        var hintBarGo = new GameObject("FreeAimHintBar", typeof(RectTransform), typeof(Image));
        hintBarGo.transform.SetParent(root, false);
        var barRt = (RectTransform)hintBarGo.transform;
        barRt.anchorMin = new Vector2(0.5f, 0f);
        barRt.anchorMax = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = new Vector2(0f, 46f);
        barRt.sizeDelta = new Vector2(460f, 38f);
        var barImg = hintBarGo.GetComponent<Image>();
        barImg.color = new Color(0.045f, 0.052f, 0.075f, 0.88f);
        barImg.raycastTarget = false;

        m_hintText = CreateLabel(barRt, "FreeAimHint", font, Vector2.zero, new Vector2(440f, 34f), 15.5f, DefaultDot);
    }

    internal void Show(FreeAimStyle style, int currentAp, int maxAp, int apCost)
    {
        EnsureRuntimeSpritesAssigned();
        m_style = style;
        m_shotPop = 0f;
        m_hitRingProgress = 1f;
        m_warningTimer = 0f;
        m_hasTarget = false;
        gameObject.SetActive(true);
        UpdateStatus(currentAp, maxAp, apCost, false);
        m_hintText.text = $"<color=#DEC485>[좌클릭]</color> 사격 (AP -{apCost})    ·    <color=#DEC485>[우클릭 떼기]</color> 조준 해제";
    }

    internal void Hide()
    {
        gameObject.SetActive(false);
    }

    internal void UpdateStatus(int currentAp, int maxAp, int apCost, bool hoveringEnemy)
    {
        m_hasTarget = hoveringEnemy;
        m_hasEnoughAp = currentAp >= apCost;

        if (m_warningTimer <= 0f)
        {
            m_apReadout.text = m_hasEnoughAp
                ? $"AP  {currentAp} / {maxAp}"
                : $"AP 부족  ({currentAp} / {maxAp})";
            m_apReadout.color = m_hasEnoughAp ? DefaultDot : TargetDot;
        }
    }

    internal void OnShotFired(bool hitEnemy)
    {
        m_shotPop = 0.55f;
        if (hitEnemy) m_hitRingProgress = 0f;
    }

    internal void ShowNoApWarning()
    {
        m_warningTimer = 0.8f;
        m_shotPop = 0.3f;
        m_apReadout.text = "AP가 부족합니다";
        m_apReadout.color = TargetDot;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        m_shotPop = Mathf.Lerp(m_shotPop, 0f, 1f - Mathf.Exp(-18f * dt));
        if (m_warningTimer > 0f) m_warningTimer -= dt;

        Color dotColor = !m_hasEnoughAp
            ? EmptyApDot
            : m_hasTarget
                ? (m_style == FreeAimStyle.Icicle ? IceTargetDot : TargetDot)
                : DefaultDot;

        if (m_centerDot != null)
        {
            m_centerDot.color = dotColor;
            float targetScale = (m_hasTarget ? 1.25f : 1f) + m_shotPop;
            m_centerDot.rectTransform.localScale = Vector3.one * targetScale;
        }

        if (m_hitRing != null)
        {
            if (m_hitRingProgress < 1f)
            {
                m_hitRingProgress = Mathf.Min(1f, m_hitRingProgress + dt * 5.2f);
                float scale = Mathf.Lerp(0.75f, 1.9f, m_hitRingProgress);
                m_hitRing.rectTransform.localScale = Vector3.one * scale;
                Color ringColor = m_style == FreeAimStyle.Icicle ? IceTargetDot : HitRingColor;
                ringColor.a = 1f - m_hitRingProgress;
                m_hitRing.color = ringColor;
            }
            else
            {
                m_hitRing.color = Color.clear;
            }
        }
    }

    private static Image CreateCircleImage(RectTransform parent, string name, Sprite sprite, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static TMP_Text CreateLabel(RectTransform parent, string name, TMP_FontAsset font, Vector2 pos, Vector2 size, float fontSize, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }

    private static void EnsureSprites()
    {
        if (s_dotSprite == null) s_dotSprite = MakeDotSprite(32);
        if (s_ringSprite == null) s_ringSprite = MakeRingSprite(48);
    }

    /// <summary>밝은 배경에서도 잘 보이도록 얇은 어두운 테두리가 들어간 안티앨리어싱 원형 점 스프라이트</summary>
    private static Sprite MakeDotSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "FreeAimDot",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);

                float outerAlpha = 1f - SmoothStep(0.84f, 0.98f, r);
                float innerFill = 1f - SmoothStep(0.62f, 0.76f, r);
                float shade = Mathf.Lerp(0.18f, 1f, innerFill);
                pixels[y * size + x] = new Color(shade, shade, shade, outerAlpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private static Sprite MakeRingSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "FreeAimHitRing",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);

                float band = 1f - SmoothStep(0.06f, 0.14f, Mathf.Abs(r - 0.76f));
                pixels[y * size + x] = new Color(1f, 1f, 1f, band);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }
}
