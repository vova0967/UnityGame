& {
    # One-time upgrade for title 3. Run from the UnityGame root with Unity closed.
    $ErrorActionPreference = 'Stop'
    $branch = 'garage-tales/rig-and-performance'
    $base = '19c81d5d8f188a49c4f031e8df5bd0fdb34cc0b8'
    $release = '869dfe05f2a01bbf44a3919ad5176275f4323978'
    $scene = 'Assets/_Game/START GAME/title 3.unity'
    $root = (Get-Location).Path
    $path = Join-Path $root $scene
    $git = (Get-Command git.exe -ErrorAction SilentlyContinue).Source
    if (!$git) {
        $git = (Get-ChildItem "$env:LOCALAPPDATA/GitHubDesktop/app-*/resources/app/git/cmd/git.exe" |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
    }
    if (!$git) { throw 'Git not found.' }
    function Read-Git {
        $result = & $git @args
        if ($LASTEXITCODE -ne 0) { throw "Git failed: $args" }
        $result
    }
    function Assert-Closed {
        if (Get-Process -Name Unity -ErrorAction SilentlyContinue) { throw 'Close Unity first.' }
    }
    Assert-Closed
    if (!(Test-Path -LiteralPath "$root/.git") -or !(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw 'Open PowerShell in UnityGame, next to Assets.'
    }
    if ((Read-Git branch --show-current) -ne $branch -or (Read-Git rev-parse HEAD) -ne $base) {
        throw 'Different branch or revision. Nothing changed.'
    }
    if (Read-Git diff --cached --name-only) { throw 'Resolve staged changes first. Nothing changed.' }
    foreach ($state in 'MERGE_HEAD','CHERRY_PICK_HEAD','REVERT_HEAD','rebase-merge','rebase-apply') {
        if (Test-Path -LiteralPath (Read-Git rev-parse --git-path $state)) { throw "Git operation in progress: $state" }
    }
    # Allow the helper itself to follow the village release, but no other updates.
    $target = Read-Git rev-parse --verify "refs/remotes/origin/$branch"
    if ($target -ne $release) {
        if ((Read-Git rev-parse "$target^") -ne $release -or
            ((Read-Git diff --name-only $release $target) -join ',') -ne 'Update-Razdolkino.ps1') {
            throw 'Unexpected update. Check Fetch origin in GitHub Desktop.'
        }
    }
    $dir = (New-Item -ItemType Directory -Path (Join-Path (Split-Path $root -Parent) "Title3-$(Get-Date -Format yyyyMMdd-HHmmss)")).FullName
    $backup = Join-Path $dir 'title 3.unity'
    $candidate = Join-Path $dir 'merged.unity'
    Copy-Item -LiteralPath $path -Destination $backup
    Copy-Item -LiteralPath "$path.meta" -Destination $dir
    Write-Host "Backup: $dir"
    $hash = (Get-FileHash -LiteralPath $backup).Hash
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    $localText = $utf8.GetString([IO.File]::ReadAllBytes($backup))
    $newline = if ($localText.Contains("`r`n")) { "`r`n" } else { "`n" }
    if ($localText -match '(?m)^(<<<<<<<|=======|>>>>>>>)' -or !$localText.Contains('%YAML 1.1')) {
        throw 'Expected a Unity YAML scene without conflicts.'
    }
    # Only this pinned, additive diff is supported. Preserve local document order,
    # additional roots and edits, even if Unity reserialized the rest of the scene.
    $patch = Join-Path $dir 'village.diff'
    Read-Git diff --no-color --no-ext-diff --no-textconv --unified=0 --inter-hunk-context=0 "--output=$patch" $base $release -- $scene
    $blocks = [regex]::Split([IO.File]::ReadAllText($patch), '(?m)^@@ [^\n]+\n')
    if ($blocks.Count -ne 6) { throw 'Unexpected scene patch.' }
    $sizes = @(1,5,5,530,1)
    for ($i = 1; $i -le 5; $i++) {
        $lines = $blocks[$i].TrimEnd([char]10).Split([char]10)
        if ($lines.Count -ne $sizes[$i-1] -or ($lines -match '^[^+]')) { throw 'Unexpected scene changes.' }
        $blocks[$i] = ($lines -replace '^\+', '') -join $newline
    }
    foreach ($id in [regex]::Matches($blocks[4], '(?m)^--- !u!\d+ &(\d+)')) {
        if ($localText -match ("(?m)^--- !u!\d+ &" + $id.Groups[1].Value + "\b")) { throw "Duplicate ID: $id" }
    }
    function Insert-Child($text, $header, $anchor, $addition, $following) {
        $start = $text.IndexOf($header + $newline, [StringComparison]::Ordinal)
        if ($start -lt 0) { throw "Missing railway object: $header" }
        $end = $text.IndexOf("`n--- !u!", $start, [StringComparison]::Ordinal)
        $key = $newline + '  - {fileID: ' + $anchor + '}' + $newline
        $pos = $text.IndexOf($key, $start, [StringComparison]::Ordinal)
        if ($pos -lt 0 -or $pos -ge $end) { throw "Railway changed near $anchor. Manual merge needed." }
        if ($following -and !$text.Substring($pos + $key.Length, $following.Length).Equals($following)) {
            throw "Railway endpoint changed near $anchor. Manual merge needed."
        }
        $text.Insert($pos + $key.Length, $addition + $newline)
    }
    $merged = Insert-Child $localText '--- !u!4 &537504621' 1585926347 $blocks[1]
    $merged = Insert-Child $merged '--- !u!114 &1898077634' 332949760 $blocks[2] '  closedLoop: 0'
    $merged = Insert-Child $merged '--- !u!4 &1898077635' 332949760 $blocks[3]
    $roots = '--- !u!1660057539 &9223372036854775807' + $newline + 'SceneRoots:' + $newline + '  m_ObjectHideFlags: 0' + $newline + '  m_Roots:' + $newline
    $pos = $merged.IndexOf($roots, [StringComparison]::Ordinal)
    if ($pos -lt 0 -or $merged.Substring($pos + $roots.Length) -notmatch '\A(  - \{fileID: -?\d+\}(\r?\n|\z))+\z') {
        throw 'Unexpected SceneRoots format.'
    }
    $merged = $merged.Insert($pos, $blocks[4] + $newline)
    if (!$merged.EndsWith($newline)) { $merged += $newline }
    [IO.File]::WriteAllText($candidate, $merged + $blocks[5] + $newline, $utf8)
    Assert-Closed
    if ((Get-FileHash -LiteralPath $path).Hash -ne $hash -or (Read-Git rev-parse HEAD) -ne $base) {
        throw 'Project changed during preparation. Stopped.'
    }
    # Git still protects every other local file. Never stash, clean or reset the project.
    try {
        Read-Git restore --source=HEAD --worktree -- $scene
        Read-Git -c merge.autoStash=false merge --quiet --ff-only --no-overwrite-ignore $target
    } finally {
        if ((Read-Git rev-parse HEAD) -eq $target) {
            Copy-Item -LiteralPath $candidate -Destination $path -Force
        } else {
            Copy-Item -LiteralPath $backup -Destination $path -Force
        }
    }
    Write-Host 'OK - Razdolkino installed. Local scene edits remain in Changes.' -ForegroundColor Green
}
