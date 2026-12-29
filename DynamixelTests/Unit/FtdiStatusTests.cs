using Dynamixel.Internal;
using FTD2XX_NET;
using Xunit;

namespace DynamixelTests.Unit;

public class FtdiStatusTests
{
    [Fact]
    public void GivenOk_WhenCheck_ThenSucceeds()
    {
        var actual = FtdiStatus.Check(FTDI.FT_STATUS.FT_OK, "open the adapter");

        Assert.True(actual.IsSucc);
    }

    [Fact]
    public void GivenDeviceNotFound_WhenCheck_ThenFailsNamingTheAttemptAndTheStatus()
    {
        var actual = FtdiStatus.Check(FTDI.FT_STATUS.FT_DEVICE_NOT_FOUND, "open the adapter");

        var message = actual.Match(Succ: _ => "succeeded", Fail: error => error.Message);
        Assert.Equal("Failed to open the adapter, status: FT_DEVICE_NOT_FOUND", message);
    }
}
