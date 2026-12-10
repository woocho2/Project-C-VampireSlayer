using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 데이비드(검술) 전용 전투·필드 이펙트:
///  - DashBurst        : 돌진 발진 시 바람 파문과 속도감 있는 스트릭
///  - BladeIgnite      : 스킬 발동 순간 검에 기운을 응축·점화하는 링 & 스파크
///  - AttachBladeTrail : 실제 손에 든 검(Pirate_Sword_InHand) 칼끝을 따라가는 2중 검기 궤적 + 오라 스파크
///  - SlashImpact      : SwordSlash 셰이더 기반 3D 베기 호(진행도 스윕) + 강타 X-크로스 + 공간 균열
/// </summary>
internal static class BattleSwordFx
{
    internal static readonly Color SteelCoreColor = new Color(1f, 0.97f, 0.90f);
    internal static readonly Color BladeAmberColor = new Color(1f, 0.76f, 0.30f);
    internal static readonly Color SkillCrimsonColor = new Color(1f, 0.20f, 0.12f);
    internal static readonly Color SkillGoldColor = new Color(1f, 0.84f, 0.32f);

    private static Shader s_slashShader;
    private static Material s_additiveMat;
    private static Material s_softMat;
    private static Material s_particleMat;
    private static Texture2D s_glowTex;
    private static Mesh s_crescentMesh;

    private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly float[] SlashAngles = { -36f, 38f, -16f, 46f };

    // ==========================================
    // [1] 돌진 & 검기 점화
    // ==========================================
    internal static void DashBurst(Transform runner, Color? accentOverride = null)
    {
        if (runner == null || !EnsureMaterials()) return;

        Color accent = accentOverride ?? BladeAmberColor;
        Vector3 fwd = runner.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 origin = runner.position + Vector3.up * 0.12f;

        SpawnGroundRing("DashWindRing", runner.position, accent, 0.22f, 1.35f, 0.055f, 0.24f, 0.80f);

        for (int i = 0; i < 7; i++)
        {
            float side = (i - 3f) * 0.20f;
            float height = 0.20f + (i % 3) * 0.38f;
            Vector3 p0 = origin + right * side + Vector3.up * height + fwd * 0.30f;
            Vector3 p1 = p0 - fwd * Random.Range(1.05f, 1.75f);

            var line = CreateLine("DashStreak", 0.032f, soft: true);
            line.positionCount = 2;
            line.SetPosition(0, p0);
            line.SetPosition(1, p1);

            Color c0 = Color.Lerp(accent, Color.white, 0.45f);
            Color c1 = accent;
            DOVirtual.Float(1f, 0f, 0.22f, a =>
            {
                if (line == null) return;
                c0.a = a * 0.82f;
                c1.a = 0f;
                line.startColor = c0;
                line.endColor = c1;
                line.transform.position -= fwd * (Time.deltaTime * 2.5f);
            }).SetEase(Ease.OutQuad).SetLink(line.gameObject);
            Object.Destroy(line.gameObject, 0.24f);
        }
    }

    internal static void BladeIgnite(Transform characterRoot, bool crimson)
    {
        if (characterRoot == null || !EnsureMaterials()) return;
        if (!TryResolveBladeAnchor(characterRoot, out Transform swordTransform, out _, out Vector3 midLocal))
            return;

        Vector3 ignitePos = swordTransform.TransformPoint(midLocal);
        Color color = crimson ? SkillCrimsonColor : SkillGoldColor;

        HitSparkFx.MagicRelease(ignitePos, color, crimson ? 1.05f : 0.78f);
        SpawnImpactLight(ignitePos, color, crimson ? 5.2f : 3.6f, 3.6f, 0.18f);

        // 손/칼날 중심으로 순식간에 조여 들었다 터지는 기운 고리
        Camera cam = Camera.main;
        Vector3 look = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 up = cam != null ? cam.transform.up : Vector3.up;

        var ring = CreateLine("BladeIgniteRing", 0.035f, soft: true);
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.transform.SetParent(swordTransform, false);
        ring.transform.localPosition = midLocal;
        const int segs = 28;
        ring.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float a = i * Mathf.PI * 2f / segs;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }

