using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// <see cref="CommandVariableReference"/> 드로어. 편집용 그래프 안에서는 그래프 변수를 이름 드롭다운으로 고른다.
/// 선택하면 이름과 타입이 선언에서 복사되고, 인덱스는 -1 로 둔다(export 때 채워짐).
/// 그래프가 아닌 곳(예: export 된 데이터 에셋)에서는 이름·타입·인덱스를 읽기 전용으로 보여준다.
/// </summary>
[CustomPropertyDrawer(typeof(CommandVariableReference))]
public sealed class GraphVariableReferenceDrawer : PropertyDrawer
{
    public const string USS_CLASS = "variable-reference";
    public const string USS_BROKEN = USS_CLASS + "--broken";

    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        SerializedObject serializedObject = property.serializedObject;
        string propertyPath = property.propertyPath;
        CommandGraph graph = serializedObject.targetObject as CommandGraph;

        VisualElement row = ManagedReferenceTypeDrawer.CreateAlignedRow(preferredLabel, out VisualElement inputSlot);
        row.AddToClassList(USS_CLASS);

        if (graph == null)
        {
            Label readOnly = new Label(FormatReadOnly(property));
            inputSlot.Add(readOnly);
            row.TrackPropertyValue(property, changed => readOnly.text = FormatReadOnly(changed));
            return row;
        }

        Button button = new Button();
        inputSlot.Add(button);

        void UpdateText()
        {
            SerializedProperty current = FindProperty(serializedObject, propertyPath);
            if (current == null)
            {
                return;
            }

            string text = Describe(graph, current, out bool broken);
            button.text = text;
            row.EnableInClassList(USS_BROKEN, broken);
        }

        button.clicked += () =>
        {
            SerializedProperty current = FindProperty(serializedObject, propertyPath);
            string currentName = current != null ? current.FindPropertyRelative("name").stringValue : string.Empty;

            GenericMenu menu = new GenericMenu();
            IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
            if (variables.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("선언된 그래프 변수가 없습니다 (설정 패널에서 추가)"));
            }

            for (int i = 0; i < variables.Count; i++)
            {
                CommandGraphVariable variable = variables[i];
                menu.AddItem(new GUIContent($"{variable.Name} ({variable.Type})"), variable.Name == currentName, () =>
                {
                    SerializedProperty target = FindProperty(serializedObject, propertyPath);
                    if (target != null)
                    {
                        ApplyVariable(target, variable);
                    }
                });
            }
            menu.DropDown(button.worldBound);
        };

        UpdateText();
        // 변수 선언(이름·타입) 변경도 표시에 반영해야 하므로 그래프 전체 변경을 추적한다(표시 갱신만 하므로 가볍다).
        row.TrackSerializedObjectValue(serializedObject, _ => UpdateText());
        return row;
    }

    /// <summary>변수 선언으로 참조를 채운다(이름·타입 복사, 인덱스 -1). Undo 1단계.</summary>
    public static void ApplyVariable(SerializedProperty property, CommandGraphVariable variable)
    {
        Debug.Assert(property != null && variable != null);

        property.FindPropertyRelative("name").stringValue = variable.Name;
        property.FindPropertyRelative("type").enumValueIndex = (int)variable.Type;
        property.FindPropertyRelative("index").intValue = -1;
        property.serializedObject.ApplyModifiedProperties();
    }

    /// <summary>참조 표시 문자열. 이름이 비었거나 선언이 없거나 타입이 다르면 broken.</summary>
    public static string Describe(CommandGraph graph, SerializedProperty property, out bool broken)
    {
        string name = property.FindPropertyRelative("name").stringValue;
        CommandVariableType type = (CommandVariableType)property.FindPropertyRelative("type").enumValueIndex;

        if (string.IsNullOrEmpty(name))
        {
            broken = true;
            return "(선택 안 함)";
        }

        IReadOnlyList<CommandGraphVariable> variables = graph.Variables;
        for (int i = 0; i < variables.Count; i++)
        {
            if (variables[i].Name != name)
            {
                continue;
            }

            broken = variables[i].Type != type;
            return broken ? $"{name} (타입 불일치: {type} → {variables[i].Type})" : $"{name} ({type})";
        }

        broken = true;
        return $"{name} (깨진 참조)";
    }

    private static string FormatReadOnly(SerializedProperty property)
    {
        string name = property.FindPropertyRelative("name").stringValue;
        CommandVariableType type = (CommandVariableType)property.FindPropertyRelative("type").enumValueIndex;
        int index = property.FindPropertyRelative("index").intValue;
        return $"{name} ({type}, index {index})";
    }

    /// <summary>경로의 프로퍼티. 노드 삭제 등으로 경로가 사라졌으면 null(의도된 상태).</summary>
    private static SerializedProperty FindProperty(SerializedObject serializedObject, string propertyPath)
    {
        if (serializedObject.targetObject == null)
        {
            return null;
        }

        serializedObject.Update();
        return serializedObject.FindProperty(propertyPath);
    }
}
