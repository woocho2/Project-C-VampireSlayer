using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public enum BattleState { Start, TurnProgress, Won, Lost }

/// <summary>
/// 전투의 흐름을 관리합니다.
///  1. 셋업: 파티원(GameManager의 HP 사용)과 마주친 몬스터들을 스테이션에 배치 (몬스터는 가운데 슬롯부터 채움)
///  2. 인트로 타임라인 재생 → (선제공격이면 아군 전원 먼저 행동)
///  3. 턴 루프: 행동값(AV)이 가장 낮은 유닛이 행동. 아군은 PlayerBattleController, 적은 EnemyBattleController가 처리
///  4. 한쪽이 전멸하면 결과를 GameManager에 넘기고 승리/패배 패널 표시
/// </summary>
public class BattleManager : MonoBehaviour
{
    public static BattleManager Instance { get; private set; }

    [Header("전투 상태")]
    public BattleState state;

    [Header("스폰 위치 (UnitController가 붙은 고정 슬롯)")]
    public Transform[] playerStations;
    [Tooltip("몬스터 수만큼 가운데 슬롯부터 바깥쪽으로 채웁니다. (1마리면 가운데)")]
    public Transform[] enemyStations;

    [Header("타임라인")]
    public PlayableDirector introDirector;
    [Tooltip("아군 일반 공격 / 패턴이 없는 몬스터의 반격에 쓰는 디렉터")]
    public PlayableDirector playerAttackDirector;
    [Tooltip("적 공격 디렉터. 공격 패턴을 쓰면 패턴마다 타임라인을 바꿔 끼워 재생합니다.")]
    public PlayableDirector enemyAttackDirector;

    private List<UnitController> playerUnits = new List<UnitController>();
    private List<UnitController> enemyUnits = new List<UnitController>();

    private const int TurnPreviewCount = 5;
    private readonly List<UnitController> aliveUnits = new();
    private readonly List<float> previewActionValues = new();
    private readonly List<Sprite> predictedTurns = new(TurnPreviewCount);

    public List<UnitController> PlayerUnits => playerUnits;
    public List<UnitController> EnemyUnits => enemyUnits;

    public UnitController CurrentAttacker { get; set; }
    public UnitController CurrentTarget { get; set; }

    // 아군 유닛 → GameManager.partyMembers 인덱스 (전투 후 HP를 되돌려 주기 위함)
    private readonly Dictionary<UnitController, int> m_unitPartyIndex = new Dictionary<UnitController, int>();

    // 전투 세부 통계 (승리 화면 요약용)
    private float m_battleStartTime;
    private float m_battleEndTime;
    private bool m_finalKillTriggered;
    public bool IsVictoryTriggered => m_finalKillTriggered;
    public int TotalDamageDealt { get; private set; }
    public int HighestSingleDamage { get; private set; }
    public int TotalDamageTaken { get; private set; }
    public int ParrySuccessCount { get; private set; }
    public int DodgeSuccessCount { get; private set; }

    public bool AreAllEnemiesDefeated() =>
        enemyUnits.Count > 0 && !enemyUnits.Exists(u => u != null && u.currentHP > 0);

    public void RecordDamageTaken(UnitController victim, int amount)
    {
        if (victim == null || amount <= 0) return;
        if (victim.isPlayer)
        {
            TotalDamageTaken += amount;
        }
        else
        {
            TotalDamageDealt += amount;
            if (amount > HighestSingleDamage) HighestSingleDamage = amount;
        }
    }

    public void RecordParrySuccess() => ParrySuccessCount++;
    public void RecordDodgeSuccess() => DodgeSuccessCount++;

    internal void TriggerFinalKillMoment(UnitController slainEnemy)
    {
        if (m_finalKillTriggered) return;
        m_finalKillTriggered = true;
        // state는 TurnLoopRoutine → CheckBattleEnd에서 Won으로 전환해 종료 코루틴이 반드시 실행되게 합니다.
        m_battleEndTime = Time.unscaledTime;
        BattleVictoryFx.PlayKillingBlowImpact(slainEnemy != null ? slainEnemy.transform : null);
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged -= OnDevStateChanged;
        ParrySlowMotion.Stop();
        Time.timeScale = 1f;
    }

