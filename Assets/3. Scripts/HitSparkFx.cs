using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 패링·반격의 타격 이펙트. 에셋 없이 코드로 만든 파티클입니다. (셰이더: Resources/Shaders/AdditiveFx, 그림은 처음 쓸 때 코드로 그림)
///  Parry  : 칼이 맞부딪힌 자리에 흰 섬광 + 금빛 십자 빛 + 작은 충격 고리 + 불꽃이 튐
///  Counter: 맞은 자리에 큰 섬광 + 사선 베기 자국 + 충격 고리 + 불꽃이 사방으로
/// 게임 시간으로 움직이므로 슬로우 모션·히트스톱 동안에는 함께 느려집니다(걸려 있다가 시간이 풀리며 터짐).
/// 몸통 안쪽에 묻히지 않도록 카메라 쪽으로 조금 당겨서 그립니다.
/// </summary>
public static class HitSparkFx
{
    private enum Shape { Glow, Star, Streak, Ring }

    private const float PullToCamera = 0.7f;
    private static readonly Color ParryGold = new Color(1f, 0.78f, 0.38f);
    private static readonly Color CounterWhite = new Color(1f, 0.95f, 0.9f);
    private static readonly Color CounterAccent = new Color(1f, 0.55f, 0.3f);
    private static readonly Color HealEmerald = new Color(0.35f, 0.90f, 0.68f);
    private static readonly Color HealGold = new Color(0.95f, 0.85f, 0.52f);

