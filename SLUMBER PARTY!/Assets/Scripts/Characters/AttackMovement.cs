using UnityEngine;

[System.Serializable]
public class AttackMovement
{
    public int startFrame;
    public int duration;

    public Vector2 velocity;

    public bool relativeToFacing = true;
}
