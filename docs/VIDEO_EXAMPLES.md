# Vidéos explicatives des exemples

État au 17 novembre 2026 : trois vidéos explicatives illustrées ont été
produites avec une narration anglaise de synthèse et des sous-titres
sélectionnables en anglais, français, allemand, italien et espagnol.
Elles ne sont pas encore intégrées au site. Les trois sujets viennent des
exemples de `server/CppPilot.Cloud/SitePages.ErrorExamples.cs`.

Livrables : [aperçu](../artifacts/explainer-videos/index.html),
[archive complète](../artifacts/explainer-videos/cpppilot-example-videos.zip),
[notes de production](../artifacts/explainer-videos/README.md).
Durées finales : LNK2019, 67,5 s ; C1083, 74 s ; LNK2038, 79,4 s.
Les MP4 incluent les cinq pistes de sous-titres ; des fichiers WebVTT et
des transcriptions sont aussi fournis pour chaque langue.

Les erreurs ont été reproduites avec MSVC dans trois programmes isolés.
Les versions corrigées compilent et s'exécutent avec un code de retour nul.
Il s'agit de schémas animés, sans capture de clics dans Visual Studio.
Les scénarios ci-dessous constituent le brief initial ; les textes finaux
se trouvent dans `artifacts/explainer-videos/source/storyboards.en.json`.

## Version filmée dans Visual Studio

