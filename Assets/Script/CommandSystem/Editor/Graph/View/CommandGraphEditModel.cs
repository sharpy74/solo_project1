using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 그래프 창의 모든 편집 연산을 한 곳에서 처리한다.
/// 각 공개 메서드는 Undo 1단계로 기록되고(<see cref="Undo.RecordObject"/>), 끝나면 SetDirty 후 <see cref="Changed"/> 를 알린다.
/// 저수준 편집은 <see cref="CommandGraph"/> 의 메서드(Undo 미기록)를 그대로 쓴다.
/// </summary>
public sealed class CommandGraphEditModel
{
    private readonly List<CommandGraphEdge> edgeBuffer = new List<CommandGraphEdge>(8);

    public CommandGraph Graph { get; }

    /// <summary>편집이 끝날 때마다 호출된다. 창은 이때 뷰를 다시 만든다.</summary>
    public event Action Changed;

    public CommandGraphEditModel(CommandGraph graph)
    {
        Debug.Assert(graph != null);
        Graph = graph;
    }

    /// <summary>명령 타입으로 노드를 만든다. 생성한 노드 ID 를 반환한다.</summary>
    public int AddNode(Type contextType, Vector2 position)
    {
        Begin("노드 추가");
        int id = Graph.AddNode(CreateContext(contextType), position);
        End();
        return id;
    }

    /// <summary>
    /// 노드를 만들고 기존 포트와 연결한다(Undo 1단계).
    /// fromOutput 이 true 면 (anchorNode, anchorPort) → 새 노드 입력, false 면 새 노드 출력 0 → anchorNode 입력.
    /// 새 노드에 출력 포트가 없으면 연결하지 않는다.
    /// </summary>
    public int AddNodeConnected(Type contextType, Vector2 position, int anchorNodeId, int anchorPort, bool fromOutput)
    {
        CommandGraphNode anchor = Graph.FindNodeOrNull(anchorNodeId);
        Debug.Assert(anchor != null, $"노드가 없습니다: {anchorNodeId}");
        Debug.Assert(fromOutput || anchor.Context == null || anchor.Context.HasInputPort, $"입력 포트가 없는 노드입니다: {anchorNodeId}");

        Begin("노드 추가 후 연결");
        CommandContext context = CreateContext(contextType);
        int id = Graph.AddNode(context, position);

        if (fromOutput)
        {
            Graph.Connect(anchorNodeId, anchorPort, id);
        }
        else if (context.OutputPortCount > 0)
        {
            Graph.Connect(id, 0, anchorNodeId);
        }
        End();
        return id;
    }

    /// <summary>
    /// 복사 데이터의 노드를 붙여넣는다(Undo 1단계). 노드 ID 는 새로 발급하고, 복사 데이터 안의 연결만 새 ID 로 바꿔 복제한다.
    /// 위치는 복사 데이터 전체를 offset 만큼 옮긴다. 진입 노드 지정은 복사하지 않는다.
    /// 명령 객체는 호출하는 쪽이 이미 새 인스턴스로 만든 것을 그대로 쓴다(<see cref="CommandGraphClipboard.TryDeserialize"/>).
    /// </summary>
    /// <returns>새 노드 ID 목록(붙여넣은 순서). 타입을 찾을 수 없는 명령은 건너뛴다.</returns>
    public List<int> PasteNodes(List<CommandGraphClipboardPayload.Entry> entries, List<CommandGraphEdge> copiedEdges, Vector2 offset)
    {
        Debug.Assert(entries != null && copiedEdges != null);

        List<int> newIds = new List<int>(entries.Count);
        Dictionary<int, int> idMap = new Dictionary<int, int>(entries.Count);

        Begin(entries.Count == 1 ? "노드 붙여넣기" : $"노드 {entries.Count}개 붙여넣기");

        int entryCount = entries.Count;
        for (int i = 0; i < entryCount; i++)
        {
            CommandGraphClipboardPayload.Entry entry = entries[i];
            // 클립보드는 외부 데이터이므로 Start(그래프당 1개)가 들어 있으면 명시적으로 건너뛴다.
            if (entry.context == null || CommandGraph.IsStartContext(entry.context) || idMap.ContainsKey(entry.id))
            {
                continue;
            }

            int newId = Graph.AddNode(entry.context, entry.position + offset);
            Graph.FindNodeOrNull(newId).Description = entry.description;
            idMap.Add(entry.id, newId);
            newIds.Add(newId);
        }

        int edgeCount = copiedEdges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            CommandGraphEdge edge = copiedEdges[i];
            if (!idMap.TryGetValue(edge.FromNodeId, out int from) || !idMap.TryGetValue(edge.ToNodeId, out int to))
            {
                continue;
            }

            // 복사 이후 포트 수가 달라진 경우를 대비해 범위 안의 포트만 잇는다.
            CommandContext context = Graph.FindNodeOrNull(from).Context;
            if (edge.FromPort >= 0 && edge.FromPort < context.OutputPortCount)
            {
                Graph.Connect(from, edge.FromPort, to);
            }
        }

