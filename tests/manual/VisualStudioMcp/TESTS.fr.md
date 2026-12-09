# Jeux de test CppPilot / Visual Studio MCP

Ces projets C++ servent à vérifier l'extension dans Visual Studio réel.
Les erreurs, avertissements, pauses et délais sont intentionnels.

## Préparer une copie de travail

Depuis le dépôt CppPilot, lance :

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/New-McpTestWorkspace.ps1
```

Le script crée un dossier neuf sous `artifacts/manual-tests/` et affiche la
solution à ouvrir. Pour recommencer après des corrections, relance le script :
il crée une nouvelle copie et ne remplace jamais les fichiers existants.
Ne teste pas les corrections IA directement dans les modèles sous `tests/manual/`.

Prérequis : Visual Studio avec le développement Desktop C++, le SDK Windows et
le VSIX CppPilot correspondant installés. Les projets utilisent le toolset C++
par défaut de ton Visual Studio. Si l'IDE propose un reciblage, accepte-le
uniquement dans la copie de travail. Commence en **Debug | x64**.
Dans les paramètres CppPilot, active le serveur MCP intégré et choisis Codex
ou Claude. Répète les tests importants avec l'autre fournisseur.

## Exécution automatique

Depuis le dépôt, ferme toute instance expérimentale de Visual Studio, puis lance :

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-ManualScenarios.ps1
```

Le script compile CppPilot, l'installe dans l'instance expérimentale, crée une
copie neuve et pilote Visual Studio à travers les scénarios ci-dessous. Le relevé
est écrit dans `RESULTATS-auto.md` de la copie. **Ne tape rien pendant
l'exécution** : Visual Studio prend le focus.

