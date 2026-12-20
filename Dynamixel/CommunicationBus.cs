namespace Dynamixel;

/// <summary>
/// Allows basic communication with dynamixels such as write, read, reboot etc.  
/// </summary>
/// <remarks>
/// Can target a single or multiple dynamixels at a time for efficiency. 
/// </remarks>
public interface CommunicationBus : IDisposable
{
    public void Write(IReadOnlyDictionary<Id, uint> valuesById, ControlRegister cr);
    /// <summary>
    /// Reads <paramref name="cr"/> from every actuator in <paramref name="ids"/> in one transfer.
    /// </summary>
    /// <returns>
    /// The value of each actuator that answered, by ID. An actuator that did not answer is left out, so the result can
    /// hold fewer IDs than were asked for.
    /// </returns>
    public IReadOnlyDictionary<Id, uint> Read(IEnumerable<Id> ids, ControlRegister cr);
    public void Write(Id id, ControlRegister cr, uint value);
    /// <summary>
    /// Reads <paramref name="cr"/> from the actuator with <paramref name="id"/>.
    /// </summary>
    /// <returns>
    /// The register's value, or <c>null</c> when the actuator did not answer. An answer that reports an actuator
    /// error, such as a hardware alert, still counts as answered.
    /// </returns>
    public uint? Read(Id id, ControlRegister cr);
    public void Reboot(Id id);
    /// <summary>
    /// Sends a ping to the actuator with <paramref name="id"/>.
    /// </summary>
    /// <returns>
    /// Whether the actuator answered. An answer that reports an actuator error, such as a hardware alert, still counts
    /// as answered.
    /// </returns>
    public bool Ping(Id id);
}
