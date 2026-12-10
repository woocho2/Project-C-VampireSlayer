using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 전투 자유 조준(우클릭 조준 / 좌클릭 히트스캔 사격) 전용 무기 추출과 발사·탄착 이펙트를 처리합니다.
///  - 데이비드(Gun)   : 캐릭터 품에 있는 실제 권총(SkinnedMeshRenderer)을 그대로 추출해 손에 쥠 + 총구 섬광·트레이서·스파크
///  - 테레스(Icicle)  : 팔 색을 물들이는 광원 없이 깔끔하게 조준하고, 사격 시 고속 고드름 결정 + 빙결 파편 연출
/// </summary>
internal static class BattleFreeAimFx
{
    internal static readonly Color GunTracerColor = new Color(1f, 0.86f, 0.45f);
    internal static readonly Color GunFlashColor = new Color(1f, 0.65f, 0.22f);
    internal static readonly Color IceCoreColor = new Color(0.86f, 0.98f, 1f);
    internal static readonly Color IceColor = new Color(0.45f, 0.86f, 1f);

    private static Material s_additiveMat;
    private static Material s_softAdditiveMat;
    private static Material s_icicleMat;
    private static Material s_iceCoreMat;
    private static Mesh s_icicleMesh;

    // ==========================================
    // [1] 데이비드 품 속 실제 권총 추출 (PCA 자동 정렬)
    // ==========================================
    /// <summary>
    /// 데이비드 모델의 품/허리에 달린 권총 SkinnedMeshRenderer를 그대로 구워(BakeMesh)
    /// 손잡이 = 원점, 총구 = +Z, 총 위쪽 = +Y 로 정렬한 독립 권총 오브젝트를 생성합니다.
    /// 기존 UV·노멀·탄젠트·머티리얼(Pirate_Details_Weapon)을 100% 그대로 유지합니다.
    /// </summary>
    internal static GameObject CreatePistolFromBelt(SkinnedMeshRenderer beltPistol, out Transform muzzle)
    {
        muzzle = null;
        if (beltPistol == null || beltPistol.sharedMesh == null) return null;

        var baked = new Mesh { name = "BeltPistolBaked (runtime)" };
        beltPistol.BakeMesh(baked, true);

        Vector3[] verts = baked.vertices;
        if (verts == null || verts.Length < 4)
        {
            Object.Destroy(baked);
            return null;
        }

        // 1. 정점 중심과 주축(PCA: 길이 / 높이 / 두께) 계산
        Vector3 mean = Vector3.zero;
        for (int i = 0; i < verts.Length; i++) mean += verts[i];
        mean /= verts.Length;

        float cxx = 0f, cxy = 0f, cxz = 0f, cyy = 0f, cyz = 0f, czz = 0f;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - mean;
            cxx += d.x * d.x; cxy += d.x * d.y; cxz += d.x * d.z;
            cyy += d.y * d.y; cyz += d.y * d.z; czz += d.z * d.z;
        }
        float invN = 1f / verts.Length;
        ComputePrincipalAxes(cxx * invN, cxy * invN, cxz * invN, cyy * invN, cyz * invN, czz * invN,
            out Vector3 forward, out Vector3 up, out Vector3 right);

