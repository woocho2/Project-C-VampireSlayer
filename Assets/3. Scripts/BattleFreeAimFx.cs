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

        // 1. 총구 섬광 + 짧은 순간 포인트 라이트
        HitSparkFx.MagicRelease(muzzle, GunFlashColor, 0.65f);
        SpawnFlashLight(muzzle, GunFlashColor, 4.2f, 3.6f, 0.07f);

        // 2. 고속 총알 트레이서 선
        if (s_additiveMat != null)
        {
            SpawnTracer(muzzle, hitPoint, GunTracerColor, 0.036f, 0.09f);
            SpawnTracer(muzzle, hitPoint, Color.white, 0.012f, 0.06f);
        }

        // 3. 탄착점 스파크
        Vector3 impactPos = hitPoint + hitNormal * 0.04f;
        if (hitEnemy)
        {
            HitSparkFx.MagicImpact(impactPos, GunTracerColor, 0.78f, spell: false);
            SpawnFlashLight(impactPos, GunFlashColor, 3.5f, 3.0f, 0.09f);
        }
        else
        {
            HitSparkFx.MagicImpact(impactPos, new Color(0.95f, 0.85f, 0.65f), 0.4f, spell: false);
        }
    }

    // ==========================================
    // [3] 테레스: 고드름 히트스캔 사격 연출 (팔을 물들이는 광원 제거)
    // ==========================================
    internal static void FireIcicleShot(Vector3 origin, Vector3 hitPoint, bool hitEnemy, Vector3 hitNormal)
    {
        EnsureAdditiveMaterials();
        EnsureIcicleMaterial();

        // 1. 손끝 서리 방출 (포인트 라이트 없이 깔끔한 파티클만)
        HitSparkFx.MagicRelease(origin, IceColor, 0.45f);

        Vector3 delta = hitPoint - origin;
        float dist = delta.magnitude;
        Quaternion rot = dist > 0.001f ? Quaternion.LookRotation(delta / dist, Vector3.up) : Quaternion.identity;

        // 2. 고속 서리 궤적 + 날아가는 고드름 결정
        if (s_softAdditiveMat != null)
            SpawnTracer(origin, hitPoint, IceColor, 0.055f, 0.16f, soft: true);
        if (s_additiveMat != null)
            SpawnTracer(origin, hitPoint, IceCoreColor, 0.018f, 0.11f);

        var dart = CreateIcicleObject("IcicleDart", null, new Vector3(0.075f, 0.075f, 0.46f));
        dart.transform.SetPositionAndRotation(origin, rot);
        float flyTime = Mathf.Clamp(dist / 95f, 0.035f, 0.075f);
        Vector3 impactPos = hitPoint + hitNormal * 0.05f;

        dart.transform.DOMove(hitPoint, flyTime)
            .SetEase(Ease.Linear)
            .SetLink(dart)
            .OnComplete(() =>
            {
                if (dart != null) Object.Destroy(dart);
                SpawnIceShatter(impactPos, hitNormal, hitEnemy);
            });
    }

    private static void SpawnIceShatter(Vector3 point, Vector3 normal, bool hitEnemy)
    {
        float scale = hitEnemy ? 0.88f : 0.48f;
        HitSparkFx.MagicImpact(point, IceColor, scale, spell: hitEnemy);
        if (hitEnemy) SpawnFlashLight(point, IceColor, 3.2f, 3.2f, 0.12f);

        int shardCount = hitEnemy ? 7 : 4;
        Vector3 baseDir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
        for (int i = 0; i < shardCount; i++)
        {
            var shard = CreateIcicleObject("IceShard", null,
                new Vector3(Random.Range(0.02f, 0.038f), Random.Range(0.02f, 0.038f), Random.Range(0.08f, 0.18f)));
            shard.transform.position = point;
            Vector3 dir = (baseDir + Random.insideUnitSphere * 0.95f).normalized;
            shard.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            float life = Random.Range(0.18f, 0.34f);
            float travel = Random.Range(0.45f, hitEnemy ? 1.3f : 0.8f);
            Vector3 endPos = point + dir * travel + Vector3.down * 0.25f;

            var seq = DOTween.Sequence().SetLink(shard);
            seq.Join(shard.transform.DOMove(endPos, life).SetEase(Ease.OutQuad));
            seq.Join(shard.transform.DOScale(Vector3.zero, life).SetEase(Ease.InQuad));
            seq.Join(shard.transform.DORotate(Random.insideUnitSphere * 360f, life, RotateMode.LocalAxisAdd));
            Object.Destroy(shard, life + 0.05f);
        }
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

    private static GameObject CreateIcicleObject(string name, Transform parent, Vector3 scale)
    {
        EnsureIcicleMesh();
        EnsureIcicleMaterial();
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localScale = scale;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = s_icicleMesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = s_icicleMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    private static void EnsureIcicleMesh()
    {
        if (s_icicleMesh != null) return;

        const int sides = 6;
        var verts = new Vector3[sides + 2];
        verts[0] = new Vector3(0f, 0f, 0.65f);
        verts[sides + 1] = new Vector3(0f, 0f, -0.35f);
        for (int i = 0; i < sides; i++)
        {
            float rad = i * Mathf.PI * 2f / sides;
            verts[i + 1] = new Vector3(Mathf.Cos(rad) * 0.5f, Mathf.Sin(rad) * 0.5f, -0.05f);
        }

        var flatVerts = new Vector3[sides * 6];
        var tris = new int[sides * 6];
        int vi = 0;
        for (int i = 0; i < sides; i++)
        {
            int cur = i + 1;
            int next = (i + 1) % sides + 1;

            flatVerts[vi] = verts[0];
            flatVerts[vi + 1] = verts[next];
            flatVerts[vi + 2] = verts[cur];
            tris[vi] = vi; tris[vi + 1] = vi + 1; tris[vi + 2] = vi + 2;
            vi += 3;

            flatVerts[vi] = verts[sides + 1];
            flatVerts[vi + 1] = verts[cur];
            flatVerts[vi + 2] = verts[next];
            tris[vi] = vi; tris[vi + 1] = vi + 1; tris[vi + 2] = vi + 2;
            vi += 3;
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
        Color baseColor = new Color(0.72f, 0.94f, 1f);
        if (s_icicleMat.HasProperty("_BaseColor")) s_icicleMat.SetColor("_BaseColor", baseColor);
        if (s_icicleMat.HasProperty("_Color")) s_icicleMat.SetColor("_Color", baseColor);
        if (s_icicleMat.HasProperty("_Metallic")) s_icicleMat.SetFloat("_Metallic", 0.1f);
        if (s_icicleMat.HasProperty("_Smoothness")) s_icicleMat.SetFloat("_Smoothness", 0.92f);
        if (s_icicleMat.HasProperty("_EmissionColor"))
        {
            s_icicleMat.EnableKeyword("_EMISSION");
            s_icicleMat.SetColor("_EmissionColor", new Color(0.25f, 0.65f, 0.95f) * 1.15f);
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
