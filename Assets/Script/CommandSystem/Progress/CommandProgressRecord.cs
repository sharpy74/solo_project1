using System;

/// <summary>
/// 그래프 1개의 진행 저장 내용. <see cref="UnityEngine.JsonUtility"/> 로 직렬화하는 저장용 데이터라 공개 필드를 쓴다.
/// </summary>
[Serializable]
public sealed class CommandProgressRecord
{
    public const int NO_SAVE_POINT = -1;

    public int identifier;

    /// <summary>저장 당시 데이터의 내용 해시(sourceHash). 다르면 savePointIndex 가 무효일 수 있다.</summary>
    public string sourceHash;

    /// <summary>마지막으로 도달한 SavePoint 노드 인덱스. 없으면 <see cref="NO_SAVE_POINT"/>.</summary>
    public int savePointIndex = NO_SAVE_POINT;

    /// <summary>그래프를 끝까지 완료했는지. 시작 조건 Once 판정에 쓴다.</summary>
    public bool isCompleted;

    public bool[] boolValues;
    public int[] intValues;
    public float[] floatValues;
}
