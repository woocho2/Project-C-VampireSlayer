using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

internal static class BattleMagicFx
{
    internal static readonly Color FireColor = new Color(1f, 0.42f, 0.12f);
    internal static readonly Color FireCoreColor = new Color(1f, 0.92f, 0.58f);
    internal static readonly Color EnergyColor = new Color(0.55f, 0.88f, 1f);
    internal static readonly Color EnergyCoreColor = new Color(0.95f, 0.99f, 1f);
    internal static readonly Color LightningColor = new Color(0.48f, 0.76f, 1f);
    internal static readonly Color LightningCoreColor = new Color(0.88f, 0.96f, 1f);

    private static Material additiveMaterial;
    private static Material softAdditiveMaterial;
    private static Material softGlowMaterial;
    private static Texture2D softCircleTex;

    internal static void Charge(Vector3 origin, Transform hand, Transform target, BattleSkillDelivery delivery, float duration)
    {
        bool lightning = delivery == BattleSkillDelivery.Lightning;
        Color col = lightning ? LightningColor : FireColor;
        HitSparkFx.MagicCharge(origin, hand, col, duration);

        if (lightning)
        {
            GroundRing(target.position, "Lightning Warning Outer", LightningColor, 1.05f, 0.34f, 0.65f, duration);
            GroundRing(target.position, "Lightning Warning Inner", LightningCoreColor, 0.62f, 0.18f, 0.55f, duration);
            if (!EnsureAdditiveMaterial()) return;

            // 손끝 정전기 수렴 링 & 스파크 아크
            if (hand != null)
            {
                SpawnBillboardRing("LightningChargeHandRing", Vector3.zero, hand,
                    LightningColor, LightningCoreColor, 0.48f, 0.08f, 0.022f, duration, Ease.InQuad, 0.85f);

                var sparkNoise = new System.Random();
                Vector3 lat = Camera.main != null ? Camera.main.transform.right : Vector3.right;
                int crackleCount = Mathf.Max(2, Mathf.RoundToInt(duration / 0.14f));
                for (int i = 0; i < crackleCount; i++)
                {
                    float delay = i * (duration / crackleCount);
                    DOVirtual.DelayedCall(delay, () =>
                    {
                        if (hand == null) return;
                        Vector3 p = hand.position;
                        Vector3 end = p + Random.onUnitSphere * 0.32f;
                        AddBolt(hand, JaggedPath(p, end, lat, 5, 0.10f, sparkNoise), 0.024f, LightningCoreColor, 0.9f, 0.11f);
                    }).SetLink(hand.gameObject);
                }
            }

            // 적 상공 천둥 구름 수렴 고리 (낙뢰가 꽂힐 하늘 지점)
            if (target != null)
            {
                Vector3 skyCenter = ImpactPoint(target) + Vector3.up * 6.3f;
                GroundRing(skyCenter - Vector3.up * 0.055f, "SkyStormGather", LightningColor, 1.85f, 0.22f, 0.72f, duration);
            }
            return;
        }

        // 화염구 점화: 손끝에서 작은 불씨 고리가 조여 들며 불꽃이 피어오름
        if (hand != null && EnsureAdditiveMaterial())
        {
            SpawnBillboardRing("FireChargeRing", Vector3.zero, hand,
                FireColor, FireCoreColor, 0.42f, 0.08f, 0.025f, duration, Ease.InQuad, 0.85f);
        }
    }

    internal static IEnumerator Fly(Vector3 origin, Transform target, GameObject fireball)
    {
        bool isFireball = fireball != null;
        float flightSpeed = isFireball ? 15.5f : 18.5f;
        Vector3 initialEnd = ImpactPoint(target);
        Vector3 direction = initialEnd - origin;

        GameObject effect;
        TrailRenderer trail;
        TrailRenderer accentTrail = null;
        Transform helixRig = null;
        if (isFireball)
        {
            HitSparkFx.MagicRelease(origin, FireCoreColor, 1.15f);
            effect = CreateFireballVisual(origin, out trail, out accentTrail);
        }
        else
        {
            effect = LaunchEnergyBall(origin, out trail, out accentTrail, out helixRig);
        }

        float duration = Mathf.Clamp(direction.magnitude / flightSpeed, 0.16f, 0.72f);
        Vector3 fwd = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(fwd, right).normalized;

        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            if (target == null) break;
            float t = elapsed / duration;
            Vector3 dest = ImpactPoint(target);
            Vector3 pos = Vector3.Lerp(origin, dest, t);

            if (isFireball)
            {
                // 살짝 솟았다가 내리꽂히는 포물선 + 미세 나선 궤적 (명중 직전엔 중심으로 수렴)
                float envelope = Mathf.Sin(t * Mathf.PI);
                float arc = envelope * 0.34f;
                float swirlRadius = envelope * 0.09f;
                float theta = t * Mathf.PI * 4.5f;
                pos += up * (arc + Mathf.Sin(theta) * swirlRadius) + right * (Mathf.Cos(theta) * swirlRadius);
            }
            else if (helixRig != null)
            {
                float spinAngle = t * Mathf.PI * 6f;
                float r = 0.085f * Mathf.Sin(t * Mathf.PI);
                helixRig.localPosition = new Vector3(Mathf.Cos(spinAngle) * r, Mathf.Sin(spinAngle) * r, 0f);
            }

            if (effect != null)
            {
                Vector3 delta = pos - effect.transform.position;
                effect.transform.position = pos;
                if (delta.sqrMagnitude > 0.00001f)
                    effect.transform.rotation = Quaternion.LookRotation(delta.normalized);
            }
            yield return null;
        }

