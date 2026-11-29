using UnityEditor;

/// <summary>
/// 구 CommandContextContainer 인스펙터. 이 에셋은 CommandGraph / CommandGraphData 로 대체되어 안내만 표시한다.
/// 클래스와 에셋은 6단계에서 삭제한다(설계 문서 10장).
/// </summary>
[CustomEditor(typeof(CommandContextContainer))]
public sealed class CommandContextContainerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        this.DrawScriptHeader();
        EditorGUILayout.HelpBox(
            "CommandContextContainer 는 더 이상 사용하지 않습니다.\n" +
            "편집은 CommandGraph 에셋(Create > Command Context > Command Graph)을 만들어 그래프 창에서 하고, " +
            "런타임은 export 된 CommandGraphData 를 사용합니다.\n" +
            "이 클래스와 에셋은 이후 단계(6단계)에서 삭제됩니다.",
            MessageType.Info);
    }
}
