using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static partial class GameTime
{
    public static float GameSpeed { get; private set; }

    public static void SetGameSpeed(float speed)
    {
        GameSpeed = speed;
    }
}