        if (effect != null && target != null)
        {
            Vector3 finalImpact = ImpactPoint(target);
            effect.transform.position = finalImpact;
            if (!isFireball)
            {
                if (EnsureAdditiveMaterial())
                {
                    SpawnBillboardRing("EnergyImpactRing", finalImpact, null,
                        EnergyColor, EnergyCoreColor, 0.10f, 0.72f, 0.028f, 0.22f, Ease.OutQuad, 0.8f);
                }
                SpawnBurstParticles("EnergyImpactSparks", finalImpact, 12,
                    speedMin: 2.2f, speedMax: 5.5f,
                    sizeMin: 0.05f, sizeMax: 0.12f,
                    lifeMin: 0.14f, lifeMax: 0.30f,
                    gravity: 0.2f, stretched: true,
                    coreColor: EnergyCoreColor, midColor: EnergyColor, endColor: new Color(0.18f, 0.45f, 0.95f));
            }
        }
        if (accentTrail != null)
        {
            accentTrail.emitting = false;
            accentTrail.transform.SetParent(null, true);
            Object.Destroy(accentTrail.gameObject, accentTrail.time);
        }
        FinishProjectile(effect, trail);
    }

    internal static GameObject LaunchEnergyBall(Vector3 origin, out TrailRenderer trail)
    {
        EnsureAdditiveMaterial();
        HitSparkFx.MagicRelease(origin, EnergyColor, 0.72f);

        var root = new GameObject("Teres_EnergyBolt");
        root.transform.position = origin;

        var outer = HitSparkFx.CreateEnergyBall(origin, EnergyColor, 0.46f);
        if (outer != null)
        {
            outer.name = "EnergyBoltHalo";
            outer.transform.SetParent(root.transform, true);
        }
        var inner = HitSparkFx.CreateEnergyBall(origin, EnergyCoreColor, 0.24f);
        if (inner != null)
        {
            inner.name = "EnergyBoltCore";
            inner.transform.SetParent(root.transform, true);
        }

        AttachStreamingParticles(root.transform, "EnergyBoltMotes",
            EnergyCoreColor, EnergyColor, new Color(0.18f, 0.48f, 0.95f),
            rate: 42f, radius: 0.08f, sizeMin: 0.06f, sizeMax: 0.15f, lifeMin: 0.14f, lifeMax: 0.26f, gravity: 0f);

        trail = AddTrail(root.transform, EnergyColor, true, 0.19f, 0.18f);
        Object.Destroy(root, 2f);
        return root;
    }

    internal static GameObject LaunchEnergyBall(Vector3 origin, out TrailRenderer trail,
        out TrailRenderer helixTrail, out Transform helixRig)
    {
        var root = LaunchEnergyBall(origin, out trail);
        var rigGo = new GameObject("EnergyHelixRig");
        rigGo.transform.SetParent(root.transform, false);
        helixRig = rigGo.transform;
        helixTrail = AddTrail(helixRig, EnergyCoreColor, false, 0.13f, 0.055f);
        return root;
    }

    internal static void FinishProjectile(GameObject effect, TrailRenderer trail)
    {
        if (trail != null)
        {
            trail.emitting = false;
            trail.transform.SetParent(null, true);
            Object.Destroy(trail.gameObject, trail.time);
        }
        if (effect == null) return;

        // 착탄 즉시 사라지지 않고 비행 중 흩날리던 화염·불씨 입자가 자연스럽게 잔류하며 소멸하도록 처리
        bool hasParticleTail = false;
        foreach (ParticleSystem ps in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (ps == null) continue;
            if (ps.gameObject.name.Contains("Core"))
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            else
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                hasParticleTail = true;
            }
        }
        foreach (Light l in effect.GetComponentsInChildren<Light>(true))
        {
            if (l != null) l.DOIntensity(0f, 0.14f).SetLink(l.gameObject);
        }

        if (hasParticleTail) Object.Destroy(effect, 0.85f);
        else Object.Destroy(effect);
    }

    internal static Vector3 ImpactPoint(Transform target) => target.position + Vector3.up * 1.1f;

    internal static void FireImpact(Transform target)
    {
        Vector3 impactPos = ImpactPoint(target);
        GroundRing(target.position, "Fire Shockwave Outer", FireColor, 0.28f, 1.65f, 0.78f, 0.48f);
        GroundRing(target.position, "Fire Shockwave Inner", FireCoreColor, 0.18f, 1.05f, 0.65f, 0.34f);

        DistortionWave.Play(impactPos, DistortionWave.Facing.Camera,
            maxRadius: 2.7f, duration: 0.36f, strength: 0.065f, ringWidth: 0.13f, tint: new Color(1f, 0.55f, 0.2f, 0.25f));
        DistortionWave.Play(target.position + Vector3.up * 0.06f, DistortionWave.Facing.Ground,
            maxRadius: 3.4f, duration: 0.46f, strength: 0.045f, ringWidth: 0.08f, delay: 0.03f);

        if (!EnsureAdditiveMaterial()) return;

        // 순간 화염 폭발 섬광 라이트
        var flashGo = new GameObject("FireImpactLight");
        flashGo.transform.position = impactPos;
        var light = flashGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.52f, 0.16f);
        light.range = 6.2f;
        light.intensity = 8.5f;
        light.shadows = LightShadows.None;
        light.DOIntensity(0f, 0.28f).SetEase(Ease.OutQuad).SetLink(flashGo);
        Object.Destroy(flashGo, 0.35f);

        // 화염 파열 + 솟구치는 불씨 폭풍
        SpawnBurstParticles("FireImpactPlume", impactPos, 28,
            speedMin: 2.5f, speedMax: 7.5f,
            sizeMin: 0.28f, sizeMax: 0.68f,
            lifeMin: 0.22f, lifeMax: 0.48f,
            gravity: -1.4f, stretched: false);
        SpawnBurstParticles("FireImpactEmbers", impactPos, 26,
            speedMin: 6.0f, speedMax: 13.5f,
            sizeMin: 0.10f, sizeMax: 0.24f,
            lifeMin: 0.24f, lifeMax: 0.52f,
            gravity: 0.6f, stretched: true);
    }

    internal static void BurnPulse(Transform target)
    {
        HitSparkFx.MagicImpact(ImpactPoint(target), FireColor, 1.05f, spell: true);
        GroundRing(target.position, "Burn Pulse", FireColor, 0.38f, 0.78f, 0.45f, 0.38f);
    }

    internal static void HealPulse(Transform target, bool revive = false)
    {
        if (target == null || !EnsureAdditiveMaterial()) return;
        Color core = revive ? new Color(1f, 0.96f, 0.70f) : new Color(0.78f, 1f, 0.84f);
        Color mid = revive ? new Color(1f, 0.80f, 0.30f) : new Color(0.32f, 0.92f, 0.56f);
        Color end = new Color(0.14f, 0.55f, 0.32f);

        Vector3 center = target.position + Vector3.up * 0.95f;
        GroundRing(target.position, "HealRingOuter", mid, 0.25f, revive ? 1.55f : 1.15f, 0.85f, 0.45f);
        GroundRing(target.position, "HealRingInner", core, 0.16f, revive ? 1.05f : 0.75f, 0.78f, 0.32f);
        SpawnBurstParticles("HealMotes", center, revive ? 26 : 18,
            speedMin: 1.4f, speedMax: 3.8f, sizeMin: 0.10f, sizeMax: 0.24f,
            lifeMin: 0.32f, lifeMax: 0.64f, gravity: -1.35f, stretched: false,
            coreColor: core, midColor: mid, endColor: end);
    }

    internal static void ManaPulse(Transform target)
    {
        if (target == null || !EnsureAdditiveMaterial()) return;
        Vector3 center = target.position + Vector3.up * 0.95f;
        GroundRing(target.position, "ManaRing", EnergyColor, 0.22f, 1.15f, 0.85f, 0.38f);
        SpawnBurstParticles("ManaMotes", center, 20,
            speedMin: 1.8f, speedMax: 4.8f, sizeMin: 0.08f, sizeMax: 0.20f,
            lifeMin: 0.24f, lifeMax: 0.50f, gravity: -1.1f, stretched: true,
            coreColor: EnergyCoreColor, midColor: EnergyColor, endColor: new Color(0.18f, 0.42f, 0.95f));
    }

    internal static void ConfusionPulse(Transform target)
    {
        if (target == null || !EnsureAdditiveMaterial()) return;
        Color violet = new Color(0.84f, 0.38f, 1f);
        Vector3 head = target.position + Vector3.up * 2.15f;
        SpawnBillboardRing("ConfusionHalo", head, null, violet, Color.white, 0.16f, 0.62f, 0.032f, 0.38f, Ease.OutQuad, 0.85f);
        SpawnBurstParticles("ConfusionSparks", head, 14,
            speedMin: 1.2f, speedMax: 3.2f, sizeMin: 0.07f, sizeMax: 0.16f,
            lifeMin: 0.22f, lifeMax: 0.42f, gravity: -0.2f, stretched: false,
            coreColor: Color.white, midColor: violet, endColor: new Color(0.45f, 0.12f, 0.72f));
    }

    internal static void EarthFury(Transform target)
    {
        if (target == null || !EnsureAdditiveMaterial()) return;
        Color earthAmber = new Color(1f, 0.68f, 0.22f);
        Color earthCore = new Color(1f, 0.92f, 0.64f);
        Color earthDeep = new Color(0.55f, 0.26f, 0.08f);

        Vector3 ground = target.position;
        Vector3 impact = ImpactPoint(target);

        GroundRing(ground, "EarthShockOuter", earthAmber, 0.32f, 2.85f, 0.90f, 0.52f);
        GroundRing(ground, "EarthShockInner", earthCore, 0.20f, 1.75f, 0.85f, 0.36f);
        DistortionWave.Play(ground + Vector3.up * 0.08f, DistortionWave.Facing.Ground,
            maxRadius: 4.0f, duration: 0.46f, strength: 0.08f, ringWidth: 0.11f, tint: earthAmber);
        DistortionWave.Play(impact, DistortionWave.Facing.Camera,
            maxRadius: 2.9f, duration: 0.38f, strength: 0.07f, ringWidth: 0.12f, tint: earthCore);

        var flashGo = new GameObject("EarthFuryLight");
        flashGo.transform.position = impact;
        var light = flashGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = earthAmber;
        light.range = 7.2f;
        light.intensity = 9.5f;
        light.shadows = LightShadows.None;
        light.DOIntensity(0f, 0.34f).SetEase(Ease.OutQuad).SetLink(flashGo);
        Object.Destroy(flashGo, 0.40f);

        SpawnBurstParticles("EarthShards", ground + Vector3.up * 0.2f, 34,
            speedMin: 5.0f, speedMax: 13.5f, sizeMin: 0.14f, sizeMax: 0.36f,
            lifeMin: 0.26f, lifeMax: 0.56f, gravity: 1.8f, stretched: true,
            coreColor: earthCore, midColor: earthAmber, endColor: earthDeep);
        HitSparkFx.MagicImpact(impact, earthAmber, 1.45f, spell: true);
    }

    private static GameObject CreateFireballVisual(Vector3 origin, out TrailRenderer mainTrail, out TrailRenderer emberTrail)
    {
        var root = new GameObject("Teres_Fireball");
        root.transform.position = origin;

        EnsureAdditiveMaterial();

        // 1) 중심 백금색 태양 코어 + 주황-적색 플라즈마 코로나 (URP AdditiveFx 사용 — 핑크 머티리얼 방지)
        var coreBall = HitSparkFx.CreateEnergyBall(origin, FireCoreColor, 0.44f);
        if (coreBall != null)
        {
            coreBall.name = "FireballCoreInner";
            coreBall.transform.SetParent(root.transform, true);
        }
        var haloBall = HitSparkFx.CreateEnergyBall(origin, FireColor, 0.88f);
        if (haloBall != null)
        {
            haloBall.name = "FireballCoreHalo";
            haloBall.transform.SetParent(root.transform, true);
        }

        // 2) 주변 바닥/묘비를 비추며 날아가는 화염 포인트 라이트
        var light = root.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.50f, 0.14f);
        light.range = 4.6f;
        light.intensity = 5.2f;
        light.shadows = LightShadows.None;

        // 3) 뒤로 흩날리는 불꽃 꼬리 & 불씨 입자 (World 공간)
        AttachStreamingParticles(root.transform, "FireballFlameTail",
            FireCoreColor, FireColor, new Color(0.45f, 0.06f, 0.02f),
            rate: 78f, radius: 0.14f, sizeMin: 0.24f, sizeMax: 0.56f, lifeMin: 0.18f, lifeMax: 0.34f, gravity: -0.85f);

        // 4) 이중 리본 트레일 (주 화염 꼬리 + 밝은 화이트골드 코어 실)
        mainTrail = AddTrail(root.transform, FireColor, true, 0.22f, 0.34f);
        var innerRig = new GameObject("EmberRibbon");
        innerRig.transform.SetParent(root.transform, false);
        emberTrail = AddTrail(innerRig.transform, FireCoreColor, true, 0.14f, 0.12f);

        Object.Destroy(root, 2.2f);
        return root;
    }

    private static void AttachStreamingParticles(Transform parent, string name,
        Color coreColor, Color midColor, Color fadeColor,
        float rate, float radius, float sizeMin, float sizeMax, float lifeMin, float lifeMax, float gravity)
    {
        if (softGlowMaterial == null) return;
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, midColor);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = rate;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = radius;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(midColor, 0.45f), new GradientColorKey(fadeColor, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.12f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.85f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.1f)));

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = softGlowMaterial;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;
        go.SetActive(true);
        ps.Play();
    }

    private static void SpawnBurstParticles(string name, Vector3 center, int count,
        float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax,
        float gravity, bool stretched,
        Color? coreColor = null, Color? midColor = null, Color? endColor = null)
    {
        if (softGlowMaterial == null) return;
        Color c0 = coreColor ?? FireCoreColor;
        Color c1 = midColor ?? FireColor;
        Color c2 = endColor ?? new Color(0.45f, 0.08f, 0.02f);

        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = center;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = lifeMax + 0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count + 4;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.enabled = false;
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.22f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1.15f, 1f, 0.2f));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(c0, 0f), new GradientColorKey(c1, 0.4f), new GradientColorKey(c2, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = softGlowMaterial;
        if (stretched)
        {
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.045f;
            pr.lengthScale = 2.4f;
        }
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    internal static void StrikeLightning(Transform target)
    {
        if (!EnsureAdditiveMaterial()) return;

        var effect = new GameObject("Teres Lightning");
        Vector3 impact = ImpactPoint(target);
        effect.transform.position = impact;
        Vector3 lateral = Camera.main != null ? Camera.main.transform.right : Vector3.right;
        lateral.y = 0f;
        lateral.Normalize();
        Vector3 depth = Vector3.Cross(lateral, Vector3.up).normalized;
        var noise = new System.Random();
        var flash = effect.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.shadows = LightShadows.None;
        flash.color = LightningColor;
        flash.range = 6.2f;
        Tween flashFade = null;

        // 1. 낙뢰 공간 굴절 충격파 + 상공 방전 코로나 + 2중 지면 전자기 파문
        DistortionWave.Play(impact, DistortionWave.Facing.Camera,
            maxRadius: 2.2f, duration: 0.30f, strength: 0.055f, ringWidth: 0.11f,
            tint: new Color(0.55f, 0.85f, 1f, 0.25f));
        DistortionWave.Play(target.position + Vector3.up * 0.06f, DistortionWave.Facing.Ground,
            maxRadius: 2.8f, duration: 0.38f, strength: 0.045f, ringWidth: 0.08f, delay: 0.02f);

        Vector3 skyAnchor = impact + Vector3.up * 6.3f;
        GroundRing(skyAnchor - Vector3.up * 0.055f, "SkyDischargeCorona", LightningCoreColor, 0.18f, 1.45f, 0.85f, 0.26f);
        GroundRing(target.position, "Lightning Shockwave Outer", LightningColor, 0.30f, 2.25f, 0.72f, 0.48f);
        GroundRing(target.position, "Lightning Shockwave Inner", LightningCoreColor, 0.18f, 1.35f, 0.88f, 0.30f);

        // 이온화 전격 스파크 분수
        SpawnBurstParticles("LightningPlasmaSparks", impact, 26,
            speedMin: 4.5f, speedMax: 12.5f,
            sizeMin: 0.07f, sizeMax: 0.18f,
            lifeMin: 0.16f, lifeMax: 0.38f,
            gravity: 0.85f, stretched: true,
            coreColor: LightningCoreColor, midColor: LightningColor, endColor: new Color(0.18f, 0.35f, 0.95f));

        StrikePulse(1f, 6, withHelix: true);
        GroundSurfaceArcs(1f);

        var sequence = DOTween.Sequence().SetLink(effect);
        sequence.InsertCallback(0.075f, () => { StrikePulse(0.82f, 5, withHelix: false); GroundSurfaceArcs(0.75f); });
        sequence.InsertCallback(0.16f, () => StrikePulse(0.65f, 4, withHelix: true));
        sequence.InsertCallback(0.24f, () => Crawl(0.95f));
        sequence.InsertCallback(0.32f, () => Crawl(0.72f));
        sequence.InsertCallback(0.42f, () => Crawl(0.48f));
        sequence.InsertCallback(0.53f, () => Crawl(0.32f));
        Object.Destroy(effect, 0.72f);

        void StrikePulse(float strength, int forkCount, bool withHelix)
        {
            if (target == null) return;
            Vector3 point = ImpactPoint(target);
            Vector3 sky = point + Vector3.up * 6.3f + lateral * Signed(noise) * 0.95f;
            Vector3[] path = JaggedPath(sky, point, lateral, 24, 0.62f, noise);

            // 3중 플라즈마 채널: 외곽 넓게 번지는 글로우 + 청백색 외피 + 순백 코어
            AddBolt(effect.transform, path, 0.76f * strength, LightningColor, 0.45f, 0.14f, soft: true);
            AddBolt(effect.transform, path, 0.24f * strength, LightningColor, 0.88f, 0.115f);
            AddBolt(effect.transform, path, 0.088f * strength, Color.white, 1f, 0.10f);

            // 주 줄기를 휘감는 나선형 플라즈마 아크 + 상공 지류 수렴
            if (withHelix)
            {
                Vector3[] helix = new Vector3[28];
                for (int i = 0; i < helix.Length; i++)
                {
                    float t = i / (float)(helix.Length - 1);
                    float env = Mathf.Sin(t * Mathf.PI);
                    float ang = t * Mathf.PI * 2f * 3.5f;
                    Vector3 center = Vector3.Lerp(sky, point, t);
                    helix[i] = center + (lateral * Mathf.Cos(ang) + depth * Mathf.Sin(ang)) * (0.28f * env * strength);
                }
                AddBolt(effect.transform, helix, 0.045f * strength, LightningCoreColor, 0.9f, 0.14f);

                for (int s = 0; s < 3; s++)
                {
                    Vector3 skyFeed = sky + lateral * Signed(noise) * 1.4f + depth * Signed(noise) * 0.8f + Vector3.up * 0.9f;
                    AddBolt(effect.transform, JaggedPath(skyFeed, path[2], lateral, 7, 0.22f, noise),
                        0.036f * strength, LightningColor, 0.82f, 0.11f);
                }
            }

            for (int i = 0; i < forkCount; i++)
            {
                Vector3 fork = path[3 + i * 2 + noise.Next(2)];
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 endpoint = fork + lateral * side * (0.7f + (float)noise.NextDouble() * 1.35f)
                    - Vector3.up * (0.45f + (float)noise.NextDouble() * 1.15f);
                Vector3[] branch = JaggedPath(fork, endpoint, lateral, 8, 0.28f, noise);
                AddBolt(effect.transform, branch, 0.052f * strength,
                    i < 2 ? Color.white : LightningColor, 0.92f, 0.12f);
                if (i < 3)
                {
                    Vector3 twigEnd = branch[4] + (endpoint - fork) * 0.34f + Vector3.up * Signed(noise) * 0.58f;
                    AddBolt(effect.transform, JaggedPath(branch[4], twigEnd, lateral, 5, 0.18f, noise),
                        0.034f, LightningColor, strength, 0.105f);
                }
            }
            flashFade?.Kill();
            flash.intensity = 9.5f * strength;
            flashFade = DOVirtual.Float(flash.intensity, 0f, 0.16f, value => flash.intensity = value)
                .SetEase(Ease.OutQuad).SetLink(effect);
            HitSparkFx.LightningDischarge(point, LightningColor, strength * 1.2f);
            Crawl(strength);
        }

        void GroundSurfaceArcs(float strength)
        {
            if (target == null) return;
            Vector3 floorCenter = target.position + Vector3.up * 0.06f;
            for (int i = 0; i < 6; i++)
            {
                float angle = (i + (float)noise.NextDouble() * 0.45f) * Mathf.PI * 2f / 6f;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 end = floorCenter + dir * (1.25f + (float)noise.NextDouble() * 1.05f);
                Vector3[] arc = JaggedPath(floorCenter, end, dir, 9, 0.20f, noise);
                for (int k = 0; k < arc.Length; k++) arc[k].y = floorCenter.y + Mathf.Abs(Signed(noise)) * 0.05f;
                AddBolt(effect.transform, arc, 0.052f * strength, i % 2 == 0 ? Color.white : LightningColor, 0.92f, 0.16f);
            }
        }

        void Crawl(float strength)
        {
            if (target == null) return;
            Vector3 center = ImpactPoint(target);
            for (int i = 0; i < 5; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 start = center + lateral * Signed(noise) * 0.38f + Vector3.up * Signed(noise) * 0.55f;
                Vector3 end = center + lateral * side * (0.58f + (float)noise.NextDouble() * 0.68f)
                    + Vector3.up * Signed(noise) * 0.92f;
                AddBolt(effect.transform, JaggedPath(start, end, lateral, 7, 0.25f, noise),
                    0.048f, i == 0 ? Color.white : LightningColor, strength, 0.12f);
            }
        }
    }

    private static void SpawnBillboardRing(string name, Vector3 position, Transform parent,
        Color startColor, Color endColor, float startRadius, float endRadius, float width,
        float duration, Ease ease, float peakAlpha)
    {
        var ring = CreateLine(name, width);
        ring.useWorldSpace = false;
        ring.loop = true;
        if (parent != null)
        {
            ring.transform.SetParent(parent, false);
            ring.transform.localPosition = position;
        }
        else
        {
            ring.transform.position = position;
        }
        ring.positionCount = 32;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
        ring.startColor = ring.endColor = startColor;
        DOVirtual.Float(0f, 1f, duration, p =>
        {
            if (ring == null) return;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(startRadius, endRadius, p);
            if (Camera.main != null)
                ring.transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward, Camera.main.transform.up);
            Color c = Color.Lerp(startColor, endColor, p);
            c.a = Mathf.Sin(p * Mathf.PI) * peakAlpha;
            ring.startColor = ring.endColor = c;
        }).SetEase(ease).SetLink(ring.gameObject);
        Object.Destroy(ring.gameObject, duration + 0.05f);
    }

    private static Vector3[] JaggedPath(Vector3 start, Vector3 end, Vector3 lateral, int count,
        float amplitude, System.Random noise)
    {
        var path = new Vector3[count];
        path[0] = start;
        path[^1] = end;
        Vector3 depth = Vector3.Cross(lateral, Vector3.up);
        Vector3 perpendicular = Vector3.Cross(depth, end - start).normalized;
        for (int i = 1; i < path.Length - 1; i++)
        {
            float t = i / (float)(path.Length - 1);
            float width = amplitude * Mathf.Sin(t * Mathf.PI);
            path[i] = Vector3.Lerp(start, end, t)
                + perpendicular * Signed(noise) * width + depth * Signed(noise) * width * 0.32f;
        }
        return path;
    }

    private static float Signed(System.Random noise) => (float)noise.NextDouble() * 2f - 1f;

    private static TrailRenderer AddTrail(Transform parent, Color color, bool flame, float time = 0.17f, float startWidth = 0.26f)
    {
        if (!EnsureAdditiveMaterial()) return null;
        var trail = new GameObject("Magic Trail").AddComponent<TrailRenderer>();
        trail.transform.SetParent(parent, false);
        trail.sharedMaterial = softAdditiveMaterial;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.time = time;
        trail.minVertexDistance = 0.03f;
        trail.startWidth = startWidth;
        trail.endWidth = 0.01f;
        color.a = flame ? 0.72f : 0.55f;
        trail.startColor = color;
        color.a = 0f;
        trail.endColor = color;
        return trail;
    }

    private static void GroundRing(Vector3 position, string name, Color color, float startRadius,
        float endRadius, float opacity, float seconds)
    {
        if (!EnsureAdditiveMaterial()) return;
        var ring = CreateLine(name, 0.036f);
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.transform.position = position + Vector3.up * 0.055f;
        ring.positionCount = 40;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
        }

        Animate(0f);
        DOVirtual.Float(0f, 1f, seconds, Animate).SetEase(Ease.OutQuad).SetLink(ring.gameObject);
        Object.Destroy(ring.gameObject, seconds);

        void Animate(float progress)
        {
            ring.transform.localScale = Vector3.one * Mathf.Lerp(startRadius, endRadius, progress);
            color.a = opacity * (1f - progress);
            ring.startColor = ring.endColor = color;
        }
    }

    private static void AddBolt(Transform parent, Vector3[] vertices, float width, Color color, float opacity,
        float seconds, bool soft = false)
    {
        var line = CreateLine("Bolt", width);
        if (soft) line.sharedMaterial = softAdditiveMaterial;
        line.transform.SetParent(parent, false);
        line.endWidth = width * 0.58f;
        line.positionCount = vertices.Length;
        line.SetPositions(vertices);
        SetOpacity(opacity);
        DOVirtual.Float(opacity, 0f, seconds, SetOpacity).SetEase(Ease.InQuad).SetLink(line.gameObject);
        Object.Destroy(line.gameObject, seconds);

        void SetOpacity(float value)
        {
            color.a = value;
            line.startColor = line.endColor = color;
        }
    }

    private static LineRenderer CreateLine(string name, float width)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.sharedMaterial = additiveMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startWidth = line.endWidth = width;
        return line;
    }

    private static bool EnsureAdditiveMaterial()
    {
        if (additiveMaterial != null) return true;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported) return false;
        additiveMaterial = new Material(shader) { name = "Spell Additive (runtime)" };
        additiveMaterial.SetFloat("_Intensity", 1.7f);
        softAdditiveMaterial = new Material(additiveMaterial)
        {
            name = "Spell Soft Additive (runtime)",
            mainTexture = FxTextures.Flare(64)
        };
        softAdditiveMaterial.SetFloat("_Intensity", 2.4f);

        if (softCircleTex == null) softCircleTex = CreateSoftGlowTexture();
        softGlowMaterial = new Material(shader)
        {
            name = "Spell Glow Particle (runtime)",
            mainTexture = softCircleTex
        };
        softGlowMaterial.SetFloat("_Intensity", 1.9f);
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

    // =========================================================================
    // [Target Selection] 바닥 마법진 + 상단 다이아몬드 마커 + 캐릭터 발광
    // =========================================================================
    private static TargetIndicatorRig s_targetIndicator;

    internal static void ShowTargetIndicator(UnitController target, Color color)
    {
        if (target == null)
        {
            HideTargetIndicator();
            return;
        }
        if (!EnsureAdditiveMaterial()) return;

        if (s_targetIndicator == null)
        {
            var go = new GameObject("BattleTargetIndicatorRig");
            s_targetIndicator = go.AddComponent<TargetIndicatorRig>();
            s_targetIndicator.Initialize(additiveMaterial, softCircleTex);
        }
        s_targetIndicator.Attach(target, color);
    }

    internal static void HideTargetIndicator()
    {
        if (s_targetIndicator != null)
            s_targetIndicator.Detach();
    }

    private sealed class TargetIndicatorRig : MonoBehaviour
    {
        private Texture2D m_outerTex;
        private Texture2D m_innerTex;
        private Texture2D m_diamondTex;
        private Material m_outerMat;
        private Material m_innerMat;
        private Material m_glowMat;
        private Material m_diamondMat;

        private Transform m_outerTr;
        private Transform m_innerTr;
        private Transform m_glowTr;
        private Transform m_haloTr;
        private Transform m_crestTr;

        private Mesh m_outerMesh;
        private Mesh m_innerMesh;
        private Mesh m_glowMesh;
        private Mesh m_haloMesh;
        private Mesh m_crestMesh;

        private Light m_keyLight;
        private Light m_rimLight;
        private ParticleSystem m_motes;
        private ParticleSystem.MainModule m_motesMain;

        private UnitController m_target;
        private Color m_color = Color.white;
        private float m_selectAnim = 1f;
        private float m_topOffset = 2.0f;

        internal void Initialize(Material templateMat, Texture2D glowTex)
        {
            m_outerTex = CreateMagicCircleTexture(outer: true);
            m_innerTex = CreateMagicCircleTexture(outer: false);
            m_diamondTex = CreateDiamondCrestTexture();

            m_outerMat = new Material(templateMat) { name = "TargetCircleOuter", mainTexture = m_outerTex };
            m_outerMat.SetFloat("_Intensity", 1.85f);
            m_innerMat = new Material(templateMat) { name = "TargetCircleInner", mainTexture = m_innerTex };
            m_innerMat.SetFloat("_Intensity", 2.0f);
            m_glowMat = new Material(templateMat) { name = "TargetFloorGlow", mainTexture = glowTex };
            m_glowMat.SetFloat("_Intensity", 1.35f);
            m_diamondMat = new Material(templateMat) { name = "TargetCrest", mainTexture = m_diamondTex };
            m_diamondMat.SetFloat("_Intensity", 2.1f);

            m_outerTr = CreateQuadLayer("OuterMagicCircle", transform, m_outerMat, out m_outerMesh, horizontal: true);
            m_innerTr = CreateQuadLayer("InnerMagicCircle", transform, m_innerMat, out m_innerMesh, horizontal: true);
            m_glowTr = CreateQuadLayer("FloorAura", transform, m_glowMat, out m_glowMesh, horizontal: true);
            m_haloTr = CreateQuadLayer("CharacterGlowHalo", transform, m_glowMat, out m_haloMesh, horizontal: false);
            m_crestTr = CreateQuadLayer("OverheadCrest", transform, m_diamondMat, out m_crestMesh, horizontal: false);

            m_keyLight = CreatePointLight("TargetKeyLight", transform, 3.8f);
            m_rimLight = CreatePointLight("TargetRimLight", transform, 3.4f);

            m_motes = CreateRisingMotes(transform, m_glowMat);
            m_motesMain = m_motes.main;
            gameObject.SetActive(false);
        }

        internal void Attach(UnitController target, Color color)
        {
            bool changedTarget = m_target != target;
            m_target = target;
            m_color = color;
            m_topOffset = MeasureTargetHeight(target);
            if (changedTarget || !gameObject.activeSelf)
                m_selectAnim = 0f;

            ApplyTints(1f);
            m_motesMain.startColor = new Color(color.r, color.g, color.b, 0.85f);
            gameObject.SetActive(true);
            SyncTransform(0f);

            if (changedTarget)
            {
                m_motes.Clear();
                m_motes.Play();
            }
            else if (!m_motes.isPlaying)
            {
                m_motes.Play();
            }
        }

        internal void Detach()
        {
            m_target = null;
            if (m_motes != null) m_motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (m_target == null || !m_target.gameObject.activeInHierarchy)
            {
                Detach();
                return;
            }
            SyncTransform(Time.unscaledDeltaTime);
        }

        private void SyncTransform(float dt)
        {
            m_selectAnim = Mathf.Min(1f, m_selectAnim + dt * 5.2f);
            float pop = Mathf.Sin(Mathf.Min(1f, m_selectAnim) * Mathf.PI * 0.5f);
            float scaleIn = Mathf.Lerp(0.68f, 1f, pop);

            float t = Time.unscaledTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 3.4f);
            float breathe = Mathf.Lerp(0.95f, 1.05f, pulse);

            Vector3 foot = m_target.transform.position;
            transform.position = foot;

            m_outerTr.localPosition = new Vector3(0f, 0.045f, 0f);
            m_outerTr.localRotation = Quaternion.Euler(90f, t * 28f, 0f);
            m_outerTr.localScale = Vector3.one * (2.05f * scaleIn * breathe);

            m_innerTr.localPosition = new Vector3(0f, 0.056f, 0f);
            m_innerTr.localRotation = Quaternion.Euler(90f, -t * 44f, 0f);
            m_innerTr.localScale = Vector3.one * (1.42f * scaleIn * Mathf.Lerp(1.03f, 0.96f, pulse));

            m_glowTr.localPosition = new Vector3(0f, 0.032f, 0f);
            m_glowTr.localScale = Vector3.one * (2.45f * scaleIn);

            Camera cam = Camera.main;
            Vector3 toCam = cam != null ? (cam.transform.position - (foot + Vector3.up * 1.0f)).normalized : Vector3.back;
            Quaternion billboard = cam != null ? Quaternion.LookRotation(-cam.transform.forward, Vector3.up) : Quaternion.identity;

            // 캐릭터 등 뒤-중앙 아우라 글로우 + 앞뒤 포인트 라이트로 실루엣 발광
            m_haloTr.position = foot + Vector3.up * (m_topOffset * 0.52f) - toCam * 0.35f;
            m_haloTr.rotation = billboard;
            m_haloTr.localScale = new Vector3(1.55f, m_topOffset * 1.15f, 1f) * scaleIn;

            m_rimLight.transform.position = foot + Vector3.up * (m_topOffset * 0.78f) - toCam * 1.15f;
            m_keyLight.transform.position = foot + Vector3.up * (m_topOffset * 0.62f) + toCam * 1.10f;
            m_keyLight.color = Color.Lerp(m_color, Color.white, 0.35f);
            m_keyLight.intensity = Mathf.Lerp(3.0f, 4.6f, pulse) * pop;
            m_rimLight.color = m_color;
            m_rimLight.intensity = Mathf.Lerp(4.2f, 6.2f, pulse) * pop;

            float bob = Mathf.Sin(t * 3.8f) * 0.055f;
            m_crestTr.position = foot + Vector3.up * (m_topOffset + 0.36f + bob);
            m_crestTr.rotation = billboard * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.8f) * 4f);
            m_crestTr.localScale = Vector3.one * (0.42f * scaleIn);

            ApplyTints(Mathf.Lerp(0.80f, 1.05f, pulse) * pop);
        }

        private void ApplyTints(float brightness)
        {
            Color strong = new Color(m_color.r, m_color.g, m_color.b, 0.92f * brightness);
            Color soft = new Color(m_color.r, m_color.g, m_color.b, 0.42f * brightness);
            Color halo = new Color(m_color.r, m_color.g, m_color.b, 0.32f * brightness);
            Color crest = Color.Lerp(m_color, Color.white, 0.45f);
            crest.a = 0.96f * brightness;

            SetMeshColor(m_outerMesh, strong);
            SetMeshColor(m_innerMesh, strong);
            SetMeshColor(m_glowMesh, soft);
            SetMeshColor(m_haloMesh, halo);
            SetMeshColor(m_crestMesh, crest);
        }

        private void OnDestroy()
        {
            DestroySafe(m_outerTex);
            DestroySafe(m_innerTex);
            DestroySafe(m_diamondTex);
            DestroySafe(m_outerMat);
            DestroySafe(m_innerMat);
            DestroySafe(m_glowMat);
            DestroySafe(m_diamondMat);
            DestroySafe(m_outerMesh);
            DestroySafe(m_innerMesh);
            DestroySafe(m_glowMesh);
            DestroySafe(m_haloMesh);
            DestroySafe(m_crestMesh);
        }

        private static void DestroySafe(Object obj)
        {
            if (obj != null) Destroy(obj);
        }

        private static float MeasureTargetHeight(UnitController unit)
        {
            if (unit == null) return 2.0f;
            float top = unit.transform.position.y + 1.85f;
            Renderer[] rends = unit.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || rends[i] is ParticleSystemRenderer) continue;
                top = Mathf.Max(top, rends[i].bounds.max.y);
            }
            return Mathf.Clamp(top - unit.transform.position.y, 1.5f, 3.2f);
        }

        private static Transform CreateQuadLayer(string name, Transform parent, Material mat, out Mesh mesh, bool horizontal)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (horizontal) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            mesh = new Mesh { name = name + "_Mesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private static void SetMeshColor(Mesh mesh, Color color)
        {
            if (mesh == null) return;
            mesh.colors = new[] { color, color, color, color };
        }

        private static Light CreatePointLight(string name, Transform parent, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        private static ParticleSystem CreateRisingMotes(Transform parent, Material mat)
        {
            var go = new GameObject("TargetAuraMotes");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.1f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.useUnscaledTime = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.17f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 32;

            var emission = ps.emission;
            emission.rateOverTime = 12f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.68f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            return ps;
        }

        private static Texture2D CreateMagicCircleTexture(bool outer)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    if (r > 1f) { pixels[y * size + x] = default; continue; }

                    float angle = Mathf.Atan2(v, u);
                    float a = 0f;

                    if (outer)
                    {
                        // 외곽 이중 링 + 룬 눈금 32개 + 4방 마름모 노드
                        a += RingBand(r, 0.92f, 0.022f) * 0.95f;
                        a += RingBand(r, 0.78f, 0.016f) * 0.75f;
                        float tickWave = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 16f)), 10f);
                        if (r > 0.79f && r < 0.91f) a += tickWave * 0.75f;
                        float cardinal = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 2f)), 16f);
                        a += RingBand(r, 0.85f, 0.065f) * cardinal * 0.9f;
                    }
                    else
                    {
                        // 내부 8각 마법성(회전 사각형 교차) + 내곽 링 + 중심 십자 빛
                        float sq1 = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                        float sq2 = Mathf.Max(Mathf.Abs(u + v), Mathf.Abs(u - v)) * 0.70710678f;
                        a += RingBand(sq1, 0.66f, 0.018f) * 0.85f;
                        a += RingBand(sq2, 0.66f, 0.018f) * 0.85f;
                        a += RingBand(r, 0.44f, 0.015f) * 0.70f;
                        float spoke = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 2f)), 24f) + Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 2f)), 24f);
                        if (r > 0.22f && r < 0.76f) a += spoke * 0.28f;
                    }

                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateDiamondCrestTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = Mathf.Abs((x - half) / half);
                    float v = Mathf.Abs((y - half) / half);
                    float d = u * 1.25f + v * 0.95f;
                    float outer = RingBand(d, 0.78f, 0.055f);
                    float core = Mathf.Clamp01(1f - Mathf.Max(0f, (d - 0.16f) / 0.16f));
                    float a = Mathf.Clamp01(outer + core * 0.9f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static float RingBand(float val, float radius, float width)
        {
            float dist = Mathf.Abs(val - radius) / Mathf.Max(0.0001f, width);
            return Mathf.Exp(-dist * dist * 2.2f);
        }
    }
}
