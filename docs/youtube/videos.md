# Vidéos CppPilot pour YouTube

37 vidéos, filmées dans Visual Studio pour cpppilot.com. Pour chaque vidéo : les fichiers à envoyer, puis les textes à copier-coller.

## La chaîne

Personnalisation de la chaîne > Profil :

- **Bannière** : [banner.png](banner.png), 2048 × 1152 px. Le logo et le texte tiennent dans la zone visible sur tous les appareils (1235 × 338 px au centre).
- **Photo** : [profile.png](profile.png), 800 × 800 px, le logo de l'extension.
- **Nom** : CppPilot. **Identifiant** : @CppPilot.
- **Description** : coller le texte anglais, puis « Ajouter une langue » > Français et coller la traduction.

```text
Short videos filmed in Visual Studio: each one takes a real MSVC error, warning or crash, fixes it by hand, then lets CppPilot fix the same problem with AI.

Compiler errors (C2065, C2039, C2440…), linker errors (LNK2019, LNK2005, LNK1104…), MSBuild errors, crashes and project settings. Every video links to a guide with all the causes of the error, the broken code and its correction.

English narration, subtitles in English, French, German, Italian and Spanish.

CppPilot is a Visual Studio extension for C++ developers: https://cpppilot.com/?from=youtube
```

```text
Des vidéos courtes filmées dans Visual Studio : chacune part d'une vraie erreur, d'un avertissement ou d'un plantage MSVC, le corrige à la main, puis laisse CppPilot corriger le même problème avec l'IA.

Erreurs du compilateur (C2065, C2039, C2440…), de l'éditeur de liens (LNK2019, LNK2005, LNK1104…), erreurs MSBuild, plantages et réglages de projet. Chaque vidéo renvoie vers un guide qui donne toutes les causes de l'erreur, le code fautif et sa correction.

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio pour les développeurs C++ : https://cpppilot.com/fr/?from=youtube
```

