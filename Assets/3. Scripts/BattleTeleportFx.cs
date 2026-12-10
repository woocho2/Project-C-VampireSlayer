using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 뱀파이어 등 순간이동 몬스터의 점멸 이동 잔상과 그림자/혈기 파열 이펙트를 생성합니다.
/// </summary>
internal static class BattleTeleportFx
{
    private static Texture2D s_softCircle;
    private static Material s_burstMat;

    /// <summary>
    /// 현재 스킨드 메쉬 포즈를 그대로 구워 출발 지점에 반투명 잔상을 남기고 서서히 소멸시킵니다.
    /// </summary>
    internal static void SpawnAfterimage(Transform source, Color tint, float duration = 0.28f)
    {
        if (source == null) return;
        SkinnedMeshRenderer[] skinned = source.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        if (skinned == null || skinned.Length == 0) return;

        Material mat = CreateAfterimageMaterial(tint);
        if (mat == null) return;

        var root = new GameObject("TeleportAfterimage");
        var bakedMeshes = new List<Mesh>(skinned.Length);

        foreach (SkinnedMeshRenderer smr in skinned)
        {
            if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
            var mesh = new Mesh { name = "AfterimageBaked" };
            smr.BakeMesh(mesh, true);
            FillVertexColor(mesh, tint);
            bakedMeshes.Add(mesh);

            var child = new GameObject(smr.name);
            child.transform.SetParent(root.transform, false);
            child.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            // BakeMesh(..., true)가 이미 스케일을 반영하므로 localScale은 Vector3.one 사용
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = child.AddComponent<MeshRenderer>();
            int subCount = Mathf.Max(1, mesh.subMeshCount);
            var mats = new Material[subCount];
            for (int i = 0; i < subCount; i++) mats[i] = mat;
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        if (bakedMeshes.Count == 0)
        {
            Object.Destroy(root);
            Object.Destroy(mat);
            return;
        }

        AfterimageFade fade = root.AddComponent<AfterimageFade>();
        fade.Init(mat, bakedMeshes, tint, duration);
    }

    /// <summary>
    /// 순간이동 출발/도착 지점에 어두운 혈기/먹물 파열 이펙트를 터뜨립니다.
    /// </summary>
    internal static void PlayBurst(Vector3 center, Color tint, float scale = 1f)
    {
        Material burstMat = EnsureBurstMaterial();
        if (burstMat == null) return;

        var go = new GameObject("TeleportBurstFx");
        go.SetActive(false);
        go.transform.position = center;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.35f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f * scale, 4.2f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.28f * scale, 0.72f * scale);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(tint.r * 0.7f, tint.g * 0.7f, tint.b * 0.7f, 0.9f),
            new Color(Mathf.Min(1f, tint.r * 1.4f), Mathf.Min(1f, tint.g * 1.3f), Mathf.Min(1f, tint.b * 1.3f), 0.95f));
        main.gravityModifier = -0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 32;

        var emission = ps.emission;
        emission.enabled = true;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f * scale;

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(tint, 0.5f), new GradientColorKey(Color.black, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0f)));

        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = burstMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
        ps.Play();
        Object.Destroy(go, 0.6f);

        // 공간이 짧게 일렁이는 충격파로 순간이동 손맛 강조
        DistortionWave.Play(center, DistortionWave.Facing.Camera,
            maxRadius: 2.2f * scale, duration: 0.24f, strength: 0.045f, ringWidth: 0.11f);
    }

    private static void FillVertexColor(Mesh mesh, Color tint)
    {
        int count = mesh.vertexCount;
        if (count <= 0) return;
        var colors = new Color32[count];
        var c32 = new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(tint.r * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(tint.g * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(tint.b * 255f), 0, 255),
            255);
        for (int i = 0; i < count; i++) colors[i] = c32;
        mesh.colors32 = colors;
    }

    private static Material CreateAfterimageMaterial(Color tint)
    {
        // AdditiveFx는 항상 빌드에 포함되며 정점 컬러(tint) × _Intensity 로 부드럽게 소멸됩니다.
        Shader shader = Shader.Find("ProjectC/AdditiveFx")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;

        var mat = new Material(shader) { name = "TeleportAfterimageMat" };
        if (mat.HasProperty("_Intensity")) mat.SetFloat("_Intensity", 1.15f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        return mat;
    }

    private static Material EnsureBurstMaterial()
    {
        if (s_burstMat != null) return s_burstMat;
        Shader shader = Shader.Find("ProjectC/AdditiveFx")
            ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;

        if (s_softCircle == null) s_softCircle = CreateSoftCircleTexture();
        s_burstMat = new Material(shader) { name = "TeleportBurstMat", mainTexture = s_softCircle };
        if (s_burstMat.HasProperty("_Intensity")) s_burstMat.SetFloat("_Intensity", 1.35f);
        return s_burstMat;
    }

    private static Texture2D CreateSoftCircleTexture()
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
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                byte ab = (byte)Mathf.RoundToInt(a * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, ab);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    private sealed class AfterimageFade : MonoBehaviour
    {
        private Material m_mat;
        private List<Mesh> m_meshes;
        private Color m_baseColor;
        private float m_duration;
        private float m_elapsed;

        internal void Init(Material mat, List<Mesh> meshes, Color tint, float duration)
        {
            m_mat = mat;
            m_meshes = meshes;
            m_baseColor = new Color(tint.r, tint.g, tint.b, Mathf.Min(tint.a, 0.72f));
            m_duration = Mathf.Max(0.08f, duration);
        }

        private void Update()
        {
            m_elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(m_elapsed / m_duration);
            float alpha = m_baseColor.a * (1f - t) * (1f - t);

            // 잔상이 살짝 위로 흩어지는 느낌
            transform.position += Vector3.up * (0.28f * Time.deltaTime);

            if (m_mat != null)
            {
                Color c = new Color(m_baseColor.r, m_baseColor.g, m_baseColor.b, alpha);
                if (m_mat.HasProperty("_Color")) m_mat.SetColor("_Color", c);
                if (m_mat.HasProperty("_BaseColor")) m_mat.SetColor("_BaseColor", c);
                if (m_mat.HasProperty("_Intensity")) m_mat.SetFloat("_Intensity", Mathf.Lerp(1.25f, 0f, t));
            }

            if (t >= 1f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (m_meshes != null)
            {
                foreach (Mesh m in m_meshes)
                    if (m != null) Destroy(m);
            }
            if (m_mat != null) Destroy(m_mat);
        }
    }
}
