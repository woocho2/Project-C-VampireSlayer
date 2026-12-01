# Project C 코드를 직접 읽고 수정하는 방법

## David가 선택창에서 W를 눌렀을 때

스킬 2의 피해량을 바꾸는 작업부터 시작해 보자. 캐릭터 한 명의 수치, 모든 캐릭터가 공유하는 규칙, 화면에 보이는 결과가 각각 어디에 있는지 한 번에 따라갈 수 있다.

1. Unity의 Project 창에서 `Assets/4. CharacterData/David F. Bilen.asset`을 선택한다. Inspector의 `Battle Skills`에서 두 번째 항목을 펼친다. 목록 인덱스는 0부터 세므로 스킬 2는 인덱스 1이다. 현재 AP 비용은 5, 피해 배율은 3.5, 애니메이션은 One Hand Club Combo다.
2. IDE에서 `PlayerBattleController.Update`에 들어간다. E로 스킬 창을 열고 첫 페이지에서 W를 누르면 `BattleSkillMenu.Select`가 고른 인덱스 1이 `TryStartSkill(1)`로 전달된다. `TryStartSkill`은 현재 턴과 대상을 확인한 뒤 스킬 데이터를 꺼낸다. `ConsumeAP`가 실패하면 여기서 돌아간다. AP가 부족한데 모션이 재생되는 문제라면 이 지점에 중단점을 둔다.
3. `SkillRoutine`은 피해를 계산하고, 돌진하고, 타이밍 입력을 기다린다. `yield return timing.Play()` 다음 줄은 두 번의 판정이 끝난 뒤 실행된다. 둘 다 성공하면 피해에 1.5를 곱한다. 이후 클립의 `hitPoint`에서 `HitEnemy`가 호출된다. 칼이 닿기 전에 HP가 줄어들면 Inspector에서 이 값을 먼저 확인한다.
4. `UnitController.TakeDamage`에서 대상의 HP가 변한다. 공격자 쪽 배율은 `BattleDamage.Outgoing`, 방어자 쪽 보정은 `BattleDamage.Incoming`에 있다. HP가 예상과 다르면 `TakeDamage`에 중단점을 두고 전달받은 피해와 최종 피해를 비교한다.

**연습** — Play 모드에 들어가기 전에 David의 스킬 2 배율을 3.5에서 4로 바꾼다. 공격력 15인 David가 AP를 5 이상 모은 뒤 E로 선택창을 열고 W를 눌러 보자. 타이밍을 놓치면 60, 두 번 모두 맞히면 90이 예상된다. 확인 후 배율을 3.5로 돌린다. 기본 설정에서는 `Mathf.RoundToInt(15 × 3.5)`가 52이므로 예상 피해는 52와 78이다.

## 필드에서 전투를 마칠 때까지

| 작업 | 먼저 열 파일과 함수 | 직접 추적할 값 |
| --- | --- | --- |
| 이동이나 필드 선제공격 수정 | `PlayerInputController`, `PlayerMoveController`, `PlayerCombatController.TryFieldStrike` | 입력을 읽었는지, 이동 중인지, 필드 베기가 적을 잡았는지 |
| 적과 접촉한 뒤 전투 시작 | `EnemyController`, `GameManager.StartBattleTransition` | 조우한 몬스터 목록과 선제공격 여부 |
| 전투 참가자와 차례 결정 | `BattleManager.SetupBattle`, `TurnLoopRoutine` | 살아 있는 유닛, 현재 행동값, 이번 행동자 |
| 뱀파이어의 공격이나 패링 타이밍 수정 | `EnemyBattleController.PickPattern`, `PatternRoutine`, `EnemyHitMarker` | 현재 HP 비율에서 선택 가능한 패턴과 타임라인의 타격 시점 |
| 룬의 피해 효과 수정 | `RuneEffects.Apply`, `BattleDamage.Outgoing` | 누가 룬을 장착했는지, 피해 종류가 일반 공격·스킬·반격 중 무엇인지 |
| 상호작용 대사와 보상 수정 | 필드 오브젝트의 `FieldDialogueTarget`, `FieldUIManager.HandleFieldUIInput` | 대상의 거리, 대사 배열, 보상 룬, 파티 회복 여부 |
| 전투 종료 후 필드 HP 확인 | `BattleManager.EndBattle`, `GameManager.OnBattleWon` | 전투 유닛이 어느 파티 슬롯의 HP를 갱신하는지 |

