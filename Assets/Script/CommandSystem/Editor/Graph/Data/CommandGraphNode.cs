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

    public int Id => id;
    public CommandContext Context => context;

    public Vector2 Position
    {
        get => position;
        set => position = value;
    }

    public CommandGraphNode(int id, Vector2 position, CommandContext context)
    {
        this.id = id;
        this.position = position;
        this.context = context;
    }
}
