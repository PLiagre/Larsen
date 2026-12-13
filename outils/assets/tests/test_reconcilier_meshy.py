"""Tests de la réconciliation d'une création Meshy restée sans réponse (code 10,
`submission_unknown`) : la chaîne retrouve la tâche que Meshy a créée, libère
l'opération quand il n'en a créé aucune, ou attend en disant pourquoi, sans
jamais recréer à l'aveugle. Le CLI est dicté : aucun appel réel."""

from __future__ import annotations

from datetime import datetime, timedelta, timezone
import json
from pathlib import Path

import pytest

from outils.assets import connecteurs
from outils.assets.reglages import charger

MAINTENANT = datetime(2026, 12, 13, 8, 47, tzinfo=timezone.utc)
OP = "larsen-brandr-ultime-238-b3b13c753f254dfa"
RESSOURCES = {"text-to-3d create": "text-to-3d.create", "rigging create": "rigging.create",
              "animations create": "animations.create"}


@pytest.fixture(autouse=True)
def _meshy_dicte(monkeypatch, tmp_path):
    monkeypatch.setenv("MESHY_BIN", "meshy")
    monkeypatch.setattr(connecteurs, "FICHIER_JETON_MESHY", tmp_path / "absent")
    monkeypatch.setattr(connecteurs, "_maintenant", lambda: MAINTENANT)


def _ms(quand: datetime) -> int:
    return int(quand.timestamp() * 1000)


def _iso(quand: datetime) -> str:
    return quand.isoformat(timespec="milliseconds").replace("+00:00", "Z")


def _tache(ident: str, genre: str, quand: datetime) -> dict:
    return {"id": ident, "type": genre, "status": "SUCCEEDED", "created_at": _ms(quand), "consumed_credits": 3}


def _operation(ident: str, ressource: str, quand: datetime, tache: str | None, etat: str = "accepted") -> dict:
    return {"operation_id": ident, "state": etat, "resource": ressource, "started_at": _iso(quand),
            "task_id": tache, "pid": 4242, "cli_version": "1.1.1"}


def _ok(resultat: dict) -> tuple[int, str, str]:
    return 0, json.dumps({"ok": True, "result": resultat, "error": None}), ""


def _valeur(argv: list[str], option: str) -> str:
    return argv[argv.index(option) + 1]


class MeshySansReponse:
    """Un CLI Meshy dicté dont une création est restée sans réponse : son
    journal la garde à l'état `started`, sans tâche, depuis `debut`, et chaque
    création qui rejoue son `--operation-id` rend le code 10 tant qu'elle n'est
    pas résolue. La liste des tâches du compte, la plus récente d'abord, dit ce
    que Meshy a vraiment créé ; les autres opérations du journal portent leurs
    tâches. Résolue avec une tâche, l'opération la rend sans rien recréer ;
    résolue comme non créée, elle crée une tâche neuve."""

    def __init__(self, *, debut: datetime, taches: list[dict], autres: tuple[dict, ...] = (),
                 ressource: str = "animations.create", operation: str = OP):
        self.operation = _operation(operation, ressource, debut, None, etat="started")
        self.taches = sorted(taches, key=lambda t: -t["created_at"])
        self.autres = [dict(o) for o in autres]
        self.appels: list[tuple[list[str], dict[str, str]]] = []
        self.pages: list[int] = []
        self.resolutions: list[list[str]] = []
        self.creees = 0

    def __call__(self, argv, cwd, env, delai):
        self.appels.append((argv, env))
        mots = argv[1:argv.index("--format")]
        commande = " ".join(mots[:2])
        if commande == "balance get":
            return _ok({"balance": 1000})
        ident = self.operation["operation_id"]
        if commande == "operations show":
            if mots[2] != ident:
                return 5, json.dumps({"ok": False, "error": {"code": "not_found", "message": mots[2]}}), ""
            return _ok({"operation": dict(self.operation), "root": "operations"})
        if commande == "operations list":
            return _ok({"operations": [*self.autres, dict(self.operation)]})
        if commande == "tasks list":
            assert _valeur(argv, "--sort-by") == "-created_at"
            taille, num = int(_valeur(argv, "--page-size")), int(_valeur(argv, "--page-num"))
            self.pages.append(num)
            return _ok({"data": self.taches[(num - 1) * taille:num * taille],
                        "has_more": num * taille < len(self.taches)})
        if commande == "operations resolve":
            self.resolutions.append(mots[2:])
            if "--task-id" in mots:
                self.operation |= {"state": "accepted", "task_id": _valeur(mots, "--task-id")}
            else:
                self.operation |= {"state": "not_submitted"}
            return _ok({"operation": dict(self.operation)})
        assert commande in RESSOURCES, commande
        if _valeur(argv, "--operation-id") == ident and self.operation["state"] == "started":
            return 10, json.dumps({"ok": False, "result": None, "error": {
                "code": "submission_unknown",
                "message": f"operation {ident} is recorded as started since {self.operation['started_at']}"}}), ""
        if _valeur(argv, "--operation-id") == ident and self.operation["state"] == "accepted":
            tache = self.operation["task_id"]
        else:
            self.creees += 1
            tache = f"neuve-{self.creees}"
        Path(_valeur(argv, "-o")).write_bytes(b"FBX-essai")
        return _ok({"task_id": tache, "task": {"id": tache, "status": "SUCCEEDED", "consumed_credits": 3}})


