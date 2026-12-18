using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 그래프 노드 하나의 뷰. 상태를 보유하지 않고 <see cref="CommandGraphNode"/> 로부터 만들어진다(데이터 변경 시 전체 재구성).
/// 제목, 입력 포트 1개, 출력 포트 N개와 진입·오류·경고·Missing·선택 표시를 담당한다.
/// </summary>
public sealed class CommandNodeView : VisualElement
{
    public const string USS_CLASS = "command-node";
    public const string USS_HEADER = USS_CLASS + "__header";
    public const string USS_TITLE = USS_CLASS + "__title";
    public const string USS_ID = USS_CLASS + "__id";
    public const string USS_PORTS = USS_CLASS + "__ports";
    public const string USS_INPUTS = USS_CLASS + "__inputs";
    public const string USS_OUTPUTS = USS_CLASS + "__outputs";
    public const string USS_ENTRY = USS_CLASS + "--entry";
    public const string USS_MISSING = USS_CLASS + "--missing";
    public const string USS_ERROR = USS_CLASS + "--error";
    public const string USS_WARNING = USS_CLASS + "--warning";
    public const string USS_SELECTED = USS_CLASS + "--selected";
    public const string USS_CATEGORY_COMMAND = USS_CLASS + "--command";
    public const string USS_CATEGORY_FLOW = USS_CLASS + "--flow";
    public const string USS_CATEGORY_DATA = USS_CLASS + "--data";
    public const string USS_RUNNING = USS_CLASS + "--running";
    public const string USS_BADGE = USS_CLASS + "__badge";
    public const string USS_BADGE_ERROR = USS_BADGE + "--error";
    public const string USS_BADGE_WARNING = USS_BADGE + "--warning";
    public const string USS_BADGE_RUNNING = USS_BADGE + "--running";

    private readonly CommandPortView[] outputPorts;
    private readonly string descriptionText;
    private readonly StringBuilder issueText = new StringBuilder(64);
    private readonly Label issueBadge;
    private readonly Label runningBadge;
    private int errorCount;
    private int warningCount;
    private int runningFlowCount;

    public int NodeId { get; }
    public CommandPortView InputPort { get; }

    /// <summary>입력 연결을 받을 수 있는지. false 면 <see cref="InputPort"/> 는 숨겨져 있다.</summary>
    public bool HasInputPort { get; }
    public int OutputPortCount => outputPorts.Length;
    public bool IsMissing { get; }
    public bool HasError => errorCount > 0;
    public bool HasWarning => warningCount > 0;
    public bool IsSelected { get; private set; }

    /// <summary>Play Mode 에서 이 노드에 머물러 있는 흐름 수(디버그 표시).</summary>
    public int RunningFlowCount => runningFlowCount;
    public string IssueBadgeText => issueBadge.text;

    public CommandNodeView(CommandGraphNode node, bool isEntry)
    {
        Debug.Assert(node != null);

        NodeId = node.Id;
        CommandContext context = node.Context;
        IsMissing = context == null;
        descriptionText = string.IsNullOrWhiteSpace(node.Description) ? string.Empty : "[설명] " + node.Description.Trim();

        AddToClassList(USS_CLASS);
        AddToClassList(GetCategoryClass(context));
        EnableInClassList(USS_ENTRY, isEntry);
        EnableInClassList(USS_MISSING, IsMissing);

        style.left = node.Position.x;
        style.top = node.Position.y;

        VisualElement header = new VisualElement();
        header.AddToClassList(USS_HEADER);
        Add(header);

        Label title = new Label(GetTitle(context, isEntry));
        title.AddToClassList(USS_TITLE);
        header.Add(title);

        runningBadge = new Label { pickingMode = PickingMode.Ignore };
        runningBadge.AddToClassList(USS_BADGE);
        runningBadge.AddToClassList(USS_BADGE_RUNNING);
        runningBadge.style.display = DisplayStyle.None;
        header.Add(runningBadge);

        issueBadge = new Label { pickingMode = PickingMode.Ignore };
        issueBadge.AddToClassList(USS_BADGE);
        issueBadge.style.display = DisplayStyle.None;
        header.Add(issueBadge);

        Label idLabel = new Label("#" + node.Id.ToString());
        idLabel.AddToClassList(USS_ID);
        header.Add(idLabel);

        VisualElement ports = new VisualElement();
        ports.AddToClassList(USS_PORTS);
        Add(ports);

        VisualElement inputs = new VisualElement();
        inputs.AddToClassList(USS_INPUTS);
        ports.Add(inputs);

        VisualElement outputs = new VisualElement();
        outputs.AddToClassList(USS_OUTPUTS);
        ports.Add(outputs);

        // 입력이 없는 노드(Start)도 포트 객체는 만들어 두고 숨긴다(연결선 계산 등에서 null 분기를 늘리지 않기 위해).
        InputPort = new CommandPortView(this, CommandPortDirection.Input, 0, "In");
        inputs.Add(InputPort);
        HasInputPort = IsMissing || context.HasInputPort;
        if (!HasInputPort)
        {
            InputPort.style.display = DisplayStyle.None;
        }

        // 타입이 없는(Missing) 노드는 출력 포트 수를 알 수 없으므로 출력 포트를 만들지 않는다.
        int portCount = IsMissing ? 0 : context.OutputPortCount;
        outputPorts = new CommandPortView[portCount];
        for (int i = 0; i < portCount; i++)
        {
            CommandPortView port = new CommandPortView(this, CommandPortDirection.Output, i, context.GetOutputPortName(i));
            outputPorts[i] = port;
            outputs.Add(port);
        }

        UpdateTooltip();
    }

