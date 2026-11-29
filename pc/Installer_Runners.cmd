@echo off
chcp 65001 >nul
rem Inscrit et démarre les deux runners GitHub du PC pour ce dépôt (pc-larsen,
rem pc-larsen-2), dans cette session Windows : c'est là que vivent Claude Code, la
rem licence Unity et les packs achetés. Sans élévation, sans mot de passe ; ils
rem repartent à chaque ouverture de session.
rem   pc\Installer_Runners.cmd            inscrire, ou réinscrire, et démarrer
rem   pc\Installer_Runners.cmd -Retirer   arrêter et désinscrire
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer_runners.ps1" %*
if errorlevel 1 pause
