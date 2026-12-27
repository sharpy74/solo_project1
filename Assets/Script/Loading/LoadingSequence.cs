using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

/// <summary>
/// 로딩 작업을 넣은 순서대로 실행한다. 무엇을 로드하는지와 어떻게 보여줄지는 모른다.
/// 한 번 실행하면 다시 쓰지 않는다. 다시 시도할 때는 새로 만든다.
/// </summary>
public sealed class LoadingSequence
{
    private readonly List<LoadingStep> steps = new List<LoadingStep>(4);

    private int currentIndex;

    /// <summary>지금 실행 중인 작업의 진행률. 로딩 화면이 매 프레임 읽는다. 다음 작업으로 넘어가면 0 부터 다시 시작한다.</summary>
    public LoadingProgress Progress => steps[currentIndex].Progress;

    /// <summary>앞의 작업이 끝난 뒤에 실행한다.</summary>
    public void Add(LoadingStep step)
    {
        steps.Add(step);
    }

    /// <summary>앞의 작업이 끝난 뒤에 모두 동시에 실행한다. 서로의 결과가 필요 없는 작업만 넣는다.</summary>
    public void AddParallel(params PercentLoadingStep[] parallelSteps)
    {
        Debug.Assert(parallelSteps.Length > 0, "실행할 작업이 없습니다.");

        steps.Add(new ParallelStep(parallelSteps));
    }

    /// <returns>하나라도 실패하면 남은 작업을 실행하지 않고 false.</returns>
    public async UniTask<bool> RunAsync()
    {
        int count = steps.Count;
        Debug.Assert(count > 0, "실행할 작업이 없습니다.");

        for (int i = 0; i < count; i++)
        {
            currentIndex = i;
            if (!await RunStepAsync(steps[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>작업이 던진 예외도 실패로 바꾼다. 그대로 두면 부른 쪽이 실패를 알지 못해 로딩 중에 멈춘다.</summary>
    private static async UniTask<bool> RunStepAsync(LoadingStep step)
    {
        try
        {
            return await step.RunAsync();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return false;
        }
    }

    /// <summary>여러 작업을 동시에 실행하고 하나의 작업처럼 보여준다. 진행률은 작업들의 평균이다.</summary>
    private sealed class ParallelStep : PercentLoadingStep
    {
        private readonly PercentLoadingStep[] steps;

        public override float Ratio
        {
            get
            {
                float sum = 0f;
                int count = steps.Length;
                for (int i = 0; i < count; i++)
                {
                    sum += steps[i].Ratio;
                }

                return sum / count;
            }
        }

        public ParallelStep(PercentLoadingStep[] steps)
        {
            this.steps = steps;
        }

        /// <returns>하나라도 실패하면 false. 실패한 작업이 있어도 나머지가 끝날 때까지 기다린다.</returns>
        public override async UniTask<bool> RunAsync()
        {
            int count = steps.Length;
            UniTask<bool>[] tasks = new UniTask<bool>[count];
            for (int i = 0; i < count; i++)
            {
                tasks[i] = RunStepAsync(steps[i]);
            }

            bool[] results = await UniTask.WhenAll(tasks);
            for (int i = 0; i < count; i++)
            {
                if (!results[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