def _geste(sortie: Path) -> list[str]:
    return ["animations", "create", "--rig-task-id", "tache-rig", "--action-id", "238", "--wait",
            "--timeout", "3600", "-o", str(sortie), "--operation-id", OP]


def test_la_tache_que_meshy_a_creee_est_retrouvee_et_reprise_sans_rien_recreer(tmp_path):
    """Le défaut mesuré : le geste `ultime` de Brandr, coupé pendant sa création, attendait sans fin. Sa tâche
    est la seule du bon type créée à quelques secondes du début, qu'aucune autre opération ne porte."""
    debut = MAINTENANT - timedelta(hours=28, minutes=41)
    meshy = MeshySansReponse(
        debut=debut,
        taches=[
            _tache("t-ultime", "animate", debut + timedelta(milliseconds=184)),
            # Le geste d'avant, créé quelques secondes plus tôt : son opération le porte.
            _tache("t-course", "animate", debut - timedelta(seconds=6, milliseconds=400)),
            # Un modèle créé dans la même fenêtre, mais d'un autre type.
            _tache("t-modele", "text-to-3d", debut + timedelta(seconds=2)),
            _tache("t-rig", "rig", debut - timedelta(seconds=43)),
            _tache("t-hier", "animate", debut - timedelta(hours=10)),
        ],
        autres=(_operation("larsen-brandr-course", "animations.create", debut - timedelta(seconds=6, milliseconds=600),
                           "t-course"),
                _operation("larsen-brandr-rig", "rigging.create", debut - timedelta(seconds=43), "t-rig")),
    )
    sortie = tmp_path / "brandr@ultime.fbx"
    res = connecteurs.appeler_meshy(_geste(sortie), executeur=meshy, env={"MESHY_API_KEY": "jeton-essai"},
                                    cwd=tmp_path)

    assert meshy.resolutions == [[OP, "--task-id", "t-ultime"]]
    # La création rejouée rend la tâche résolue : son fichier est là, et rien n'a été recréé ni repayé.
    assert res["task"]["id"] == "t-ultime" and sortie.is_file() and meshy.creees == 0
    creations = [a for a, _ in meshy.appels if a[1:3] == ["animations", "create"]]
    assert len(creations) == 2 and all(_valeur(a, "--operation-id") == OP for a in creations)
    # Chaque lecture et la résolution passent par l'identifiant de la création.
    assert all(env == {"MESHY_API_KEY": "jeton-essai"} for _, env in meshy.appels)


def test_un_personnage_coupe_pendant_un_geste_se_livre_au_passage_suivant(tmp_path):
    """De bout en bout : le corps riggé est déjà rendu, le geste coupé se réconcilie, et le personnage se livre."""
    reglages = charger()
    debut = MAINTENANT - timedelta(hours=5)
    empreinte = connecteurs._empreinte({"tache": "tache-modele", "hauteur": 1.85, "squelette": reglages.meshy.squelette})
    bruts = tmp_path / "bruts"
    bruts.mkdir()
    (bruts / f"brandr-squelette-{empreinte}.fbx").write_bytes(b"FBX-corps")
    (bruts / f"brandr-squelette-{empreinte}.json").write_text(json.dumps({"tache": "t-rig"}), encoding="utf-8")
    op = connecteurs._id_operation("brandr", "ultime", "238", empreinte)
    meshy = MeshySansReponse(debut=debut, operation=op,
                             taches=[_tache("t-ultime", "animate", debut + timedelta(seconds=1))])
    res = connecteurs.rigger_et_animer_meshy("tache-modele", tmp_path / "sortie", "brandr", gestes={"ultime": 238},
                                             dossier_squelette=bruts, hauteur_m=1.85, reglages=reglages,
                                             executeur=meshy, fichier_jeton=tmp_path / "absent")
    assert meshy.resolutions == [[op, "--task-id", "t-ultime"]] and meshy.creees == 0
    assert [p.name for p in res.fichiers] == ["brandr.fbx", "brandr@ultime.fbx"]
    assert all(p.is_file() for p in res.fichiers)


