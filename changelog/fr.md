# Journal des modifications

## [Unreleased]

### Nouveautés

- La page **Défis** permet désormais de terminer aussi les quatre défis **Sea Legends**.

### Corrections

- La **Cabine d’essayage** ne propose plus les cinq armes et boucliers de compétition des duels, une cape inachevée pour Damiane, ni l’Esprit animal, qui n’est pas un équipement.
- Page **Maison** : les fichiers exportés de certaines maisons construites en 2.07 ne pouvaient pas être réimportés, car ils étaient jugés endommagés. Les fichiers déjà exportés peuvent désormais être importés.

## [1.13.0]

### Nouveautés

- La nouvelle page **Cabine d’essayage** de **Personnage** montre Kliff, Oongka et Damiane en 3D avec le visage, l’équipement et les teintures de votre sauvegarde. Essayez un ensemble entier ou une seule pièce, masquez des emplacements, annulez ou rétablissez vos essais et teignez chaque partie comme dans le jeu, avec son matériau et son niveau d’usure. **Appliquer à la sauvegarde** modifie ensuite vos objets ou crée ceux qui manquent dans l’inventaire. La page **Teinture** s’appelle désormais **Partage de teintures**. Le jeu doit être installé.
- **Personnage → Partage de teintures :** les teintures peuvent désormais être importées dans une sauvegarde où rien n’a encore été teint.
- La page **Familiers et montures** permet de changer ou de retirer la roue, la lanterne, la soute et le siège conducteur d’une carriole.
- La page **Maison** permet d’importer directement dans une maison déjà construite et meublée. Les meubles disparaissent, et la confirmation indique combien de ceux placés depuis l’inventaire ne reviendront pas en objets.

### Corrections

- La fenêtre de renommage de la page **Familiers et montures** ne parle plus de mercenaire.
- La page **Boutique** n’affiche plus un magasin fermé comme ouvert. Chaque magasin est désormais ouvert, fermé ou non possédé.
- Page **Maison** : les données de placement des décorations d’une maison importée d’un fichier `.shimport` pouvaient être altérées quand le jeu enregistrait à nouveau. Pour réparer une maison déjà importée, importez de nouveau le même fichier.

### Divers

- CDSE démarre et ouvre les sauvegardes plus vite, et le changement d’onglet reste rapide quel que soit le nombre d’onglets déjà ouverts. Le téléchargement pèse environ 8 Mo de plus.
- **Partage de teintures** affiche désormais le **Niveau d’usure** (0–100) comme dans le jeu, au lieu d’un pourcentage de saleté.

## [1.12.1]

Mis à jour pour Crimson Desert 2.07.03. Les objets, meubles, connaissances et noms suivent le jeu, dont les meubles du festival d'hiver, la Boîte de marchandises à la dérive et les Boutiques de ruelle des contrebandiers, et les compagnons affichent les compétences de travail ajoutées par la mise à jour.

### Corrections

- CDSE vérifie si la sauvegarde de destination a changé avant d’écrire dans `lobby.save`. Dans le même emplacement, l’enregistrement s’arrête si le fichier de salon chargé a disparu ou si des données autres que le compteur de numéros ont changé.
- Pendant la synchronisation ou la recherche de mises à jour, les boutons de paramètres qui ne réagissaient pas aux clics sont désormais désactivés.

### Divers

- Le paquet sans mises à jour en ligne s’appelle désormais `CDSE-<version>-windows-x64_manual-update.zip` (auparavant `-noupdate`), pour que le paquet standard apparaisse en premier sur GitHub.

## [1.12.0]

Mise à jour pour Crimson Desert 2.07.01, y compris la construction libre.

### Nouveautés

- **Quêtes principales et Quêtes de faction** permettent de suivre votre progression par chapitre, région et faction. Si une quête se bloque, vous pouvez réinitialiser une étape clé ou la marquer comme terminée. Faites d’abord une copie de votre sauvegarde et vérifiez les changements. Seul le journal est modifié. Les événements et récompenses ignorés ne sont pas déclenchés automatiquement.
- Le nouveau mode **Édition au-delà des limites du jeu** est désactivé par défaut. Activez-le dans **Paramètres → Édition et limites**, puis choisissez les options une par une, par exemple pour récupérer une quête, dépasser la capacité d’un sac ou recruter plus de 100 ouvriers invités.
- Les **paramètres** permettent de choisir la vue au démarrage, quand créer des copies et combien en garder. Adoptez le thème Windows, prévisualisez vos couleurs ou affichez plus de contenu à 80 % ou 90 %.

### Corrections

- La **sélection de sauvegarde** actualise la version du jeu quand un emplacement est remplacé. Si le fichier change pendant la confirmation, vous êtes invité à le rouvrir.

### Divers

