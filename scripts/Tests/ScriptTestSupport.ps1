# Dot-sourced by the script tests: runs a script in the test's own session, and copies a fixture built once.
#
# Under Windows PowerShell 5.1 starting powershell costs about half a second and every git command tens of
# milliseconds, which dominated the script tests. A script that ends with `exit` ends only itself when invoked with
# `&`, so it can run in-session; what it changes in the session (location, environment variables) is undone
# afterwards, so no test sees another's state. Each script keeps one or two tests in a real process, for what only a
# process shows: standard input, the exit code of a process, $PSScriptRoot in parameter defaults.

# Runs the script at Path with Arguments (a hashtable splatted by name, or an array splatted by position) as
# `powershell -File` would, and returns its ExitCode and Output: every line it wrote, on any stream, as text. A
# terminating error ends it with exit code 1 and its message in the output, as in a process. The location and every
# environment variable are restored afterwards.
function Invoke-InSession([string] $Path, $Arguments = @{}) {
    $environment = @{}
    Get-ChildItem Env: | ForEach-Object { $environment[$_.Name] = $_.Value }
    $lines = [System.Collections.Generic.List[string]]::new()
    # The scripts set the Stop preference in their own scope; the caller's (the gate runs Pester under Stop) must not
    # turn the native stderr they redirect into a terminating error here.
    $ErrorActionPreference = 'Continue'
    Push-Location
    try {
        $global:LASTEXITCODE = 0
        & $Path @Arguments *>&1 | ForEach-Object { $lines.Add("$_") }
        $exitCode = $global:LASTEXITCODE
    }
    catch {
        $lines.Add("$_")
        $exitCode = 1
    }
    finally {
        Pop-Location
        Get-ChildItem Env: | Where-Object { -not $environment.ContainsKey($_.Name) } |
            ForEach-Object { Remove-Item -LiteralPath "Env:$($_.Name)" }
        foreach ($name in $environment.Keys) {
            if ([Environment]::GetEnvironmentVariable($name) -cne $environment[$name]) {
                Set-Item -LiteralPath "Env:$name" -Value $environment[$name]
            }
        }
    }
    [pscustomobject]@{ ExitCode = $exitCode; Output = ($lines -join [Environment]::NewLine) + [Environment]::NewLine }
}

# Copies the directory Source, a fixture such as a scratch git repository built once in BeforeAll, to the new
# directory Destination, with every file and folder in it, and returns Destination.
function Copy-Fixture([string] $Source, [string] $Destination) {
    # .NET rather than Copy-Item, which is several times slower for the many small files of a .git folder.
    $Source = (Resolve-Path -LiteralPath $Source).ProviderPath.TrimEnd('\')
    [void][IO.Directory]::CreateDirectory($Destination)
    foreach ($folder in [IO.Directory]::GetDirectories($Source, '*', 'AllDirectories')) {
        [void][IO.Directory]::CreateDirectory($Destination + $folder.Substring($Source.Length))
    }
    foreach ($file in [IO.Directory]::GetFiles($Source, '*', 'AllDirectories')) {
        [IO.File]::Copy($file, $Destination + $file.Substring($Source.Length))
    }
    $Destination
}
