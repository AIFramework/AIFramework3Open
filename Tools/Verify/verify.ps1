<#
.SYNOPSIS
    Проверка перед коммитом: та же, что делает CI, плюс подсчёт предупреждений.

.DESCRIPTION
    Шаги (как в .github/workflows/build-and-test.yml и docs-lint.yml):
      1. Пересборка AIFramework.Full.sln (Release, --no-incremental) и подсчёт уникальных предупреждений.
      2. Сборка Tests/AI.ML.Integration (не входит ни в одно решение).
      3. Все тестовые проекты из списка $projects в build-and-test.yml — список читается из файла CI,
         второй копии здесь нет.
      4. DocsLint --strict, раскладка примеров и их компиляция.

    С ключом -Isolated проверка идёт в отдельном git worktree: HEAD плюс файлы, которые изменены
    в рабочем дереве (или только перечисленные в -Files). Так соседние незаконченные правки
    (свои или чужих сессий) не попадают в результат.

    Итог — таблица шагов; код выхода 1, если какой-то шаг упал или число предупреждений не равно порогу.
    Порог — храповик: Tools/Verify/max-warnings.txt. Больше порога — новые предупреждения; меньше —
    порог не опущен (опустите его в том же коммите, что убрал предупреждения).

.PARAMETER Isolated
    Проверять в отдельном worktree (HEAD + изменённые файлы).

.PARAMETER Files
    С -Isolated: переносить только эти файлы (пути от корня репозитория). Без него — все изменённые и новые.

.PARAMETER WorktreeRoot
    Где создать worktree. По умолчанию — системный временный каталог.

.PARAMETER LogDir
    Куда класть журналы шагов. По умолчанию — подкаталог verify-logs во временном каталоге.

.PARAMETER MaxWarnings
    Порог предупреждений сборки вместо записанного в Tools/Verify/max-warnings.txt (для разового прогона).
    Число не равно порогу — проверка не пройдена.

.PARAMETER SkipTests
    Не запускать тесты (только сборка и документация).

    Работает в Windows PowerShell 5.1 и в pwsh 7.

.EXAMPLE
    powershell -File Tools/Verify/verify.ps1

.EXAMPLE
    powershell -File Tools/Verify/verify.ps1 -Isolated -Files src/AI/Foo.cs,Tests/unit/Bar.cs
