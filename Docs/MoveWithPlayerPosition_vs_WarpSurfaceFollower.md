# MoveWithPlayerPosition vs WarpSurfaceFollower — audit

Branche `tourB`, 2026-11-25. Il s'agit d'une investigation seulement : aucun script, prefab ou scène n'a été modifié.

Question posée : peut-on remplacer les `MoveWithPlayerPosition` existants (objets visuels ou points sans MeshRenderer qui doivent bouger avec les murs) par le nouveau `WarpSurfaceFollower`, comme on vient de le faire pour la machine à cubes colorés ?

**Réponse courte : on peut en remplacer quelques-uns, pas tous.** `WarpSurfaceFollower` convient aux points **statiques** posés sur un mesh qui porte un `WarpMeshXYSkew`. Il ne convient pas aux objets que le gameplay déplace (déchets sur les tapis, junk lâchés au sol). Cela représente 15 composants sur 33. Les 7 points de spawn ou de sortie de machines sont candidats, mais pour eux le remplacement **change le comportement visible** (voir §4). Les 11 composants restants sont déjà désactivés. Il faut donc valider chaque cas à l'œil en Play mode. Ce n'est pas un simple échange de composant.

---

## 1. Ce que fait chaque script

### `WarpMeshXYSkew` (`Assets/Scripts/Misc/Visual/WarpMeshXYSkew.cs`)
- `Start` : clone le `sharedMesh` (une instance par objet), mémorise les vertices d'origine et marque comme « bord » les vertices dont le X ou le Z local vaut le min ou le max du mesh.
- `Update` : `local = InverseTransformPoint(PlayerViewPoint.GetPosition(tête))`, puis
  `offsetX = clamp(-local.x * warpFactorX, ±maxWarpX)` et `offsetZ = clamp(-local.z * warpFactorZ, ±maxWarpZ)`.
  Chaque vertex **intérieur** reçoit `v.x -= offsetX`, `v.z -= offsetZ` : c'est une **translation uniforme** vers le joueur. Les vertices de bord restent épinglés.
- Tous les warps du projet utilisent les mêmes réglages : `warpFactor = (0.35, 0.3)` et `maxWarp = (7.5, 1.5)`. Le décalage atteint donc sa limite quand le joueur est à 21.43 u en X ou à 5 u en Z (local) de **l'origine du mesh**.
- Les quads « pièce entière » des rooms et des machines (68 vertices) forment tous la même grille :
  - colonnes X : **-22.85** | -14.78 | -5.49 | 4.00 | 13.50 | **21.41** ;
  - lignes Z : **-5.53** | -4.05 / -4.02 / -3.87 | 2.03 / 2.07 / 2.40 | **3.59** (en gras, les bords épinglés).

  Conséquence : dans la zone intérieure (X ≈ [-14.78 ; 13.50], Z ≈ [-3.87 ; 2.03]), tout point bouge de la translation pleine. Dans l'anneau de triangles de bord, le déplacement décroît linéairement jusqu'à 0.

