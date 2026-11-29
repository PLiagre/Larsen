# Inscrit les deux runners GitHub du PC pour ce depot (pc-larsen, pc-larsen-2) et les demarre dans la session
# Windows ouverte du proprietaire : c'est la que vivent Claude Code, la licence Unity et les packs achetes.
#
# Chaque runner a son dossier (C:\actions-runner-larsen, C:\actions-runner-larsen-2) et sa tache planifiee
# (LarsenRunner, LarsenRunner2), qui le fait tourner sans fenetre. Les taches n'ont aucun horaire : un lanceur
# pose dans le dossier Demarrage de la session les demarre a chaque ouverture de session. Rien ici ne demande
# ni elevation ni mot de passe ; en echange, les runners ne tournent que session ouverte.
# Rejouable : ce qui est deja fait est garde.
#
#   pc\Installer_Runners.cmd             inscrire, ou reinscrire, et demarrer
#   pc\Installer_Runners.cmd -Retirer    arreter, desinscrire sur GitHub, retirer les taches (les dossiers restent)
#
# Les binaires du runner se copient d'un runner deja pose sur ce PC (-Source, sinon le premier C:\actions-runner-*
# trouve) : rien n'est telecharge. Le jeton d'inscription est demande a GitHub par `gh`, sert une fois, et n'est
# jamais affiche. Les textes sont sans accent : PowerShell 5.1 lit ce fichier en ANSI.
param([switch]$Retirer, [string]$Depot = "PLiagre/Larsen", [string]$Source = "")
$ErrorActionPreference = "Stop"
$runners = @(
    @{ Nom = "pc-larsen"; Dossier = "C:\actions-runner-larsen"; Tache = "LarsenRunner" },
    @{ Nom = "pc-larsen-2"; Dossier = "C:\actions-runner-larsen-2"; Tache = "LarsenRunner2" }
)
$demarrage = Join-Path ([Environment]::GetFolderPath("Startup")) "LarsenRunners.cmd"

function Jeton([string]$sorte) {
    $jeton = gh api -X POST "repos/$Depot/actions/runners/$sorte-token" --jq .token
    if ($LASTEXITCODE -ne 0 -or -not $jeton) { throw "gh n'a pas rendu de jeton ($sorte) pour $Depot" }
    return $jeton
}

if ($Retirer) {
    foreach ($r in $runners) {
        Stop-ScheduledTask -TaskName $r.Tache -ErrorAction SilentlyContinue
        Unregister-ScheduledTask -TaskName $r.Tache -Confirm:$false -ErrorAction SilentlyContinue
        if (Test-Path "$($r.Dossier)\.runner") {
            & "$($r.Dossier)\config.cmd" remove --token (Jeton "remove") | Out-Null
        }
        Write-Output "runner $($r.Nom) retire"
    }
    Remove-Item $demarrage -ErrorAction SilentlyContinue
    exit 0
}

foreach ($r in $runners) {
    if (-not (Test-Path "$($r.Dossier)\config.cmd")) {
        if (-not $Source) {
            $Source = Get-ChildItem C:\ -Directory -Filter "actions-runner-*" |
                Where-Object { $_.FullName -notin $runners.Dossier -and (Test-Path "$($_.FullName)\bin\Runner.Listener.exe") } |
                Select-Object -First 1 -ExpandProperty FullName
        }
        if (-not $Source) {
            Write-Output "aucun runner a copier sur ce PC : telecharger celui de GitHub (https://github.com/$Depot/settings/actions/runners/new), le deplier dans $($r.Dossier), puis relancer"
            exit 2
        }
        New-Item -ItemType Directory -Force $r.Dossier | Out-Null
        # `bin` et `externals` sont des liens vers la version courante du runner : on copie ce qu'ils montrent.
        foreach ($partie in "bin", "externals") {
            robocopy "$Source\$partie" "$($r.Dossier)\$partie" /E /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "la copie de $Source\$partie a echoue (robocopy $LASTEXITCODE)" }
        }
        foreach ($fichier in "config.cmd", "run.cmd", "run-helper.cmd.template", "run-helper.sh.template") {
            Copy-Item "$Source\$fichier" $r.Dossier -Force
        }
        Write-Output "runner $($r.Nom) : binaires copies de $Source"
    }
    if (-not (Test-Path "$($r.Dossier)\.runner")) {
        & "$($r.Dossier)\config.cmd" --unattended --url "https://github.com/$Depot" --token (Jeton "registration") `
            --name $r.Nom --labels unity --work _work --replace | Select-Object -Last 3
        if (-not (Test-Path "$($r.Dossier)\.runner")) { throw "le runner $($r.Nom) ne s'est pas inscrit sur $Depot" }
    }
    $action = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless cmd.exe /c `"$($r.Dossier)\run.cmd`"" -WorkingDirectory $r.Dossier
    $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
    # Un runner ne s'arrete pas de lui-meme : aucune limite de duree, et il repart s'il tombe.
    $reglages = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew `
        -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
    Register-ScheduledTask -TaskName $r.Tache -Action $action -Principal $principal -Settings $reglages -Force `
        -Description "Larsen : le runner GitHub $($r.Nom), dans la session ouverte. Demarre a l'ouverture de session par $demarrage." | Out-Null
    Start-ScheduledTask -TaskName $r.Tache
    Write-Output "runner $($r.Nom) : tache $($r.Tache) inscrite et demarree"
}
Set-Content -Encoding ascii $demarrage (@("@echo off") + ($runners | ForEach-Object { "schtasks /run /tn $($_.Tache) >nul 2>&1" }))
Write-Output "a l'ouverture de session : $demarrage"
Write-Output "etat : gh api repos/$Depot/actions/runners --jq "".runners[] | .name + ' ' + .status"""
