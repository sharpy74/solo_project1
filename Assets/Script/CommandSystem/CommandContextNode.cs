using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 구 구조의 명령 노드. 그래프 노드(CommandGraph)로 대체되었으며 설계 문서 10장 6단계에서 삭제한다.
/// 기존 에셋의 직렬화 데이터를 유지하기 위해 필드만 남기고 실행 코드는 제거했다.
/// </summary>
[CreateAssetMenu(fileName = "CommandContextNode", menuName = "Command Context/" + "Command Context Node")]
public class CommandContextNode : ScriptableObject
{
#pragma warning disable 0414 // 삭제 예정 클래스. 직렬화 유지용 필드
    [SerializeReference] private List<CommandContext> commandContexts = new List<CommandContext>(8);

    [SerializeField] private BeginCommandConditionType beginConditionType;
    [SerializeReference] private BeginCommandCondition beginCondition;

    [SerializeField] private bool requireSave;
#pragma warning restore 0414
}
