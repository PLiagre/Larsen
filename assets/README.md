# Assets — la chaîne secondaire (Studio)

Ce dossier porte les **recettes reproductibles**, le **catalogue** et le
**registre de provenance** de la chaîne secondaire de création d'assets de
Larsen, dirigée par Gemini 4 Neon (`antigravity/gemini-4-neon@xhigh`).

## Contenu

| chemin | rôle |
|---|---|
| `assets/recettes/<id>/spec.json` | recette d'un asset (3D, animation, SFX ou musique) conçue par Neon sur le VPS |
| `assets/recettes/<id>/generer.py` | script Blender `bpy` (ou `.scd` SuperCollider) associé à la recette |
| `assets/catalogue.json` | inventaire des assets produits, de leurs livrables et de leurs mesures |
| `assets/provenance.json` | registre commercial et déclaration IA Steam, contrôlé en CI (`outils.assets.verifier`) |

Les fichiers binaires finaux (`.fbx`, `.blend`, `.wav`, `.ogg`) sont produits
sur le **PC Windows** via le workflow `asset-pc.yml`, suivis par **Git LFS**
(`.gitattributes`), et livrés dans `unity/Assets/Larsen/` ou `musique/` sur
une PR `asset/<n>-<slug>` qui attend toujours la validation du propriétaire.

Le fonctionnement complet, la comparaison des outils 2026 et la mise en route
sont dans [docs/STUDIO.md](../docs/STUDIO.md).
