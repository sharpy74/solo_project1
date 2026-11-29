using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public enum CommandGraphDebugState
{
    /// <summary>Play Mode 가 아니다.</summary>
    NotPlaying,
    /// <summary>Play Mode 지만 이 그래프를 실행 중인 runner 가 없다.</summary>
    Idle,
    /// <summary>실행 중이며 노드 위치를 표시할 수 있다.</summary>
    Running,
    /// <summary>실행 중이지만 데이터가 현재 그래프와 달라(export 필요) 노드 위치를 표시할 수 없다.</summary>
    Outdated,
}

/// <summary>
/// Play Mode 디버그 표시. 실행 중인 runner 중 이 그래프에서 export 된 데이터를 실행하는 것을 찾아,
/// 활성 흐름이 머문 노드 ID 별 흐름 수를 모은다.
///
/// 데이터의 노드 인덱스는 export 시점의 그래프 노드 순서와 같다. 그래서 데이터의 sourceHash 가 현재 그래프 해시와 같을 때만
/// 인덱스 → 노드 ID 변환을 믿을 수 있고, 다르면 <see cref="CommandGraphDebugState.Outdated"/> 로 표시만 막는다.
/// 런타임 상태는 읽기만 한다(CommandSystem.ActiveRunners, CommandGraphRunner.GetActiveFlowNodeIndex).
/// </summary>
public sealed class CommandGraphDebugHighlighter
{
    private readonly Dictionary<int, int> counts = new Dictionary<int, int>(16);

    public CommandGraphDebugState State { get; private set; }
    public int RunnerCount { get; private set; }
    public int FlowCount { get; private set; }

    /// <summary>노드 ID → 머문 흐름 수. 표시할 수 없는 상태면 null.</summary>
    public Dictionary<int, int> Counts => State == CommandGraphDebugState.Running ? counts : null;

    /// <param name="graphGuid">그래프 에셋 GUID(데이터의 sourceGraphGuid 와 비교).</param>
    /// <param name="currentHash">현재 그래프 해시. 검증 오류로 계산할 수 없으면 null.</param>
    public CommandGraphDebugState Update(CommandGraph graph, string graphGuid, string currentHash)
    {
        Debug.Assert(graph != null);

        counts.Clear();
        RunnerCount = 0;
        FlowCount = 0;

        if (!EditorApplication.isPlaying)
        {
            State = CommandGraphDebugState.NotPlaying;
            return State;
        }

        bool outdated = false;
        IReadOnlyList<CommandGraphNode> nodes = graph.Nodes;
        IReadOnlyList<CommandGraphRunner> runners = CommandSystem.ActiveRunners;
        int runnerCount = runners.Count;
        for (int i = 0; i < runnerCount; i++)
        {
            CommandGraphRunner runner = runners[i];
            CommandGraphData data = runner.Data;
            if (data == null || data.SourceGraphGuid != graphGuid)
            {
                continue;
            }

            RunnerCount++;
            if (currentHash == null || data.SourceHash != currentHash)
            {
                outdated = true;
                continue;
            }

            int flowCount = runner.ActiveFlowCount;
            for (int flow = 0; flow < flowCount; flow++)
            {
                int index = runner.GetActiveFlowNodeIndex(flow);
                if (index < 0 || index >= nodes.Count)
                {
                    continue;
                }

                int nodeId = nodes[index].Id;
                counts.TryGetValue(nodeId, out int count);
                counts[nodeId] = count + 1;
                FlowCount++;
            }
        }

        State = outdated ? CommandGraphDebugState.Outdated
            : RunnerCount > 0 ? CommandGraphDebugState.Running
            : CommandGraphDebugState.Idle;
        return State;
    }
}
