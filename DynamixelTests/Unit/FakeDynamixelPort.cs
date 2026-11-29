using Dynamixel.Internal;

namespace DynamixelTests.Unit;

/// <summary>
/// A <see cref="DynamixelPort"/> without hardware: every actuator answers, except those in <see cref="SilentIds"/>,
/// whose transfers time out as the SDK reports it. Records the last transfer's result like the SDK does.
/// </summary>
sealed class FakeDynamixelPort : DynamixelPort
{
    public const int CommunicationSuccess = 0;

    // COMM_RX_TIMEOUT in the Dynamixel SDK: no status packet arrived.
    public const int RxTimeout = -3001;

    readonly List<byte> _groupReadIds = [];
    int _lastTxRxResult = CommunicationSuccess;
    byte _lastRxPacketError;

    public ISet<byte> SilentIds { get; } = new System.Collections.Generic.HashSet<byte>();

    /// <summary>The error byte in the status packet of every actuator that answers.</summary>
    public byte RxPacketErrorOfAnswers { get; set; }

    public int GroupSyncWrite(ushort startAddress, ushort dataLength) => 1;
    public void GroupSyncWriteClearParam(int group) { }
    public bool GroupSyncWriteAddParam(int group, byte id, uint data, ushort dataLength) => true;

    // A sync write gets no status packet, so the SDK reports success once the packet is sent.
    public void GroupSyncWriteTxPacket(int group) => RecordAnswer();

    public int GroupSyncRead(ushort startAddress, ushort dataLength) => 2;
    public void GroupSyncReadClearParam(int group) => _groupReadIds.Clear();

    public bool GroupSyncReadAddParam(int group, byte id)
    {
        _groupReadIds.Add(id);
        return true;
    }

    public void GroupSyncReadTxRxPacket(int group)
    {
        if (_groupReadIds.Any(SilentIds.Contains))
            RecordTimeout();
        else
            RecordAnswer();
    }

    public bool GroupSyncReadIsAvailable(int group, byte id, ushort address, ushort dataLength) =>
        _groupReadIds.Contains(id) && !SilentIds.Contains(id);

    public uint GroupSyncReadGetData(int group, byte id, ushort address, ushort dataLength) => 0;

    public void Write1ByteTxRx(byte id, ushort address, byte data) => Transfer(id);
    public void Write2ByteTxRx(byte id, ushort address, ushort data) => Transfer(id);
    public void Write4ByteTxRx(byte id, ushort address, uint data) => Transfer(id);

    public byte Read1ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return 0;
    }

    public ushort Read2ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return 0;
    }

    public uint Read4ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return 0;
    }

    public void Reboot(byte id) => Transfer(id);
    public void Ping(byte id) => Transfer(id);

    public int LastTxRxResult() => _lastTxRxResult;
    public byte LastRxPacketError() => _lastRxPacketError;
    public string DescribeTxRxResult(int result) => $"TxRx result {result}";
    public string DescribeRxPacketError(byte error) => $"Rx packet error {error}";
    public void Close() { }

    void Transfer(byte id)
    {
        if (SilentIds.Contains(id))
            RecordTimeout();
        else
            RecordAnswer();
    }

    void RecordAnswer()
    {
        _lastTxRxResult = CommunicationSuccess;
        _lastRxPacketError = RxPacketErrorOfAnswers;
    }

    void RecordTimeout()
    {
        _lastTxRxResult = RxTimeout;
        _lastRxPacketError = 0;
    }
}