    private void OnDevStateChanged()
    {
        if (state == BattleState.Won || state == BattleState.Lost) return;
        for (int i = 0; i < playerUnits.Count; i++)
            playerUnits[i]?.RefreshPlayerStatsFromGameManager(healAliveToFull: true);

        var skillMenu = BattleUIManager.Instance != null ? BattleUIManager.Instance.SkillMenu : null;
        if (skillMenu != null && skillMenu.IsOpen) skillMenu.Refresh();
        RefreshTurnOrder();
    }

    // ==========================================
    // [1] 시작
    // ==========================================
    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged += OnDevStateChanged;
        state = BattleState.Start;
        StartCoroutine(SetupBattle());
    }

    // ==========================================
    // [2] 셋업 + 인트로
    // ==========================================
    private IEnumerator SetupBattle()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("GameManager 인스턴스를 찾을 수 없습니다.");
            yield break;
        }

        // 1. 아군 스폰 및 셋업 (HP는 전투를 넘어 유지되는 GameManager 값 사용)
        GameManager gm = GameManager.Instance;
        gm.EnsureBattleEntrySnapshot();
        PlayerDataSO[] party = gm.partyMembers;
        int stationIndex = 0;

        for (int i = 0; i < party.Length; i++)
        {
            int partyHP = gm.GetPartyHP(i);
            if (party[i] != null && partyHP > 0 && stationIndex < playerStations.Length)
            {
                UnitController unit = playerStations[stationIndex].GetComponent<UnitController>();
                if (unit != null)
                {
                    unit.Setup(party[i], partyHP, gm.PartyLevel);
                    m_unitPartyIndex[unit] = i;
                    if (BattleUIManager.Instance != null && stationIndex < BattleUIManager.Instance.playerStatusUIs.Length)
                    {
                        PlayerStatusUI targetUI = BattleUIManager.Instance.playerStatusUIs[stationIndex];
                        if (targetUI != null)
                        {
                            targetUI.gameObject.SetActive(true);
                            unit.LinkUI(targetUI);
                        }
                    }
                    playerUnits.Add(unit);
                }
                stationIndex++;
            }
        }

        // 쓰지 않는 아군 슬롯과 상태창은 숨김
        for (int i = stationIndex; i < playerStations.Length; i++)
        {
            if (playerStations[i] != null) playerStations[i].gameObject.SetActive(false);
            if (BattleUIManager.Instance != null && i < BattleUIManager.Instance.playerStatusUIs.Length)
            {
                if (BattleUIManager.Instance.playerStatusUIs[i] != null)
                    BattleUIManager.Instance.playerStatusUIs[i].gameObject.SetActive(false);
            }
        }

        // 2. 적 배치 (가운데 슬롯부터, 남는 슬롯은 숨김)
        IReadOnlyList<EnemyDataSO> monsters = gm.EncounteredMonsters;
        List<int> enemySlots = GetEnemyStationOrder();
        for (int i = 0; i < monsters.Count && i < enemySlots.Count; i++)
        {
            UnitController enemyUnit = enemyStations[enemySlots[i]].GetComponent<UnitController>();
            if (enemyUnit != null)
            {
                enemyUnit.Setup(monsters[i]);
                enemyUnits.Add(enemyUnit);
            }
        }
        if (monsters.Count > enemySlots.Count)
            Debug.LogWarning($"[BattleManager] 몬스터 {monsters.Count}마리 중 적 슬롯 수({enemySlots.Count})만큼만 배치합니다.", this);

        if (BattleUIManager.Instance != null) BattleUIManager.Instance.TrackEnemy(SelectPlayerTarget());

        foreach (Transform station in enemyStations)
        {
            if (station != null)
            {
                UnitController uc = station.GetComponent<UnitController>();
                if (uc != null && !enemyUnits.Contains(uc))
                {
                    station.gameObject.SetActive(false);
                }
            }
        }

        if (playerUnits.Count == 0)
        {
            state = BattleState.Lost;
            EndBattle();
            yield break;
        }

        // 3. 인트로: 타임라인의 EnemyAnimTrack을 이번 몬스터의 Animator에 연결하고 재생
        if (introDirector != null && enemyUnits.Count > 0)
        {
            Animator enemyAnim = enemyUnits[0].GetComponentInChildren<Animator>();
            foreach (var track in introDirector.playableAsset.outputs)
            {
                if (track.streamName == "EnemyAnimTrack")
                {
                    introDirector.SetGenericBinding(track.sourceObject, enemyAnim);
                    break;
                }
            }
        }

        if (introDirector != null)
        {
            introDirector.Play();
            yield return new WaitUntil(() => introDirector.state != PlayState.Playing);
        }

        if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideBattleStartUI();

        // 인트로가 끝난 뒤 아군 전원이 허공이 아닌 실제 적을 바라보도록 방향을 맞춥니다.
        UnitController initialEnemy = SelectPlayerTarget();
        if (initialEnemy != null)
        {
            foreach (UnitController unit in playerUnits)
                FaceUnitTowards(unit != null ? unit.transform : null, initialEnemy.transform, 0.25f);
        }

        // 4. 인트로 카메라에서 전체 화면으로 (잠깐 우선순위를 올려 확실히 전환시킨 뒤 원래대로)
        if (BattleCameraManager.Instance != null)
        {
            BattleCameraManager.Instance.ResetToMainView();
            if (BattleCameraManager.Instance.BaseCamera != null)
                BattleCameraManager.Instance.BaseCamera.Priority = 15;
        }

        yield return new WaitForSeconds(0.5f);

        if (BattleCameraManager.Instance != null && BattleCameraManager.Instance.BaseCamera != null)
            BattleCameraManager.Instance.BaseCamera.Priority = 10;

        // 필드 선제공격: 아군 전원이 적보다 먼저 행동합니다. (행동값 0 → 가장 먼저 차례가 옴)
        if (gm.PlayerFirstStrike)
        {
            foreach (UnitController unit in playerUnits) unit.currentActionValue = 0f;

            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowActionNotification("선제공격!");
                yield return new WaitForSeconds(1.2f);
                BattleUIManager.Instance.HideActionNotification();
            }
        }

        RefreshAliveUnits();
        CalculateAndDisplayTurnOrder(aliveUnits);

        m_battleStartTime = Time.unscaledTime;
        m_battleEndTime = m_battleStartTime;
        state = BattleState.TurnProgress;
        StartCoroutine(TurnLoopRoutine());
    }

    // ==========================================
    // [3] 턴 루프
    // ==========================================
    private IEnumerator TurnLoopRoutine()
    {
        while (state == BattleState.TurnProgress)
        {
            RefreshAliveUnits();
            if (CheckBattleEnd(aliveUnits))
            {
                if (BattleCameraManager.Instance != null)
                    BattleCameraManager.Instance.ResetToMainView();
                yield break;
            }

            UnitController nextTurnUnit = GetNextUnitAndAdvanceTime(aliveUnits);
            bool isTurnFinished = false;
            CurrentAttacker = nextTurnUnit;
            int burn = nextTurnUnit.ConsumeBurnDamage();
            if (burn > 0)
            {
                BattleMagicFx.BurnPulse(nextTurnUnit.transform);
                bool fell = nextTurnUnit.TakeDamage(burn, ignoreDefense: true, isCritical: false, overrideKind: BattlePopupKind.Burn);
                if (fell)
                {
                    CurrentAttacker = null;
                    RefreshTurnOrder();
                    continue;
                }
            }
            int bleed = nextTurnUnit.ConsumeBleedDamage();
            if (bleed > 0)
            {
                BattleSwordFx.BleedPulse(nextTurnUnit.transform);
                bool bledOut = nextTurnUnit.TakeDamage(bleed, ignoreDefense: true, isCritical: false, overrideKind: BattlePopupKind.Bleed);
                if (bledOut)
                {
                    CurrentAttacker = null;
                    RefreshTurnOrder();
                    continue;
                }
            }
            int regen = nextTurnUnit.ConsumeRegenHeal();
            if (regen > 0)
            {
                BattleMagicFx.HealPulse(nextTurnUnit.transform);
            }
            CalculateAndDisplayTurnOrder(aliveUnits);

            // 아군 턴: 대상을 고르고(HP 바도 그 적으로), 카메라는 어깨 너머 샷
            if (playerUnits.Contains(nextTurnUnit))
            {
                UnitController target = SelectPlayerTarget();
                if (target != null) CurrentTarget = target;
                if (BattleUIManager.Instance != null) BattleUIManager.Instance.TrackEnemy(CurrentTarget);

                PlayerBattleController pController = nextTurnUnit.GetComponent<PlayerBattleController>();

                if (pController != null)
                {
                    if (CurrentTarget != null)
                        FaceUnitTowards(nextTurnUnit.transform, CurrentTarget.transform, 0.2f);
                    if (BattleCameraManager.Instance != null && CurrentTarget != null)
                        BattleCameraManager.Instance.SetPlayerBackView(nextTurnUnit.transform, CurrentTarget.transform);

                    yield return StartCoroutine(WaitForCameraBlend());

                    pController.StartTurn(CurrentTarget, () => { isTurnFinished = true; });
                }
                else
                {
                    // 컨트롤러가 없으면 턴이 영원히 끝나지 않아 게임이 멈추므로 건너뜁니다.
                    Debug.LogError($"[BattleManager] {nextTurnUnit.name}에 PlayerBattleController가 없어 턴을 건너뜁니다.", nextTurnUnit);
                    isTurnFinished = true;
                }
            }
            // 적 턴
            else
            {
                if (nextTurnUnit.TryConsumeConfusionSkip())
                {
                    BattleMagicFx.ConfusionPulse(nextTurnUnit.transform);
                    if (BattleUIManager.Instance != null)
                        BattleUIManager.Instance.ShowActionNotification($"{nextTurnUnit.unitName.ToUpperInvariant()}은(는) 혼란에 빠져 행동하지 못했습니다!");
                    yield return new WaitForSeconds(1.1f);
                    if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
                    nextTurnUnit.ResetAfterTurn();
                    continue;
                }

                EnemyBattleController eController = nextTurnUnit.GetComponent<EnemyBattleController>();
                if (eController != null)
                {
                    // 카메라는 EnemyBattleController가 단계별로(안내 → 준비 → 공격 → 반격) 직접 잡습니다.
                    eController.ExecuteTurn(playerUnits, () => { isTurnFinished = true; });
                }
                else
                {
                    Debug.LogError($"[BattleManager] {nextTurnUnit.name}에 EnemyBattleController가 없어 턴을 건너뜁니다.", nextTurnUnit);
                    isTurnFinished = true;
                }
            }

            yield return new WaitUntil(() => isTurnFinished);

            // 행동을 마친 유닛의 턴을 정리하고 BaseCam(전체 화면)으로 빠져 다음 턴/적 예고를 준비합니다.
            nextTurnUnit.ResetAfterTurn();

            if (state == BattleState.TurnProgress && !IsVictoryTriggered && !AreAllEnemiesDefeated())
            {
                if (BattleCameraManager.Instance != null)
                    BattleCameraManager.Instance.ResetToMainView();

                yield return StartCoroutine(WaitForCameraBlend());
            }
        }
    }

    // ==========================================
    // [4] 보조 함수
    // ==========================================
    /// <summary>카메라 전환이 시작되면 끝날 때까지 기다립니다.</summary>
    private IEnumerator WaitForCameraBlend()
    {
        CinemachineBrain brain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
        if (brain != null)
        {
            yield return null; // Priority 변경이 CinemachineBrain에 반영될 때까지 1프레임 대기
            float timeout = 0.1f;
            float elapsed = 0f;
            while (!brain.IsBlending && elapsed < timeout)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
            while (brain.IsBlending)
            {
                yield return null;
            }
        }
        else
        {
            yield return new WaitForSeconds(0.45f);
        }
    }

    private void RefreshAliveUnits()
    {
        aliveUnits.Clear();
        foreach (UnitController unit in playerUnits)
        {
            if (unit.currentHP > 0) aliveUnits.Add(unit);
        }

        foreach (UnitController unit in enemyUnits)
        {
            if (unit.currentHP > 0) aliveUnits.Add(unit);
        }
    }

    /// <summary>
    /// 아군이 공격할 적. 지금은 살아 있는 첫 번째 적입니다.
    /// 대상 선택 UI(클릭·좌우 키 등)를 만들면 이 함수만 바꾸면 됩니다.
    /// </summary>
    private UnitController SelectPlayerTarget()
    {
        return enemyUnits.Find(unit => unit.currentHP > 0);
    }

    private static void FaceUnitTowards(Transform actor, Transform target, float duration)
    {
        if (actor == null || target == null) return;
        Vector3 toTarget = target.position - actor.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f) return;
        Quaternion rot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        actor.DOKill();
        if (duration <= 0f) actor.rotation = rot;
        else actor.DORotateQuaternion(rot, duration).SetEase(Ease.OutQuad);
    }

    /// <summary>적 슬롯을 쓸 순서: 가운데 슬롯부터 가까운 순 (3칸이면 1 → 0 → 2). 비어 있는 슬롯은 뺍니다.</summary>
    private List<int> GetEnemyStationOrder()
    {
        var order = new List<int>();
        for (int i = 0; i < enemyStations.Length; i++)
        {
            if (enemyStations[i] != null) order.Add(i);
        }
        float middle = (enemyStations.Length - 1) * 0.5f;
        order.Sort((a, b) =>
        {
            int byDistance = Mathf.Abs(a - middle).CompareTo(Mathf.Abs(b - middle));
            return byDistance != 0 ? byDistance : a.CompareTo(b);
        });
        return order;
    }

    /// <summary>살아 있는 적 유닛 목록 (아군 공격 대상 선택용)</summary>
    public List<UnitController> GetAliveEnemies()
    {
        List<UnitController> aliveEnemies = new List<UnitController>();
        foreach (UnitController unit in enemyUnits)
        {
            if (unit.currentHP > 0) aliveEnemies.Add(unit);
        }
        return aliveEnemies;
    }

    /// <summary>
    /// 행동값이 가장 낮은 유닛을 다음 차례로 고르고, 그만큼 모든 유닛의 행동값을 줄입니다. (시간이 흐른 것과 같음)
    /// </summary>
    private UnitController GetNextUnitAndAdvanceTime(List<UnitController> aliveUnits)
    {
        UnitController nextUnit = null;
        float lowestAV = float.MaxValue;

        foreach (UnitController unit in aliveUnits)
        {
            if (unit.currentActionValue < lowestAV)
            {
                lowestAV = unit.currentActionValue;
                nextUnit = unit;
            }
        }

        foreach (UnitController unit in aliveUnits)
        {
            unit.currentActionValue -= lowestAV;
        }

        return nextUnit;
    }

    internal void RefreshTurnOrder()
    {
        if (state != BattleState.TurnProgress) return;
        RefreshAliveUnits();
        CalculateAndDisplayTurnOrder(aliveUnits);
    }

    /// <summary>행동값을 복사해 앞으로 5번의 차례를 미리 계산하고, 턴 순서 UI에 표시합니다.</summary>
    private void CalculateAndDisplayTurnOrder(List<UnitController> aliveUnits)
    {
        predictedTurns.Clear();
        previewActionValues.Clear();
        foreach (UnitController unit in aliveUnits)
            previewActionValues.Add(unit.currentActionValue);

        // 같은 행동값이면 실제 턴과 같이 생존 목록에서 앞에 있는 유닛이 먼저 행동합니다.
        for (int turn = 0; turn < TurnPreviewCount && aliveUnits.Count > 0; turn++)
        {
            int next = 0;
            for (int i = 1; i < previewActionValues.Count; i++)
            {
                if (previewActionValues[i] < previewActionValues[next]) next = i;
            }

            UnitController actor = aliveUnits[next];
            predictedTurns.Add(actor.unitPortrait);
            float elapsed = previewActionValues[next];
            for (int i = 0; i < previewActionValues.Count; i++)
                previewActionValues[i] -= elapsed;

            // 감전은 이 행동을 마치는 순간 해제되어 다음 행동값은 기본 속도로 계산합니다.
            previewActionValues[next] += actor.BaseActionValue;
        }

        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.UpdateTurnOrderUI(predictedTurns);
        }
    }

    // ==========================================
    // [5] 전투 종료
    // ==========================================
    private bool CheckBattleEnd(List<UnitController> aliveUnits)
    {
        bool hasPlayer = false;
        bool hasEnemy = false;

        foreach (UnitController unit in aliveUnits)
        {
            if (playerUnits.Contains(unit)) hasPlayer = true;
            else hasEnemy = true;
        }

        if (!hasPlayer)
        {
            state = BattleState.Lost;
            StartCoroutine(EndBattleAfterDeaths(playerUnits));
            return true;
        }
        if (!hasEnemy)
        {
            state = BattleState.Won;
            StartCoroutine(EndBattleAfterDeaths(enemyUnits));
            return true;
        }

        return false;
    }

    /// <summary>마지막으로 쓰러지는 유닛의 모션을 보여 준 뒤 전투 결과를 표시합니다.</summary>
    private IEnumerator EndBattleAfterDeaths(List<UnitController> defeatedUnits)
    {
        if (state == BattleState.Won)
        {
            if (!m_finalKillTriggered)
            {
                UnitController lastEnemy = defeatedUnits.FindLast(u => u != null);
                TriggerFinalKillMoment(lastEnemy);
            }

            // 33원정대 스타일: 막타 타격 직후 서서히 감속해 완전히 정지(timeScale = 0)한 뒤 승리 UI 표시
            ParrySlowMotion.Stop();

            const float slowDownDuration = 0.72f;
            const float startScale = 0.55f;
            float elapsed = 0f;
            while (elapsed < slowDownDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / slowDownDuration);
                float remain = 1f - t;
                Time.timeScale = startScale * (remain * remain);
                yield return null;
            }

            Time.timeScale = 0f;
            yield return new WaitForSecondsRealtime(0.16f);
            EndBattle();
            yield break;
        }

        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();

        float waited = 0f;
        while (waited < 4f && defeatedUnits.Exists(unit => unit != null && unit.IsPlayingDeath))
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return new WaitForSeconds(0.6f); // 쓰러진 모습을 잠깐 보여 줌
        EndBattle();
    }

    /// <summary>
    /// 승리: 전투 후 HP를 GameManager에 넘기고(다음 전투까지 유지) 이 몬스터를 필드에서 제거한 뒤 승리 패널.
    /// 패배: GameManager가 파티를 회복시키고 패배 패널.
    /// </summary>
    private void EndBattle()
    {
        if (state == BattleState.Won)
        {
            Debug.Log("전투 승리!");

            long experience = 0;
            var enemyCounts = new Dictionary<string, int>();
            var enemyOrder = new List<string>();
            foreach (UnitController enemy in enemyUnits)
            {
                if (enemy.currentHP <= 0 && enemy.EnemyData != null)
                    experience += Mathf.Max(0, enemy.EnemyData.experienceReward);

                string eName = enemy.EnemyData != null && !string.IsNullOrEmpty(enemy.EnemyData.monsterName)
                    ? enemy.EnemyData.monsterName
                    : enemy.unitName;
                if (!enemyCounts.ContainsKey(eName))
                {
                    enemyCounts[eName] = 0;
                    enemyOrder.Add(eName);
                }
                enemyCounts[eName]++;
            }

            var defeatedList = new List<BattleVictorySummary.EnemyEntry>(enemyOrder.Count);
            foreach (string eName in enemyOrder)
                defeatedList.Add(new BattleVictorySummary.EnemyEntry(eName, enemyCounts[eName]));

            RuneType acquiredRune = RuneType.None;
            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                var partyHP = new Dictionary<int, int>();
                foreach (KeyValuePair<UnitController, int> pair in m_unitPartyIndex)
                    partyHP[pair.Value] = pair.Key.currentHP;
                acquiredRune = gm.OnBattleWon(partyHP, experience);
            }

            var partySummary = new List<BattleVictorySummary.PartyEntry>();
            if (gm != null && gm.partyMembers != null)
            {
                for (int i = 0; i < gm.partyMembers.Length; i++)
                {
                    PlayerDataSO data = gm.partyMembers[i];
                    if (data == null) continue;
                    partySummary.Add(new BattleVictorySummary.PartyEntry(
                        data.playerName,
                        data.FacePortrait,
                        gm.GetPartyHP(i),
                        gm.GetMaxHealth(data),
                        gm.GetEquippedRunes(data)));
                }
            }

            int prevLv = gm != null ? gm.LastBattleReward.previousLevel : 1;
            int newLv = gm != null ? gm.LastBattleReward.newLevel : 1;
            long newExp = gm != null ? gm.LastBattleReward.newExperience : 0;
            long newReqExp = gm != null ? gm.LastBattleReward.newRequiredExperience : 10;
            float elapsed = Mathf.Max(0f, (m_battleEndTime > m_battleStartTime ? m_battleEndTime : Time.unscaledTime) - m_battleStartTime);

            var summary = new BattleVictorySummary(
                experience, acquiredRune,
                prevLv, newLv, newExp, newReqExp,
                elapsed,
                TotalDamageDealt, HighestSingleDamage, TotalDamageTaken,
                ParrySuccessCount, DodgeSuccessCount,
                defeatedList, partySummary);

            if (BattleUIManager.Instance != null)
                BattleUIManager.Instance.ShowVictoryOverlay(summary);
        }
        else if (state == BattleState.Lost)
        {
            Debug.Log("전투 패배");
            if (GameManager.Instance != null) GameManager.Instance.OnBattleLost();
            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowDefeatPanel();
            }
        }
    }
}