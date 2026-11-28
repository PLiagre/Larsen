# Les règles du jeu

Ce que le jeu fait, tel que le code le joue : chaque règle, et ses chiffres.
[VISION.md](VISION.md) dit ce que le jeu doit devenir ; ce fichier dit ce
qu'il fait aujourd'hui. Un lot qui change une règle met ce fichier à jour
dans la même PR, et un test juge la règle écrite ici.

Aucun code n'existe encore : seules figurent les règles que la vision pose
et qu'aucun lot n'a le droit de contredire. Chaque lot ajoute sa section.

## Les règles qui ne se négocient pas

1. **Le temps se lit sur l'horloge audio.** Jamais sur les images, jamais
   sur l'horloge du système : une image en retard ne décale pas la musique.
2. **Le tempo récompense et ne punit jamais.** Un geste sur le temps reçoit
   un bonus. Un geste hors du temps part quand même, avec son effet normal :
   aucun malus, aucune action annulée.
3. **Une action part quand le bouton est pressé.** Elle n'attend pas le
   temps suivant.
4. **Aucun bonus chiffré n'est sans plafond.**
5. **Un chiffre de réglage vit dans une donnée**, pas dans le code : une
   fenêtre, un bonus, une durée, un seuil.
6. **La couleur du danger ne sert qu'aux attaques ennemies.**
7. **Tout signal du temps existe aussi sans le son.**

## Les sections à venir

Chacune est écrite par le lot qui pose la règle : l'horloge du morceau, le
héros, le jugement du temps, les ennemis, la défense, le combo et les
couches, les salles, le butin.
