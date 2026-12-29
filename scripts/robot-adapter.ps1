# Finds the robot's serial adapter. Dot-sourced, not run. Neither moves the robot nor opens its port.

# The serial number Dynamixel's NativeSerialPortCommunicationBus opens the robot's adapter by.
$RobotAdapterSerialNumber = 'FT2H2YMW'

# The COM port of Mayday's FTDI serial adapter, or nothing when the adapter is not present.
function Get-RobotAdapterPort {
    $adapter = Get-CimInstance Win32_PnPEntity | Where-Object { $_.DeviceID -like "FTDIBUS\*+$RobotAdapterSerialNumber*" } |
        Select-Object -First 1
    if ($adapter -and $adapter.Name -match '\((COM\d+)\)') { $Matches[1] }
}
