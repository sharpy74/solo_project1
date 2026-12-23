using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 빌드 전 검사. 모든 그래프의 검증 오류, export 누락·불일치(해시 비교), 원본 그래프가 없는 데이터, 데이터 identifier 중복, Addressables 라벨 누락을 확인하고
/// 문제가 있으면 빌드를 중단한다(<see cref="BuildFailedException"/> 은 빌드 중단을 위한 Unity 의 공식 경로다).
/// </summary>
public sealed class CommandGraphBuildCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        List<string> problems = CollectProblems();
        if (problems.Count > 0)
        {
            throw new BuildFailedException(FormatProblems(problems));
        }
    }

    [MenuItem("Utilities/Command Graph/Check Export State")]
    private static void CheckFromMenu()
    {
        List<string> problems = CollectProblems();
        if (problems.Count > 0)
        {
            Debug.LogError(FormatProblems(problems));
        }
        else
        {
            Debug.Log("[CommandGraph] 모든 그래프가 최신 상태로 export 되어 있습니다.");
        }
    }

    public static List<string> CollectProblems()
    {
        List<string> problems = new List<string>(4);

        List<CommandGraph> graphs = CommandGraphExporter.FindAllGraphs();
        int graphCount = graphs.Count;
        for (int i = 0; i < graphCount; i++)
        {
            CommandGraph graph = graphs[i];
            if (graph.ExcludeFromBuildCheck)
            {
                continue;
            }

            string path = AssetDatabase.GetAssetPath(graph);

            if (!CommandGraphExporter.TryComputeHash(graph, out string hash, out CommandGraphValidationResult result))
            {
                problems.Add($"{path}: 검증 오류\n{result.ToReport()}");
                continue;
            }

            // 릴리즈 규칙: 에디터에서는 디버깅용으로 진입을 옮기거나 Start 를 비워 둘 수 있지만, 빌드에는 진입 = Start + Start 연결만 허용한다.
            if (graph.EntryNodeId != CommandGraph.START_NODE_ID)
            {
                problems.Add($"{path}: 진입 노드가 Start 가 아닙니다(현재 {graph.EntryNodeId}). 디버깅용 진입 지정을 Start 로 되돌리세요.");
            }
            else if (!HasStartConnection(graph))
            {
                problems.Add($"{path}: Start 가 연결되지 않았습니다.");
            }

            if (graph.ExportTarget == null)
            {
                problems.Add($"{path}: export 된 데이터가 없습니다.");
            }
            else if (graph.ExportTarget.SourceHash != hash)
            {
                problems.Add($"{path}: export 필요(그래프가 데이터보다 최신입니다).");
            }
        }

        CollectDataProblems(problems);
        return problems;
    }

    private static bool HasStartConnection(CommandGraph graph)
    {
        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            if (edges[i].FromNodeId == CommandGraph.START_NODE_ID)
            {
                return true;
            }
        }
        return false;
    }

    private static void CollectDataProblems(List<string> problems)
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        Dictionary<int, string> identifiers = new Dictionary<int, string>(16);

        string[] guids = AssetDatabase.FindAssets("t:" + nameof(CommandGraphData));
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            CommandGraphData data = AssetDatabase.LoadAssetAtPath<CommandGraphData>(path);
            if (data == null)
            {
                continue;
            }

            if (AssetDatabase.LoadAssetAtPath<CommandGraph>(AssetDatabase.GUIDToAssetPath(data.SourceGraphGuid)) == null)
            {
                problems.Add($"{path}: 원본 그래프가 없는 데이터입니다. 그래프를 지웠다면 이 데이터도 지우세요.");
            }

            if (!identifiers.TryAdd(data.Identifier, path))
            {
                problems.Add($"{path}: 데이터 identifier {data.Identifier} 가 {identifiers[data.Identifier]} 와 중복됩니다.");
            }

            AddressableAssetEntry entry = settings != null ? settings.FindAssetEntry(guids[i]) : null;
            if (entry == null || !entry.labels.Contains(CommandSystem.COMMAND_DATA_LABEL))
            {
                problems.Add($"{path}: Addressables 라벨 '{CommandSystem.COMMAND_DATA_LABEL}' 이 지정되지 않아 런타임에 로드되지 않습니다.");
            }
        }
    }

    private static string FormatProblems(List<string> problems)
    {
        StringBuilder builder = new StringBuilder(256);
        builder.AppendLine($"[CommandGraph] 빌드 전 검사 실패 ({problems.Count}건). 'Utilities/Command Graph/Export All' 로 export 하거나 오류를 고치세요.");
        for (int i = 0; i < problems.Count; i++)
        {
            builder.AppendLine("- " + problems[i]);
        }
        return builder.ToString();
    }
}
