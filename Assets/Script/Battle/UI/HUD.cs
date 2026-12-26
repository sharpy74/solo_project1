using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HUD : UIWindowBase
{
    private Player player;

    public void RegisterPlayer(Player player)
    {
        this.player = player;
    }
}