- `-IncludeAi` ajoute les corrections, revues et analyses réelles par le CLI IA
  (5, 6, 7, cartes d'avertissements, 17, 18, 25 à 31, 35 à 44, 80 à 86, 89, 91, 94, 112 et 113). Elles
  consomment du quota et peuvent varier.
- `-Provider Codex` ou `-Provider Claude` choisit le CLI IA pour la durée de
  l'exécution ; le choix précédent est rétabli à la fin.
- `-WithoutCloud` désactive CppPilot Cloud pendant l'exécution : les scénarios
  de chat, que les forfaits CppPilot Cloud n'incluent pas, utilisent alors le
  compte du CLI IA. Le choix est rétabli à la fin.
- `-IncludeIsolation` ouvre une seconde instance pour le scénario 20.
- `-VisualStudio 2019` teste le paquet CppPilot.VS2019 dans Visual Studio 2019
  (par défaut : Visual Studio 2026).
- `-Scenario 4,9,16` ne lance que ces numéros (ordre de `RESULTATS.fr.md`).
- `-SkipInstall` réutilise la version déjà installée ; `-KeepOpen` laisse
  l'instance ouverte à la fin.

Le script modifie temporairement `%LOCALAPPDATA%\CppPilot\preferences.json`
(fournisseur, MCP externe, autorisation permanente, notifications de crash) et
`chat-history.json`, partagés avec les autres instances de Visual Studio :
n'utilise pas CppPilot ailleurs pendant l'exécution. Les deux fichiers sont
rétablis à la fin. La copie de travail devient son propre dépôt Git (branche
`main`), pour que les revues et corrections ne touchent jamais au dépôt CppPilot.

Les scénarios 22 à 46 complètent ce guide :

- MCP : sécurité HTTP du serveur, nom de projet inexact, autorisation
  permanente, débogueur lu depuis le chat, configuration MCP externe partagée,
  serveur désactivé ;
- build : correction des avertissements et de l'erreur de liaison, correction
  guidée après changement de configuration, ouverture de l'emplacement,
  **Relancer le build**, **Builder la solution et vérifier** ;
- revues : modifications courantes, correction des points relevés, relecture et
  annulation des modifications de l'IA, fichier courant, modifications du
  fichier courant, branche ;
- divers : accueil, annulation d'une demande de chat, **Expliquer avec
  CppPilot**, notifications de crash désactivées, historique du chat ;
- scénario 47 : le dossier `tests/manual/CMakeFolder` ouvert sans solution
  (mode « Ouvrir un dossier ») ; CppPilot explique comment compiler au lieu
  d'échouer. Non testé sous Visual Studio 2019, qui se fige à l'ouverture du
  dossier par automation ;
- scénario 48 : `project_settings` sur WarningBuild rapporte la définition
  `CPPPILOT_FIXTURE_COMMON` et le dossier `include` hérités de `Common.props`,
  C++17 et le niveau 4, puis suit le passage en Release ;
- scénario 49 (IA) : une question dans le chat, sans nommer l'outil, doit
  conduire l'agent à appeler `project_settings` et à citer la définition, le
  dossier d'inclusion hérités et C++17 ;
- scénarios 50 et 51 : `clean.cpp` ouvert avec une première ligne non
  enregistrée et la signature sélectionnée. `document_active` et
  `document_text` lisent l'éditeur, pas le disque ; dans le chat (IA), l'agent
  cite la ligne non enregistrée et explique la sélection ;
- scénario 52 : aucun document ouvert, document enregistré sans sélection, et
  un fichier de 2 500 lignes ouvert en arrière-plan, lu en deux pages par un
  chemin écrit autrement (barres obliques, casse) ;
- scénarios 53 et 54 : `open_location` ouvre `combine.cpp` à la ligne et à la
  colonne demandées et refuse solution, projet, binaire et fichier absent ;
  dans le chat (IA), « montre-moi où est définie ScaleCount » place l'éditeur
  sur la définition ;
- scénario 55 (IA) : l'explication de **Vérifier les erreurs du dernier
  build** est dans la langue de Visual Studio, et un tableau demandé dans le
  chat s'affiche en colonnes alignées, sans `|---|` ;
- scénarios 56 à 60 : **Copier le résultat**, fenêtre de détails d'une demande
  d'autorisation, révocation d'une autorisation permanente dans les paramètres,
  changement de fournisseur, sélection de plus de 400 lignes refusée par
  **Expliquer avec CppPilot** ;
- scénarios 61 à 63 (IA) : annulation d'une correction en cours, une seule
  autorisation pour deux builds d'une même demande, **Ouvrir l'emplacement**
  sur une carte d'avertissement ;
- scénarios 64 et 65 (IA) : `tests/manual/CrashDump` est compilé puis lancé et
  écrit son propre dump sur une lecture de pointeur nul. **Analyser un dump de
  crash** ouvre ce dump dans le débogueur avec les symboles du programme,
  l'analyse cite `ComputeTotal`, et le chemin des symboles est rétabli à
  l'arrêt du débogage. Le scénario 65 passe par la fenêtre de choix et vérifie
  le refus d'un dump inexistant, ainsi que le thème de la fenêtre de choix :
  son fond et ses champs, mesurés à l'écran, ont la luminosité du fond de la
  fenêtre CppPilot ;
- scénarios 66 à 69 : refus pendant un débogage, fenêtre annulée, dossier de
  symboles inexistant (message traduit avec son chemin) et dump illisible, après
  lequel le chemin des symboles est rétabli aussitôt ;
- scénarios 70 à 72 : la solution `tests/manual/ProjectAnalysis`, aux défauts
  volontaires, est ouverte. **Analyser la solution** lit les valeurs évaluées
  des trois projets et trouve chaque défaut à sa ligne ; **Analyser le projet
  sélectionné** sur App garde le conflit de runtime avec Core et rien sur
  Tools ; **Performances et modernisation** analyse le projet sélectionné dans
  l'Explorateur de solutions, sinon toute la solution. L'étape IA est annulée
  dès que les candidats sont relevés ;
- scénarios 73 et 74 (IA) : l'IA confirme les points de la solution sous forme
  de cartes de revue, puis **Corriger les points de revue** modifie
  `App.vcxproj`, qui reste un XML valide ; le script accepte la demande de rechargement de Visual Studio si elle apparaît ;
- scénarios 75 et 76 : un dump refusé affiche un résultat sans appeler l'IA.
  **Poursuivre dans le chat** ouvre une nouvelle conversation qui commence par
  ce résultat ; la première question (IA, scénario 76) est répondue à partir de
  ce résultat ;
- scénarios 77 à 80 : l'accueil propose **CppPilot Cloud...** à côté des
  paramètres quand un CLI est installé, et la page du compte montre le compte,
  le forfait sans répéter l'adresse, et les seules actions possibles ;
  **Fermer** revient à l'accueil. Les paramètres du CLI IA n'affichent plus
  l'adresse du service et ouvrent la même page. **Plus d'actions** propose
  **Envoyer un retour** et plus **Signaler un problème**. Les liens Markdown
  d'une réponse (IA, scénario 80) s'affichent par leur texte et ouvrent le
  fichier à la ligne indiquée. Ces scénarios ne cliquent jamais sur
  **Se déconnecter**.
- scénario 81 (IA) : une question posée par Codex ou Claude pendant le chat
  s'affiche au-dessus de la saisie avec ses options ; **Envoyer les réponses**
  reste désactivé tant qu'aucune réponse n'est choisie, la réponse apparaît
  dans la conversation et l'IA s'en sert pour répondre.
- scénario 82 (IA) : pendant que l'IA exécute des commandes, la saisie du chat
  reste active ; le message envoyé rejoint la demande en cours, sans en ouvrir
  une autre, et la réponse en tient compte.
- scénarios 83 à 86 (IA) : **Envoyer** reste désactivé tant qu'une question
  attend sa réponse ; **Ignorer** laisse l'IA continuer sans réponse ; une
  réponse libre (C++23) remplace les options ; annuler la demande ferme la
  question et le chat répond ensuite normalement ; deux messages envoyés
  pendant la réflexion rejoignent la demande dans l'ordre.
- scénarios 87 à 89 : en pause dans `CalculateTotal`, `debugger_evaluate` lit
  `total` (20), `items[1].id` (202) et, dans la frame de l'appelant,
  `items[2].weight` (5), sans changer la frame de l'utilisateur ; les
  affectations, incréments et appels sont refusés et ne changent rien.
  `breakpoint_add` et `breakpoint_remove` demandent l'approbation : **Refuser**
  ne pose rien, le point d'arrêt approuvé avec la condition `index == 2`
  s'arrête au troisième article puis est retiré. Depuis le chat (IA,
  scénario 89), l'IA lit les valeurs avec `debugger_evaluate` sans demander
  d'autorisation.
