using UnityEngine.UIElements;

public enum CommandPortDirection
{
    Input,
    Output,
}

/// <summary>
/// 노드의 흐름 포트 하나. 연결선은 <see cref="Connector"/> 의 중심에서 그린다.
/// 입력 포트는 노드당 1개이며 포트 인덱스는 출력 포트에서만 의미가 있다.
/// </summary>
public sealed class CommandPortView : VisualElement
{
    public const string USS_CLASS = "command-port";
    public const string USS_INPUT = USS_CLASS + "--input";
    public const string USS_OUTPUT = USS_CLASS + "--output";
    public const string USS_CONNECTED = USS_CLASS + "--connected";
    public const string USS_CONNECTOR = USS_CLASS + "__connector";
    public const string USS_LABEL = USS_CLASS + "__label";

    public CommandNodeView Node { get; }
    public CommandPortDirection Direction { get; }
    public int PortIndex { get; }
    public VisualElement Connector { get; }

    public CommandPortView(CommandNodeView node, CommandPortDirection direction, int portIndex, string portName)
    {
        Node = node;
        Direction = direction;
        PortIndex = portIndex;

        AddToClassList(USS_CLASS);
        AddToClassList(direction == CommandPortDirection.Input ? USS_INPUT : USS_OUTPUT);

        Connector = new VisualElement();
        Connector.AddToClassList(USS_CONNECTOR);

        Label label = new Label(portName);
        label.AddToClassList(USS_LABEL);

        // 입력은 [점][이름], 출력은 [이름][점] 순서로 배치해 점이 노드 가장자리에 오게 한다.
        if (direction == CommandPortDirection.Input)
        {
            Add(Connector);
            Add(label);
        }
        else
        {
            Add(label);
            Add(Connector);
        }
    }

    public void SetConnected(bool connected)
    {
        EnableInClassList(USS_CONNECTED, connected);
    }
}
