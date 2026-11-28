# Machine à cubes couleur (UpgradeStatsMachine) — conception

- **Date :** 25 novembre 2026
- **Branche :** `tourB`
- **Statut :** étape 1 codée le 25 novembre 2026 (`ColorCubeMachine`, `ColorCubeSlot`, `DigitCounterDisplay`,
  compteurs dans `LaboratoryProgress` schéma v5). À placer dans le prefab : ajouter `ColorCubeMachine` sur la racine
  `UpgradeStatsMachine`, puis clic droit sur le composant → **Build Slots And Screens**. Étapes 2 à 4 à faire.
- **Étape 2 :** codée le 25 novembre 2026. `UpgradeMachineLever` (objet `LeverGrab`, bascule de `Handle` autour de
  `LeverPivot`), `UpgradeMachineHeadLink` (branchement simplifié : tête du joueur près de `HeadHook`, déconnexion
  au-delà de la distance max) et procédure progressive dans `ColorCubeMachine` (une couleur après l'autre, détache
  la tête à la fin). Le même menu **Build Slots And Screens** crée ces objets. Les positions sont lues dans les UV du
  mesh (le quad couvre toute la pièce, matériau en tiling 0.0182 × 0.022, offset 0.65 / 0.52).
- **Étape 3 :** codée le 25 novembre 2026. `UpgradeMachineHead` sur `HeadGrab` (enfants `HeadMouth` et `TubeEnd`) :
  la tête s'attrape, suit la main dans la limite de la distance max autour de `TubeAnchor`, se branche quand la
  bouche arrive sur la tête du joueur (la main est libérée), suit ensuite la tête du joueur, et revient au repos
  quand elle est débranchée (trop loin, fin de procédure). Attraper la tête branchée la débranche. Le dessin `Head`
  se déplace avec elle ; le dessin `Tube` est étiré par un pivot créé au lancement (`TubeStretchPivot`). Le mode
  proximité de l'étape 2 reste disponible (`Connect By Proximity` sur `UpgradeMachineHeadLink`).
