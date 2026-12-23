using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

public enum CommandGraphExportStatus
{
    /// <summary>검증 오류 등으로 export 하지 못했다.</summary>
    Failed,
    /// <summary>내용(해시)이 같아 데이터를 바꾸지 않았다.</summary>
    UpToDate,
    /// <summary>데이터를 새로 만들거나 덮어썼다(exportVersion 증가).</summary>
    Exported,
    /// <summary>Play Mode 중이라 하지 않았다.</summary>
    Blocked,
}

/// <summary>
/// 편집용 <see cref="CommandGraph"/> 를 런타임용 <see cref="CommandGraphData"/> 로 변환한다(설계 문서 4.3).
/// - 노드 ID → 인덱스, 인접 배열·Join 도착 수·fork 짝 계산
/// - 명령 객체 깊은 복사(그래프와 데이터가 인스턴스를 공유하지 않음), 변수 참조 인덱스 채우기
/// - 내용 해시가 바뀐 경우에만 exportVersion 을 올리고 같은 데이터 에셋을 덮어쓴다(GUID 유지)
/// - Addressables 그룹 <see cref="GROUP_NAME"/> 에 라벨 <see cref="CommandSystem.COMMAND_DATA_LABEL"/> 로 등록
/// </summary>
public static class CommandGraphExporter
{
    public const string GROUP_NAME = "CommandData";
    public const string DATA_SUFFIX = "_Data";

    private const string MENU_ROOT = "Utilities/Command Graph/";
    private const string BLOCKED_MESSAGE = "[CommandGraph] Play Mode 중에는 export 할 수 없습니다. Play Mode 를 끝낸 뒤 다시 Export 하세요.";

    /// <summary>해시에서 제외하는 직렬화 경로. 결과 자체(해시·버전)와 에셋 메타 정보다.</summary>
    private static readonly HashSet<string> HASH_EXCLUDED_PATHS = new HashSet<string>
    {
        "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject",
        "m_Enabled", "m_EditorHideFlags", "m_Script", "m_Name", "m_EditorClassIdentifier",
        "sourceHash", "exportVersion",
    };

    public static string GetDefaultTargetPath(CommandGraph graph)
    {
        string graphPath = AssetDatabase.GetAssetPath(graph);
        Debug.Assert(!string.IsNullOrEmpty(graphPath), "에셋으로 저장된 그래프만 export 할 수 있습니다.");

        string directory = Path.GetDirectoryName(graphPath).Replace('\\', '/');
        return $"{directory}/{graph.name}{DATA_SUFFIX}.asset";
    }

    /// <summary>
    /// 그래프를 export 한다.
    /// </summary>
    /// <param name="saveAssets">true 면 변경된 데이터·그래프·Addressables 설정을 즉시 저장한다. 저장 훅 안에서는 false 로 호출한다.</param>
    public static CommandGraphExportStatus Export(CommandGraph graph, bool saveAssets, out CommandGraphValidationResult result)
    {
        Debug.Assert(graph != null);

        result = CommandGraphValidator.Validate(graph);
        if (result.HasError)
        {
            Debug.LogError($"[CommandGraph] 검증 오류로 export 를 중단했습니다: {AssetDatabase.GetAssetPath(graph)}\n{result.ToReport()}", graph);
            return CommandGraphExportStatus.Failed;
        }

        // 실행 중인 runner 가 같은 데이터 에셋을 읽으므로, 덮어쓰면 노드를 건너뛰거나 예외가 난다.
        // 내용이 같아도 데이터 연결과 Addressables 등록이 바뀔 수 있어 모두 막는다.
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning($"{BLOCKED_MESSAGE}\n{AssetDatabase.GetAssetPath(graph)}", graph);
            return CommandGraphExportStatus.Blocked;
        }

        if (!TryFindTarget(graph, out CommandGraphData target, out string targetPath))
        {
            return CommandGraphExportStatus.Failed;
        }

