using System.Collections.Generic;
using UnityEngine.Pool;

/// <summary>
/// 그래프 구조 분석 결과. 검증기와 Exporter 가 공유한다.
/// 노드 ID 를 0 부터의 인덱스(그래프 nodes 순서)로 바꾸고, Parallel/Join 짝과 병렬 구간을 추론한다.
/// 기본 구조 검사(ID 중복, 잘못된 연결, null 명령)를 통과한 그래프에서만 만든다.
/// </summary>
public sealed class CommandGraphAnalysis
{
    public readonly struct VariableSlot
    {
        public readonly CommandVariableType type;
        public readonly int index;

        public VariableSlot(CommandVariableType type, int index)
        {
            this.type = type;
            this.index = index;
        }
    }

    private enum PairState
    {
        None,
        InProgress,
        Computed,
    }

    public readonly CommandGraph graph;
    public readonly int nodeCount;
    public readonly Dictionary<int, int> indexById;

    /// <summary>노드 인덱스별 출력 포트 대상 인덱스. 연결 없음은 <see cref="CommandGraphData.NO_TARGET"/>.</summary>
    public readonly int[][] outputs;

    /// <summary>노드 인덱스별 들어오는 연결 수.</summary>
    public readonly int[] incomingEdgeCounts;

    /// <summary>Join 노드의 짝 Parallel 인덱스. 그 외·짝 없음은 NO_TARGET. 데이터의 forkOwners 가 된다.</summary>
    public readonly int[] joinPairs;

    /// <summary>Parallel 노드의 짝 Join 인덱스. 그 외·짝 없음은 NO_TARGET.</summary>
    public readonly int[] parallelPairs;

    /// <summary>
    /// Join All 이 기다릴 도착 수. 짝 Join 은 연결된 Parallel 분기 수, 짝 없는 Join 은 들어오는 연결 수.
    /// 데이터의 incomingCounts 가 된다.
    /// </summary>
    public readonly int[] expectedArrivals;

    /// <summary>병렬 구간(Parallel 이 만든 흐름이 지나가는 노드, 짝 Join 제외)에 속하는지.</summary>
    public readonly bool[] inParallelRegion;

    /// <summary>진입 노드에서 도달 가능한지.</summary>
    public readonly bool[] reachable;

    public readonly int entryIndex;

    /// <summary>변수 이름 → 타입별 인덱스.</summary>
    public readonly Dictionary<string, VariableSlot> variableSlots;

    public readonly int boolVariableCount;
    public readonly int intVariableCount;
    public readonly int floatVariableCount;

    /// <summary>
    /// 짝을 정하지 못해 이미 오류가 표시된 Join 인지(짝이 모호하거나 여러 Parallel 의 짝으로 추론됨).
    /// 이 오류를 고치면 결과가 달라지므로 도착 검사를 하지 않는다.
    /// </summary>
    public readonly bool[] isPairUnresolved;

    private readonly List<CommandGraphIssue> issues;
    private readonly PairState[] pairStates;

    /// <summary>Parallel 의 분기가 Join 에 닿는지. <see cref="InferPair"/> 가 끝난(Computed) Parallel 만 유효하다.</summary>
    private readonly bool[] reachesJoin;

    /// <summary>순환 오류를 이미 추가한 Parallel 인지. 같은 순환에 여러 경로로 도착해도 오류는 한 번만 남긴다.</summary>
    private readonly bool[] cycleReported;