def test_une_creation_jamais_arrivee_chez_meshy_est_liberee_apres_le_delai(tmp_path):
    """Aucune tâche autour du début, la liste relue jusqu'à passer ce moment, et le délai passé : l'opération est
    libérée, et la création rejouée repart."""
    reglages = charger().meshy
    debut = MAINTENANT - timedelta(minutes=reglages.reconcilier_absente_apres_min + 5)
    # 120 tâches créées depuis, une tâche qu'une autre opération porte, puis 130 plus anciennes : la fenêtre
    # tombe sur la deuxième page, et la troisième n'a pas à être lue.
    recentes = [_tache(f"r-{i}", "animate", debut + timedelta(seconds=60 + 5 * i)) for i in range(120)]
    anciennes = [_tache(f"a-{i}", "animate", debut - timedelta(minutes=1 + i)) for i in range(130)]
    portee = _tache("portee", "animate", debut + timedelta(seconds=1))
    meshy = MeshySansReponse(debut=debut, taches=[*recentes, portee, *anciennes],
                             autres=(_operation("larsen-autre", "animations.create", debut, "portee"),))
    sortie = tmp_path / "brandr@ultime.fbx"
    res = connecteurs.appeler_meshy(_geste(sortie), executeur=meshy, env={}, cwd=tmp_path)

    assert meshy.pages == [1, 2]
    assert meshy.resolutions == [[OP, "--not-created"]]
    assert res["task"]["id"] == "neuve-1" and meshy.creees == 1 and sortie.is_file()


def test_deux_taches_possibles_font_attendre_sans_rien_ecrire_et_l_attente_longue_se_signale(tmp_path):
    reglages = charger().meshy
    seuil = timedelta(hours=reglages.reconcilier_alerte_apres_h)

    def essayer(depuis: timedelta) -> connecteurs.OperationMeshyEnSuspens:
        debut = MAINTENANT - depuis
        meshy = MeshySansReponse(debut=debut, taches=[
            _tache("t-une", "animate", debut + timedelta(milliseconds=200)),
            _tache("t-autre", "animate", debut + timedelta(seconds=3)),
        ])
        with pytest.raises(connecteurs.OperationMeshyEnSuspens) as attente:
            connecteurs.appeler_meshy(_geste(tmp_path / "geste.fbx"), executeur=meshy, env={}, cwd=tmp_path)
        assert meshy.resolutions == [] and meshy.creees == 0
        assert not (tmp_path / "geste.fbx").exists()
        return attente.value

    court = essayer(seuil - timedelta(minutes=30))
    assert "t-une" in str(court) and "t-autre" in str(court) and OP in str(court)
    assert court.operation == OP and not court.alerte and not str(court).startswith("🚨")

    long = essayer(seuil + timedelta(minutes=30))
    assert long.alerte and str(long).startswith("🚨")
    # Le propriétaire lit de quoi trancher à la main.
    assert f"meshy operations resolve {OP} --task-id" in str(long)


def test_aucune_tache_trop_tot_ne_prouve_rien_et_l_asset_attend(tmp_path):
    reglages = charger().meshy
    debut = MAINTENANT - timedelta(minutes=reglages.reconcilier_absente_apres_min - 3)
    meshy = MeshySansReponse(debut=debut, taches=[_tache("t-hier", "animate", debut - timedelta(hours=20))])
    with pytest.raises(connecteurs.OperationMeshyEnSuspens, match="trop tôt") as attente:
        connecteurs.appeler_meshy(_geste(tmp_path / "geste.fbx"), executeur=meshy, env={}, cwd=tmp_path)
    assert meshy.resolutions == [] and meshy.creees == 0
    assert f"{reglages.reconcilier_absente_apres_min} min" in str(attente.value)


def test_une_creation_sans_identifiant_d_operation_n_est_pas_reconciliee(tmp_path):
    """Sans `--operation-id`, rien ne relie la création à une tâche : l'asset attend, sans rien lire de plus."""
    vus: list[list[str]] = []

    def executeur(argv, cwd, env, delai):
        vus.append(argv)
        return 10, json.dumps({"ok": False, "error": {"code": "submission_unknown", "message": "?"}}), ""

    with pytest.raises(connecteurs.ConnecteurIndisponible, match="pas relancée à l'aveugle") as attente:
        connecteurs.appeler_meshy(_geste(tmp_path / "geste.fbx")[:-2], executeur=executeur, env={}, cwd=tmp_path)
    assert not isinstance(attente.value, connecteurs.OperationMeshyEnSuspens) and len(vus) == 1
