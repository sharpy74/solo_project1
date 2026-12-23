using System;
using UnityEngine;

public enum CommandVariableType
{
    Bool,
    Int,
    Float,
}

/// <summary>
/// 명령·조건이 그래프 변수를 참조할 때 쓰는 값.
/// 편집용 그래프에서는 이름으로 고르고, export 시 타입별 인덱스가 채워진다. 런타임은 인덱스만 사용한다.
/// </summary>
[Serializable]
public struct CommandVariableReference
{
    [SerializeField] private string name;
    [SerializeField] private CommandVariableType type;
    [SerializeField] private int index;

    public string Name => name;
    public CommandVariableType Type => type;
    public int Index => index;

    public CommandVariableReference(string name, CommandVariableType type, int index)
    {
        this.name = name;
        this.type = type;
        this.index = index;
    }
}

/// <summary>
/// runner 가 보유하는 그래프 변수 값. 같은 runner 의 흐름끼리 공유한다.
/// 타입별 배열로 보관해 박싱과 문자열 조회가 없다.
/// </summary>
public sealed class CommandGraphVariables
{
    private bool[] boolValues = Array.Empty<bool>();
    private int[] intValues = Array.Empty<int>();
    private float[] floatValues = Array.Empty<float>();

    public int BoolCount => boolValues.Length;
    public int IntCount => intValues.Length;
    public int FloatCount => floatValues.Length;

    /// <summary>데이터의 초기값으로 되돌린다. 배열 길이가 같으면 재사용한다.</summary>
    public void Initialize(CommandGraphData data)
    {
        Debug.Assert(data != null);

        CopyValues(data.InitialBoolValues, ref boolValues);
        CopyValues(data.InitialIntValues, ref intValues);
        CopyValues(data.InitialFloatValues, ref floatValues);
    }

    /// <summary>저장 기록의 값으로 덮어쓴다. 길이 일치는 호출하는 쪽에서 확인한다(<see cref="IsMatchedRecord"/>).</summary>
    public void Restore(CommandProgressRecord record)
    {
        Debug.Assert(record != null && IsMatchedRecord(record));

        Array.Copy(record.boolValues, boolValues, boolValues.Length);
        Array.Copy(record.intValues, intValues, intValues.Length);
        Array.Copy(record.floatValues, floatValues, floatValues.Length);
    }

    public bool IsMatchedRecord(CommandProgressRecord record)
    {
        return record.boolValues != null && record.boolValues.Length == boolValues.Length
            && record.intValues != null && record.intValues.Length == intValues.Length
            && record.floatValues != null && record.floatValues.Length == floatValues.Length;
    }

    /// <summary>현재 값을 저장 기록에 복사한다. SavePoint 저장 시에만 쓰므로 배열을 새로 만든다.</summary>
    public void WriteTo(CommandProgressRecord record)
    {
        Debug.Assert(record != null);

        record.boolValues = (bool[])boolValues.Clone();
        record.intValues = (int[])intValues.Clone();
        record.floatValues = (float[])floatValues.Clone();
    }

    public bool GetBool(int index)
    {
        Debug.Assert(index >= 0 && index < boolValues.Length, $"Bool 변수 인덱스 범위 초과: {index}");
        return boolValues[index];
    }

    public int GetInt(int index)
    {
        Debug.Assert(index >= 0 && index < intValues.Length, $"Int 변수 인덱스 범위 초과: {index}");
        return intValues[index];
    }

    public float GetFloat(int index)
    {
        Debug.Assert(index >= 0 && index < floatValues.Length, $"Float 변수 인덱스 범위 초과: {index}");
        return floatValues[index];
    }

    public void SetBool(int index, bool value)
    {
        Debug.Assert(index >= 0 && index < boolValues.Length, $"Bool 변수 인덱스 범위 초과: {index}");
        boolValues[index] = value;
    }

    public void SetInt(int index, int value)
    {
        Debug.Assert(index >= 0 && index < intValues.Length, $"Int 변수 인덱스 범위 초과: {index}");
        intValues[index] = value;
    }

    public void SetFloat(int index, float value)
    {
        Debug.Assert(index >= 0 && index < floatValues.Length, $"Float 변수 인덱스 범위 초과: {index}");
        floatValues[index] = value;
    }

    private static void CopyValues<T>(ReadOnlySpan<T> source, ref T[] destination)
    {
        if (destination.Length != source.Length)
        {
            destination = source.Length == 0 ? Array.Empty<T>() : new T[source.Length];
        }

        source.CopyTo(destination);
    }
}
