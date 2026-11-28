using System.Collections.Generic;
using UnityEngine;
using Unity.Collections;

/// <summary>
/// 구 구조의 명령 컨테이너. 편집용 CommandGraph / 런타임용 CommandGraphData 로 대체되었으며 설계 문서 10장 6단계에서 삭제한다.
/// 기존 에셋과 인스펙터를 유지하기 위해 필드만 남기고 실행 코드는 제거했다.
/// </summary>
[CreateAssetMenu(fileName = "CommandContextContainer", menuName = "Command Context/" + "Command Context Container")]
public class CommandContextContainer : ScriptableObject
{
    [SerializeField] private int identifier;
    public int Identifier => identifier;

    [SerializeField] private CommandResetFlag resetFlag;
    public CommandResetFlag ResetFlag => resetFlag;

#pragma warning disable 0414 // 삭제 예정 클래스. 직렬화 유지용 필드
    [SerializeField] private CommandContextNode rootNode;
    [ReadOnly][SerializeField] private List<CommandContextNode> allNodes; //savepoint 탐색용
#pragma warning restore 0414
}