- Le changement de langue, l’ouverture de la fenêtre d’importation des teintures et l’importation des aménagements de boutique sont plus rapides.
- **SaveUltimate 1.9.0 ou antérieur** nécessite une première mise à jour manuelle. Fermez l’éditeur, faites une copie de son dossier, décompressez le ZIP standard de CDSE dans le dossier d’origine et lancez CDSE.exe. À partir de CDSE 1.10.0, la mise à jour se fait comme avant.

## [1.11.3]

Mis à jour pour Crimson Desert 2.07.00. Les listes d'objets, de meubles, de défis et de collection suivent la mise à jour (entrées retirées supprimées et 24 clôtures DLC ajoutées au catalogue de mobilier), et la synchronisation des données du jeu lit les images des compagnons d'une installation 2.07.00.

### Corrections

- **Personnage → Teinture :** les sauvegardes de la version 2.07.00 affichent et acceptent de nouveau les teintures. La mise à jour a renommé un champ des données de teinture : l'éditeur ne pouvait pas les lire et refusait de les appliquer.

## [1.11.2]

### Corrections

- **Objets → Collection :** le bouton Charger les données peut de nouveau être utilisé ; il restait grisé.
- **Objets → Inventaire :** Libérer l'objet important ne déplace plus d'objets vers un inventaire sans place ; comme les autres modifications, il indique que le sac n'a pas assez d'emplacements libres.
- **Choisir une sauvegarde :** un double-clic ou Entrée maintenue ne lance plus deux fois l'ouverture d'une sauvegarde, et fermer la fenêtre pendant le chargement n'affiche plus d'erreur.
- **Démarrage :** une sauvegarde transmise à l'éditeur au démarrage (par exemple déposée sur CDSE.exe) s'ouvre désormais aussi au premier lancement, après la synchronisation des données du jeu proposée ; elle restait fermée.
- **Tous les onglets :** les fenêtres contenant un tableau, comme Choisir une sauvegarde et la recherche d'objets, sont libérées à leur fermeture ; la mémoire utilisée par l'éditeur augmentait à chaque ouverture.
- **Mise à jour :** quand une nouvelle version ne démarre pas et que l'éditeur revient en arrière, un fichier retenu par un autre programme (un antivirus par exemple) n'empêche plus de restaurer les autres ; l'éditeur lui-même pouvait manquer.
- **Objets → Inventaire, Échange d'objet (rachat), Personnage → Équipement :** changer de langue met immédiatement à jour l'en-tête de colonne Propriétaire / Magasins au lieu de garder la langue précédente jusqu'au changement d'onglet.
- **Décoration → Maison :** les plans avec des piliers au bord de la zone de construction, qui la dépassent d'un demi-mètre comme dans le jeu, peuvent désormais être importés ; ils étaient refusés comme hors de la zone de construction. Une maison dont des structures sortent de ce que le jeu permet de construire, ou qui installe plus de 1 500 objets (construite avec des mods), avertit désormais que le jeu peut devenir instable sans cette mod, puis est importée si vous confirmez.
- **Décoration → Maison :** les plans `.shimport` avec des escaliers sans rampe peuvent désormais être importés ; ils étaient signalés comme endommagés.

### Divers

- **Décoration → Maison :** la confirmation d'import est plus courte : ce que fait tout import vient d'abord, puis un avertissement pour les maisons construites avec une mod et les éléments omis, seulement quand ils s'appliquent. La note sous les décomptes d'une maison a disparu.
- **Tous les onglets :** l'éditeur est optimisé ; le démarrage, le changement d'onglet et la lecture des sauvegardes sont plus rapides.

## [1.11.1]

Mis à jour pour Crimson Desert 2.06.01. Seules les sauvegardes de la version du jeu vérifiée sont désormais testées ; les sauvegardes 2.x antérieures s'ouvrent et se modifient toujours.

### Divers

- **Mise à jour :** la fenêtre de mise à jour affiche les notes de version avec leurs titres, listes et caractères gras au lieu de texte brut.

## [1.11.0]

### Nouveautés

