# À corriger — liste du 2026-12-03

Liste seulement, rien n'est encore corrigé. Regroupée en lots qui ne touchent pas les mêmes fichiers.

## Lot 1 — Affichage et profondeur
1. **Tapis des cubes blancs** : les points d'apparition des cubes n'ont plus le `MoveWithPlayerPosition` (ou `WarpSurfaceFollower`). Ils ne suivent plus l'image du tapis, et les cubes apparaissent à côté.
2. **Cubes derrière le garage** : un cube posé par un Worker s'affiche bien devant le garage quand le joueur le prend. Un cube pris par le joueur directement sur le tapis s'affiche derrière. Il faut que le cube tenu prenne toujours la profondeur « acteurs ».
3. **Prise murale** : son mesh doit suivre la salle à laquelle elle appartient. Elle reste à l'ancienne place (capture : prise ✗ en haut, bonne place ✓ plus bas).
4. **Cubes de couleur hors de la salle** : leur affichage bascule quand le joueur passe dans la salle voisine, et le cube s'affiche complètement hors de la pièce (capture : cube bleu ✗ à droite, bonne place ✓ à gauche).
5. **Collecteur de cubes de couleur** : il doit être plus en arrière que les cubes de couleur, sinon un cube reste caché derrière.
6. **Robots qui apparaissent derrière les machines** : ils doivent apparaître à la profondeur « acteurs ».
7. **Robot collecteur visible quand une machine Worker est éteinte** : son point d'apparition se voit.
8. *Vu sur les captures* :
   - un panneau marron s'affiche par-dessus la machine Worker (✗) ;
   - des cubes traînent au sol à gauche du garage (✗) ;
   - un panneau orange d'alerte est entouré, ce qui reste à préciser ;
   - le rectangle vert fluo du grab apparaît encore (barre verte sur le collecteur).

## Lot 2 — Machines Worker et Rest
9. **Machine Worker éteinte** : des cubes apparaissent quand même, environ 6 d'un coup.
10. **2 Workers sur la même machine Worker** : un slot ne doit avoir qu'un seul Worker.
11. **Machine Rest éteinte** : les robots ne quittent pas tous la machine. Ils devraient tous partir.
12. **Security Guard qui rallume la machine Rest** : il l'a rallumée alors qu'il était lui-même au repos, après que les 2 machines Worker et la machine Security avaient été éteintes. Il ne devrait pas pouvoir le faire dans cet état.

## Lot 3 — Distributeur de batteries
13. **Lumière** : seuls les boutons 1 à 4 doivent s'allumer quand le joueur essaie de les attraper, pas les batteries de la vitrine.

## Lot 4 — Lift
14. **Pas assez fort** : mettre une poussée vraiment plus forte, puis une force contraire en haut pour empêcher de monter trop haut, au-delà de l'étage.

## Lot 5 — Boss
15. **Boss solide** : on ne doit pas pouvoir traverser le Boss quand on le grab, contrairement aux autres robots.
16. **Pas de ragdoll** : le Boss ne doit pas devenir ragdoll. Ça ne concerne que le Boss.
17. **Boss apparu dans la salle Worker** : il est apparu d'un coup dans la salle Worker pendant que le joueur allait vers la salle du Boss.

## Lot 6 — Alliés
18. **Pas de collision avec le joueur** : un Worker allié doit pouvoir passer à travers le joueur. Pas de physique entre les alliés et le joueur.
19. **Alliés gardés toute la run** : ils disparaissent au niveau suivant. Ils doivent rester avec le joueur jusqu'à la fin de la run.

## Lot 7 — Niveaux
20. **Alarme de l'usine remise à zéro** : si le joueur l'a déclenchée, elle se déclenche encore au niveau suivant. À chaque niveau, l'alerte doit revenir à la normale.

---

# À corriger — liste du 2026-12-05

Liste seulement, rien n'est encore corrigé.

## Lot A — Profondeur et affichage
21. **Tuyau de la Furnace** : le haut du tuyau doit suivre le mesh du background (plafond). Piste : séparer en 2 matériaux/meshes, un pour la machine, un pour le tuyau, comme le câble et la prise murale.
22. **Junks devant le spawn du robot collecteur** : les junks apparaissent derrière le spawn du collecteur. Les panneaux doivent être très en arrière dans la toile, près du background.
23. **Cubes posés par le Worker** : ils n'ont pas le `MoveWithPlayerPosition` et ne suivent donc pas le background du garage, là où ils doivent être.
24. **Câble et prise** : la machine de batteries doit être devant son câble et sa prise. De manière générale, câble et prise vont en arrière dans la toile, aussi par rapport à la machine Rest.
25. **Joueur au premier plan** : le joueur doit être l'élément le plus visible de la toile (vu derrière le distributeur de batteries), hormis les murs qui entourent les salles.
26. **Worker allié devant le collecteur de cubes** : en mode allié, le Worker semble s'afficher devant le collecteur.

## Lot B — Spawns
27. **Cubes blancs** : ils n'apparaissent pas au bon endroit. Ils doivent suivre la zone orange de la capture (devant le garage, en bas à droite de l'ouverture).
28. **Robot collecteur dans la salle du Boss** : en ajouter un.

## Lot C — Grab et joueur
29. **Grab décalé** : l'objet attrapé (prise, cubes, etc.) est tenu loin de la vraie position de la main du joueur.
30. **Pas de grab du cube dans la zone de la machine Worker** : le cube reste derrière sur le conveyor ; quand on essaie d'éteindre la machine, on attrape le cube sans le savoir.
31. **Mode faint** : les bras restent actifs et suivent encore la visée vers le haut. Les désactiver pour qu'ils tombent aussi en ragdoll.

## Lot D — Visuel machines
32. **Engrenages** : agrandir leur taille.

## Lot E — IA des robots
33. **Rôle des Workers** : aller chercher des cubes (couleur ou blancs) et les amener au collecteur de cubes de la salle de départ. Au labo, ils ne font rien.
34. **Rôle des Security** : aller éteindre les machines.
35. **Ordre d'apparition** : d'abord les spawns (machines/points), ensuite les Security, enfin les Workers.
