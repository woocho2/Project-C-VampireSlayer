using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 테레스의 마법 방어막(패링 가드 및 튕겨내기) 고퀄리티 연출.
/// - 외곽: 고해상도 곡면(18×64) 육각 벌집 에너지 돔 + Fresnel 외곽광 (ProjectC/MagicBarrier)
/// - 내측: 양방향으로 회전하는 이중 아케인 마법진(육망성·룬 눈금) + 마력 스파크 파티클
/// - 패링 성공 시: 방어막 중심에서 충격 파동(_ImpactWave) + 섬광(_Flash) + 공간 굴절 + 아케인 불꽃 방출
/// </summary>
internal static class MagicBarrierFx
{
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int ShieldTimeId = Shader.PropertyToID("_ShieldTime");
    private static readonly int FlashId = Shader.PropertyToID("_Flash");
    private static readonly int ImpactWaveId = Shader.PropertyToID("_ImpactWave");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int LayerModeId = Shader.PropertyToID("_LayerMode");

    private static readonly Color GuardMain = new Color(0.24f, 0.72f, 1f, 1f);
    private static readonly Color GuardCore = new Color(0.75f, 0.96f, 1f, 1f);
    private static readonly Color DeflectMain = new Color(0.38f, 0.86f, 1f, 1f);
    private static readonly Color DeflectCore = new Color(0.95f, 1f, 1f, 1f);

    private static Shader s_barrierShader;
    private static Mesh s_domeMesh;
    private static Mesh s_discMesh;
    private static Material s_domeMat;
    private static Material s_sigilMat;
    private static Material s_sparkMat;
    private static Texture2D s_softGlowTex;

    internal sealed class BarrierInstance : MonoBehaviour
    {
        internal Renderer domeRenderer;
        internal Renderer sigilRenderer;
        internal MaterialPropertyBlock domeBlock;
        internal MaterialPropertyBlock sigilBlock;
        internal float fade = 1f;
        internal float flash;
        internal float impactWave;
        internal bool isDeflect;
        internal float baseIntensity;

        private void LateUpdate()
        {
            ApplyProperties(domeRenderer, domeBlock, isDeflect ? DeflectMain : GuardMain, isDeflect ? DeflectCore : GuardCore);
            ApplyProperties(sigilRenderer, sigilBlock, isDeflect ? DeflectMain : GuardMain, isDeflect ? DeflectCore : GuardCore);
        }

        private void ApplyProperties(Renderer r, MaterialPropertyBlock block, Color mainCol, Color coreCol)
        {
            if (r == null || block == null) return;
            r.GetPropertyBlock(block);
            block.SetColor(MainColorId, mainCol);
            block.SetColor(CoreColorId, coreCol);
            block.SetFloat(FadeId, fade);
            block.SetFloat(FlashId, flash);
            block.SetFloat(ImpactWaveId, impactWave);
            block.SetFloat(ShieldTimeId, Time.unscaledTime);
            block.SetFloat(IntensityId, baseIntensity);
            r.SetPropertyBlock(block);
        }
    }

