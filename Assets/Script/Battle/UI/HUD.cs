using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HUD : UIWindowBase
{
    private Player player;

    public override bool CanClose => false;

    public void RegisterPlayer(Player player)
    {
        this.player = player;
    }

    /// <summary>다른 창이 없을 때 뒤로 가기를 눌렀다.</summary>
    public override void OnBack()
    {
        // TODO: 일시정지 메뉴를 띄운다.
    }
}
