using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 편집용 커맨드 그래프(에디터 전용 에셋). 런타임은 export 된 <see cref="CommandGraphData"/> 만 로드한다.
/// 클래스가 에디터 어셈블리에 있으므로 빌드와 런타임에서 이 에셋을 로드할 수 없다.
///
/// 아래 편집 메서드는 Undo 를 기록하지 않는 저수준 연산이다. 에디터 UI 의 편집은 CommandGraphEditModel(4단계)을 거친다.
/// </summary>
[CreateAssetMenu(fileName = "CommandGraph", menuName = "Command Context/" + "Command Graph")]
public sealed class CommandGraph : ScriptableObject
{
    /// <summary>데이터 마이그레이션용 현재 버전.</summary>
    public const int CURRENT_VERSION = 1;

    /// <summary>노드 ID 없음. 발급되는 ID 는 1 부터 시작한다.</summary>
    public const int NO_NODE = 0;

    [SerializeField] private int identifier;
    [SerializeField] private CommandProgressPolicy progressPolicy;
    [SerializeField] private CommandResetFlag resetFlag;
    [SerializeField] private int entryNodeId = NO_NODE;
    [SerializeReference, ManagedReferenceType] private BeginCommandCondition beginCondition;

    [SerializeField] private List<CommandGraphNode> nodes = new List<CommandGraphNode>(16);
    [SerializeField] private List<CommandGraphEdge> edges = new List<CommandGraphEdge>(16);
    [SerializeField] private List<CommandGraphVariable> variables = new List<CommandGraphVariable>(4);

    /// <summary>다음에 발급할 노드 ID. 삭제된 ID 는 재사용하지 않는다.</summary>
    [SerializeField] private int nextNodeId = 1;
    [SerializeField] private int version = CURRENT_VERSION;

    [SerializeField] private CommandGraphData exportTarget;
    [SerializeField] private bool autoExportOnSave = true;

    /// <summary>샘플·작업 중 그래프용. 켜면 빌드 전 검사와 일괄 Export 에서 제외한다.</summary>
    [SerializeField] private bool excludeFromBuildCheck;

    public int Identifier { get => identifier; set => identifier = value; }
    public CommandProgressPolicy ProgressPolicy { get => progressPolicy; set => progressPolicy = value; }
    public CommandResetFlag ResetFlag { get => resetFlag; set => resetFlag = value; }
    public int EntryNodeId { get => entryNodeId; set => entryNodeId = value; }
    public BeginCommandCondition BeginCondition { get => beginCondition; set => beginCondition = value; }
    public CommandGraphData ExportTarget { get => exportTarget; set => exportTarget = value; }
    public bool AutoExportOnSave { get => autoExportOnSave; set => autoExportOnSave = value; }
    public bool ExcludeFromBuildCheck { get => excludeFromBuildCheck; set => excludeFromBuildCheck = value; }
    public int Version => version;

    public IReadOnlyList<CommandGraphNode> Nodes => nodes;
    public IReadOnlyList<CommandGraphEdge> Edges => edges;
    public IReadOnlyList<CommandGraphVariable> Variables => variables;

    public int AddNode(CommandContext context, Vector2 position)
    {
        Debug.Assert(context != null);

        int id = nextNodeId++;
        nodes.Add(new CommandGraphNode(id, position, context));
        return id;
    }

    public void RemoveNode(int nodeId)
    {
        int index = FindNodeIndex(nodeId);
        Debug.Assert(index >= 0, $"노드가 없습니다: {nodeId}");
        nodes.RemoveAt(index);

        // 노드에 붙은 연결도 함께 제거한다.
        for (int i = edges.Count - 1; i >= 0; i--)
        {
            if (edges[i].FromNodeId == nodeId || edges[i].ToNodeId == nodeId)
            {
                edges.RemoveAt(i);
            }
        }

        if (entryNodeId == nodeId)
        {
            entryNodeId = NO_NODE;
        }
    }

    /// <summary>출력 포트를 연결한다. 출력 포트 하나에는 연결 하나만 허용하므로 기존 연결은 교체된다.</summary>
    public void Connect(int fromNodeId, int fromPort, int toNodeId)
    {
        Disconnect(fromNodeId, fromPort);
        edges.Add(new CommandGraphEdge(fromNodeId, fromPort, toNodeId));
    }

    public void Disconnect(int fromNodeId, int fromPort)
    {
        for (int i = edges.Count - 1; i >= 0; i--)
        {
            if (edges[i].FromNodeId == fromNodeId && edges[i].FromPort == fromPort)
            {
                edges.RemoveAt(i);
            }
        }
    }

    public void AddVariable(CommandGraphVariable variable)
    {
        Debug.Assert(variable != null);
        variables.Add(variable);
    }

    public void RemoveVariableAt(int index)
    {
        variables.RemoveAt(index);
    }

    public int FindNodeIndex(int nodeId)
    {
        int loopCount = nodes.Count;
        for (int i = 0; i < loopCount; i++)
        {
            if (nodes[i].Id == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    public CommandGraphNode FindNodeOrNull(int nodeId)
    {
        int index = FindNodeIndex(nodeId);
        return index >= 0 ? nodes[index] : null;
    }
}
