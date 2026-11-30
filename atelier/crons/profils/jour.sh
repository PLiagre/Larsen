# Le profil du jour : la cadence réelle, sur le VPS, avec de vrais agents.
#
# Un profil répond à deux questions, et à rien d'autre : quels rôles à cette
# minute, quel réveil ensuite. Il ne lance rien — le répartiteur s'en charge.
# Les heures sont celles de Paris (lib.sh pose TZ).
#
# Le pilote passe toutes les deux minutes, jour et nuit : un tour n'invoque
# qu'un agent, et un tour qui tourne encore fait passer le suivant (verrou).
# Un tour sans agent ne coûte que quelques lectures de GitHub ; à dix
# minutes, chaque étape d'un lot en attendait cinq en moyenne.
# Le journal s'écrit à 07:15 ; la veille regarde les outils à 06:45, avant
# tout le monde. La démo se regarde toutes les dix minutes, jour et nuit :
# elle ne part que si l'étape n'a plus aucun lot ouvert et n'a pas encore sa
# note, et une étape finie un mardi se joue donc le mardi. Chaque regard fait
# un pas : figer le build, envoyer le testeur au PC, le renvoyer s'il attend
# l'écran, poser la note quand il a rendu son verdict. Ces minutes sont
# impaires : elles ne tombent jamais sur un tour du pilote.

# La chaîne secondaire d'assets (`studio`) se réveille toutes les dix minutes
# aux minutes :07, :17, :27, :37, :47, :57 — jamais sur la même minute que
# `pilote`, `demo`, `veille` ou `journal`.

PAS_DU_PILOTE=2

roles_du_moment() {
  local quand="${1:-}" minute
  minute="${quand#*:}"
  [[ "$minute" =~ ^[0-9]+$ ]] || return 0
  [[ "$quand" == "06:45" ]] && printf 'veille\n'
  [[ "$quand" == "07:15" ]] && printf 'journal\n'
  (( 10#$minute % 10 == 3 )) && printf 'demo\n'
  (( 10#$minute % 10 == 7 )) && printf 'studio\n'
  (( 10#$minute % PAS_DU_PILOTE == 0 )) && printf 'pilote\n'
  # Une minute sans réveil n'est pas une erreur : sans ce `return`, la
  # fonction rendrait le code du dernier test.
  return 0
}

prochain_reveil() {
  local quand="${1:-}" heure minute suivante
  heure="${quand%%:*}"
  minute="${quand#*:}"
  [[ "$minute" =~ ^[0-9]+$ ]] || return 0
  suivante=$(( (10#$minute / PAS_DU_PILOTE + 1) * PAS_DU_PILOTE ))
  if (( suivante > 59 )); then
    printf '%02d:00 pilote\n' $(( (10#$heure + 1) % 24 ))
  else
    printf '%s:%02d pilote\n' "$heure" "$suivante"
  fi
}
