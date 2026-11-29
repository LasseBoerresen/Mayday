using System.Runtime.InteropServices;
using static Dynamixel.LowLevelCommunicationBusNativeInterop;

namespace Dynamixel.Internal;

/// <summary>
/// <see cref="DynamixelPort"/> over the native Dynamixel SDK, for one port opened with protocol 2.0.
/// </summary>
internal class NativeDynamixelPort(PortNumber portNumber) : DynamixelPort
{
    const int ProtocolVersion = 2;
    readonly int _port = portNumber.Value;

    public int GroupSyncWrite(ushort startAddress, ushort dataLength) =>
        groupSyncWrite(_port, ProtocolVersion, startAddress, dataLength);

    public void GroupSyncWriteClearParam(int group) => groupSyncWriteClearParam(group);

    public bool GroupSyncWriteAddParam(int group, byte id, uint data, ushort dataLength) =>
        groupSyncWriteAddParam(group, id, data, dataLength);

    public void GroupSyncWriteTxPacket(int group) => groupSyncWriteTxPacket(group);

    public int GroupSyncRead(ushort startAddress, ushort dataLength) =>
        groupSyncRead(_port, ProtocolVersion, startAddress, dataLength);

    public void GroupSyncReadClearParam(int group) => groupSyncReadClearParam(group);

    public bool GroupSyncReadAddParam(int group, byte id) => groupSyncReadAddParam(group, id);

    public void GroupSyncReadTxRxPacket(int group) => groupSyncReadTxRxPacket(group);

    public bool GroupSyncReadIsAvailable(int group, byte id, ushort address, ushort dataLength) =>
        groupSyncReadIsAvailable(group, id, address, dataLength);

    public uint GroupSyncReadGetData(int group, byte id, ushort address, ushort dataLength) =>
        groupSyncReadGetData(group, id, address, dataLength);

    public void Write1ByteTxRx(byte id, ushort address, byte data) =>
        write1ByteTxRx(_port, ProtocolVersion, id, address, data);

    public void Write2ByteTxRx(byte id, ushort address, ushort data) =>
        write2ByteTxRx(_port, ProtocolVersion, id, address, data);

    public void Write4ByteTxRx(byte id, ushort address, uint data) =>
        write4ByteTxRx(_port, ProtocolVersion, id, address, data);

    public byte Read1ByteTxRx(byte id, ushort address) => read1ByteTxRx(_port, ProtocolVersion, id, address);

    public ushort Read2ByteTxRx(byte id, ushort address) => read2ByteTxRx(_port, ProtocolVersion, id, address);

    public uint Read4ByteTxRx(byte id, ushort address) => read4ByteTxRx(_port, ProtocolVersion, id, address);

    public void Reboot(byte id) => reboot(_port, ProtocolVersion, id);

    public void Ping(byte id) => ping(_port, ProtocolVersion, id);

    public int LastTxRxResult() => getLastTxRxResult(_port, ProtocolVersion);

    public byte LastRxPacketError() => getLastRxPacketError(_port, ProtocolVersion);

    public string DescribeTxRxResult(int result) =>
        Marshal.PtrToStringAnsi(getTxRxResult(ProtocolVersion, result)) ?? $"TxRx result {result}";

    public string DescribeRxPacketError(byte error) =>
        Marshal.PtrToStringAnsi(getRxPacketError(ProtocolVersion, error)) ?? $"Rx packet error {error}";

    public void Close() => closePort(_port);
}
