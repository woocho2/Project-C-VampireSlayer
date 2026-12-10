using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 포효의 기운 응집 및 음파·폭발 연출.
///  - PlayGather: 포효 직전 주변 사방(공중·바닥)의 모든 기운이 몬스터의 입/가슴으로 빨려 들어오며 응축됨
///  - Play      : 응축된 기운이 폭발하듯 사방으로 터지며 입 앞/발밑 충격파 고리 + 공간 뒤틀림 방출
/// 씬에 따로 설정할 것 없이 코드로만 호출하며, 슬로우 모션 중에도 일정하게 보이도록 현실 시간으로 움직입니다.
/// </summary>
public static class RoarShockwave
{
    private const int Segments = 64;
    private static Material s_lineMaterial;
    private static Material s_particleMaterial;
    private static Texture2D s_softGlowTex;

    /// <summary>주변의 모든 기운과 공기가 몬스터에게 빠르게 쏠려 모이는 연출을 재생합니다.</summary>
    public static void PlayGather(Transform caster, Vector2 mouthOffset, Color color, float duration,
                                  bool crouched = false, float intensity = 1f)
    {
        if (caster == null) return;
        float gatherDur = Mathf.Max(0.25f, duration);

        var go = new GameObject("RoarEnergyGather");
        var driver = go.AddComponent<RoarGatherDriver>();
        driver.Init(caster, mouthOffset, color, gatherDur, crouched, Mathf.Max(0.6f, intensity));
    }

    /// <param name="mouth">입 앞 위치 (카메라를 향한 고리의 중심)</param>
    /// <param name="ground">발밑 위치 (바닥 고리의 중심)</param>
    /// <param name="groundRadius">바닥 고리가 퍼지는 최대 반지름(m). 아군이 서 있는 거리보다 크게</param>
    public static void Play(Vector3 mouth, Vector3 ground, Color color, float groundRadius = 9f, float burstScale = 1f)
    {
        Camera cam = Camera.main;
        Quaternion facing = cam != null ? Quaternion.LookRotation(cam.transform.position - mouth) : Quaternion.identity;

        // 공간 뒤틀림: 입 앞 3겹(시간차) + 발밑 1겹
        for (int i = 0; i < 3; i++)
            DistortionWave.Play(mouth, DistortionWave.Facing.Camera, maxRadius: (2.6f + i * 0.9f) * burstScale, duration: 0.55f,
                                strength: (0.065f - i * 0.012f) * Mathf.Min(1.35f, burstScale), ringWidth: 0.11f, delay: i * 0.07f);
        DistortionWave.Play(ground + Vector3.up * 0.05f, DistortionWave.Facing.Ground, maxRadius: groundRadius * Mathf.Max(1f, burstScale),
                            duration: 0.75f, strength: 0.045f * Mathf.Min(1.3f, burstScale), ringWidth: 0.07f, delay: 0.03f);

        // 응축된 기운이 폭발하듯 사방으로 뿜어져 나오는 파열 입자 + 중심 섬광
        SpawnExplosiveBurst(mouth, color, burstScale);

        Color ringColor = color;
        ringColor.a *= 0.42f;

        // 입 앞: 세 겹이 시간차를 두고 터져 나옴
        for (int i = 0; i < 3; i++)
            SpawnRing(mouth, facing, vertical: true, ringColor, startRadius: 0.15f, endRadius: (1.7f + i * 0.55f) * burstScale,
                      startWidth: 0.14f * burstScale, duration: 0.42f, delay: i * 0.06f);

        // 발밑: 두 겹이 넓게 퍼짐
        Quaternion flat = Quaternion.Euler(90f, 0f, 0f);
        for (int i = 0; i < 2; i++)
            SpawnRing(ground + Vector3.up * 0.08f, flat, vertical: false, ringColor, startRadius: 0.45f,
                      endRadius: groundRadius * Mathf.Max(1f, burstScale) * (1f - i * 0.25f),
                      startWidth: 0.36f * burstScale, duration: 0.7f, delay: 0.03f + i * 0.1f);
    }

