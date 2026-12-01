// 임시 자동 테스트 (Claude 작업 검증용): 실제 전투를 자동으로 진행하며 적 패턴/패링/반격을 확인합니다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;

public class BattlePatternTest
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
    static void Call(object o, string method) => o.GetType().GetMethod(method, Any, null, Type.EmptyTypes, null).Invoke(o, null);

    readonly List<string> m_logs = new List<string>();
    readonly List<string> m_errors = new List<string>();
    string m_outDir;
    int m_shots;

    float m_patternAnnouncedAt = -1f;
    float m_counterAt = -1f;
    int m_counterCount;
    float m_turnSeenAt = -1f;
    float m_attackAt = -1f;
    int m_playerAttacks;

    void OnLog(string condition, string stackTrace, LogType type)
    {
        if (condition.Contains("[EnemyPattern]") || condition.Contains("[TEST]")) m_logs.Add(condition);
        if (condition.Contains("[EnemyPattern]") && condition.Contains("타)")) m_patternAnnouncedAt = Time.realtimeSinceStartup;
        if (condition.Contains("반격!")) { m_counterAt = Time.realtimeSinceStartup; m_counterCount++; }
        if (type == LogType.Exception || (type == LogType.Error && !condition.Contains("PluginImporter")))
            m_errors.Add(condition + "\n" + stackTrace);
    }

    void Shot(string name)
    {
        if (m_outDir == null || m_shots >= 40 || Camera.main == null) return;
        var rt = new RenderTexture(960, 540, 24);
        Camera cam = Camera.main;
        RenderTexture prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = prev;
        RenderTexture.active = rt;
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(m_outDir, $"{m_shots:00}_{name}.png"), tex.EncodeToPNG());
        UnityEngine.Object.Destroy(tex);
        rt.Release();
        m_shots++;
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator Battle_EnemyPatterns_ParryAndCounter()
    {
        m_outDir = Environment.GetEnvironmentVariable("CLAUDE_TEST_OUT");
        if (m_outDir != null) Directory.CreateDirectory(m_outDir);
        Application.logMessageReceived += OnLog;
        try
        {
            // 1. 필드에서 전투 시작
            SceneManager.LoadScene("FieldScene");
            yield return new WaitForSecondsRealtime(3f); // 필드 로드 직후 2초는 전투 쿨다운
            var enemy = (Component)UnityEngine.Object.FindAnyObjectByType(GameType("EnemyController"));
            object data = Get(enemy, "m_eData");
            object gm = GameType("GameManager").GetProperty("Instance").GetValue(null);
            MethodInfo start = gm.GetType().GetMethod("StartBattleTransition", new[] { data.GetType(), typeof(string), typeof(Transform), typeof(bool) });
            // 필드 로드 직후 전투 쿨다운(2초)이 끝날 때까지 재시도
            bool accepted = false;
            float tReq = Time.realtimeSinceStartup;
            while (!accepted && Time.realtimeSinceStartup - tReq < 15f)
            {
                accepted = (bool)start.Invoke(gm, new object[] { data, null, null, false });
                if (!accepted) yield return new WaitForSecondsRealtime(0.25f);
            }
            Debug.Log($"[TEST] 전투 요청 결과: {accepted}");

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
            Assert.AreEqual("TurnProgress", Get(bm, "state").ToString(), "인트로 후 턴 진행으로 넘어가지 않음");

            // 테스트가 오래 이어지도록 HP를 넉넉히 (패턴/패링/반격을 여러 번 보기 위함)
            var enemies = (IList)Get(bm, "EnemyUnits");
            var players = (IList)Get(bm, "PlayerUnits");
            object enemyUnit = enemies[0];
            Set(enemyUnit, "maxHP", 5000); Set(enemyUnit, "currentHP", 5000);
            foreach (object p in players) { Set(p, "maxHP", 9999); Set(p, "currentHP", 9999); }
            Quaternion enemyRot0 = ((Component)enemyUnit).transform.rotation;
            Debug.Log($"[TEST] 전투 시작: 아군 {players.Count}명, 적 {Get(enemyUnit, "unitName")}");

            // 2. 자동 진행
            var director = (PlayableDirector)Get(bm, "enemyAttackDirector");
            Type markerType = GameType("EnemyHitMarker");
            Type pbcType = GameType("PlayerBattleController");
            int enemyTurns = 0;
            PlayableAsset lastAsset = null;
            double lastTime = 0;
            var pressed = new HashSet<int>();
            var shotTaken = new HashSet<string>();
            bool defendThisTurn = false;
            bool wasPlaying = false;

            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 200f && enemyTurns < 6)
            {
                string state = Get(bm, "state").ToString();
                if (state == "Won" || state == "Lost") { Debug.Log("[TEST] 전투 종료: " + state); break; }

                // 아군 턴이면 (첫 두 번은 행동 선택 화면을 1초 보여준 뒤) 일반 공격
                foreach (Component pbc in UnityEngine.Object.FindObjectsByType(pbcType, FindObjectsSortMode.None))
                    if ((bool)Get(pbc, "isMyTurn"))
                    {
                        if (m_playerAttacks < 2)
                        {
                            if (m_turnSeenAt < 0f) { m_turnSeenAt = Time.realtimeSinceStartup; continue; }
                            if (Time.realtimeSinceStartup - m_turnSeenAt < 1.0f) continue;
                            Shot($"player{m_playerAttacks + 1}_command_{pbc.name}");
                        }
                        Call(pbc, "OnAttackCommand");
                        m_turnSeenAt = -1f;
                        m_attackAt = Time.realtimeSinceStartup;
                        m_playerAttacks++;
                    }

                // 아군 공격 연출 캡처 (안내 2초 → 타임라인: 돌진 1초 / 공격 2초 / 타격 3초)
                if (m_attackAt > 0f && m_playerAttacks <= 2)
                {
                    float since = Time.realtimeSinceStartup - m_attackAt;
                    foreach (float mark in new[] { 0.8f, 3.2f, 4.2f, 5.05f, 8.5f })
                        if (since >= mark && shotTaken.Add($"atk{m_playerAttacks}_{mark}")) Shot($"player{m_playerAttacks}_attack_{mark:F2}s");
                }

                // 반격 연출 캡처 (타격은 시작 후 약 0.67초, 그 직후 히트스톱 0.12초 동안 공간 뒤틀림이 최대)
                if (m_counterAt > 0f && m_counterCount <= 2)
                {
                    float since = Time.realtimeSinceStartup - m_counterAt;
                    foreach (float mark in new[] { 0.3f, 0.7f, 0.76f, 0.85f, 1.0f, 1.3f })
                        if (since >= mark && shotTaken.Add($"ctr{m_counterCount}_{mark}")) Shot($"counter{m_counterCount}_{mark:F2}s");
                }

                // 패턴 안내 직후 ~ 달려드는 구간 연속 캡처 (안내 0.6s / 준비 1.6s, 2.1s / 접근 중 2.5s / 도착 2.9s)
                if (m_patternAnnouncedAt > 0f && enemyTurns < 3)
                {
                    float since = Time.realtimeSinceStartup - m_patternAnnouncedAt;
                    foreach (float mark in new[] { 0.6f, 1.6f, 2.1f, 2.5f, 2.9f })
                        if (since >= mark && shotTaken.Add($"pre{enemyTurns}_{mark}"))
                        {
                            Shot($"pre_turn{enemyTurns + 1}_{mark:F1}s");
                            var brain = Camera.main.GetComponent("CinemachineBrain");
                            object live = brain != null ? Get(brain, "ActiveVirtualCamera") : null;
                            string prios = string.Join(", ", UnityEngine.Object.FindObjectsByType(Type.GetType("Unity.Cinemachine.CinemachineCamera, Unity.Cinemachine"), FindObjectsSortMode.None)
                                .Cast<Component>().Select(c => $"{c.name}={Get(Get(c, "Priority"), "Value")}"));
                            Debug.Log($"[TEST] pre {mark:F1}s live={(live as UnityEngine.Object)?.name ?? live?.ToString()} | {prios} | enemyDirector={director.state} playerDirector={((PlayableDirector)Get(bm, "playerAttackDirector")).state} intro={((PlayableDirector)Get(bm, "introDirector")).state}");
                        }
                }

                bool playing = director.state == PlayState.Playing && director.playableAsset is TimelineAsset;
                if (playing && (director.playableAsset != lastAsset || director.time < lastTime - 0.01))
                {
                    // 새 패턴 시작
                    enemyTurns++;
                    defendThisTurn = enemyTurns % 2 == 1; // 1,3,5번째는 전부 패링 / 2,4,6번째는 방어 안 함
                    pressed.Clear();
                    lastAsset = director.playableAsset;
                    Debug.Log($"[TEST] 적 턴 {enemyTurns}: {lastAsset.name} (방어={(defendThisTurn ? "전부 패링" : "안 함")})");
                    if (enemyTurns == 3) Set(enemyUnit, "currentHP", 2000); // 체력 40% → '포효 후 강타' 조건 충족
                }

                if (playing)
                {
                    var tl = (TimelineAsset)director.playableAsset;
                    var hits = tl.markerTrack == null ? new List<IMarker>() :
                               tl.markerTrack.GetMarkers().Where(m => markerType.IsInstanceOfType(m)).OrderBy(m => m.time).ToList();
                    for (int i = 0; i < hits.Count; i++)
                    {
                        double untilHit = (hits[i].time - director.time) / Mathf.Max(Time.timeScale, 0.01f);
                        string key = $"{enemyTurns}_{i}";
                        if (untilHit <= 0.3 && untilHit > 0.2 && shotTaken.Add(key + "t")) Shot($"turn{enemyTurns}_{tl.name}_hit{i + 1}_telegraph");
                        if (untilHit <= 0.0 && untilHit > -0.15 && shotTaken.Add(key + "h")) Shot($"turn{enemyTurns}_{tl.name}_hit{i + 1}_impact");

                        // 타격 0.12초 전에 패링 입력
                        if (defendThisTurn && !pressed.Contains(i) && untilHit <= 0.12 && untilHit > 0)
                        {
                            object target = Get(bm, "CurrentTarget");
                            var pbc = ((Component)target).GetComponent(pbcType);
                            Call(pbc, "OnParryCommand");
                            pressed.Add(i);
                        }
                    }
                    lastTime = director.time;
                }

                if (wasPlaying && !playing)
                {
                    // 패턴이 끝난 직후 상태 기록
                    yield return new WaitForSeconds(0.1f);
                    string hp = string.Join(", ", players.Cast<object>().Select(p => $"{Get(p, "unitName")} HP {Get(p, "currentHP")} AP {Get(p, "currentAP")}"));
                    Debug.Log($"[TEST]   → 끝: 적 HP {Get(enemyUnit, "currentHP")} | {hp} | timeScale {Time.timeScale}");
                }
                wasPlaying = playing;
                yield return null;
            }

            // 진행 중인 패턴이 끝나고 적이 제자리로 돌아올 때까지 대기 후 상태 확인
            float t1 = Time.realtimeSinceStartup;
            while (director.state == PlayState.Playing && Time.realtimeSinceStartup - t1 < 20f) yield return null;
            yield return new WaitForSeconds(2f);
            float rotDelta = Quaternion.Angle(enemyRot0, ((Component)enemyUnit).transform.rotation);
            Debug.Log($"[TEST] 적 턴 {enemyTurns}회, 적 회전 변화 {rotDelta:F1}°, timeScale {Time.timeScale}");

            File.WriteAllLines(Path.Combine(m_outDir ?? ".", "battle_log.txt"), m_logs.Concat(new[] { "--- errors ---" }).Concat(m_errors));

            Assert.IsEmpty(m_errors, "전투 중 에러 발생:\n" + string.Join("\n", m_errors.Take(3)));
            Assert.GreaterOrEqual(enemyTurns, 3, "적 패턴이 충분히 실행되지 않음");
            Assert.IsTrue(m_logs.Any(l => l.Contains("Parried")), "패링 성공 기록 없음");
            Assert.IsTrue(m_logs.Any(l => l.Contains("→ None")), "방어 안 한 타격 기록 없음");
            Assert.IsTrue(m_logs.Any(l => l.Contains("반격!")), "전부 패링했는데 반격이 실행되지 않음");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "timeScale이 1로 복구되지 않음");
            Assert.Less(rotDelta, 1f, "적의 방향이 틀어짐");
        }
        finally
        {
            Application.logMessageReceived -= OnLog;
        }
    }
}
