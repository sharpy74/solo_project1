using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

/// <summary>
/// 그래프 저장 시 자동 export. 그래프의 AutoExportOnSave 가 켜져 있을 때만 동작한다.
/// 저장 도중이므로 Exporter 는 저장을 호출하지 않고, 갱신된 데이터·Addressables 에셋 경로를 저장 목록에 추가한다.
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

            // 검증 오류와 Play Mode 중 안내는 Exporter 가 로그로 남긴다. 저장 자체는 막지 않는다.
            CommandGraphExportStatus status = CommandGraphExporter.Export(graph, false, out _);
            if (status == CommandGraphExportStatus.Failed || status == CommandGraphExportStatus.Blocked)
            {
                continue;
            }

            if (extraPaths == null)
            {
                extraPaths = new List<string>(paths);
            }

            AddPath(extraPaths, graph.ExportTarget);

            // Addressables 설정이 없는 프로젝트일 수 있다. 등록 항목은 설정이 아니라 그룹 에셋에 저장되므로 둘 다 넣는다.
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null)
            {
                AddPath(extraPaths, settings);
                AddPath(extraPaths, settings.FindGroup(CommandGraphExporter.GROUP_NAME));
            }
        }

        isExporting = false;
        return extraPaths != null ? extraPaths.ToArray() : paths;
    }

    private static void AddPath(List<string> paths, Object asset)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        Debug.Assert(!string.IsNullOrEmpty(path), "에셋 파일이 없는 객체는 저장 목록에 넣을 수 없습니다.");

        if (!paths.Contains(path))
        {
            paths.Add(path);
        }
    }
}
