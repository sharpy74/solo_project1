using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "CommandContextNode", menuName = "Command Context/" + "Command Context Node")]
public class CommandContextNode : ScriptableObject
{
    [SerializeReference] private List<CommandContext> commandContexts = new List<CommandContext>(8);

    [SerializeField] private BeginCommandConditionType beginConditionType;
    [SerializeReference] private BeginCommandCondition beginCondition;

    [SerializeField] private bool requireSave;

    [NonSerialized] private CommandContextContainer commandContextContainer;

    [NonSerialized] private int contextIndex;
    public int ContextIndex => contextIndex;

    public void Initialize(CommandContextContainer container)
    {
        commandContextContainer = container;

        int loopCount = commandContexts.Count;
        for (int i = 0; i < loopCount; i++)
        {
            commandContexts[i].Initialize(this);
        }
    }

    public bool IsBeginCommandBehaviour()
    {
        return beginCondition.IsBeginAble(this);
    }

    public void OnStart()
    {
        contextIndex = 0;
        commandContexts[contextIndex].OnEnterContext();

        if (requireSave)
        {
            commandContextContainer.RegisterSavePoint(this);
        }
    }

    public void Undo(int count)
    {
        commandContexts[contextIndex].OnStop();

        contextIndex -= count;
        Debug.Assert(contextIndex >= 0 && commandContexts.Count > contextIndex);
        commandContexts[contextIndex].OnEnterContext();
    }

    public void MoveNext()
    {
        commandContexts[contextIndex].OnExit();

        if (commandContexts.Count > ++contextIndex)
        {
            commandContexts[contextIndex].OnEnterContext();
        }
    }

    public void Stop()
    {
        int loopCount = commandContexts.Count;
        for (int i = 0; i < loopCount; i++)
        {
            commandContexts[i].OnStop();
        }
    }
}
