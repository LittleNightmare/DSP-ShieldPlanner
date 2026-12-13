#Requires -Version 7.0
<#
.SYNOPSIS
    游戏版本兼容性巡检：检测 DSP 本体关键类型/方法是否被官方改动。

.DESCRIPTION
    DSP ShieldPlanner 复现了少量游戏内部算法（如蓝图自动补地基的沙土折算），
    并在多处直接调用游戏原生 API。本脚本用 ilspycmd 反编译游戏本体
    Assembly-CSharp.dll 中的指定类型/方法，对其文本计算 SHA-256 并与基线比对。

    基线只保存方法/类型的哈希与元数据，**不保存任何游戏源码**。

    注意：GitHub Actions 无法执行本检查——CI 使用的 NuGet GameLibs 是剥离方法体的
    引用程序集（方法体为 throw null），必须使用 Steam 游戏本体 DLL。

.PARAMETER AssemblyPath
    游戏本体 Assembly-CSharp.dll 路径。省略时按下列顺序自动探测：
      1. <repo>/assemblies/Assembly-CSharp.dll
      2. D:\Steam\steamapps\common\Dyson Sphere Program\DSPGAME_Data\Managed\Assembly-CSharp.dll
      3. C:\Program Files (x86)\Steam\steamapps\common\...\Assembly-CSharp.dll
      4. D:\SteamLibrary\steamapps\common\...\Assembly-CSharp.dll

.PARAMETER BaselinePath
    基线 JSON 路径，默认 <repo>/docs/game-compat-baseline.json

.PARAMETER Update
    重新计算全部目标哈希并写回基线（仅在全部目标成功提取时写入）。

.PARAMETER DumpChanged
    发现变更/缺失时，把当前反编译出的类型文本导出到 <repo>/obj/compat-dump/ 供人工审阅。

.EXAMPLE
    pwsh -File scripts/check-game-compat.ps1

.EXAMPLE
    pwsh -File scripts/check-game-compat.ps1 -Update
#>
[CmdletBinding()]
param(
    [string]$AssemblyPath,
    [string]$BaselinePath,
    [switch]$Update,
    [switch]$DumpChanged
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $BaselinePath) { $BaselinePath = Join-Path $repoRoot 'docs/game-compat-baseline.json' }

# ---------- 输出助手 ----------
function Write-Ok([string]$text) { Write-Host "[OK]      $text" -ForegroundColor Green }
function Write-Changed([string]$text) { Write-Host "[CHANGED] $text" -ForegroundColor Yellow }
function Write-Missing([string]$text) { Write-Host "[MISSING] $text" -ForegroundColor Red }
function Write-Info([string]$text) { Write-Host $text -ForegroundColor DarkGray }

function Fail([string]$message, [int]$code = 2) {
    Write-Host "[ERROR]   $message" -ForegroundColor Red
    exit $code
}

# ---------- 前置检查 ----------
$ilspy = Get-Command ilspycmd -ErrorAction SilentlyContinue
if (-not $ilspy) {
    Fail "未找到 ilspycmd，请先安装：dotnet tool install -g ilspycmd" 2
}

$candidates = [System.Collections.Generic.List[string]]::new()
if ($AssemblyPath) { $candidates.Add($AssemblyPath) }
$candidates.Add((Join-Path $repoRoot 'assemblies/Assembly-CSharp.dll'))
$candidates.Add('D:\Steam\steamapps\common\Dyson Sphere Program\DSPGAME_Data\Managed\Assembly-CSharp.dll')
$candidates.Add('C:\Program Files (x86)\Steam\steamapps\common\Dyson Sphere Program\DSPGAME_Data\Managed\Assembly-CSharp.dll')
$candidates.Add('D:\SteamLibrary\steamapps\common\Dyson Sphere Program\DSPGAME_Data\Managed\Assembly-CSharp.dll')