        CommandGraphData copy = BuildDataCopy(graph, result.Analysis);
        string hash = ComputeHash(copy);

        CommandGraphExportStatus status;
        if (target != null && target.SourceHash == hash)
        {
            Object.DestroyImmediate(copy);
            status = CommandGraphExportStatus.UpToDate;
        }
        else
        {
            int exportVersion = (target != null ? target.ExportVersion : 0) + 1;
            SerializedObject serializedCopy = new SerializedObject(copy);
            serializedCopy.FindProperty("sourceHash").stringValue = hash;
            serializedCopy.FindProperty("exportVersion").intValue = exportVersion;
            serializedCopy.ApplyModifiedPropertiesWithoutUndo();

            if (target == null)
            {
                copy.name = Path.GetFileNameWithoutExtension(targetPath);
                AssetDatabase.CreateAsset(copy, targetPath);
                target = copy;
            }
            else
            {
                // 같은 에셋을 덮어써 GUID 를 유지한다(Addressables 참조 보존).
                string targetName = target.name;
                UnityEditor.EditorUtility.CopySerialized(copy, target);
                target.name = targetName;
                Object.DestroyImmediate(copy);
                UnityEditor.EditorUtility.SetDirty(target);
            }

            status = CommandGraphExportStatus.Exported;
        }

        if (graph.ExportTarget != target)
        {
            graph.ExportTarget = target;
            UnityEditor.EditorUtility.SetDirty(graph);
        }

        AddressableAssetGroup group = EnsureAddressableEntry(target);

        if (saveAssets)
        {
            AssetDatabase.SaveAssetIfDirty(target);
            AssetDatabase.SaveAssetIfDirty(graph);
            if (group != null)
            {
                // 등록 항목은 설정이 아니라 그룹 에셋에 저장된다. 이전에 저장하지 못한 등록도 남기기 위해 이번 변경 여부는 따지지 않는다.
                AssetDatabase.SaveAssetIfDirty(group);
                AssetDatabase.SaveAssetIfDirty(group.Settings);
            }
        }

        if (status == CommandGraphExportStatus.Exported)
        {
            Debug.Log($"[CommandGraph] export 완료: {AssetDatabase.GetAssetPath(graph)} → {AssetDatabase.GetAssetPath(target)} (exportVersion {target.ExportVersion})", target);
        }

