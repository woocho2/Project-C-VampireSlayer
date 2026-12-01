// 임시 자동 테스트 (Claude 작업 검증용)
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class FieldMovementTest
{
    // 테스트 어셈블리는 Assembly-CSharp를 직접 참조할 수 없어 리플렉션으로 접근합니다.
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    IEnumerator MoveForwardAndMeasure(Component move, Component input, string label, Action<float> result)
    {
        Transform root = move.transform;
        var cc = root.GetComponent<CharacterController>();
        var moveInput = GameType("PlayerInputController").GetProperty("MoveInput");

        moveInput.SetValue(input, Vector2.zero);
        yield return new WaitForSeconds(0.5f);

        Vector3 p0 = root.position;
        moveInput.SetValue(input, new Vector2(0f, 1f)); // W 키를 누른 상태
        yield return new WaitForSeconds(1.5f);
        moveInput.SetValue(input, Vector2.zero);

        float moved = Vector3.Distance(Flat(root.position), Flat(p0));
        Debug.Log($"[TEST] {label}: 1.5초 동안 {moved:F2}m 이동 (grounded={cc.isGrounded}, y={root.position.y:F2})");
        result(moved);
    }

    [UnityTest]
    public IEnumerator Player_MovesForward_DavidAndTeres()
    {
        SceneManager.LoadScene("FieldScene");
        yield return null;
        yield return new WaitForSeconds(2.0f); // 시작 위치(y=1)에서 바닥에 착지할 때까지

        var move = (Component)UnityEngine.Object.FindAnyObjectByType(GameType("PlayerMoveController"));
        Assert.IsNotNull(move, "PlayerMoveController를 찾을 수 없습니다.");
        var input = move.GetComponent(GameType("PlayerInputController"));
        var party = move.GetComponent(GameType("PartyManager"));

        float davidMoved = 0f, teresMoved = 0f;
        yield return MoveForwardAndMeasure(move, input, "David", m => davidMoved = m);

        GameType("PartyManager").GetMethod("SwapToNextCharacter").Invoke(party, null);
        yield return null;
        yield return MoveForwardAndMeasure(move, input, "Teres", m => teresMoved = m);

        Assert.Greater(davidMoved, 1.0f, "David가 움직이지 않습니다.");
        Assert.Greater(teresMoved, 1.0f, "Teres가 움직이지 않습니다.");
    }
}
