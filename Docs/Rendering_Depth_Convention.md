# Convention de profondeur (rendu)

## Comment le jeu trie ce qu'il dessine

- Pipeline : URP **Renderer 2D**, une seule *sorting layer* (`Default`), caméra orthographique qui regarde vers +Z
  (un Z plus petit est plus proche de la caméra).
- Les salles et les machines sont des **meshes opaques** (shader Lit, alpha clip, `ZWrite` activé).
  Les sprites (robots, cubes, joueur, chiffres) **ne font que le test de profondeur**.
- Conséquence : *l'ordre de tri (order in layer) ne suffit pas*. Un sprite placé derrière un mesh de salle ou de
  machine est caché quel que soit son ordre. Deux meshes opaques sur **le même plan** se battent pour le depth
  buffer (z-fighting) : l'un mange une partie de l'autre selon l'ordre de dessin.

Les salles sont construites à plat (plan XZ local) puis tournées de -90° autour de X dans les niveaux :
**Y local de la salle = vers la caméra** (Y local +0,35 = Z monde -0,35).

## Profondeurs (Y local de la salle)

| Couche | Profondeur | Exemples |
|---|---|---|
| Fond lointain | -5 | `RoomBackground` |
| Portes fermées (vues par les ouvertures du mur) | -0,1 | panneaux des portes |
| Mur de la salle | 0 | mesh racine `ROOM_*` |
| Décors / machines | 0,001 à 0,25 | écrans de stats (0,02), collecteur de cubes (0,1), spawns (≈0,2) |
| Acteurs : robots, cubes, joueur | ≈ 0,35 | waypoints, `SceneDepth.ActorOffsetFromWall` |
| Premier plan | > 0,35 | four (0,4), panneau de porte ouvert gauche (0,39) |

Règles :

1. Aucun mesh opaque exactement sur le plan du mur : au moins 0,001 devant.
2. Deux pièces d'une même machine qui se recouvrent ne partagent jamais la même profondeur :
   le fond est derrière (ex. `CubeCollectorBackground` à -0,005 sous l'art du collecteur).
3. Tout ce qui apparaît à l'exécution (robot, cube) prend la **profondeur acteurs** :
   `SceneDepth.InFrontOf(zDuPointDeSpawn, SceneDepth.ActorOffsetFromWall)`, jamais le Z d'un point collé au mur.
4. L'*order in layer* ne sert qu'à départager des sprites entre eux (ex. chiffres des écrans à 5).
5. Tout art visible doit être sur un **layer rendu par la caméra du jeu** (`Default Main Camera`). Les layers
   `MapPreview` (9), `Ground` (10) et `RewardTrigger` (14) ne sont pas dans son *culling mask* : un mesh posé dessus
   est invisible en jeu. C'était la cause du bac du collecteur de cubes invisible dans `ROOM_End` (salle du boss) :
   le prefab était sur `RewardTrigger`, seules `ROOM_Start` et `ROOM_CubeCollector` le surchargeaient en `Default`.
6. Les **waypoints** (`RoomWaypoint`, points d'intérêt), les ancres du laboratoire et les points de spawn/repos du
   Worker Collector sont à **0,35**, devant tout l'art des machines. Ils étaient à 0,1057 : les robots apparaissaient
   derrière les machines et les toboggans de spawn (≈0,2), et les cubes de couleur du labo derrière le collecteur.
7. Un objet tenu prend la profondeur de la main qui le tient (`CubePickup.OnGrab`) et la garde quand il est lâché.
8. La trappe du collecteur de robots (`SpawnRobotCollector`, ≤ 0,005) est un décor de mur : toute machine est devant
   (la machine Worker est passée de 0,003 à 0,03).
9. Ce qui doit suivre le dessin déformé d'une salle (`WarpMeshXYSkew`) se colle au mesh qui porte la déformation :
   `WarpSurfaceFollower` pour un point fixe (ex. la prise murale, collée au mur de la salle et non au corps de la
   machine), `WarpSurfaceSampler` pour un point mobile (ex. le cube sur le tapis du garage). Un objet mobile n'est
   jamais enfant d'un point `MoveWithPlayerPosition` : ce point saute à sa place de base quand le joueur quitte sa zone.

## Outils

- `Cowboya > Rendering > Audit Room Depth` écrit `Logs/CI/room-depth-audit.txt` : profondeur, ordre, matériau de chaque
  renderer des salles, avec les drapeaux `COPLANAR` (sur le mur), `BEHIND` (derrière le mur) et `PAIR` (deux meshes
  opaques sur le même plan qui se recouvrent).
- `RenderDepthConventionTests` (Edit Mode) protège les règles 1 et 3 et les cas corrigés ;
  `DisplayDepthFixesTests` protège les règles 6 à 9 (lot 1 de `Docs/A_Corriger.md`).

## Points encore ouverts (relevés par l'audit, non modifiés)

- `PAIR` restants : `SecurityAlarm` et le spawn du collecteur de robots (0,001), `Furnace`/`FurnaceTop`,
  `UpgradeStatsMachine`/`Tube`/`Head` (la tête gère sa profondeur en jeu), lumières gauche/droite des lifts.
  Les zones opaques ne se recouvrent peut-être pas réellement : à vérifier à l'œil avant de les décaler.
- `GarageCubeConveyorController` crée ses cubes à Z monde -0,01, donc derrière le fond du garage (0,02). Le panneau
  du garage (porte) doit rester devant les cubes : à régler avec l'art (entre le fond et le panneau). Un cube que
  le joueur prend sur ce tapis passe maintenant à la profondeur de sa main (règle 7).
