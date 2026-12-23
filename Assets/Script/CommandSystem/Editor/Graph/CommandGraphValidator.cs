using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public enum CommandGraphIssueSeverity
{
    Warning,
    Error,
}

/// <summary>검증 결과 항목 하나. nodeId 가 <see cref="CommandGraph.NO_NODE"/> 면 그래프 전체에 대한 항목이다.</summary>
public readonly struct CommandGraphIssue
{
    public readonly CommandGraphIssueSeverity severity;
    public readonly int nodeId;
    public readonly string message;

    public CommandGraphIssue(CommandGraphIssueSeverity severity, int nodeId, string message)
    {
        this.severity = severity;
        this.nodeId = nodeId;
        this.message = message;
    }

    public static CommandGraphIssue Error(int nodeId, string message) => new CommandGraphIssue(CommandGraphIssueSeverity.Error, nodeId, message);
    public static CommandGraphIssue Warning(int nodeId, string message) => new CommandGraphIssue(CommandGraphIssueSeverity.Warning, nodeId, message);

    public override string ToString()
    {
        string target = nodeId == CommandGraph.NO_NODE ? "그래프" : $"노드 {nodeId}";
        return $"[{(severity == CommandGraphIssueSeverity.Error ? "오류" : "경고")}] {target}: {message}";
    }
}

public sealed class CommandGraphValidationResult
{
    public readonly List<CommandGraphIssue> issues = new List<CommandGraphIssue>(8);

    /// <summary>기본 구조 검사를 통과했을 때만 만들어진다. 실패하면 null.</summary>
    public CommandGraphAnalysis Analysis { get; internal set; }

    public bool HasError
    {
        get
        {
            int loopCount = issues.Count;
            for (int i = 0; i < loopCount; i++)
            {
                if (issues[i].severity == CommandGraphIssueSeverity.Error)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public int Count(CommandGraphIssueSeverity severity)
    {
        int count = 0;
        int loopCount = issues.Count;
        for (int i = 0; i < loopCount; i++)
        {
            if (issues[i].severity == severity)
            {
                count++;
            }
        }
        return count;
    }

    public string ToReport()
    {
        StringBuilder builder = new StringBuilder(256);
        int loopCount = issues.Count;
        for (int i = 0; i < loopCount; i++)
        {
            builder.AppendLine(issues[i].ToString());
        }
        return builder.ToString();
    }
}

/// <summary>
/// 그래프 검증기. Export 전 필수로 실행한다(설계 문서 7장).
/// </summary>
public static class CommandGraphValidator
{
    public static CommandGraphValidationResult Validate(CommandGraph graph)
    {
        Debug.Assert(graph != null);

        CommandGraphValidationResult result = new CommandGraphValidationResult();
        List<CommandGraphIssue> issues = result.issues;

        bool isStructureValid = ValidateStructure(graph, issues);
        ValidateIdentifier(graph, issues);
        ValidateVariables(graph, issues);
        ValidateSerializedReferences(graph, issues);

        if (!isStructureValid)
        {
            return result;
        }

        CommandGraphAnalysis analysis = new CommandGraphAnalysis(graph, issues);
        result.Analysis = analysis;

        if (analysis.entryIndex == CommandGraphData.NO_TARGET)
        {
            issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, "진입 노드가 지정되지 않았거나 존재하지 않습니다."));
        }

        ValidateNodes(analysis, issues);
        return result;
    }

    /// <summary>ID 중복, 잘못된 연결, 포트 중복 연결, null·Missing 명령, 명령 인스턴스 공유. 하나라도 있으면 분석을 하지 않는다.</summary>
    private static bool ValidateStructure(CommandGraph graph, List<CommandGraphIssue> issues)
    {
        int errorCountBefore = CountErrors(issues);

        if (SerializationUtility.HasManagedReferencesWithMissingTypes(graph))
        {
            issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, "타입을 찾을 수 없는 명령/조건이 있습니다(클래스 이름 변경·삭제). [MovedFrom] 으로 복구하거나 노드를 다시 만드세요."));
        }

        IReadOnlyList<CommandGraphNode> nodes = graph.Nodes;
        int nodeCount = nodes.Count;
        Dictionary<int, CommandGraphNode> nodeById = new Dictionary<int, CommandGraphNode>(nodeCount);
        HashSet<CommandContext> contexts = new HashSet<CommandContext>();