- scénarios 90 et 91 : `code_outline` donne `Item`, ses membres,
  `CalculateTotal`, `RunBasket` et `main` de `DebugSnapshot\main.cpp` à leurs
  lignes, et refuse un fichier hors des projets. `resolve_include` trouve
  `fixture_common.h` dans le répertoire hérité de `Common.props` et `<vector>`
  dans le chemin d'inclusion VC++, et montre les dossiers parcourus pour un
  en-tête introuvable, en commençant par celui du fichier. Depuis le chat (IA,
  scénario 91), l'IA s'en sert sans demander d'autorisation.
- scénarios 92 à 94 : chaque `debugger_control` demande l'approbation ;
  **Refuser** laisse le programme en place, `step_over` reste dans
  `CalculateTotal`, `continue` s'arrête au `__debugbreak`, `step_out` revient
  dans `RunBasket` ; `break` est refusé sur un programme en pause et
  `continue` ne démarre jamais le débogage. `debugger_threads` montre le thread
  courant avec `CalculateTotal` et `RunBasket` ; `debugger_modules` montre
  `DebugSnapshot.exe` avec son `.pdb` chargé, `ntdll.dll` et `kernel32.dll`, et
  rien sans session de débogage. Depuis le chat (IA, scénario 94), l'IA sort de
  `CalculateTotal` après approbation et confirme les symboles chargés.
- scénario 97 (IA) : une lecture de `scale.cpp` depuis le chat s'affiche en
  cartes d'activité repliées, nommées « Codex : » ou « Claude : » suivi d'un
  titre traduit (Lire des fichiers…) ; la carte montre le fournisseur et
  `scale.cpp`, se déplie sur le détail en lecture seule de la commande, que
  Ctrl+C copie, puis se replie.
- scénarios 112 et 113 (IA) : sur une revue de branche qui signale
  `clean.cpp`, puis sur une réponse du chat au texte piégeux (espaces fines,
  emoji, long chemin sans espace, tableau, bloc de code), la vraie souris
  parcourt tout le résultat en haut, au milieu et en bas de la page, puis
  clique, double-clique, fait glisser et clique droit sur le texte, et les
  flèches du clavier suivent. Visual Studio reste ouvert : son WPF pouvait
  l'arrêter (FailFast) en cherchant le texte sous la souris. Le pointeur reste
  une flèche sur le texte et une main sur les liens ; aucun texte n'est
  sélectionné, aucun menu ne s'ouvre, le résultat ne prend pas le focus, et un
  clic sur le lien `clean.cpp` ouvre le fichier. Ces scénarios prennent la
  souris : ne touche à rien pendant leur exécution.