- **Déformation de la pièce :** `WarpMeshXYSkew` décale le dessin selon la position du joueur. Les compteurs, zones,
  levier, ancre du tube et repos de la tête portent un `WarpSurfaceFollower` (point du mesh déformé du corps).
  Les meshes `Head`, `Tube` et `Handle` ne se déforment plus eux-mêmes (les bouger changeait leur déformation) :
  ils suivent celle du corps. Le prefab est construit par `Cowboya > Laboratory > Bake Color Cube Machine`
  (lancé tout seul une fois après compilation si le prefab n'a pas encore la machine).
- **Spawn :** fait. `ROOM_Laboratory_2` a sa goulotte `SpawnColorCubesCollected` (rôle `ColorRoom`) ; la goulotte de
  la salle 1 ne lâche les cubes couleur que tant que la salle 2 est verrouillée.
- **Test :** l'objet `LabTestCubeSeeder` de `Level_Laboratory` débloque la salle Couleurs et ajoute 2 cubes par
  couleur au début de la visite. Décocher le composant pour jouer normalement.
- **Contexte :** salle `ColorCubes` (roomId 1, `ROOM_Laboratory_2`) du
  [laboratoire à salles progressives](Laboratory_Progressive_Rooms_Design.md).

## 1. Boucle de jeu

1. Le joueur ramasse des cubes couleur dans le labo et les dépose dans les 4 emplacements de la machine.
2. La machine **stocke** un compteur par couleur, affiché sur l'écran noir au-dessus de chaque emplacement.
3. Quand il le veut, le joueur attrape la tête de la machine (`HeadConnection`) et la branche sur **sa propre tête**.
4. Il attrape le levier (`ActiveHandle`) et le tire vers le bas.
5. La procédure démarre : les compteurs **descendent un par un** et chaque cube applique son bonus de stat.
6. À la fin, les compteurs sont à 0 et la tête se **détache automatiquement**.

Plusieurs améliorations se font donc en une seule procédure.

## 2. Règles validées

| Sujet | Règle |
|---|---|
| Couleurs | Bleu = énergie max, violet = recharge, rouge = force, vert = vie max (ordre des écrans de gauche à droite). |
| Dépôt | Un cube est accepté s'il est **porté, lâché ou lancé** dans la zone en pointillés. |
| Mauvaise couleur | **Ignorée** : pas de rebond, pas de consommation, le cube reste où il est. |
| Persistance | Les compteurs restent pendant **toute la run** (entre les visites du labo). Remis à 0 en début de run. |
| Compteur | 2 chiffres, **maximum 99**. Un emplacement plein ignore les cubes suivants. |
| Animation de collecte | PNG de fumée noire (à venir) : apparition puis disparition en jouant sur l'opacité. Sans PNG, on fait disparaître le cube en fondu. |
| Levier | À droite de la machine. Il faut l'**attraper et le tirer vers le bas**. Il se **déforme** autour d'un point fixe central jusqu'à être verticalement opposé à sa position de départ. |
| Tube | Se branche sur la tête du joueur. Il **s'étire et se rétrécit** pour suivre `HeadConnection`, sans jamais tirer sur le joueur. |
| Distance max | Au-delà d'une distance max, la tête se **déconnecte automatiquement**. |
| Procédure | **Progressive** : un cube par tick, compteur qui descend. Si la tête se déconnecte en cours, les cubes restants restent stockés. |
| Fin | La tête se détache automatiquement. |
| Risque | Aucun pendant la procédure. |
| Spawn des cubes couleur | Tant que la salle Couleurs est verrouillée, ils tombent dans la salle 1 avec les blancs. Une fois débloquée, ils tombent dans la salle 2. |

## 3. Sprites

| Asset | Rôle |
|---|---|
| `UpgradeStatsMachineOn` | Corps de la machine (allumée). |
| `UpgradeStatsMachineActiveHandle` | Levier à tirer vers le bas (enfant `Handle`). |
| `UpgradeStatsMachineHeadConnection` | Tête à brancher sur la tête du joueur (enfant `Head`). |
| `UpgradeStatsMachineTubeConnection` | Tube entre la machine et la tête, qui s'étire (enfant `Tube`). |
| `Menu/Screen/ScreenNumber*BlackOutline` | Chiffres 0 à 9 des compteurs. |

## 4. État actuel du code (avant ce chantier)

- `LaboratoryRoom.CreateCubeMachine` crée automatiquement une intake `LaboratoryCubeMachine` de 2,5×2,5 en mode
  `ColorCubeUpgrade` sur l'enfant `UpgradeStatsMachine`. Elle **applique chaque cube tout de suite** et n'accepte que
  les cubes portés. Une machine placée à la main dans la salle la remplace (`GetComponentInChildren` en priorité).
- `LaboratoryProgress.TryDepositColorCube` consomme un cube libre ; l'application passe par
  `PlayerRunStats.AddCubeBonus` (valeurs de `CubeUpgradeSO` : vie +10, énergie +10, recharge +5, force +5).
- `LaboratoryCollectedCubeSpawner` fait tomber tous les cubes libres, toutes couleurs, par une seule goulotte.
- Le prefab n'a que des `MeshCollider` 3D (ProBuilder) : aucune interaction en physique 2D.
- Tête du joueur : `PlayerMovementController.HeadTransform`.

## 5. Architecture prévue

### Données
- `LaboratoryProgress` : un tableau `colorMachineCounts` indexé par `LaboratoryCubeType` (schéma v5), avec
  `TryStoreColorMachineCube(type)` (max 99), `GetColorMachineCount(type)` et `TryTakeColorMachineCube(type)`.
  Le dépôt retire un cube libre et l'ajoute au compteur, en une seule opération.

### Composants (sur le prefab)
- `ColorCubeMachine` (racine) : machine à états `Idle → Connected → Transferring → Idle`, références aux emplacements,
  écrans, levier et tête. Elle remplace l'intake automatique.
- `ColorCubeSlot` ×4 : `BoxCollider2D` trigger, type de cube attendu. Accepte tout `CubePickup` de la bonne couleur,
  porté ou libre ; s'il est porté, il est d'abord détaché de la main. Joue le fondu de fumée.
- `DigitCounterDisplay` ×4 : 2 `SpriteRenderer` (dizaines, unités) et le tableau des 10 sprites.
- `UpgradeMachineLever` : poignée `IGrabbable`. La position verticale de la main donne une valeur 0 → 1 ; le visuel est
  mis à l'échelle en Y de +1 à −1 autour du pivot central. Au-delà de ~0,9 avec la tête branchée, la procédure démarre.
  Relâché, le levier revient en haut.
- `UpgradeMachineHead` : `IGrabbable`. Quand elle est tenue et proche de `HeadTransform` du joueur (rayon généreux),
  elle s'y accroche (suit la tête, sans joint physique). Au-delà de la distance max ou en fin de procédure, elle se
  détache et retourne à son crochet.
- `UpgradeMachineTube` : visuel seul, étiré entre l'ancrage sur la machine et la tête (échelle/rotation du sprite ou
  `LineRenderer`). Aucune force sur le joueur.

### Spawn
- Deux points de sortie dans `LaboratoryCollectedCubeSpawner` (ou deux spawners) : les cubes couleur vont dans la
  salle 2 si `IsRoomUnlocked(ColorCubes)`, sinon dans la salle 1. La goulotte ne doit pas être au-dessus d'un emplacement.

## 6. Étapes

1. Données, emplacements et compteurs (sans tube ni levier), testables en Edit Mode.
2. Levier et procédure progressive (branchement de la tête simplifié).
3. Tête attrapable, accrochage à la tête du joueur, tube étirable, distance max.
4. Finitions : matériaux par état, fumée, sons, routage du spawn.

## 7. Points ouverts

- Valeurs par cube : on garde vie +10, énergie +10, recharge +5, force +5 ?
- Rythme de la procédure (durée d'un tick) et ordre des couleurs pendant le transfert.
- Distance max de déconnexion (à régler en jeu).
