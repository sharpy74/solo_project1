using System;
using UnityEngine;

public enum CommandProgressPolicy
{
    /// <summary>진행을 저장하지 않는다. 언제나 초기 상태로 시작한다.</summary>
    AlwaysFromStart,
    /// <summary>마지막 SavePoint 부터 재개한다. 저장이 없으면 처음부터 시작한다.</summary>
    ResumeFromSavePoint,
}

/// <summary>
/// 런타임 실행용 그래프 데이터. 편집용 CommandGraph(에디터 전용)에서 export 되어 만들어진다.
/// 노드는 0 부터의 인덱스로 표현되고, 실행에 필요한 조회 정보는 export 시점에 미리 계산되어 있다.
/// 런타임 코드는 이 에셋을 읽기만 한다.
/// </summary>
public sealed class CommandGraphData : ScriptableObject
{
    public const int NO_TARGET = -1;

    [SerializeField] private int identifier;
    [SerializeField] private CommandProgressPolicy progressPolicy;
    [SerializeField] private CommandResetFlag resetFlag;
    [SerializeField] private int entryIndex;
    [SerializeReference] private BeginCommandCondition beginCondition;

    [SerializeField] private bool[] boolVariables = Array.Empty<bool>();
    [SerializeField] private int[] intVariables = Array.Empty<int>();
    [SerializeField] private float[] floatVariables = Array.Empty<float>();

    [SerializeReference] private CommandContext[] contexts = Array.Empty<CommandContext>();

    /// <summary>
    /// 노드별 출력 포트 시작 위치(길이 = 노드 수 + 1).
    /// 노드 i 의 포트 p 대상은 outputTargets[outputOffsets[i] + p] 이다.
    /// </summary>
    [SerializeField] private int[] outputOffsets = new int[] { 0 };

    /// <summary>출력 포트별 대상 노드 인덱스. 연결 없음은 <see cref="NO_TARGET"/>.</summary>
    [SerializeField] private int[] outputTargets = Array.Empty<int>();

    /// <summary>노드별 들어오는 연결 수. Join All 의 도착 판정에 쓴다.</summary>
    [SerializeField] private int[] incomingCounts = Array.Empty<int>();

    /// <summary>Join 노드와 짝을 이루는 Parallel 노드 인덱스. Join 이 아니거나 짝이 없으면 <see cref="NO_TARGET"/>.</summary>
    [SerializeField] private int[] forkOwners = Array.Empty<int>();

    [SerializeField] private string sourceGraphGuid;
    [SerializeField] private string sourceHash;

    /// <summary>에디터 표시용. 데이터를 지우고 다시 만들면 1 부터 다시 세므로 내용 비교에는 sourceHash 를 쓴다.</summary>
    [SerializeField] private int exportVersion;

    public int Identifier => identifier;
    public CommandProgressPolicy ProgressPolicy => progressPolicy;
    public CommandResetFlag ResetFlag => resetFlag;
    public int EntryIndex => entryIndex;
    public BeginCommandCondition BeginCondition => beginCondition;

    public ReadOnlySpan<bool> InitialBoolValues => boolVariables;
    public ReadOnlySpan<int> InitialIntValues => intVariables;
    public ReadOnlySpan<float> InitialFloatValues => floatVariables;

    public int NodeCount => contexts.Length;

    public string SourceGraphGuid => sourceGraphGuid;
    public string SourceHash => sourceHash;
    public int ExportVersion => exportVersion;

    public CommandContext GetContext(int nodeIndex)
    {
        Debug.Assert(nodeIndex >= 0 && nodeIndex < contexts.Length, $"노드 인덱스 범위 초과: {nodeIndex}");
        return contexts[nodeIndex];
    }

    public int GetOutputPortCount(int nodeIndex)
    {
        Debug.Assert(nodeIndex >= 0 && nodeIndex < contexts.Length, $"노드 인덱스 범위 초과: {nodeIndex}");
        return outputOffsets[nodeIndex + 1] - outputOffsets[nodeIndex];
    }