    internal static BarrierInstance Spawn(Vector3 position, Vector3 forward, bool bright)
    {
        if (!EnsureAssets()) return null;

        var root = new GameObject("ParryMagicBarrier");
        root.transform.position = position;
        if (forward.sqrMagnitude > 0.0001f)
            root.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

        var inst = root.AddComponent<BarrierInstance>();
        inst.isDeflect = bright;
        inst.fade = bright ? 1f : 0.72f;
        inst.flash = bright ? 1f : 0f;
        inst.impactWave = 0f;
        inst.baseIntensity = bright ? 2.6f : 1.75f;

        // 1) 외곽 입체 곡면 육각 돔
        float domeSize = bright ? 0.50f : 0.38f;
        var domeGo = new GameObject("HexDome");
        domeGo.transform.SetParent(root.transform, false);
        domeGo.transform.localPosition = new Vector3(0f, 0f, 0.03f);
        domeGo.transform.localScale = Vector3.one * domeSize;
        domeGo.AddComponent<MeshFilter>().sharedMesh = s_domeMesh;
        var domeMr = domeGo.AddComponent<MeshRenderer>();
        domeMr.sharedMaterial = s_domeMat;
        domeMr.shadowCastingMode = ShadowCastingMode.Off;
        domeMr.receiveShadows = false;
        inst.domeRenderer = domeMr;
        inst.domeBlock = new MaterialPropertyBlock();

        // 2) 내측 회전 아케인 마법진 (육망성 + 룬 고리)
        float sigilSize = bright ? 0.42f : 0.32f;
        var sigilGo = new GameObject("ArcaneSigil");
        sigilGo.transform.SetParent(root.transform, false);
        sigilGo.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        sigilGo.transform.localScale = Vector3.one * sigilSize;
        sigilGo.AddComponent<MeshFilter>().sharedMesh = s_discMesh;
        var sigilMr = sigilGo.AddComponent<MeshRenderer>();
        sigilMr.sharedMaterial = s_sigilMat;
        sigilMr.shadowCastingMode = ShadowCastingMode.Off;
        sigilMr.receiveShadows = false;
        inst.sigilRenderer = sigilMr;
        inst.sigilBlock = new MaterialPropertyBlock();

        // 3) 가장자리 마력 입자 (가드 시 은은한 입자, 패링 성공 시 방사형 파열 불꽃)
        SpawnMotes(root.transform, bright, bright ? domeSize : sigilSize);

        if (bright)
        {
            root.transform.localScale = Vector3.one * 0.80f;
            DOTween.Sequence()
                   .Append(root.transform.DOScale(Vector3.one * 1.18f, 0.28f).SetEase(Ease.OutCubic))
                   .Join(DOTween.To(() => inst.impactWave, v => inst.impactWave = v, 1.35f, 0.30f).SetEase(Ease.OutQuad))
                   .Join(DOTween.To(() => inst.flash, v => inst.flash = v, 0f, 0.22f).SetEase(Ease.OutQuad))
                   .Join(DOTween.To(() => inst.fade, v => inst.fade = v, 0f, 0.32f).SetEase(Ease.InQuad))
                   .SetUpdate(true)
                   .SetLink(root);

            DistortionWave.Play(position + forward * 0.08f, DistortionWave.Facing.Camera,
                maxRadius: 1.25f, duration: 0.26f, strength: 0.04f, ringWidth: 0.12f);
        }

        return inst;
    }

