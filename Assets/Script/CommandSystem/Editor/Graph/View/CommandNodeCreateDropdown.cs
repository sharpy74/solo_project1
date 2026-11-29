using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

/// <summary>
/// 노드 검색·생성 메뉴. <see cref="TypeCache"/> 로 CommandContext 의 구체 타입을 모아 흐름 / 데이터 / 명령으로 나눈다.
/// 수동 switch(구 CreateCommandContext)는 필요 없다. 새 명령 클래스를 추가하면 자동으로 나타난다.
/// </summary>
public sealed class CommandNodeCreateDropdown : AdvancedDropdown
{
    private sealed class TypeItem : AdvancedDropdownItem
    {
        public readonly Type type;

        public TypeItem(string name, Type type) : base(name)
        {
            this.type = type;
        }
    }

    private readonly struct Entry
    {
        public readonly Type type;
        public readonly string name;
        public readonly CommandNodeCategory category;

        public Entry(Type type, string name, CommandNodeCategory category)
        {
            this.type = type;
            this.name = name;
            this.category = category;
        }
    }

    private static List<Entry> cachedEntries;

    private readonly Action<Type> onSelected;

    public CommandNodeCreateDropdown(Action<Type> onSelected) : base(new AdvancedDropdownState())
    {
        Debug.Assert(onSelected != null);
        this.onSelected = onSelected;
        minimumSize = new Vector2(220.0f, 280.0f);
    }

    /// <summary>
    /// 창의 패널 좌표 위치에 메뉴를 연다.
    /// AdvancedDropdown.Show 는 현재 GUI 좌표를 화면 좌표로 바꾸는데, UI Toolkit 콜백·메뉴 콜백에서는 그 변환 기준이 보장되지 않는다.
    /// 그래서 원하는 화면 좌표를 직접 구한 뒤 현재 변환(GUI → 화면)의 역으로 넘긴다.
    /// </summary>
    public static void Show(EditorWindow window, Vector2 panelPosition, Action<Type> onSelected)
    {
        Debug.Assert(window != null);

        Vector2 screen = window.position.position + panelPosition;
        Vector2 guiOffset = GUIUtility.GUIToScreenPoint(Vector2.zero);
        new CommandNodeCreateDropdown(onSelected).Show(new Rect(screen - guiOffset, Vector2.zero));
    }

    /// <summary>생성 가능한 명령 타입 목록(검증·스모크용).</summary>
    public static IReadOnlyList<Type> GetCreatableTypes()
    {
        List<Entry> entries = GetEntries();
        List<Type> types = new List<Type>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            types.Add(entries[i].type);
        }
        return types;
    }

    protected override AdvancedDropdownItem BuildRoot()
    {
        AdvancedDropdownItem root = new AdvancedDropdownItem("노드 추가");
        AdvancedDropdownItem flow = new AdvancedDropdownItem("흐름");
        AdvancedDropdownItem data = new AdvancedDropdownItem("데이터");
        AdvancedDropdownItem command = new AdvancedDropdownItem("명령");
        root.AddChild(flow);
        root.AddChild(data);
        root.AddChild(command);

        List<Entry> entries = GetEntries();
        int loopCount = entries.Count;
        for (int i = 0; i < loopCount; i++)
        {
            Entry entry = entries[i];
            AdvancedDropdownItem group = entry.category == CommandNodeCategory.Flow ? flow
                : entry.category == CommandNodeCategory.Data ? data
                : command;
            group.AddChild(new TypeItem(entry.name, entry.type));
        }

        return root;
    }

    protected override void ItemSelected(AdvancedDropdownItem item)
    {
        if (item is TypeItem typeItem)
        {
            onSelected(typeItem.type);
        }
    }

    /// <summary>타입 목록은 도메인 단위로 고정이므로 한 번만 만든다(도메인 리로드 시 초기화).</summary>
    private static List<Entry> GetEntries()
    {
        if (cachedEntries != null)
        {
            return cachedEntries;
        }

        TypeCache.TypeCollection types = TypeCache.GetTypesDerivedFrom<CommandContext>();
        cachedEntries = new List<Entry>(types.Count);
        foreach (Type type in types)
        {
            if (type.IsAbstract || type.IsGenericTypeDefinition || type.GetConstructor(Type.EmptyTypes) == null)
            {
                continue;
            }

            // 분류는 CommandContextType 으로 정하므로 인스턴스를 하나 만들어 읽는다(에디터에서 1회).
            CommandContext sample = (CommandContext)Activator.CreateInstance(type);

            // Start 는 그래프 생성 시에만 만들어지므로 메뉴에 넣지 않는다.
            if (CommandGraph.IsStartContext(sample))
            {
                continue;
            }

            cachedEntries.Add(new Entry(type, ObjectNames.NicifyVariableName(type.Name), CommandNodeView.GetCategory(sample.CommandContextType)));
        }

        cachedEntries.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return cachedEntries;
    }
}