    /// <summary>범위 밖 포트(Missing 노드 또는 포트 수가 줄어든 노드)는 null.</summary>
    public CommandPortView GetOutputPortOrNull(int port)
    {
        return port >= 0 && port < outputPorts.Length ? outputPorts[port] : null;
    }

    /// <summary>드래그 중 미리보기 위치(그래프 좌표). 데이터는 드래그가 끝날 때 편집 모델이 바꾼다.</summary>
    public void SetPosition(Vector2 position)
    {
        style.left = position.x;
        style.top = position.y;
    }

    public void SetSelected(bool selected)
    {
        IsSelected = selected;
        EnableInClassList(USS_SELECTED, selected);
    }

    public void ClearIssues()
    {
        errorCount = 0;
        warningCount = 0;
        issueText.Clear();
        UpdateIssueDisplay();
    }

    public void AddIssue(in CommandGraphIssue issue)
    {
        if (issue.severity == CommandGraphIssueSeverity.Error)
        {
            errorCount++;
        }
        else
        {
            warningCount++;
        }

        if (issueText.Length > 0)
        {
            issueText.Append('\n');
        }
        issueText.Append(issue.severity == CommandGraphIssueSeverity.Error ? "[오류] " : "[경고] ").Append(issue.message);
        UpdateIssueDisplay();
    }

    private void UpdateIssueDisplay()
    {
        EnableInClassList(USS_ERROR, errorCount > 0);
        EnableInClassList(USS_WARNING, errorCount == 0 && warningCount > 0);
        UpdateTooltip();

        // 헤더 배지: 오류가 있으면 오류 수(경고 수는 툴팁), 경고만 있으면 경고 수.
        bool hasIssue = errorCount > 0 || warningCount > 0;
        issueBadge.style.display = hasIssue ? DisplayStyle.Flex : DisplayStyle.None;
        issueBadge.EnableInClassList(USS_BADGE_ERROR, errorCount > 0);
        issueBadge.EnableInClassList(USS_BADGE_WARNING, errorCount == 0 && warningCount > 0);
        issueBadge.text = errorCount > 0 ? "오류 " + errorCount.ToString() : hasIssue ? "경고 " + warningCount.ToString() : string.Empty;
    }

    /// <summary>마우스를 올렸을 때 설명과 오류·경고를 함께 보여준다. 설명이 먼저 나온다.</summary>
    private void UpdateTooltip()
    {
        if (descriptionText.Length > 0 && issueText.Length > 0)
        {
            tooltip = descriptionText + "\n\n" + issueText.ToString();
        }
        else
        {
            tooltip = descriptionText.Length > 0 ? descriptionText : issueText.ToString();
        }
    }

    /// <summary>Play Mode 디버그: 이 노드에 머문 흐름 수를 표시한다. 0 이면 표시를 지운다.</summary>
    public void SetRunningFlowCount(int count)
    {
        if (runningFlowCount == count)
        {
            return;
        }

        runningFlowCount = count;
        EnableInClassList(USS_RUNNING, count > 0);
        runningBadge.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        runningBadge.text = count > 1 ? "실행 중 ×" + count.ToString() : "실행 중";
    }

    private static string GetTitle(CommandContext context, bool isEntry)
    {
        string title = context == null ? "Missing (타입 누락)" : ObjectNames.NicifyVariableName(context.GetType().Name);
        return isEntry ? "▶ " + title : title;
    }

    private static string GetCategoryClass(CommandContext context)
    {
        if (context == null)
        {
            return USS_CATEGORY_COMMAND;
        }

        switch (GetCategory(context.CommandContextType))
        {
            case CommandNodeCategory.Flow: return USS_CATEGORY_FLOW;
            case CommandNodeCategory.Data: return USS_CATEGORY_DATA;
            default: return USS_CATEGORY_COMMAND;
        }
    }

    /// <summary>노드 분류. 노드 색과 생성 메뉴의 그룹에 쓴다.</summary>
    public static CommandNodeCategory GetCategory(CommandContextType type)
    {
        switch (type)
        {
            case CommandContextType.Branch:
            case CommandContextType.Parallel:
            case CommandContextType.Join:
            case CommandContextType.End:
            case CommandContextType.Start:
                return CommandNodeCategory.Flow;

            case CommandContextType.SavePoint:
            case CommandContextType.SetVariable:
                return CommandNodeCategory.Data;

            default:
                return CommandNodeCategory.Command;
        }
    }
}

public enum CommandNodeCategory
{
    Command,
    Flow,
    Data,
}
