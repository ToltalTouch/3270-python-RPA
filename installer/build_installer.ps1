$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repoRoot "src\Terminal3270Rpa\Terminal3270Rpa.csproj"
$publishDir = Join-Path $repoRoot "publish\win-x64"
$issFile = Join-Path $PSScriptRoot "TerminalHOD.iss"

Write-Host "1/2 - Publicando Terminal HOD autocontido (Release win-x64, sem precisar de .NET instalado)..." -ForegroundColor Cyan
dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $publishDir

Write-Host "2/2 - Compilando instalador com Inno Setup..." -ForegroundColor Cyan
$isccPaths = @(
    "ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

$iscc = $null
foreach ($candidate in $isccPaths) {
    $cmd = Get-Command $candidate -ErrorAction SilentlyContinue
    if ($cmd) {
        $iscc = $cmd.Source
        break
    }
    if (Test-Path $candidate) {
        $iscc = $candidate
        break
    }
}

if (-not $iscc) {
    Write-Warning "Inno Setup Compiler (ISCC.exe) não encontrado automaticamente."
    Write-Host "Abra o arquivo '$issFile' no Inno Setup Compiler e clique em Compile (Ctrl+F9)." -ForegroundColor Yellow
    exit 0
}

& $iscc $issFile
Write-Host "Instalador gerado com sucesso em: $(Join-Path $PSScriptRoot 'Output\TerminalHODSetup.exe')" -ForegroundColor Green
