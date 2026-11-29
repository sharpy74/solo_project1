using System;
using UnityEngine;

/// <summary>
/// [SerializeReference] 필드에 에디터 타입 선택 드롭다운(ManagedReferenceTypeDrawer)을 붙이는 표식.
/// 필드 타입(리스트·배열이면 요소 타입)을 상속하는 구체 타입과 None 중에서 고른다.
/// 런타임 동작에는 영향이 없다.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ManagedReferenceTypeAttribute : PropertyAttribute
{
}
