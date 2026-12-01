using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// 타임라인 시그널을 받아 실제 동작을 실행합니다. (씬의 Signal Receiver에 연결됨)
/// 주의: 함수 이름과 매개변수를 바꾸면 Signal Receiver 연결이 끊어집니다.
///
/// 대상은 BattleManager의 CurrentAttacker / CurrentTarget 입니다.
/// </summary>
public class TimeLineController : MonoBehaviour
{
    // ==========================================
    // [1] 인트로 (BattleIntro 타임라인)
    // ==========================================
    public void Signal_PlayBattleIntro()
    {
        if (BattleManager.Instance != null && BattleManager.Instance.EnemyUnits.Count > 0 && BattleUIManager.Instance != null)
            BattleUIManager.Instance.PlayBattleStartUI(BattleManager.Instance.EnemyUnits[0].unitName);
    }

    public void Signal_MonsterNameEffect()
    {
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.MonsterNameEffect();
    }

    public void Signal_HideBattleIntro()
    {
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideBattleStartUI();
    }

    // ==========================================
    // [2] 이동 (PlayerAttack 타임라인)
    // ==========================================
    /// <summary>공격자가 대상 앞 1.5m까지 돌진합니다.</summary>
    public void Signal_DashToTarget()
    {
        UnitController attacker = BattleManager.Instance.CurrentAttacker;
        UnitController target = BattleManager.Instance.CurrentTarget;
        if (attacker == null || target == null) return;

        Vector3 direction = (attacker.transform.position - target.transform.position).normalized;
        direction.y = 0;
        Vector3 destination = target.transform.position + direction * 1.5f;
        attacker.transform.DOMove(destination, 0.5f).SetEase(Ease.OutExpo);
    }

    /// <summary>공격자가 제자리로 돌아갑니다.</summary>
    public void Signal_ReturnToOrigin()
    {
        UnitController attacker = BattleManager.Instance.CurrentAttacker;
        if (attacker != null) attacker.transform.DOMove(attacker.originalPosition, 0.5f).SetEase(Ease.OutQuad);
    }

    // ==========================================
    // [3] 애니메이션 트리거
    // ==========================================
    /// <summary>아군 전원 무기를 꺼냅니다. (인트로)</summary>
    public void Signal_DrawWeapon()
    {
        List<UnitController> players = BattleManager.Instance.PlayerUnits;
        foreach (UnitController unit in players) SetTrigger(unit, "DrawWeapon");
    }

    public void Signal_DoAttack() => SetTrigger(BattleManager.Instance.CurrentAttacker, "DoAttack");
    public void Signal_DoSkill1() => SetTrigger(BattleManager.Instance.CurrentAttacker, "DoSkill1");
    public void Signal_DoSkill2() => SetTrigger(BattleManager.Instance.CurrentAttacker, "DoSkill2");

    private static void SetTrigger(UnitController unit, string trigger)
    {
        if (unit == null) return;
        Animator anim = unit.GetComponentInChildren<Animator>();
        if (anim != null) anim.SetTrigger(trigger);
    }

    // ==========================================
    // [4] 데미지
    // ==========================================
    /// <summary>
    /// 아군 기본 공격의 타격 순간. 장착한 룬을 반영해 대상에게 데미지를 주고 화면을 흔듭니다.
    /// skillMultiplier는 시그널에 연결된 값이지만 현재는 쓰지 않습니다. (시그널 쪽 값이 0일 수 있어 그대로 곱하면 데미지가 0이 됨)
    /// </summary>
    public void Signal_ApplyDamageToEnemy(float skillMultiplier)
    {
        UnitController attacker = BattleManager.Instance.CurrentAttacker;
        UnitController target = BattleManager.Instance.CurrentTarget;
        if (attacker == null || target == null) return;

        target.TakeDamage(attacker.ApplyRuneDamageMultiplier(RuneType.Impact, attacker.power));
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.Shake(0.1f, 0.25f);
    }

    /// <summary>
    /// 기본 공격(EnemyAttack 타임라인)의 적 타격 순간. 공격 패턴이 없는 몬스터만 사용합니다.
    /// 패턴을 쓰는 몬스터는 타임라인의 Enemy Hit 마커로 판정합니다. (EnemyBattleController)
    /// </summary>
    public void Signal_ApplyDamageToPlayer()
    {
        UnitController attacker = BattleManager.Instance.CurrentAttacker;
        UnitController target = BattleManager.Instance.CurrentTarget;
        if (attacker == null || attacker.isPlayer || target == null) return;

        EnemyBattleController enemyController = attacker.GetComponent<EnemyBattleController>();
        if (enemyController != null) enemyController.ResolveEnemyAttack(target);
    }
}
