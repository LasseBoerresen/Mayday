# The test projects of the solution, dot-sourced by gate.ps1 and quarantine-ratchet.ps1. Paths are relative to the
# repository root. scripts/Tests/TestProjects.Tests.ps1 fails when a *Tests.csproj in Mayday.sln is in neither list.

# Run by the gate, in this order.
$GatedTestProjects = @(
    'GenericTests/GenericTests.csproj'
    'RobotDomainTests/RobotDomainTests.csproj'
    'DynamixelTests/DynamixelTests.csproj'
    'Mayday/MaydayTests/MaydayTests.csproj'
    'TestSupportTests/TestSupportTests.csproj'
    'Ellie/EllieMainTests/EllieMainTests.csproj'
)

# Never run by the gate: a test project that the gate must not run at all, for example one whose tests would
# initialize physical devices without a Tier trait. Empty today.
$UngatedTestProjects = @()