#>
[CmdletBinding()]
param(
    [switch]$Isolated,
    [string[]]$Files,
    [string]$WorktreeRoot,
    [string]$LogDir,
    [int]$MaxWarnings = -1,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$repo = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()

if (-not $LogDir) { $LogDir = Join-Path ([IO.Path]::GetTempPath()) "verify-logs-$(Get-Date -Format yyyyMMdd-HHmmss)" }
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

$root = $repo
$worktree = $null

if ($Isolated) {
    if (-not $WorktreeRoot) { $WorktreeRoot = [IO.Path]::GetTempPath() }
    $worktree = Join-Path $WorktreeRoot "aif-verify-$(Get-Date -Format yyyyMMdd-HHmmss)"
    git -C $repo worktree add --detach $worktree HEAD | Out-Null

    # powershell -File передаёт «a,b» одной строкой: делим сами
    $Files = @($Files | ForEach-Object { $_ -split ',' } | Where-Object { $_ })

    if (-not $Files) {
        $changed = @(git -C $repo diff --name-only HEAD) + @(git -C $repo ls-files --others --exclude-standard)
        $Files = $changed | Where-Object { $_ } | Sort-Object -Unique
    }

    foreach ($file in $Files) {
        $source = Join-Path $repo $file
        $target = Join-Path $worktree $file

        if (Test-Path -LiteralPath $source) {
            New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
            Copy-Item -LiteralPath $source -Destination $target -Force
        }
        elseif (Test-Path -LiteralPath $target) {
            Remove-Item -LiteralPath $target -Force   # файл удалён в рабочем дереве
        }
        else {
            throw "Нет файла ни в рабочем дереве, ни в HEAD: $file"
        }
    }

    Write-Host "worktree: $worktree, файлов перенесено: $($Files.Count)"
    $root = $worktree
}

$results = [ordered]@{}

function Invoke-Step([string]$name, [scriptblock]$body) {
    $log = Join-Path $LogDir "$name.log"
    Write-Host "== $name"
    # В Windows PowerShell 5.1 строка stderr внешней программы при 'Stop' стала бы исключением
    $ErrorActionPreference = 'Continue'
    & $body *>&1 | Out-File -LiteralPath $log -Encoding utf8
    $results[$name] = if ($LASTEXITCODE -eq 0) { 'ok' } else { "УПАЛ (код $LASTEXITCODE), журнал $log" }
}

Push-Location $root
try {
    Invoke-Step 'build' { dotnet build AIFramework.Full.sln -c Release --no-incremental --nologo }
    # С учётом регистра: «warning CS1591», а не «warning xUnit1031» (анализаторы тестов пишут код строчными).
    $warnings = Select-String -LiteralPath (Join-Path $LogDir 'build.log') -Pattern 'warning [A-Z]+\d+' -CaseSensitive |
        ForEach-Object { $_.Line.Trim() } | Sort-Object -Unique
    $results['warnings'] = "$($warnings.Count)"

    $limitFile = 'Tools/Verify/max-warnings.txt'
    $limit = if ($MaxWarnings -ge 0) { $MaxWarnings }
             else { [int](Get-Content -LiteralPath $limitFile | Where-Object { $_ -match '^\s*\d+\s*$' } | Select-Object -First 1) }
    if ($warnings.Count -gt $limit) {
        $results['warnings'] += " — больше порога ${limit}: новые предупреждения"
    }
    elseif ($warnings.Count -lt $limit) {
        $results['warnings'] += " — меньше порога ${limit}: опустите порог в $limitFile"
    }

    Invoke-Step 'build-ml-integration' { dotnet build Tests/AI.ML.Integration/AI.ML.Integration.csproj -c Release --nologo }

    if (-not $SkipTests) {
        # Один дом списка тестовых проектов — файл CI
        $workflow = Get-Content -LiteralPath '.github/workflows/build-and-test.yml' -Raw
        $block = [regex]::Match($workflow, '\$projects = @\((?<list>.*?)\)', 'Singleline').Groups['list'].Value
        $projects = [regex]::Matches($block, "'([^']+\.csproj)'") | ForEach-Object { $_.Groups[1].Value }

        foreach ($project in $projects) {
            $name = [IO.Path]::GetFileNameWithoutExtension($project)
            Invoke-Step "test-$name" { dotnet test $project -c Release --no-build --nologo }
        }
    }

    Invoke-Step 'docslint' { dotnet run --project Tools/DocsLint --nologo -- --strict }
    Invoke-Step 'snippets-emit' { dotnet run --project Tools/DocsLint --nologo -- --emit-snippets Tools/SnippetCheck }
    Invoke-Step 'snippets-build' { dotnet build Tools/SnippetCheck --nologo -v minimal }
}
finally {
    Pop-Location
}

$results.GetEnumerator() | ForEach-Object { '{0,-40} {1}' -f $_.Key, $_.Value } | Write-Host
Write-Host "журналы: $LogDir"
$failed = $results.Values | Where-Object { $_ -ne 'ok' -and $_ -notmatch '^\d+$' }

if ($worktree) {
    if ($failed) {
        Write-Host "worktree оставлен для разбора: $worktree"
    }
    else {
        # Префикс \?\ — пути внутри obj длиннее 260 символов, git worktree remove на них падает
        Remove-Item -LiteralPath "\\?\$worktree" -Recurse -Force -Confirm:$false
        git -C $repo worktree prune
    }
}

if ($failed) { exit 1 }
exit 0
