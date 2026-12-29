using FTD2XX_NET;
using LanguageExt;
using LanguageExt.Common;

namespace Dynamixel.Internal;

/// <summary>Turns the status codes of the FTDI adapter's library into errors.</summary>
internal static class FtdiStatus
{
    /// <summary>
    /// Succeeds when <paramref name="status"/> is <c>FT_OK</c>, otherwise fails with an error that names
    /// <paramref name="action"/>, the attempt that returned it, and the status.
    /// </summary>
    internal static Fin<Unit> Check(FTDI.FT_STATUS status, string action)
    {
        return status == FTDI.FT_STATUS.FT_OK
            ? Unit.Default
            : Error.New($"Failed to {action}, status: {status}");
    }
}
