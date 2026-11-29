namespace Dynamixel.Internal;

/// <summary>
/// The Dynamixel SDK operations <see cref="NativeSerialPortCommunicationBus"/> performs on one open port, with the
/// port and protocol version bound. It lets the bus's checks of communication results run without hardware.
/// </summary>
/// <remarks>
/// Each member mirrors the SDK function of the same name. The SDK keeps the result of the last transfer per port, so
/// <see cref="LastTxRxResult"/> and <see cref="LastRxPacketError"/> describe the transfer made just before them.
/// Not thread-safe: the caller serializes every call on a port.
/// </remarks>
internal interface DynamixelPort
{
    int GroupSyncWrite(ushort startAddress, ushort dataLength);
    void GroupSyncWriteClearParam(int group);
    bool GroupSyncWriteAddParam(int group, byte id, uint data, ushort dataLength);
    void GroupSyncWriteTxPacket(int group);

    int GroupSyncRead(ushort startAddress, ushort dataLength);
    void GroupSyncReadClearParam(int group);
    bool GroupSyncReadAddParam(int group, byte id);
    void GroupSyncReadTxRxPacket(int group);
    bool GroupSyncReadIsAvailable(int group, byte id, ushort address, ushort dataLength);
    uint GroupSyncReadGetData(int group, byte id, ushort address, ushort dataLength);

    void Write1ByteTxRx(byte id, ushort address, byte data);
    void Write2ByteTxRx(byte id, ushort address, ushort data);
    void Write4ByteTxRx(byte id, ushort address, uint data);
    byte Read1ByteTxRx(byte id, ushort address);
    ushort Read2ByteTxRx(byte id, ushort address);
    uint Read4ByteTxRx(byte id, ushort address);

    void Reboot(byte id);
    void Ping(byte id);

    /// <summary>The SDK's communication result code of the last transfer; 0 is success.</summary>
    int LastTxRxResult();

    /// <summary>The error byte of the last status packet received; 0 is no error.</summary>
    byte LastRxPacketError();

    string DescribeTxRxResult(int result);
    string DescribeRxPacketError(byte error);

    void Close();
}
