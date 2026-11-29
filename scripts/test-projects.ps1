# The test projects of the solution, dot-sourced by gate.ps1 and quarantine-ratchet.ps1. Paths are relative to the
# repository root. scripts/Tests/TestProjects.Tests.ps1 fails when a *Tests.csproj in Mayday.sln is in neither list.

# Run by the gate, in this order.
$GatedTestProjects = @(
    'GenericTests/GenericTests.csproj'
    'RobotDomainTests/RobotDomainTests.csproj'
    'DynamixelTests/DynamixelTests.csproj'
    'Mayday/MaydayTests/MaydayTests.csproj'
    'TestSupportTests/TestSupportTests.csproj'
)

# Never run by the gate: Ellie's tests can initialize physical devices (see Ellie/EllieMainTests/README.md).
$UngatedTestProjects = @(
    'Ellie/EllieMainTests/EllieMainTests.csproj'
)
