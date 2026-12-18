using System;
using UnityEngine;

/// <summary>
/// 편집용 그래프 노드. 에디터 어셈블리에만 있으므로 위치 등 편집 정보는 빌드에 포함되지 않는다.
/// </summary>
[Serializable]
public sealed class CommandGraphNode
{
    [SerializeField] private int id;
    [SerializeField] private Vector2 position;
    [SerializeReference] private CommandContext context;

#if UNITY_EDITOR
    // 메모용이므로 이 파일이 플레이어 어셈블리에 들어가도 변수가 남지 않게 막는다.
    [SerializeField] private string description = string.Empty;
#endif

    public int Id => id;
    public CommandContext Context => context;

    public Vector2 Position
    {
        get => position;
        set => position = value;
    }

#if UNITY_EDITOR
    /// <summary>노드 설명용 메모. 실행에는 쓰지 않으며 <see cref="CommandGraphData"/> 로 export 하지 않는다.</summary>
    public string Description
    {
        get => description;
        set => description = value;
    }
#endif

    public CommandGraphNode(int id, Vector2 position, CommandContext context)
    {
        this.id = id;
        this.position = position;
        this.context = context;
    }
}
