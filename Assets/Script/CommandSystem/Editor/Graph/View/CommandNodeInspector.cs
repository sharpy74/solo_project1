using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 선택 노드 인스펙터. 노드가 1개 선택되면 nodes[i].context 의 하위 필드를 PropertyField 로 표시한다(SerializedObject 바인딩, Undo 자동 기록).
/// 설명(description)은 모든 노드에 같은 방식으로 표시하며, 명령 필드와 섞이지 않게 따로 둔다.
/// 노드 인덱스·명령 인스턴스(managedReferenceId)가 바뀔 때만 다시 바인딩해, 값 입력 중 뷰가 재구성되어도 포커스가 유지된다.
/// </summary>
public sealed class CommandNodeInspector : VisualElement
{
    public const string USS_CLASS = "command-node-inspector";
    public const string USS_TITLE = USS_CLASS + "__title";
    public const string USS_MESSAGE = USS_CLASS + "__message";
    public const string USS_DESCRIPTION = USS_CLASS + "__description";

    private readonly Label title;
    private readonly Label message;
    private readonly VisualElement fields;
    private readonly TextField descriptionField;

    private CommandGraph graph;
    private SerializedObject serializedObject;
    private int boundNodeId = CommandGraph.NO_NODE;
    private int boundIndex = -1;
    private long boundReferenceId = long.MinValue;

    /// <summary>필드를 표시 중인 노드 ID. 없으면 NO_NODE.</summary>
    public int BoundNodeId => boundNodeId;
    public int FieldCount => fields.childCount;

    public CommandNodeInspector()
    {
        AddToClassList(USS_CLASS);

        title = new Label();
        title.AddToClassList(USS_TITLE);
        Add(title);

        message = new Label();
        message.AddToClassList(USS_MESSAGE);
        Add(message);

        fields = new VisualElement();
        Add(fields);

        descriptionField = new TextField("Description")
        {
            multiline = true,
            tooltip = "노드 설명용 메모. 그래프에서 노드에 마우스를 올리면 표시된다. 실행용 데이터에는 포함되지 않는다.",
        };
        descriptionField.AddToClassList(USS_DESCRIPTION);
        descriptionField.style.display = DisplayStyle.None;
        Add(descriptionField);

        style.display = DisplayStyle.None;
    }

    /// <summary>선택 상태에 맞춰 표시를 갱신한다. 선택 변경과 데이터 변경(Refresh) 때 호출한다.</summary>
    public void SetTarget(CommandGraph target, CommandGraphSelection selection)
    {
        Debug.Assert(target != null && selection != null);

        if (graph != target)
        {
            graph = target;
            serializedObject?.Dispose();
            serializedObject = new SerializedObject(target);
            Unbind();
        }

        if (selection.Count == 0)
        {
            Unbind();
            style.display = DisplayStyle.None;
            return;
        }

        style.display = DisplayStyle.Flex;

        if (selection.Count > 1)
        {
            Unbind();
            title.text = $"노드 {selection.Count}개 선택";
            ShowMessage("여러 노드를 선택하면 값을 편집할 수 없습니다. 노드 하나를 선택하세요.");
            return;
        }

        int nodeId = selection.Single;
        int index = graph.FindNodeIndex(nodeId);
        if (index < 0)
        {
            Unbind();
            style.display = DisplayStyle.None;
            return;
        }

        serializedObject.Update();
        SerializedProperty context = serializedObject.FindProperty($"nodes.Array.data[{index}].context");
        Debug.Assert(context != null && context.propertyType == SerializedPropertyType.ManagedReference);

        long referenceId = context.managedReferenceId;
        if (nodeId == boundNodeId && index == boundIndex && referenceId == boundReferenceId)
        {
            return;
        }

        Bind(nodeId, index, context);
    }

    /// <summary>창이 닫히거나 그래프가 없어질 때 SerializedObject 를 해제한다.</summary>
    public void Release()
    {
        Unbind();
        serializedObject?.Dispose();
        serializedObject = null;
        graph = null;
        style.display = DisplayStyle.None;
    }

    private void Bind(int nodeId, int index, SerializedProperty context)
    {
        boundNodeId = nodeId;
        boundIndex = index;
        boundReferenceId = context.managedReferenceId;
        fields.Clear();

        // 설명은 Start 와 Missing 노드에도 쓸 수 있으므로 명령 종류를 확인하기 전에 바인딩한다.
        descriptionField.BindProperty(serializedObject.FindProperty($"nodes.Array.data[{index}].description"));
        descriptionField.style.display = DisplayStyle.Flex;

        object value = context.managedReferenceValue;
        if (value == null)
        {
            title.text = $"#{nodeId} Missing";
            ShowMessage("명령 타입을 찾을 수 없습니다(클래스 이름 변경·삭제). 이름을 바꿨다면 [MovedFrom] 을 지정하세요.");
            return;
        }

        title.text = $"#{nodeId} {ObjectNames.NicifyVariableName(value.GetType().Name)}";

        // Start 는 contextFlag(MoveNextImmediate·BlockBackspace)도 의미가 없으므로 필드를 표시하지 않는다.
        if (CommandGraph.IsStartContext((CommandContext)value))
        {
            ShowMessage("그래프 시작 노드입니다. 편집할 값이 없으며 추가·삭제할 수 없습니다.");
            return;
        }

        SerializedProperty iterator = context.Copy();
        SerializedProperty end = context.GetEndProperty();
        bool enterChildren = true;
        while (iterator.NextVisible(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
        {
            enterChildren = false;
            PropertyField field = new PropertyField(iterator.Copy());
            field.BindProperty(iterator.Copy());
            fields.Add(field);
        }

        if (fields.childCount == 0)
        {
            ShowMessage("편집할 값이 없습니다.");
        }
        else
        {
            message.style.display = DisplayStyle.None;
        }
    }

    private void Unbind()
    {
        boundNodeId = CommandGraph.NO_NODE;
        boundIndex = -1;
        boundReferenceId = long.MinValue;
        fields.Clear();
        descriptionField.Unbind();
        descriptionField.style.display = DisplayStyle.None;
        message.style.display = DisplayStyle.None;
        title.text = string.Empty;
    }

    private void ShowMessage(string text)
    {
        message.text = text;
        message.style.display = DisplayStyle.Flex;
    }
}
