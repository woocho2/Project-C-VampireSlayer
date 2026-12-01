// 임시 자동 테스트 (Claude 작업 검증용): 전투 씬에서 반격·패링 이펙트를 띄우고 시간 순서대로 프레임을 PNG로 저장합니다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class VfxPreviewTest
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Get(object o, string member) =>
        (object)o.GetType().GetField(member, Any)?.GetValue(o) ?? o.GetType().GetProperty(member, Any)?.GetValue(o);
    static void Set(object o, string member, object value)
    {
        FieldInfo f = o.GetType().GetField(member, Any);
        if (f != null) f.SetValue(o, value); else o.GetType().GetProperty(member, Any).SetValue(o, value);
    }

    readonly List<string> m_errors = new List<string>();
    readonly List<string> m_log = new List<string>();
    string m_outDir;

    void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || (type == LogType.Warning && condition.Contains("Fx]")))
            m_errors.Add($"{type}: {condition}\n{stackTrace}");
    }

    void Shot(string name)
    {
        Camera cam = Camera.main;
        if (m_outDir == null || cam == null) return;
        var rt = new RenderTexture(1280, 720, 24);
        RenderTexture prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = prev;
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(m_outDir, name + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.Destroy(tex);
        rt.Release();
    }

    /// <summary>현실 시간 기준으로 정해 둔 순간마다 찍음. hitStop초 동안은 시간이 거의 멈춤(0.05배)</summary>
    IEnumerator Capture(string prefix, float[] times, float hitStop)
    {
        float t0 = Time.realtimeSinceStartup;
        for (int i = 0; i < times.Length; i++)
        {
            // 한 장 찍는 데 시간이 걸려 다음 시각이 이미 지났더라도, 반드시 한 프레임은 넘겨서 이펙트가 움직이게 함
            do
            {
                if (hitStop > 0f && Time.realtimeSinceStartup - t0 >= hitStop && Time.timeScale < 0.5f) Time.timeScale = 1f;
                yield return null;
            } while (Time.realtimeSinceStartup - t0 < times[i]);
            float actual = Time.realtimeSinceStartup - t0;
            Shot($"{prefix}_{i:00}_{actual:0.000}s");
            m_log.Add($"{prefix} frame {i}: {actual:0.000}s timeScale={Time.timeScale:0.00}");
        }
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator Vfx_CounterAndParry_Frames()
    {
        m_outDir = Environment.GetEnvironmentVariable("CLAUDE_TEST_OUT") ?? Path.Combine(Application.dataPath, "../Temp/ClaudeFx");
        Directory.CreateDirectory(m_outDir);
        LogAssert.ignoreFailingMessages = true; // 오류 로그가 나와도 끝까지 찍고, 오류는 _errors.txt로 모아서 마지막에 실패 처리
        Application.logMessageReceived += OnLog;
        try
        {
            // 1. 필드 → 전투
            SceneManager.LoadScene("FieldScene");
            yield return new WaitForSecondsRealtime(3f);
            var fieldEnemy = (Component)UnityEngine.Object.FindAnyObjectByType(GameType("EnemyController"));
            object data = Get(fieldEnemy, "m_eData");
            object gm = GameType("GameManager").GetProperty("Instance").GetValue(null);
            MethodInfo start = gm.GetType().GetMethod("StartBattleTransition", new[] { data.GetType(), typeof(string), typeof(Transform), typeof(bool) });
            bool accepted = false;
            float tReq = Time.realtimeSinceStartup;
            while (!accepted && Time.realtimeSinceStartup - tReq < 15f)
            {
                accepted = (bool)start.Invoke(gm, new object[] { data, null, null, false });
                if (!accepted) yield return new WaitForSecondsRealtime(0.25f);
            }

            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().name != "BattleScene" && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            Assert.AreEqual("BattleScene", SceneManager.GetActiveScene().name, "전투 씬으로 넘어가지 않음");

            object bm = null;
            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 40f)
            {
                bm = GameType("BattleManager").GetProperty("Instance").GetValue(null);
                if (bm != null && Get(bm, "state").ToString() == "TurnProgress") break;
                yield return null;
            }
            var enemies = (IList)Get(bm, "EnemyUnits");
            var players = (IList)Get(bm, "PlayerUnits");
            var enemy = (Component)enemies[0];
            Set(enemy, "maxHP", 99999); Set(enemy, "currentHP", 99999);
            foreach (object p in players) { Set(p, "maxHP", 99999); Set(p, "currentHP", 99999); }

            // 아군 턴(입력 대기)이 될 때까지 기다림 → 그동안은 전투가 멈춰 있음
            Type pbcType = GameType("PlayerBattleController");
            t0 = Time.realtimeSinceStartup;
            bool playerTurn = false;
            while (!playerTurn && Time.realtimeSinceStartup - t0 < 60f)
            {
                foreach (Component pbc in UnityEngine.Object.FindObjectsByType(pbcType, FindObjectsSortMode.None))
                    if ((bool)Get(pbc, "isMyTurn")) playerTurn = true;
                yield return null;
            }
            Assert.IsTrue(playerTurn, "아군 턴이 오지 않음");
            yield return new WaitForSecondsRealtime(1f);

            var player = (Component)players[0];
            Type camType = GameType("BattleCameraManager");
            object camManager = camType.GetProperty("Instance").GetValue(null);
            Type shotType = camType.GetNestedType("Shot");
            MethodInfo showShot = camType.GetMethod("ShowShot");
            Type fx = GameType("TimeWarpFx");

            // 2. 반격: 플레이어가 몬스터 앞으로 붙어 베는 순간
            Transform pt = player.transform, et = enemy.transform;
            Vector3 toEnemy = et.position - pt.position; toEnemy.y = 0f;
            Vector3 home = pt.position;
            pt.position = new Vector3(et.position.x, pt.position.y, et.position.z) - toEnemy.normalized * 1.6f;
            pt.rotation = Quaternion.LookRotation(toEnemy);
            showShot.Invoke(camManager, new object[] { Enum.Parse(shotType, "Counter"), pt, et });
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("counter_before");

            Animator anim = player.GetComponentInChildren<Animator>();
            if (anim != null) { anim.speed = 1.5f; anim.SetTrigger("DoAttack"); }
            yield return new WaitForSeconds(0.66f);
            Vector3 hitPoint = et.position + Vector3.up * 1.2f;
            fx.GetMethod("Counter").Invoke(null, new object[] { hitPoint, 1f });
            Time.timeScale = 0.05f; // 히트스톱
            yield return Capture("counter", new[] { 0f, 0.02f, 0.05f, 0.09f, 0.14f, 0.2f, 0.24f, 0.28f, 0.33f, 0.4f, 0.5f, 0.62f, 0.8f, 1.0f }, 0.12f);
            Time.timeScale = 1f;
            if (anim != null) anim.speed = 1f;
            pt.position = home;
            yield return new WaitForSecondsRealtime(1.5f);

            // 3. 패링: 몬스터가 붙어 온 상태, 플레이어 등 뒤 카메라
            Vector3 enemyHome = et.position;
            toEnemy = et.position - pt.position; toEnemy.y = 0f;
            et.position = new Vector3(pt.position.x, et.position.y, pt.position.z) + toEnemy.normalized * 1.9f;
            et.rotation = Quaternion.LookRotation(-toEnemy);
            pt.rotation = Quaternion.LookRotation(toEnemy);
            showShot.Invoke(camManager, new object[] { Enum.Parse(shotType, "Defend"), pt, et });
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("parry_before");

            Vector3 clash = pt.position + Vector3.up * 1.3f + toEnemy.normalized * 0.6f;
            fx.GetMethod("Parry").Invoke(null, new object[] { clash });
            GameType("ParrySlowMotion").GetMethod("Play").Invoke(null, new object[] { 0.1f, 0.12f, 0.2f });
            yield return Capture("parry", new[] { 0f, 0.02f, 0.04f, 0.07f, 0.1f, 0.14f, 0.2f, 0.28f, 0.38f, 0.5f }, 0f);
            et.position = enemyHome;
        }
        finally
        {
            Application.logMessageReceived -= OnLog;
            Time.timeScale = 1f;
            File.WriteAllLines(Path.Combine(m_outDir, "_log.txt"), m_log);
            File.WriteAllLines(Path.Combine(m_outDir, "_errors.txt"), m_errors);
        }
        Assert.IsEmpty(m_errors, string.Join("\n", m_errors));
    }
}