- **Liens** (même page, plus bas, ou dans « Onglet Accueil » selon l'interface) :
  - CppPilot : `https://cpppilot.com/?from=youtube`
  - Visual Studio Marketplace : `https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot`
- **Filigrane** (Personnalisation de la chaîne > Image de marque > Filigrane de la vidéo) : [watermark.png](watermark.png), 150 × 150 px, logo sur fond transparent. Durée d'affichage : **à la fin de la vidéo**. En bas à droite, un filigrane affiché pendant toute la vidéo cacherait la barre d'état et la liste d'erreurs de Visual Studio que les vidéos montrent.
- **Onglet « Accueil »** : une fois les vidéos en ligne, choisir comme vidéo à la une celle qui montre le plus de l'extension, par exemple « Fix five C++ build errors at once » (`fixall`), puis ajouter les cinq playlists en sections.

## Pour chaque vidéo

- **Fichiers** : dans `server/CppPilot.Cloud/Site/videos/`. Envoyer `<nom>.mp4`, puis choisir `<nom>.poster.jpg` comme miniature personnalisée (chaîne validée par téléphone nécessaire).
- **Titre, description, tags** : les textes en anglais, la langue de la narration.
- **Langue de la vidéo** : anglais. **Catégorie** : Science et technologie. **Public** : ne s'adresse pas aux enfants.
- **Sous-titres** : Sous-titres > Ajouter une langue > Importer un fichier > *Avec synchronisation*, une fois par langue : `<nom>.en.vtt` (anglais), `.fr.vtt` (français), `.de.vtt` (allemand), `.it.vtt` (italien), `.es.vtt` (espagnol).
- **Titre et description en français** : Langues > Ajouter une langue > Français, puis « Titre et description » : coller les textes français de la vidéo. Les spectateurs francophones les voient à la place des textes anglais.
- **Playlist** : celle indiquée dans la section de la vidéo. Créer d'abord les cinq playlists ci-dessous, avec leur nom anglais et leur traduction française.
- **Après la publication** : noter le lien YouTube dans la section de la vidéo et ajouter son identifiant et la date du jour à `YouTubeVideos` dans `server/CppPilot.Cloud/SitePages.ErrorExamples.cs`. La page du site affiche alors « Watch on YouTube » sous la vidéo, et sa date passe à ce jour dans le sitemap, pour que Google la relise. Pour un guide d'erreur, c'est aussi ce qui le rend indexable : tant que le domaine est récent, Google n'indexe que la page d'accueil dans toutes les langues, les autres pages anglaises, et parmi les guides d'erreurs seulement ceux dont la vidéo est sur YouTube (`SitePages.IsIndexed`). Les autres pages restent visibles, avec `noindex`, hors du sitemap.
- **Liens** : le paramètre `?from=youtube` compte les visites venues de YouTube dans les statistiques du site. L'adresse canonique de chaque page évite les doublons dans les moteurs de recherche.

## Playlists

| Nom (anglais) | Traduction française | Vidéos |
| --- | --- | --- |
| MSVC compiler errors, fixed in Visual Studio | Erreurs du compilateur MSVC, corrigées dans Visual Studio | 16 |
| MSVC compiler warnings, fixed in Visual Studio | Avertissements du compilateur MSVC, corrigés dans Visual Studio | 4 |
| MSVC linker errors, fixed in Visual Studio | Erreurs de l'éditeur de liens MSVC, corrigées dans Visual Studio | 7 |
| MSBuild errors, fixed in Visual Studio | Erreurs MSBuild, corrigées dans Visual Studio | 2 |
| CppPilot in Visual Studio | CppPilot dans Visual Studio | 8 |

## Erreurs du compilateur MSVC, corrigées dans Visual Studio

Playlist : **MSVC compiler errors, fixed in Visual Studio**

### 1. c1010 (1:44)

Fichiers : `c1010.mp4`, `c1010.poster.jpg`, `c1010.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c1010  
YouTube : https://youtu.be/Xw_bNHSPPuc (en ligne)

**Titre (anglais)**

```text
C1010 unexpected end of file while looking for precompiled header: fix it in Visual Studio
```

**Description (anglais)**

```text
A source file of a project that uses precompiled headers does not include pch.h, so the compiler reports C1010. The video adds the include by hand, then lets CppPilot fix the same error.

What C1010 means: The project uses a precompiled header, and this file never includes it.

Download a C1010 example and build it with and without the pch.h include:
https://cpppilot.com/errors/c1010?from=youtube#reproduce

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C1010, C1010 unexpected end of file while looking for precompiled header, error C1010, unexpected end of file while looking for precompiled header, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C1010 fin de fichier inattendue pendant la recherche de l’en-tête précompilé (Visual Studio)
```

**Description (traduction française)**

```text
Un fichier source d’un projet qui utilise des en-têtes précompilés n’inclut pas pch.h : le compilateur signale donc C1010. La vidéo ajoute l’include à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C1010 : Le projet utilise un en-tête précompilé que ce fichier n’inclut jamais.

Téléchargez un exemple C1010 et compilez-le avec et sans l’inclusion de pch.h :
https://cpppilot.com/fr/errors/c1010?from=youtube#reproduce

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 2. c1083 (2:09)

Fichiers : `c1083.mp4`, `c1083.poster.jpg`, `c1083.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c1083  
YouTube : https://youtu.be/g_LaL77UWXQ (en ligne)

**Titre (anglais)**

```text
C1083 cannot open include file: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
json.hpp exists, but its folder is not an include directory, so the compiler reports C1083. The video adds the folder in the project properties by hand, then lets CppPilot fix the same error.

What C1083 means: The compiler did not find the header named by an #include in any directory it searched.

Download a C1083 project and build it with and without the include directory:
https://cpppilot.com/errors/c1083?from=youtube#reproduce

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C1083, C1083 cannot open include file, error C1083, cannot open include file, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C1083 impossible d’ouvrir le fichier include – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
json.hpp existe, mais son dossier n’est pas un répertoire d’inclusion : le compilateur signale donc C1083. La vidéo ajoute le dossier à la main dans les propriétés du projet, puis laisse CppPilot corriger la même erreur.

Ce que signifie C1083 : Le compilateur n’a trouvé l’en-tête nommé par un #include dans aucun des dossiers parcourus.

Téléchargez un projet C1083 et compilez-le avec et sans le répertoire d’inclusion :
https://cpppilot.com/fr/errors/c1083?from=youtube#reproduce

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 3. c2001 (1:29)

Fichiers : `c2001.mp4`, `c2001.poster.jpg`, `c2001.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2001

**Titre (anglais)**

```text
C2001 newline in constant: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A Windows path ends with a backslash that escapes the closing quote, so the compiler reports C2001. The video doubles the backslashes by hand, then lets CppPilot fix the same error.

What C2001 means: A string or character literal is not closed before the end of the line.

Every cause of C2001, with the broken code and its correction:
https://cpppilot.com/errors/c2001?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2001, C2001 newline in constant, error C2001, newline in constant, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2001 saut de ligne dans une constante – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un chemin Windows finit par une barre oblique inverse qui échappe le guillemet fermant : le compilateur signale donc C2001. La vidéo double les barres à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2001 : Une chaîne ou un caractère littéral n’est pas fermé avant la fin de la ligne.

Toutes les causes de C2001, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2001?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 4. c2011 (1:37)

Fichiers : `c2011.mp4`, `c2011.poster.jpg`, `c2011.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2011

**Titre (anglais)**

```text
C2011 type redefinition: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A header without an include guard is included twice, so the compiler reports C2011. The video adds #pragma once by hand, then lets CppPilot fix the same error.

What C2011 means: The compiler saw the definition of a class, struct, or enum twice in the same file, usually through headers.

Every cause of C2011, with the broken code and its correction:
https://cpppilot.com/errors/c2011?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2011, C2011 type redefinition, error C2011, type redefinition, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2011 redéfinition de type – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un en-tête sans garde d’inclusion est inclus deux fois : le compilateur signale donc C2011. La vidéo ajoute #pragma once à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2011 : Le compilateur a rencontré deux fois la définition d’une classe, structure ou énumération dans le même fichier, généralement via des en-têtes.

Toutes les causes de C2011, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2011?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 5. c2027 (1:40)

Fichiers : `c2027.mp4`, `c2027.poster.jpg`, `c2027.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2027

**Titre (anglais)**

```text
C2027 use of undefined type: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A source file calls a member of a class it only knows by a forward declaration, so the compiler reports C2027. The video includes the header of the class by hand, then lets CppPilot fix the same error.

What C2027 means: The type is declared but not defined at that point: the compiler knows its name, not its size or its members. A forward declaration such as class Widget; permits declarations using pointers or references, but creating an object, accessing its members, or taking its size requires a complete type.

Every cause of C2027, with the broken code and its correction:
https://cpppilot.com/errors/c2027?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2027, C2027 use of undefined type, error C2027, use of undefined type, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2027 utilisation d’un type non défini – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un fichier source appelle un membre d’une classe qu’il ne connaît que par une déclaration anticipée : le compilateur signale donc C2027. La vidéo inclut l’en-tête de la classe à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2027 : Le type est déclaré mais pas défini à cet endroit : le compilateur connaît son nom, pas sa taille ni ses membres. Une déclaration anticipée comme class Widget; autorise des déclarations avec pointeurs ou références, mais créer un objet, accéder à ses membres ou prendre sa taille exige un type complet.

Toutes les causes de C2027, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2027?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 6. c2039 (1:28)

Fichiers : `c2039.mp4`, `c2039.poster.jpg`, `c2039.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2039

**Titre (anglais)**

```text
C2039 is not a member of: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
push_back is misspelled pushback, so the compiler reports C2039. The video corrects the name by hand, then lets CppPilot fix the same error.

What C2039 means: The name after . , -› , or :: is not a member of that class or namespace, as far as the compiler knows at that point.

Every cause of C2039, with the broken code and its correction:
https://cpppilot.com/errors/c2039?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2039, C2039 is not a member of, error C2039, is not a member of, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2039 n’est pas membre de – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
push_back est mal orthographié en pushback : le compilateur signale donc C2039. La vidéo corrige le nom à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2039 : Le nom après . , -› ou :: n’est pas membre de cette classe ou de cet espace de noms, selon les déclarations connues du compilateur à cet endroit.

Toutes les causes de C2039, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2039?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 7. c2061 (1:29)

Fichiers : `c2061.mp4`, `c2061.poster.jpg`, `c2061.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2061

**Titre (anglais)**

```text
C2061 syntax error: identifier: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A parameter uses string without its std namespace, so the compiler reports C2061. The video qualifies the type as std::string by hand, then lets CppPilot fix the same error.

What C2061 means: The compiler found a name where it expected a type it knows, most often in the parameter list of a function.

Every cause of C2061, with the broken code and its correction:
https://cpppilot.com/errors/c2061?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2061, C2061 syntax error: identifier, error C2061, syntax error: identifier, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2061 erreur de syntaxe : identificateur – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un paramètre utilise string sans son espace de noms std : le compilateur signale donc C2061. La vidéo qualifie le type en std::string à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2061 : Le compilateur a trouvé un nom là où il attendait un type connu, le plus souvent dans la liste des paramètres d’une fonction.

Toutes les causes de C2061, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2061?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 8. c2065 (1:31)

Fichiers : `c2065.mp4`, `c2065.poster.jpg`, `c2065.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2065  
YouTube : https://youtu.be/H3vc9yZpSuQ (en ligne)

**Titre (anglais)**

```text
C2065 undeclared identifier: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
main.cpp uses std::cout but only includes the string header, so the compiler reports C2065. The video adds the missing include by hand, then lets CppPilot fix the same error.

What C2065 means: The compiler met a name it has no declaration for at that point of the file.

Download a C2065 example and compile it before and after adding <iostream>:
https://cpppilot.com/errors/c2065?from=youtube#reproduce

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2065, C2065 undeclared identifier, error C2065, undeclared identifier, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2065 identificateur non déclaré – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
main.cpp utilise std::cout mais n’inclut que l’en-tête string : le compilateur signale donc C2065. La vidéo ajoute l’include manquant à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2065 : Le compilateur rencontre un nom qui n’a pas de déclaration à cet endroit du fichier.

Téléchargez un exemple C2065 et compilez-le avant et après l’ajout de <iostream> :
https://cpppilot.com/fr/errors/c2065?from=youtube#reproduce

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 9. c2084 (1:27)

Fichiers : `c2084.mp4`, `c2084.poster.jpg`, `c2084.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2084

**Titre (anglais)**

```text
C2084 function already has a body: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A member function is defined in its class and again outside it, so the compiler reports C2084. The video keeps one definition by hand, then lets CppPilot fix the same error.

What C2084 means: The same function is defined twice in one source file, often because a header that defines it is included twice.

Every cause of C2084, with the broken code and its correction:
https://cpppilot.com/errors/c2084?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2084, C2084 function already has a body, error C2084, function already has a body, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2084 la fonction possède déjà un corps – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une fonction membre est définie dans sa classe et de nouveau en dehors : le compilateur signale donc C2084. La vidéo garde une seule définition à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2084 : La même fonction est définie deux fois dans un fichier source, souvent parce qu’un en-tête qui la définit est inclus deux fois.

Toutes les causes de C2084, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2084?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 10. c2143 (1:34)

Fichiers : `c2143.mp4`, `c2143.poster.jpg`, `c2143.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2143

**Titre (anglais)**

```text
C2143 syntax error: missing ';' before: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A pointer member uses a class that is declared only further down, so the compiler reports C2143. The video forward-declares the class by hand, then lets CppPilot fix the same error.

What C2143 means: The compiler stopped at a token it did not expect. The missing ; is often not the real problem: most of the time, the word just before the reported token is a type name the compiler does not know at that point.

Every cause of C2143, with the broken code and its correction:
https://cpppilot.com/errors/c2143?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2143, C2143 syntax error: missing ';' before, error C2143, syntax error: missing ';' before, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2143 erreur de syntaxe : « ; » manquant avant – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un membre pointeur utilise une classe déclarée seulement plus bas : le compilateur signale donc C2143. La vidéo déclare la classe à l’avance à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2143 : Le compilateur s’est arrêté sur un élément inattendu. Le ; manquant n’est souvent pas le vrai problème : le mot précédant l’élément signalé est généralement un nom de type inconnu à cet endroit.

Toutes les causes de C2143, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2143?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 11. c2259 (1:33)

Fichiers : `c2259.mp4`, `c2259.poster.jpg`, `c2259.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2259

**Titre (anglais)**

```text
C2259 cannot instantiate abstract class: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
An override misses the const of the pure virtual function it should replace, so the compiler reports C2259. The video adds const by hand, then lets CppPilot fix the same error.

What C2259 means: The class still has at least one pure virtual function ( = 0 ) without an implementation, so no object of it can be created. The messages that follow name each function still missing.

Every cause of C2259, with the broken code and its correction:
https://cpppilot.com/errors/c2259?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2259, C2259 cannot instantiate abstract class, error C2259, cannot instantiate abstract class, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2259 impossible d’instancier une classe abstraite – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une redéfinition oublie le const de la fonction virtuelle pure qu’elle doit remplacer : le compilateur signale donc C2259. La vidéo ajoute const à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2259 : La classe comporte encore au moins une fonction virtuelle pure ( = 0 ) sans implémentation et ne peut donc pas être instanciée. Les messages suivants nomment chaque fonction manquante.

Toutes les causes de C2259, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2259?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 12. c2280 (1:33)

Fichiers : `c2280.mp4`, `c2280.poster.jpg`, `c2280.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2280

**Titre (anglais)**

```text
C2280 attempting to reference a deleted function: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A std::unique_ptr is copied instead of moved, so the compiler reports C2280. The video moves it with std::move by hand, then lets CppPilot fix the same error.

What C2280 means: The code calls a function that is deleted, most often the copy constructor or the copy assignment of a type that can only be moved.

Every cause of C2280, with the broken code and its correction:
https://cpppilot.com/errors/c2280?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2280, C2280 attempting to reference a deleted function, error C2280, attempting to reference a deleted function, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2280 tentative de référence à une fonction supprimée – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un std::unique_ptr est copié au lieu d’être déplacé : le compilateur signale donc C2280. La vidéo le déplace à la main avec std::move, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2280 : Le code appelle une fonction supprimée, le plus souvent le constructeur ou l’opérateur d’affectation par copie d’un type qui ne peut être que déplacé.

Toutes les causes de C2280, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2280?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 13. c2440 (1:27)

Fichiers : `c2440.mp4`, `c2440.poster.jpg`, `c2440.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2440

**Titre (anglais)**

```text
C2440 cannot convert: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A string literal is assigned to a char pointer, so the compiler reports C2440. The video declares the pointer const char* by hand, then lets CppPilot fix the same error.

What C2440 means: The compiler has no implicit conversion from the type of the value to the type it is assigned, returned, or cast to.

Every cause of C2440, with the broken code and its correction:
https://cpppilot.com/errors/c2440?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2440, C2440 cannot convert, error C2440, cannot convert, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2440 conversion impossible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un littéral de chaîne est affecté à un pointeur char : le compilateur signale donc C2440. La vidéo déclare le pointeur const char* à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2440 : Le compilateur ne dispose d’aucune conversion implicite entre le type de la valeur et le type de destination d’une affectation, d’un retour ou d’une conversion.

Toutes les causes de C2440, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2440?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 14. c2512 (1:35)

Fichiers : `c2512.mp4`, `c2512.poster.jpg`, `c2512.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2512

**Titre (anglais)**

```text
C2512 no appropriate default constructor available: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
An object is created without arguments while its class only has a constructor with parameters, so the compiler reports C2512. The video passes the arguments by hand, then lets CppPilot fix the same error.

What C2512 means: The code creates an object without arguments, and its class has no constructor that takes none. Declaring any constructor removes the one the compiler would generate.

Every cause of C2512, with the broken code and its correction:
https://cpppilot.com/errors/c2512?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2512, C2512 no appropriate default constructor available, error C2512, no appropriate default constructor available, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2512 aucun constructeur par défaut approprié disponible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un objet est créé sans argument alors que sa classe n’a qu’un constructeur avec paramètres : le compilateur signale donc C2512. La vidéo passe les arguments à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2512 : Le code crée un objet sans argument et sa classe n’a pas de constructeur sans paramètre. Déclarer un constructeur supprime celui que le compilateur aurait généré.

Toutes les causes de C2512, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2512?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 15. c2664 (1:27)

Fichiers : `c2664.mp4`, `c2664.poster.jpg`, `c2664.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c2664

**Titre (anglais)**

```text
C2664 cannot convert argument: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A string literal is passed to a non-const std::string reference, so the compiler reports C2664. The video makes the parameter a const reference by hand, then lets CppPilot fix the same error.

What C2664 means: An argument of a function call cannot be converted to the type of its parameter.

Every cause of C2664, with the broken code and its correction:
https://cpppilot.com/errors/c2664?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C2664, C2664 cannot convert argument, error C2664, cannot convert argument, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C2664 conversion de l’argument impossible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un littéral de chaîne est passé à une référence std::string non const : le compilateur signale donc C2664. La vidéo rend le paramètre const à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C2664 : Un argument d’un appel de fonction ne peut pas être converti vers le type du paramètre correspondant.

Toutes les causes de C2664, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c2664?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 16. c3861 (1:30)

Fichiers : `c3861.mp4`, `c3861.poster.jpg`, `c3861.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c3861

**Titre (anglais)**

```text
C3861 identifier not found: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
main calls a function that is only defined below it, so the compiler reports C3861. The video declares the function before main by hand, then lets CppPilot fix the same error.

What C3861 means: The code calls a function the compiler has not seen declared at that point. Unlike C, C++ never declares a function implicitly.

Every cause of C3861, with the broken code and its correction:
https://cpppilot.com/errors/c3861?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C3861, C3861 identifier not found, error C3861, identifier not found, compiler error, C++ build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C3861 identificateur introuvable – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
main appelle une fonction définie seulement plus bas : le compilateur signale donc C3861. La vidéo déclare la fonction avant main à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C3861 : Le code appelle une fonction dont le compilateur n’a pas encore vu la déclaration. Contrairement au C, C++ ne déclare jamais une fonction implicitement.

Toutes les causes de C3861, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c3861?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

## Avertissements du compilateur MSVC, corrigés dans Visual Studio

Playlist : **MSVC compiler warnings, fixed in Visual Studio**

### 17. c4244 (1:34)

Fichiers : `c4244.mp4`, `c4244.poster.jpg`, `c4244.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c4244

**Titre (anglais)**

```text
C4244 conversion, possible loss of data: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A double result is stored in an int in a project that treats warnings as errors, so C4244 stops the build. The video declares the variable as a double by hand, then lets CppPilot fix the same warning.

What C4244 means: A value is converted implicitly to a type that cannot hold every value of the original type: the fractional part or the high bits may be lost.

Every cause of C4244, with the broken code and its correction:
https://cpppilot.com/errors/c4244?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C4244, C4244 conversion, possible loss of data, error C4244, conversion, possible loss of data, compiler warning, C++ warning, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C4244 conversion, perte de données possible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Un résultat double est rangé dans un int, dans un projet qui traite les avertissements comme des erreurs : C4244 arrête donc le build. La vidéo déclare la variable en double à la main, puis laisse CppPilot corriger le même avertissement.

Ce que signifie C4244 : Une valeur est convertie implicitement vers un type qui ne peut pas représenter toutes les valeurs du type d’origine : la partie fractionnaire ou les bits de poids fort peuvent être perdus.

Toutes les causes de C4244, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c4244?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 18. c4267 (1:36)

Fichiers : `c4267.mp4`, `c4267.poster.jpg`, `c4267.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c4267

**Titre (anglais)**

```text
C4267 conversion from 'size_t', possible loss of data: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A container size is stored in an int in a project that treats warnings as errors, so C4267 stops the build. The video declares the variable as size_t by hand, then lets CppPilot fix the same warning.

What C4267 means: In x64 builds, size_t has 64 bits and int 32. The warning appears when a size, such as vector::size() or strlen , is stored in an int .

Every cause of C4267, with the broken code and its correction:
https://cpppilot.com/errors/c4267?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C4267, C4267 conversion from 'size_t', possible loss of data, error C4267, conversion from 'size_t', possible loss of data, compiler warning, C++ warning, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C4267 conversion depuis size_t, perte de données possible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
La taille d’un conteneur est rangée dans un int, dans un projet qui traite les avertissements comme des erreurs : C4267 arrête donc le build. La vidéo déclare la variable en size_t à la main, puis laisse CppPilot corriger le même avertissement.

Ce que signifie C4267 : En x64, size_t a 64 bits et int en a 32. L’avertissement apparaît lorsqu’une taille, comme vector::size() ou strlen , est stockée dans un int .

Toutes les causes de C4267, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c4267?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 19. c4430 (1:26)

Fichiers : `c4430.mp4`, `c4430.poster.jpg`, `c4430.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c4430

**Titre (anglais)**

```text
C4430 missing type specifier: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A function is defined without a return type, so the compiler reports C4430. The video writes the return type by hand, then lets CppPilot fix the same error.

What C4430 means: The compiler expected a type and did not find one. Most often, a type name is unknown at that point, and C2143 or C2061 errors come with it.

Every cause of C4430, with the broken code and its correction:
https://cpppilot.com/errors/c4430?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C4430, C4430 missing type specifier, error C4430, missing type specifier, compiler warning, C++ warning, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C4430 spécificateur de type manquant – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une fonction est définie sans type de retour : le compilateur signale donc C4430. La vidéo écrit le type de retour à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C4430 : Le compilateur attendait un type et ne l’a pas trouvé. Le plus souvent, un nom de type est inconnu à cet endroit et des erreurs C2143 ou C2061 l’accompagnent.

Toutes les causes de C4430, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c4430?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 20. c4996 (1:31)

Fichiers : `c4996.mp4`, `c4996.poster.jpg`, `c4996.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/c4996  
YouTube : https://youtu.be/V4F-L8Nz44Y (en ligne)

**Titre (anglais)**

```text
C4996 function may be unsafe or deprecated: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
strcpy is called in a project with SDL checks on, so the compiler reports C4996 as an error. The video switches to strcpy_s by hand, then lets CppPilot fix the same error.

What C4996 means: MSVC marks some C runtime functions as unsafe or deprecated. C4996 is a warning, but it stops the build when SDL checks ( /sdl ) or Treat Warnings As Errors are on, as in new projects.

Every cause of C4996, with the broken code and its correction:
https://cpppilot.com/errors/c4996?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
C4996, C4996 function may be unsafe or deprecated, error C4996, function may be unsafe or deprecated, compiler warning, C++ warning, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
C4996 fonction potentiellement dangereuse ou obsolète – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
strcpy est appelé dans un projet où les contrôles SDL sont activés : le compilateur signale donc C4996 comme une erreur. La vidéo passe à strcpy_s à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie C4996 : MSVC marque certaines fonctions du runtime C comme dangereuses ou obsolètes. C4996 est un avertissement, mais il bloque la compilation si SDL checks ( /sdl ) ou Treat Warnings As Errors est activé, comme dans les nouveaux projets.

Toutes les causes de C4996, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/c4996?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

## Erreurs de l'éditeur de liens MSVC, corrigées dans Visual Studio

Playlist : **MSVC linker errors, fixed in Visual Studio**

### 21. lnk1104 (2:09)

Fichiers : `lnk1104.mp4`, `lnk1104.poster.jpg`, `lnk1104.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk1104

**Titre (anglais)**

```text
LNK1104 cannot open file: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
mylib.lib exists, but its folder is not a library directory, so the linker reports LNK1104. The video adds the folder in the project properties by hand, then lets CppPilot fix the same error.

What LNK1104 means: The linker could not open a file it needs: a library it was told to link, or the executable it writes.

Every cause of LNK1104, with the broken code and its correction:
https://cpppilot.com/errors/lnk1104?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK1104, LNK1104 cannot open file, error LNK1104, cannot open file, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK1104 impossible d’ouvrir le fichier – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
mylib.lib existe, mais son dossier n’est pas un répertoire de bibliothèques : l’éditeur de liens signale donc LNK1104. La vidéo ajoute le dossier à la main dans les propriétés du projet, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK1104 : L’éditeur de liens n’a pas pu ouvrir un fichier nécessaire : une bibliothèque à lier ou l’exécutable à écrire.

Toutes les causes de LNK1104, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/lnk1104?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 22. lnk1112 (1:53)

Fichiers : `lnk1112.mp4`, `lnk1112.poster.jpg`, `lnk1112.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk1112

**Titre (anglais)**

```text
LNK1112 module machine type conflicts with target machine type: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
Target Machine is set to x86 by hand in an x64 project, so the linker reports LNK1112. The video sets it back to Not Set by hand, then lets CppPilot fix the same error.

What LNK1112 means: An object file or a library was built for another processor architecture than the program being linked.

Every cause of LNK1112, with the broken code and its correction:
https://cpppilot.com/errors/lnk1112?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK1112, LNK1112 module machine type conflicts with target machine type, error LNK1112, module machine type conflicts with target machine type, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK1112 architecture du module incompatible avec la cible – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
L’ordinateur cible est forcé à x86 dans un projet x64 : l’éditeur de liens signale donc LNK1112. La vidéo le remet à Not Set à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK1112 : Un fichier objet ou une bibliothèque a été compilé pour une architecture de processeur différente du programme en cours d’édition de liens.

Toutes les causes de LNK1112, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/lnk1112?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 23. lnk1120 (1:43)

Fichiers : `lnk1120.mp4`, `lnk1120.poster.jpg`, `lnk1120.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk1120

**Titre (anglais)**

```text
LNK1120 unresolved externals: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A function is defined under a misspelled name, so the link fails with LNK2019, then LNK1120. The video corrects the name of the definition by hand, then lets CppPilot fix the same error.

What LNK1120 means: LNK1120 is a summary: it ends the link and counts the symbols the linker could not resolve. The errors to fix are the LNK2019 and LNK2001 errors listed before it.

Every cause of LNK1120, with the broken code and its correction:
https://cpppilot.com/errors/lnk1120?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK1120, LNK1120 unresolved externals, error LNK1120, unresolved externals, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK1120 symboles externes non résolus – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
A function is defined under a misspelled name, so the link fails with LNK2019, then LNK1120. The video corrects the name of the definition by hand, then lets CppPilot fix the same error.

Ce que signifie LNK1120 : LNK1120 est un résumé : il termine l’édition de liens et compte les symboles non résolus. Les erreurs à corriger sont les LNK2019 et LNK2001 qui le précèdent.

Toutes les causes de LNK1120, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/lnk1120?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 24. lnk2001 (1:45)

Fichiers : `lnk2001.mp4`, `lnk2001.poster.jpg`, `lnk2001.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk2001  
YouTube : https://youtu.be/AzF50u77C-s (en ligne)

**Titre (anglais)**

```text
LNK2001 unresolved external symbol: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
Counter declares a static member that is never defined, so the linker reports LNK2001. The video defines it by hand in counter.cpp, then lets CppPilot fix the same error.

What LNK2001 means: The linker could not find a matching definition for a referenced function or variable in the object files and libraries it searched. Unlike LNK2019 , this message does not name a referencing function in the same diagnostic. It can involve functions, global variables, static members, or virtual functions.

Download an LNK2001 example and add the missing definition of a static member:
https://cpppilot.com/errors/lnk2001?from=youtube#reproduce

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK2001, LNK2001 unresolved external symbol, error LNK2001, unresolved external symbol, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK2001 symbole externe non résolu – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Counter déclare un membre static jamais défini : l’éditeur de liens signale donc LNK2001. La vidéo le définit à la main dans counter.cpp, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK2001 : L’éditeur de liens n’a trouvé aucune définition correspondante d’une fonction ou variable référencée dans les fichiers objet et bibliothèques parcourus. Contrairement à LNK2019 , ce diagnostic ne nomme pas la fonction appelante. Il peut concerner des fonctions, des variables globales, des membres statiques ou des fonctions virtuelles.

Téléchargez un exemple LNK2001 et ajoutez la définition manquante d’un membre statique :
https://cpppilot.com/fr/errors/lnk2001?from=youtube#reproduce

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 25. lnk2005 (1:39)

Fichiers : `lnk2005.mp4`, `lnk2005.poster.jpg`, `lnk2005.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk2005

**Titre (anglais)**

```text
LNK2005 symbol already defined: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A function defined in a header included by two source files makes the linker report LNK2005. The video marks the function inline by hand, then lets CppPilot fix the same error.

What LNK2005 means: The linker found conflicting definitions of the same symbol in different inputs. Ordinary externally linked functions and non-inline variables need a single definition; inline functions, inline variables, and templates have additional rules. LNK1169 usually follows as a summary.

Every cause of LNK2005, with the broken code and its correction:
https://cpppilot.com/errors/lnk2005?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK2005, LNK2005 symbol already defined, error LNK2005, symbol already defined, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK2005 symbole déjà défini – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une fonction définie dans un en-tête inclus par deux fichiers sources fait signaler LNK2005 par l’éditeur de liens. La vidéo déclare la fonction inline à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK2005 : L’éditeur de liens a trouvé des définitions contradictoires d’un même symbole dans différentes entrées. Les fonctions ordinaires à liaison externe et les variables non inline exigent une définition unique ; les fonctions inline, variables inline et modèles suivent des règles supplémentaires. LNK1169 apparaît généralement ensuite en résumé.

Toutes les causes de LNK2005, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/lnk2005?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 26. lnk2019 (1:54)

Fichiers : `lnk2019.mp4`, `lnk2019.poster.jpg`, `lnk2019.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk2019  
YouTube : https://youtu.be/k6ilPFKuTNE (en ligne)

**Titre (anglais)**

```text
LNK2019 unresolved external symbol: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
compute.cpp exists on disk but is not part of the project, so the linker reports LNK2019. The video includes the file by hand in Solution Explorer, then lets CppPilot fix the same error.

What LNK2019 means: The compiler found a declaration of the function or variable, so the code compiled, but the linker found no definition of it in any object file or library it was given. The message names the missing symbol and the function that uses it.

Download an LNK2019 example and build it with and without the source file defining Compute:
https://cpppilot.com/errors/lnk2019?from=youtube#reproduce

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK2019, LNK2019 unresolved external symbol, error LNK2019, unresolved external symbol, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK2019 symbole externe non résolu – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
compute.cpp existe sur le disque mais ne fait pas partie du projet : l’éditeur de liens signale donc LNK2019. La vidéo inclut le fichier à la main dans l’Explorateur de solutions, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK2019 : Le compilateur a trouvé une déclaration de la fonction ou de la variable, ce qui permet la compilation, mais l’éditeur de liens n’a trouvé aucune définition dans les fichiers objet ou bibliothèques fournis. Le message nomme le symbole manquant et la fonction qui l’utilise.

Téléchargez un exemple LNK2019 et compilez-le avec et sans le fichier source qui définit Compute :
https://cpppilot.com/fr/errors/lnk2019?from=youtube#reproduce

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 27. lnk2038 (2:06)

Fichiers : `lnk2038.mp4`, `lnk2038.poster.jpg`, `lnk2038.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/lnk2038

**Titre (anglais)**

```text
LNK2038 mismatch detected: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
An application built with /MD links a static library built with /MT, so the linker reports LNK2038. The video aligns the runtime libraries by hand, then lets CppPilot fix the same error.

What LNK2038 means: Every object file records the C runtime and the iterator debug level it was compiled with. The linker refuses to mix object files and libraries that disagree, because they would use incompatible versions of the standard library.

Every cause of LNK2038, with the broken code and its correction:
https://cpppilot.com/errors/lnk2038?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
LNK2038, LNK2038 mismatch detected, error LNK2038, mismatch detected, linker error, C++ link error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
LNK2038 incompatibilité détectée – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une application compilée avec /MD est liée à une bibliothèque statique compilée avec /MT : l’éditeur de liens signale donc LNK2038. La vidéo aligne les bibliothèques runtime à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie LNK2038 : Chaque fichier objet enregistre le runtime C et le niveau de débogage des itérateurs utilisés à sa compilation. L’éditeur de liens refuse de mélanger des fichiers objet et bibliothèques qui divergent, car ils utiliseraient des versions incompatibles de la bibliothèque standard.

Toutes les causes de LNK2038, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/lnk2038?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

## Erreurs MSBuild, corrigées dans Visual Studio

Playlist : **MSBuild errors, fixed in Visual Studio**

### 28. msb3073 (1:52)

Fichiers : `msb3073.mp4`, `msb3073.poster.jpg`, `msb3073.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/msb3073

**Titre (anglais)**

```text
MSB3073 command exited with code: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
A post-build copy names a file whose path contains a space, without quotes, so the build ends with MSB3073. The video quotes the paths by hand, then lets CppPilot fix the same error.

What MSB3073 means: An executable run by MSBuild's Exec task reported an error condition. This can happen before compilation, during a custom step, or after linking. The message names the command and its exit code; inspect that tool's output to find the cause. A custom error-matching expression can also make Exec report failure even when the executable exits with code zero.

Every cause of MSB3073, with the broken code and its correction:
https://cpppilot.com/errors/msb3073?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
MSB3073, MSB3073 command exited with code, error MSB3073, command exited with code, MSBuild, build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
MSB3073 commande terminée avec le code – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
Une copie post-build nomme un fichier dont le chemin contient une espace, sans guillemets : le build se termine donc par MSB3073. La vidéo met les chemins entre guillemets à la main, puis laisse CppPilot corriger la même erreur.

Ce que signifie MSB3073 : Un exécutable lancé par la tâche Exec de MSBuild a signalé une erreur. Cela peut arriver avant la compilation, dans une étape personnalisée ou après l’édition de liens. Le message nomme la commande et son code de sortie ; examinez sa sortie pour trouver la cause. Une expression personnalisée de reconnaissance d’erreurs peut aussi faire échouer Exec même si l’exécutable renvoie zéro.

Toutes les causes de MSB3073, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/msb3073?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 29. msb8020 (1:44)

Fichiers : `msb8020.mp4`, `msb8020.poster.jpg`, `msb8020.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/errors/msb8020

**Titre (anglais)**

```text
MSB8020 build tools cannot be found: how to fix it in Visual Studio (C++)
```

**Description (anglais)**

```text
The project asks for the Visual Studio 2013 toolset, which is not installed, so the build stops with MSB8020. The video selects the installed toolset by hand, then lets CppPilot fix the same error.

What MSB8020 means: The project asks for a version of the MSVC compiler, its platform toolset, that is not installed in this Visual Studio.

Every cause of MSB8020, with the broken code and its correction:
https://cpppilot.com/errors/msb8020?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
MSB8020, MSB8020 build tools cannot be found, error MSB8020, build tools cannot be found, MSBuild, build error, Visual Studio, C++, MSVC, CppPilot
```

**Titre (traduction française)**

```text
MSB8020 outils de compilation introuvables – correction dans Visual Studio (C++)
```

**Description (traduction française)**

```text
The project asks for the Visual Studio 2013 toolset, which is not installed, so the build stops with MSB8020. The video selects the installed toolset by hand, then lets CppPilot fix the same error.

Ce que signifie MSB8020 : Le projet demande une version du compilateur MSVC, son jeu d’outils de plateforme, qui n’est pas installée dans cette instance de Visual Studio.

Toutes les causes de MSB8020, avec le code fautif et sa correction :
https://cpppilot.com/fr/errors/msb8020?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

## CppPilot dans Visual Studio

Playlist : **CppPilot in Visual Studio**

### 30. analysis (1:25)

Fichiers : `analysis.mp4`, `analysis.poster.jpg`, `analysis.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/features/project-analysis

**Titre (anglais)**

```text
Analyze and fix the build settings of a C++ solution with CppPilot
```

**Description (anglais)**

```text
CppPilot analyzes a solution with an application and a static library, finds runtime libraries that differ in Release and _DEBUG defined in a Release build, then fixes the two project files on request.

Many build problems are settings problems: a project linked with another runtime, a Release configuration that builds a Debug project, an include directory that drops inherited values. CppPilot checks for these patterns and explains its findings.

More on this feature:
https://cpppilot.com/features/project-analysis?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Analyser et corriger les réglages de build d’une solution C++ avec CppPilot
```

**Description (traduction française)**

```text
CppPilot analyse une solution composée d’une application et d’une bibliothèque statique, trouve des bibliothèques runtime différentes en Release et _DEBUG défini dans un build Release, puis corrige les deux fichiers projet à la demande.

De nombreux problèmes de compilation sont des problèmes de réglages : projet lié avec un autre runtime, configuration Release compilant un projet Debug ou dossier d’inclusion supprimant les valeurs héritées. CppPilot recherche ces situations et explique ses observations.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/features/project-analysis?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 31. crash (1:15)

Fichiers : `crash.mp4`, `crash.poster.jpg`, `crash.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/features/crash-analysis

**Titre (anglais)**

```text
Explain and fix a C++ crash with AI in the Visual Studio debugger
```

**Description (anglais)**

```text
A C++ program breaks on an access violation under the Visual Studio debugger. CppPilot explains the null pointer from the call stack and local variables, then fixes it on request.

When your program crashes under the debugger, or when a user sends you a crash dump, CppPilot reads what the debugger sees and asks the selected AI for a likely cause, supporting evidence, and a proposed correction.

More on this feature:
https://cpppilot.com/features/crash-analysis?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ debugging
```

**Titre (traduction française)**

```text
Expliquer et corriger un crash C++ avec l’IA dans le débogueur de Visual Studio
```

**Description (traduction française)**

```text
Un programme C++ s’arrête sur une violation d’accès sous le débogueur de Visual Studio. CppPilot explique le pointeur nul à partir de la pile des appels et des variables locales, puis le corrige à la demande.

Lorsque le programme plante sous le débogueur ou qu’un utilisateur vous envoie un dump, CppPilot lit les informations du débogueur et demande à l’IA choisie une cause probable, les éléments qui l’étayent et une proposition de correction.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/features/crash-analysis?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 32. dump (1:01)

Fichiers : `dump.mp4`, `dump.poster.jpg`, `dump.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/guides/analyze-crash-dump

**Titre (anglais)**

```text
Analyze a C++ crash dump in Visual Studio with CppPilot
```

**Description (anglais)**

```text
A program wrote a crash dump on a user's machine. CppPilot opens it in the Visual Studio debugger with the program's symbols, and explains the null pointer from the call stack and the local variables.

A crash dump records the state of a program at the moment it crashed: the threads, their call stacks, and, in a full dump, all the memory. With the matching symbols, Visual Studio shows it as if the debugger had stopped on the crash.

More on this feature:
https://cpppilot.com/guides/analyze-crash-dump?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ debugging
```

**Titre (traduction française)**

```text
Analyser un dump de crash C++ dans Visual Studio avec CppPilot
```

**Description (traduction française)**

```text
Un programme a écrit un dump de crash chez un utilisateur. CppPilot l’ouvre dans le débogueur de Visual Studio avec les symboles du programme et explique le pointeur nul à partir de la pile des appels et des variables locales.

Un fichier dump enregistre l’état du programme au moment du plantage : threads, piles d’appels et, dans un dump complet, toute la mémoire. Avec les symboles correspondants, Visual Studio l’affiche comme si le débogueur s’était arrêté au moment du plantage.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/guides/analyze-crash-dump?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 33. fixall (1:06)

Fichiers : `fixall.mp4`, `fixall.poster.jpg`, `fixall.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/features/fix-build-errors  
YouTube : https://youtu.be/-m8yEOojRtI (en ligne)

**Titre (anglais)**

```text
Fix five C++ build errors at once with CppPilot in Visual Studio
```

**Description (anglais)**

```text
Library fails to build with five errors of three kinds. CppPilot shows each one as a card, and Fix all errors corrects them in one pass, then rebuilds the project to check every fix.

CppPilot reads each compiler, linker, or MSBuild error with your code and the project settings Visual Studio evaluates, explains its likely cause, and lets you request corrections. Rebuilds show whether each correction resolved the diagnostic.

More on this feature:
https://cpppilot.com/features/fix-build-errors?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Corriger cinq erreurs de build C++ d’un coup avec CppPilot dans Visual Studio
```

**Description (traduction française)**

```text
Library échoue avec cinq erreurs de trois types. CppPilot affiche chacune sur une carte, et Fix all errors les corrige en une passe, puis recompile le projet pour vérifier chaque correction.

CppPilot lit chaque erreur du compilateur, de l’éditeur de liens ou de MSBuild avec votre code et les réglages évalués par Visual Studio, explique sa cause probable et permet de demander des corrections. Les recompilations vérifient si chaque correction résout le diagnostic.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/features/fix-build-errors?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 34. pch (1:16)

Fichiers : `pch.mp4`, `pch.poster.jpg`, `pch.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/guides/precompiled-headers

**Titre (anglais)**

```text
Set up precompiled headers in a C++ project with CppPilot
```

**Description (anglais)**

```text
CppPilot finds a C++ project of eleven files without a precompiled header, then creates pch.h and pch.cpp and sets the project to use them, and the project builds again.

A precompiled header saves compiled state for a set of headers, which compatible source files can reuse. Each build configuration needs compatible compiler options and its own output. This can reduce repeated header parsing.

More on this feature:
https://cpppilot.com/guides/precompiled-headers?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Mettre en place les en-têtes précompilés d’un projet C++ avec CppPilot
```

**Description (traduction française)**

```text
CppPilot trouve un projet C++ de onze fichiers sans en-tête précompilé, puis crée pch.h et pch.cpp et règle le projet pour les utiliser, et le projet se génère de nouveau.

Un en-tête précompilé sauvegarde l’état compilé d’un ensemble d’en-têtes pour le réutiliser dans des fichiers source compatibles. Chaque configuration nécessite des options de compilation compatibles et sa propre sortie. Cela peut réduire les analyses répétées d’en-têtes.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/guides/precompiled-headers?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 35. review (1:19)

Fichiers : `review.mp4`, `review.poster.jpg`, `review.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/features/code-review

**Titre (anglais)**

```text
Review a C++ change with AI before the commit with CppPilot
```

**Description (anglais)**

```text
CppPilot reviews an uncommitted C++ change from the Git Changes window of Visual Studio, finds an out-of-bounds read and a division by zero, then fixes both findings on request.

Start a review from the Git Changes window before you commit. CppPilot asks your selected AI to look for bugs and risks in your changes, and shows each finding with its priority and location.

More on this feature:
https://cpppilot.com/features/code-review?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Relire un changement C++ avec l’IA avant le commit grâce à CppPilot
```

**Description (traduction française)**

```text
CppPilot relit un changement C++ non commité depuis la fenêtre Modifications Git de Visual Studio, trouve une lecture hors limites et une division par zéro, puis corrige les deux constats à la demande.

Lancez une revue depuis la fenêtre Git Changes avant de créer un commit. CppPilot demande à l’IA choisie de rechercher les bugs et risques dans vos modifications, puis présente chaque observation avec sa priorité et son emplacement.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/features/code-review?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 36. speedup (1:20)

Fichiers : `speedup.mp4`, `speedup.poster.jpg`, `speedup.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/guides/speed-up-cpp-builds

**Titre (anglais)**

```text
Find and fix slow C++ build settings with CppPilot in Visual Studio
```

**Description (anglais)**

```text
CppPilot checks the build settings of a C++ project, turns on parallel compilation, and restores incremental linking in Debug, then the project is built again.

Most slow C++ builds come from a few settings: files compiled one at a time, headers parsed again in every file, and Release options in Debug. Measure first, then change the settings that matter.

More on this feature:
https://cpppilot.com/guides/speed-up-cpp-builds?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Trouver et corriger les réglages de build C++ lents avec CppPilot dans Visual Studio
```

**Description (traduction française)**

```text
CppPilot vérifie les réglages de build d’un projet C++, active la compilation parallèle et rétablit l’édition de liens incrémentielle en Debug, puis le projet est de nouveau généré.

Les compilations C++ lentes proviennent souvent de quelques réglages : fichiers compilés un à un, en-têtes réanalysés dans chaque fichier et options Release en Debug. Mesurez d’abord, puis changez les réglages qui comptent.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/guides/speed-up-cpp-builds?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

### 37. upgrade (1:18)

Fichiers : `upgrade.mp4`, `upgrade.poster.jpg`, `upgrade.{en,fr,de,it,es}.vtt`  
Page : https://cpppilot.com/guides/upgrade-cpp-project

**Titre (anglais)**

```text
Modernize the settings of an old C++ project with CppPilot in Visual Studio
```

**Description (anglais)**

```text
CppPilot finds the outdated settings of an old C++ project, C++14, conformance mode off, and Minimal Rebuild, then moves it to C++17 with conformance mode on.

Opening an old solution in a new Visual Studio is the easy part. The new toolset is stricter, some old libraries no longer link, and settings that once were defaults are now outdated. Upgrade step by step.

More on this feature:
https://cpppilot.com/guides/upgrade-cpp-project?from=youtube

Subtitles: English, French, German, Italian, Spanish.

CppPilot is a Visual Studio extension that explains and fixes C++ build errors, crashes and project settings with the AI CLI you choose (Codex or Claude Code), or with CppPilot Cloud.
Install it from the Visual Studio Marketplace: https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```

**Tags**

```text
Visual Studio, C++, MSVC, CppPilot, AI, Visual Studio extension, C++ project
```

**Titre (traduction française)**

```text
Moderniser les réglages d’un ancien projet C++ avec CppPilot dans Visual Studio
```

**Description (traduction française)**

```text
CppPilot finds the outdated settings of an old C++ project, C++14, conformance mode off, and Minimal Rebuild, then moves it to C++17 with conformance mode on.

Ouvrir une ancienne solution dans un nouveau Visual Studio est la partie facile. Le nouveau jeu d’outils est plus strict, certaines bibliothèques ne se lient plus et d’anciens réglages par défaut sont dépassés. Procédez par étapes.

En savoir plus sur cette fonctionnalité :
https://cpppilot.com/fr/guides/upgrade-cpp-project?from=youtube

Narration en anglais, sous-titres en anglais, français, allemand, italien et espagnol.

CppPilot est une extension Visual Studio qui explique et corrige les erreurs de build C++, les plantages et les réglages de projet avec le CLI IA de votre choix (Codex ou Claude Code), ou avec CppPilot Cloud.
À installer depuis le Visual Studio Marketplace : https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot

#cpp #visualstudio #msvc
```