        for (int i = 0; i < nodeCount; i++)
        {
            CommandGraphNode node = nodes[i];
            if (node.Id == CommandGraph.NO_NODE || !nodeById.TryAdd(node.Id, node))
            {
                issues.Add(CommandGraphIssue.Error(node.Id, "노드 ID 가 중복되었거나 올바르지 않습니다."));
                continue;
            }

            if (node.Context == null)
            {
                issues.Add(CommandGraphIssue.Error(node.Id, "명령이 지정되지 않았습니다(null 또는 Missing 타입)."));
                continue;
            }

            if (!contexts.Add(node.Context))
            {
                issues.Add(CommandGraphIssue.Error(node.Id, "다른 노드와 같은 명령 인스턴스를 공유합니다."));
            }

            // Start 는 ID 1 로 정확히 1개. 편집기로는 어길 수 없고 YAML 직접 수정 등에서만 생긴다.
            bool isStart = CommandGraph.IsStartContext(node.Context);
            if (isStart != (node.Id == CommandGraph.START_NODE_ID))
            {
                issues.Add(CommandGraphIssue.Error(node.Id, isStart
                    ? $"Start 노드의 ID 는 {CommandGraph.START_NODE_ID} 이어야 합니다(Start 는 그래프당 1개)."
                    : $"ID {CommandGraph.START_NODE_ID} 은 Start 노드 전용입니다."));
            }
        }