    /// <summary>출력 포트의 대상 노드 인덱스. 연결이 없으면 <see cref="NO_TARGET"/>.</summary>
    public int GetOutputTarget(int nodeIndex, int port)
    {
        Debug.Assert(port >= 0 && port < GetOutputPortCount(nodeIndex), $"출력 포트 범위 초과. node: {nodeIndex}, port: {port}");
        return outputTargets[outputOffsets[nodeIndex] + port];
    }

    public int GetIncomingCount(int nodeIndex)
    {
        Debug.Assert(nodeIndex >= 0 && nodeIndex < incomingCounts.Length, $"노드 인덱스 범위 초과: {nodeIndex}");
        return incomingCounts[nodeIndex];
    }

    public int GetForkOwner(int nodeIndex)
    {
        Debug.Assert(nodeIndex >= 0 && nodeIndex < forkOwners.Length, $"노드 인덱스 범위 초과: {nodeIndex}");
        return forkOwners[nodeIndex];
    }

#if UNITY_EDITOR
    /// <summary>Exporter(2단계)와 검증 스크립트가 데이터를 채울 때 쓰는 입력 묶음.</summary>
    public sealed class EditorContent
    {
        public int identifier;
        public CommandProgressPolicy progressPolicy;
        public CommandResetFlag resetFlag;
        public int entryIndex;
        public BeginCommandCondition beginCondition;

        public bool[] boolVariables = Array.Empty<bool>();
        public int[] intVariables = Array.Empty<int>();
        public float[] floatVariables = Array.Empty<float>();

        public CommandContext[] contexts = Array.Empty<CommandContext>();
        public int[] outputOffsets = new int[] { 0 };
        public int[] outputTargets = Array.Empty<int>();
        public int[] incomingCounts = Array.Empty<int>();
        public int[] forkOwners = Array.Empty<int>();

        public string sourceGraphGuid;
        public string sourceHash;
        public int exportVersion;
    }

    /// <summary>에디터 전용. 데이터 전체를 교체한다. 배열 정합성은 Assert 로 확인한다.</summary>
    public void EditorSetContent(EditorContent content)
    {
        Debug.Assert(content != null);

        int nodeCount = content.contexts.Length;
        Debug.Assert(content.outputOffsets.Length == nodeCount + 1, "outputOffsets 길이는 노드 수 + 1 이어야 합니다.");
        Debug.Assert(content.outputOffsets[nodeCount] == content.outputTargets.Length, "outputOffsets 마지막 값은 outputTargets 길이와 같아야 합니다.");
        Debug.Assert(content.incomingCounts.Length == nodeCount && content.forkOwners.Length == nodeCount, "노드별 배열 길이가 노드 수와 다릅니다.");
        Debug.Assert(nodeCount == 0 || (content.entryIndex >= 0 && content.entryIndex < nodeCount), "entryIndex 범위 초과");

        for (int i = 0; i < nodeCount; i++)
        {
            Debug.Assert(content.contexts[i] != null, $"노드 {i} 의 명령이 null 입니다.");
            Debug.Assert(content.outputOffsets[i + 1] - content.outputOffsets[i] == content.contexts[i].OutputPortCount,
                $"노드 {i} 의 출력 포트 수가 명령 정의와 다릅니다.");
        }

        identifier = content.identifier;
        progressPolicy = content.progressPolicy;
        resetFlag = content.resetFlag;
        entryIndex = content.entryIndex;
        beginCondition = content.beginCondition;

        boolVariables = content.boolVariables;
        intVariables = content.intVariables;
        floatVariables = content.floatVariables;

        contexts = content.contexts;
        outputOffsets = content.outputOffsets;
        outputTargets = content.outputTargets;
        incomingCounts = content.incomingCounts;
        forkOwners = content.forkOwners;

        sourceGraphGuid = content.sourceGraphGuid;
        sourceHash = content.sourceHash;
        exportVersion = content.exportVersion;
    }
#endif
}
