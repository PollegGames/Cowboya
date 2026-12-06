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
| Junks (panneaux posés contre le mur) | 0,0005 | `SceneDepth.BackPropOffset`, appliqué par `JunkPickup` |
| Décors du mur | 0,001 à 0,005 | trappe du collecteur de robots (`SpawnRobotCollector`), alarme |
| Prise murale, puis câble des machines | 0,006, puis 0,008 | `SceneDepth.SocketOffset` / `CableOffset`, comptés depuis le mur |
| Cubes du tapis de la salle Work | 0,015 | entre le tapis (0,001) et la machine Worker (0,03), `SceneDepth.ConveyorCubeOffset` |
| Machines | 0,01 à 0,25 | écrans de stats (0,02), machine Worker (0,03), collecteur de cubes (0,05 en jeu, `SceneDepth.CollectorTrayOffset`), Rest et distributeur (0,2) |
| Acteurs : robots, cubes | ≈ 0,35 | waypoints, `SceneDepth.ActorOffsetFromWall` |
| Premier plan | > 0,35 | four (0,4), panneau de porte ouvert gauche (0,39) |
| Joueur | ≈ 1 | le puppet est 1 unité devant la racine du joueur |

Toutes ces valeurs sont des constantes de `SceneDepth` (`Assets/Scripts/Misc/Visual/SceneDepth.cs`) ; ce qui
dépend du mur le retrouve avec `SceneDepth.TryGetRoomWallZ` (racine de la salle, qui porte le `RoomManager`).

## Ordre de tri des sprites (*order in layer*)

Les sprites n'écrivent pas la profondeur : entre deux sprites qui se recouvrent, c'est l'ordre le plus haut qui
passe devant, quel que soit leur Z. Bandes retenues (`SceneSorting`, `Assets/Scripts/Misc/Visual/SceneSorting.cs`) :

| Bande | Ordre | Contenu |
|---|---|---|
| Monde | 0 à 20 | robots, cubes, batteries de la vitrine du distributeur (5), chiffres des écrans (5), marqueur allié (10) |
| Joueur | 50 à 70 | tout le puppet du joueur (+50, appliqué par `PlayerMovementController.Awake`) |
| Objet tenu par le joueur | 80 | `SortingGroup` ajouté par `CowboyGrabController` pendant la prise |
| Murs autour des salles | 100 | sprites `Floors/*` de chaque salle : seuls à passer devant le joueur |

Le joueur est ainsi l'élément le plus visible de la toile (A_Corriger 25 : les batteries de la vitrine, ordre 5,
passaient devant sa main, son bras et ses pieds, ordres 2 à 4).

Règles :

1. Aucun mesh opaque exactement sur le plan du mur : au moins 0,001 devant.
2. Deux pièces d'une même machine qui se recouvrent ne partagent jamais la même profondeur :
   le fond est derrière (ex. `CubeCollectorBackground` à -0,005 sous l'art du collecteur).
3. Tout ce qui apparaît à l'exécution (robot, cube) prend la **profondeur acteurs** :
   `SceneDepth.InFrontOf(zDuPointDeSpawn, SceneDepth.ActorOffsetFromWall)`, jamais le Z d'un point collé au mur.
   Les alliés recréés au début d'un niveau à côté du joueur prennent la profondeur acteurs de la salle la plus
   proche (`SceneDepth.TryGetActorZNear`), pas le Z de la racine du joueur (le plan du mur dans `Level_1`).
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
10. Les **junks** sont posés contre le mur (0,0005), derrière la trappe du collecteur et toutes les machines.
    Tenus, ils prennent la profondeur de la main ; lâchés, ils retournent contre le mur (`JunkPickup`).
11. Le **câble et la prise** d'une machine sont comptés depuis le mur (0,008 et 0,006), jamais depuis le corps de la
    machine : toute machine passe devant, y compris le distributeur de batteries placé à côté de la machine Rest
    (les deux sont à 0,2). Le câble ne passe jamais devant sa propre machine.
12. Un élément de **premier plan relié au plafond** (tuyau de la Furnace) : la machine ne se déforme pas, le haut du
    tuyau (`FurnaceTop`, mesh et matériau à part) suit le point du mur déformé sous lui, et la partie tuyau du dessin
    de la machine se plie entre les deux (`WarpCeilingPipe` ; hauteurs réglables dans l'inspecteur, en pixels).
13. Ordre de tri des sprites : voir les bandes ci-dessus. Un sprite de décor ne dépasse pas 20 ; seuls les murs
    autour des salles (100) passent devant le joueur.
14. Le **collecteur de cubes** (panneau et bac, `CubeCollectorBackground` des salles Start, CubeCollector et End)
    est placé au démarrage à `SceneDepth.CollectorTrayOffset` (0,05) devant le mur par `CollectorTrayDepth` : bien en
    arrière, derrière tous les acteurs (0,35). Robots, cubes et boss passent toujours devant, jamais derrière
    (l'ancien réglage à 0,4 cachait le boss derrière le bac). Les valeurs des prefabs
    (0,005 à 0,1, vues par l'audit) ne servent plus qu'en Edit Mode. Le collecteur de cubes de couleur du labo
    (point 5 du lot 1) est une autre machine, non concernée.
15. Le **tapis de la salle Work** et ses cubes passent derrière la machine Worker : `CubeConveyorController` pose
    ses cubes à `SceneDepth.ConveyorCubeOffset` (0,015) devant le mur (option `carryCubesBehindMachines`). Un cube
    qui quitte le tapis sans être tenu (`DetachCube`) revient à la profondeur acteurs. Une `NoGrabZone` (prefab
    `Prefabs/Map/Basic/NoGrabZone`, réutilisable) couvre la machine : le joueur n'y prend pas les cubes, le Worker
    et le levier restent faciles à attraper (`NoGrabZoneTests`).

## Outils

- `Cowboya > Rendering > Audit Room Depth` écrit `Logs/CI/room-depth-audit.txt` : profondeur, ordre, matériau de chaque
  renderer des salles, avec les drapeaux `COPLANAR` (sur le mur), `BEHIND` (derrière le mur) et `PAIR` (deux meshes
  opaques sur le même plan qui se recouvrent).
- `RenderDepthConventionTests` (Edit Mode) protège les règles 1 et 3 et les cas corrigés ;
  `DisplayDepthFixesTests` protège les règles 6 à 9 (lot 1 de `Docs/A_Corriger.md`) ;
  `DepthLayerOrderTests` et `MachinePowerCableTests` protègent les règles 10 à 13 (lot A).

## Points encore ouverts (relevés par l'audit, non modifiés)

- `PAIR` restants : `SecurityAlarm` et le spawn du collecteur de robots (0,001), `Furnace`/`FurnaceTop`
  (le haut du tuyau se décale avec le plafond, ils ne restent donc pas superposés),
  `RestingDesk`/`BatteryMachine` (0,2, côte à côte sans se recouvrir),
  `UpgradeStatsMachine`/`Tube`/`Head` (la tête gère sa profondeur en jeu), lumières gauche/droite des lifts.
  Les zones opaques ne se recouvrent peut-être pas réellement : à vérifier à l'œil avant de les décaler.
- `GarageCubeConveyorController` crée ses cubes à Z monde -0,01, donc derrière le fond du garage (0,02). Le panneau
  du garage (porte) doit rester devant les cubes : à régler avec l'art (entre le fond et le panneau). Un cube que
  le joueur prend sur ce tapis passe maintenant à la profondeur de sa main (règle 7).