    public CommandGraphAnalysis(CommandGraph graph, List<CommandGraphIssue> issues)
    {
        this.graph = graph;
        this.issues = issues;

        IReadOnlyList<CommandGraphNode> nodes = graph.Nodes;
        nodeCount = nodes.Count;

        indexById = new Dictionary<int, int>(nodeCount);
        for (int i = 0; i < nodeCount; i++)
        {
            indexById.Add(nodes[i].Id, i);
        }

        outputs = new int[nodeCount][];
        for (int i = 0; i < nodeCount; i++)
        {
            int portCount = nodes[i].Context.OutputPortCount;
            int[] targets = new int[portCount];
            for (int p = 0; p < portCount; p++)
            {
                targets[p] = CommandGraphData.NO_TARGET;
            }
            outputs[i] = targets;
        }

        incomingEdgeCounts = new int[nodeCount];
        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            CommandGraphEdge edge = edges[i];
            int from = indexById[edge.FromNodeId];
            int to = indexById[edge.ToNodeId];
            outputs[from][edge.FromPort] = to;
            incomingEdgeCounts[to]++;
        }

        entryIndex = indexById.TryGetValue(graph.EntryNodeId, out int entry) ? entry : CommandGraphData.NO_TARGET;

        variableSlots = new Dictionary<string, VariableSlot>(graph.Variables.Count);
        IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
        int variableCount = variables.Count;
        for (int i = 0; i < variableCount; i++)
        {
            CommandGraphVariable variable = variables[i];
            int slotIndex;
            switch (variable.Type)
            {
                case CommandVariableType.Bool: slotIndex = boolVariableCount++; break;
                case CommandVariableType.Int: slotIndex = intVariableCount++; break;
                default: slotIndex = floatVariableCount++; break;
            }

            // 이름 중복·빈 이름은 검증기가 오류로 처리한다. 여기서는 첫 선언만 등록한다.
            if (!string.IsNullOrEmpty(variable.Name) && !variableSlots.ContainsKey(variable.Name))
            {
                variableSlots.Add(variable.Name, new VariableSlot(variable.Type, slotIndex));
            }
        }

        reachable = new bool[nodeCount];
        ComputeReachable();

        joinPairs = Fill(nodeCount, CommandGraphData.NO_TARGET);
        parallelPairs = Fill(nodeCount, CommandGraphData.NO_TARGET);
        expectedArrivals = (int[])incomingEdgeCounts.Clone();
        inParallelRegion = new bool[nodeCount];
        isPairUnresolved = new bool[nodeCount];

        pairStates = new PairState[nodeCount];
        reachesJoin = new bool[nodeCount];
        cycleReported = new bool[nodeCount];

