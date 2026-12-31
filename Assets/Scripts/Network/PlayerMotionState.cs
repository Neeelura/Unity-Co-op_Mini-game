using Unity.Netcode;
using UnityEngine;

public struct PlayerMotionState : INetworkSerializable
{
    public uint Sequence;
    public Vector2 Position;
    public bool FacingRight;
    public bool IsRespawning;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Sequence);
        serializer.SerializeValue(ref Position);
        serializer.SerializeValue(ref FacingRight);
        serializer.SerializeValue(ref IsRespawning);
    }
}