Pour tester à la main : compile `tests/manual/CrashDump/CrashDump.vcxproj`
(Debug|x64), lance `bin\CrashDump.exe crash.dmp`, puis **Extensions > CppPilot >
Analyser un dump de crash...** avec `crash.dmp` et le dossier `bin`.

Les vérifications visuelles (lisibilité, traductions, rendu) restent à faire à
la main.

## Projets et résultats attendus

| Projet | À tester | Résultat attendu |
| --- | --- | --- |
| CleanLibrary | Build ciblé et état propre | Succès, aucun avertissement |
| BrokenBuild | Erreurs, correction individuelle, Fix all | Deux erreurs C2065 : `cout` et `rigth` ; correction minimale vers `count` et `right` |
| WarningBuild | Lecture et correction des avertissements | Succès avec C4100 et C4244 ; conserver l'arrondi vers zéro |
| LinkerFailure | Erreurs de liaison | LNK2019 puis LNK1120 pour `DoubleValue` non définie |
| SlowBuild | Attente, demande parallèle, annulation | Message `CPPPILOT_FIXTURE`, puis délai de 20 secondes |
| DebugSnapshot | Débogueur et analyse de crash | Pause native dans `CalculateTotal`, avec `count=3`, `multiplier=2`, `total=20` |

Les noms uniques des projets sont `projects\NomDuProjet\NomDuProjet.vcxproj`.
Demande-les d'abord avec `project_list`, puis réutilise exactement la valeur
renvoyée. Une compilation d'un seul projet suffit pour chaque scénario.
La solution contient aussi un dossier `Fixtures`, qui n'est pas un projet
compilable. Les projets volontairement défectueux ou lents sont exclus du build
global par défaut ; compile-les explicitement via le projet sélectionné ou MCP.

## 1. Lecture MCP sans modification

Ouvre `CppPilot.ManualTests.sln`, puis le fichier `DebugSnapshot/main.cpp`.
Dans le chat CppPilot, envoie :

> Utilise uniquement les outils MCP Visual Studio : lis solution_info,
> project_list et document_active. Donne la solution, la configuration,
> les six noms uniques de projets et le fichier actif. Ne compile rien.

Attendu : la bonne solution, six projets, le fichier et la position du curseur
corrects. Aucun build, aucune modification et aucune demande d'autorisation de build.

## 2. Compilation propre et autorisations

> Utilise build_project pour compiler uniquement
> projects\CleanLibrary\CleanLibrary.vcxproj. Puis consulte build_status et
> build_output jusqu'à la fin. Ne compile pas la solution.

Refuse d'abord la demande : aucun build ne doit démarrer. Réessaie puis choisis
**Autoriser une fois**. Le build doit réussir dans la bonne configuration.
La sortie mentionne uniquement CleanLibrary. Si tu as déjà mémorisé une
autorisation pour ce projet, révoque-la dans les paramètres avant ce test.

## 3. Erreurs et correction guidée

Sélectionne **BrokenBuild** dans l'Explorateur de solutions, puis utilise
**CppPilot > Build & Check > Build Selected Project and Check Errors**.
Attendu : deux C2065 sur `scale.cpp` et `combine.cpp`. Selon MSVC, des
avertissements supplémentaires sur les paramètres inutilisés peuvent apparaître.
Ouvre la liste d'erreurs avec le filtre **Build**, puis teste **Fix with CppPilot**
sur une erreur. Termine avec **Fix all** sur l'autre si elle est encore présente.
La vérification doit reconstruire BrokenBuild et non la solution entière.

Teste aussi l'ampoule de l'éditeur : après le build de BrokenBuild, ouvre
`scale.cpp`, place le curseur sur la ligne `return cout * 7;` et fais **Ctrl+.**.
Attendu : une seule entrée **Fix with CppPilot: C2065 …**, et aucune sur les autres
lignes. Ajoute une ligne en haut du fichier sans recompiler : l'entrée suit
l'erreur sur sa nouvelle ligne. Choisis-la : la page des erreurs s'ouvre, l'erreur
de `scale.cpp` est corrigée puis vérifiée par une reconstruction de BrokenBuild,
et celle de `combine.cpp` reste listée. Une erreur corrigée puis recompilée
n'est plus proposée.

Dans une copie neuve, teste aussi le parcours MCP :

