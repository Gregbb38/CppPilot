# Terminologie C++ dans les traductions

Révision du 14 novembre 2026. Les explications restent dans la langue choisie.
L’anglais est conservé lorsqu’il permet d’identifier une notion C++ sans ambiguïté.

| Notion | Formulation retenue |
| --- | --- |
| scoped enum | Terme conservé, avec `enum class` ou `enum struct` comme repère. Éviter « énumération à portée » sans explication. |
| narrowing conversion | Terme conservé, accompagné d’une explication du risque de perte d’information. |
| move-only callable | Termes conservés ; préciser que l’objet peut être déplacé mais pas copié. |
| dangling pointer | Terme conservé avec une explication sur l’objet dont la durée de vie est terminée. |
| override d’une fonction virtuelle | Redéfinition de la fonction virtuelle de la classe de base ; ne pas confondre avec une surcharge (`overload`). |
| override d’un réglage | Valeur spécifique qui prend le pas sur la valeur héritée ; ne pas traduire par « invalidation ». |
| forward declaration, translation unit, calling convention | Les traductions établies restent acceptables : déclaration anticipée, unité de traduction, convention d’appel. |

Les mots-clés et identificateurs (`const`, `override`, `inline`, `extern`, `std::unique_ptr`,
etc.), options du compilateur, noms de fichiers et blocs de code sont conservés.
Les menus CppPilot suivent les traductions réelles de l’extension. Les chemins de menus
de Visual Studio restent en anglais dans les guides DE/IT/ES pour faciliter leur recherche.

Cette passe a modifié 42 segments supplémentaires dans les quatre catalogues. Elle
cible les ambiguïtés repérées ; elle ne certifie pas à elle seule chaque affirmation
technique de tous les guides. Les 113 tests ciblés du site passent, dont la comparaison
des blocs de code entre les langues et les contrôles ajoutés sur cette terminologie.

Références consultées :
[énumérations C++](https://learn.microsoft.com/en-us/cpp/cpp/enumerations-cpp?view=msvc-170),
[spécificateur override](https://learn.microsoft.com/en-us/cpp/cpp/override-specifier?view=msvc-170),
[narrowing conversions](https://learn.microsoft.com/en-us/cpp/error-messages/compiler-warnings/compiler-warning-level-1-c4838?view=msvc-170)
et [violations d’accès](https://learn.microsoft.com/en-us/shows/inside/c0000005).

Les corrections sont conservées dans `tools/WebsiteLocalization/technical_review.json`,
prioritaire sur la relecture générale. Les CSV annotés de `artifacts/translation-review/reviewed-2026-11-14/`
intègrent ces modifications en plus des 37 corrections de la passe précédente.
Aucun déploiement n’a été effectué.