$resolved = $null
foreach ($c in $candidates) {
    if ($c -and (Test-Path -LiteralPath $c -PathType Leaf)) { $resolved = (Resolve-Path -LiteralPath $c).Path; break }
}
if (-not $resolved) {
    Fail ("找不到游戏本体 Assembly-CSharp.dll。已尝试：`n  " + ($candidates -join "`n  ") +
          "`n请用 -AssemblyPath 指定 Steam 游戏目录下的 DSPGAME_Data\Managed\Assembly-CSharp.dll") 2
}

if (-not (Test-Path -LiteralPath $BaselinePath -PathType Leaf)) {
    Fail "找不到基线文件：$BaselinePath（首次使用请用 -Update 生成）" 2
}

$baseline = Get-Content -LiteralPath $BaselinePath -Raw -Encoding utf8 | ConvertFrom-Json
$targets = @($baseline.targets)
if ($targets.Count -eq 0) { Fail "基线文件中没有 targets 条目：$BaselinePath" 2 }

# ---------- ilspycmd 版本（反编译文本会随版本变化，需记录以免误判）----------
$ilspyVersion = 'unknown'
try {
    $verOut = & ilspycmd --version 2>$null
    if ($LASTEXITCODE -eq 0 -and $verOut) { $ilspyVersion = ($verOut | Select-Object -First 1).ToString().Trim() }
} catch { }

# ---------- 反编译缓存（每个类型只调用一次 ilspycmd）----------
$typeCache = @{}

function Get-TypeText([string]$typeName) {
    if ($typeCache.ContainsKey($typeName)) { return $typeCache[$typeName] }
    # 只读 stdout：ilspycmd 的版本提示走 stderr，混入会污染哈希
    $text = & ilspycmd -t $typeName $script:resolved 2>$null | Out-String
    if (-not $text -or $text.Trim().Length -eq 0) {
        $typeCache[$typeName] = $null
        return $null
    }
    $typeCache[$typeName] = $text
    return $text
}

# ---------- 文本归一化 + 哈希 ----------
function Get-NormalizedText([string]$text) {
    $t = $text -replace "`r`n", "`n" -replace "`r", "`n"
    return $t.Trim()
}

function Get-Sha256Hex([string]$text) {
    $norm = Get-NormalizedText $text
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($norm)
    $hash = [System.Security.Cryptography.SHA256]::HashData($bytes)
    return [System.Convert]::ToHexString($hash).ToLowerInvariant()
}

