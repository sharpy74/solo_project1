using UnityEngine;

public static partial class CommandSystem
{
    /// <summary>중복 일시정지 횟수. 마지막 해제 시에만 속도를 복원한다.</summary>
    private static int pauseCount;

    /// <summary>첫 일시정지 직전의 게임 속도.</summary>
    private static float speedBeforePause;

    public static void SetPauseInternal()
    {
        if (pauseCount == 0)
        {
            speedBeforePause = TimeManager.Instance.GameSpeed;
            TimeManager.Instance.SetGameSpeed(0.0f);
        }

        pauseCount++;
    }

    public static void SetResumeInternal()
    {
        Debug.Assert(pauseCount > 0, "일시정지 상태가 아닌데 재개가 호출되었습니다.");

        pauseCount--;
        if (pauseCount == 0)
        {
            TimeManager.Instance.SetGameSpeed(speedBeforePause);
        }
    }
}
