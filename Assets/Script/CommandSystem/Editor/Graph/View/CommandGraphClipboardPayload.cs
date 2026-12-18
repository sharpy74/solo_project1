using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 노드 복사 데이터의 JSON 직렬화용 컨테이너(<see cref="CommandGraphClipboard"/>).
/// SerializeReference 명령 객체를 EditorJsonUtility 로 다루기 위해 ScriptableObject 로 둔다. 에셋으로 저장하지 않는다.
/// </summary>
public sealed class CommandGraphClipboardPayload : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public int id;
        public Vector2 position;
        [SerializeReference] public CommandContext context;
#if UNITY_EDITOR
        public string description;
#endif
    }

    public List<Entry> nodes = new List<Entry>(8);
    public List<CommandGraphEdge> edges = new List<CommandGraphEdge>(8);
}
