using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 그래프 설정 패널: identifier, 진행 정책, resetFlag, 진입 노드, 시작 조건, 그래프 변수, export 설정.
/// SerializedObject 바인딩으로 편집하므로 값 변경은 Undo 에 자동 기록된다.
/// 시작 조건(SerializeReference)의 타입 선택은 4단계 타입 선택 드로어에서 지원한다(현재는 표시만).
/// </summary>
public sealed class CommandGraphSettingsPanel : VisualElement
{
    public const string USS_CLASS = "command-settings";
    public const string USS_SECTION = USS_CLASS + "__section";
    public const string USS_SECTION_TITLE = USS_CLASS + "__section-title";

    private readonly Label beginConditionLabel;
    private SerializedObject serializedObject;

    public CommandGraphSettingsPanel()
    {
        AddToClassList(USS_CLASS);

        VisualElement basic = AddSection("그래프");
        basic.Add(CreateField("identifier", "식별자", "런타임에서 그래프를 찾는 키. 데이터 identifier 중복은 로드·빌드 전 검사에서 검출한다."));
        basic.Add(CreateField("entryNodeId", "진입 노드 ID", "흐름이 시작되는 노드 ID. 0 은 없음."));

        VisualElement progress = AddSection("진행");
        progress.Add(CreateField("progressPolicy", "진행 정책", "AlwaysFromStart: 항상 처음부터 / ResumeFromSavePoint: 마지막 SavePoint 부터 재개"));
        progress.Add(CreateField("resetFlag", "Reset Flag", "씬 종료 시 진행 처리 방식(현재 None 만 있음)."));

        VisualElement begin = AddSection("시작 조건");
        beginConditionLabel = new Label();
        begin.Add(beginConditionLabel);
        begin.Add(CreateField("beginCondition", "조건 값", "타입 선택은 4단계에서 지원한다."));

        VisualElement variables = AddSection("그래프 변수");
        variables.Add(CreateField("variables", "변수 목록", "export 시 같은 타입끼리의 선언 순서가 런타임 인덱스가 된다."));

        VisualElement export = AddSection("Export");
        export.Add(CreateField("autoExportOnSave", "저장 시 자동 export", "그래프 저장 시 데이터 에셋을 자동으로 갱신한다."));
        export.Add(CreateField("excludeFromBuildCheck", "빌드 검사 제외", "샘플·작업 중 그래프용. 빌드 전 검사와 일괄 Export 에서 제외한다."));

        PropertyField target = CreateField("exportTarget", "데이터 에셋", "export 결과 데이터. Export 가 자동으로 지정한다.");
        target.SetEnabled(false);
        export.Add(target);
    }

    public void BindGraph(CommandGraph graph)
    {
        Debug.Assert(graph != null);

        UnbindGraph();
        serializedObject = new SerializedObject(graph);
        this.Bind(serializedObject);

        SerializedProperty beginCondition = serializedObject.FindProperty("beginCondition");
        Debug.Assert(beginCondition != null);
        UpdateBeginConditionLabel(beginCondition);
        this.TrackPropertyValue(beginCondition, UpdateBeginConditionLabel);
    }

    public void UnbindGraph()
    {
        if (serializedObject == null)
        {
            return;
        }

        BindingExtensions.Unbind(this);
        serializedObject.Dispose();
        serializedObject = null;
    }

    private void UpdateBeginConditionLabel(SerializedProperty property)
    {
        object value = property.managedReferenceValue;
        beginConditionLabel.text = value == null
            ? "없음 (항상 시작 가능)"
            : ObjectNames.NicifyVariableName(value.GetType().Name);
    }

    private VisualElement AddSection(string title)
    {
        VisualElement section = new VisualElement();
        section.AddToClassList(USS_SECTION);

        Label label = new Label(title);
        label.AddToClassList(USS_SECTION_TITLE);
        section.Add(label);

        Add(section);
        return section;
    }

    private static PropertyField CreateField(string bindingPath, string label, string tooltip)
    {
        PropertyField field = new PropertyField { bindingPath = bindingPath, label = label, tooltip = tooltip };
        return field;
    }
}

/// <summary>그래프 변수 선언 드로어. 타입에 맞는 초기값 필드만 보여준다.</summary>
[CustomPropertyDrawer(typeof(CommandGraphVariable))]
public sealed class CommandGraphVariableDrawer : PropertyDrawer
{
    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        VisualElement root = new VisualElement();
        root.AddToClassList("command-variable");

        SerializedProperty type = property.FindPropertyRelative("type");
        Debug.Assert(type != null);

        PropertyField nameField = new PropertyField(property.FindPropertyRelative("name"), "이름");
        PropertyField typeField = new PropertyField(type, "타입");
        PropertyField boolField = new PropertyField(property.FindPropertyRelative("boolValue"), "초기값");
        PropertyField intField = new PropertyField(property.FindPropertyRelative("intValue"), "초기값");
        PropertyField floatField = new PropertyField(property.FindPropertyRelative("floatValue"), "초기값");

        root.Add(nameField);
        root.Add(typeField);
        root.Add(boolField);
        root.Add(intField);
        root.Add(floatField);

        void UpdateVisibility(SerializedProperty typeProperty)
        {
            CommandVariableType current = (CommandVariableType)typeProperty.enumValueIndex;
            boolField.style.display = current == CommandVariableType.Bool ? DisplayStyle.Flex : DisplayStyle.None;
            intField.style.display = current == CommandVariableType.Int ? DisplayStyle.Flex : DisplayStyle.None;
            floatField.style.display = current == CommandVariableType.Float ? DisplayStyle.Flex : DisplayStyle.None;
        }

        UpdateVisibility(type);
        root.TrackPropertyValue(type, UpdateVisibility);
        return root;
    }
}