    private static void SpawnExplosiveBurst(Vector3 center, Color color, float scale)
    {
        Material mat = GetParticleMaterial();
        if (mat == null) return;

        // 1) 중심 섬광 (터지는 순간 확 번쩍임)
        var coreGo = new GameObject("RoarBurstCore");
        coreGo.SetActive(false);
        coreGo.transform.position = center;

        ParticleSystem corePs = coreGo.AddComponent<ParticleSystem>();
        var coreMain = corePs.main;
        coreMain.playOnAwake = false;
        coreMain.loop = false;
        coreMain.duration = 0.25f;
        coreMain.startLifetime = 0.22f;
        coreMain.startSpeed = 0f;
        coreMain.startSize = 2.4f * scale;
        coreMain.startColor = Color.Lerp(color, Color.white, 0.55f);
        coreMain.simulationSpace = ParticleSystemSimulationSpace.World;
        coreMain.useUnscaledTime = true;
        coreMain.stopAction = ParticleSystemStopAction.Destroy;
        var coreEm = corePs.emission;
        coreEm.enabled = false;
        var coreSize = corePs.sizeOverLifetime;
        coreSize.enabled = true;
        coreSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.35f), new Keyframe(0.18f, 1f), new Keyframe(1f, 0f)));
        var coreCol = corePs.colorOverLifetime;
        coreCol.enabled = true;
        coreCol.color = FadeOutGradient(Color.white, color);

        var corePr = corePs.GetComponent<ParticleSystemRenderer>();
        corePr.sharedMaterial = mat;
        corePr.shadowCastingMode = ShadowCastingMode.Off;
        corePr.receiveShadows = false;
        coreGo.SetActive(true);
        corePs.Play();
        corePs.Emit(1);

        // 2) 사방으로 뿜어져 나가는 고속 에너지 파편 줄기
        var go = new GameObject("RoarBurstStreaks");
        go.SetActive(false);
        go.transform.position = center;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.45f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(7f * scale, 16f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f * scale, 0.42f * scale);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(color.r, color.g * 0.65f, color.b * 0.65f, 1f),
            Color.Lerp(color, Color.white, 0.45f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.useUnscaledTime = true;
        main.maxParticles = 48;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.15f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1.25f, 1f, 0.25f));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = FadeOutGradient(Color.white, color);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.045f;
        pr.lengthScale = 2.4f;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        ps.Emit(Mathf.RoundToInt(28 * scale));
    }

    private static ParticleSystem.MinMaxGradient FadeOutGradient(Color head, Color tail)
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 0.45f), new GradientColorKey(tail, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }

    private static LineRenderer SpawnRing(Vector3 center, Quaternion rotation, bool vertical, Color color,
                                          float startRadius, float endRadius, float startWidth, float duration, float delay,
                                          Ease ease = Ease.OutCubic, bool fadeInReverse = false)
    {
        var go = new GameObject(vertical ? "RoarWave_Mouth" : "RoarWave_Ground");
        go.transform.SetPositionAndRotation(center, rotation);
        go.transform.localScale = Vector3.one * startRadius;

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = Segments;
        line.alignment = LineAlignment.TransformZ;
        line.numCapVertices = 0;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = GetLineMaterial();
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }

        Color clear = new Color(color.r, color.g, color.b, 0f);
        line.startColor = line.endColor = clear;
        line.widthMultiplier = startWidth;

        float alpha = 0f;
        Sequence seq = DOTween.Sequence().AppendInterval(delay);
        if (fadeInReverse)
        {
            seq.Append(go.transform.DOScale(endRadius, duration).SetEase(ease))
               .Join(DOTween.To(() => alpha, a => { alpha = a; line.startColor = line.endColor = new Color(color.r, color.g, color.b, a); },
                                color.a, duration * 0.7f).SetEase(Ease.InQuad))
               .Join(DOTween.To(() => line.widthMultiplier, w => line.widthMultiplier = w, startWidth * 1.6f, duration).SetEase(Ease.InQuad))
               .Append(DOTween.To(() => alpha, a => { alpha = a; line.startColor = line.endColor = new Color(color.r, color.g, color.b, a); },
                                  0f, 0.08f));
        }
        else
        {
            seq.AppendCallback(() => alpha = color.a)
               .Append(go.transform.DOScale(endRadius, duration).SetEase(ease))
               .Join(DOTween.To(() => line.widthMultiplier, w => line.widthMultiplier = w, startWidth * 0.15f, duration).SetEase(Ease.InQuad))
               .Join(DOTween.To(() => alpha, a => { alpha = a; line.startColor = line.endColor = new Color(color.r, color.g, color.b, a); },
                                0f, duration).SetEase(Ease.InQuad));
        }

        seq.OnComplete(() => { if (go != null) Object.Destroy(go); })
           .SetTarget(go)
           .SetUpdate(true);
        return line;
    }

    private static Material GetLineMaterial()
    {
        if (s_lineMaterial != null) return s_lineMaterial;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        s_lineMaterial = new Material(shader) { name = "RoarWave (runtime)" };
        return s_lineMaterial;
    }

    private static Material GetParticleMaterial()
    {
        if (s_particleMaterial != null) return s_particleMaterial;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx")
            ?? Shader.Find("ProjectC/AdditiveFx")
            ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;

        if (s_softGlowTex == null) s_softGlowTex = CreateSoftGlowTexture();
        s_particleMaterial = new Material(shader) { name = "RoarEnergyFx (runtime)" };
        if (s_particleMaterial.HasProperty("_MainTex")) s_particleMaterial.SetTexture("_MainTex", s_softGlowTex);
        else s_particleMaterial.mainTexture = s_softGlowTex;
        if (s_particleMaterial.HasProperty("_Intensity")) s_particleMaterial.SetFloat("_Intensity", 1.85f);
        return s_particleMaterial;
    }

    private static Texture2D CreateSoftGlowTexture()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r2 = dx * dx + dy * dy;
                float a = Mathf.Exp(-r2 * 5.2f) * Mathf.Clamp01(1f - Mathf.Sqrt(r2));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 주변 사방(바닥·공중)의 기운 입자들을 정확히 gatherDuration 동안 몬스터 입/가슴으로 가속 흡입시키고,
    /// 중심 코어 빛을 키우며 수렴시킨 뒤 폭발 순간에 맞춰 깔끔히 정리됩니다.
    /// </summary>
    private sealed class RoarGatherDriver : MonoBehaviour
    {
        private const int WispCount = 54;

        private Transform m_caster;
        private Vector2 m_mouthOffset;
        private Color m_color;
        private Color[] m_wispColors;
        private float m_duration;
        private float m_elapsed;
        private bool m_crouched;
        private float m_intensity;

        private ParticleSystem m_ps;
        private ParticleSystem.Particle[] m_particles;
        private Vector3[] m_startOffsets;
        private Vector3[] m_swirlAxes;
        private float[] m_startDelays;
        private float[] m_baseSizes;

        private Light m_coreLight;
        private ParticleSystem m_corePs;
        private Transform m_coreTransform;

        internal void Init(Transform caster, Vector2 mouthOffset, Color color, float duration, bool crouched, float intensity)
        {
            m_caster = caster;
            m_mouthOffset = mouthOffset;
            m_color = new Color(color.r, color.g * 0.65f, color.b * 0.65f, 1f);
            m_duration = duration;
            m_crouched = crouched;
            m_intensity = intensity;

            Material mat = GetParticleMaterial();

            // 1) 사방에서 중심으로 빨려 들어오는 공기·기운 스트림 파티클 셋업
            var psGo = new GameObject("Wisps");
            psGo.SetActive(false);
            psGo.transform.SetParent(transform, false);

            m_ps = psGo.AddComponent<ParticleSystem>();
            var main = m_ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = duration + 0.5f;
            main.startLifetime = duration + 0.5f;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            main.maxParticles = WispCount + 4;
            var em = m_ps.emission;
            em.enabled = false;
            var sh = m_ps.shape;
            sh.enabled = false;

            var pr = m_ps.GetComponent<ParticleSystemRenderer>();
            if (mat != null) pr.sharedMaterial = mat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.062f;
            pr.lengthScale = 2.8f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;

            m_particles = new ParticleSystem.Particle[WispCount];
            m_startOffsets = new Vector3[WispCount];
            m_swirlAxes = new Vector3[WispCount];
            m_startDelays = new float[WispCount];
            m_baseSizes = new float[WispCount];
            m_wispColors = new Color[WispCount];

            Vector3 origin = GetTargetCenter();
            float rangeMin = (crouched ? 3.2f : 4.0f) * intensity;
            float rangeMax = (crouched ? 6.8f : 8.5f) * intensity;
            for (int i = 0; i < WispCount; i++)
            {
                // 수평/전방 위주 반구 + 바닥 근처까지 골고루 분포시켜 주변 공기가 빨려 들어오는 인상 형성
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(rangeMin, rangeMax);
                float height = Random.Range(-0.9f, 2.8f);
                Vector3 off = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
                m_startOffsets[i] = off;
                m_swirlAxes[i] = Vector3.Cross(off.normalized, Vector3.up).sqrMagnitude > 0.01f
                    ? Vector3.Cross(off.normalized, Vector3.up).normalized * (Random.value < 0.5f ? 1f : -1f)
                    : Vector3.right;
                m_startDelays[i] = (i / (float)WispCount) * 0.24f;
                m_baseSizes[i] = Random.Range(0.20f, 0.44f) * Mathf.Min(1.2f, intensity);
                m_wispColors[i] = (i % 2 == 0) ? Color.Lerp(m_color, Color.white, 0.62f) : m_color;

                m_particles[i] = new ParticleSystem.Particle
                {
                    position = origin + off,
                    velocity = Vector3.zero,
                    startSize = m_baseSizes[i],
                    startColor = m_wispColors[i],
                    startLifetime = duration + 0.5f,
                    remainingLifetime = duration + 0.5f
                };
            }

            psGo.SetActive(true);
            m_ps.Play();
            m_ps.SetParticles(m_particles, WispCount);

            // 2) 응축 코어 글로우 + 포인트 라이트 (입/가슴 중심에서 점점 붉고 밝게 응축)
            var coreGo = new GameObject("GatherCore");
            coreGo.transform.SetParent(transform, false);
            coreGo.transform.position = origin;
            m_coreTransform = coreGo.transform;

            m_coreLight = coreGo.AddComponent<Light>();
            m_coreLight.type = LightType.Point;
            m_coreLight.color = new Color(1f, 0.28f, 0.32f, 1f);
            m_coreLight.range = 6.5f;
            m_coreLight.intensity = 0f;
            m_coreLight.shadows = LightShadows.None;

            if (mat != null)
            {
                var ballGo = new GameObject("CoreOrb");
                ballGo.SetActive(false);
                ballGo.transform.SetParent(coreGo.transform, false);
                m_corePs = ballGo.AddComponent<ParticleSystem>();
                var cm = m_corePs.main;
                cm.playOnAwake = false;
                cm.loop = false;
                cm.duration = duration + 0.2f;
                cm.startLifetime = duration + 0.1f;
                cm.startSpeed = 0f;
                cm.startSize = 0.65f;
                cm.startColor = Color.Lerp(m_color, Color.white, 0.35f);
                cm.simulationSpace = ParticleSystemSimulationSpace.Local;
                cm.scalingMode = ParticleSystemScalingMode.Hierarchy;
                cm.useUnscaledTime = true;
                var cem = m_corePs.emission;
                cem.enabled = false;
                var csh = m_corePs.shape;
                csh.enabled = false;
                var cpr = m_corePs.GetComponent<ParticleSystemRenderer>();
                cpr.sharedMaterial = mat;
                cpr.shadowCastingMode = ShadowCastingMode.Off;
                cpr.receiveShadows = false;
                ballGo.SetActive(true);
                m_corePs.Play();
                m_corePs.Emit(1);
            }

            // 3) 바닥과 공중에서 입·발밑으로 조여 드는 기압 수렴 고리
            Color ringCol = new Color(m_color.r, m_color.g, m_color.b, 0.52f);
            Color airRingCol = Color.Lerp(ringCol, new Color(1f, 1f, 1f, 0.42f), 0.55f);
            Quaternion flat = Quaternion.Euler(90f, 0f, 0f);
            Vector3 ground = caster.position;
            SpawnRing(ground + Vector3.up * 0.06f, flat, vertical: false, ringCol, startRadius: 7.0f * intensity, endRadius: 0.3f,
                      startWidth: 0.16f, duration: duration * 0.92f, delay: 0f, ease: Ease.InCubic, fadeInReverse: true);
            SpawnRing(ground + Vector3.up * 0.08f, flat, vertical: false, airRingCol, startRadius: 4.8f * intensity, endRadius: 0.25f,
                      startWidth: 0.11f, duration: duration * 0.8f, delay: duration * 0.14f, ease: Ease.InCubic, fadeInReverse: true);

            Camera cam = Camera.main;
            Quaternion camFacing = cam != null ? Quaternion.LookRotation(cam.transform.position - origin) : Quaternion.identity;
            SpawnRing(origin, camFacing, vertical: true, airRingCol, startRadius: 3.2f * intensity, endRadius: 0.18f,
                      startWidth: 0.07f, duration: duration * 0.85f, delay: duration * 0.08f, ease: Ease.InCubic, fadeInReverse: true);
        }

        private void Update()
        {
            if (m_caster == null || !m_caster.gameObject.activeInHierarchy)
            {
                Destroy(gameObject);
                return;
            }

            m_elapsed += Time.unscaledDeltaTime;
            float norm = Mathf.Clamp01(m_elapsed / m_duration);
            Vector3 target = GetTargetCenter();

            // 코어 라이트·구체 응축 연출 (후반에 급격히 밝아지고 작고 단단해짐)
            if (m_coreTransform != null)
            {
                m_coreTransform.position = target;
                float pulse = 1f + Mathf.Sin(norm * Mathf.PI * 6f) * 0.14f;
                m_coreTransform.localScale = Vector3.one * Mathf.Lerp(0.3f, 2.3f * m_intensity, norm * norm) * pulse;
            }
            if (m_coreLight != null)
                m_coreLight.intensity = Mathf.Lerp(0.2f, 6.2f * m_intensity, norm * norm);

            if (m_ps != null && m_particles != null)
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.008f);
                for (int i = 0; i < WispCount; i++)
                {
                    float u = Mathf.Clamp01((norm - m_startDelays[i]) / Mathf.Max(0.15f, 1f - m_startDelays[i]));
                    // 처음엔 천천히 회전하다가 후반에 무섭게 빨려 듦 (r ~ 1 - u^2.3)
                    float pull = 1f - Mathf.Pow(u, 2.3f);
                    float swirlAmt = Mathf.Sin(u * Mathf.PI) * 1.1f * pull;
                    Vector3 newPos = target + m_startOffsets[i] * pull + m_swirlAxes[i] * swirlAmt;
                    Vector3 vel = (newPos - m_particles[i].position) / dt;

                    m_particles[i].position = newPos;
                    m_particles[i].velocity = vel;
                    m_particles[i].startSize = m_baseSizes[i] * Mathf.Lerp(0.75f, 1.35f, u) * Mathf.Clamp01(1.1f - u * 0.6f);
                    float alpha = Mathf.Clamp01(u * 4f) * (1f - Mathf.Pow(u, 6f));
                    Color c = Color.Lerp(m_wispColors[i], Color.white, u * 0.55f);
                    c.a = alpha;
                    m_particles[i].startColor = c;
                }
                m_ps.SetParticles(m_particles, WispCount);
            }

            if (norm >= 1f) Destroy(gameObject);
        }

        private Vector3 GetTargetCenter()
        {
            if (m_caster == null) return Vector3.zero;
            float crouchY = m_crouched
                ? m_mouthOffset.x * 0.72f
                : Mathf.Lerp(m_mouthOffset.x * 0.9f, m_mouthOffset.x * 0.72f, Mathf.Clamp01(m_elapsed / Mathf.Max(0.01f, m_duration)));
            return m_caster.position + Vector3.up * crouchY + m_caster.forward * m_mouthOffset.y;
        }
    }
}
