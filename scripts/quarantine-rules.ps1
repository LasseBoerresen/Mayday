# The rules of the quarantine ratchet (quarantine-ratchet.ps1), dot-sourced. These functions are pure: they take the
# lines of C# files as data, read no files and run no tools; the ratchet reads the files from git and passes them in.

# Brackets that are not inside a string literal, so a reason may contain any text.
function Get-BracketDepthChange([string] $Line) {
    $code = $Line -replace '"(?:[^"\\]|\\.)*"', '""'
    ([regex]::Matches($code, '\[')).Count - ([regex]::Matches($code, '\]')).Count
}

# Splits text that starts with attributes into the attributes and any code after them on the same line, such as
# "[Fact, Quarantine("x")] void M()". Brackets inside string literals do not count.
function Split-Attributes([string] $Text) {
    $depth = 0
    $inString = $false
    for ($i = 0; $i -lt $Text.Length; $i++) {
        $c = $Text[$i]
        if ($inString) {
            if ($c -eq '\') { $i++ } elseif ($c -eq '"') { $inString = $false }
            continue
        }
        if ($c -eq '"') { $inString = $true }
        elseif ($c -eq '[') { $depth++ }
        elseif ($c -eq ']') {
            $depth--
            $rest = $Text.Substring($i + 1).Trim()
            if ($depth -eq 0 -and $rest -and -not $rest.StartsWith('[') -and -not $rest.StartsWith('//')) {
                return $Text.Substring(0, $i + 1), $rest
            }
        }
    }
    $Text, ''
}

# The tests a C# file declares and the marks on them: each attribute block before a declaration belongs to it.
function Read-TestFile([string[]] $Lines) {
    $keywords = 'return|await|new|throw|else|if|while|for|foreach|using|yield|case|var|nameof|typeof|lock|switch|catch'
    $methodPattern = "^\s*(?:(?:public|private|protected|internal|static|async|override|virtual|sealed|unsafe)\s+)*(?!(?:$keywords)\b)[\w<>\[\],.?]+\s+(\w+)\s*(?:<[^>]*>)?\s*\("
    $classPattern = '\b(?:class|record|struct)\s+(\w+)'
    $namespacePattern = '^\uFEFF?namespace\s+([\w.]+)'
    $declared = [System.Collections.Generic.List[string]]::new()
    $marks = [System.Collections.Generic.List[object]]::new()
    $namespace = $null
    # The types open at the current line, innermost last.
    $types = [System.Collections.Generic.List[object]]::new()
    # A type declared but whose body has not started yet.
    $pending = $null
    $inBlockComment = $false
    $braces = 0
    $attributes = @()
    $current = $null
    $depth = 0
    foreach ($line in $Lines) {
        $trimmed = $line.Trim()
        # An attribute block may end in the declaration it marks, on the same line: that rest is read as a declaration.
        if ($null -ne $current) {
            $current += "`n$trimmed"
            $depth += Get-BracketDepthChange $line
            if ($depth -gt 0) { continue }
            $attribute, $trimmed = Split-Attributes $current
            $attributes += $attribute
            $current = $null
            if (-not $trimmed) { continue }
        }
        # Lines with no declaration in them keep the pending attributes: blank lines, comments, preprocessor lines.
        elseif ($inBlockComment) { if ($trimmed.Contains('*/')) { $inBlockComment = $false }; continue }
        elseif ($trimmed.StartsWith('/*')) { $inBlockComment = -not $trimmed.Contains('*/'); continue }
        elseif ($trimmed -eq '' -or $trimmed.StartsWith('//') -or $trimmed.StartsWith('#')) { continue }
        elseif ($trimmed.StartsWith('[')) {
            $depth = Get-BracketDepthChange $line
            if ($depth -gt 0) { $current = $trimmed; continue }
            $attribute, $trimmed = Split-Attributes $trimmed
            $attributes += $attribute
            if (-not $trimmed) { continue }
        }
        $name = $null
        $isClass = $false
        $outer = if ($types.Count) { $types[$types.Count - 1] } else { $null }
        if ($trimmed -match $namespacePattern) { $namespace = $Matches[1] }
        elseif ($trimmed -match $classPattern) {
            # Keyed with the namespace: test classes with the same name live in several namespaces.
            $name = if ($outer) { "$($outer.Name).$($Matches[1])" } else { (@($namespace, $Matches[1]) | Where-Object { $_ }) -join '.' }
            $isClass = $true
        }
        elseif ($trimmed -match $methodPattern) { $name = if ($outer) { "$($outer.Name).$($Matches[1])" } else { $Matches[1] } }
        if ($name) {
            $declared.Add($name)
            $own = @(foreach ($attribute in $attributes) {
                # The gate selects quarantined tests by trait, so setting the trait by hand quarantines a test too.
                # C# also accepts each attribute's class name with its Attribute suffix.
                if ($attribute -match '\bQuarantine(?:Attribute)?\s*\(|\bTrait(?:Attribute)?\s*\(\s*"Quarantine"') { [pscustomobject]@{ Name = $name; Kind = 'Quarantine'; Text = $attribute } }
                if ($attribute -match '\bSkip\s*=') { [pscustomobject]@{ Name = $name; Kind = 'Skip'; Text = $attribute } }
            })
            $own | ForEach-Object { $marks.Add($_) }
            $quarantine = $own | Where-Object { $_.Kind -eq 'Quarantine' } | Select-Object -First 1
            $isTest = $attributes | Where-Object { $_ -match '\b\w*(?:Fact|Theory)(?:Attribute)?\b' }
            # A type opens a scope only once its body starts: a positional record such as a nested TestInput, on one
            # line or several, ends at ';' and opens none.
            if ($isClass) { $pending = [pscustomobject]@{ Name = $name; Quarantine = $quarantine; Depth = $braces; Opened = $false } }
            elseif ($isTest -and $outer.Quarantine -and -not $quarantine) {
                # A quarantined class quarantines every test in it (not a nested class's, which xUnit gives no outer
                # traits), so each test carries the class's mark: one added to or moved into the class is then checked
                # like any newly quarantined test.
                $marks.Add([pscustomobject]@{ Name = $name; Kind = 'Quarantine'; Text = $outer.Quarantine.Text })
            }
        }
        # Braces outside strings and line comments tell when a type's body closes, so a nested type hands its outer
        # class back to the declarations after it.
        $code = ($trimmed -replace '"(?:[^"\\]|\\.)*"', '""') -replace '//.*$', ''
        if ($pending) {
            $open = $code.IndexOf('{')
            $end = $code.IndexOf(';')
            if ($open -ge 0 -and ($end -lt 0 -or $open -lt $end)) { $types.Add($pending); $pending = $null }
            elseif ($end -ge 0) { $pending = $null }
        }
        $braces += ([regex]::Matches($code, '\{')).Count - ([regex]::Matches($code, '\}')).Count
        foreach ($type in $types) { if ($braces -gt $type.Depth) { $type.Opened = $true } }
        while ($types.Count -and $types[$types.Count - 1].Opened -and $braces -le $types[$types.Count - 1].Depth) {
            $types.RemoveAt($types.Count - 1)
        }
        $attributes = @()
    }
    [pscustomobject]@{ Declared = $declared; Marks = $marks }
}

# The tests the C# files declare and the marks on them, each mark with its File. Files maps each file's path to its
# lines.
function Read-TestFiles([System.Collections.IDictionary] $Files) {
    $declared = [System.Collections.Generic.HashSet[string]]::new()
    $marks = [System.Collections.Generic.List[object]]::new()
    foreach ($file in $Files.Keys) {
        $read = Read-TestFile $Files[$file]
        $read.Declared | ForEach-Object { [void]$declared.Add($_) }
        $read.Marks | ForEach-Object { $marks.Add(($_ | Add-Member -PassThru -NotePropertyName File -NotePropertyValue $file)) }
    }
    [pscustomobject]@{ Declared = $declared; Marks = $marks }
}

# The ratchet's violations, one line each, when the tests read by Read-TestFiles went from Before, at the merge-base
# with Upstream, to After: a test or class that existed in Before and gained a mark, or a new test quarantined without
# a MAY- issue in its reason. None when the ratchet holds.
function Get-QuarantineViolations($Before, $After, [string] $Upstream) {
    $marked = @($Before.Marks | ForEach-Object { "$($_.Kind) $($_.Name)" })
    foreach ($mark in $After.Marks | Where-Object { $marked -notcontains "$($_.Kind) $($_.Name)" }) {
        $verb = if ($mark.Kind -eq 'Quarantine') { 'quarantined' } else { 'skipped' }
        if ($Before.Declared.Contains($mark.Name)) {
            "$($mark.Name) ($($mark.File)) existed on $Upstream and is now $verb. Fix it instead."
        }
        elseif ($mark.Kind -eq 'Quarantine' -and $mark.Text -notmatch 'MAY-\d+') {
            "$($mark.Name) ($($mark.File)) is a new test quarantined without a MAY- issue in its reason."
        }
    }
}
