using System.Collections.Concurrent;
using Dynamixel;
using Dynamixel.Internal;

namespace DynamixelTests.Unit;

/// <summary>
/// A <see cref="DynamixelPort"/> without hardware: every actuator answers, except those passed to
/// <see cref="Silence"/>, whose transfers time out as the SDK reports it. Records the last transfer's result like the
/// SDK does. Like the SDK, a group read in which any actuator timed out makes no actuator's data available. Reads
/// return the value set with <see cref="SetValue"/>, or 0.
/// <para>
/// A single transfer reads its status packet as the SDK does: it takes the next status packet from the actuator as
/// the answer, and a read copies as many bytes as the register has from behind the packet's error byte, whether or
/// not the packet holds that many. <see cref="AnswerLate"/> makes one answer arrive after its read has timed out, so
/// the next transfer with that actuator takes it for its own answer.
/// </para>
/// </summary>
/// <remarks>
/// The bus serializes its calls, but a test may silence an actuator while a periodic loop uses the bus, so
/// <see cref="Silence"/> and the count of sent group writes are safe from any thread.
/// </remarks>
sealed class FakeDynamixelPort : DynamixelPort
{
    public const int CommunicationSuccess = 0;

    // COMM_RX_TIMEOUT in the Dynamixel SDK: no status packet arrived.
    public const int RxTimeout = -3001;

    readonly List<byte> _groupReadIds = [];
    bool _lastGroupReadSucceeded;
    int _lastTxRxResult = CommunicationSuccess;
    byte _lastRxPacketError;

    // The SDK's receive buffer. It is never cleared, so behind a status packet lie the bytes of longer, earlier ones.
    readonly byte[] _rxPacket = new byte[32];

    // Per actuator, the status packet it has sent that no transfer has read yet.
    readonly Dictionary<byte, byte[]> _unreadStatusPacketById = [];
    readonly HashSet<(byte Id, ushort Address)> _lateAnswers = [];

    readonly ConcurrentDictionary<byte, byte> _silentIds = new();
    readonly ConcurrentDictionary<(byte Id, ushort Address), uint> _values = new();
    int _groupWritesSent;

    /// <summary>From now on, transfers with the actuator <paramref name="id"/> time out.</summary>
    public void Silence(byte id) => _silentIds.TryAdd(id, id);

    /// <summary>From now on, reads of <paramref name="cr"/> from the actuator <paramref name="id"/> return <paramref name="value"/>.</summary>
    public void SetValue(byte id, ControlRegister cr, uint value) => _values[(id, cr.Address)] = value;

    /// <summary>
    /// The answer to the next single read of <paramref name="cr"/> from the actuator <paramref name="id"/> arrives
    /// too late: that read times out, and from then on every single transfer with the actuator reads the status
    /// packet of the transfer before it.
    /// </summary>
    public void AnswerLate(byte id, ControlRegister cr) => _lateAnswers.Add((id, cr.Address));

    /// <summary>How many group writes have been sent.</summary>
    public int GroupWritesSent => Volatile.Read(ref _groupWritesSent);

    /// <summary>How many group reads have been sent.</summary>
    public int GroupReadsSent { get; private set; }

    /// <summary>The error byte in the status packet of every actuator that answers.</summary>
    public byte RxPacketErrorOfAnswers { get; set; }

    public int GroupSyncWrite(ushort startAddress, ushort dataLength) => 1;
    public void GroupSyncWriteClearParam(int group) { }
    public bool GroupSyncWriteAddParam(int group, byte id, uint data, ushort dataLength) => true;

    // A sync write gets no status packet, so the SDK reports success once the packet is sent.
    public void GroupSyncWriteTxPacket(int group)
    {
        Interlocked.Increment(ref _groupWritesSent);
        RecordAnswer();
    }

    public int GroupSyncRead(ushort startAddress, ushort dataLength) => 2;
    public void GroupSyncReadClearParam(int group) => _groupReadIds.Clear();

    public bool GroupSyncReadAddParam(int group, byte id)
    {
        _groupReadIds.Add(id);
        return true;
    }

    // The SDK's groupSyncReadRxPacket stops at the first actuator whose status packet does not arrive, and marks the
    // whole group's result as failed; groupSyncReadIsAvailable then returns false for every ID.
    public void GroupSyncReadTxRxPacket(int group)
    {
        GroupReadsSent++;
        _lastGroupReadSucceeded = !_groupReadIds.Any(IsSilent);
        if (_lastGroupReadSucceeded)
            RecordAnswer();
        else
            RecordTimeout();
    }

