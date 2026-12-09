# Le profil du jour : la cadence réelle, sur le VPS, avec de vrais agents.
#
# Un profil répond à deux questions, et à rien d'autre : quels rôles à cette
# minute, quel réveil ensuite. Il ne lance rien — le répartiteur s'en charge.
# Les heures sont celles de Paris (lib.sh pose TZ).
#
# Le pilote passe à chaque minute que personne d'autre ne prend, jour et
# nuit : un tour n'invoque qu'un agent, et un tour qui tourne encore fait
# passer le suivant (verrou). Un tour sans agent ne coûte que quelques
# lectures de GitHub ; à deux minutes, chaque geste d'un lot (une étape, la
# relecture, la fusion) en attendait une en moyenne, dix par lot.
# Le journal s'écrit à 07:15 ; la veille regarde les outils à 06:45, avant
# tout le monde. La démo se regarde toutes les dix minutes, jour et nuit :
# elle ne part que si l'étape n'a plus aucun lot ouvert et n'a pas encore sa
# note, et une étape finie un mardi se joue donc le mardi. Chaque regard fait
# un pas : figer le build, envoyer le testeur au PC, le renvoyer s'il attend
# l'écran, poser la note quand il a rendu son verdict. Le répartiteur lance
# les rôles d'une minute l'un après l'autre : le pilote laisse donc aux
# autres leurs minutes, pour ne jamais attendre derrière l'un d'eux.

# La chaîne secondaire d'assets (`studio`) se réveille toutes les dix minutes
# aux minutes :07, :17, :27, :37, :47, :57 — jamais sur la même minute que
# `pilote`, `demo`, `veille` ou `journal`.

# Les rôles qui ont leur minute à eux ; vide quand la minute est au pilote.
_autres_roles() {
  local quand="${1:-}" minute
  minute="${quand#*:}"
  [[ "$quand" == "06:45" ]] && printf 'veille\n'
  [[ "$quand" == "07:15" ]] && printf 'journal\n'
  (( 10#$minute % 10 == 3 )) && printf 'demo\n'
  (( 10#$minute % 10 == 7 )) && printf 'studio\n'
  # Une minute sans réveil n'est pas une erreur : sans ce `return`, la
  # fonction rendrait le code du dernier test.
  return 0
}

roles_du_moment() {
  local quand="${1:-}" minute autres
  minute="${quand#*:}"
  [[ "$minute" =~ ^[0-9]+$ ]] || return 0
  autres="$(_autres_roles "$quand")"
  if [[ -n "$autres" ]]; then
    printf '%s\n' "$autres"
  else
    printf 'pilote\n'
  fi
}

# La prochaine minute du pilote après `quand` : la suivante que personne
# d'autre ne prend.
prochain_reveil() {
  local quand="${1:-}" heure minute pas
  heure="${quand%%:*}"
  minute="${quand#*:}"
  [[ "$heure" =~ ^[0-9]+$ && "$minute" =~ ^[0-9]+$ ]] || return 0
  heure=$(( 10#$heure )); minute=$(( 10#$minute ))
  for pas in 1 2 3 4 5; do
    minute=$(( minute + 1 ))
    if (( minute > 59 )); then
      minute=0
      heure=$(( (heure + 1) % 24 ))
    fi
    quand="$(printf '%02d:%02d' "$heure" "$minute")"
    if [[ -z "$(_autres_roles "$quand")" ]]; then
      printf '%s pilote\n' "$quand"
      return 0
    fi
  done
  return 0
}
