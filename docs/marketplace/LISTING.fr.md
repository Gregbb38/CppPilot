# CppPilot — texte Marketplace en français

## Titre

CppPilot

## Description courte

Correction de builds, revues Git, analyse de crash et chat C++ avec Codex ou Claude dans Visual Studio.

## Présentation

CppPilot intègre des workflows C++ assistés par IA directement dans Visual Studio. Diagnostiquez et corrigez les erreurs de build MSVC, relisez vos modifications Git avant un commit, analysez un crash natif à partir du contexte du débogueur et utilisez un chat de développement sans quitter l’IDE.

Choisissez le Codex CLI ou le Claude Code CLI installé sur votre ordinateur et utilisez l’authentification existante du fournisseur. CppPilot détecte les deux CLI, sélectionne automatiquement le seul fournisseur disponible et ne télécharge ni n’exécute jamais d’installateur.

## Nouveautés de la version 1.11.0

- Analysez les dumps de crash : choisissez un dump et les dossiers de ses fichiers `.pdb`, CppPilot l'ouvre dans le débogueur natif et explique le crash.
- Poursuivez n'importe quel résultat dans le chat IA : posez d'autres questions sur une erreur, une revue ou une analyse de crash sans rien copier.
- Analysez votre solution et vos projets : un clic droit trouve les réglages de build incohérents, accidentels, lents ou obsolètes, chacun avec la ligne à modifier, expliqués et corrigeables par l'IA.
- Codex et Claude lisent les options avec lesquelles vos projets C++ sont compilés : dossiers d'inclusion, définitions, norme C++, toolset et bibliothèques, y compris les valeurs héritées des feuilles de propriétés.
- L'IA lit le code tel qu'il est dans l'éditeur, modifications non enregistrées et sélection comprises.
- Demandez à l'IA de vous montrer du code : elle ouvre le fichier dans l'éditeur à la bonne ligne.
- Les explications d'erreurs et d'avertissements de build, les analyses de crash et les résumés de correction sont rédigés dans la langue de Visual Studio.
- Les tableaux des réponses de l'IA s'affichent en colonnes alignées.
- Un dossier ouvert sans solution, comme un dossier CMake, explique comment compiler au lieu d'afficher une erreur interne.

## Corrigez les erreurs de build depuis Visual Studio

- Ouvrez la même page d’erreurs depuis la liste d’erreurs, la dernière sortie Build ou une commande de build CppPilot.
- Corrigez un diagnostic précis ou utilisez **Tout corriger** pour une correction progressive en plusieurs passes.
- Relancez automatiquement le build du projet C++ concerné lorsque Visual Studio peut déterminer sa portée.
- Suivez clairement l’état de chaque diagnostic : prêt, correction, vérification, résolu ou toujours présent.
- Accédez directement aux emplacements pris en charge dans les sources, projets, fichiers props et targets.

CppPilot prend en charge les diagnostics courants du compilateur MSVC, de l’éditeur de liens et de MSBuild, notamment les erreurs `Cxxxx`, `LNKxxxx` et `MSBxxxx`.

## Relisez vos modifications avant le commit

Lancez **Relire avec CppPilot** directement depuis la fenêtre Git Changes. CppPilot analyse les modifications indexées, non indexées et non suivies à l’aide du workflow de revue existant. Les références vers les fichiers et les lignes sont cliquables, et les problèmes validés peuvent être confiés au fournisseur sélectionné pour une correction ciblée.

CppPilot peut également relire le fichier courant, les modifications du fichier courant ou une branche par rapport à sa branche parente détectée.

## Analysez les crashs natifs

Lorsque Visual Studio s’arrête sur une exception native, une assertion ou une interruption de débogage prise en charge, CppPilot peut proposer une analyse non modale. L’extension capture un contexte borné—emplacement actif, pile d’appels, arguments et variables locales—puis demande au fournisseur sélectionné d’identifier la cause probable.

L’analyse commence en lecture seule. Vous décidez ensuite si le fournisseur sélectionné peut appliquer la correction proposée. Les notifications de crash peuvent être désactivées directement depuis la notification ou dans les réglages CppPilot.

