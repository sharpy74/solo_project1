using System;
using UnityEngine;

/// <summary>
/// 편집용 그래프 연결. 노드 ID 기준으로 저장하므로 YAML 머지 충돌 시에도 참조가 깨지지 않는다.
/// 흐름 입력 포트는 노드당 1개이고, 출력 포트 하나에는 연결도 하나만 허용한다.
/// </summary>
[Serializable]
public struct CommandGraphEdge
{
    [SerializeField] private int fromNodeId;
    [SerializeField] private int fromPort;
    [SerializeField] private int toNodeId;

    public int FromNodeId => fromNodeId;
    public int FromPort => fromPort;
    public int ToNodeId => toNodeId;

    public CommandGraphEdge(int fromNodeId, int fromPort, int toNodeId)
    {
        this.fromNodeId = fromNodeId;
        this.fromPort = fromPort;
        this.toNodeId = toNodeId;
    }
}
