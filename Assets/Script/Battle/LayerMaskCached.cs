using UnityEngine;

public static class LayerMaskCached
{
    public static int Player = LayerMask.NameToLayer("Player");
    public static int Enemy = LayerMask.NameToLayer("Enemy");
    public static int Obstacle = LayerMask.NameToLayer("Obstacle");
    public static int MoveBlockMask = (1 << Player) | (1 << Enemy) | (1 << Obstacle);
}

