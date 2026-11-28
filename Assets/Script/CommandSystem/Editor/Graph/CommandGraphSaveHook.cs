using System.Collections.Generic;
using UnityEditor;

/// <summary>
/// 그래프 저장 시 자동 export. 그래프의 AutoExportOnSave 가 켜져 있을 때만 동작한다.
/// 저장 도중이므로 Exporter 는 저장을 호출하지 않고, 갱신된 데이터 에셋 경로를 저장 목록에 추가한다.
/// </summary>
public sealed class CommandGraphSaveHook : AssetModificationProcessor
{
    private static bool isExporting;

    private static string[] OnWillSaveAssets(string[] paths)
    {
        // Exporter 가 에셋을 만들거나 저장할 때 다시 들어오는 경우를 막는다.
        if (isExporting)
        {
            return paths;
        }

        List<string> extraPaths = null;
        isExporting = true;

        for (int i = 0; i < paths.Length; i++)
        {
            if (AssetDatabase.GetMainAssetTypeAtPath(paths[i]) != typeof(CommandGraph))
            {
                continue;
            }

            CommandGraph graph = AssetDatabase.LoadAssetAtPath<CommandGraph>(paths[i]);
            if (graph == null || !graph.AutoExportOnSave)
            {
                continue;
            }

            // 검증 오류는 Exporter 가 로그로 남긴다. 저장 자체는 막지 않는다.
            if (CommandGraphExporter.Export(graph, false, out _) == CommandGraphExportStatus.Failed)
            {
                continue;
            }

            if (extraPaths == null)
            {
                extraPaths = new List<string>(paths);
            }

            string targetPath = AssetDatabase.GetAssetPath(graph.ExportTarget);
            if (!extraPaths.Contains(targetPath))
            {
                extraPaths.Add(targetPath);
            }

            UnityEngine.Object settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            string settingsPath = settings != null ? AssetDatabase.GetAssetPath(settings) : null;
            if (!string.IsNullOrEmpty(settingsPath) && !extraPaths.Contains(settingsPath))
            {
                extraPaths.Add(settingsPath);
            }
        }

        isExporting = false;
        return extraPaths != null ? extraPaths.ToArray() : paths;
    }
}
