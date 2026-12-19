using System;
using System.Diagnostics;
using UnityEngine;

/// <summary>
/// UnityEngine.Debug 래퍼 클래스.
/// UnityEditor와 Development Build에서만 동작하고, 그 외 빌드에서는 호출 자체가 컴파일 단계에서 제거된다.
/// </summary>
/// <remarks>
/// - [Conditional]은 호출하는 쪽의 정의 심볼로 판단하므로, 릴리즈 빌드에서는 인자 계산(문자열 결합 등)까지 함께 제거된다.
/// - 전역 네임스페이스에 선언되어 있어 `using UnityEngine;`이 있는 파일에서도 이 클래스가 UnityEngine.Debug보다 우선한다.
/// - 반환값이 있는 멤버(isDebugBuild, unityLogger 등)는 [Conditional]로 제거할 수 없어 포함하지 않았다. 필요하면 UnityEngine.Debug를 직접 사용한다.
/// - [HideInCallstack]은 Console 창의 "Strip logging callstack" 옵션이 켜져 있을 때 래퍼 프레임을 콜스택에서 숨긴다.
/// </remarks>
public static class Debug
{
    private const string EditorSymbol = "UNITY_EDITOR";
    private const string DevelopmentBuildSymbol = "DEVELOPMENT_BUILD";

    #region Log

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Log(object message)
    {
        UnityEngine.Debug.Log(message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Log(object message, UnityEngine.Object context)
    {
        UnityEngine.Debug.Log(message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogFormat(string format, params object[] args)
    {
        UnityEngine.Debug.LogFormat(format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogFormat(UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.LogFormat(context, format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogFormat(LogType logType, LogOption logOptions, UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.LogFormat(logType, logOptions, context, format, args);
    }

    #endregion

    #region LogWarning

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogWarning(object message)
    {
        UnityEngine.Debug.LogWarning(message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogWarning(object message, UnityEngine.Object context)
    {
        UnityEngine.Debug.LogWarning(message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogWarningFormat(string format, params object[] args)
    {
        UnityEngine.Debug.LogWarningFormat(format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogWarningFormat(UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.LogWarningFormat(context, format, args);
    }

    #endregion

    #region LogError

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogError(object message)
    {
        UnityEngine.Debug.LogError(message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogError(object message, UnityEngine.Object context)
    {
        UnityEngine.Debug.LogError(message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogErrorFormat(string format, params object[] args)
    {
        UnityEngine.Debug.LogErrorFormat(format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogErrorFormat(UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.LogErrorFormat(context, format, args);
    }

    #endregion

    #region LogException

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogException(Exception exception)
    {
        UnityEngine.Debug.LogException(exception);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogException(Exception exception, UnityEngine.Object context)
    {
        UnityEngine.Debug.LogException(exception, context);
    }

    #endregion

    #region LogAssertion

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogAssertion(object message)
    {
        UnityEngine.Debug.LogAssertion(message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogAssertion(object message, UnityEngine.Object context)
    {
        UnityEngine.Debug.LogAssertion(message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogAssertionFormat(string format, params object[] args)
    {
        UnityEngine.Debug.LogAssertionFormat(format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void LogAssertionFormat(UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.LogAssertionFormat(context, format, args);
    }

    #endregion

    #region Assert

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition)
    {
        UnityEngine.Debug.Assert(condition);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition, UnityEngine.Object context)
    {
        UnityEngine.Debug.Assert(condition, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition, object message)
    {
        UnityEngine.Debug.Assert(condition, message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition, string message)
    {
        UnityEngine.Debug.Assert(condition, message);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition, object message, UnityEngine.Object context)
    {
        UnityEngine.Debug.Assert(condition, message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void Assert(bool condition, string message, UnityEngine.Object context)
    {
        UnityEngine.Debug.Assert(condition, message, context);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void AssertFormat(bool condition, string format, params object[] args)
    {
        UnityEngine.Debug.AssertFormat(condition, format, args);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol), HideInCallstack]
    public static void AssertFormat(bool condition, UnityEngine.Object context, string format, params object[] args)
    {
        UnityEngine.Debug.AssertFormat(condition, context, format, args);
    }

    #endregion

    #region Draw

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawLine(Vector3 start, Vector3 end)
    {
        UnityEngine.Debug.DrawLine(start, end);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawLine(Vector3 start, Vector3 end, Color color)
    {
        UnityEngine.Debug.DrawLine(start, end, color);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration)
    {
        UnityEngine.Debug.DrawLine(start, end, color, duration);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration, bool depthTest)
    {
        UnityEngine.Debug.DrawLine(start, end, color, duration, depthTest);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawRay(Vector3 start, Vector3 dir)
    {
        UnityEngine.Debug.DrawRay(start, dir);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawRay(Vector3 start, Vector3 dir, Color color)
    {
        UnityEngine.Debug.DrawRay(start, dir, color);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration)
    {
        UnityEngine.Debug.DrawRay(start, dir, color, duration);
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration, bool depthTest)
    {
        UnityEngine.Debug.DrawRay(start, dir, color, duration, depthTest);
    }

    #endregion

    #region Etc

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void Break()
    {
        UnityEngine.Debug.Break();
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void DebugBreak()
    {
        UnityEngine.Debug.DebugBreak();
    }

    [Conditional(EditorSymbol), Conditional(DevelopmentBuildSymbol)]
    public static void ClearDeveloperConsole()
    {
        UnityEngine.Debug.ClearDeveloperConsole();
    }

    #endregion
}
