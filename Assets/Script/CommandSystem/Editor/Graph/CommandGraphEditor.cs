using UnityEditor;
using UnityEngine;

/// <summary>
/// CommandGraph 임시 인스펙터(2단계). 기본 필드와 검증·Export 버튼, export 상태를 표시한다.
/// 3단계에서 그래프 창이 생기면 "그래프 열기" 중심으로 정리한다.
/// </summary>
[CustomEditor(typeof(CommandGraph))]
public sealed class CommandGraphEditor : Editor
{
    private int cachedDirtyCount = -1;
    private string cachedStatus;
    private MessageType cachedStatusType;
    private string lastReport;

    public override void OnInspectorGUI()
    {
        CommandGraph graph = (CommandGraph)target;

        DrawStatus(graph);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("검증", GUILayout.Height(28)))
            {
                CommandGraphValidationResult result = CommandGraphValidator.Validate(graph);
                lastReport = result.issues.Count == 0 ? "문제 없음" : result.ToReport();
            }

            if (GUILayout.Button("Export", GUILayout.Height(28)))
            {
                CommandGraphExportStatus status = CommandGraphExporter.Export(graph, true, out CommandGraphValidationResult result);
                lastReport = $"{status}\n{result.ToReport()}";
                cachedDirtyCount = -1;
            }
        }

        if (!string.IsNullOrEmpty(lastReport))
        {
            EditorGUILayout.HelpBox(lastReport, MessageType.None);
        }

        EditorGUILayout.Space();
        DrawDefaultInspector();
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
        if (!CommandGraphExporter.TryComputeHash(graph, out string hash, out CommandGraphValidationResult result))
        {
            cachedStatus = $"검증 오류 {result.Count(CommandGraphIssueSeverity.Error)}건 — export 할 수 없습니다.";
            cachedStatusType = MessageType.Error;
        }
        else if (graph.ExportTarget == null)
        {
            cachedStatus = "export 필요 (데이터 없음)";
            cachedStatusType = MessageType.Warning;
        }
        else if (graph.ExportTarget.SourceHash != hash)
        {
            cachedStatus = "export 필요 (그래프가 데이터보다 최신)";
            cachedStatusType = MessageType.Warning;
        }
        else
        {
            cachedStatus = $"최신 (exportVersion {graph.ExportTarget.ExportVersion})";
            cachedStatusType = MessageType.Info;
        }
    }
}
