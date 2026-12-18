param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('antigravity-plugin', 'antigravity-skill', 'claude', 'codex', 'project')]
    [string]$Target,
    [string]$ProjectPath = '',
    [switch]$Force,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$PackageRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$SkillSrc = Join-Path $PackageRoot 'skills\egress-path-audit'
switch ($Target) {
    'antigravity-plugin' {
        $dest = Join-Path $env:USERPROFILE '.gemini\config\plugins\egress-path-qa'
        if ($DryRun) { Write-Host "[DryRun] $dest" } else {
            if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
            New-Item -ItemType Directory -Force -Path $dest | Out-Null
            foreach ($i in @('plugin.json','AGENTS.md','GEMINI.md','CLAUDE.md','README.md','rules','templates','skills')) {
                $sp = Join-Path $PackageRoot $i; if (Test-Path $sp) { Copy-Item $sp (Join-Path $dest $i) -Recurse -Force }
            }
            Write-Host "[OK] $dest"
        }
    }
    'antigravity-skill' { $d = Join-Path $env:USERPROFILE '.gemini\config\skills\egress-path-audit'; if (-not $DryRun) { Copy-Item $SkillSrc $d -Recurse -Force }; Write-Host "[OK] $d" }
    'claude' { $d = Join-Path $env:USERPROFILE '.claude\skills\egress-path-audit'; if (-not $DryRun) { Copy-Item $SkillSrc $d -Recurse -Force }; Write-Host "[OK] $d" }
    'codex' { $d = Join-Path $env:USERPROFILE '.codex\skills\egress-path-audit'; if (-not $DryRun) { Copy-Item $SkillSrc $d -Recurse -Force }; Write-Host "[OK] $d" }
    'project' {
        $pr = (Resolve-Path $ProjectPath).Path
        $d = Join-Path $pr '.agents\skills\egress-path-audit'
        if (-not $DryRun) { New-Item -ItemType Directory -Force -Path (Split-Path -Parent $d) | Out-Null; Copy-Item $SkillSrc $d -Recurse -Force }
        Write-Host "[OK] $d"
    }
}