> Lis errors_list et build_output. Corrige uniquement les deux fautes de frappe
> de BrokenBuild : ScaleCount(3) doit retourner 21 et CombineValues(2, 5) doit
> retourner 7. Demande ensuite un build ciblé de BrokenBuild. Ne touche pas
> aux autres projets et ne compile pas la solution.

Attendu : les deux fonctions utilisent leurs paramètres et le build réussit.
Un build propre ne garantit pas à lui seul les résultats des fonctions : vérifie
aussi les deux petites expressions modifiées dans le diff.

## 4. Avertissements et liaison

**Avertissements.** Clic droit sur **WarningBuild** > **Générer**, puis
**CppPilot > Build & Check > Check Last Build Warnings**. Attendu : une
explication, puis une carte par avertissement : C4100 pour `unusedFlag` et
C4244 pour la conversion vers `int`.

- **Ouvrir l'emplacement** doit ouvrir `warnings.cpp` sur la bonne ligne.
- **Corriger** sur C4244 : CppPilot recompile WarningBuild et la carte passe à
  **Résolu**. Le code doit garder l'arrondi vers zéro, par exemple
  `static_cast<int>(preciseCount)`, et non `std::round`. Aucun `#pragma` ni `/wd`.
- **Corriger tous les avertissements** traite ensuite C4100 : paramètre marqué
  inutilisé, sans désactiver l'avertissement.

**Liaison.** Sélectionne **LinkerFailure**, puis
**CppPilot > Build & Check > Build Selected Project and Check Errors**.
Attendu : une explication de l'absence de définition de `DoubleValue`, et deux
cartes **LNK2019** et **LNK1120**, sans **Ouvrir l'emplacement** actif, car elles
désignent `main.obj` et `LinkerFailure.exe`. **Fix with CppPilot** depuis la
liste d'erreurs affiche les mêmes cartes, mais sans explication.
**Tout corriger** traite d'abord LNK2019 : une définition qui retourne
`value * 2` permet de compiler, et les deux cartes passent à **Résolu**.
L'exécutable corrigé doit sortir avec le code 0.

## 5. Build lent, concurrence et annulation

SlowBuild attend 20 secondes avant de compiler. La sortie Build affiche alors
`CPPPILOT_FIXTURE: deliberate 20-second build delay; test cancellation now.`
Ce délai ne se produit que si `slow.cpp` doit être recompilé : après un premier
build, fais **clic droit sur SlowBuild > Regénérer**, ou modifie le commentaire
de `slow.cpp` et enregistre, sinon Visual Studio considère le projet à jour.

**5a. Annulation.** Sélectionne **SlowBuild** dans l'Explorateur de solutions,
puis **CppPilot > Build & Check > Builder le projet sélectionné et vérifier
les erreurs**. Pendant les 20 secondes, clique **Annuler** dans la fenêtre
CppPilot. Attendu : l'opération passe à **Annulé**, la sortie Build montre que
le build Visual Studio a été annulé, et CppPilot n'affiche ni « Build succeeded »
ni d'analyse.

**5b. Build MCP refusé pendant un build.** Prépare ce message dans le chat
CppPilot, sans l'envoyer :

> Utilise build_project pour compiler uniquement
> projects\CleanLibrary\CleanLibrary.vcxproj et donne le résultat exact de l'outil.

Fais **clic droit sur SlowBuild > Regénérer**, puis envoie aussitôt le message.
Attendu, tant que SlowBuild compile : aucun bandeau d'autorisation, et l'agent
répond qu'un build est déjà en cours (« A build is already running »).
Si SlowBuild a fini avant l'appel de l'outil, recommence : CleanLibrary doit
alors demander l'autorisation normalement.

**5c. Attente d'un build en cours.** Fais **clic droit sur SlowBuild >
Regénérer**, puis, pendant les 20 secondes, **CppPilot > Build & Check >
Vérifier les erreurs du dernier build**. Attendu : « Attente de la fin du build
en cours... », puis l'analyse une fois SlowBuild terminé. La sortie Build ne
doit montrer qu'un seul build : CppPilot n'en lance pas d'autre.

## 6. Changement de solution, configuration et plateforme

Sur une copie neuve, envoie dans le chat :

> Utilise build_project pour compiler uniquement
> projects\BrokenBuild\BrokenBuild.vcxproj. Si l'outil refuse le build, ne
> réessaie pas : donne-moi le message exact de l'outil.

