using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

/// <summary>
/// 에디터에서 그래프를 지우면 그 그래프가 export 한 데이터도 휴지통으로 옮긴다.
/// 짝은 이름이 아니라 데이터에 기록된 그래프 GUID 로 찾는다. 이름을 바꾸거나 옮긴 그래프도 자기 데이터만 지운다.
/// 에디터 밖(git, 탐색기)에서 지운 경우는 불리지 않는다. 이때 남은 데이터는 <see cref="CommandGraphBuildCheck"/> 가 알린다.
/// </summary>
public sealed class CommandGraphDeleteHook : AssetModificationProcessor
{
    private static readonly HashSet<string> DELETING_GRAPH_GUIDS = new HashSet<string>();

    private static AssetDeleteResult OnWillDeleteAsset(string path, RemoveAssetOptions options)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            // 폴더를 지우면 안에 있는 에셋마다 불리지 않고 폴더 경로로 한 번만 불린다.
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(CommandGraph), new string[] { path });
            for (int i = 0; i < guids.Length; i++)
            {
                RequestDeleteData(guids[i]);
            }
        }
        else if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(CommandGraph))
        {
            RequestDeleteData(AssetDatabase.AssetPathToGUID(path));
        }

        // 그래프 자체는 Unity 가 지운다.
        return AssetDeleteResult.DidNotDelete;
    }

    /// <summary>아직 그래프를 지우기 전이므로, 삭제가 끝난 뒤에 데이터를 지우도록 예약한다. 여러 그래프를 함께 지워도 한 번만 예약한다.</summary>
    private static void RequestDeleteData(string graphGuid)
    {
        if (DELETING_GRAPH_GUIDS.Count == 0)
        {
            EditorApplication.delayCall += DeleteDatas;
        }
        DELETING_GRAPH_GUIDS.Add(graphGuid);
    }

    private static void DeleteDatas()
    {
        // 삭제가 실패해 그래프가 남아 있으면 데이터도 남긴다.
        DELETING_GRAPH_GUIDS.RemoveWhere(IsGraphExisting);
        List<string> dataPaths = FindDataPaths(DELETING_GRAPH_GUIDS);
        DELETING_GRAPH_GUIDS.Clear();

        if (EditorApplication.isPlaying)
        {
            // 실행 중인 runner 가 읽는 데이터일 수 있다(Exporter 와 같은 이유).
            if (dataPaths.Count > 0)
            {
                Debug.LogWarning($"[CommandGraph] Play Mode 중에는 지운 그래프의 데이터를 지우지 않습니다. Play Mode 를 끝낸 뒤 직접 지우세요.\n{string.Join("\n", dataPaths)}");
            }
        }
        else
        {
            MoveToTrash(dataPaths);
        }

        SaveAddressableGroup();
    }

    private static void MoveToTrash(List<string> dataPaths)
    {
        int loopCount = dataPaths.Count;
        for (int i = 0; i < loopCount; i++)
        {
            // 파일이 잠겨 있는 등의 이유로 실패할 수 있다.
            if (AssetDatabase.MoveAssetToTrash(dataPaths[i]))
            {
                Debug.Log($"[CommandGraph] 그래프를 지워 데이터도 휴지통으로 옮겼습니다: {dataPaths[i]}");
            }
            else
            {
                Debug.LogError($"[CommandGraph] 지운 그래프의 데이터를 지우지 못했습니다. 직접 지우세요: {dataPaths[i]}");
            }
        }
    }

    private static bool IsGraphExisting(string graphGuid)
    {
        return AssetDatabase.LoadAssetAtPath<CommandGraph>(AssetDatabase.GUIDToAssetPath(graphGuid)) != null;
    }

    private static List<string> FindDataPaths(HashSet<string> graphGuids)
    {
        List<string> paths = new List<string>(graphGuids.Count);
        string[] guids = AssetDatabase.FindAssets("t:" + nameof(CommandGraphData));
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            CommandGraphData data = AssetDatabase.LoadAssetAtPath<CommandGraphData>(path);
            if (data != null && graphGuids.Contains(data.SourceGraphGuid))
            {
                paths.Add(path);
            }
        }
        return paths;
    }

    /// <summary>
    /// 지운 데이터의 등록은 Addressables 가 스스로 빼지만 저장하지는 않으므로 여기서 저장한다.
    /// 폴더째 지워 데이터가 이미 없는 경우에도 필요하므로 Play Mode 중에도 부른다. Addressables 설정이나 그룹은 없을 수 있다.
    /// </summary>
    private static void SaveAddressableGroup()
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            return;
        }

        AddressableAssetGroup group = settings.FindGroup(CommandGraphExporter.GROUP_NAME);
        if (group != null)
        {
            AssetDatabase.SaveAssetIfDirty(group);
            AssetDatabase.SaveAssetIfDirty(settings);
        }
    }
}