### `MoveWithPlayerPosition` (`Assets/Scripts/Misc/Visual/MoveWithPlayerPosition.cs`)
- En `LateUpdate`, il calcule l'écart joueur − centre dans l'espace du **parent**. Le centre est `trackingCenter`, ou à défaut **la position initiale de l'objet**. La position du joueur est le même point lissé `PlayerViewPoint` que celui du warp.
- Il normalise cet écart par `horizontalRange` / `verticalRange`, le borne à [-1 ; 1], puis le multiplie par `maxLeft/maxRight/maxDown/maxUp` (asymétrie possible, inversion possible). Il déplace ensuite `localPosition` dans le plan `XY` ou `XZ` du parent.
- Options gameplay utilisées par le code :
  - `activationZone` : bouge seulement si le joueur est dans la zone, sinon revient à la base ;
  - `SetBaseLocalPosition` / `RebaseLocalPosition` / `SetExternalBaseControl` : un système externe (tapis à déchets) pilote la base ;
  - `smoothTime` : désactivé quand `followsSharedViewPoint` est vrai (valeur par défaut, y compris sur les prefabs sérialisés avant l'ajout du champ).
- C'est une **approximation paramétrique** du warp. Elle reproduit exactement le warp seulement si toutes ces conditions sont réunies :
  1. le centre est l'origine du mesh warpé ;
  2. le plan est `XZ` sous un parent tourné comme la room (ou `XY` sous un parent remis à plat) ;
  3. `range = max / warpFactor`, soit 21.43 / 5 ;
  4. `max = maxWarp`, soit 7.5 / 1.5 ;
  5. l'objet est dans la zone intérieure du quad.

### `WarpSurfaceFollower` (`Assets/Scripts/Laboratory/WarpSurfaceFollower.cs`, nouveau, pas encore commité)
- Il colle l'objet à un point du mesh déformé, défini par un triangle (a, b, c) et des poids barycentriques, plus un `worldOffset` constant (par exemple vers la caméra).
- `Bind(surface, a, b, c, poids, verticesNonDéformés)` doit être appelé **en édition** avec les vertices **non déformés**. Le seul appelant aujourd'hui est `ColorCubeMachine.Glue`, à travers sa classe privée `TextureCanvas` : celle-ci retrouve le triangle à partir d'une **fraction de texture** (UV + tiling/offset du matériau), parce que la machine place ses éléments sur le dessin.
- En `LateUpdate` (ordre -50), il relit les vertices du mesh (`GetVertices`, mis en cache **par mesh et par frame**) et **écrase `transform.position`** (en monde).
- Il est exact partout, y compris dans l'anneau de bord, et sans aucun réglage. En contrepartie, la position de l'objet lui appartient entièrement.

---

## 2. Inventaire des usages

Le GUID du script est `c41349063de74355b6db676cab955f72`. Il apparaît dans 16 prefabs et **aucune scène**. Les scènes ne contiennent que des instances de rooms, sans override des champs de MWP. Le seul override trouvé concerne des junks posés dans `ROOM_Furnace`, avec des valeurs identiques à celles du prefab.

Abréviations des tableaux : MWP = `MoveWithPlayerPosition`, hR/vR = `horizontalRange`/`verticalRange`, L/R/D/U = `maxLeft`/`maxRight`/`maxDown`/`maxUp`, `zone` = `activationZone`, RM = `roomManager`. La colonne « plan » donne la valeur sérialisée. `(XY)` signifie que le champ est absent du fichier et prend donc sa valeur par défaut, XY.

### A. Objets mobiles (junk) — 8 composants

| Prefab | Objet | Réglages | Mesh warpé |
|---|---|---|---|
| `IntereableObjects/Junk_1..8` | racine `Junk_n` (Rigidbody2D, Collider, JunkPickup) | plan (XY), hR 45, vR 20, L/R 0/0, D/U 5/5, smooth 0.1, sans zone ni RM | aucun (objet physique libre) |

Ces junks sont instanciés par `SpawnGarbageController` (qui **désactive** le MWP), par `JunkTransporter` (qui lui donne un RM, puis `SetBaseLocalPosition`) et par `JunkController` (`RebaseLocalPosition` + `SetExternalBaseControl(true)`). Des instances sont aussi posées à la main dans `ROOM_Furnace` et `ROOM_Junks`.

### B. Points de trajet des tapis à déchets — 7 composants

| Prefab (room) | Objet | Réglages | Mesh warpé |
|---|---|---|---|
| `JunkController` (dans `ROOM_Junks`, rotation identité ⇒ parent dans le repère tourné de la room) | `RightPoint` (25.41, -0.81, 0) | (XY), hR 45, vR 20, L/R 15/0, D/U 5/5, zone = JunkController | aucun warp dans le prefab ; le quad de `ROOM_Junks` |
| | `LeftPoint` (-20.44, -0.81, 0.26) | (XY), 45/20, L/R 0/15, D/U 5/5 | idem |
| | `MidPoint` (3.2, -0.81, 0) | (XY), 45/20, L/R 1/1, D/U 5/5 | idem |
| `JunkTransporter` (dans `ROOM_Furnace`, rotation +90° X ⇒ parent remis à plat) | `RightPoint` (25.41, -1.26, 0.1) | (XY), hR 40, vR 15, L/R 15/0, D/U 3/3, zone = JunkTransporter | aucun warp dans le prefab ; le quad de `ROOM_Furnace` |
| | `LeftPoint` (-20.44, -1.26, 0.1) | (XY), 40/15, L/R 0/15, D/U 3/3 | idem |
| | `MidPointRight` (6.19, -1.26, 0.1) | (XY), 5/5, L/R 1/1, D/U 3/3 | idem |
| | `MidPointLeft` (0.01, -1.26, 0.1) | (XY), 5/5, L/R 1/1, D/U 3/3 | idem |

### C. Points de spawn / sortie des machines — 7 composants

| Prefab (room) | Objet | Réglages | Mesh warpé |
|---|---|---|---|
| `ConveyorGarageWork` (dans `ROOM_Conveyor`, rotation identité) | `LeftSpawnPoint` (-22.74, 0, -1.03) | (XY), hR 45, vR 20, L/R 0/15, D/U 5/5, zone = ConveyorGarageWork | **oui** : le quad `ConveyorGarageWork` lui-même |
| | `RightSpawnPoint` (21.41, 0, -1.03) | (XY), 45/20, L/R 15/0, D/U 5/5 | idem |
| `CubeConveyorController` (dans `ROOM_Work`, rotation +90° X ⇒ à plat) | `SpawnPoint` | XY, 45/20, L/R 0/15, D/U 5/5, zone, RM = ROOM_Work, follows = 1 | pas de warp dans le prefab ; le quad `ROOM_Work` |
| | `MidPoint` | XY, 45/20, L/R 1/1, D/U 5/5 | idem |
| | `ExitPoint` | XY, 45/20, L/R 15/0, D/U 5/5 | idem |
| `SpawnRobotCollector` (dans 12 rooms, rotation identité) | `SpawnPoint` (9, 0, -0.28) | (XY), hR 21.43, vR 20, L/R 7.5/7.5, D/U 3/3, `trackingCenter` = `Spawn Background`, zone = RobotDetectionZone ; RM surchargé par chaque room | **oui** : `Spawn Background` / `Spawn Top` / `Spawn Bottom` |
| `SpawnDeads` (dans `ROOM_Deads`, rotation identité) | `SpawnPoint` | (XY), hR 45, vR 20, L/R 0/15, D/U 3/3, zone = SpawnDeads, RM = ROOM_Deads | **oui** : le quad `SpawnDeads` |

### D. Composants déjà désactivés (`m_Enabled: 0`) — 11 composants

| Room | Objet | Réglages | Mesh warpé |
|---|---|---|---|
| `ROOM_Garage` (composants **ajoutés** sur l'instance `GarageCubes`) | `Slots/Slot_00..08`, `DeliveryPoint` | **XZ**, hR 21.43, vR 5, L/R 7.5/7.5, D/U 1.5/1.5, smooth 0, `trackingCenter` = un objet de GarageCubes, RM = ROOM_Garage | **oui** : `GarageCubes/Background`, `Perimeter`, `Panel` |
| `ROOM_Laboratory_1` (ajouté sur `MachineBuilder`) | `BuildButton` | XY, 5/5, 1/1/1/1, réglages par défaut | **oui** : le quad `MachineBuilder` |

Les réglages des slots du garage reproduisent exactement le warp : 7.5 / 0.35 = 21.43 et 1.5 / 0.3 = 5. Ils sont désactivés : un autre mécanisme a donc pris le relais, ou ils ont été abandonnés. Dans les deux cas, ce sont des **restes à nettoyer**.

### Code et tests qui dépendent de MWP
- `JunkController`, `JunkTransporter`, `SpawnGarbageController` utilisent l'API `RebaseLocalPosition` / `SetBaseLocalPosition` / `SetExternalBaseControl` / `enabled`.
- `MoveWithPlayerPositionTests` teste le composant lui-même.
- `RoomSpawnRobotCollectorPrefabTests` **exige** au moins un MWP dans chaque `SpawnRobotCollector`, avec le `roomManager` de la room. Remplacer ce MWP casse ce test. Note : ce fichier est actuellement modifié, non commité, par une autre session.

---

## 3. Verdict par usage

| Groupe | Verdict | Raison |
|---|---|---|
| A. Junk_1..8 | **Non applicable** | Objets physiques que le gameplay déplace (chute, tapis, prise en main). `WarpSurfaceFollower` écrase `transform.position` à chaque frame : il annulerait le trajet du tapis et la physique. Il faudrait un « point de surface mobile », re-lié à chaque frame, ce qui sort du périmètre du follower. Garder MWP avec son API de base externe. |
| B. Points JunkController / JunkTransporter | **Non applicable en l'état / partiel** | Aucun mesh warpé dans ces prefabs : il faudrait lier les points au quad de la room parente. C'est faisable, mais les déchets qui roulent entre ces points restent pilotés par MWP. Si les points suivent exactement le mur alors que les déchets suivent une approximation, ils se **désynchroniseraient**. À traiter avec A ou pas du tout. |
| C. `ConveyorGarageWork` Left/Right | **Remplacement correct mais qui change le comportement** | Le mesh warpé est sur le même prefab. Mais `LeftSpawnPoint` (x = -22.74) touche le bord épinglé (-22.85) : avec le follower il ne bougerait presque plus (~1 % du décalage), alors que MWP le pousse jusqu'à 15 u vers la droite. Le dessin du tapis à cet endroit est lui aussi épinglé : le follower serait donc *plus fidèle au dessin*. Il faut cependant vérifier visuellement que les cubes qui en sortent restent cohérents. |
| C. `CubeConveyorController` (ROOM_Work) | **Partiel** | Pas de warp dans le prefab ; il faut lier les points au quad `ROOM_Work`. Les cubes transportés entre `SpawnPoint` et `ExitPoint` (`MoveTowards` sur `exitPoint.position`) suivraient alors des points exacts. Gain probable, à valider. |
| C. `SpawnRobotCollector/SpawnPoint` | **Remplacement correct** | Le point est statique et posé sur `Spawn Background` (warpé), qui est déjà son `trackingCenter`. C'est le candidat le plus propre. Coûts : adapter `RoomSpawnRobotCollectorPrefabTests` et vérifier le décalage de lancement des robots. L'`activationZone` (immobile hors zone) disparaîtrait ; c'est voulu, puisque le mur, lui, bouge toujours. |
| C. `SpawnDeads/SpawnPoint` | **Remplacement correct** | Point statique sur le quad warpé `SpawnDeads`. Même remarque sur l'`activationZone`. |
| D. Slots du garage + DeliveryPoint | **Correct, et déjà de fait** | Composants désactivés, donc aucun effet aujourd'hui. Deux choix : les supprimer, ou les remplacer par un follower lié à `GarageCubes/Background` si les cubes posés dans les slots décrochent du dessin. Point d'attention : `GarageCubeStorage` et `WorkerCollectorDropOffProvider` lisent la position des slots. |
| D. `MachineBuilder/BuildButton` | **Correct** (composant mort) | Supprimer le MWP désactivé ; ajouter un follower lié au quad `MachineBuilder` si le bouton doit coller au dessin. |

### Point découvert pendant l'audit : plan XY sous un parent tourné
Les quads des rooms sont tournés de -90° autour de X. Pour un objet dont le parent est dans ce repère (machine avec rotation locale identité sous la room), l'axe Y local du parent est **la profondeur** (monde -Z). Le tooltip du champ le dit d'ailleurs : « Use XZ for rooms rotated onto the screen ».

C'est le cas de `ConveyorGarageWork`, `JunkController`, `SpawnRobotCollector` et `SpawnDeads`, qui sont tous en **XY**. Pour eux, la composante verticale de MWP mesure un écart de profondeur (quasi constant) et déplace le point en profondeur : **le suivi vertical ne fonctionne probablement pas aujourd'hui**, seul l'horizontal agit. `JunkTransporter` et `CubeConveyorController` sont remis à plat (+90° X) et ne sont pas concernés.

Les rotations ont été lues dans les overrides des prefabs ; c'est à confirmer dans l'éditeur. Si c'est confirmé, c'est un argument de plus pour le follower sur les points statiques, qui suit le mur dans les deux axes sans réglage.

---

## 4. Risques

- **Comportement différent, pas seulement plus précis.** Les réglages actuels ne reproduisent pas le warp :
  - pentes 15/45 = 0.33 au lieu de 0.35, et limites à 15 u au lieu de 7.5 u ;
  - centre placé sur le point lui-même au lieu de l'origine du quad ;
  - asymétries L/R ;
  - `activationZone`.

  Remplacer un MWP par un follower **déplace donc visiblement** ces points. Il faut repasser chaque room en Play mode.
- **Objets déplacés par le gameplay.** Le follower est propriétaire de `transform.position` : ne jamais le poser sur un objet que du code déplace (junk, cubes, robots), ni sur un parent de tels objets. Pour un objet re-parenté au runtime, le `worldOffset` reste valable, mais le lien vers la `surface` devient faux s'il change de room.
- **Coût par frame.** `GetVertices` copie 68 vertices une fois par mesh et par frame (cache partagé), puis chaque follower fait une interpolation. C'est négligeable pour quelques dizaines de points. Le vrai coût est déjà payé par `WarpMeshXYSkew` (réécriture du mesh + `RecalculateBounds` à chaque `Update`).
- **Le cache est statique** (`Dictionary<Mesh, …>` vidé au-delà de 64 meshes). Il fonctionne, mais retient des meshes détruits jusqu'au prochain vidage. Un nettoyage au chargement de scène serait plus propre (point mineur).
- **Ordre d'exécution.** Le warp s'exécute en `Update` et le follower en `LateUpdate` (-50), donc avant les `LateUpdate` à l'ordre 0. Les lecteurs de position en `Update` / `FixedUpdate` (tapis, `MoveTowards`) voient la position de la frame précédente. C'est le même décalage d'une frame qu'avec MWP, sans régression.
- **Liaison en édition.** `Bind` exige les vertices **non déformés**. En édition, `WarpMeshXYSkew.Start` ne tourne pas : `sharedMesh` est le mesh d'origine, c'est correct. En Play mode, en revanche, le `sharedMesh` est l'instance déformée : il ne faut **jamais** lier en Play mode, ni lier sur un prefab ouvert après un `Start` en mode Edit.
- **Rotation ou échelle.** `worldOffset` est en monde. Si la room est tournée ou mise à l'échelle après la liaison (ce n'est pas le cas aujourd'hui : rooms instanciées à rotation fixe), l'offset serait faux. Un offset local à la surface serait plus robuste.
- **Outil d'édition nécessaire.** Aujourd'hui, seul `ColorCubeMachine` sait lier un follower, via une fraction de texture. Pour des points existants, il faut un outil **générique** qui lie un objet **là où il est** :
  1. convertir la position monde de l'objet dans l'espace local du mesh ;
  2. trouver le triangle qui contient (x, z) dans les vertices non déformés ;
  3. appeler `Bind`.

  Un menu contextuel `WarpSurfaceFollower > Bind to warped surface below` (recherche du `WarpMeshXYSkew` le plus proche parmi les parents ou dans la room) suffirait. Bonus : un bouton « Rebind all in prefab ». `ColorCubeMachine.TextureCanvas` reste pertinent pour placer un objet sur le dessin, pas pour un point déjà placé.
- **Tests.** `RoomSpawnRobotCollectorPrefabTests` doit être adapté (exiger un `WarpSurfaceFollower` lié au lieu d'un MWP). Ajouter un test EditMode pour l'outil de liaison : un point lié à un quad warpé suit le décalage plein à l'intérieur et 0 sur le bord.

---

## 5. Recommandation

**Remplacer seulement une partie, et garder `MoveWithPlayerPosition`.**

1. **Garder MWP** pour les junks (A) et les points des tapis à déchets (B). Ce sont des objets qui bougent, et des points dont le comportement doit rester cohérent avec ces objets. Corriger éventuellement leur plan (XY → XZ) là où le parent est dans le repère tourné de la room, après vérification dans l'éditeur.
2. **Nettoyer** les 11 MWP désactivés (slots du garage, `DeliveryPoint`, `BuildButton`). Les remplacer par des followers uniquement si un décrochage est constaté en jeu.
3. **Passer au follower**, après validation visuelle une par une :
   - `SpawnRobotCollector/SpawnPoint` (12 rooms, un seul prefab) ;
   - `SpawnDeads/SpawnPoint` ;
   - `ConveyorGarageWork` Left/Right ;
   - puis éventuellement `CubeConveyorController` (lié au quad `ROOM_Work`).

### Étapes
1. Déplacer `WarpSurfaceFollower` vers `Assets/Scripts/Misc/Visual/` (il n'est plus propre au laboratoire). Ajouter une méthode `BindAtCurrentPosition(MeshFilter surface)`, qui fait la projection et la recherche du triangle dans l'espace local du mesh, plus un éditeur ou menu contextuel qui l'appelle (refus en Play mode).
2. Écrire un test EditMode de la liaison (intérieur, anneau de bord, hors du mesh ⇒ échec).
3. Pour chaque candidat : retirer le MWP, ajouter le follower, lier, sauvegarder le prefab, puis vérifier en Play mode dans chaque room concernée (`ROOM_Conveyor`, `ROOM_Deads`, et les 12 rooms qui contiennent `SpawnRobotCollector`).
4. Adapter `RoomSpawnRobotCollectorPrefabTests`, à coordonner avec la session qui le modifie, et lancer les tests EditMode.
5. Supprimer les MWP désactivés.

### Estimation
- Outil de liaison + test : ~2-3 h.
- Migration des 7 points candidats + validation visuelle : ~2 h. La validation est le gros du travail, car le comportement change.
- Nettoyage des 11 MWP désactivés + adaptation des tests : ~1 h.
- **Total : environ une demi-journée à une journée.** Remplacer « tout » ne serait pas un gain : les 15 usages des groupes A et B demanderaient une refonte de `JunkController` / `JunkTransporter` (un suivi de surface pour des objets en mouvement), pour un gain visuel faible.

---

## 6. Outil de liaison générique (fait)

L'étape 1 est faite, sans toucher à `WarpSurfaceFollower.cs` ni le déplacer.

- `Assets/Scripts/Misc/Visual/WarpSurfaceBinding.cs`, qui fournit trois fonctions :
  - `FindSurface(target)` cherche le `WarpMeshXYSkew` le plus proche dans la hiérarchie : d'abord le sous-arbre du parent, puis celui de chaque ancêtre. Parmi les surfaces qui couvrent l'objet dans leur plan X/Z local, il garde celle dont le plan est le plus proche.
  - `TryBind(follower, surface, out error)` projette la position actuelle de l'objet sur le mesh non déformé (X/Z local), trouve le triangle et ses poids, puis appelle `Bind`. Il refuse en Play mode et sur une instance déjà warpée.
  - `TryLocate(...)` est la recherche barycentrique elle-même.
- `Assets/Editor/WarpSurfaceFollowerBinder.cs` :
  - menu de hiérarchie **GameObject > Cowboya > Glue To Warped Surface**, qui accepte une sélection multiple et fonctionne en Prefab Mode ;
  - menu contextuel du composant **Bind At Current Position**.

  L'outil ajoute le follower si besoin, garde la surface déjà assignée, gère l'Undo et les overrides de prefab. Il avertit si un `MoveWithPlayerPosition` actif ou un `Rigidbody2D` est présent sur l'objet.
- `Assets/Editor/UnitTests/WarpSurfaceBindingTests.cs` couvre cinq cas : point intérieur (décalage plein), anneau de bord (décalage partiel), point hors du mesh, instance warpée refusée, choix de la surface la plus proche.

L'outil ne retire pas le `MoveWithPlayerPosition` : la migration des points reste à faire au cas par cas (§5, étape 3).

---

## 7. Migration des points statiques (fait, 2026-11-25)

### Correction préalable : décalage en espace local
Les rooms sont tournées de 270° en X, mais les prefabs de machines (`SpawnRobotCollector`, `ConveyorGarageWork`) ont une racine sans rotation. Lié dans le prefab de base, le `worldOffset` du follower était donc faux une fois la machine posée dans une room.

`WarpSurfaceFollower` stocke maintenant aussi un `localOffset` (dans l'espace de la surface), utilisé dès que `offsetIsLocal` est vrai. Tout nouveau `Bind` l'active. Les liaisons faites avant (machine à cubes, `UpgradeStatsMachine`) gardent leur `worldOffset` et ne changent pas de comportement ; les re-cuire les ferait passer en mode local. Nouvelle propriété publique `Surface`. Test ajouté : `BindingMadeInAnUnrotatedPrefab_StaysCorrectUnderARotatedRoom`.

### Points migrés (MWP retiré, follower ajouté et lié)
| Prefab | Point | Surface liée |
|---|---|---|
| `SpawnRobotCollector` (base, donc les 12 rooms) | `SpawnPoint` | `Spawn Background` |
| `ConveyorGarageWork` (base) | `LeftSpawnPoint`, `RightSpawnPoint` | `ConveyorGarageWork` (racine) |
| `ROOM_Deads` (composant ajouté sur l'instance `SpawnDeads`) | `SpawnDeads/SpawnDeads/SpawnPoint` | quad `SpawnDeads` |

Contrôle en édition : dans chaque room qui contient ces prefabs, `Follow()` sur le mesh non déformé laisse chaque point à sa place (écart ≤ 1e-6).

### Non migré : `CubeConveyorController` dans `ROOM_Work`
La recherche automatique de surface donne un résultat faux : `SpawnPoint` (x = -22.93) est hors du quad de la room ; `ExitPoint` tombe sur `SpawnRobotCollector/Spawn Background`, plus proche en profondeur que le quad de la room. Il faudrait lier ces points à la main au quad `ROOM_Work` (en assignant la surface avant le Bind) et décider quoi faire du `SpawnPoint` hors mesh. Laissé sur MWP.

### Tests
- `RoomSpawnRobotCollectorPrefabTests` exige maintenant un `WarpSurfaceFollower` lié à une surface du collecteur, posé sur son point de repos, au lieu d'un MWP.
- Suite EditMode complète : 456/456.

### Vérification en Play mode
Faite dans `Level_Laboratory` seulement (rooms `Collection cube whites`, `ROOM_lift_labo` ×2) : le `SpawnPoint` suit le mur de la room du joueur (≈ -6 u vers le joueur) et reste immobile dans les rooms où le warp ne tourne pas. **Reste à valider à l'œil** : `ROOM_Deads` et `ROOM_Conveyor` (absents de cette scène), et le lancement des robots du collecteur, puisque le point bouge désormais comme le mur et non plus avec les anciens réglages MWP.

### Reste
- Les rooms gardent des overrides orphelins vers l'ancien MWP du `SpawnRobotCollector` (inoffensifs, Unity les ignore). Ils disparaîtront à la prochaine sauvegarde de chaque room ou via « Remove unused overrides ».
- Nettoyage des 11 MWP désactivés (§5, étape 5).
