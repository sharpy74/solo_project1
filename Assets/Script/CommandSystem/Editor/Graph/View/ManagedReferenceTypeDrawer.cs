using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// [SerializeReference, ManagedReferenceType] 필드의 타입 선택 드로어.
/// PropertyField 는 managed reference 의 타입 선택 UI 를 제공하지 않으므로 직접 만든다.
/// 타입 버튼(None + 필드 타입을 상속하는 구체 타입)과 현재 값의 하위 필드를 표시한다.
/// 타입이 바뀔 때(managedReferenceId 변화)만 하위 필드를 다시 만들어, 값 입력 중 포커스가 끊기지 않게 한다.
/// </summary>
[CustomPropertyDrawer(typeof(ManagedReferenceTypeAttribute))]
public sealed class ManagedReferenceTypeDrawer : PropertyDrawer
{
    public const string USS_CLASS = "managed-reference";
    public const string USS_CHILDREN = USS_CLASS + "__children";

    private static readonly Dictionary<Type, List<Type>> CANDIDATE_CACHE = new Dictionary<Type, List<Type>>(4);

    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        if (property.propertyType != SerializedPropertyType.ManagedReference)
        {
            return new HelpBox($"{property.displayName}: ManagedReferenceType 은 [SerializeReference] 필드에만 쓸 수 있습니다.", HelpBoxMessageType.Error);
        }

        Type baseType = GetElementType(fieldInfo.FieldType);
        SerializedObject serializedObject = property.serializedObject;
        string propertyPath = property.propertyPath;

        VisualElement root = new VisualElement();
        root.AddToClassList(USS_CLASS);

        VisualElement header = CreateAlignedRow(preferredLabel, out VisualElement inputSlot);
        Button typeButton = new Button();
        typeButton.AddToClassList(USS_CLASS + "__type");
        inputSlot.Add(typeButton);
        root.Add(header);

        VisualElement children = new VisualElement();
        children.AddToClassList(USS_CHILDREN);
        root.Add(children);

        long boundId = long.MinValue;

        void Rebuild(SerializedProperty current)
        {
            boundId = current.managedReferenceId;
            object value = current.managedReferenceValue;
            typeButton.text = GetDisplayName(value != null ? value.GetType() : null);

            children.Clear();
            if (value == null)
            {
                return;
            }

            SerializedProperty iterator = current.Copy();
            SerializedProperty end = current.GetEndProperty();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = false;
                PropertyField field = new PropertyField(iterator.Copy());
                field.BindProperty(iterator.Copy());
                children.Add(field);
            }
        }

        typeButton.clicked += () =>
        {
            GenericMenu menu = new GenericMenu();
            object currentValue = FindProperty(serializedObject, propertyPath)?.managedReferenceValue;
            Type currentType = currentValue != null ? currentValue.GetType() : null;

            menu.AddItem(new GUIContent("None"), currentType == null, () => SetType(serializedObject, propertyPath, null));
            List<Type> candidates = GetCandidateTypes(baseType);
            for (int i = 0; i < candidates.Count; i++)
            {
                Type type = candidates[i];
                menu.AddItem(new GUIContent(GetDisplayName(type)), type == currentType, () => SetType(serializedObject, propertyPath, type));
            }
            menu.DropDown(typeButton.worldBound);
        };

        Rebuild(property);

        // 하위 값 변경이 아니라 참조(타입) 교체·Undo 로 인스턴스가 바뀐 경우에만 다시 만든다.
        root.TrackPropertyValue(property, changed =>
        {
            SerializedProperty current = FindProperty(serializedObject, propertyPath);
            if (current != null && current.managedReferenceId != boundId)
            {
                Rebuild(current);
            }
        });

        return root;
    }

    /// <summary>필드 타입에 넣을 수 있는 구체 타입 목록(이름순). None 은 포함하지 않는다.</summary>
    public static List<Type> GetCandidateTypes(Type baseType)
    {
        Debug.Assert(baseType != null);
        if (CANDIDATE_CACHE.TryGetValue(baseType, out List<Type> cached))
        {
            return cached;
        }

        TypeCache.TypeCollection derived = TypeCache.GetTypesDerivedFrom(baseType);
        List<Type> result = new List<Type>(derived.Count + 1);
        if (IsCandidate(baseType))
        {
            result.Add(baseType);
        }
        foreach (Type type in derived)
        {
            if (IsCandidate(type))
            {
                result.Add(type);
            }
        }

        result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        CANDIDATE_CACHE.Add(baseType, result);
        return result;
    }

    /// <summary>타입을 바꾼다. null 이면 None. 같은 타입이면 값을 유지한다(Undo 1단계).</summary>
    public static void SetType(SerializedObject serializedObject, string propertyPath, Type type)
    {
        serializedObject.Update();
        SerializedProperty property = FindProperty(serializedObject, propertyPath);
        Debug.Assert(property != null, $"프로퍼티가 없습니다: {propertyPath}");

        object current = property.managedReferenceValue;
        if ((current == null && type == null) || (current != null && current.GetType() == type))
        {
            return;
        }

        property.managedReferenceValue = type != null ? Activator.CreateInstance(type) : null;
        serializedObject.ApplyModifiedProperties();
    }

    public static string GetDisplayName(Type type)
    {
        return type == null ? "None" : ObjectNames.NicifyVariableName(type.Name);
    }

    /// <summary>
    /// 라벨 정렬을 인스펙터 기본 필드와 맞춘 한 줄(라벨 + 입력 자리). 입력 요소는 inputSlot 에 넣는다.
    /// </summary>
    public static VisualElement CreateAlignedRow(string label, out VisualElement inputSlot)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList(BaseField<int>.ussClassName);
        row.AddToClassList(BaseField<int>.alignedFieldUssClassName);

        Label labelElement = new Label(label);
        labelElement.AddToClassList(BaseField<int>.labelUssClassName);
        row.Add(labelElement);

        inputSlot = new VisualElement();
        inputSlot.AddToClassList(BaseField<int>.inputUssClassName);
        row.Add(inputSlot);
        return row;
    }

    /// <summary>경로의 프로퍼티. 노드 삭제 등으로 경로가 사라졌으면 null(의도된 상태).</summary>
    private static SerializedProperty FindProperty(SerializedObject serializedObject, string propertyPath)
    {
        if (serializedObject.targetObject == null)
        {
            return null;
        }

        serializedObject.Update();
        SerializedProperty property = serializedObject.FindProperty(propertyPath);
        return property != null && property.propertyType == SerializedPropertyType.ManagedReference ? property : null;
    }

    private static bool IsCandidate(Type type)
    {
        return !type.IsAbstract
            && !type.IsGenericTypeDefinition
            && type.IsSerializable
            && !typeof(UnityEngine.Object).IsAssignableFrom(type)
            && type.GetConstructor(Type.EmptyTypes) != null;
    }

    private static Type GetElementType(Type fieldType)
    {
        if (fieldType.IsArray)
        {
            return fieldType.GetElementType();
        }
        if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>))
        {
            return fieldType.GetGenericArguments()[0];
        }
        return fieldType;
    }
}