        if (!nodeById.TryGetValue(CommandGraph.START_NODE_ID, out CommandGraphNode startNode) || !CommandGraph.IsStartContext(startNode.Context))
        {
            issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, "Start 노드가 없습니다. 그래프를 새로 만드세요."));
        }

        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        HashSet<long> usedPorts = new HashSet<long>();
        for (int i = 0; i < edgeCount; i++)
        {
            CommandGraphEdge edge = edges[i];
            if (!nodeById.TryGetValue(edge.FromNodeId, out CommandGraphNode from) || !nodeById.TryGetValue(edge.ToNodeId, out CommandGraphNode to))
            {
                issues.Add(CommandGraphIssue.Error(edge.FromNodeId, $"존재하지 않는 노드를 잇는 연결이 있습니다({edge.FromNodeId} → {edge.ToNodeId})."));
                continue;
            }

            if (to.Context != null && !to.Context.HasInputPort)
            {
                issues.Add(CommandGraphIssue.Error(edge.ToNodeId, $"입력 포트가 없는 노드로 들어오는 연결이 있습니다({edge.FromNodeId} → {edge.ToNodeId})."));
                continue;
            }

            if (from.Context == null)
            {
                continue;
            }

            if (edge.FromPort < 0 || edge.FromPort >= from.Context.OutputPortCount)
            {
                issues.Add(CommandGraphIssue.Error(edge.FromNodeId, $"출력 포트 {edge.FromPort} 가 범위를 벗어났습니다(포트 수 {from.Context.OutputPortCount})."));
                continue;
            }

            long portKey = ((long)edge.FromNodeId << 32) | (uint)edge.FromPort;
            if (!usedPorts.Add(portKey))
            {
                issues.Add(CommandGraphIssue.Error(edge.FromNodeId, $"출력 포트 {edge.FromPort} 에 연결이 2개 이상입니다. 병렬은 Parallel 노드로 표현하세요."));
            }
        }

        return CountErrors(issues) == errorCountBefore;
    }

    private static void ValidateIdentifier(CommandGraph graph, List<CommandGraphIssue> issues)
    {
        string[] guids = AssetDatabase.FindAssets("t:" + nameof(CommandGraph));
        for (int i = 0; i < guids.Length; i++)
        {
            CommandGraph other = AssetDatabase.LoadAssetAtPath<CommandGraph>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (other != null && other != graph && other.Identifier == graph.Identifier)
            {
                issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, $"identifier {graph.Identifier} 가 다른 그래프({AssetDatabase.GetAssetPath(other)})와 중복됩니다."));
            }
        }
    }

    private static void ValidateVariables(CommandGraph graph, List<CommandGraphIssue> issues)
    {
        IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
        HashSet<string> names = new HashSet<string>();
        int loopCount = variables.Count;
        for (int i = 0; i < loopCount; i++)
        {
            string name = variables[i].Name;
            if (string.IsNullOrEmpty(name))
            {
                issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, $"그래프 변수 {i} 의 이름이 비어 있습니다."));
            }
            else if (!names.Add(name))
            {
                issues.Add(CommandGraphIssue.Error(CommandGraph.NO_NODE, $"그래프 변수 이름 '{name}' 이 중복됩니다."));
            }
        }
    }

    /// <summary>
    /// 직렬화 데이터를 순회해 변수 참조, SetVariable / VariableCondition 의 타입별 제약, Branch 조건 누락을 검사한다.
    /// </summary>
    private static void ValidateSerializedReferences(CommandGraph graph, List<CommandGraphIssue> issues)
    {
        Dictionary<string, CommandVariableType> variableTypes = new Dictionary<string, CommandVariableType>(graph.Variables.Count);
        IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
        for (int i = 0; i < variables.Count; i++)
        {
            if (!string.IsNullOrEmpty(variables[i].Name))
            {
                variableTypes.TryAdd(variables[i].Name, variables[i].Type);
            }
        }

        SerializedObject serializedObject = new SerializedObject(graph);
        SerializedProperty iterator = serializedObject.GetIterator();
        bool enterChildren = true;
        while (iterator.Next(enterChildren))
        {
            enterChildren = iterator.propertyType == SerializedPropertyType.Generic || iterator.propertyType == SerializedPropertyType.ManagedReference;
            int nodeId = FindOwnerNodeId(graph, iterator.propertyPath);

            if (iterator.type == nameof(CommandVariableReference))
            {
                ValidateVariableReference(iterator, variableTypes, nodeId, issues);
                enterChildren = false;
                continue;
            }

            if (iterator.propertyType != SerializedPropertyType.ManagedReference)
            {
                continue;
            }

            object value = iterator.managedReferenceValue;
            if (value is Branch branch && branch.Condition == null)
            {
                issues.Add(CommandGraphIssue.Error(nodeId, "Branch 조건이 지정되지 않았습니다."));
            }
            else if (value is SetVariable)
            {
                SerializedProperty operation = iterator.FindPropertyRelative("operation");
                SerializedProperty type = iterator.FindPropertyRelative("variable.type");
                if (operation.enumValueIndex == (int)CommandVariableOperation.Add && type.enumValueIndex == (int)CommandVariableType.Bool)
                {
                    issues.Add(CommandGraphIssue.Error(nodeId, "Bool 변수에는 SetVariable Add 를 쓸 수 없습니다."));
                }
            }
            else if (value is VariableCondition)
            {
                SerializedProperty compareOperator = iterator.FindPropertyRelative("compareOperator");
                SerializedProperty type = iterator.FindPropertyRelative("variable.type");
                bool isEquality = compareOperator.enumValueIndex == (int)CommandCompareOperator.Equal || compareOperator.enumValueIndex == (int)CommandCompareOperator.NotEqual;
                if (type.enumValueIndex == (int)CommandVariableType.Bool && !isEquality)
                {
                    issues.Add(CommandGraphIssue.Error(nodeId, "Bool 변수 조건에는 Equal / NotEqual 만 쓸 수 있습니다."));
                }
            }
        }
    }

    private static void ValidateVariableReference(SerializedProperty property, Dictionary<string, CommandVariableType> variableTypes, int nodeId, List<CommandGraphIssue> issues)
    {
        string name = property.FindPropertyRelative("name").stringValue;
        CommandVariableType type = (CommandVariableType)property.FindPropertyRelative("type").enumValueIndex;

        if (string.IsNullOrEmpty(name))
        {
            issues.Add(CommandGraphIssue.Error(nodeId, $"그래프 변수가 선택되지 않았습니다({property.propertyPath})."));
        }
        else if (!variableTypes.TryGetValue(name, out CommandVariableType declaredType))
        {
            issues.Add(CommandGraphIssue.Error(nodeId, $"존재하지 않는 그래프 변수 '{name}' 를 참조합니다(삭제 또는 이름 변경)."));
        }
        else if (declaredType != type)
        {
            issues.Add(CommandGraphIssue.Error(nodeId, $"그래프 변수 '{name}' 의 타입이 다릅니다(선언: {declaredType}, 참조: {type})."));
        }
    }

    private static void ValidateNodes(CommandGraphAnalysis analysis, List<CommandGraphIssue> issues)
    {
        for (int i = 0; i < analysis.nodeCount; i++)
        {
            CommandContext context = analysis.Context(i);
            int nodeId = analysis.NodeId(i);
            bool isStart = CommandGraph.IsStartContext(context);

            // 디버깅용으로 진입을 다른 노드로 옮기면 Start 는 도달 불가가 되지만, 지울 수 없어 고칠 방법이 없으므로 경고하지 않는다.
            // 릴리즈 형태(진입 = Start)는 빌드 전 검사가 보장한다.
            if (!analysis.reachable[i] && !isStart)
            {
                issues.Add(CommandGraphIssue.Warning(nodeId, "진입 노드에서 도달할 수 없는 노드입니다."));
            }

            if (isStart && analysis.reachable[i] && analysis.outputs[i][0] == CommandGraphData.NO_TARGET)
            {
                issues.Add(CommandGraphIssue.Warning(nodeId, "Start 가 연결되지 않아 실행하면 바로 완료됩니다(시작 조건 Once 면 완료 기록이 남습니다)."));
            }

            if (context is SavePoint && analysis.inParallelRegion[i])
            {
                issues.Add(CommandGraphIssue.Error(nodeId, "SavePoint 는 병렬 구간(Parallel ~ Join)에 둘 수 없습니다."));
            }

            if (context is Join join)
            {
                bool isPaired = analysis.joinPairs[i] != CommandGraphData.NO_TARGET;

                // 흐름이 도달할 수 없는 Join 은 실행에 영향이 없고 위에서 이미 경고했다. 기다릴 흐름이 하나면 어느 길로 와도 바로 진행한다.
                bool needsArrivalCheck = join.Mode == CommandJoinMode.All && analysis.expectedArrivals[i] >= 2
                    && analysis.reachable[i] && !analysis.isPairUnresolved[i];
                if (needsArrivalCheck && !isPaired)
                {
                    issues.Add(CommandGraphIssue.Error(nodeId, "Join All 에 짝 Parallel 이 없어 들어오는 연결이 모두 도착할 수 없고, Join 뒤로 진행하지 못합니다. Branch 로 갈라진 길을 모을 때는 Join Any 를 쓰세요."));
                }
                else if (needsArrivalCheck && isPaired && analysis.CanReachJoinOutsidePair(i))
                {
                    issues.Add(CommandGraphIssue.Error(nodeId, $"짝 Parallel(노드 {analysis.NodeId(analysis.joinPairs[i])})을 거치지 않고 이 Join All 에 들어오는 길이 있습니다. 그 길로 오면 Join 뒤로 진행하지 못합니다. 연결을 Join 뒤의 노드나 Parallel 앞으로 옮기세요."));
                }
                else if (join.Mode == CommandJoinMode.All && !isPaired && analysis.incomingEdgeCounts[i] == 1)
                {
                    issues.Add(CommandGraphIssue.Warning(nodeId, "들어오는 연결이 1개뿐인 Join 입니다."));
                }
            }
        }
    }

    /// <summary>"nodes.Array.data[3]..." 경로에서 노드 ID 를 찾는다. 노드 밖(beginCondition 등)이면 NO_NODE.</summary>
    private static int FindOwnerNodeId(CommandGraph graph, string propertyPath)
    {
        const string PREFIX = "nodes.Array.data[";
        if (!propertyPath.StartsWith(PREFIX))
        {
            return CommandGraph.NO_NODE;
        }

        int end = propertyPath.IndexOf(']', PREFIX.Length);
        if (end < 0 || !int.TryParse(propertyPath.Substring(PREFIX.Length, end - PREFIX.Length), out int index) || index >= graph.Nodes.Count)
        {
            return CommandGraph.NO_NODE;
        }

        return graph.Nodes[index].Id;
    }

    private static int CountErrors(List<CommandGraphIssue> issues)
    {
        int count = 0;
        for (int i = 0; i < issues.Count; i++)
        {
            if (issues[i].severity == CommandGraphIssueSeverity.Error)
            {
                count++;
            }
        }
        return count;
    }
}