- **Décoration → Catalogue de mobilier :** un nouvel onglet liste tout le mobilier du catalogue de mobilier du jeu (2.06), avec son coût de placement en ressources du camp et ses statistiques (Service, Exploitation forestière, Forgeage…). Filtrez par onglet, enregistrement ou statistique, et cochez les meubles non enregistrés pour les enregistrer ensemble. L'objet n'est pas nécessaire.
- **Décoration → Boutique :** exportez les décorations placées dans une boutique vers un fichier et importez-les dans la même boutique, dans cette sauvegarde ou une autre. Elles entrent comme placées depuis le catalogue de mobilier ; les récupérer ne donne aucun objet.
- **Décoration → Étang, Cage à insectes :** de nouveaux onglets listent les poissons de l’étang du camp et les insectes de la cage à insectes, avec, comme dans le jeu, l’occupation sur 30 et le nombre de créatures uniques. Ajoutez les espèces que le jeu accepte comme objets, jusqu’à 30 et une de chaque créature unique, ou retirez-les. Le jeu doit d’abord y en avoir mis un.
- **Familiers et montures :** une espèce déjà possédée peut être ajoutée de nouveau, sauf celles que le jeu n’a qu’en un exemplaire, comme les chevaux légendaires Royal, Rokade et Camora, Phénix ou Navire de commandement de l’Est.
- **PNJ → Mercenaires :** Appliquer l'apparence de l'équipement donne à un mercenaire de corps à corps ou à distance l’apparence de tout casque, armure, gants, chaussures ou cape qu’il peut porter. Un objet que vous possédez est copié comme dans le jeu et reste à vous ; si vous en avez teint un, vous choisissez ses couleurs ou celles par défaut. × retire une apparence, Réinitialiser l'apparence les retire toutes. Les hommes portent des vêtements d’homme, les femmes des vêtements de femme ; les recrues du festival ne changent pas d’apparence.
- **Choisir une sauvegarde :** chaque sauvegarde indique la version du jeu qui l'a enregistrée en dernier. Vert : la version avec laquelle cette version de l'éditeur a été vérifiée ; jaune : une autre version, qui demande confirmation avant l'ouverture ; rouge : 1.x, qui ne peut pas être ouverte.

### Corrections

