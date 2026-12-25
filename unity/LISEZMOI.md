# Fric-Frac, version Unity

Le même jeu que la version Godot (mêmes règles, mêmes modèles, matières, sons et images d'interface), refait sous Unity 6 (6000.7.1f1, URP Forward+).

## Jouer

- Construire : `Unity.exe -batchmode -quit -projectPath unity -executeMethod Build.Windows`, puis lancer `unity/Builds/Windows/FricFrac.exe`.
- Commandes : clic gauche pour marcher, grimper, sauter ou forcer un meuble ; boutons du bas pour forcer une porte ou une fenêtre, attaquer, sortir ; Entrée : fin du tour ; touches 1 à 9 : les gestes (la touche est gravée sur chaque bouton) ; Tab : passer d'un voleur à l'autre ; L : replier le carnet ; Espace enfoncée : accélérer ; clic droit glissé : tourner la caméra (ou A et E) ; molette : zoom ; flèches ou ZQSD : déplacer la vue ; Début : vue de départ ; Échap : pause ; F1 : aide.
- La partie est enregistrée à chaque tour (« Reprendre le casse » au menu). Chaque casse fini est gardé avec sa graine et ses gestes dans `%USERPROFILE%\AppData\LocalLow\iomino\Fric-Frac\casses`.

## Ce qui change par rapport à la version Godot

- **Le voleur poursuivi ne disparaît plus.** Dans Godot, le brouillard était calculé sur l'état final de la partie pendant que l'écran rejouait encore les gestes : un voleur pris à la fin d'un tour de garde disparaissait dès le début de la poursuite. Ici l'écran tient son propre état « montré », avancé événement par événement ; le voleur reste visible, le garde court jusqu'à lui, l'arrête, puis il quitte le plateau.
- **Le tour de table ne se dérègle plus quand les gardes prennent un voleur.** Dans Godot, si la marche des gardes arrêtait le voleur qui devait jouer ensuite, le jeu passait au suivant sans finir le tour de table : le premier voleur rejouait dans le même tour, les gardes perdaient le reste de leur marche et l'horloge de l'aube prenait du retard. Test : `tour_de_table_quand_le_suivant_est_pris`.
- **Allure des gardes au choix** (menu) : au pas du livret (une case par voleur qui joue, trois en solo ; règle d'origine, réglage par défaut), au pas du jeu (six cases par tour de table) ou vifs (huit cases). Mesure sur 300 parties d'un pilote prudent : 9 % des voleurs s'en sortent au pas du jeu, 29 % au pas du livret. La règle du livret qui fait poursuivre un voleur vu jusqu'à son arrestation est gardée telle quelle.

Autres soins apportés dans cette version :

- Les étiquettes des meubles ne passent jamais sous les panneaux de l'interface.
- Les textes s'accordent : « la Chatte est prise », « l'armoire », « une armoire ».
- Les arbres qui cachent un pion s'effacent et ne gardent que leur ombre.
- Le carnet du casse s'ajuste à son contenu et fait pâlir les lignes anciennes.
- Phrase d'épilogue sur la feuille de fin.
- Les cases du mur d'enceinte où l'on peut grimper se voient (elles étaient cachées sous le chaperon) et battent doucement.
- La caméra cadre la villa quand les voleurs attendent dans la rue, montre le voleur repéré avec son garde et suit un garde visible qui sort du cadre.
- Un « ! » saute au-dessus du garde qui repère un voleur, un « ? » au-dessus des gardes visibles quand l'alerte sonne.
- Conseils de première partie (entrer, le jardin, la ronde, repéré, le butin), chacun montré une seule fois, et une ligne « Gardes » dans l'aide.
- Brouillard en nappes de brume qui dérivent, au lieu d'un aplat gris-bleu.
- Son contrôlé par la mesure (`Editor/AudioReport.cs`, résultat dans `Logs/son.txt`) : aucune saturation ; les raccords des boucles sont fondus au chargement.
- Boutons en laiton bruni à lettres crème, plus lisibles.
- « Son butin est perdu » n'est écrit que si le voleur portait quelque chose.
- Les pieds ne glissent plus : la foulée de chaque marche est mesurée sur le squelette (`Editor/GaitReport.cs`, résultat dans `Logs/foulee.txt`) et l'animation est jouée à la vitesse du déplacement. Avant, les gardes avançaient neuf fois plus vite que leur pas et les voleurs cinq fois. Les voleurs marchent accroupis le long d'une courbe lisse au lieu de zigzaguer de case en case.
- Le carnet tient en haut à droite (repliable d'un clic sur son titre ou avec L) au lieu de prendre tout le bord de l'écran.
- Les boutons des gestes s'effacent pendant la marche, la ronde et les dés.
- Les meubles déjà vidés n'ont plus qu'une étiquette pâle.
- Une lueur douce suit le voleur dont c'est le tour.
- Le voleur fait face à la porte ou à la fenêtre qu'il force ; la lanterne des gardes ne brûle plus le carrelage en tache blanche.
- « + 30 000 F » monte au-dessus du voleur qui trouve un butin ; record de la bande sur la feuille de fin, par mode et par allure.
- Pas de manette : le jeu lit le clavier et la souris par l'ancien système d'entrées de Unity, et une manette n'aurait pas pu être vérifiée sans en brancher une.
- Vérifié dans la version construite : 1280 × 720, 1440 × 900, 1920 × 1080 en fenêtre et en plein écran ; partie quittée puis reprise au même tour ; tour de rôle à 3 joueurs.

## Choix d'Alexandre du 25 décembre

- **Ambiance** : la nuit bleue reste celle du jeu (les deux autres restent au choix dans les options).
- **Talents des voleurs** : activés par défaut (case du menu pour les couper).
- **Grille** : forcée une fois, elle reste ouverte pour toute la bande ; les suivants la passent sans la forcer (1 point). Config `grille` = `livret` pour la règle d'origine (chacun la force). Test : `grille_forcee_reste_ouverte`.

## Version navigateur

Construite par `Unity -batchmode -quit -projectPath . -buildTarget WebGL -executeMethod Build.Web` dans `Builds/Web` (environ 300 Mo, gabarit plein onglet `Assets/WebGLTemplates/FricFrac`). Les navigateurs refusent WebGL depuis un fichier local : lancer `Builds/Jouer_dans_le_navigateur.bat` (petit serveur Python sur le port 8765, puis le navigateur). Sauvegarde et réglages gardés par le navigateur. Pas encore mise en ligne.

## Idées essayées le 25 décembre (gardées)

- **Ouverture mise en scène** : bandes de cinéma, la caméra tourne autour de la villa endormie avec trois légendes, puis descend vers la bande à la grille. Un clic, Espace, Entrée ou Échap la passe. Désactivable dans les options.
- **Gros plans** : la caméra s'approche pendant qu'un voleur travaille une serrure et pendant un combat, puis revient. Désactivables dans les options.
- **Ambiance d'alerte** : à l'alarme, un éclair rouge au bord de l'image, puis les lampes de la villa montent, rougissent et s'agitent jusqu'à la fin.
- **Talents des voleurs** (case au menu, hors règles du livret, activés depuis le choix d'Alexandre) : la Chatte retombe toujours sur ses pattes, l'Apache frappe avec +1, le Gros bras force avec une case de bruit en moins. Mesure sur 300 parties d'un pilote prudent au pas du livret : 34 % de voleurs sortis au lieu de 29 %. Test : `talents_en_option`.

- **Trois ambiances** (options) : nuit bleue d'origine (par défaut), clair de lune (plus froid et plus clair), lampes à pétrole (lune basse, lampes plus vives). Seuls la lune, le ciel, l'éclat des lampes et l'étalonnage changent ; les matières d'origine ne sont pas touchées. Captures côte à côte : `Captures/ambiances_*.jpg`.

La version d'avant ces idées est marquée `version-sure-2026-12-25` dans git.

## Essais sans joueur

Après `FricFrac.exe --` :

- `auto=N capture=dossier graine=N` : le joueur automatique joue N tours de voleur et photographie chaque tour, la première effraction, le premier tirage de butin (`des.png`) et la fin.
- `partie capture=f.png attente=8` (ajouter `ecran=pause` ou `ecran=options`) : une photo de la partie.
- `vitrine=dossier` : plateau ouvert, une photo de chaque pièce.
- `partie fps` : note dans le journal le temps de calcul et de carte graphique de chaque image.
- `ouvert` : plateau ouvert, tout est visible.
- `tours=N` : nuit raccourcie à N tours (pour voir l'aube vite).
- `vitesse=X` : vitesse du joueur automatique (8 par défaut).
- `intro` : joue l'ouverture même en essai ; `talents` : talents des voleurs ; `gros_plans` : gros plans forcés.
- `ambiance=nuit|lune|lampes` ; `sans_gros_plans`.
- `chahut` : essai de solidité, un faux joueur impatient met en pause et reprend en pleine animation, saute les dés, ouvre l'aide, replie le carnet, change de voleur suivi. `fps` note aussi la mémoire.
- `sauver` : le joueur automatique écrit quand même la sauvegarde et le film du casse (sinon les essais ne touchent pas aux fichiers du joueur).
- `film=dossier` (avec `film_max=N`) : enregistre l'écran en images 960 × 540, 12 par seconde de jeu, à assembler en vidéo.

Le journal du jeu : `%USERPROFILE%\AppData\LocalLow\iomino\Fric-Frac\Player.log` (ou `-logFile` à la ligne de commande).

## Organisation

- `Assets/Runtime/Rules` : règles en C# pur, sans Unity. Tests : `Tests/Rules` (`dotnet run -c Release -- 300` avec le dotnet fourni par Unity) : tests du livret, 300 parties au hasard, sauvegardes rejouées.
- `Assets/Runtime/View` : villa, pions et meubles, calques de cases et brouillard, caméra, son.
- `Assets/Runtime/Ui` : menu, interface de partie, options, déroulé des gestes (`GameView`).
- `Assets/Editor` : `Sync` copie `../assets` et `../data` dans `Assets/Resources` (copies ignorées par git), `Setup` règle le projet, `Build` construit la version PC.
