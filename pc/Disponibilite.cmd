@echo off
chcp 65001 >nul
rem Ouvre la fenêtre des chaînes et du PC : les pauses de la chaîne
rem (CHAINE_ACTIVE), du studio (STUDIO_ACTIF) et du PC (PC_ACTIF), les variables
rem GitHub que lisent le pilote, le studio et les workflows du PC ; la charge du
rem processeur, le mode discret (priorité basse) et les services des runners.
set "PANNEAU=%~dp0disponibilite.py"
start "" pyw "%PANNEAU%"
