using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 편집용 커맨드 그래프(에디터 전용 에셋). 런타임은 export 된 <see cref="CommandGraphData"/> 만 로드한다.
/// 클래스가 에디터 어셈블리에 있으므로 빌드와 런타임에서 이 에셋을 로드할 수 없다.
///
/// 새 그래프는 Start 노드(ID <see cref="START_NODE_ID"/>) 1개를 가진 채 만들어지고, 진입 노드도 Start 를 가리킨다.
/// Start 노드는 추가·삭제할 수 없다.
///
/// 아래 편집 메서드는 Undo 를 기록하지 않는 저수준 연산이다. 에디터 UI 의 편집은 CommandGraphEditModel(4단계)을 거친다.
/// </summary>
public sealed class CommandGraph : ScriptableObject
{
    /// <summary>데이터 마이그레이션용 현재 버전.</summary>
    public const int CURRENT_VERSION = 1;

    /// <summary>노드 ID 없음.</summary>
    public const int NO_NODE = 0;

    /// <summary>Start 노드 ID. 일반 노드 ID 는 그다음 값부터 발급한다.</summary>
    public const int START_NODE_ID = 1;

    private const string CREATE_MENU_PATH = "Assets/Create/Command Context/Command Graph";
    private const string DEFAULT_ASSET_NAME = "CommandGraph.asset";

    [SerializeField] private int identifier;
    [SerializeField] private CommandProgressPolicy progressPolicy;
    [SerializeField] private CommandResetFlag resetFlag;
    [SerializeField] private int entryNodeId = START_NODE_ID;
    [SerializeReference, ManagedReferenceType] private BeginCommandCondition beginCondition;

    // 생성자(필드 초기화)에서 Start 노드를 넣으므로 에셋 메뉴와 CreateInstance 모두 Start 를 가진다. 기존 에셋은 역직렬화가 덮어쓴다.
    [SerializeField] private List<CommandGraphNode> nodes = CreateDefaultNodes();
    [SerializeField] private List<CommandGraphEdge> edges = new List<CommandGraphEdge>(16);
    [SerializeField] private List<CommandGraphVariable> variables = new List<CommandGraphVariable>(4);

    /// <summary>다음에 발급할 노드 ID. 삭제된 ID 는 재사용하지 않는다.</summary>
    [SerializeField] private int nextNodeId = START_NODE_ID + 1;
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

    /// <summary>Start 명령인지. Start 는 그래프 생성 시에만 만들어진다.</summary>
    public static bool IsStartContext(CommandContext context)
    {
        return context != null && context.CommandContextType == CommandContextType.Start;
    }

    public int AddNode(CommandContext context, Vector2 position)
    {
        Debug.Assert(context != null);
        Debug.Assert(!IsStartContext(context), "Start 노드는 추가할 수 없습니다.");

        int id = nextNodeId++;
        nodes.Add(new CommandGraphNode(id, position, context));
        return id;
    }

    /// <summary>노드를 지운다. 지운 노드가 진입 노드면 진입을 Start 로 되돌린다.</summary>
    public void RemoveNode(int nodeId)
    {
        Debug.Assert(nodeId != START_NODE_ID, "Start 노드는 삭제할 수 없습니다.");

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
            entryNodeId = START_NODE_ID;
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

    private static List<CommandGraphNode> CreateDefaultNodes()
    {
        List<CommandGraphNode> defaultNodes = new List<CommandGraphNode>(16);
        defaultNodes.Add(new CommandGraphNode(START_NODE_ID, Vector2.zero, new Start()));
        return defaultNodes;
    }

    #region 에셋 생성

    /// <summary>
    /// 에셋 생성 메뉴. identifier 를 기존 그래프 최대값 + 1 로 정해 만든다(생성 시 1회만, 이후 자동으로 바꾸지 않는다).
    /// CreateAssetMenu 대신 직접 메뉴를 쓰는 이유: 생성자에서는 AssetDatabase 를 쓸 수 없고, Reset 호출 여부는 생성 경로마다 다르다.
    /// </summary>
    [MenuItem(CREATE_MENU_PATH)]
    private static void CreateGraphAsset()
    {
        CommandGraph graph = CreateInstance<CommandGraph>();
        graph.identifier = FindNextIdentifier();
        ProjectWindowUtil.CreateAsset(graph, DEFAULT_ASSET_NAME);
    }

    /// <summary>프로젝트의 모든 그래프 identifier 최대값 + 1. 그래프가 없으면 1.</summary>
    public static int FindNextIdentifier()
    {
        List<CommandGraph> graphs = CommandGraphExporter.FindAllGraphs();
        int maxIdentifier = 0;
        int graphCount = graphs.Count;
        for (int i = 0; i < graphCount; i++)
        {
            if (graphs[i].identifier > maxIdentifier)
            {
                maxIdentifier = graphs[i].identifier;
            }
        }

        Debug.Assert(maxIdentifier < int.MaxValue, "identifier 가 최대값에 도달했습니다.");
        return maxIdentifier + 1;
    }

    #endregion
}
