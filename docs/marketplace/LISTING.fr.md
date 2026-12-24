# CppPilot — texte Marketplace en français

## Titre

CppPilot

## Description courte

Correction de builds, revues Git, analyse de crash et chat C++ avec Codex ou Claude dans Visual Studio, avec votre propre CLI ou CppPilot Cloud.

## Présentation

CppPilot intègre des workflows C++ assistés par IA directement dans Visual Studio. Diagnostiquez et corrigez les erreurs de build MSVC, relisez vos modifications Git avant un commit, analysez un crash natif à partir du contexte du débogueur et utilisez un chat de développement sans quitter l’IDE.

Choisissez le Codex CLI ou le Claude Code CLI installé sur votre ordinateur et utilisez l’authentification existante du fournisseur. CppPilot détecte les deux CLI et sélectionne automatiquement le seul fournisseur disponible.

Pas de compte Codex ni Claude ? Essayez **CppPilot Cloud** (aperçu) : connectez-vous avec votre adresse e-mail et commencez avec le forfait gratuit. CppPilot télécharge le Codex CLI officiel depuis les publications GitHub d’OpenAI, le vérifie et n’exécute jamais d’installateur.

## Nouveautés de la version 1.14.3

- Les questions que Codex pose dans le chat s’affichent de nouveau avec le Codex CLI 0.180, fourni avec l’extension Codex actuelle pour VS Code. Avant, elles n’apparaissaient pas et le chat semblait travailler jusqu’à l’annulation de la demande.
- Quand la fenêtre de CppPilot est derrière un autre onglet, par exemple après une session de débogage, CppPilot la ramène au premier plan pour afficher une erreur.

## Nouveautés de la version 1.14.2

- Pendant que Codex ou Claude répond dans le chat, un bandeau comme « Codex travaille… 1:23 » reste visible au-dessus de la barre d’actions, quel que soit le défilement de la conversation.

## Nouveautés de la version 1.14.1

- Corrige un plantage de Visual Studio 2026 quand la souris passait sur un résultat de CppPilot. Le texte des résultats et du chat ne se sélectionne plus ; **Copier** copie tout le résultat.
- **Signaler un problème...**, dans Plus d’actions et sur l’accueil, ouvre un ticket GitHub ou un e-mail avec les versions déjà remplies, et copie les diagnostics dans le presse-papiers.

## Nouveautés de la version 1.14.0

- **Corriger avec CppPilot** dans l'ampoule (Ctrl+.) corrige désormais aussi les avertissements du dernier build, puis relance le build du projet pour vérifier la correction.
- CppPilot utilise le Codex CLI complet le plus récent installé, par exemple celui de l'extension VS Code ; un Codex choisi dans les paramètres du CLI IA reste utilisé.
- Un modèle refusé par Codex ou Claude Code est expliqué dans la langue de CppPilot, avec la proposition d'un Codex plus récent ou d'un autre modèle.
- CppPilot Cloud prévient quand 80 % du quota est utilisé, et explique tout de suite un quota épuisé, avec sa date de renouvellement.
- Quand aucun CLI Codex ou Claude n'est trouvé, l'accueil propose de sélectionner un codex.exe ou un claude.exe installé ; un CLI Claude manquant propose aussi CppPilot Cloud.

## Nouveautés de la version 1.12.0

- **CppPilot Cloud (aperçu)** pour les développeurs sans compte Codex ni Claude : connectez-vous avec votre adresse e-mail, commencez avec le forfait gratuit et passez à Pro pour un usage quotidien. Les deux forfaits incluent le chat IA.
- La page CppPilot Cloud de la fenêtre CppPilot affiche votre forfait et la part de votre quota utilisée, et ouvre votre compte pour passer à Pro ou gérer votre abonnement.
- L'accueil propose CppPilot Cloud quand ni Codex ni Claude n'est installé, et CppPilot le propose quand votre propre forfait Codex ou Claude atteint sa limite d'utilisation.
- Les paramètres du CLI IA s'ouvrent désormais dans la fenêtre CppPilot.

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
- Codex CLI authentifié avec `codex login`, Claude Code CLI authentifié avec votre compte Claude, ou un compte CppPilot Cloud (forfait gratuit disponible).
- Un bundle Codex Windows complet est nécessaire pour les corrections et les revues effectuées avec Codex.
- Git est nécessaire pour les fonctions de revue Git.

## Confidentialité et contrôle

CppPilot exécute le Codex CLI ou le Claude Code CLI installé localement avec votre authentification et votre configuration. Le code et le contexte nécessaires à une opération peuvent être transmis par le CLI sélectionné à OpenAI ou Anthropic. CppPilot lui-même n’a aucune télémétrie ; seul CppPilot Cloud, si vous vous y connectez, reçoit vos requêtes et compte les étapes d’installation en totaux quotidiens anonymes.

Avec CppPilot Cloud, Codex envoie ses requêtes à CppPilot Cloud, qui les relaie à OpenAI sans en conserver le contenu et décompte leur coût de votre forfait. Voir https://cpppilot.com/privacy.

CppPilot est une extension indépendante et n’est pas un produit officiel de Microsoft, OpenAI ou Anthropic.

## Légendes suggérées pour la galerie

1. **Accueil CppPilot** — Accédez aux diagnostics de build, revues Git, chat de développement et actions du projet depuis une seule fenêtre Visual Studio.
2. **Correction des erreurs de build** — Sélectionnez un diagnostic MSVC ou corrigez progressivement toutes les erreurs, puis vérifiez le résultat avec un rebuild ciblé.
3. **Revue avant commit** — Lancez la revue des modifications courantes directement depuis la fenêtre Git Changes de Visual Studio.
4. **Analyse des crashs natifs** — Transformez un contexte borné du débogueur en analyse de cause et, si vous le souhaitez, en correction ciblée.
5. **Configuration de CppPilot** — Choisissez Codex ou Claude, configurez son modèle et sélectionnez la langue de l’interface.