    // 크기 변화: 확 커졌다가 사라짐 / 점점 퍼짐 / 베기 자국은 길게 뻗고 얇아지며 사라짐
    private static readonly AnimationCurve PopCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.15f, 1f), new Keyframe(1f, 0f));
    private static readonly AnimationCurve GrowCurve = new AnimationCurve(new Keyframe(0f, 0.15f, 3f, 3f), new Keyframe(1f, 1f, 0f, 0f));
    private static readonly AnimationCurve StretchCurve = new AnimationCurve(new Keyframe(0f, 0.3f, 6f, 6f), new Keyframe(0.3f, 1f, 0f, 0f), new Keyframe(1f, 1f));
    private static readonly AnimationCurve ThinCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
    private static readonly AnimationCurve SlowDownCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));

    private static Material[] s_materials;
    private static bool s_warned;

    // 크기·속도는 "그 자리에서 보이는 화면 세로 높이"에 대한 비율입니다. (카메라 샷의 거리·시야각이 달라도 화면에서 같은 크기)

    /// <param name="point">칼이 맞부딪힌 자리 (월드 위치)</param>
    public static void Parry(Vector3 point)
    {
        if (!TryGetCamera(out Camera cam) || !EnsureMaterials()) return;

        Vector3 p = Front(cam, point);
        float view = ViewHeight(cam, p);
        Burst(p, Shape.Glow, Color.white, size: 0.12f * view, life: 0.12f, angle: 0f, PopCurve);
        Burst(p, Shape.Star, ParryGold, size: 0.22f * view, life: 0.16f, angle: Random.Range(0f, 45f), PopCurve);
        Burst(p, Shape.Ring, ParryGold, size: 0.16f * view, life: 0.2f, angle: 0f, GrowCurve);
        Sparks(p, ParryGold, count: 18, minSpeed: 0.8f * view, maxSpeed: 1.8f * view, minLife: 0.15f, maxLife: 0.3f, size: 0.012f * view);
    }

    /// <param name="point">맞은 자리 (월드 위치, 예: 몬스터의 가슴)</param>
    /// <param name="scale">전체 크기 배율 (협공처럼 큰 한 방은 1보다 크게)</param>
    public static void Counter(Vector3 point, float scale = 1f)
    {
        if (!TryGetCamera(out Camera cam) || !EnsureMaterials()) return;

        Vector3 p = Front(cam, point);
        float view = ViewHeight(cam, p) * scale;
        float slant = Random.Range(25f, 55f) * (Random.value < 0.5f ? 1f : -1f);
        Burst(p, Shape.Glow, CounterWhite, size: 0.2f * view, life: 0.16f, angle: 0f, PopCurve);
        Burst(p, Shape.Star, CounterAccent, size: 0.3f * view, life: 0.2f, angle: Random.Range(0f, 45f), PopCurve);
        Slash(p, CounterWhite, length: 0.55f * view, width: 0.04f * view, life: 0.22f, angle: slant);
        Burst(p, Shape.Ring, CounterAccent, size: 0.4f * view, life: 0.28f, angle: 0f, GrowCurve);
        Sparks(p, CounterAccent, count: Mathf.RoundToInt(30 * scale), minSpeed: 1f * view, maxSpeed: 2.4f * view,
               minLife: 0.2f, maxLife: 0.4f, size: 0.014f * view);
    }

    /// <summary>치유 석상 상호작용 시 성소 빛·고리·상승 입자 연출 (대화 중 TimeScale=0에서도 재생)</summary>
    public static void HealingBlessing(Vector3 origin)
    {
        if (!TryGetCamera(out Camera cam) || !EnsureMaterials()) return;

        Vector3 center = Front(cam, origin + Vector3.up * 1.1f);
        float view = ViewHeight(cam, center);
        Burst(center, Shape.Glow, HealEmerald, size: 0.36f * view, life: 0.65f, angle: 0f, PopCurve, unscaledTime: true);
        Burst(center, Shape.Star, HealGold, size: 0.32f * view, life: 0.50f, angle: Random.Range(0f, 45f), PopCurve, unscaledTime: true);
        Burst(center, Shape.Ring, HealEmerald, size: 0.48f * view, life: 0.75f, angle: 0f, GrowCurve, unscaledTime: true);
        RisingMotes(center, HealEmerald, count: 16, view: view);
        RisingMotes(center, HealGold, count: 10, view: view);
    }

    private static void RisingMotes(Vector3 p, Color color, int count, float view)
    {
        ParticleSystem ps = Create("HealingFx_Motes", p, Shape.Glow);
        ParticleSystem.MainModule main = ps.main;
        main.useUnscaledTime = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.22f * view, 0.55f * view);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f * view, 0.024f * view);
        main.startColor = color;
        main.gravityModifier = -0.35f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;

        Fade(ps);
        Emit(ps, count);
    }

    internal static GameObject CreateEnergyBall(Vector3 point, Color color, float size)
    {
        if (!EnsureMaterials()) return null;
        ParticleSystem ball = Create("Teres Energy Ball", point, Shape.Glow);
        var main = ball.main;
        main.startLifetime = 1.5f;
        main.startSize = size;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        Emit(ball, 1);
        return ball.gameObject;
    }

    internal static void MagicCharge(Vector3 point, Transform hand, Color color, float duration)
    {
        if (!EnsureMaterials()) return;
        Burst(point, Shape.Glow, color, 0.86f, duration, 0f, GrowCurve, hand);
        Burst(point, Shape.Star, color, 0.58f, duration, 40f, GrowCurve, hand);
    }

    internal static void MagicRelease(Vector3 point, Color color, float scale)
    {
        if (!EnsureMaterials()) return;
        Burst(point, Shape.Star, color, 0.5f * scale, 0.14f, 28f, PopCurve);
        Sparks(point, color, 8, 1f, 2.6f, 0.14f, 0.27f, 0.073f * scale);
    }

    internal static void LightningDischarge(Vector3 point, Color color, float strength)
    {
        if (!TryGetCamera(out Camera cam) || !EnsureMaterials()) return;
        Vector3 p = Front(cam, point);
        float view = ViewHeight(cam, p) * strength;
        Burst(p, Shape.Glow, color, 0.22f * view, 0.13f, 0f, PopCurve);
        Burst(p, Shape.Star, Color.white, 0.2f * view, 0.15f, 32f, PopCurve);
        Sparks(p, color, 18, 0.95f * view, 2.3f * view, 0.13f, 0.3f, 0.011f * view);
    }

    internal static void MagicImpact(Vector3 point, Color color, float scale, bool spell = false)
    {
        if (!TryGetCamera(out Camera cam) || !EnsureMaterials()) return;
        Vector3 p = Front(cam, point);
        float view = ViewHeight(cam, p) * scale;
        Burst(p, Shape.Glow, color, 0.1f * view, 0.19f, 0f, PopCurve);
        Sparks(p, color, spell ? 20 : 10, 0.6f * view, 1.35f * view, 0.14f, 0.34f, 0.01f * view);
        if (spell)
        {
            Burst(p, Shape.Star, color, 0.14f * view, 0.22f, 24f, PopCurve);
            Burst(p, Shape.Ring, color, 0.17f * view, 0.3f, 0f, GrowCurve);
        }
    }

    /// <summary>카메라에서 p까지의 거리에서 화면 세로가 담는 월드 높이(m)</summary>
    internal static float ViewHeight(Camera cam, Vector3 p)
    {
        float depth = Mathf.Max(0.1f, Vector3.Dot(p - cam.transform.position, cam.transform.forward));
        return 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
    }

    /// <summary>제자리에서 한 번 터지는 빛 (섬광·십자 빛·충격 고리)</summary>
    private static void Burst(Vector3 p, Shape shape, Color color, float size, float life, float angle, AnimationCurve sizeCurve, Transform anchor = null, bool unscaledTime = false)
    {
        ParticleSystem ps = Create("HitFx_" + shape, p, shape);
        ParticleSystem.MainModule main = ps.main;
        main.useUnscaledTime = unscaledTime;
        main.startLifetime = life;
        main.startSize = size;
        main.startRotation = angle * Mathf.Deg2Rad;
        main.startColor = color;
        if (anchor != null)
        {
            ps.transform.SetParent(anchor, true);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }

        ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
        Fade(ps);
        Emit(ps, 1);
    }

    /// <summary>사선 베기 자국: 순간 길게 뻗었다가 얇아지며 사라짐</summary>
    private static void Slash(Vector3 p, Color color, float length, float width, float life, float angle)
    {
        ParticleSystem ps = Create("HitFx_Slash", p, Shape.Streak);
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = life;
        main.startSize3D = true;
        main.startSizeX = length;
        main.startSizeY = width;
        main.startSizeZ = 1f;
        main.startRotation = angle * Mathf.Deg2Rad;
        main.startColor = color;

        ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.separateAxes = true;
        sizeOverLife.x = new ParticleSystem.MinMaxCurve(1f, StretchCurve);
        sizeOverLife.y = new ParticleSystem.MinMaxCurve(1f, ThinCurve);
        sizeOverLife.z = new ParticleSystem.MinMaxCurve(1f);
        Fade(ps);
        Emit(ps, 1);
    }

    /// <summary>사방으로 튀는 불꽃 (속도 방향으로 길게 늘어나고, 점점 느려지며 살짝 떨어짐)</summary>
    private static void Sparks(Vector3 p, Color color, int count, float minSpeed, float maxSpeed, float minLife, float maxLife, float size)
    {
        ParticleSystem ps = Create("HitFx_Sparks", p, Shape.Glow);
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startColor = color;
        main.gravityModifier = 0.8f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.05f;

        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, SlowDownCurve);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.035f;
        renderer.lengthScale = 2f;

        Fade(ps);
        Emit(ps, count);
    }

    /// <summary>한 번 쓰고 스스로 사라지는 파티클 시스템을 만듭니다. (설정이 끝날 때까지 꺼 둠)</summary>
    private static ParticleSystem Create(string name, Vector3 position, Shape shape)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = position;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.startSpeed = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false; // Emit으로 한 번에 내보냄
        ParticleSystem.ShapeModule shapeModule = ps.shape;
        shapeModule.enabled = false;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = s_materials[(int)shape];
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    private static void Fade(ParticleSystem ps)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = gradient;
    }

    private static void Emit(ParticleSystem ps, int count)
    {
        ps.gameObject.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    private static bool TryGetCamera(out Camera cam)
    {
        cam = Camera.main;
        return cam != null;
    }

    /// <summary>몸통 안쪽에 묻히지 않도록 카메라 쪽으로 조금 당긴 자리</summary>
    internal static Vector3 Front(Camera cam, Vector3 point)
    {
        Vector3 toCamera = cam.transform.position - point;
        float distance = toCamera.magnitude;
        if (distance < 0.001f) return point;
        return point + toCamera / distance * Mathf.Min(PullToCamera, distance * 0.5f);
    }

    // ==========================================
    // 머티리얼·그림 (처음 쓸 때 한 번 만듦)
    // ==========================================
    private static bool EnsureMaterials()
    {
        if (s_materials != null) return true;

        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported)
        {
            if (!s_warned) Debug.LogWarning("[HitSparkFx] Resources/Shaders/AdditiveFx 셰이더를 쓸 수 없어 타격 이펙트를 건너뜁니다.");
            s_warned = true;
            return false;
        }

        s_materials = new Material[4];
        float[] intensity = { 1.4f, 1.6f, 1.8f, 1.2f };
        for (int i = 0; i < s_materials.Length; i++)
        {
            var shape = (Shape)i;
            s_materials[i] = new Material(shader) { name = $"HitFx_{shape} (runtime)" };
            s_materials[i].SetTexture("_MainTex", MakeTexture(shape));
            s_materials[i].SetFloat("_Intensity", intensity[i]);
        }
        return true;
    }

    /// <summary>흰색 그림에 알파로 모양만 그립니다. (빛 덩이 / 네 갈래 십자 빛 / 가로로 긴 줄기 / 고리)</summary>
    private static Texture2D MakeTexture(Shape shape)
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = $"HitFx_{shape}",
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a;
                switch (shape)
                {
                    case Shape.Glow:
                        a = Mathf.Exp(-r * r * 6f) * (1f - Smooth(0.85f, 1f, r));
                        break;
                    case Shape.Star:
                        a = Mathf.Exp(-r * r * 20f)
                          + Mathf.Exp(-v * v * 400f) * (1f - Mathf.Abs(u))
                          + Mathf.Exp(-u * u * 400f) * (1f - Mathf.Abs(v));
                        break;
                    case Shape.Streak:
                        float taper = Mathf.Pow(Mathf.Max(0f, 1f - u * u), 1.5f);
                        a = (Mathf.Exp(-v * v * 8f) * 0.5f + Mathf.Exp(-v * v * 40f)) * taper;
                        break;
                    default: // Ring
                        float d = (r - 0.82f) / 0.07f;
                        a = Mathf.Exp(-d * d) * (1f - Smooth(0.95f, 1f, r));
                        break;
                }
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static float Smooth(float from, float to, float t)
    {
        t = Mathf.Clamp01((t - from) / (to - from));
        return t * t * (3f - 2f * t);
    }
}
