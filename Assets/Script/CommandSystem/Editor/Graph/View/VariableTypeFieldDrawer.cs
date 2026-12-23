using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// [VariableTypeField] 값 필드 드로어. 같은 객체의 변수 참조 타입이 지정 타입일 때만 필드를 보인다.
/// 같은 프로퍼티에 PropertyField 를 다시 만들면 이 드로어가 재귀 적용되므로 기본 필드를 직접 만든다.
/// </summary>
[CustomPropertyDrawer(typeof(VariableTypeFieldAttribute))]
public sealed class VariableTypeFieldDrawer : PropertyDrawer
{
    public const string USS_CLASS = "variable-type-field";

    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        VariableTypeFieldAttribute typeAttribute = (VariableTypeFieldAttribute)attribute;
        VisualElement field = CreateBaseField(property, preferredLabel);
        field.AddToClassList(USS_CLASS);

        SerializedProperty typeProperty = FindVariableTypeProperty(property, typeAttribute.VariableField);
        if (typeProperty == null)
        {
            // 기준 필드를 찾지 못하면 숨기지 않는다(잘못된 속성 지정은 경고로 알린다).
            Debug.LogWarning($"[VariableTypeField] '{typeAttribute.VariableField}.type' 을 찾을 수 없습니다: {property.propertyPath}");
            return field;
        }

        void UpdateVisibility(SerializedProperty current)
        {
            bool visible = (CommandVariableType)current.enumValueIndex == typeAttribute.Type;
            field.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        UpdateVisibility(typeProperty);
        field.TrackPropertyValue(typeProperty, UpdateVisibility);
        return field;
    }

    /// <summary>같은 객체 안의 "{variableField}.type" 프로퍼티. 경로의 마지막 구간만 바꿔 찾는다.</summary>
    public static SerializedProperty FindVariableTypeProperty(SerializedProperty property, string variableField)
    {
        string path = property.propertyPath;
        int lastDot = path.LastIndexOf('.');
        string siblingPath = (lastDot >= 0 ? path.Substring(0, lastDot + 1) : string.Empty) + variableField + ".type";
        return property.serializedObject.FindProperty(siblingPath);
    }

    private static VisualElement CreateBaseField(SerializedProperty property, string label)
    {
        switch (property.propertyType)
        {
            case SerializedPropertyType.Boolean:
            {
                Toggle toggle = new Toggle(label);
                toggle.AddToClassList(BaseField<bool>.alignedFieldUssClassName);
                toggle.BindProperty(property);
                return toggle;
            }
            case SerializedPropertyType.Integer:
            {
                IntegerField integerField = new IntegerField(label);
                integerField.AddToClassList(BaseField<int>.alignedFieldUssClassName);
                integerField.BindProperty(property);
                return integerField;
            }
            case SerializedPropertyType.Float:
            {
                FloatField floatField = new FloatField(label);
                floatField.AddToClassList(BaseField<float>.alignedFieldUssClassName);
                floatField.BindProperty(property);
                return floatField;
            }
        }

        return new HelpBox($"{property.displayName}: VariableTypeField 는 bool / int / float 필드에만 쓸 수 있습니다.", HelpBoxMessageType.Error);
    }
}