- **Décoration → Maison :** les plans `.shimport` dont un emplacement de matériau est vide peuvent désormais être importés ; ils étaient signalés comme endommagés.
- **Décoration → Maison :** les plans `.shimport` importés ne mettent plus de papier peint de pièce sur les murs extérieurs, de plafond au-dessus des terrasses ouvertes ni d'ouvertures dans le sol loin des escaliers.
- **Sauvegarde/Restauration :** les sauvegardes d'un emplacement de jeu sont désormais dans un dossier `backups` commun à côté des dossiers d'emplacement, un dossier par emplacement ; le jeu les supprimait du dossier de l'emplacement chaque fois qu'il y sauvegardait. Les sauvegardes PRISTINE et du lobby gardent aussi une copie dans le dossier `backups/` de l'éditeur, dont les dossiers portent désormais le nom du compte et de l'emplacement au lieu d'un hachage. Les sauvegardes des anciens emplacements sont déplacées à l'ouverture de la partie.
- **Sauvegarde/Restauration, Docteur de sauvegarde :** une restauration ou une réparation ne signale plus d'échec quand la copie dans le dossier `backups/` de l'éditeur ne peut pas être écrite, et la restauration ne laisse plus alors la sauvegarde remplacée à l'écran ; un avertissement s'affiche, comme à l'enregistrement.
- **Tous les onglets :** copier des clés ou un chemin de fichier ne ferme plus l'éditeur quand un autre programme occupe le presse-papiers, et une erreur inattendue affiche désormais son code au lieu de fermer l'éditeur.
- **Objets → Inventaire :** le sac Objets spéciaux que la 2.06 a ajouté pour les récompenses de DLC et de Drops apparaît sous son nom au lieu de Dépôt 4 et a son propre filtre.
- **Codex :** retirer une connaissance retire aussi l’enregistrement de la façon dont elle a été apprise ; l’apprendre de nouveau l’enregistre à nouveau.
- **Décoration → Maison :** les structures ne comptent plus les cases de chemin. Structures et objets placés donnent maintenant le nombre Installé(s) du jeu, dans sa propre colonne, et les détails listent les deux par type.
- **Choisir une sauvegarde :** le menu du clic droit (Ouvrir la sauvegarde, Ouvrir l'emplacement du fichier, Copier le chemin du fichier) est maintenant traduit ; il s'affichait en anglais dans toutes les langues.

### Divers

- **Décoration :** le menu Vie quotidienne s’appelle désormais Décoration ; ses onglets sont Maison (ancien Décoration), Boutique (ancien Commerce), Catalogue de mobilier, Étang et Cage à insectes.
- **Tous les onglets :** quand une action n’est pas encore possible (ajouter à un étang vide, modifier les records de pêche avant la première prise, ajouter un mercenaire à une sauvegarde qui n’en a pas), la raison s’affiche désormais dans un encadré rouge, ou bleu quand un bouton de l’éditeur s’en charge (par exemple activer d’abord le terrain). Ce qui bloque tout un onglet s’affiche dans un bandeau sous son en-tête.
- **Fichiers :** maisons, teintures et décorations de boutique s’exportent désormais toutes en fichiers `.cdse`, et importer un fichier du mauvais type indique ce qu’il contient. Les fichiers `.suhouse` et `.sudye` ne sont plus lus.
- **PNJ → Mercenaires :** les détails affichent la présentation du mercenaire sous l’image au lieu de la liste de niveau, caractéristiques et compétences.
- **PNJ → Mercenaires :** le personnel de boutique n’est plus listé ; rien n’y peut être changé.

## [1.10.0]

Mis à jour pour Crimson Desert 2.06.00.

### Nouveautés

- **SaveUltimate devient CDSE** (Crimson Desert Save Editor), avec un nouveau logo, de nouvelles couleurs et polices. Le thème par défaut est CDSE Obsidienne ; l'ancien reste disponible sous le nom Charbon et or. Après une mise à jour depuis la 1.9.0, le programme garde le nom `SaveUltimate.exe` jusqu'à la mise à jour suivante, qui le renomme `CDSE.exe`. Les codes d'erreur commencent désormais par `CDSE-` au lieu de `SU-` ; les numéros sont inchangés.
- **Historique :** chaque modification est listée à droite. Cliquez pour revenir à ce moment ou avancer de nouveau (Ctrl+Y). L'enregistrement le conserve.
- **Objets → Base de données des objets :** ajouter des objets ordinaires à l'inventaire, un type ou plusieurs à la fois. Les emplacements nécessaires sont indiqués d'abord ; objets de quête, clés et documents ne peuvent pas être ajoutés.
- **Inventaire :** augmenter la quantité d'un objet non empilable, comme un équipement, ajoute autant de copies séparées avec la même amélioration, les mêmes emplacements et la même teinture.
- **Équipement :** chaque emplacement montre son équipement avec une image, comme pour les familiers, et le sélecteur ne liste que l'équipement abyssal compatible, chacun avec son effet : la valeur d'un équipement de caractéristique (Attaque +2, Vitesse de déplacement +4 %) ou l'effet d'un équipement de compétence, et la description du jeu au survol. Les listes d'objets n'ont plus la colonne Emplacement.
- **Nouveau menu Familiers et montures :** ajouter et supprimer familiers, chevaux, montures spéciales, carrioles et voiliers. Un voilier arrive avec sa voile et son canon. Supprimer un familier ou une monture supprime aussi son équipement. Quand une suppression est impossible, la raison est affichée : principal, lié à une quête ou chargé.
- **Familiers et montures → Équipement :** changer l'équipement des familiers, chevaux, montures spéciales, voiliers et de l'A.T.A.G., canons de navire et armes de l'A.T.A.G. compris. L'équipement est créé et remplace celui qui était porté.
- **Personnage → Teinture :** voir la couleur, la teinture, la matière et la saleté de chaque partie. Exporter une sélection ou la tenue de Kliff, Oongka ou Damiane dans un fichier ou sous forme de code à coller dans un message, et importer l'un ou l'autre. Pour chaque entrée, choisir lequel de vos objets reçoit la teinture, avec son emplacement, son amélioration et sa teinture actuelle, ou en créer un nouveau déjà teint.
- **Vie quotidienne → Décoration :** pivoter de 180° toute une maison de construction libre.

### Corrections

- Sélectionner une cellule ne coupe plus son texte.
- Codex : le niveau ne se vide plus après avoir été appliqué.
- Tous les mercenaires montrent un portrait du visage cadré comme dans la liste de mercenaires du jeu ; les 46 sans image en ont maintenant une.
- Compétences : Pêche aux objets n'est plus listée ; elle ne semble pas encore présente dans le jeu.

### Divers

- Nouveau menu Personnage : équipement, compétences et teinture.
- Les images des familiers, montures et poissons sont plus grandes, sans fond et propres à chaque couleur.
- Familiers et montures n'affiche plus le bétail, les poissons pêchés ni les données internes.
- Moins de boutons, deux par ligne ; les actions rares sont dans le menu ⋯.
- Toutes les fenêtres ont la barre de titre de l'éditeur.
- Les images du jeu synchronisées occupent environ un tiers de l'espace disque (590 Mo → 195 Mo) et la synchronisation est plus rapide. Le premier démarrage après la mise à jour resynchronise une fois.

## [1.9.0]

### Nouveautés

- **Vie quotidienne → Décoration :** activer les parcelles du DLC, exporter et importer des maisons.
- **PNJ → Familiers et montures :** réordonner les navires.
- **Français, allemand, espagnol et portugais du Brésil.**
- Les notes de mise à jour s'affichent dans la langue de l'éditeur.

### Corrections

- Codex : « Appris par » affichait « Aucun enregistrement » juste après l'ouverture d'une sauvegarde.
- Restaurer une sauvegarde en garde aussi une copie dans le dossier `backups/` de l'éditeur.

### Divers

- L'aide des onglets est plus claire. L'aide de Sauvegarde/Restauration indique que chaque fichier garde ses 10 sauvegardes les plus récentes.
