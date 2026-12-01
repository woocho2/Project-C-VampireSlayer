using UnityEngine;

// �� Ŭ������ ����Ƽ���� �÷��̾��� �⺻ ����, ����, �̵� �� ���� ������ ���� ���Ϸ� ����(ScriptableObject)�� �� �ְ� ���ݴϴ�.
[CreateAssetMenu(fileName = "New Player Data", menuName = "TurnBased/Player Data")]
public class PlayerDataSO : ScriptableObject
{
    [Header("�⺻ ����")]
    public string playerName = "Hero";                  // �÷��̾��� �̸� (�⺻��: Hero)
    public GameObject playerPrefab;                     // ���� ������ ��ȯ�� �÷��̾� ������
    public GameObject fieldPlayerPrefab;                // �ʵ� ������ ������ �÷��̾� ������
    public Sprite playerturnSprite;                     // ���� UI ��� ���� �÷��̾� �ʻ�ȭ �̹���

    [Header("���� ����")]
    public int maxHealth = 100;                         // �ִ� ü��
    public int currentHealth = 100;                     // ���� ü��
    public int maxAP = 5;
    public int currentAP = 2;
    public int power = 15;                         // �⺻ ���ݷ�
    public int defense = 50;
    public int baseSpeed = 5;                           // �⺻ �ӵ� ����

    [Header("�ʵ� �̵� �� ȸ�� ��ġ")]
    public float walkSpeed = 4f;                        // �ȱ� �̵� �ӵ�
    public float runSpeed = 10f;                        // �޸��� �̵� �ӵ�
    public float jumpHeight = 2f;                       // ���� ����
    public float gravity = -19.62f;                      // ����� �߷� ��
    public float rotationSpeed = 5f;                    // ȸ�� �ӵ�

    [Header("�ʵ� ������ ����")]
    public float acceleration = 15f;                    // ���ӵ� (�ӵ��� �ٴ� ���� ����)
    public float deceleration = 2f;                     // ���ӵ� (���� �� �̲������� ����)

    [Header("�ʵ� ���� ����")]
    public float startBattleTime = 10f;                 // ���� ���� ����(�ߵ� ��)�� �����ϴ� �ð�
}