Vingt-neuf erreurs ont été filmées dans Visual Studio 2026, en anglais,
avec le vrai pointeur : LNK2019, C1083, LNK2038, C2065 (include manquant),
LNK1104 (dossier de bibliothèques non configuré), LNK2005 (fonction
définie dans un en-tête), LNK2001 (membre static non défini), C1010
(include de `pch.h` manquant), C3861 (fonction appelée avant sa
déclaration), C2039 (membre mal orthographié), C2280 (`unique_ptr`
copié), C2512 (pas de constructeur par défaut), C2440 (littéral affecté à
`char*`), C2664 (temporaire passé à une référence non const), C2259
(redéfinition sans `const`), C2143 (type utilisé avant sa déclaration),
C2011 (en-tête sans `#pragma once` inclus deux fois), C2027 (classe
seulement déclarée à l'avance), C2061 (`string` sans `std::`), C2084
(fonction membre définie deux fois), C4996 (`strcpy` avec `/sdl`), C2001
(chemin terminé par `\`), C4430 (fonction sans type de retour), C4244
(`double` rangé dans un `int`, avertissements traités comme des erreurs :
la carte CppPilot est alors C2220), LNK1120 (définition mal
orthographiée, avec LNK2019), LNK1112 (Target Machine forcé à x86 dans un
projet x64), C4267 (`size()` rangé dans un `int`, carte C2220 aussi),
MSB3073 (copie post-build sans guillemets autour d'un chemin avec espace)
et MSB8020 (Platform Toolset `v120`, non installé). LNK1181 et C1004
n'ont pas été filmés : avec MSBuild, une bibliothèque introuvable donne
LNK1104, et une accolade manquante donne C1075 avec le MSVC actuel.
LNK1168, LNK2026, LNK4098, MSB6006 et MSB8036 dépendent de l'état de la
machine (programme encore lancé, SDK absent) et se corrigent hors de
l'IDE. Chaque vidéo montre d'abord la correction à la main, puis la
même erreur corrigée par CppPilot (Fix with CppPilot dans la Liste
d'erreurs, puis Fix sur la carte). Durées : LNK2019, 114 s ;
C1083, 129 s ; LNK2038, 126 s ; C2065, 91 s ; LNK1104, 129 s ; LNK2005,
99 s ; LNK2001, 105 s ; C1010, 104 s ; C3861, 90 s ; C2039, 88 s ; C2280,
93 s ; C2512, 95 s ; C2440, 87 s ; C2664, 87 s ; C2259, 93 s ; C2143,
94 s ; C2011, 97 s ; C2027, 100 s ; C2061, 89 s ; C2084, 87 s ; C4996,
91 s ; C2001, 89 s ; C4430, 86 s ; C4244, 94 s ; LNK1120, 103 s ;
LNK1112, 113 s ; C4267, 96 s ; MSB3073, 112 s ; MSB8020, 104 s. Mêmes
livrables que les schémas
animés : MP4 avec cinq pistes de sous-titres, WebVTT, transcriptions et
posters dans `artifacts/explainer-videos/vs/media`, aperçu dans
`artifacts/explainer-videos/vs/index.html` (à ouvrir par un serveur
HTTP).

Lors des tournages du 17 novembre 2026 (Codex), CppPilot a corrigé
l'erreur dans les vingt-neuf cas, comme à la main sauf pour LNK1112 (il
met `MachineX64` au lieu de Not Set) et C4267 (`const auto count` au lieu
de `size_t`) : ajout de `compute.cpp` au
projet, ajout de `$(ProjectDir)thirdparty\include` aux répertoires
d'inclusion, passage de MathLib en `/MD`, ajout de `#include <iostream>`,
ajout de `$(ProjectDir)thirdparty\lib` aux répertoires de bibliothèques et
`inline` devant `Twice`, définition de `Counter::count` dans `counter.cpp`,
`#include "pch.h"` en tête de `report.cpp` et déclaration de `Average`
avant `main`, `push_back`, `std::move(widget)` (avec `#include <utility>`),
`Point origin(0, 0)`, `const char* title`, `const std::string& name`,
`double Area() const` (CppPilot y ajoute `override`), `class Widget;`
avant `Window`, `#pragma once` dans `color.h`, `#include "printer.h"`
dans `job.cpp`, `std::string`, la déclaration seule de `Next` dans la
classe, `strcpy_s` (CppPilot passe aussi `sizeof(name)`),
`"C:\\Data\\"`, `int Square(int value)`, `double average`, `Subtract`
dans `calc.cpp`, les guillemets de la copie post-build et `v145`. Ces
corrections varient d'un tournage à l'autre :
`<take>.json` conserve le diff réel, à comparer aux narrations avant
publication.

Pour refaire les vidéos :

1. `scripts\Record-ExplainerVideos.ps1` (CppPilot installé dans
   l'instance expérimentale, par exemple par `Test-ManualScenarios.ps1`).
   Il ouvre une copie neuve d'une démo de `tests/manual/ExplainerVideos`,
   filme la fenêtre en 1600 × 900 avec FFmpeg et note les étapes dans
   `vs/takes/<vidéo>-<partie>.json`. Il prend la souris et le clavier
   pendant environ 7 minutes ; `-Video` et `-Part` limitent les prises.
2. `python -I scripts\ExplainerVideos\compose.py` : découpe les prises
   selon `scripts/ExplainerVideos/storyboards.json`, accélère l'attente de
   l'IA, ajoute la narration (voix Windows Microsoft Zira Desktop) et les
   sous-titres.

Intégration au site (non déployée au 17 novembre 2026) : les fichiers de
`vs/media` utiles au site sont copiés dans `server/CppPilot.Cloud/Site/videos`,
incorporés au serveur et servis par `/videos/{nom}` avec les requêtes
partielles. Chaque vidéo s'affiche sous l'exemple qu'elle filme (LNK2019
cause 2, C1083 cause 1, LNK2038 cause 1 ; `ErrorVideos` dans
`SitePages.ErrorExamples.cs`), sans préchargement, avec les sous-titres
par défaut dans la langue de la page. Après un nouveau montage, recopier
les MP4, posters et WebVTT dans ce dossier, et mettre à jour les durées
de `ErrorVideos`. Pour le référencement, chaque page déclare un
`VideoObject` (titre et description traduits, durée, poster, transcription
dans la langue de la page) et affiche une transcription repliable lue
depuis les WebVTT ; le sitemap ajoute une entrée `video:video` à chaque
version linguistique des trois pages.

Pages fonctionnalités : leurs vidéos montrent CppPilot seul, sans partie
à la main (prise `<vidéo>-cpppilot` uniquement, champ `tagline` du
storyboard pour l'écran d'ouverture). `/features/fix-build-errors` montre
la démo `FixBuildErrors` (cinq erreurs C2039, C2065 et C3861) corrigée par
Fix all errors en une passe (vidéo `fixall`, 66 s). `/features/project-analysis` montre
la démo `ProjectAnalysis` (solution Storefront : une application et une
bibliothèque statique) analysée par Extensions > CppPilot > Project &
Solution > Analyze Solution, ouverts au clavier (les sous-menus quittent
l'arbre d'automatisation dès que le pointeur bouge), puis Fix review
findings (vidéo `analysis`, 85 s) : runtime aligné sur `/MD` et `_DEBUG`
retiré de Release. `/features/code-review` montre la démo `CodeReview`
(Ledger) : la prise écrit un changement non commité
(`CodeReviewChange/main.cpp`), le relit par Review with CppPilot dans
Modifications Git, puis Fix review findings (vidéo `review`, 79 s). `/features/crash-analysis` montre la démo
`CrashAnalysis` (Loyalty) lancée par F5 : arrêt sur une violation
d'accès, Analyze crash dans la notification, Fix crash, puis nouvelle
exécution sans arrêt (vidéo `crash`, 75 s). Le passage du débogage peut
rouvrir une fenêtre CppPilot flottante : la prise la ferme, et le montage
saute ces secondes. `/features/debugging` n'a pas de vidéo : il passe par
le chat IA avec un compte Codex ou Claude.

Guides : format mixte, CppPilot seul quand il a une commande dédiée.
`/guides/analyze-crash-dump` montre la démo `DumpAnalysis` (Orders) : la
prise compile le programme et le lance caché ; son gestionnaire de crash
écrit `orders.dmp`, ouvert par Analyze Crash Dump avec le dossier des
`.pdb` (vidéo `dump`, 61 s). `/guides/speed-up-cpp-builds` (démo `SpeedUpBuilds`,
vidéo `speedup`, 80 s) et `/guides/upgrade-cpp-project` (démo
`UpgradeProject`, vidéo `upgrade`, 78 s) passent par Build Performance and
Modernization puis Fix review findings : `/MP` et édition de liens
incrémentielle d'un côté, C++17, mode de conformité et fin de `/Gm` de
l'autre. `/guides/precompiled-headers` suit le même chemin
(démo `PrecompiledHeaders`, onze fichiers, vidéo `pch`, 76 s) : CppPilot
crée `pch.h` et `pch.cpp`, règle `/Yu`, `/Yc` et l'inclusion forcée.
`/guides/vcpkg-visual-studio` n'a pas de vidéo : CppPilot n'a pas de
commande vcpkg, et le tournage dépendrait du réseau et d'une installation
de vcpkg. Ces vidéos sont
déclarées dans `PageVideos` (`SitePages.ErrorExamples.cs`) et s'affichent
en tête de la colonne principale de la page.

Limites connues : les boutons « Annuler » et « Appliquer » des pages de
propriétés suivent la langue de Windows et restent en français à l'image ;
les sous-titres traduits n'ont pas été relus par des locuteurs natifs.

## Format commun

Une vidéo traite une seule cause, en 45 à 75 secondes : montrer l'erreur,
expliquer la cause, appliquer la correction, puis vérifier le résultat.
Le code, les messages et les réglages doivent être lisibles. Les programmes
de démonstration et leurs journaux sont conservés dans
`artifacts/explainer-videos/verification`.

Prévoir une miniature montrant le problème, des sous-titres WebVTT et une
transcription relue. Le texte de la page doit rester compréhensible seul.
La narration et les textes affichés sont en anglais. Le lecteur doit
permettre de choisir parmi les cinq langues de sous-titres.

## 1. LNK2019 : un fichier source absent du projet

Page : `/fr/errors/lnk2019`, exemple du fichier `.cpp` absent du projet.
Durée cible : 60 secondes.

| Temps indicatif | À montrer | Narration proposée |
| --- | --- | --- |
| 0–10 s | `main.cpp` déclare `int Compute(int);` et appelle `Compute(3)`. Compiler le projet de démonstration et afficher LNK2019. | « La fonction est déclarée : le compilateur accepte l'appel. Mais l'éditeur de liens ne trouve pas sa définition. » |
| 10–25 s | Montrer `compute.cpp` sur disque avec `int Compute(int value) { return value * 2; }`, puis son absence dans le projet. | « La définition existe sur disque, mais ce fichier ne fait pas partie des sources compilées. » |
| 25–45 s | Dans l'Explorateur de solutions, ajouter `compute.cpp` au projet via Ajouter > Élément existant. | « Ajoutons le fichier au projet pour que sa définition soit compilée et liée au programme. » |
| 45–60 s | Recompiler ce projet uniquement et montrer la réussite de l'édition de liens. | « L'éditeur de liens dispose maintenant de la définition. Pour une fonction fournie par une bibliothèque, il faudrait vérifier la bibliothèque liée. » |

Transcription : reprendre la narration du tableau après avoir ajusté les
phrases et les sous-titres au montage réel.

## 2. C1083 : un dossier d'en-têtes non configuré

Page : `/fr/errors/c1083`, premier exemple de dossier d'inclusion.
Durée cible : 60 secondes.

Utiliser un petit en-tête local nommé `json.hpp`, sans dépendance externe,
dans `thirdparty/include` sous le dossier du projet. Le fichier source
contient `#include <json.hpp>` ; désactiver les en-têtes précompilés pour
cette démonstration afin d'isoler la cause.

| Temps indicatif | À montrer | Narration proposée |
| --- | --- | --- |
| 0–10 s | Compiler et afficher C1083 : `json.hpp` introuvable. | « Le fichier existe, mais son dossier n'est pas dans les chemins de recherche du compilateur. » |
| 10–20 s | Montrer l'emplacement réel de `thirdparty/include/json.hpp`. | « C'est le dossier qui contient l'en-tête qu'il faut ajouter, pas le chemin du fichier lui-même. » |
| 20–45 s | Ouvrir les propriétés du projet pour la configuration et la plateforme utilisées. Dans C/C++ > Général > Autres répertoires Include, ajouter `$(ProjectDir)thirdparty\include` en conservant les valeurs héritées. | « On ajoute ce dossier aux répertoires d'inclusion. Si plusieurs configurations partagent ce chemin, on peut leur appliquer le même réglage. » |
| 45–60 s | Recompiler le projet et montrer la disparition de C1083. | « Le chemin de recherche permet maintenant de trouver json.hpp. Vérifiez aussi la configuration et la plateforme lorsque le problème ne se produit que dans certaines compilations. » |

## 3. LNK2038 : des bibliothèques runtime incompatibles

Page : `/fr/errors/lnk2038`, premier exemple de Runtime Library.
Durée cible : 75 secondes.

Préparer une solution de démonstration avec une application et une
bibliothèque statique référencée par l'application. Appeler une fonction
de la bibliothèque pour que son objet soit effectivement lié. Utiliser
Release et la même architecture pour les deux projets ; régler
l'application sur `/MD` et la bibliothèque sur `/MT`.

| Temps indicatif | À montrer | Narration proposée |
| --- | --- | --- |
| 0–15 s | Compiler les seuls projets de démonstration et afficher LNK2038 sur `RuntimeLibrary`. | « L'application et la bibliothèque ont été compilées avec des réglages de runtime incompatibles. » |
| 15–30 s | Comparer les réglages des deux projets dans C/C++ > Génération de code > Bibliothèque Runtime. | « Ici l'application utilise /MD, tandis que la bibliothèque utilise /MT. » |
| 30–55 s | Régler la bibliothèque sur `/MD` pour la configuration Release active. | « Pour cet exemple, on aligne la bibliothèque sur l'application. Une bibliothèque tierce demanderait une variante compatible ou une recompilation. » |
| 55–75 s | Reconstruire les deux projets de démonstration concernés et montrer le succès. | « Les objets utilisent maintenant un runtime compatible. En Debug, vérifiez aussi les variantes de débogage et la compatibilité des réglages de la bibliothèque standard. » |

## Intégration après enregistrement

- Placer chaque vidéo près de l'exemple concerné, avec un titre précis,
  sa durée réelle, sa langue et sa transcription accessible.
- Utiliser une miniature et une lecture déclenchée par l'utilisateur.
  Pour un fichier hébergé, prévoir les contrôles natifs et
  `preload="none"`. Pour un lecteur externe, ne charger le lecteur qu'au clic.
- Fournir des sous-titres synchronisés et vérifier la lecture au clavier,
  sur mobile et sans le son.
- Garder les exemples écrits et les liens officiels existants.
- N'ajouter les métadonnées vidéo qu'avec les informations réelles de la
  vidéo publiée : titre, description, miniature, date et adresse du média
  ou du lecteur. Actualiser alors la date éditoriale des pages concernées.

Les vidéos, les miniatures et les sous-titres sont disponibles dans
`artifacts/explainer-videos/media`. Leur intégration aux pages publiques
et leur déploiement restent à réaliser.