    internal static void UpdatePose(BarrierInstance inst, Vector3 position, Vector3 forward, float weight)
    {
        if (inst == null) return;
        inst.transform.position = position;
        if (forward.sqrMagnitude > 0.0001f)
            inst.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        if (!inst.isDeflect)
        {
            inst.transform.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, weight);
            inst.fade = Mathf.Lerp(0.15f, 0.78f, weight);
        }
    }

    internal static void Clear(BarrierInstance inst)
    {
        if (inst != null) Object.Destroy(inst.gameObject);
    }

    private static void SpawnMotes(Transform parent, bool bright, float radius)
    {
        if (s_sparkMat == null) return;

        var go = new GameObject(bright ? "BarrierDeflectSparks" : "BarrierAmbientMotes");
        go.SetActive(false);
        go.transform.SetParent(parent, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = !bright;
        main.duration = 0.4f;
        main.startLifetime = bright ? new ParticleSystem.MinMaxCurve(0.16f, 0.30f) : new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
        main.startSpeed = bright ? new ParticleSystem.MinMaxCurve(1.4f, 3.4f) : new ParticleSystem.MinMaxCurve(0.10f, 0.30f);
        main.startSize = bright ? new ParticleSystem.MinMaxCurve(0.035f, 0.08f) : new ParticleSystem.MinMaxCurve(0.024f, 0.052f);
        main.startColor = bright
            ? new ParticleSystem.MinMaxGradient(DeflectCore, DeflectMain)
            : new ParticleSystem.MinMaxGradient(GuardCore, GuardMain);
        main.simulationSpace = bright ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.useUnscaledTime = true;
        main.maxParticles = 32;

        var emission = ps.emission;
        emission.enabled = true;
        if (bright)
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        else
            emission.rateOverTime = 26f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius * (bright ? 0.55f : 0.88f);
        shape.radiusThickness = bright ? 0.8f : 0.15f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(DeflectMain, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = s_sparkMat;
        if (bright)
        {
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.04f;
            pr.lengthScale = 2.2f;
        }
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
    }

    private static bool EnsureAssets()
    {
        if (s_barrierShader == null)
            s_barrierShader = Resources.Load<Shader>("Shaders/MagicBarrier") ?? Shader.Find("ProjectC/MagicBarrier");
        if (s_barrierShader == null || !s_barrierShader.isSupported) return false;

        if (s_domeMesh == null) s_domeMesh = CreateCurvedCapMesh(rings: 18, segments: 64, bulge: 0.24f);
        if (s_discMesh == null) s_discMesh = CreateCurvedCapMesh(rings: 4, segments: 64, bulge: 0f);

        if (s_domeMat == null)
        {
            s_domeMat = new Material(s_barrierShader) { name = "MagicBarrier_Dome (runtime)" };
            s_domeMat.SetFloat(LayerModeId, 0f);
        }
        if (s_sigilMat == null)
        {
            s_sigilMat = new Material(s_barrierShader) { name = "MagicBarrier_Sigil (runtime)" };
            s_sigilMat.SetFloat(LayerModeId, 1f);
        }
        if (s_sparkMat == null)
        {
            Shader add = Resources.Load<Shader>("Shaders/AdditiveFx") ?? Shader.Find("ProjectC/AdditiveFx");
            if (add != null)
            {
                if (s_softGlowTex == null) s_softGlowTex = CreateSoftDotTexture();
                s_sparkMat = new Material(add) { name = "MagicBarrier_Spark (runtime)", mainTexture = s_softGlowTex };
                if (s_sparkMat.HasProperty("_Intensity")) s_sparkMat.SetFloat("_Intensity", 1.9f);
            }
        }
        return true;
    }

    /// <summary>원형 캡 메쉬를 생성합니다. bulge > 0이면 +Z 방향으로 둥글게 볼록한 입체 돔이 됩니다.</summary>
    private static Mesh CreateCurvedCapMesh(int rings, int segments, float bulge)
    {
        int vertCount = 1 + rings * segments;
        var vertices = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var triangles = new int[(segments + (rings - 1) * segments * 2) * 3];

        vertices[0] = new Vector3(0f, 0f, bulge);
        normals[0] = Vector3.forward;
        uvs[0] = new Vector2(0.5f, 0.5f);

        int vIdx = 1;
        for (int r = 1; r <= rings; r++)
        {
            float radFrac = r / (float)rings;
            float z = bulge * (1f - radFrac * radFrac); // 매끄러운 포물선 돔 곡률
            for (int s = 0; s < segments; s++)
            {
                float a = (s / (float)segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(a) * radFrac;
                float y = Mathf.Sin(a) * radFrac;
                vertices[vIdx] = new Vector3(x, y, z);
                normals[vIdx] = new Vector3(x * bulge * 1.4f, y * bulge * 1.4f, 1f).normalized;
                uvs[vIdx] = new Vector2(0.5f + x * 0.5f, 0.5f + y * 0.5f);
                vIdx++;
            }
        }

        int tIdx = 0;
        for (int s = 0; s < segments; s++)
        {
            int next = (s + 1) % segments;
            triangles[tIdx++] = 0;
            triangles[tIdx++] = 1 + next;
            triangles[tIdx++] = 1 + s;
        }
        for (int r = 1; r < rings; r++)
        {
            int ringStart = 1 + (r - 1) * segments;
            int nextRingStart = 1 + r * segments;
            for (int s = 0; s < segments; s++)
            {
                int sNext = (s + 1) % segments;
                int a = ringStart + s;
                int b = ringStart + sNext;
                int c = nextRingStart + s;
                int d = nextRingStart + sNext;

                triangles[tIdx++] = a;
                triangles[tIdx++] = b;
                triangles[tIdx++] = d;

                triangles[tIdx++] = a;
                triangles[tIdx++] = d;
                triangles[tIdx++] = c;
            }
        }

        var mesh = new Mesh { name = bulge > 0f ? "MagicBarrier_DomeMesh" : "MagicBarrier_DiscMesh" };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D CreateSoftDotTexture()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Exp(-d * d * 4.5f) * Mathf.Clamp01(1f - d);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }
}
