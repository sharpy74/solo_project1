using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그래프 창의 노드 선택(노드 ID 목록, 선택 순서 유지). 뷰를 다시 만들어도 유지되며, 없어진 노드는 <see cref="RemoveMissing"/> 로 뺀다.
/// 선택은 Undo 대상이 아니다.
/// </summary>
public sealed class CommandGraphSelection
{
    private readonly List<int> ids = new List<int>(16);

    public event Action Changed;

    public IReadOnlyList<int> Ids => ids;
    public int Count => ids.Count;

    /// <summary>선택이 정확히 1개면 그 ID, 아니면 NO_NODE.</summary>
    public int Single => ids.Count == 1 ? ids[0] : CommandGraph.NO_NODE;

    public bool Contains(int nodeId)
    {
        return ids.Contains(nodeId);
    }

    public void Set(int nodeId)
    {
        if (ids.Count == 1 && ids[0] == nodeId)
        {
            return;
        }

        ids.Clear();
        ids.Add(nodeId);
        Changed?.Invoke();
    }

    public void SetRange(List<int> nodeIds)
    {
        Debug.Assert(nodeIds != null);
        if (SameAs(nodeIds))
        {
            return;
        }

        ids.Clear();
        ids.AddRange(nodeIds);
        Changed?.Invoke();
    }

    public void Add(int nodeId)
    {
        if (ids.Contains(nodeId))
        {
            return;
        }

        ids.Add(nodeId);
        Changed?.Invoke();
    }

    public void Toggle(int nodeId)
    {
        if (!ids.Remove(nodeId))
        {
            ids.Add(nodeId);
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (ids.Count == 0)
        {
            return;
        }

        ids.Clear();
        Changed?.Invoke();
    }

    /// <summary>그래프에 없는 노드 ID 를 뺀다(삭제·Undo 후).</summary>
    public void RemoveMissing(CommandGraph graph)
    {
        Debug.Assert(graph != null);

        bool removed = false;
        for (int i = ids.Count - 1; i >= 0; i--)
        {
            if (graph.FindNodeIndex(ids[i]) < 0)
            {
                ids.RemoveAt(i);
                removed = true;
            }
        }

        if (removed)
        {
            Changed?.Invoke();
        }
    }

    private bool SameAs(List<int> nodeIds)
    {
        if (nodeIds.Count != ids.Count)
        {
            return false;
        }

        int loopCount = ids.Count;
        for (int i = 0; i < loopCount; i++)
        {
            if (ids[i] != nodeIds[i])
            {
                return false;
            }
        }
        return true;
    }
}
