using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 검증 결과 목록. 노드가 지정된 이슈를 클릭하면 <see cref="NodeClicked"/> 로 노드 ID 를 알린다.
/// </summary>
public sealed class CommandGraphIssueList : VisualElement
{
    public const string USS_CLASS = "command-issues";
    public const string USS_TITLE = USS_CLASS + "__title";
    public const string USS_ITEM = USS_CLASS + "__item";
    public const string USS_ITEM_ERROR = USS_ITEM + "--error";
    public const string USS_ITEM_WARNING = USS_ITEM + "--warning";
    public const string USS_ITEM_LINK = USS_ITEM + "--link";
    public const string USS_EMPTY = USS_CLASS + "__empty";

    private readonly Label title;
    private readonly VisualElement items;

    public event Action<int> NodeClicked;

    public CommandGraphIssueList()
    {
        AddToClassList(USS_CLASS);

        title = new Label();
        title.AddToClassList(USS_TITLE);
        Add(title);

        items = new VisualElement();
        Add(items);

        SetResult(null);
    }

    /// <summary>검증 결과를 표시한다. null 은 아직 검증하지 않은 상태(그래프 없음)다.</summary>
    public void SetResult(CommandGraphValidationResult result)
    {
        items.Clear();

        if (result == null)
        {
            title.text = "검증 결과";
            return;
        }

        title.text = $"검증 결과 (오류 {result.Count(CommandGraphIssueSeverity.Error)}, 경고 {result.Count(CommandGraphIssueSeverity.Warning)})";

        List<CommandGraphIssue> issues = result.issues;
        int issueCount = issues.Count;
        if (issueCount == 0)
        {
            Label empty = new Label("문제 없음");
            empty.AddToClassList(USS_EMPTY);
            items.Add(empty);
            return;
        }

        for (int i = 0; i < issueCount; i++)
        {
            items.Add(CreateItem(issues[i]));
        }
    }

    private Label CreateItem(in CommandGraphIssue issue)
    {
        bool isError = issue.severity == CommandGraphIssueSeverity.Error;
        string prefix = isError ? "[오류] " : "[경고] ";
        string node = issue.nodeId != CommandGraph.NO_NODE ? $"#{issue.nodeId} " : string.Empty;

        Label item = new Label(prefix + node + issue.message);
        item.AddToClassList(USS_ITEM);
        item.AddToClassList(isError ? USS_ITEM_ERROR : USS_ITEM_WARNING);

        if (issue.nodeId != CommandGraph.NO_NODE)
        {
            int nodeId = issue.nodeId;
            item.AddToClassList(USS_ITEM_LINK);
            item.tooltip = "클릭하면 노드로 이동";
            item.RegisterCallback<ClickEvent>(_ => NodeClicked?.Invoke(nodeId));
        }

        return item;
    }
}