`PlayerDataSO`는 캐릭터의 기본 설정, `UnitController`는 이번 전투의 현재 상태, `GameManager`는 씬을 건너서 가져갈 상태를 맡는다. 예를 들어 기본 최대 HP는 캐릭터 에셋에서 바꾸고, 피격 후 남은 HP는 전투 유닛에서 확인하며, 다음 전투에 진입할 HP는 `GameManager.GetPartyHP`에서 확인한다.

## 이번 최적화의 원리

**턴 순서** — 행동값이 가장 작은 유닛이 먼저 움직인다. 예를 들어 David의 남은 행동값이 20, 적이 35라면 20만큼 시간을 진행해 두 값은 0과 15가 된다. David가 행동을 마치면 자신의 행동값을 `10000 / 속도`로 채운다. 속도 200이면 50이므로 다음 차례는 행동값 15인 적이다. 값이 같으면 생존 목록에서 먼저 만난 유닛이 우선이다.

화면 위 초상화 다섯 칸은 이 규칙을 복사한 숫자에 적용한 예측이다. `RefreshAliveUnits`가 아군부터 생존 유닛을 모으면, `CalculateAndDisplayTurnOrder`가 같은 인덱스에 행동값을 복사한다. 예측 중에는 이 숫자들만 바뀐다. 리스트는 한 번 만들고 다음 호출 때 `Clear()`해서 내부 공간을 재사용한다. 차례 계산 규칙을 바꿀 때는 `GetNextUnitAndAdvanceTime`의 실제 순서와 초상화 순서를 함께 확인한다.

**필드 대화** — 플레이어와 오브젝트의 거리는 움직일 때마다 달라진다. 대사 내용은 오브젝트를 편집하거나 활성화할 때 준비할 수 있다. `FieldDialogueTarget.RefreshDialogueLines`에서 빈 줄을 걸러 두고, 매 프레임 실행되는 `FindClosest`에서는 거리와 준비된 대사의 개수만 확인한다. Inspector에서 대사를 고치면 `OnValidate`가 이 목록을 다시 만든다.

## 직접 새 규칙을 쓰는 연습

충격의 룬이 스킬에도 적용되는지 확인하고 싶다면 먼저 기대 결과를 두 줄로 적어 보자. 현재 규칙에서 충격의 룬을 장착한 공격력 15의 David는 일반 공격으로 30, 스킬 2 타이밍을 놓쳤을 때는 52의 피해를 준다. `RuneEffects`의 표에서 `RuneType.Impact`와 짝을 이루는 `DamageSource`를 찾으면 두 결과가 다른 이유를 알 수 있다.

그다음 **스킬 피해만 2배로 만드는 룬**의 계산 부분을 직접 작성해 보자. `RuneType` 열거형의 끝에 새 값을 추가하고, `RuneEffects.Table`에 그 값과 `(DamageSource.Skill, 2f)`를 연결한다. 첫 확인 지점은 `Apply`의 `gm.IsRuneEquippedBy`다. 이 룬을 실제로 얻고 장착하게 하려면 필드 대상의 `rewardRune`과 캐릭터 창의 `runeCards`에도 새 값을 연결해야 한다. 일반 공격 15, 스킬 2 기본 피해 104, 두 번 적중 시 156을 각각 확인하면 계산과 장착 경로를 함께 검증할 수 있다.
