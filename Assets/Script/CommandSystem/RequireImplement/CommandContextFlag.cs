using System;

[Flags]
public enum CommandContextFlag
{
    None = 0,
    BlockBackspace = 1,
    MoveNextImmediate = 1 << 1,
}