        DOVirtual.Float(0f, 1f, 0.22f, p =>
        {
            if (ring == null) return;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(0.45f, 0.05f, p);
            ring.transform.rotation = Quaternion.LookRotation(look, up);
            Color c = Color.Lerp(color, SteelCoreColor, p);
            c.a = Mathf.Sin(p * Mathf.PI) * 0.95f;
            ring.startColor = ring.endColor = c;
        }).SetEase(Ease.OutQuad).SetLink(ring.gameObject);
        Object.Destroy(ring.gameObject, 0.25f);
    }

    // ==========================================
    // [2] 칼날 궤적 + 검기 입자 부착
    // ==========================================
    internal static void AttachBladeTrail(Transform characterRoot, float duration, bool empowered,
        Color? mainColorOverride = null, Color? coreColorOverride = null)
    {
        if (characterRoot == null || duration <= 0f || !EnsureMaterials()) return;

        Color mainColor = mainColorOverride ?? (empowered ? SkillCrimsonColor : BladeAmberColor);
        Color coreColor = coreColorOverride ?? SteelCoreColor;

        if (!TryResolveBladeAnchor(characterRoot, out Transform swordTransform, out Vector3 tipLocal, out Vector3 midLocal))
            return;

        var holder = new GameObject("SwordTrailHolder");
        holder.transform.SetParent(swordTransform, false);

        TrailRenderer outerTrail = CreateBladeTrail(holder.transform, "BladeTrailOuter", tipLocal,
            mainColor, startWidth: empowered ? 0.42f : 0.28f, time: empowered ? 0.22f : 0.16f, soft: true);
        TrailRenderer coreTrail = CreateBladeTrail(holder.transform, "BladeTrailCore", tipLocal,
            coreColor, startWidth: empowered ? 0.11f : 0.068f, time: empowered ? 0.16f : 0.11f, soft: false);
        TrailRenderer guardTrail = empowered
            ? CreateBladeTrail(holder.transform, "BladeTrailInner", midLocal,
                Color.Lerp(mainColor, coreColor, 0.35f), startWidth: 0.20f, time: 0.16f, soft: true)
            : null;

        ParticleSystem bladeSparks = null;
        if (empowered && s_particleMat != null)
            bladeSparks = AttachBladeEmbers(holder.transform, tipLocal, mainColor, coreColor);

        DOVirtual.DelayedCall(duration, () =>
        {
            if (holder == null) return;
            StopAndDetachTrail(outerTrail);
            StopAndDetachTrail(coreTrail);
            StopAndDetachTrail(guardTrail);
            if (bladeSparks != null)
            {
                bladeSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                bladeSparks.transform.SetParent(null, true);
                Object.Destroy(bladeSparks.gameObject, 0.55f);
            }
            Object.Destroy(holder);
        }).SetLink(holder);
    }

    // ==========================================
    // [3] 참격 타격 이펙트 (SwordSlash 셰이더 스윕 + 강타 크로스 + 공간 균열)
    // ==========================================
    internal static void SlashImpact(Vector3 attackerPos, Vector3 enemyPos, int comboIndex,
        bool strong, bool empowered, bool crimsonAccent = false)
    {
        if (!EnsureMaterials()) return;

        Vector3 impact = enemyPos + Vector3.up * 1.15f;
        Vector3 dir = enemyPos - attackerPos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        dir.Normalize();

        bool useCrimson = strong || crimsonAccent;
        Color mainColor = useCrimson ? SkillCrimsonColor : (empowered ? SkillGoldColor : BladeAmberColor);
        Color coreColor = SteelCoreColor;

        float baseAngle = SlashAngles[Mathf.Abs(comboIndex) % SlashAngles.Length];
        float arcScale = strong ? 1.62f : (empowered ? 1.32f : 1.10f);
        float arcLife = strong ? 0.34f : (empowered ? 0.25f : 0.21f);
        bool reverseSweep = comboIndex % 2 == 1;

        SpawnCrescentSlash(impact, dir, baseAngle, arcScale, arcLife, mainColor, coreColor,
            intensity: strong ? 3.8f : (empowered ? 3.0f : 2.5f), mirrorSweep: reverseSweep);
        SpawnCrossGlint(impact, baseAngle, strong ? 1.85f : (empowered ? 1.32f : 0.98f), mainColor, coreColor,
            strong ? 0.25f : 0.16f);

        if (strong)
        {
            // 필살 강타 / 반격: 반대 각도 2차 거대 검기 + 공간 균열 + 2중 바닥 충격파
            SpawnCrescentSlash(impact, dir, -baseAngle - 10f, arcScale * 1.08f, arcLife + 0.04f,
                SkillGoldColor, coreColor, intensity: 3.5f, mirrorSweep: !reverseSweep);
            SpaceCrackFx.Parry(impact);
            SpawnGroundRing("StrongSlashShockwaveOuter", enemyPos, SkillCrimsonColor, 0.28f, 2.55f, 0.075f, 0.38f, 0.92f);
            SpawnGroundRing("StrongSlashShockwaveInner", enemyPos, SkillGoldColor, 0.20f, 1.55f, 0.050f, 0.26f, 0.95f);
            DistortionWave.Play(enemyPos + Vector3.up * 0.08f, DistortionWave.Facing.Ground,
                maxRadius: 3.1f, duration: 0.38f, strength: 0.055f, ringWidth: 0.09f, tint: SkillCrimsonColor);
            SpawnImpactLight(impact, mainColor, 8.2f, 5.8f, 0.22f);
        }
        else if (empowered)
        {
            bool comboFinisher = comboIndex >= 3;
            if (comboFinisher)
            {
                DistortionWave.Play(impact, DistortionWave.Facing.Camera,
                    maxRadius: 2.15f, duration: 0.26f, strength: 0.045f, ringWidth: 0.09f, tint: mainColor);
                SpawnGroundRing("ComboFinishRing", enemyPos, mainColor, 0.20f, 1.65f, 0.055f, 0.28f, 0.82f);
            }
            else
            {
                SpawnGroundRing("SkillSlashRing", enemyPos, mainColor, 0.16f, 1.10f, 0.038f, 0.22f, 0.62f);
            }
            SpawnImpactLight(impact, mainColor, comboFinisher ? 5.8f : 4.2f, 4.2f, 0.14f);
        }
        else
        {
            SpawnImpactLight(impact, mainColor, 3.2f, 3.2f, 0.11f);
        }

        int sparkCount = strong ? 38 : (empowered ? 24 : 16);
        EmitSlashSparks(impact, -dir, sparkCount, mainColor, coreColor, strong ? 1.45f : (empowered ? 1.15f : 0.92f));
    }

    /// <summary>반격 타격용 절제된 단일 검기 호. PlayCounterFx(TimeWarp/SpaceCrack)와 겹치지 않게 과한 파편·충격파를 생략합니다.</summary>
    internal static void CounterSlashAccent(Vector3 attackerPos, Vector3 enemyPos)
    {
        if (!EnsureMaterials()) return;

        Vector3 impact = enemyPos + Vector3.up * 1.15f;
        Vector3 dir = enemyPos - attackerPos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        dir.Normalize();

        SpawnCrescentSlash(impact, dir, -28f, scale: 1.05f, duration: 0.20f,
            BladeAmberColor, SteelCoreColor, intensity: 2.1f, mirrorSweep: false);
    }

    /// <summary>출혈 디버프 부여·발동 시 적 주변에 붉은 혈흔 파문과 비산 방울을 띄웁니다.</summary>
    internal static void BleedPulse(Transform target)
    {
        if (target == null || !EnsureMaterials()) return;
        Vector3 impact = target.position + Vector3.up * 1.1f;
        SpawnGroundRing("BleedPulseRing", target.position, SkillCrimsonColor, 0.34f, 0.92f, 0.048f, 0.32f, 0.78f);
        EmitSlashSparks(impact, Vector3.up, 16, SkillCrimsonColor, new Color(1f, 0.52f, 0.42f), 0.72f);
    }

    /// <summary>불꽃 몸 버프 시전 시 데이비드 몸과 검에 타오르는 화염 오라를 피워 올립니다.</summary>
    internal static void FlameBodyBuff(Transform target)
    {
        if (target == null || !EnsureMaterials()) return;
        Vector3 center = target.position + Vector3.up * 0.95f;
        BladeIgnite(target, crimson: true);
        SpawnGroundRing("FlameBodyRingOuter", target.position, SkillCrimsonColor, 0.22f, 1.35f, 0.055f, 0.36f, 0.88f);
        SpawnGroundRing("FlameBodyRingInner", target.position, SkillGoldColor, 0.14f, 0.85f, 0.040f, 0.26f, 0.92f);
        EmitSlashSparks(center, Vector3.up, 24, SkillCrimsonColor, SkillGoldColor, 0.95f);
        SpawnImpactLight(center, SkillCrimsonColor, 6.2f, 4.5f, 0.26f);
    }

    /// <summary>전격 찌르기 적중 시 전기-청백 검기 호와 방전 스파크를 연출합니다.</summary>
    internal static void ElectricThrustImpact(Vector3 attackerPos, Vector3 enemyPos, bool shockedBonus)
    {
        if (!EnsureMaterials()) return;
        Color electricCyan = new Color(0.42f, 0.82f, 1f);
        Vector3 impact = enemyPos + Vector3.up * 1.15f;
        Vector3 dir = enemyPos - attackerPos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        dir.Normalize();

        float scale = shockedBonus ? 1.72f : 1.35f;
        SpawnCrescentSlash(impact, dir, 12f, scale, 0.28f, electricCyan, SteelCoreColor, intensity: shockedBonus ? 3.8f : 3.0f, mirrorSweep: false);
        SpawnCrossGlint(impact, 12f, scale * 1.15f, electricCyan, SteelCoreColor, 0.22f);
        SpawnGroundRing("ElectricThrustRing", enemyPos, electricCyan, 0.24f, shockedBonus ? 2.4f : 1.6f, 0.06f, 0.32f, 0.9f);
        EmitSlashSparks(impact, -dir, shockedBonus ? 34 : 22, electricCyan, SteelCoreColor, shockedBonus ? 1.4f : 1.1f);
        SpawnImpactLight(impact, electricCyan, shockedBonus ? 8.5f : 5.5f, 5.5f, 0.20f);
    }

    // ==========================================
    // [4] 내부 구현 (메시, 궤적, 셰이더, 파티클)
    // ==========================================
    private static bool TryResolveBladeAnchor(Transform root, out Transform swordTransform, out Vector3 tipLocal, out Vector3 midLocal)
    {
        Transform found = FindChildIgnoreCase(root, "Pirate_Sword_InHand");
        if (found != null)
        {
            MeshFilter mf = found.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                Vector3 size = b.size;
                Vector3 center = b.center;
                if (size.y >= size.x && size.y >= size.z)
                {
                    tipLocal = new Vector3(center.x, b.max.y, center.z);
                    midLocal = new Vector3(center.x, Mathf.Lerp(center.y, b.max.y, 0.35f), center.z);
                }
                else if (size.z >= size.x)
                {
                    tipLocal = new Vector3(center.x, center.y, b.max.z);
                    midLocal = new Vector3(center.x, center.y, Mathf.Lerp(center.z, b.max.z, 0.35f));
                }
                else
                {
                    tipLocal = new Vector3(b.max.x, center.y, center.z);
                    midLocal = new Vector3(Mathf.Lerp(center.x, b.max.x, 0.35f), center.y, center.z);
                }
            }
            else
            {
                tipLocal = new Vector3(0f, 0.72f, 0f);
                midLocal = new Vector3(0f, 0.36f, 0f);
            }

            // 전투 프리팹 등에서 Pirate_Sword_InHand가 초기에 꺼져 있어도 활성 손 뼈대(부모)에 정확히 칼끝 오프셋으로 부착합니다.
            if (!found.gameObject.activeInHierarchy && found.parent != null)
            {
                swordTransform = found.parent;
                tipLocal = found.localPosition + found.localRotation * Vector3.Scale(found.localScale, tipLocal);
                midLocal = found.localPosition + found.localRotation * Vector3.Scale(found.localScale, midLocal);
            }
            else
            {
                swordTransform = found;
            }
            return true;
        }

        Animator anim = root.GetComponentInChildren<Animator>();
        Transform hand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        swordTransform = hand != null ? hand : root;
        tipLocal = new Vector3(0f, 0f, 0.75f);
        midLocal = new Vector3(0f, 0f, 0.38f);
        return true;
    }

    private static Transform FindChildIgnoreCase(Transform root, string targetName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(t.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                return t;
        }
        return null;
    }

    private static TrailRenderer CreateBladeTrail(Transform parent, string name, Vector3 localPos,
        Color color, float startWidth, float time, bool soft)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;

        var trail = go.AddComponent<TrailRenderer>();
        trail.sharedMaterial = soft ? s_softMat : s_additiveMat;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.time = time;
        trail.minVertexDistance = 0.02f;
        trail.startWidth = startWidth;
        trail.endWidth = 0.005f;
        Color c0 = color; c0.a = soft ? 0.90f : 1f;
        Color c1 = color; c1.a = 0f;
        trail.startColor = c0;
        trail.endColor = c1;
        return trail;
    }

    private static void StopAndDetachTrail(TrailRenderer trail)
    {
        if (trail == null) return;
        trail.emitting = false;
        trail.transform.SetParent(null, true);
        Object.Destroy(trail.gameObject, trail.time + 0.05f);
    }

    private static ParticleSystem AttachBladeEmbers(Transform parent, Vector3 tipLocal, Color mainColor, Color coreColor)
    {
        var go = new GameObject("BladeEmberSparks");
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = tipLocal;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, mainColor);
        main.gravityModifier = 0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 48;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 64f;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.09f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(mainColor, 0.45f), new GradientColorKey(mainColor * 0.4f, 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.35f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = s_particleMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;
        go.SetActive(true);
        ps.Play();
        return ps;
    }

    private static void SpawnCrescentSlash(Vector3 impact, Vector3 forward, float rollDegrees,
        float scale, float duration, Color mainColor, Color coreColor, float intensity, bool mirrorSweep)
    {
        if (s_slashShader == null) return;
        EnsureCrescentMesh();

        Quaternion basis = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.AngleAxis(rollDegrees, Vector3.forward);
        if (mirrorSweep) basis *= Quaternion.AngleAxis(180f, Vector3.forward);

        // 적 몸통 바로 앞(-forward)에 중심이 걸치도록 배치해 카메라에 선명히 잡히게 합니다.
        Vector3 pos = impact - forward * 0.22f;

        var go = new GameObject("SwordSlashArc");
        go.transform.SetPositionAndRotation(pos, basis);
        go.transform.localScale = new Vector3(mirrorSweep ? -scale : scale, scale, scale);

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = s_crescentMesh;
        var mr = go.AddComponent<MeshRenderer>();

        var mat = new Material(s_slashShader) { name = "SwordSlash (runtime)" };
        mat.SetColor(MainColorId, mainColor);
        mat.SetColor(CoreColorId, coreColor);
        mat.SetFloat(ProgressId, 0f);
        mat.SetFloat(IntensityId, intensity);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Quaternion endRot = basis * Quaternion.AngleAxis(mirrorSweep ? -22f : 22f, Vector3.up);
        var seq = DOTween.Sequence().SetUpdate(true).SetLink(go);
        seq.Join(go.transform.DOScale(new Vector3((mirrorSweep ? -scale : scale) * 1.18f, scale * 1.18f, scale * 1.18f), duration).SetEase(Ease.OutCubic));
        seq.Join(go.transform.DORotateQuaternion(endRot, duration).SetEase(Ease.OutQuad));
        seq.Join(DOVirtual.Float(0f, 1f, duration, p =>
        {
            if (mat != null) mat.SetFloat(ProgressId, p);
        }).SetEase(Ease.Linear));
        seq.OnComplete(() =>
        {
            if (mat != null) Object.Destroy(mat);
            if (go != null) Object.Destroy(go);
        });
    }

    private static void SpawnCrossGlint(Vector3 center, float slantDegrees, float scale,
        Color mainColor, Color coreColor, float duration)
    {
        Camera cam = Camera.main;
        Vector3 lookDir = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;
        Vector3 p = center - lookDir * 0.35f;
        Quaternion rot = Quaternion.LookRotation(lookDir, camUp) * Quaternion.AngleAxis(slantDegrees, Vector3.forward);

        Vector3 right = rot * Vector3.right;
        Vector3 up = rot * Vector3.up;
        SpawnFlashStreak(p - right * (0.78f * scale), p + right * (0.78f * scale), coreColor, 0.11f * scale, duration);
        SpawnFlashStreak(p - up * (0.45f * scale), p + up * (0.45f * scale), mainColor, 0.07f * scale, duration * 0.9f);
    }

    private static void SpawnFlashStreak(Vector3 start, Vector3 end, Color color, float width, float duration)
    {
        var line = CreateLine("SlashGlint", width, soft: false);
        line.positionCount = 3;
        line.SetPosition(0, start);
        line.SetPosition(1, (start + end) * 0.5f);
        line.SetPosition(2, end);

        line.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.04f),
            new Keyframe(0.5f, 1f),
            new Keyframe(1f, 0.04f));

        Color c0 = color;
        DOVirtual.Float(1f, 0f, duration, a =>
        {
            if (line == null) return;
            c0.a = a;
            line.startColor = line.endColor = c0;
            line.widthMultiplier = Mathf.Lerp(0.15f, 1.25f, a);
        }).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(line.gameObject);
        Object.Destroy(line.gameObject, duration + 0.05f);
    }

    private static void SpawnGroundRing(string name, Vector3 position, Color color,
        float startRadius, float endRadius, float width, float duration, float peakAlpha)
    {
        var ring = CreateLine(name, width, soft: true);
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.transform.position = position + Vector3.up * 0.06f;
        const int segs = 36;
        ring.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float a = i * Mathf.PI * 2f / segs;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
        }
        DOVirtual.Float(0f, 1f, duration, p =>
        {
            if (ring == null) return;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(startRadius, endRadius, p);
            Color c = color;
            c.a = (1f - p) * peakAlpha;
            ring.startColor = ring.endColor = c;
        }).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(ring.gameObject);
        Object.Destroy(ring.gameObject, duration + 0.05f);
    }

    private static void EmitSlashSparks(Vector3 center, Vector3 backDir, int count,
        Color mainColor, Color coreColor, float scale)
    {
        if (s_particleMat == null) return;

        var go = new GameObject("SlashImpactSparks");
        go.SetActive(false);
        go.transform.position = center;
        go.transform.rotation = Quaternion.LookRotation(backDir, Vector3.up);

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.45f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.2f * scale, 11.5f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f * scale, 0.17f * scale);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, mainColor);
        main.gravityModifier = 0.75f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count + 4;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.enabled = false;
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.14f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(mainColor, 0.4f), new GradientColorKey(mainColor * 0.35f, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = s_particleMat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.045f;
        pr.lengthScale = 2.6f;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    private static void SpawnImpactLight(Vector3 pos, Color color, float intensity, float range, float duration)
    {
        var go = new GameObject("SlashImpactLight");
        go.transform.position = pos;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.shadows = LightShadows.None;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.DOIntensity(0f, duration).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(go);
        Object.Destroy(go, duration + 0.05f);
    }

    private static LineRenderer CreateLine(string name, float width, bool soft)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.sharedMaterial = soft ? s_softMat : s_additiveMat;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startWidth = line.endWidth = width;
        return line;
    }

    private static void EnsureCrescentMesh()
    {
        if (s_crescentMesh != null) return;

        // 호의 정점(angle=0, u=0.5)이 공격자/카메라 방향(-Z)을 향해 돌출되도록 배치
        const int segs = 24;
        const float halfArcRad = 82f * Mathf.Deg2Rad;
        const float outerR = 1.28f;
        const float maxThick = 0.56f;
        const float zCenterOffset = outerR * 0.54f;

        var verts = new Vector3[(segs + 1) * 2];
        var uvs = new Vector2[(segs + 1) * 2];
        var tris = new int[segs * 6];

        for (int i = 0; i <= segs; i++)
        {
            float u = i / (float)segs;
            float angle = Mathf.Lerp(-halfArcRad, halfArcRad, u);
            float taper = Mathf.Sin(u * Mathf.PI);
            float innerR = outerR - maxThick * taper;

            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);

            int vi = i * 2;
            verts[vi] = new Vector3(sin * innerR, 0f, -cos * innerR + zCenterOffset);
            verts[vi + 1] = new Vector3(sin * outerR, 0f, -cos * outerR + zCenterOffset);
            uvs[vi] = new Vector2(u, 0f);
            uvs[vi + 1] = new Vector2(u, 1f);

            if (i < segs)
            {
                int ti = i * 6;
                tris[ti] = vi;
                tris[ti + 1] = vi + 1;
                tris[ti + 2] = vi + 2;
                tris[ti + 3] = vi + 1;
                tris[ti + 4] = vi + 3;
                tris[ti + 5] = vi + 2;
            }
        }

        s_crescentMesh = new Mesh { name = "ProceduralCrescentSlashMesh" };
        s_crescentMesh.vertices = verts;
        s_crescentMesh.uv = uvs;
        s_crescentMesh.triangles = tris;
        s_crescentMesh.RecalculateNormals();
        s_crescentMesh.RecalculateBounds();
    }

    private static bool EnsureMaterials()
    {
        if (s_slashShader == null) s_slashShader = Resources.Load<Shader>("Shaders/SwordSlash");
        if (s_additiveMat != null) return true;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported) return false;

        s_additiveMat = new Material(shader) { name = "Sword Additive (runtime)" };
        s_additiveMat.SetFloat("_Intensity", 2.2f);

        s_softMat = new Material(s_additiveMat)
        {
            name = "Sword Soft Additive (runtime)",
            mainTexture = FxTextures.Flare(64)
        };
        s_softMat.SetFloat("_Intensity", 2.6f);

        if (s_glowTex == null) s_glowTex = CreateSoftGlowTexture();
        s_particleMat = new Material(shader)
        {
            name = "Sword Particle Glow (runtime)",
            mainTexture = s_glowTex
        };
        s_particleMat.SetFloat("_Intensity", 2.1f);
        return true;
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
                float a = Mathf.Exp(-r2 * 5f) * Mathf.Clamp01(1f - Mathf.Sqrt(r2));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }
}
