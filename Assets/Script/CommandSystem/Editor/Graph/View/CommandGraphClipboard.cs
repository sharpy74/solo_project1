using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 노드 복사 데이터. 선택 노드(명령 객체 포함)와 선택 범위 안의 연결을 EditorJsonUtility 로 JSON 문자열로 만든다.
/// 문자열에서 되살리면 명령 객체가 새 인스턴스로 만들어지므로 깊은 복사가 된다(설계 문서 4.3 확인 결과와 같은 방식).
/// 복사·잘라내기는 시스템 클립보드(<see cref="EditorGUIUtility.systemCopyBuffer"/>)를 쓴다. 다른 그래프로 붙여넣기와 도메인 리로드 후 붙여넣기가 가능하다.
/// </summary>
public static class CommandGraphClipboard
{
    /// <summary>클립보드 문자열 머리말. 다른 프로그램에서 복사한 텍스트와 구분한다.</summary>
    public const string PREFIX = "CommandGraphClipboard/1\n";

    /// <summary>선택 노드를 문자열로 만든다. 노드가 하나도 없으면 null.</summary>
    public static string Serialize(CommandGraph graph, IReadOnlyList<int> nodeIds)
    {
        Debug.Assert(graph != null && nodeIds != null);

        CommandGraphClipboardPayload payload = ScriptableObject.CreateInstance<CommandGraphClipboardPayload>();
        HashSet<int> included = new HashSet<int>();

        int idCount = nodeIds.Count;
        for (int i = 0; i < idCount; i++)
        {
            // Start 는 그래프당 1개이므로 복사하지 않는다.
            CommandGraphNode node = graph.FindNodeOrNull(nodeIds[i]);
            if (node == null || CommandGraph.IsStartContext(node.Context) || !included.Add(node.Id))
            {
                continue;
            }

            payload.nodes.Add(new CommandGraphClipboardPayload.Entry { id = node.Id, position = node.Position, context = node.Context, description = node.Description });
        }

        // 선택 범위 안의 연결만 복사한다(밖으로 나가거나 들어오는 연결은 제외).
        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            if (included.Contains(edges[i].FromNodeId) && included.Contains(edges[i].ToNodeId))
            {
                payload.edges.Add(edges[i]);
            }
        }

        string text = payload.nodes.Count > 0 ? PREFIX + EditorJsonUtility.ToJson(payload) : null;
        UnityEngine.Object.DestroyImmediate(payload);
        return text;
    }

    public static bool CanDeserialize(string text)
    {
        return !string.IsNullOrEmpty(text) && text.StartsWith(PREFIX, StringComparison.Ordinal);
    }

    /// <summary>
    /// 문자열에서 노드·연결을 되살린다. 명령 객체는 새 인스턴스다.
    /// - 머리말이 없는 텍스트(다른 프로그램에서 복사한 내용)는 false 를 반환한다.
    /// - 머리말은 있지만 JSON 이 깨진 경우(사람이 손으로 고친 경우)는 처리하지 않는다(설계 문서 9.6-2).
    ///   EditorJsonUtility 가 ArgumentException 을 던지며, 노드를 추가하기 전이라 그래프·Undo 기록은 바뀌지 않는다.
    ///   UI 이벤트 콜백에서 난 예외는 Unity 가 콘솔 로그로 남기므로 원인은 로그로 확인한다.
    /// - 타입을 찾을 수 없는 명령(이름 변경·삭제)은 context 가 null 인 채로 돌아온다(붙여넣을 때 건너뜀).
    /// </summary>
    public static bool TryDeserialize(string text, List<CommandGraphClipboardPayload.Entry> nodes, List<CommandGraphEdge> edges)
    {
        Debug.Assert(nodes != null && edges != null);
        nodes.Clear();
        edges.Clear();

        if (!CanDeserialize(text))
        {
            return false;
        }

        CommandGraphClipboardPayload payload = ScriptableObject.CreateInstance<CommandGraphClipboardPayload>();
        EditorJsonUtility.FromJsonOverwrite(text.Substring(PREFIX.Length), payload);
        nodes.AddRange(payload.nodes);
        edges.AddRange(payload.edges);
        UnityEngine.Object.DestroyImmediate(payload);
        return nodes.Count > 0;
    }

    /// <summary>선택 노드를 시스템 클립보드에 복사한다. 복사한 노드가 있으면 true.</summary>
    public static bool Copy(CommandGraph graph, IReadOnlyList<int> nodeIds)
    {
        string text = Serialize(graph, nodeIds);
        if (text == null)
        {
            return false;
        }

        EditorGUIUtility.systemCopyBuffer = text;
        return true;
    }

    public static bool CanPaste()
    {
        return CanDeserialize(EditorGUIUtility.systemCopyBuffer);
    }
}
