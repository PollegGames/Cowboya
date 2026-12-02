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
| `Levier_Socle.png` | 270 × 360 | socle fixe du levier |
| `Levier_Tige.png` | 128 × 1024 | tige, verticale, pivot en bas |
| `Levier_Boule.png` | 168 × 168 | boule (teintée vert/rouge par le jeu : garde-la claire) |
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

## 1. Levier ON/OFF — machine Worker (`WorkingDesk`)

Captures : `01_Levier_contexte_ON.png`, `02_Levier_zoom_ON.png`, `03_Levier_zoom_OFF.png`

Le joueur l'attrape ou le pousse avec la main. **En haut = ON, en bas = OFF.** La tige tourne autour du centre du socle.

| Pièce | Taille en jeu | Proportions | Taille conseillée | Matériau |
|---|---|---|---|---|
| Socle (fixe) | 0,45 × 0,60 | 3 : 4 | 90 × 120 px (ou 300 × 400) | `PowerLeverBase.mat` |
| Tige (tourne) | 0,10 × 0,80 | 1 : 8 | 40 × 320 px | `PowerLeverHandle.mat` |
| Boule au bout | 0,28 de diamètre | rond | 120 × 120 px | `PowerLeverKnob.mat` |

- La boule est **teintée par le jeu** : verte en ON, rouge en OFF. Dessine-la **en gris clair ou blanc** (avec ombres et reflets) :
  la couleur se multiplie avec ton dessin.
- La tige est dessinée **verticale**, la boule en haut, le pivot en bas.
- À noter : ta machine a déjà une glissière dessinée (« H…0 ») juste à côté. Tu peux soit dessiner le levier pour
  qu'il remplace cette glissière, soit me dire de le déplacer dessus.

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
`Prefabs/Map/Basic/Machines/BatteryMachine.prefab`, posé dans `ROOM_Furnace`, à droite du four). Plus rien à dessiner.

- Les 4 boutons dessinés (1 à 4) sont des zones invisibles : 1 = +10 (5 engrenages), 2 = +20 (10), 3 = +30 (15),
  4 = +40 (20). Un rectangle vert (achat) ou rouge (refus) clignote sur le bouton pressé.
- La batterie achetée (tes prefabs `Battery+10` … `+40`) apparaît dans la trappe en bas à gauche ; en la ramassant,
  le joueur gagne l'énergie max pour le niveau en cours.
- Si tu redessines la machine en déplaçant les boutons ou la trappe, dis-le-moi : leurs positions sont mesurées sur le
  dessin (`BatteryMachine.ButtonCenters` / `HatchCenter`), puis `Cowboya > Economy > Bake Battery Machine`.
- La capture `09_MachineBatteries_contexte.png` montre l'ancienne version provisoire.

## Rien à dessiner

- **Lueur de l'avant-bras pendant l'attaque** : c'est ton dessin d'avant-bras, rendu plus lumineux par le jeu.
- **Engrenages** laissés par les robots morts : ils utilisent déjà ton dessin `Gears.png`.
