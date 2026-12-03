# À dessiner

Ce dossier liste tout ce que Claude a mis **en provisoire** dans le jeu. Aucune image n'a été générée :
chaque élément est une forme simple en mesh, avec une couleur unie.
Les captures (`.png`) montrent ces formes **en jeu**. Elles servent de référence pour la taille, la
position et les états. Tu dessines par-dessus ou à côté, dans ton style.

Le dossier est hors de `Assets/` : Unity ne l'importe pas.

## Les PNG à dessiner : dossier `Textures/`

Pour chaque pièce, `Textures/` contient **le PNG exact que la pièce affiche**, au bon format.
Le mesh affiche l'image entière : le bord gauche du PNG va sur le bord gauche de la pièce, et le haut du PNG
en haut de la pièce (vérifié en jeu avec une texture de test). La forme est peinte dans sa couleur actuelle ; ce qui est
**transparent** autour n'est pas affiché (boule, voyant, champignon, pince).

**Dessine directement sur ces PNG** (même taille, même nom) et renvoie-les-moi : je les branche tels quels.
Tu peux aussi les agrandir, à condition de garder les proportions.

| Fichier | Taille | Pièce |
|---|---|---|
| `BoutonUrgence_Boitier.png` | 300 × 300 | boîtier jaune |
| `BoutonUrgence_Champignon.png` | 270 × 180 | champignon rouge (ovale) |
| `BoutonUrgence_Voyant.png` | 128 × 128 | voyant (teinté par le jeu : garde-le clair) |
| `Pince.png` | 384 × 128 | une pince, pointe vers la droite, attache à gauche |

Les autres PNG à la racine de ce dossier sont des **captures en jeu**, pour voir la pièce en situation.

## Comment tes dessins seront branchés

- Chaque forme affiche **la texture entière** (de 0 à 1) : la résolution ne compte pas, seules les **proportions** comptent.
- Taille conseillée : **200 pixels par unité du jeu** (les tailles en pixels ci-dessous). Tes dessins de machines
  font environ 40 px/unité, mais ces éléments sont petits : un peu plus de détail ne fait pas de mal.
- **Fond transparent** (PNG) pour tout ce qui n'est pas rectangulaire. Au moment de brancher tes dessins,
  j'active la transparence (alpha clip) sur les matériaux.
- Mets tes fichiers où tu veux dans `Assets/Resources/Furnitures/` (comme tes autres dessins de machines) et dis-le-moi :
  je les branche.

## 1. Interrupteur ON/OFF — machine Worker (`WorkingDesk`) — FAIT

Branché avec tes dessins `ButtonWorkerMachineOn.png` / `ButtonWorkerMachineOff.png` : un curseur qui glisse dans
la glissière dessinée sur la machine (« H…0 »). En haut, vert = ON ; en bas, rouge = OFF. Le joueur le pousse
ou l'attrape avec la main. Plus rien à dessiner.

## 2. Bouton d'arrêt d'urgence — machines Rest, Security, Spawn

Captures : `04_BoutonUrgence_contexte_Rest.png`, `05_…_Security.png`, `06_…_Spawn.png`,
`07_BoutonUrgence_zoom_ON.png`, `08_BoutonUrgence_zoom_OFF_enfonce.png`

Le joueur appuie dessus avec la main : **enfoncé = machine OFF**, un nouvel appui la rallume.

| Pièce | Taille en jeu | Proportions | Taille conseillée |
|---|---|---|---|
| Boîtier (fixe, jaune) | 0,50 × 0,50 | carré | 100 × 100 px (ou 300 × 300) |
| Champignon rouge | 0,45 × 0,30 | 3 : 2 | 90 × 60 px (ou 300 × 200) |
| Voyant | 0,13 de diamètre | rond | 40 × 40 px |

- États : champignon **relevé** (rouge vif) en ON, **enfoncé** (rouge foncé, un peu plus bas) en OFF.
  Tu peux dessiner **deux versions du champignon** (relevé / enfoncé), ou une seule et le jeu le fonce.
- Le voyant est teinté par le jeu (vert ON / rouge OFF) : dessine-le en gris clair.
- Ces pièces utilisent pour l'instant un matériau commun : je créerai leurs matériaux à part quand tu auras les dessins.

## 3. Pinces de l'avant-bras — grab du joueur

Captures : `10_Pinces_grab_contexte.png` (en situation, elles sortent derrière l'avant-bras),
`11_Pinces_forme_agrandie.png` (forme seule, agrandie)

Pendant le grab, deux petites pinces sortent des côtés de l'avant-bras et s'ouvrent. Purement visuel.

| Pièce | Taille en jeu | Proportions | Taille conseillée | Matériau |
|---|---|---|---|---|
| Une pince | 0,60 × 0,20 (avant réduction) | 3 : 1 | 300 × 100 px | `ForearmPincerPlaceholder.mat` |

- Dessine **une seule pince, la pointe vers la droite**, la base (attache) à gauche. La pince du bas est la même, retournée.
- Elle est affichée **derrière** l'avant-bras, pour donner l'impression qu'elle en sort.

## 4. Machine à batteries — FAITE avec ton dessin

Ton dessin `Assets/Resources/Furnitures/BatteriesVendorMachine.png` est en place (prefab
`Prefabs/Map/Basic/Machines/BatteryMachine.prefab`, posé dans la salle Rest `ROOM_resting`, à droite de la machine Rest et du spawn du collecteur). Plus rien à dessiner.

- La vitrine montre tes 4 dessins `Battery+10` … `+40` (en haut : +10, +20 ; en bas : +30, +40).
- Les 4 boutons dessinés (1 à 4) et les 4 batteries de la vitrine sont des zones invisibles : 1 = +10 (5 engrenages),
  2 = +20 (10), 3 = +30 (15), 4 = +40 (20). Un rectangle vert (achat) ou rouge (refus) clignote sur la zone pressée.
- La machine ne se déforme plus avec la salle (comme la machine Rest) : elle reste à côté de l'arche.
- La batterie achetée (tes prefabs `Battery+10` … `+40`) apparaît dans la trappe en bas à gauche ; en la ramassant,
  le joueur gagne l'énergie max pour le niveau en cours.
- Si tu redessines la machine en déplaçant les boutons ou la trappe, dis-le-moi : leurs positions sont mesurées sur le
  dessin (`BatteryMachine.ButtonCenters` / `HatchCenter`), puis `Cowboya > Economy > Bake Battery Machine`.
- La capture `09_MachineBatteries_contexte.png` montre l'ancienne version provisoire.

## Rien à dessiner

- **Lueur de l'avant-bras pendant l'attaque** : c'est ton dessin d'avant-bras, rendu plus lumineux par le jeu.
- **Engrenages** laissés par les robots morts : ils utilisent déjà ton dessin `Gears.png`.