    public bool GroupSyncReadIsAvailable(int group, byte id, ushort address, ushort dataLength) =>
        _lastGroupReadSucceeded && _groupReadIds.Contains(id);

    public uint GroupSyncReadGetData(int group, byte id, ushort address, ushort dataLength) => ValueOf(id, address);

    public void Write1ByteTxRx(byte id, ushort address, byte data) => Transfer(id, []);
    public void Write2ByteTxRx(byte id, ushort address, ushort data) => Transfer(id, []);
    public void Write4ByteTxRx(byte id, ushort address, uint data) => Transfer(id, []);

    public byte Read1ByteTxRx(byte id, ushort address) => (byte)Read(id, address, 1);
    public ushort Read2ByteTxRx(byte id, ushort address) => (ushort)Read(id, address, 2);
    public uint Read4ByteTxRx(byte id, ushort address) => Read(id, address, 4);

    public void Reboot(byte id) => Transfer(id, []);

    // A ping's status packet holds the model number and the firmware version.
    public void Ping(byte id) => Transfer(id, [0x24, 0x04, 0x2D]);

    public int LastTxRxResult() => _lastTxRxResult;
    public byte LastRxPacketError() => _lastRxPacketError;
    public string DescribeTxRxResult(int result) => $"TxRx result {result}";
    public string DescribeRxPacketError(byte error) => $"Rx packet error {error}";
    public void Close() { }

    // The SDK's read<N>ByteTxRx: 0 when the transfer failed, else the register's size in bytes from behind the error
    // byte of the status packet it read, little-endian. It does not check that the packet holds that many bytes.
    uint Read(byte id, ushort address, int sizeInBytes)
    {
        var value = BitConverter.GetBytes(ValueOf(id, address))[..sizeInBytes];
        var isLate = _lateAnswers.Remove((id, address));
        if (!Transfer(id, value, isLate))
            return 0;

        var dataRead = new byte[4];
        Array.Copy(_rxPacket, StatusPacketHeaderLength, dataRead, 0, sizeInBytes);
        return BitConverter.ToUInt32(dataRead);
    }

    // One instruction to an actuator and the read of its status packet. Returns whether a status packet was read.
    bool Transfer(byte id, byte[] parameters, bool answerIsLate = false)
    {
        if (IsSilent(id))
        {
            RecordTimeout();
            return false;
        }

        var answer = StatusPacket(id, parameters);
        if (answerIsLate)
        {
            _unreadStatusPacketById[id] = answer;
            RecordTimeout();
            return false;
        }

        // The SDK takes the first status packet with the actuator's ID. When an earlier one is still unread, that is
        // the one it gets, and this transfer's own answer is left for the next transfer.
        var read = answer;
        if (_unreadStatusPacketById.Remove(id, out var unread))
        {
            read = unread;
            _unreadStatusPacketById[id] = answer;
        }

        read.CopyTo(_rxPacket, 0);
        RecordAnswer();
        return true;
    }

    // Header (FF FF FD), reserved, ID, length (2), instruction 0x55 (status) and error byte.
    const int StatusPacketHeaderLength = 9;

    // A protocol 2.0 status packet: header, parameters, CRC-16.
    byte[] StatusPacket(byte id, byte[] parameters)
    {
        var length = parameters.Length + 4;
        byte[] withoutCrc =
        [
            0xFF, 0xFF, 0xFD, 0x00, id, (byte)length, (byte)(length >> 8), 0x55, RxPacketErrorOfAnswers, ..parameters,
        ];
        var crc = Crc16(withoutCrc);

        return [..withoutCrc, (byte)crc, (byte)(crc >> 8)];
    }

    // The protocol's CRC-16: polynomial 0x8005, initial value 0, most significant bit first.
    static ushort Crc16(byte[] bytes)
    {
        ushort crc = 0;
        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x8005 : crc << 1);
        }

        return crc;
    }

    bool IsSilent(byte id) => _silentIds.ContainsKey(id);

    // A silent actuator sends nothing, so the SDK hands back 0.
    uint ValueOf(byte id, ushort address) => IsSilent(id) ? 0 : _values.GetValueOrDefault((id, address));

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