        // 2. +Z 방향 판별: 총열 끝쪽은 가늘고, 손잡이/해머 쪽은 수직 폭이 넓음
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        for (int i = 0; i < verts.Length; i++)
        {
            float z = Vector3.Dot(verts[i] - mean, forward);
            if (z < minZ) minZ = z;
            if (z > maxZ) maxZ = z;
        }
        float posMinY = float.PositiveInfinity, posMaxY = float.NegativeInfinity;
        float negMinY = float.PositiveInfinity, negMaxY = float.NegativeInfinity;
        float posThresh = maxZ * 0.25f;
        float negThresh = minZ * 0.25f;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - mean;
            float z = Vector3.Dot(d, forward);
            float y = Vector3.Dot(d, up);
            if (z >= posThresh) { if (y < posMinY) posMinY = y; if (y > posMaxY) posMaxY = y; }
            else if (z <= negThresh) { if (y < negMinY) negMinY = y; if (y > negMaxY) negMaxY = y; }
        }
        float posSpread = posMaxY > posMinY ? posMaxY - posMinY : 0f;
        float negSpread = negMaxY > negMinY ? negMaxY - negMinY : 0f;
        if (posSpread > negSpread)
        {
            forward = -forward;
            float tmp = minZ;
            minZ = -maxZ;
            maxZ = -tmp;
        }

        // 3. +Y(위쪽) 방향 판별: 총열은 위쪽에, 손잡이는 아래쪽으로 내려감
        float length = Mathf.Max(0.001f, maxZ - minZ);
        float frontSumY = 0f, backSumY = 0f;
        int frontCount = 0, backCount = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - mean;
            float z = Vector3.Dot(d, forward);
            float y = Vector3.Dot(d, up);
            if (z > minZ + length * 0.58f) { frontSumY += y; frontCount++; }
            else if (z < minZ + length * 0.35f) { backSumY += y; backCount++; }
        }
        if (frontCount > 0 && backCount > 0 && (frontSumY / frontCount) < (backSumY / backCount))
            up = -up;

        right = Vector3.Cross(up, forward).normalized;
        up = Vector3.Cross(forward, right).normalized;

        // 4. 손잡이 중심(피벗) 계산: 뒤쪽 35% 영역의 평균 지점
        float gripY = 0f, gripZ = 0f;
        int gripCount = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - mean;
            float z = Vector3.Dot(d, forward);
            if (z <= minZ + length * 0.36f)
            {
                gripY += Vector3.Dot(d, up);
                gripZ += z;
                gripCount++;
            }
        }
        Vector3 pivot = gripCount > 0
            ? mean + up * (gripY / gripCount) + forward * (gripZ / gripCount)
            : mean + forward * (minZ + length * 0.22f);

        // 5. 정점·노멀·탄젠트를 표준 권총 좌표계(손잡이=0, 총구=+Z, 위=+Y)로 변환
        float newMaxZ = float.NegativeInfinity;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - pivot;
            Vector3 v = new Vector3(Vector3.Dot(d, right), Vector3.Dot(d, up), Vector3.Dot(d, forward));
            verts[i] = v;
            if (v.z > newMaxZ) newMaxZ = v.z;
        }
        baked.vertices = verts;

        Vector3[] normals = baked.normals;
        if (normals != null && normals.Length == verts.Length)
        {
            for (int i = 0; i < normals.Length; i++)
            {
                Vector3 n = normals[i];
                normals[i] = new Vector3(Vector3.Dot(n, right), Vector3.Dot(n, up), Vector3.Dot(n, forward)).normalized;
            }
            baked.normals = normals;
        }
        else
        {
            baked.RecalculateNormals();
        }

        Vector4[] tangents = baked.tangents;
        if (tangents != null && tangents.Length == verts.Length)
        {
            for (int i = 0; i < tangents.Length; i++)
            {
                Vector3 t = new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                Vector3 nt = new Vector3(Vector3.Dot(t, right), Vector3.Dot(t, up), Vector3.Dot(t, forward)).normalized;
                tangents[i] = new Vector4(nt.x, nt.y, nt.z, tangents[i].w);
            }
            baked.tangents = tangents;
        }
        baked.RecalculateBounds();

        // 총구 위치: 앞끝 3cm 정점들의 평균 X, Y + 끝 Z
        float tipX = 0f, tipY = 0f;
        int tipCount = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            if (verts[i].z >= newMaxZ - 0.03f)
            {
                tipX += verts[i].x;
                tipY += verts[i].y;
                tipCount++;
            }
        }
        Vector3 muzzleLocal = tipCount > 0
            ? new Vector3(tipX / tipCount, tipY / tipCount, newMaxZ + 0.01f)
            : new Vector3(0f, 0.05f, newMaxZ + 0.01f);

        var root = new GameObject("DavidBeltPistolInHand");
        var mf = root.AddComponent<MeshFilter>();
        mf.sharedMesh = baked;
        var mr = root.AddComponent<MeshRenderer>();
        mr.sharedMaterials = beltPistol.sharedMaterials;
        mr.shadowCastingMode = ShadowCastingMode.On;

        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(root.transform, false);
        muzzleGo.transform.localPosition = muzzleLocal;
        muzzleGo.transform.localRotation = Quaternion.identity;
        muzzle = muzzleGo.transform;

        return root;
    }

    // ==========================================
    // [2] 데이비드: 총 히트스캔 사격 연출
    // ==========================================
    internal static void FireGunShot(Vector3 muzzle, Vector3 hitPoint, bool hitEnemy, Vector3 hitNormal)
    {
        EnsureAdditiveMaterials();

        Vector3 delta = hitPoint - muzzle;
        float dist = delta.magnitude;
        Vector3 dir = dist > 0.001f ? delta / dist : Vector3.forward;

        // 1. 총구 섬광 + 십자 플레어 + 충격파 링 + 총구 화약 스파크
        HitSparkFx.MagicRelease(muzzle, GunFlashColor, 0.85f);
        SpawnFlashLight(muzzle, GunFlashColor, 5.4f, 4.4f, 0.08f);
        if (s_additiveMat != null)
        {
            SpawnPulseRing("GunMuzzleRing", muzzle + dir * 0.05f, dir, GunTracerColor, 0.03f, 0.36f, 0.028f, 0.14f);
            SpawnCrossMuzzleFlare(muzzle + dir * 0.04f, dir, GunTracerColor, 0.38f, 0.12f);
        }
        SpawnImpactParticles("GunMuzzleSparks", muzzle, dir, 10,
            Color.white, GunTracerColor, GunFlashColor,
            speedMin: 2.8f, speedMax: 7.2f, sizeMin: 0.04f, sizeMax: 0.10f, lifeMin: 0.08f, lifeMax: 0.18f, gravity: 0.45f);

        // 2. 고속 총알 광휘 + 순백 코어 + 나선 탄도 와류
        if (s_softAdditiveMat != null)
            SpawnTracer(muzzle, hitPoint, GunFlashColor, 0.068f, 0.13f, soft: true);
        if (s_additiveMat != null)
        {
            SpawnTracer(muzzle, hitPoint, Color.white, 0.018f, 0.09f);
            SpawnHelixTracer(muzzle, hitPoint, GunTracerColor, 0.014f, 0.12f, maxRadius: 0.045f);
        }

        // 3. 탄착 충격 + 도탄 불꽃 스파크 (+ 적 명중 시 공간 왜곡)
        Vector3 impactPos = hitPoint + hitNormal * 0.04f;
        Vector3 baseDir = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : -dir;
        if (hitEnemy)
        {
            HitSparkFx.MagicImpact(impactPos, GunTracerColor, 1.05f, spell: true);
            SpawnFlashLight(impactPos, GunFlashColor, 4.4f, 3.6f, 0.11f);
            DistortionWave.Play(impactPos, DistortionWave.Facing.Camera,
                maxRadius: 1.25f, duration: 0.20f, strength: 0.036f, ringWidth: 0.08f, tint: GunFlashColor);
            if (s_additiveMat != null)
                SpawnPulseRing("GunImpactRing", impactPos, baseDir, GunTracerColor, 0.07f, 0.85f, 0.032f, 0.18f);
            SpawnImpactParticles("GunHitSparks", impactPos, baseDir, 22,
                Color.white, GunTracerColor, GunFlashColor,
                speedMin: 2.6f, speedMax: 7.8f, sizeMin: 0.05f, sizeMax: 0.14f, lifeMin: 0.12f, lifeMax: 0.28f, gravity: 0.9f);
        }
        else
        {
            HitSparkFx.MagicImpact(impactPos, new Color(0.95f, 0.85f, 0.65f), 0.52f, spell: false);
            SpawnImpactParticles("GunRicochetSparks", impactPos, baseDir, 10,
                Color.white, GunTracerColor, GunFlashColor,
                speedMin: 1.8f, speedMax: 4.5f, sizeMin: 0.04f, sizeMax: 0.09f, lifeMin: 0.10f, lifeMax: 0.22f, gravity: 1.1f);
        }
    }

    // ==========================================
    // [3] 테레스: 고드름 히트스캔 사격 연출 (팔을 물들이는 광원 제거)
    // ==========================================
    internal static void FireIcicleShot(Vector3 origin, Vector3 hitPoint, bool hitEnemy, Vector3 hitNormal)
    {
        EnsureAdditiveMaterials();
        EnsureIcicleMaterial();

        // 1. 손끝 서리 방출 + 포구 프로스트 링 (팔을 물들이는 광원 제거)
        HitSparkFx.MagicRelease(origin, IceColor, 0.58f);

        Vector3 delta = hitPoint - origin;
        float dist = delta.magnitude;
        Vector3 dir = dist > 0.001f ? delta / dist : Vector3.forward;
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

        if (s_additiveMat != null)
            SpawnPulseRing("MuzzleFrostRing", origin, dir, IceCoreColor, 0.04f, 0.25f, 0.022f, 0.16f);

        // 2. 고속 서리 오라 + 중앙 플라즈마 코어 + 나선 서리 리본 트레이서
        if (s_softAdditiveMat != null)
            SpawnTracer(origin, hitPoint, IceColor, 0.088f, 0.21f, soft: true);
        if (s_additiveMat != null)
        {
            SpawnTracer(origin, hitPoint, IceCoreColor, 0.022f, 0.14f);
            SpawnHelixTracer(origin, hitPoint, IceCoreColor, 0.022f, 0.19f);
        }

        // 3. 비행하는 다면체 얼음 창 (발광 코어 + 증기 트레일)
        var dart = CreateIcicleObject("IcicleDart", null, new Vector3(0.095f, 0.095f, 0.58f));
        dart.transform.SetPositionAndRotation(origin, rot);

        if (s_iceCoreMat != null)
        {
            var innerCore = CreateIcicleObject("IcicleDartCore", dart.transform, Vector3.one * 0.64f, s_iceCoreMat);
            innerCore.transform.localPosition = Vector3.zero;
            innerCore.transform.localRotation = Quaternion.identity;
        }

        TrailRenderer dartTrail = null;
        if (s_softAdditiveMat != null)
        {
            var trailGo = new GameObject("IcicleVaporTrail");
            trailGo.transform.SetParent(dart.transform, false);
            dartTrail = trailGo.AddComponent<TrailRenderer>();
            dartTrail.sharedMaterial = s_softAdditiveMat;
            dartTrail.shadowCastingMode = ShadowCastingMode.Off;
            dartTrail.receiveShadows = false;
            dartTrail.time = 0.16f;
            dartTrail.minVertexDistance = 0.02f;
            dartTrail.startWidth = 0.09f;
            dartTrail.endWidth = 0.005f;
            Color tcStart = IceColor; tcStart.a = 0.72f;
            Color tcEnd = IceColor; tcEnd.a = 0f;
            dartTrail.startColor = tcStart;
            dartTrail.endColor = tcEnd;
        }

        float flyTime = Mathf.Clamp(dist / 78f, 0.045f, 0.09f);
        Vector3 impactPos = hitPoint + hitNormal * 0.05f;

        dart.transform.DOMove(hitPoint, flyTime)
            .SetEase(Ease.Linear)
            .SetLink(dart)
            .OnComplete(() =>
            {
                if (dartTrail != null)
                {
                    dartTrail.emitting = false;
                    dartTrail.transform.SetParent(null, true);
                    Object.Destroy(dartTrail.gameObject, dartTrail.time);
                }
                if (dart != null) Object.Destroy(dart);
                SpawnIceShatter(impactPos, hitNormal, hitEnemy);
            });
    }

    private static void SpawnIceShatter(Vector3 point, Vector3 normal, bool hitEnemy)
    {
        float scale = hitEnemy ? 1.08f : 0.56f;
        HitSparkFx.MagicImpact(point, IceColor, scale, spell: hitEnemy);

        Vector3 baseDir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
        if (hitEnemy)
        {
            SpawnFlashLight(point, IceColor, 3.8f, 3.8f, 0.15f);
            DistortionWave.Play(point, DistortionWave.Facing.Camera,
                maxRadius: 1.45f, duration: 0.24f, strength: 0.042f, ringWidth: 0.08f,
                tint: new Color(0.55f, 0.90f, 1f, 0.25f));
            if (s_additiveMat != null)
                SpawnPulseRing("ImpactFrostRing", point, baseDir, IceCoreColor, 0.09f, 1.05f, 0.036f, 0.23f);
        }

        SpawnImpactParticles("IceShatterMist", point, baseDir, hitEnemy ? 22 : 10,
            IceCoreColor, IceColor, new Color(0.25f, 0.65f, 0.95f),
            speedMin: 1.4f, speedMax: hitEnemy ? 5.2f : 2.8f,
            sizeMin: 0.08f, sizeMax: hitEnemy ? 0.24f : 0.14f,
            lifeMin: 0.18f, lifeMax: hitEnemy ? 0.42f : 0.28f,
            gravity: 0.25f);

        int shardCount = hitEnemy ? 13 : 6;
        for (int i = 0; i < shardCount; i++)
        {
            bool glowing = hitEnemy && i % 3 == 0 && s_iceCoreMat != null;
            var shard = CreateIcicleObject("IceShard", null,
                new Vector3(Random.Range(0.022f, 0.044f), Random.Range(0.022f, 0.044f), Random.Range(0.09f, 0.22f)),
                glowing ? s_iceCoreMat : null);
            shard.transform.position = point;
            Vector3 dir = (baseDir + Random.insideUnitSphere * 1.05f).normalized;
            shard.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            float life = Random.Range(0.20f, 0.38f);
            float travel = Random.Range(0.50f, hitEnemy ? 1.55f : 0.85f);
            Vector3 endPos = point + dir * travel + Vector3.down * 0.28f;

            var seq = DOTween.Sequence().SetLink(shard);
            seq.Join(shard.transform.DOMove(endPos, life).SetEase(Ease.OutQuad));
            seq.Join(shard.transform.DOScale(Vector3.zero, life).SetEase(Ease.InQuad));
            seq.Join(shard.transform.DORotate(Random.insideUnitSphere * 420f, life, RotateMode.LocalAxisAdd));
            Object.Destroy(shard, life + 0.05f);
        }
    }

    private static void SpawnPulseRing(string name, Vector3 center, Vector3 normal, Color color,
        float startRadius, float endRadius, float width, float duration)
    {
        var go = new GameObject(name);
        go.transform.position = center;
        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.forward;
        go.transform.rotation = Quaternion.LookRotation(n, Vector3.up);

        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = s_additiveMat;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.useWorldSpace = false;
        line.loop = true;
        line.startWidth = width;
        line.endWidth = width;
        const int segs = 28;
        line.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float a = i * Mathf.PI * 2f / segs;
            line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }

        DOVirtual.Float(0f, 1f, duration, p =>
        {
            if (line == null) return;
            go.transform.localScale = Vector3.one * Mathf.Lerp(startRadius, endRadius, p);
            float w = width * (1f - p * 0.7f);
            line.startWidth = w;
            line.endWidth = w;
            Color c = color;
            c.a = (1f - p) * 0.88f;
            line.startColor = line.endColor = c;
        }).SetEase(Ease.OutQuad).SetLink(go);
        Object.Destroy(go, duration + 0.03f);
    }

    private static void SpawnCrossMuzzleFlare(Vector3 center, Vector3 forward, Color color, float armLength, float duration)
    {
        Quaternion rot = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.AngleAxis(Random.Range(-18f, 18f), Vector3.forward);
        Vector3 right = rot * Vector3.right;
        Vector3 up = rot * Vector3.up;
        SpawnTracer(center - right * armLength, center + right * armLength, Color.white, 0.042f, duration);
        SpawnTracer(center - up * (armLength * 0.85f), center + up * (armLength * 0.85f), color, 0.032f, duration);
        SpawnTracer(center, center + forward * (armLength * 1.4f), Color.white, 0.048f, duration * 0.85f);
    }

    private static void SpawnHelixTracer(Vector3 start, Vector3 end, Color color, float width, float duration, float maxRadius = 0.085f)
    {
        Vector3 delta = end - start;
        float dist = delta.magnitude;
        if (dist < 0.25f) return;

        Vector3 fwd = delta / dist;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(fwd, right).normalized;

        var go = new GameObject("ShotHelixTracer");
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = s_additiveMat;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startWidth = width * 0.45f;
        line.endWidth = width;

        const int segs = 22;
        float turns = Mathf.Clamp(dist * 0.45f, 1.5f, 4.5f);
        line.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float t = i / (float)(segs - 1);
            float envelope = Mathf.Sin(t * Mathf.PI);
            float radius = maxRadius * envelope;
            float angle = t * Mathf.PI * 2f * turns;
            Vector3 p = Vector3.Lerp(start, end, t) + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius;
            line.SetPosition(i, p);
        }

        Color cStart = color;
        Color cEnd = color;
        DOVirtual.Float(1f, 0f, duration, a =>
        {
            if (line == null) return;
            cStart.a = a * 0.45f;
            cEnd.a = a * 0.9f;
            line.startColor = cStart;
            line.endColor = cEnd;
        }).SetEase(Ease.OutQuad).SetLink(go);
        Object.Destroy(go, duration + 0.02f);
    }

    private static void SpawnImpactParticles(string name, Vector3 center, Vector3 normal, int count,
        Color coreColor, Color midColor, Color fadeColor,
        float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax, float gravity)
    {
        if (s_softAdditiveMat == null) return;
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = center;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = lifeMax + 0.08f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, midColor);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count + 2;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.enabled = false;
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Hemisphere;
        sh.radius = 0.12f;
        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        go.transform.rotation = Quaternion.LookRotation(n, Vector3.up);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(midColor, 0.45f), new GradientColorKey(fadeColor, 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.65f, 0.35f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = s_softAdditiveMat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.035f;
        pr.lengthScale = 2.0f;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        ps.Emit(count);
    }

    // ==========================================
    // [4] 내부 유틸 (트레이서, 고드름 메시, 3x3 PCA)
    // ==========================================
    private static void SpawnTracer(Vector3 start, Vector3 end, Color color, float width, float duration, bool soft = false)
    {
        var go = new GameObject("HitscanTracer");
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = soft && s_softAdditiveMat != null ? s_softAdditiveMat : s_additiveMat;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = 2;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        line.startWidth = width * 0.7f;
        line.endWidth = width;

        Color cStart = color;
        Color cEnd = color;
        DOVirtual.Float(1f, 0f, duration, a =>
        {
            cStart.a = a * 0.65f;
            cEnd.a = a;
            line.startColor = cStart;
            line.endColor = cEnd;
            line.startWidth = width * 0.7f * a;
            line.endWidth = width * a;
        }).SetEase(Ease.OutQuad).SetLink(go);

        Object.Destroy(go, duration + 0.03f);
    }

    private static void SpawnFlashLight(Vector3 pos, Color color, float intensity, float range, float duration)
    {
        var go = new GameObject("FreeAimFlashLight");
        go.transform.position = pos;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;

        DOVirtual.Float(intensity, 0f, duration, v => light.intensity = v)
            .SetEase(Ease.OutQuad).SetLink(go);
        Object.Destroy(go, duration + 0.03f);
    }

    private static GameObject CreateIcicleObject(string name, Transform parent, Vector3 scale, Material overrideMat = null)
    {
        EnsureIcicleMesh();
        EnsureIcicleMaterial();
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localScale = scale;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = s_icicleMesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = overrideMat != null ? overrideMat : s_icicleMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    private static void EnsureIcicleMesh()
    {
        if (s_icicleMesh != null) return;

        // 8각 다면체 3단 결정 창: 뾰족한 선단 + 상단 깎인 어깨 + 중허리 결정 + 테이퍼 꼬리
        const int sides = 8;
        Vector3 tip = new Vector3(0f, 0f, 0.72f);
        Vector3 tail = new Vector3(0f, 0f, -0.44f);
        var shoulder = new Vector3[sides];
        var waist = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float radA = i * Mathf.PI * 2f / sides;
            float radB = (i + 0.5f) * Mathf.PI * 2f / sides;
            float rShoulder = (i % 2 == 0) ? 0.35f : 0.28f;
            float rWaist = (i % 2 == 0) ? 0.50f : 0.41f;
            shoulder[i] = new Vector3(Mathf.Cos(radB) * rShoulder, Mathf.Sin(radB) * rShoulder, 0.30f);
            waist[i] = new Vector3(Mathf.Cos(radA) * rWaist, Mathf.Sin(radA) * rWaist, -0.02f);
        }

        // 면당 4개 삼각형 × 8각 = 32삼각형 (플랫 셰이딩으로 크리스탈 각면 반사 강조)
        var flatVerts = new Vector3[sides * 12];
        var tris = new int[sides * 12];
        int vi = 0;

        void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            flatVerts[vi] = a;
            flatVerts[vi + 1] = b;
            flatVerts[vi + 2] = c;
            tris[vi] = vi;
            tris[vi + 1] = vi + 1;
            tris[vi + 2] = vi + 2;
            vi += 3;
        }

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            AddTri(tip, shoulder[next], shoulder[i]);
            AddTri(shoulder[i], shoulder[next], waist[next]);
            AddTri(shoulder[i], waist[next], waist[i]);
            AddTri(tail, waist[i], waist[next]);
        }

        s_icicleMesh = new Mesh { name = "ProceduralIcicleMesh" };
        s_icicleMesh.vertices = flatVerts;
        s_icicleMesh.triangles = tris;
        s_icicleMesh.RecalculateNormals();
        s_icicleMesh.RecalculateBounds();
    }

    private static void EnsureAdditiveMaterials()
    {
        if (s_additiveMat != null) return;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported) return;

        s_additiveMat = new Material(shader) { name = "FreeAim Additive (runtime)" };
        s_additiveMat.SetFloat("_Intensity", 2.0f);

        s_softAdditiveMat = new Material(s_additiveMat)
        {
            name = "FreeAim Soft Additive (runtime)",
            mainTexture = FxTextures.Flare(64)
        };
        s_softAdditiveMat.SetFloat("_Intensity", 2.4f);
    }

    private static void EnsureIcicleMaterial()
    {
        if (s_icicleMat != null) return;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        s_icicleMat = new Material(lit) { name = "FreeAim Icicle" };
        Color baseColor = new Color(0.76f, 0.96f, 1f);
        if (s_icicleMat.HasProperty("_BaseColor")) s_icicleMat.SetColor("_BaseColor", baseColor);
        if (s_icicleMat.HasProperty("_Color")) s_icicleMat.SetColor("_Color", baseColor);
        if (s_icicleMat.HasProperty("_Metallic")) s_icicleMat.SetFloat("_Metallic", 0.16f);
        if (s_icicleMat.HasProperty("_Smoothness")) s_icicleMat.SetFloat("_Smoothness", 0.96f);
        if (s_icicleMat.HasProperty("_EmissionColor"))
        {
            s_icicleMat.EnableKeyword("_EMISSION");
            s_icicleMat.SetColor("_EmissionColor", new Color(0.28f, 0.72f, 1f) * 1.35f);
        }

        Shader add = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (add != null && add.isSupported)
        {
            s_iceCoreMat = new Material(add) { name = "FreeAim Icicle Core (runtime)" };
            s_iceCoreMat.SetColor("_Color", IceCoreColor);
            s_iceCoreMat.SetFloat("_Intensity", 2.2f);
        }
    }

    /// <summary>3x3 대칭 공분산 행렬의 고유벡터 3개(분산 내림차순)를 야코비 회전으로 계산합니다.</summary>
    private static void ComputePrincipalAxes(float a00, float a01, float a02, float a11, float a12, float a22,
        out Vector3 major, out Vector3 medium, out Vector3 minor)
    {
        float[,] a = { { a00, a01, a02 }, { a01, a11, a12 }, { a02, a12, a22 } };
        float[,] v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

        for (int iter = 0; iter < 12; iter++)
        {
            int p = 0, q = 1;
            float maxOff = Mathf.Abs(a[0, 1]);
            if (Mathf.Abs(a[0, 2]) > maxOff) { maxOff = Mathf.Abs(a[0, 2]); p = 0; q = 2; }
            if (Mathf.Abs(a[1, 2]) > maxOff) { maxOff = Mathf.Abs(a[1, 2]); p = 1; q = 2; }
            if (maxOff < 1e-8f) break;

            float diff = a[q, q] - a[p, p];
            float t;
            if (Mathf.Abs(a[p, q]) < Mathf.Abs(diff) * 1e-30f) t = a[p, q] / diff;
            else
            {
                float phi = diff / (2f * a[p, q]);
                t = 1f / (Mathf.Abs(phi) + Mathf.Sqrt(phi * phi + 1f));
                if (phi < 0f) t = -t;
            }
            float c = 1f / Mathf.Sqrt(1f + t * t);
            float s = t * c;
            float tau = s / (1f + c);
            float h = t * a[p, q];
            a[p, p] -= h;
            a[q, q] += h;
            a[p, q] = a[q, p] = 0f;

            for (int r = 0; r < 3; r++)
            {
                if (r != p && r != q)
                {
                    float arp = a[r, p];
                    float arq = a[r, q];
                    a[r, p] = a[p, r] = arp - s * (arq + tau * arp);
                    a[r, q] = a[q, r] = arq + s * (arp - tau * arq);
                }
                float vrp = v[r, p];
                float vrq = v[r, q];
                v[r, p] = vrp - s * (vrq + tau * vrp);
                v[r, q] = vrq + s * (vrp - tau * vrq);
            }
        }

        int[] order = { 0, 1, 2 };
        float[] evals = { a[0, 0], a[1, 1], a[2, 2] };
        if (evals[order[0]] < evals[order[1]]) (order[0], order[1]) = (order[1], order[0]);
        if (evals[order[1]] < evals[order[2]]) (order[1], order[2]) = (order[2], order[1]);
        if (evals[order[0]] < evals[order[1]]) (order[0], order[1]) = (order[1], order[0]);

        major = new Vector3(v[0, order[0]], v[1, order[0]], v[2, order[0]]).normalized;
        medium = new Vector3(v[0, order[1]], v[1, order[1]], v[2, order[1]]).normalized;
        minor = new Vector3(v[0, order[2]], v[1, order[2]], v[2, order[2]]).normalized;
    }
}
