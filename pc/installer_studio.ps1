# Installe et verifie les outils PC Windows de la chaine secondaire (Studio) :
# - Blender 5.2 LTS (nettoyage, UV, LOD, export FBX Unity, rendu apercu 3D)
# - Git LFS (obligatoire pour les .fbx, .blend, .wav, .png)
# - Antigravity CLI (`agy`) pour les retouches interactives ou locales
# - Dependances Python d'outils/assets (numpy, scipy, soundfile)
# - Rappelle les commandes d'une ligne pour les abonnements optionnels
#   (Meshy CLI, ElevenLabs MCP, Blender MCP, ACE-Step 1.5 local GPU).
#
# Rejouable : ce qui est deja installe est garde. Sans accent (PowerShell 5.1).
#
#   pc\Installer_Studio.cmd                verifier et installer Blender + deps
#   pc\Installer_Studio.cmd -InstallerAgy  installer aussi Antigravity CLI sur le PC
param([switch]$InstallerAgy, [switch]$InstallerMeshy, [string]$DepotLocal = "D:\Larsen")
$ErrorActionPreference = "Stop"

Write-Output "=== Larsen : installation PC de la chaine secondaire (Studio) ==="

Write-Output "[1] Git LFS"
if (Get-Command git-lfs -ErrorAction SilentlyContinue) {
    git lfs install | Out-Null
    Write-Output "    ok   git-lfs : $(git lfs version)"
} else {
    Write-Output "    absent : installe Git LFS (winget install GitHub.GitLFS) puis relance"
}

Write-Output "[2] Blender 5.2 LTS"
$blender = Get-ChildItem "C:\Program Files\Blender Foundation" -Directory -Filter "Blender *" -ErrorAction SilentlyContinue |
    Sort-Object Name -Descending | Select-Object -First 1
if ($blender -and (Test-Path "$($blender.FullName)\blender.exe")) {
    Write-Output "    ok   $($blender.FullName)\blender.exe"
} else {
    Write-Output "    installation de Blender via winget..."
    winget install --id BlenderFoundation.Blender.LTS --accept-package-agreements --accept-source-agreements
}

Write-Output "[3] Antigravity CLI (agy)"
$agy = Get-Command agy -ErrorAction SilentlyContinue
if ($agy) {
    Write-Output "    ok   $(agy --version)"
} elseif ($InstallerAgy) {
    irm https://antigravity.google/cli/install.ps1 | iex
    Write-Output "    installe : ouvre un terminal et lance 'agy' une fois pour connecter Google AI Pro/Ultra."
} else {
    Write-Output "    absent sur ce PC (optionnel si Neon tourne sur le VPS ; relancer avec -InstallerAgy pour l'installer)"
}

Write-Output "[4] Dependances Python (outils/requirements.txt)"
if (Test-Path "$DepotLocal\outils\requirements.txt") {
    $env:PYTHONUTF8 = "1"
    py -m pip install --quiet -r "$DepotLocal\outils\requirements.txt"
    Write-Output "    ok   numpy, scipy, soundfile a jour"
}

if ($InstallerMeshy) {
    Write-Output "[5] Meshy CLI (abonnement Meshy Pro ou plus)"
    npm install -g meshy-cli
    Write-Output "    lance ensuite, dans cette session : meshy auth login"
}

Write-Output ""
Write-Output "[6] Veille de la chaine secondaire"
$env:PYTHONPATH = $DepotLocal
$env:PYTHONUTF8 = "1"
py -m atelier --projet $DepotLocal studio-veille

Write-Output ""
Write-Output "Connecteurs optionnels (voir docs/STUDIO.md) :"
Write-Output "  - Meshy CLI      : npm install -g meshy-cli, puis meshy auth login"
Write-Output "  - Blender MCP    : uvx blender-mcp (modele dans .agents\mcp_config.example.json)"
Write-Output "  - ElevenLabs MCP : creer %USERPROFILE%\.atelier\elevenlabs.token"
Write-Output "  - ACE-Step 1.5   : https://github.com/ace-step/ACE-Step-1.5 (MIT, GPU >= 4 Go VRAM)"