        for (int i = 0; i < nodeCount; i++)
        {
            if (Context(i) is Parallel)
            {
                InferPair(i);
            }
        }
    }

    public CommandContext Context(int index) => graph.Nodes[index].Context;
    public int NodeId(int index) => graph.Nodes[index].Id;

    /// <summary>
    /// 짝 Parallel 을 거치지 않고 Join 에 도착하는 길이 있는지.
    /// 그런 흐름은 병렬 구간의 흐름이 아니라서 Join All 의 도착 수가 영원히 모이지 않는다.
    /// 짝 Parallel 을 막아 둔 채로 진입 노드와 Join 의 다음 노드에서 출발해 Join 에 닿는지 본다.
    /// </summary>
    public bool CanReachJoinOutsidePair(int joinIndex)
    {
        Stack<int> stack = new Stack<int>(nodeCount);

        // 디버깅용으로 병렬 구간 안의 노드를 진입 노드로 지정한 경우는 막지 않는다. 빌드에는 Start 진입만 허용된다.
        if (entryIndex != CommandGraphData.NO_TARGET && !inParallelRegion[entryIndex])
        {
            stack.Push(entryIndex);
        }

        PushConnectedOutputs(joinIndex, stack);

        bool[] visited = new bool[nodeCount];
        visited[joinPairs[joinIndex]] = true;
        while (stack.Count > 0)
        {
            int node = stack.Pop();
            if (node == joinIndex)
            {
                return true;
            }

            if (!visited[node])
            {
                visited[node] = true;
                PushConnectedOutputs(node, stack);
            }
        }

        return false;
    }

    private void PushConnectedOutputs(int node, Stack<int> stack)
    {
        int[] targets = outputs[node];
        for (int p = 0; p < targets.Length; p++)
        {
            if (targets[p] != CommandGraphData.NO_TARGET)
            {
                stack.Push(targets[p]);
            }
        }
    }

    private void ComputeReachable()
    {
        if (entryIndex == CommandGraphData.NO_TARGET)
        {
            return;
        }

        Stack<int> stack = new Stack<int>(nodeCount);
        stack.Push(entryIndex);
        while (stack.Count > 0)
        {
            int node = stack.Pop();
            if (reachable[node])
            {
                continue;
            }

            reachable[node] = true;
            int[] targets = outputs[node];
            for (int p = 0; p < targets.Length; p++)
            {
                if (targets[p] != CommandGraphData.NO_TARGET)
                {
                    stack.Push(targets[p]);
                }
            }
        }
    }

    /// <summary>
    /// Parallel 의 짝 Join 을 추론한다.
    /// 규칙: 각 분기에서 처음 만나는 Join 들의 합집합이 정확히 1개면 그것이 짝이다. 2개 이상이면 모호(오류), 0개면 짝 없음.
    /// 중첩 Parallel 은 재귀로 짝을 구한 뒤 그 Join 의 다음 노드부터 이어서 탐색한다.
    /// </summary>
    private int InferPair(int parallelIndex)
    {
        if (pairStates[parallelIndex] == PairState.Computed)
        {
            return parallelPairs[parallelIndex];
        }

        if (pairStates[parallelIndex] == PairState.InProgress)
        {
            // 병렬 구간 안에서 자기 자신(또는 바깥 Parallel)으로 되돌아오는 순환
            if (!cycleReported[parallelIndex])
            {
                cycleReported[parallelIndex] = true;
                issues.Add(CommandGraphIssue.Error(NodeId(parallelIndex), "Parallel 구간 안에서 같은 Parallel 로 되돌아오는 순환이 있습니다."));
            }
            return CommandGraphData.NO_TARGET;
        }

        pairStates[parallelIndex] = PairState.InProgress;

        HashSet<int> allJoins = HashSetPool<int>.Get();
        int connectedBranchCount = 0;
        bool anyBranchMayEnd = false;
        bool anyBranchNeverJoins = false;
        int[] ports = outputs[parallelIndex];

        using (HashSetPool<int>.Get(out HashSet<int> branchJoins))
        {
            for (int p = 0; p < ports.Length; p++)
            {
                if (ports[p] == CommandGraphData.NO_TARGET)
                {
                    continue;
                }

                connectedBranchCount++;
                bool mayEnd = ScanBranch(parallelIndex, ports[p], branchJoins);
                anyBranchMayEnd |= mayEnd;
                anyBranchNeverJoins |= branchJoins.Count == 0;
                allJoins.UnionWith(branchJoins);

                branchJoins.Clear();
            }
        }

        reachesJoin[parallelIndex] = allJoins.Count > 0;

        int pair = CommandGraphData.NO_TARGET;
        if (allJoins.Count == 1)
        {
            foreach (int join in allJoins)
            {
                pair = join;
            }

            if (joinPairs[pair] != CommandGraphData.NO_TARGET)
            {
                issues.Add(CommandGraphIssue.Error(NodeId(pair), $"Join 이 여러 Parallel(노드 {NodeId(joinPairs[pair])}, {NodeId(parallelIndex)})의 짝으로 추론됩니다."));
                isPairUnresolved[pair] = true;
                pair = CommandGraphData.NO_TARGET;
            }
            else
            {
                joinPairs[pair] = parallelIndex;
                expectedArrivals[pair] = connectedBranchCount;

                if (Context(pair) is Join join && join.Mode == CommandJoinMode.All)
                {
                    if (anyBranchNeverJoins && reachable[parallelIndex])
                    {
                        issues.Add(CommandGraphIssue.Error(NodeId(pair), $"짝 Parallel(노드 {NodeId(parallelIndex)})에 이 Join All 에 도착할 수 없는 분기가 있어 Join 뒤로 진행하지 못합니다. 그 분기를 Join 에 연결하거나 Join Any 를 쓰세요."));
                    }
                    else if (anyBranchMayEnd)
                    {
                        // 두 조건을 모두 만족할 때만 진행하는 그래프처럼 의도한 구성일 수 있어 막지 않는다.
                        issues.Add(CommandGraphIssue.Warning(NodeId(pair), "Join All 에 도착하지 않고 끝날 수 있는 Parallel 분기가 있습니다. 덜 모이면 Join 뒤는 실행되지 않고 그래프가 완료됩니다."));
                    }
                }
            }
        }
        else if (allJoins.Count > 1)
        {
            foreach (int join in allJoins)
            {
                isPairUnresolved[join] = true;
            }
            issues.Add(CommandGraphIssue.Error(NodeId(parallelIndex), $"Parallel 의 짝 Join 이 모호합니다(분기에서 처음 만나는 Join 이 {allJoins.Count}개). 병렬 구간 안에서는 합류용 Join 을 쓰지 말고, 모든 분기를 하나의 Join 으로 모으세요."));
        }

        parallelPairs[parallelIndex] = pair;
        pairStates[parallelIndex] = PairState.Computed;

        HashSetPool<int>.Release(allJoins);

        return pair;
    }

    /// <summary>
    /// Parallel 분기 하나를 탐색해 처음 만나는 Join 들을 모으고 구간 노드를 표시한다.
    /// </summary>
    /// <returns>Join 에 도착하지 않고 흐름이 끝날 수 있으면 true.</returns>
    private bool ScanBranch(int parallelIndex, int start, HashSet<int> joins)
    {
        bool mayEnd = false;
        
        HashSet<int> visited = HashSetPool<int>.Get();
        Stack<int> stack = new Stack<int>(8);
        stack.Push(start);

        while (stack.Count > 0)
        {
            int node = stack.Pop();
            if (!visited.Add(node) || node == parallelIndex)
            {
                continue;
            }

            CommandContext context = Context(node);
            if (context is Join)
            {
                joins.Add(node);
                continue;
            }

            inParallelRegion[node] = true;

            if (context is Parallel)
            {
                int nestedPair = InferPair(node);
                if (nestedPair != CommandGraphData.NO_TARGET)
                {
                    // 중첩 구간은 짝 Join 에서 하나로 합쳐지므로 그 다음부터 이어서 본다.
                    inParallelRegion[nestedPair] = true;
                    PushOutputs(nestedPair, stack, ref mayEnd);
                }
                else
                {
                    // 짝 없는 중첩 Parallel 의 흐름이 바깥 Join 에 도착하면 런타임 fork 짝이 맞지 않는다.
                    // Computed 가 아니면 아직 분기를 탐색 중인 Parallel 로 되돌아온 순환이고, 그 오류는 InferPair 가 추가한다.
                    if (pairStates[node] == PairState.Computed && reachesJoin[node])
                    {
                        issues.Add(CommandGraphIssue.Error(NodeId(node), "짝 Join 이 없는 중첩 Parallel 의 흐름이 바깥 구간의 Join 에 도착합니다."));
                    }
                    mayEnd = true;
                }
                continue;
            }

            if (context is End)
            {
                mayEnd = true;
                continue;
            }

            PushOutputs(node, stack, ref mayEnd);
        }

        HashSetPool<int>.Release(visited);

        return mayEnd;
    }

    private void PushOutputs(int node, Stack<int> stack, ref bool mayEnd)
    {
        int[] targets = outputs[node];
        if (targets.Length == 0)
        {
            mayEnd = true;
        }

        for (int p = 0; p < targets.Length; p++)
        {
            if (targets[p] == CommandGraphData.NO_TARGET)
            {
                mayEnd = true;
            }
            else
            {
                stack.Push(targets[p]);
            }
        }
    }

    private static int[] Fill(int length, int value)
    {
        int[] array = new int[length];
        for (int i = 0; i < length; i++)
        {
            array[i] = value;
        }
        return array;
    }
}