# ---------- 成员块提取（花括号平衡，忽略字符串/字符/注释内的花括号）----------
function Get-MemberBlock([string]$typeText, [string]$memberName) {
    if (-not $typeText) { return $null }

    # 只匹配“声明行”：行首必须是访问修饰符，避免命中调用点
    $pattern = '(?m)^[ \t]*(?:public|private|internal|protected)[^\n]*?\b' +
               [regex]::Escape($memberName) + '\s*\('
    $m = [regex]::Match($typeText, $pattern)
    if (-not $m.Success) { return $null }

    $start = $m.Index
    $i = $start
    $len = $typeText.Length
    $depth = 0
    $seenOpen = $false
    $state = 'normal'

    while ($i -lt $len) {
        $ch = $typeText[$i]
        $next = if ($i + 1 -lt $len) { $typeText[$i + 1] } else { [char]0 }

        # 注意：这里不能用 switch + continue —— PowerShell 的 continue 只会跳出 switch 本身，
        # 之后仍会执行循环末尾的 $i++，导致空字符串 "" 之类把闭合引号跳过、状态机错位。
        # 改用 if / elseif，continue 才能真正回到 while 头部。
        if ($state -eq 'normal') {
            if ($ch -eq '/' -and $next -eq '/') { $state = 'lineComment'; $i += 2; continue }
            if ($ch -eq '/' -and $next -eq '*') { $state = 'blockComment'; $i += 2; continue }
            if ($ch -eq '@' -and $next -eq '"') { $state = 'verbatimString'; $i += 2; continue }
            if ($ch -eq '"') { $state = 'string'; $i++; continue }
            if ($ch -eq "'") { $state = 'char'; $i++; continue }
            if ($ch -eq '{') { $depth++; $seenOpen = $true }
            elseif ($ch -eq '}') {
                $depth--
                if ($seenOpen -and $depth -le 0) { return $typeText.Substring($start, $i - $start + 1) }
            }
            elseif ($ch -eq ';' -and -not $seenOpen) {
                # 表达式体成员（=> ...;）无花括号
                return $typeText.Substring($start, $i - $start + 1)
            }
        }
        elseif ($state -eq 'lineComment') {
            if ($ch -eq "`n") { $state = 'normal' }
        }
        elseif ($state -eq 'blockComment') {
            if ($ch -eq '*' -and $next -eq '/') { $state = 'normal'; $i += 2; continue }
        }
        elseif ($state -eq 'string') {
            if ($ch -eq '\') { $i += 2; continue }
            if ($ch -eq '"') { $state = 'normal' }
        }
        elseif ($state -eq 'verbatimString') {
            if ($ch -eq '"' -and $next -eq '"') { $i += 2; continue }
            if ($ch -eq '"') { $state = 'normal' }
        }
        elseif ($state -eq 'char') {
            if ($ch -eq '\') { $i += 2; continue }
            if ($ch -eq "'") { $state = 'normal' }
        }
        $i++
    }
    return $null
}

# ---------- 剥离方法体 DLL 防呆 ----------
$probe = Get-TypeText $targets[0].type
if (-not $probe) {
    Fail "无法反编译类型 $($targets[0].type)，请确认 DLL 是否为完整游戏本体：$resolved" 2
}
if ($probe -match 'throw null;') {
    Fail ("检测到剥离方法体的引用程序集（方法体为 throw null;）。`n" +
          "CI/NuGet 的 DysonSphereProgram.GameLibs 无法用于本检查，请用 Steam 游戏本体 DLL：`n  " +
          "DSPGAME_Data\Managed\Assembly-CSharp.dll`n当前路径：$resolved") 2
}

# ---------- 主循环 ----------
Write-Host ''
Write-Info "游戏程序集：$resolved"
$fileVersion = try { (Get-Item -LiteralPath $resolved).VersionInfo.FileVersion } catch { 'unknown' }
Write-Info "文件版本：$fileVersion"
Write-Info "反编译工具：ilspycmd $ilspyVersion"
Write-Info "基线文件：$BaselinePath"
if ($baseline.ilspycmdVersion -and $baseline.ilspycmdVersion -ne $ilspyVersion) {
    Write-Host ("[WARN]    ilspycmd 版本与基线不同（基线 $($baseline.ilspycmdVersion) → 当前 $ilspyVersion）；" +
                "反编译文本可能因工具版本变化而产生假告警") -ForegroundColor Yellow
}
Write-Host ''

$dumpDir = Join-Path $repoRoot 'obj/compat-dump'
$okCount = 0
$changedCount = 0
$missingCount = 0
$results = [System.Collections.Generic.List[object]]::new()

foreach ($t in $targets) {
    $typeName = [string]$t.type
    $member = [string]$t.member
    $kind = if ($t.PSObject.Properties.Name -contains 'kind' -and $t.kind) { [string]$t.kind } else { 'method' }
    $modFile = if ($t.PSObject.Properties.Name -contains 'modFile' -and $t.modFile) { [string]$t.modFile } else { '' }
    $note = if ($t.PSObject.Properties.Name -contains 'note' -and $t.note) { [string]$t.note } else { '' }
    $label = if ($kind -eq 'type') { $typeName } else { "$typeName.$member" }
    $suffix = if ($modFile) { "  ($modFile)" } else { '' }

    $typeText = Get-TypeText $typeName
    if (-not $typeText) {
        Write-Missing "$label$suffix  — 类型反编译失败"
        $missingCount++
        $results.Add([pscustomobject]@{ label = $label; sha = $null; lines = 0; status = 'missing' })
        continue
    }

    $block = if ($kind -eq 'type') { $typeText } else { Get-MemberBlock $typeText $member }
    if (-not $block) {
        Write-Missing "$label$suffix  — 成员未找到（签名或名称可能已变更）"
        $missingCount++
        $results.Add([pscustomobject]@{ label = $label; sha = $null; lines = 0; status = 'missing' })
        if ($DumpChanged) {
            New-Item -ItemType Directory -Force -Path $dumpDir | Out-Null
            Set-Content -LiteralPath (Join-Path $dumpDir "$typeName.cs") -Value $typeText -Encoding utf8
        }
        continue
    }

    $sha = Get-Sha256Hex $block
    $lineCount = ((Get-NormalizedText $block) -split "`n").Count
    $baseSha = if ($t.PSObject.Properties.Name -contains 'sha256') { [string]$t.sha256 } else { '' }

    if ([string]::IsNullOrWhiteSpace($baseSha)) {
        Write-Info "[NOBASE]  $label$suffix  — 基线缺少哈希，请用 -Update 生成"
        $changedCount++
        $results.Add([pscustomobject]@{ label = $label; sha = $sha; lines = $lineCount; status = 'changed' })
        continue
    }

    if ($sha -eq $baseSha) {
        Write-Ok "$label$suffix"
        $okCount++
        $results.Add([pscustomobject]@{ label = $label; sha = $sha; lines = $lineCount; status = 'ok' })
    }
    else {
        $extra = if ($note) { "  — $note" } else { '' }
        Write-Changed "$label$suffix$extra"
        $changedCount++
        $results.Add([pscustomobject]@{ label = $label; sha = $sha; lines = $lineCount; status = 'changed' })
        if ($DumpChanged) {
            New-Item -ItemType Directory -Force -Path $dumpDir | Out-Null
            $safeName = if ($kind -eq 'type') { $typeName } else { "$typeName.$member" }
            Set-Content -LiteralPath (Join-Path $dumpDir "$safeName.cs") -Value $block -Encoding utf8
        }
    }
}

# ---------- 汇总 ----------
Write-Host ''
$total = $targets.Count
Write-Host "共检查 $total 项：通过 $okCount，变更 $changedCount，缺失 $missingCount" `
    -ForegroundColor $(if ($changedCount -eq 0 -and $missingCount -eq 0) { 'Green' } else { 'Yellow' })

if ($DumpChanged -and ($changedCount -gt 0 -or $missingCount -gt 0)) {
    Write-Info "变更内容已导出到：$dumpDir（请人工对照 docs/decompiled/ 与 mod 实现）"
}

# ---------- 更新基线 ----------
if ($Update) {
    if ($missingCount -gt 0) {
        Fail "存在 $missingCount 项缺失，拒绝写入基线（避免用不完整结果覆盖）" 3
    }
    $assemblySha = (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash.ToLowerInvariant()
    $newTargets = for ($i = 0; $i -lt $targets.Count; $i++) {
        $t = $targets[$i]
        $r = $results[$i]
        [ordered]@{
            type    = [string]$t.type
            member  = [string]$t.member
            kind    = if ($t.PSObject.Properties.Name -contains 'kind' -and $t.kind) { [string]$t.kind } else { 'method' }
            modFile = if ($t.PSObject.Properties.Name -contains 'modFile' -and $t.modFile) { [string]$t.modFile } else { '' }
            note    = if ($t.PSObject.Properties.Name -contains 'note' -and $t.note) { [string]$t.note } else { '' }
            sha256  = $r.sha
            lineCount = $r.lines
        }
    }
    $out = [ordered]@{
        schema          = 1
        description     = 'DSP ShieldPlanner 游戏兼容性基线：只保存关键类型/方法文本的 SHA-256，不含任何游戏源码。'
        gameFileVersion = $fileVersion
        assemblySha256  = $assemblySha
        ilspycmdVersion = $ilspyVersion
        updatedAt       = (Get-Date).ToString('yyyy-MM-dd')
        targets         = @($newTargets)
    }
    $json = $out | ConvertTo-Json -Depth 8
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($BaselinePath, $json + "`n", $utf8NoBom)
    Write-Host ''
    Write-Host "[UPDATED] 基线已写入：$BaselinePath" -ForegroundColor Green
    exit 0
}

if ($changedCount -gt 0 -or $missingCount -gt 0) { exit 1 }
exit 0
