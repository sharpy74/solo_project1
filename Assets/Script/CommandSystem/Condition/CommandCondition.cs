using System;

/// <summary>
/// 조건 평가 시 runner 의 그래프 변수에 대한 읽기 접근만 제공한다. 할당 없이 값으로 전달한다.
/// </summary>
public readonly struct CommandConditionContext
{
    private readonly CommandGraphVariables variables;

    public CommandConditionContext(CommandGraphVariables variables)
    {
        this.variables = variables;
    }

    public bool GetBool(int index) => variables.GetBool(index);
    public int GetInt(int index) => variables.GetInt(index);
    public float GetFloat(int index) => variables.GetFloat(index);
}

/// <summary>
/// Branch 등에서 쓰는 조건. 흐름이 도착한 순간 한 번 평가된다.
/// 프로젝트 전용 조건(게임 상태 조회형)은 RequireImplement/Conditions/ 에 추가한다.
/// </summary>
[Serializable]
public abstract class CommandCondition
{
    public abstract bool Evaluate(CommandConditionContext context);
}