        End();
        return newIds;
    }

    /// <summary>노드를 지운다. Start 노드는 지울 수 없으므로 건너뛰고, 지울 노드가 없으면 Undo 단계도 만들지 않는다.</summary>
    public void RemoveNodes(IReadOnlyList<int> nodeIds)
    {
        Debug.Assert(nodeIds != null);

        int loopCount = nodeIds.Count;
        int removeCount = 0;
        for (int i = 0; i < loopCount; i++)
        {
            if (nodeIds[i] != CommandGraph.START_NODE_ID)
            {
                removeCount++;
            }
        }

        if (removeCount == 0)
        {
            return;
        }

        Begin(removeCount == 1 ? "노드 삭제" : $"노드 {removeCount}개 삭제");
        for (int i = 0; i < loopCount; i++)
        {
            if (nodeIds[i] != CommandGraph.START_NODE_ID)
            {
                Graph.RemoveNode(nodeIds[i]);
            }
        }
        End();
    }

    /// <summary>여러 노드의 위치를 한 번에 바꾼다(드래그 1회 = Undo 1단계).</summary>
    public void MoveNodes(IReadOnlyList<int> nodeIds, IReadOnlyList<Vector2> positions)
    {
        Debug.Assert(nodeIds != null && positions != null && nodeIds.Count == positions.Count);
        if (nodeIds.Count == 0)
        {
            return;
        }

        Begin(nodeIds.Count == 1 ? "노드 이동" : $"노드 {nodeIds.Count}개 이동");
        int loopCount = nodeIds.Count;
        for (int i = 0; i < loopCount; i++)
        {
            CommandGraphNode node = Graph.FindNodeOrNull(nodeIds[i]);
            Debug.Assert(node != null, $"노드가 없습니다: {nodeIds[i]}");
            node.Position = positions[i];
        }
        End();
    }

    /// <summary>출력 포트를 연결한다. 출력 포트 하나에는 연결 하나만 허용하므로 기존 연결은 교체된다.</summary>
    public void Connect(int fromNodeId, int fromPort, int toNodeId)
    {
        CommandGraphNode from = Graph.FindNodeOrNull(fromNodeId);
        CommandGraphNode to = Graph.FindNodeOrNull(toNodeId);
        Debug.Assert(from != null && to != null, "연결할 노드가 없습니다.");
        Debug.Assert(from.Context != null && fromPort >= 0 && fromPort < from.Context.OutputPortCount, $"출력 포트 범위 밖: {fromPort}");
        Debug.Assert(to.Context == null || to.Context.HasInputPort, $"입력 포트가 없는 노드입니다: {toNodeId}");

        Begin("연결");
        Graph.Connect(fromNodeId, fromPort, toNodeId);
        End();
    }

    public void Disconnect(int fromNodeId, int fromPort)
    {
        Begin("연결 해제");
        Graph.Disconnect(fromNodeId, fromPort);
        End();
    }

    /// <summary>노드로 들어오는 연결을 모두 해제한다.</summary>
    public void DisconnectInput(int toNodeId)
    {
        CollectEdges(edge => edge.ToNodeId == toNodeId);
        if (edgeBuffer.Count == 0)
        {
            return;
        }

        Begin("들어오는 연결 해제");
        RemoveBufferedEdges();
        End();
    }

    public void SetEntryNode(int nodeId)
    {
        Debug.Assert(nodeId == CommandGraph.NO_NODE || Graph.FindNodeIndex(nodeId) >= 0, $"노드가 없습니다: {nodeId}");

        Begin("진입 노드 지정");
        Graph.EntryNodeId = nodeId;
        End();
    }

    /// <summary>출력 포트 수가 줄어 범위를 벗어난 포트의 연결을 지운다. 지운 연결이 있으면 true(Undo 1단계).</summary>
    public bool PruneDanglingEdges()
    {
        CollectEdges(IsDangling);
        if (edgeBuffer.Count == 0)
        {
            return false;
        }

        Begin("끊어진 연결 정리");
        RemoveBufferedEdges();
        End();
        return true;
    }

    public bool HasDanglingEdges()
    {
        IReadOnlyList<CommandGraphEdge> edges = Graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            if (IsDangling(edges[i]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 출발 노드는 있지만 포트가 범위를 벗어난 연결. 타입 누락(Missing) 노드의 연결은 포트 수를 알 수 없으므로 지우지 않는다.
    /// </summary>
    private bool IsDangling(CommandGraphEdge edge)
    {
        CommandGraphNode from = Graph.FindNodeOrNull(edge.FromNodeId);
        return from != null && from.Context != null && edge.FromPort >= from.Context.OutputPortCount;
    }

    private void CollectEdges(Predicate<CommandGraphEdge> match)
    {
        edgeBuffer.Clear();
        IReadOnlyList<CommandGraphEdge> edges = Graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            if (match(edges[i]))
            {
                edgeBuffer.Add(edges[i]);
            }
        }
    }

    private void RemoveBufferedEdges()
    {
        // 출력 포트당 연결은 1개이므로 (출발 노드, 포트) 해제로 해당 연결만 지워진다.
        int loopCount = edgeBuffer.Count;
        for (int i = 0; i < loopCount; i++)
        {
            Graph.Disconnect(edgeBuffer[i].FromNodeId, edgeBuffer[i].FromPort);
        }
        edgeBuffer.Clear();
    }

    private static CommandContext CreateContext(Type contextType)
    {
        Debug.Assert(contextType != null && typeof(CommandContext).IsAssignableFrom(contextType) && !contextType.IsAbstract, $"명령 타입이 아닙니다: {contextType}");
        return (CommandContext)Activator.CreateInstance(contextType);
    }

    /// <summary>
    /// 편집 1건을 독립된 Undo 단계로 시작한다. 같은 이벤트 안에서 연속 호출돼도 단계가 합쳐지지 않게 그룹을 올린다.
    /// </summary>
    private void Begin(string undoName)
    {
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(undoName);
        Undo.RecordObject(Graph, undoName);
    }

    private void End()
    {
        UnityEditor.EditorUtility.SetDirty(Graph);
        Changed?.Invoke();
    }
}