        return status;
    }

    /// <summary>
    /// 현재 그래프 내용의 해시를 계산한다. 검증 오류가 있으면 false. 저장 상태 표시와 빌드 전 검사에 쓴다.
    /// </summary>
    public static bool TryComputeHash(CommandGraph graph, out string hash, out CommandGraphValidationResult result)
    {
        result = CommandGraphValidator.Validate(graph);
        if (result.HasError)
        {
            hash = null;
            return false;
        }

        CommandGraphData copy = BuildDataCopy(graph, result.Analysis);
        hash = ComputeHash(copy);
        Object.DestroyImmediate(copy);
        return true;
    }

    /// <summary>export 대상과 현재 내용이 같은지. 검증 오류가 있거나 대상이 없으면 false.</summary>
    public static bool IsUpToDate(CommandGraph graph)
    {
        return graph.ExportTarget != null
            && TryComputeHash(graph, out string hash, out _)
            && graph.ExportTarget.SourceHash == hash;
    }

    public static List<CommandGraph> FindAllGraphs()
    {
        string[] guids = AssetDatabase.FindAssets("t:" + nameof(CommandGraph));
        List<CommandGraph> graphs = new List<CommandGraph>(guids.Length);
        for (int i = 0; i < guids.Length; i++)
        {
            CommandGraph graph = AssetDatabase.LoadAssetAtPath<CommandGraph>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (graph != null)
            {
                graphs.Add(graph);
            }
        }
        return graphs;
    }

    [MenuItem(MENU_ROOT + "Export All")]
    public static void ExportAll()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning(BLOCKED_MESSAGE);
            return;
        }

        List<CommandGraph> graphs = FindAllGraphs();
        int exported = 0;
        int upToDate = 0;
        int failed = 0;
        int excluded = 0;

        int loopCount = graphs.Count;
        for (int i = 0; i < loopCount; i++)
        {
            // 빌드 검사 제외 그래프(샘플·작업 중)는 일괄 export 하지 않는다. 개별 Export 는 가능하다.
            if (graphs[i].ExcludeFromBuildCheck)
            {
                excluded++;
                continue;
            }

            switch (Export(graphs[i], true, out _))
            {
                case CommandGraphExportStatus.Exported: exported++; break;
                case CommandGraphExportStatus.UpToDate: upToDate++; break;
                default: failed++; break;
            }
        }

        string message = $"[CommandGraph] 일괄 export: 갱신 {exported}, 최신 {upToDate}, 실패 {failed}, 제외 {excluded}";
        if (failed > 0)
        {
            Debug.LogError(message);
        }
        else
        {
            Debug.Log(message);
        }
    }

    #region 변환

    /// <summary>
    /// 그래프로부터 데이터 사본(에셋 아님)을 만든다. 명령 객체는 깊은 복사되고 변수 참조 인덱스가 채워진다.
    /// 반환된 사본은 호출하는 쪽이 에셋으로 만들거나 파괴한다.
    /// </summary>
    private static CommandGraphData BuildDataCopy(CommandGraph graph, CommandGraphAnalysis analysis)
    {
        Debug.Assert(analysis != null && analysis.entryIndex != CommandGraphData.NO_TARGET);

        int nodeCount = analysis.nodeCount;
        CommandContext[] contexts = new CommandContext[nodeCount];
        int[] outputOffsets = new int[nodeCount + 1];
        for (int i = 0; i < nodeCount; i++)
        {
            contexts[i] = analysis.Context(i);
            outputOffsets[i + 1] = outputOffsets[i] + analysis.outputs[i].Length;
        }

        int[] outputTargets = new int[outputOffsets[nodeCount]];
        for (int i = 0; i < nodeCount; i++)
        {
            int[] targets = analysis.outputs[i];
            for (int p = 0; p < targets.Length; p++)
            {
                outputTargets[outputOffsets[i] + p] = targets[p];
            }
        }

        bool[] boolVariables = new bool[analysis.boolVariableCount];
        int[] intVariables = new int[analysis.intVariableCount];
        float[] floatVariables = new float[analysis.floatVariableCount];
        int boolIndex = 0;
        int intIndex = 0;
        int floatIndex = 0;
        IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
        for (int i = 0; i < variables.Count; i++)
        {
            CommandGraphVariable variable = variables[i];
            switch (variable.Type)
            {
                case CommandVariableType.Bool: boolVariables[boolIndex++] = variable.BoolValue; break;
                case CommandVariableType.Int: intVariables[intIndex++] = variable.IntValue; break;
                default: floatVariables[floatIndex++] = variable.FloatValue; break;
            }
        }

        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(graph, out string graphGuid, out long _);

        CommandGraphData source = ScriptableObject.CreateInstance<CommandGraphData>();
        source.EditorSetContent(new CommandGraphData.EditorContent
        {
            identifier = graph.Identifier,
            progressPolicy = graph.ProgressPolicy,
            resetFlag = graph.ResetFlag,
            entryIndex = analysis.entryIndex,
            beginCondition = graph.BeginCondition,
            boolVariables = boolVariables,
            intVariables = intVariables,
            floatVariables = floatVariables,
            contexts = contexts,
            outputOffsets = outputOffsets,
            outputTargets = outputTargets,
            incomingCounts = (int[])analysis.expectedArrivals.Clone(),
            forkOwners = (int[])analysis.joinPairs.Clone(),
            sourceGraphGuid = graphGuid,
            sourceHash = string.Empty,
            exportVersion = 0,
        });

        // 직렬화 복제로 [SerializeReference] 객체(중첩 포함)를 새 인스턴스로 만든다.
        CommandGraphData copy = Object.Instantiate(source);
        Object.DestroyImmediate(source);
        copy.name = string.Empty;

        ResolveVariableReferences(copy, analysis);
        return copy;
    }

    /// <summary>사본 안의 모든 <see cref="CommandVariableReference"/> 에 이름으로 찾은 타입별 인덱스를 채운다.</summary>
    private static void ResolveVariableReferences(CommandGraphData copy, CommandGraphAnalysis analysis)
    {
        SerializedObject serializedObject = new SerializedObject(copy);
        SerializedProperty iterator = serializedObject.GetIterator();
        bool enterChildren = true;
        while (iterator.Next(enterChildren))
        {
            enterChildren = iterator.propertyType == SerializedPropertyType.Generic || iterator.propertyType == SerializedPropertyType.ManagedReference;
            if (iterator.type != nameof(CommandVariableReference))
            {
                continue;
            }

            enterChildren = false;
            string name = iterator.FindPropertyRelative("name").stringValue;
            bool isFound = analysis.variableSlots.TryGetValue(name, out CommandGraphAnalysis.VariableSlot slot);
            // 깨진 참조는 검증기가 먼저 오류로 막는다.
            Debug.Assert(isFound, $"그래프 변수 '{name}' 를 찾을 수 없습니다.");
            iterator.FindPropertyRelative("index").intValue = isFound ? slot.index : -1;
        }

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// 사본의 직렬화 값을 경로와 함께 이어 붙여 해시한다.
    /// managed reference 는 rid 대신 타입 이름을 쓰므로 export 마다 값이 바뀌지 않는다. 노드 위치 등 편집 정보는 데이터에 없으므로 해시에 영향이 없다.
    /// </summary>
    private static string ComputeHash(CommandGraphData copy)
    {
        StringBuilder builder = new StringBuilder(1024);
        SerializedObject serializedObject = new SerializedObject(copy);
        SerializedProperty iterator = serializedObject.GetIterator();
        bool enterChildren = true;
        while (iterator.Next(enterChildren))
        {
            enterChildren = iterator.propertyType == SerializedPropertyType.Generic || iterator.propertyType == SerializedPropertyType.ManagedReference;
            if (HASH_EXCLUDED_PATHS.Contains(iterator.propertyPath))
            {
                enterChildren = false;
                continue;
            }

            builder.Append(iterator.propertyPath).Append('=');
            AppendValue(builder, iterator);
            builder.Append('\n');
        }

        return Hash128.Compute(builder.ToString()).ToString();
    }

    private static void AppendValue(StringBuilder builder, SerializedProperty property)
    {
        switch (property.propertyType)
        {
            case SerializedPropertyType.Integer:
            case SerializedPropertyType.ArraySize:
            case SerializedPropertyType.LayerMask:
            case SerializedPropertyType.Character:
                builder.Append(property.longValue);
                break;
            case SerializedPropertyType.Boolean:
                builder.Append(property.boolValue);
                break;
            case SerializedPropertyType.Float:
                builder.Append(property.doubleValue.ToString("R", CultureInfo.InvariantCulture));
                break;
            case SerializedPropertyType.String:
                builder.Append(property.stringValue);
                break;
            case SerializedPropertyType.Enum:
                builder.Append(property.intValue);
                break;
            case SerializedPropertyType.ManagedReference:
                builder.Append(property.managedReferenceFullTypename);
                break;
            case SerializedPropertyType.ObjectReference:
                if (property.objectReferenceValue != null
                    && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(property.objectReferenceValue, out string guid, out long localId))
                {
                    builder.Append(guid).Append(':').Append(localId);
                }
                break;
            case SerializedPropertyType.Generic:
                break;
            default:
                // Vector 등은 자식 프로퍼티로 순회되지 않으므로 boxedValue 로 기록한다.
                builder.Append(property.boxedValue);
                break;
        }
    }

    #endregion

    #region 에셋 / Addressables

    /// <summary>
    /// export 할 데이터 에셋을 찾는다. 없으면 target 은 null 이고 targetPath 에 새로 만든다.
    /// 다른 그래프의 데이터는 덮어쓰지 않는다. 주인은 이름이 아니라 데이터에 기록된 그래프 GUID 로 판단한다.
    /// </summary>
    private static bool TryFindTarget(CommandGraph graph, out CommandGraphData target, out string targetPath)
    {
        // 그래프를 복제하면 exportTarget 참조도 복사되어 원본의 데이터를 가리킨다. 이때는 자기 데이터를 새로 찾는다.
        target = graph.ExportTarget;
        if (target != null && !IsOwnedByOtherGraph(target, graph, out _))
        {
            targetPath = AssetDatabase.GetAssetPath(target);
            return true;
        }

        targetPath = GetDefaultTargetPath(graph);
        target = AssetDatabase.LoadAssetAtPath<CommandGraphData>(targetPath);
        if (target == null && AssetDatabase.LoadMainAssetAtPath(targetPath) != null)
        {
            Debug.LogError($"[CommandGraph] export 경로에 다른 타입의 에셋이 있습니다: {targetPath}", graph);
            return false;
        }

        if (target != null && IsOwnedByOtherGraph(target, graph, out string ownerPath))
        {
            Debug.LogError($"[CommandGraph] export 경로의 데이터가 다른 그래프의 것이라 export 를 중단했습니다: {targetPath} (주인: {ownerPath})\n이 데이터 에셋의 이름을 바꾸거나 export 하려는 그래프의 이름을 바꾸세요. 데이터 이름을 바꿔도 주인 그래프의 참조는 유지됩니다.", graph);
            return false;
        }

        return true;
    }

    /// <summary>
    /// 데이터가 지금 존재하는 다른 그래프의 것인지. 주인 그래프가 삭제된 데이터는 이어받을 수 있으므로 false 다.
    /// </summary>
    private static bool IsOwnedByOtherGraph(CommandGraphData data, CommandGraph graph, out string ownerPath)
    {
        ownerPath = AssetDatabase.GUIDToAssetPath(data.SourceGraphGuid);
        CommandGraph owner = AssetDatabase.LoadAssetAtPath<CommandGraph>(ownerPath);
        return owner != null && owner != graph;
    }

    /// <summary>
    /// 데이터 에셋을 Addressables 그룹에 넣고 라벨을 지정한다. 등록한 그룹을 반환하며 저장은 호출하는 쪽이 한다.
    /// Addressables 설정이 없는 프로젝트일 수 있으므로 명시적으로 처리한다(이때 null).
    /// </summary>
    private static AddressableAssetGroup EnsureAddressableEntry(CommandGraphData target)
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            Debug.LogError("[CommandGraph] Addressables 설정이 없어 데이터 에셋을 등록하지 못했습니다. Window > Asset Management > Addressables > Groups 에서 설정을 만드세요.", target);
            return null;
        }

        AddressableAssetGroup group = settings.FindGroup(GROUP_NAME);
        if (group == null)
        {
            // 기본(로컬) 그룹의 스키마를 복사해 만든다.
            group = settings.CreateGroup(GROUP_NAME, false, false, true, settings.DefaultGroup.Schemas);
        }

        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(target));
        AddressableAssetEntry entry = settings.FindAssetEntry(guid);
        if (entry == null || entry.parentGroup != group)
        {
            entry = settings.CreateOrMoveEntry(guid, group, false, true);
        }

        if (!entry.labels.Contains(CommandSystem.COMMAND_DATA_LABEL))
        {
            entry.SetLabel(CommandSystem.COMMAND_DATA_LABEL, true, true, true);
        }

        return group;
    }

    #endregion
}
