using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

internal static class BattleMagicFx
{
    internal static readonly Color FireColor = new Color(1f, 0.35f, 0.09f);
    internal static readonly Color LightningColor = new Color(0.48f, 0.76f, 1f);

    private static Material additiveMaterial;
    private static Material softAdditiveMaterial;

    internal static void Charge(Vector3 origin, Transform hand, Transform target, BattleSkillDelivery delivery, float duration)
    {
        bool lightning = delivery == BattleSkillDelivery.Lightning;
        HitSparkFx.MagicCharge(origin, hand, lightning ? LightningColor : FireColor, duration);
        if (lightning)
            GroundRing(target.position, "Lightning Warning", LightningColor, 0.9f, 0.36f, 0.58f, duration);
    }

    internal static IEnumerator Fly(Vector3 origin, Transform target, GameObject fireball)
    {
        const float flightSpeed = 17f;
        bool isFireball = fireball != null;
        Color color = isFireball ? new Color(1f, 0.48f, 0.16f) : Color.white;
        Vector3 direction = ImpactPoint(target) - origin;
        Quaternion facing = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
        GameObject effect;
        TrailRenderer trail;
        if (isFireball)
        {
            HitSparkFx.MagicRelease(origin, color, 1.1f);
            effect = Object.Instantiate(fireball, origin, facing);
            var core = HitSparkFx.CreateEnergyBall(origin, color, 0.76f);
            if (core != null) core.transform.SetParent(effect.transform, true);
            trail = AddTrail(effect.transform, color, true);
            Object.Destroy(effect, 2f);
        }
        else effect = LaunchEnergyBall(origin, out trail);

        float duration = Mathf.Clamp(direction.magnitude / flightSpeed, 0.12f, 0.7f);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            if (target == null) break;
            if (effect != null)
                effect.transform.position = Vector3.Lerp(origin, ImpactPoint(target), elapsed / duration);
            yield return null;
        }

        if (effect != null && target != null) effect.transform.position = ImpactPoint(target);
        FinishProjectile(effect, trail);
    }

    internal static GameObject LaunchEnergyBall(Vector3 origin, out TrailRenderer trail)
    {
        HitSparkFx.MagicRelease(origin, Color.white, 0.58f);
        GameObject effect = HitSparkFx.CreateEnergyBall(origin, Color.white, 0.36f);
        trail = effect != null ? AddTrail(effect.transform, Color.white, false) : null;
        if (effect != null) Object.Destroy(effect, 2f);
        return effect;
    }

    internal static void FinishProjectile(GameObject effect, TrailRenderer trail)
    {
        if (trail != null)
        {
            trail.emitting = false;
            trail.transform.SetParent(null, true);
            Object.Destroy(trail.gameObject, trail.time);
        }
        if (effect != null) Object.Destroy(effect);
    }

    internal static Vector3 ImpactPoint(Transform target) => target.position + Vector3.up * 1.1f;

    internal static void FireImpact(Transform target) =>
        GroundRing(target.position, "Fire Shockwave", FireColor, 0.28f, 1.35f, 0.7f, 0.48f);

    internal static void BurnPulse(Transform target)
    {
        HitSparkFx.MagicImpact(ImpactPoint(target), FireColor, 1.05f, spell: true);
        GroundRing(target.position, "Burn Pulse", FireColor, 0.38f, 0.78f, 0.45f, 0.38f);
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
        var noise = new System.Random();
        var flash = effect.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.shadows = LightShadows.None;
        flash.color = LightningColor;
        flash.range = 3.8f;
        Tween flashFade = null;

        StrikePulse(1f, 6);
        var sequence = DOTween.Sequence().SetLink(effect);
        sequence.InsertCallback(0.075f, () => StrikePulse(0.79f, 5));
        sequence.InsertCallback(0.16f, () => StrikePulse(0.62f, 4));
        sequence.InsertCallback(0.24f, () => Crawl(0.95f));
        sequence.InsertCallback(0.32f, () => Crawl(0.72f));
        sequence.InsertCallback(0.42f, () => Crawl(0.48f));
        sequence.InsertCallback(0.53f, () => Crawl(0.32f));
        GroundRing(target.position, "Lightning Shockwave", LightningColor, 0.32f, 1.6f, 0.36f, 0.43f);
        Object.Destroy(effect, 0.68f);

        void StrikePulse(float strength, int forkCount)
        {
            if (target == null) return;
            Vector3 point = ImpactPoint(target);
            Vector3 sky = point + Vector3.up * 6.3f + lateral * Signed(noise) * 1.1f;
            Vector3[] path = JaggedPath(sky, point, lateral, 22, 0.67f, noise);
            AddBolt(effect.transform, path, 0.49f * strength, LightningColor, 0.68f, 0.12f, soft: true);
            AddBolt(effect.transform, path, 0.092f * strength, Color.white, 1f, 0.10f);
            for (int i = 0; i < forkCount; i++)
            {
                Vector3 fork = path[3 + i * 2 + noise.Next(2)];
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 endpoint = fork + lateral * side * (0.7f + (float)noise.NextDouble() * 1.35f)
                    - Vector3.up * (0.45f + (float)noise.NextDouble() * 1.15f);
                Vector3[] branch = JaggedPath(fork, endpoint, lateral, 8, 0.28f, noise);
                AddBolt(effect.transform, branch, 0.047f * strength,
                    i < 2 ? Color.white : LightningColor, 0.92f, 0.115f);
                if (i < 3)
                {
                    Vector3 twigEnd = branch[4] + (endpoint - fork) * 0.32f + Vector3.up * Signed(noise) * 0.58f;
                    AddBolt(effect.transform, JaggedPath(branch[4], twigEnd, lateral, 5, 0.18f, noise),
                        0.032f, LightningColor, strength, 0.10f);
                }
            }
            flashFade?.Kill();
            flash.intensity = 7f * strength;
            flashFade = DOVirtual.Float(flash.intensity, 0f, 0.14f, value => flash.intensity = value)
                .SetEase(Ease.OutQuad).SetLink(effect);
            HitSparkFx.LightningDischarge(point, LightningColor, strength);
            Crawl(strength);
        }

        void Crawl(float strength)
        {
            if (target == null) return;
            Vector3 center = ImpactPoint(target);
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 start = center + lateral * Signed(noise) * 0.34f + Vector3.up * Signed(noise) * 0.52f;
                Vector3 end = center + lateral * side * (0.58f + (float)noise.NextDouble() * 0.62f)
                    + Vector3.up * Signed(noise) * 0.89f;
                AddBolt(effect.transform, JaggedPath(start, end, lateral, 7, 0.25f, noise),
                    0.046f, i == 0 ? Color.white : LightningColor, strength, 0.115f);
            }
        }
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

    private static TrailRenderer AddTrail(Transform parent, Color color, bool flame)
    {
        if (!EnsureAdditiveMaterial()) return null;
        var trail = new GameObject("Magic Trail").AddComponent<TrailRenderer>();
        trail.transform.SetParent(parent, false);
        trail.sharedMaterial = softAdditiveMaterial;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.time = flame ? 0.17f : 0.14f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = flame ? 0.26f : 0.11f;
        trail.endWidth = 0.01f;
        color.a = flame ? 0.65f : 0.55f;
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
        return true;
    }
}