## Discutez avec le contexte du projet

Utilisez le chat avec Codex ou Claude pour poser des questions, explorer le code ou réaliser une modification dans l’espace de travail courant. Un clic droit sur du code C++ sélectionné permet de le faire expliquer, avec le fichier et les lignes ajoutés automatiquement. Les conversations sont conservées localement, séparées par fournisseur, et acceptent des fichiers texte, du code, des journaux et des images. Les opérations longues restent annulables et leur progression est affichée de façon compacte dans la fenêtre CppPilot.

## Votre fournisseur, votre langue et votre modèle

CppPilot suit par défaut la langue de Visual Studio et prend en charge l’anglais, le français, l’allemand, l’italien et l’espagnol. L’anglais est utilisé lorsque la langue n’est pas prise en charge. Une langue différente peut aussi être choisie dans les réglages.

Choisissez Codex ou Claude et conservez une préférence de modèle distincte pour chaque fournisseur. Le fournisseur sélectionné s’applique aux diagnostics, revues, analyses de crash, corrections et conversations reprises.

## Autorisations dans Visual Studio

Lorsqu’un CLI souhaite lancer une commande, modifier des fichiers ou obtenir un accès supplémentaire, CppPilot affiche une notification Visual Studio non modale. Consultez la demande complète—commande, fichiers concernés, répertoire de travail et motif—puis autorisez-la une fois, autorisez l’outil ou le groupe affiché jusqu’à la fin de l’opération, mémorisez-le pour le dépôt ou dossier courant, ou refusez-la. Les autorisations PowerShell et Bash couvrent explicitement toutes les commandes lancées par ce shell dans le projet.

Les autorisations mémorisées peuvent être consultées, révoquées individuellement ou entièrement effacées dans **Réglages du CLI IA**. CppPilot stocke uniquement l’empreinte et la portée de l’autorisation, jamais le texte brut de la commande. Les demandes sont mises en file d’attente, fermer une demande la refuse, et l’historique borné des décisions reste uniquement en mémoire.

## Prérequis

- Visual Studio 2022 ou ultérieur avec les outils de build MSVC C++ x64/x86. Un package CppPilot séparé est disponible pour Visual Studio 2019.
- Codex CLI authentifié avec `codex login`, ou Claude Code CLI authentifié avec votre compte Claude.
- Un bundle Codex Windows complet est nécessaire pour les corrections et les revues effectuées avec Codex.
- Git est nécessaire pour les fonctions de revue Git.

## Confidentialité et contrôle

CppPilot exécute le Codex CLI ou le Claude Code CLI installé localement avec votre authentification et votre configuration. Le code et le contexte nécessaires à une opération peuvent être transmis par le CLI sélectionné à OpenAI ou Anthropic. La télémétrie facultative de CppPilot est désactivée par défaut et n’inclut jamais le code source, les prompts, les réponses, les chemins, les sorties de build, les données Git, les images, les données du débogueur, les identifiants de compte ou les jetons.

CppPilot est open source et distribué sous licence MIT.

CppPilot est une extension open source indépendante et n’est pas un produit officiel de Microsoft, OpenAI ou Anthropic.

## Légendes suggérées pour la galerie

1. **Accueil CppPilot** — Accédez aux diagnostics de build, revues Git, chat de développement et actions du projet depuis une seule fenêtre Visual Studio.
2. **Correction des erreurs de build** — Sélectionnez un diagnostic MSVC ou corrigez progressivement toutes les erreurs, puis vérifiez le résultat avec un rebuild ciblé.
3. **Revue avant commit** — Lancez la revue des modifications courantes directement depuis la fenêtre Git Changes de Visual Studio.
4. **Analyse des crashs natifs** — Transformez un contexte borné du débogueur en analyse de cause et, si vous le souhaitez, en correction ciblée.
5. **Configuration de CppPilot** — Choisissez Codex ou Claude, configurez son modèle et sélectionnez la langue de l’interface.