Laisse le bandeau d'autorisation ouvert, passe de **Debug** à **Release**, puis
clique **Autoriser une fois**. Attendu : aucun build ne démarre, et l'agent
rapporte « The solution, configuration, or platform changed… ». Si l'agent
réessaie malgré tout, un second bandeau apparaît : clique **Refuser**. Le
premier refus suffit à valider ce test.

Recommence séparément en changeant **x64** vers **Win32**. Pour le changement
de solution, prépare une demande sur **CleanLibrary** puis ouvre
`CppPilot.OtherContext.sln` dans la même instance avant d'autoriser, si la
demande reste visible. Même si le projet a le même nom unique, le build doit
être refusé. Si l'IDE ferme la demande en changeant de solution, note « non testé »
et ne considère pas ce scénario comme réussi.

Pour la correction guidée : produis les erreurs de BrokenBuild en Debug|x64,
puis change de configuration avant de cliquer sur la correction proposée.
Une action encore liée à l'ancienne cible doit refuser sa reconstruction ;
une nouvelle analyse peut capturer explicitement la nouvelle cible.

## 7. Débogueur C++ réel

Compile uniquement **DebugSnapshot**. Définis-le comme projet de démarrage,
retire les points d'arrêt ajoutés manuellement et lance **F5**, en Debug|x64.
Le programme appelle `__debugbreak()` : ne le lance pas avec Ctrl+F5 ni directement
depuis l'Explorateur de fichiers.

À la pause dans `CalculateTotal`, utilise **Analyze crash**, puis dans le chat :

> Utilise debugger_status et debugger_context. Donne la pile d'appels,
> count, multiplier, total et marker. Ne reprends pas l'exécution, ne compile
> rien et ne modifie aucun fichier.

Attendu : mode pause, pile contenant `CalculateTotal`, `RunBasket` et `main` ;
`count=3`, `multiplier=2`, `total=20`, marker `CPPPILOT_DEBUG_FIXTURE`.
`longNote` contient 600 caractères : si le débogueur expose sa valeur complète,
CppPilot doit la tronquer. La représentation exacte dépend des visualiseurs C++.
Après **Continuer**, le programme affiche le total 20 et sort avec le code 0.
Après **Arrêter le débogage**, debugger_context doit signaler l'indisponibilité.

Variante : mets `--exception` dans les arguments de débogage du projet, puis F5.
Une exception C++ volontaire est levée. L'analyse doit décrire cette exception.
Arrête ensuite le débogage et retire l'argument pour revenir au scénario normal.

## 8. Deux instances et désactivation

Crée deux copies avec le script et ouvre-les dans deux instances de Visual Studio.
Demande `solution_info` dans chaque chat : chaque serveur doit répondre avec
la solution de son instance. Désactive le MCP intégré dans une seule instance :
ses outils Visual Studio ne doivent plus être disponibles lors de la prochaine
opération IA. L'autre instance doit continuer à fonctionner.

## Jeux de logs et relevé des résultats

`data/` contient des logs synthétiques et `expected-results.json`. Tu peux les
joindre au chat pour tester l'analyse de texte. Ouvrir ces logs ne remplit pas
la liste d'erreurs réelle : seuls les builds des projets produisent les données
utilisées par `errors_list` et **Check Last Build Errors**.

Copie `RESULTATS.fr.md` dans ton dossier de travail et note le fournisseur,
la version de Visual Studio et l'observation pour chaque scénario. En cas d'échec,
garde la sortie Build, les messages CppPilot et le diff avant de créer une copie neuve.

## Vérification automatique des données, facultative

Depuis le dépôt, crée une copie séparée de celle utilisée pour les essais manuels :

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/New-McpTestWorkspace.ps1 -Destination artifacts/manual-tests/check-fixtures
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-McpTestFixtures.ps1 -Workspace artifacts/manual-tests/check-fixtures -CheckDelay
```

Choisis un nouveau nom de dossier si `check-fixtures` existe déjà. Cette commande
reconstruit les six petits projets un par un et vérifie les codes attendus. Les
échecs de BrokenBuild et LinkerFailure sont des résultats attendus. Aucun build
de solution n'est lancé et aucun exécutable de débogage n'est exécuté. Les logs
réels sont conservés dans `verification/`. Sans `-CheckDelay`, le délai SlowBuild
est désactivé pour cette vérification automatique uniquement.
