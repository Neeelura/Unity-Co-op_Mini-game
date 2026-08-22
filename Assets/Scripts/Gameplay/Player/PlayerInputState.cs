using Unity.Netcode;

/// <summary>
/// 表示玩家当前的水平移动和一次性跳跃输入
/// </summary>
public struct PlayerInputState : INetworkSerializable
{
    public uint InputSequence;
    public uint ClientTick;
    public float MoveAxis;
    public bool JumpPressed;
    public bool JumpReleased;
    public bool JumpHeld;


    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref InputSequence);
        serializer.SerializeValue(ref ClientTick);
        serializer.SerializeValue(ref MoveAxis);
        serializer.SerializeValue(ref JumpPressed);
        serializer.SerializeValue(ref JumpReleased);
        serializer.SerializeValue(ref JumpHeld);

    }
}
