# 生成发布物：纯净版程序、源码包、安装程序
# 用法：pwsh -File tools\package.ps1 [-OutputDir <输出目录>] [-Version <版本号>]
param(
    [string]$OutputDir = [Environment]::GetFolderPath('Desktop'),
    [string]$Version = '0.2.0'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$appName = '原神数据分析'
$stage = Join-Path $env:TEMP ("wish-package-" + [guid]::NewGuid().ToString('N').Substring(0, 6))
$appStage = Join-Path $stage 'app'
$srcStage = Join-Path $stage 'source'
New-Item -ItemType Directory -Force -Path $appStage, $srcStage | Out-Null

try {
    Write-Host '[1/6] 编译主程序…'
    dotnet publish (Join-Path $root 'src\Wish.App') -c Release -o (Join-Path $root 'dist\原神数据分析') -v q --nologo | Out-Null
    $dist = Join-Path $root "dist\$appName"
    Copy-Item (Join-Path $root 'docs\使用说明.txt') (Join-Path $dist '使用说明.txt') -Force

    Write-Host '[2/6] 准备纯净版…'
    Copy-Item (Join-Path $dist "$appName.exe") $appStage
    Copy-Item (Join-Path $root 'docs\使用说明.txt') $appStage
    New-Item -ItemType Directory -Force -Path (Join-Path $appStage 'data'), (Join-Path $appStage 'cache') | Out-Null
    Set-Content -Path (Join-Path $appStage 'data\.keep') -Value '' -Encoding ASCII
    Set-Content -Path (Join-Path $appStage 'cache\.keep') -Value '' -Encoding ASCII
    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $appStage 'LICENSE.txt') -ErrorAction SilentlyContinue

    Write-Host '[3/6] 打包纯净版…'
    $appZip = Join-Path $OutputDir "$appName-纯净版-v$Version.zip"
    Compress-Archive -Path (Join-Path $appStage '*') -DestinationPath $appZip -CompressionLevel Optimal -Force

    Write-Host '[4/6] 生成安装程序…'
    $payload = Join-Path $root 'src\Wish.Setup\payload.zip'
    Compress-Archive -Path (Join-Path $appStage '*') -DestinationPath $payload -CompressionLevel Optimal -Force
    dotnet publish (Join-Path $root 'src\Wish.Setup') -c Release -o (Join-Path $root 'dist\安装程序') -v q --nologo | Out-Null

    Write-Host '[5/6] 准备源码…'
    foreach ($dir in 'src', 'tools') {
        Copy-Item (Join-Path $root $dir) (Join-Path $srcStage $dir) -Recurse -Force
    }
    Get-ChildItem $srcStage -Recurse -Directory | Where-Object { $_.Name -in 'bin', 'obj', 'dist' } |
        ForEach-Object { Remove-Item -Recurse -Force $_.FullName }
    Remove-Item (Join-Path $srcStage 'src\Wish.Setup\payload.zip') -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path (Join-Path $srcStage 'docs') | Out-Null
    Get-ChildItem (Join-Path $root 'docs') -File | Where-Object { $_.Extension -eq '.json' } |
        Copy-Item -Destination (Join-Path $srcStage 'docs')
    Copy-Item (Join-Path $root 'README.md') $srcStage
    Copy-Item (Join-Path $root 'NuGet.Config') $srcStage -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root '.gitignore') $srcStage -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root 'LICENSE') $srcStage -ErrorAction SilentlyContinue
    $readme = Get-Content (Join-Path $srcStage 'README.md') -Raw -Encoding UTF8
    $readme = (($readme -split "`n") | Where-Object { $_ -notmatch '^!\[.*\]\(docs/' }) -join "`n"
    [System.IO.File]::WriteAllText((Join-Path $srcStage 'README.md'), $readme, (New-Object System.Text.UTF8Encoding($false)))

    Write-Host '[6/6] 打包源码…'
    $srcZip = Join-Path $OutputDir "$appName-源码-v$Version.zip"
    Compress-Archive -Path (Join-Path $srcStage '*') -DestinationPath $srcZip -CompressionLevel Optimal -Force

    $setupExe = Join-Path $OutputDir "$appName-安装程序-v$Version.exe"
    Copy-Item (Join-Path $root 'dist\安装程序\原神数据分析-安装程序.exe') $setupExe -Force

    Write-Host ''
    Write-Host '完成：'
    Get-Item $appZip, $srcZip, $setupExe | ForEach-Object { '{0}  ({1:N1} MB)' -f $_.FullName, ($_.Length / 1MB) }
}
finally {
    Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
}
