using UnityEditor;
using UnityEngine;

/// <summary>
/// CommandGraph 인스펙터. 요약 정보와 export 상태, "그래프 열기" 버튼만 둔다.
/// 편집·검증·Export 는 그래프 창(<see cref="CommandGraphWindow"/>)에서 한다.
/// </summary>
[CustomEditor(typeof(CommandGraph))]
public sealed class CommandGraphEditor : Editor
{
    private int cachedDirtyCount = -1;
    private string cachedStatus;
    private MessageType cachedStatusType;

    public override void OnInspectorGUI()
    {
        CommandGraph graph = (CommandGraph)target;

        this.DrawScriptHeader();

        if (GUILayout.Button("그래프 열기", GUILayout.Height(32)))
        {
            CommandGraphWindow.Open(graph);
        }

        DrawStatus(graph);

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.IntField("식별자", graph.Identifier);
            EditorGUILayout.EnumPopup("진행 정책", graph.ProgressPolicy);
            EditorGUILayout.IntField("노드 수", graph.Nodes.Count);
            EditorGUILayout.IntField("연결 수", graph.Edges.Count);
            EditorGUILayout.IntField("변수 수", graph.Variables.Count);
            EditorGUILayout.ObjectField("데이터 에셋", graph.ExportTarget, typeof(CommandGraphData), false);
        }
    }

    private void DrawStatus(CommandGraph graph)
    {
        // 그래프가 바뀔 때만 다시 계산한다(검증 + 해시).
        int dirtyCount = UnityEditor.EditorUtility.GetDirtyCount(graph);
        if (dirtyCount != cachedDirtyCount)
        {
            cachedDirtyCount = dirtyCount;
            UpdateStatus(graph);
        }

        EditorGUILayout.HelpBox(cachedStatus, cachedStatusType);
    }

    private void UpdateStatus(CommandGraph graph)
    {
        string suffix = graph.ExcludeFromBuildCheck ? "\n빌드 검사 제외 그래프" : string.Empty;

        if (!CommandGraphExporter.TryComputeHash(graph, out string hash, out CommandGraphValidationResult result))
        {
            cachedStatus = $"검증 오류 {result.Count(CommandGraphIssueSeverity.Error)}건 — export 할 수 없습니다." + suffix;
            cachedStatusType = MessageType.Error;
        }
        else if (graph.ExportTarget == null)
        {
            cachedStatus = "export 필요 (데이터 없음)" + suffix;
            cachedStatusType = MessageType.Warning;
        }
        else if (graph.ExportTarget.SourceHash != hash)
        {
            cachedStatus = "export 필요 (그래프가 데이터보다 최신)" + suffix;
            cachedStatusType = MessageType.Warning;
        }
        else
        {
            cachedStatus = $"최신 (exportVersion {graph.ExportTarget.ExportVersion})" + suffix;
            cachedStatusType = MessageType.Info;
        }
    }
}
