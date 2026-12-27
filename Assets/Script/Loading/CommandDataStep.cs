using Cysharp.Threading.Tasks;

/// <summary>CommandSystem 의 그래프 데이터를 로드한다. 게임을 시작할 때 한 번만 쓴다.</summary>
public sealed class CommandDataStep : PercentLoadingStep
{
    public override float Ratio => CommandSystem.DataLoadProgress;

    public override UniTask<bool> RunAsync()
    {
        return CommandSystem.LoadGraphDatasAsync();
    }
}
