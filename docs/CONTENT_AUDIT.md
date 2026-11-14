# Audit éditorial du site

Date : 14 novembre 2026. Source : `server/CppPilot.Cloud`.
Les corrections sont locales et ne sont pas encore publiées.

## Conclusion

Le positionnement est cohérent : l’extension est gratuite, l’utilisateur peut connecter
son compte Codex ou Claude, et CppPilot Cloud est une option. Le chat et le débogage
interactif restent associés au compte personnel. Aucun besoin de durcir le ton commercial.

Les traductions récentes avaient toutefois des contresens réels, au-delà de simples
maladresses. Les tests de couverture et de liens ne suffisaient pas à les détecter.
Les corrections ci-dessous sont appliquées dans les catalogues et protégées, pour les
cas les plus importants, par des tests sur les pages rendues.

## Défauts corrigés

| Priorité | Emplacement | Défaut | Correction |
| --- | --- | --- | --- |
| Haute | Accueil et analyse des plantages, DE/ES | L’arrêt du débogueur devenait un abandon ou une panne ; « assertion » devenait une affirmation ordinaire en allemand. | Débogueur qui s’arrête, avec distinction entre exception, assertion et interruption de débogage. |
| Haute | Tarifs, ES | Le nom Pro devenait « Profesional ». Une limite glissante devenait sept jours consécutifs, formulation ambiguë. | Nom Pro conservé ; fenêtre mobile de sept jours explicite. |
| Haute | Tarifs, conditions et confidentialité, IT/ES | Le quota d’IA devenait parfois une indemnité, une franchise ou une subvention. | Quota d’utilisation et renouvellement mensuel décrits comme tels ; aucun changement de tarif ou de règle de facturation. |
| Haute | Guide LNK2001, cinq langues | Généralisation injustifiée sur la première fonction virtuelle et la table virtuelle ; cas du destructeur virtuel pur absent. | Explication centrée sur les définitions manquantes et le destructeur virtuel pur ; référence Microsoft ajoutée. |
| Moyenne | Accueil, IT | L’extension devenait « l’intérieur » ; créer un commit devenait un engagement personnel. | « Estensione » et création d’un commit explicites. |
| Moyenne | Revues de code, DE/IT/ES | « Review » devenait parfois un avis ou une recension de produit. | Vocabulaire de revue de code, avec observations et corrections sélectionnées. |
| Moyenne | Présentation et démarrage | Connexion et forfait du fournisseur confondus ; descriptions d’actions de l’IDE peu naturelles. | Connexion existante, plan du fournisseur et actions de l’IDE distingués ; libellés Fix et Open location conservés. |
| Moyenne | Guides, DE/IT | « Header » devenait une ligne d’en-tête de document ; une surcharge de fonction devenait une surcharge au sens de surmenage. « Rebuild » était rendu comme une reconstruction physique. | Header, surcharge de fonction et recompilation explicités dans les passages repérés. |
| Moyenne | Ensemble, ES | Alternance entre tutoiement et vouvoiement ; traduction partielle du nom CppPilot Cloud. | Formules repérées harmonisées vers usted ; nom complet du service conservé. |
| Faible | Ensemble, FR | Mélange de « dump de crash » et « dump de plantage » ; un détail sur l’affichage des demandes dans Visual Studio était omis. | Terminologie des dumps harmonisée et détail rétabli. |
| Faible | Conditions, EN | « Provides all customer service inquiries » était incorrect. | « Handles customer service inquiries and returns », sans modification du rôle décrit. |

La correction sur les destructeurs s’appuie sur la documentation Microsoft :
[classes abstraites et destructeurs virtuels purs](https://learn.microsoft.com/en-us/cpp/cpp/abstract-classes-cpp)
et [diagnostic LNK2001](https://learn.microsoft.com/en-us/cpp/error-messages/tool-errors/linker-tools-error-lnk2001).
La formulation relative à la table virtuelle a été retirée plutôt que présentée comme
une règle générale de MSVC.

## Relecture phrase par phrase (DE/IT/ES)

Une seconde passe a montré que plusieurs défauts du tableau ci-dessus subsistaient
(« kaputt geht », « Rezension », « Zuschuss »), et qu’environ une phrase technique sur
dix par langue gardait un contresens. Les 1 673 unités des trois catalogues ont donc été
relues une à une ; 2 264 traductions sont réécrites dans
`tools/WebsiteLocalization/linguistic_review.json`.

| Priorité | Défaut | Correction |
| --- | --- | --- |
| Haute | Clause de responsabilité DE : l’« event » devenait une manifestation (« Veranstaltung »). | « schadensbegründendes Ereignis » ; formulation équivalente en ES/IT. |
| Haute | Quota DE « Zuschuss », « Zulage » ; IT « autorizzazioni » pour les quotas. | « Kontingent », « quote ». |
| Haute | Les libellés de l’extension cités par le site ne correspondaient pas à ceux de l’interface (y compris en français : « Relire avec CppPilot » au lieu de « Revoir avec CppPilot »). | Libellés alignés automatiquement sur `CppPilotLocalizer.cs` dans les quatre langues ; chemins de menus propres à Visual Studio conservés en anglais en DE/IT/ES. |
| Haute | Contresens techniques : « Einheimische » (locals), « Anrufer » (callers), « Gehäuse » (case), « Seriennummer » (serial), « Requisiten » (props), « vertederos » (dumps), « trillizos », « candado », « maniglia », « oggetti di scena », options `/Yu` traduites, sens inversé (« Il codice viene preceduto… »). | Termes techniques corrects ; identificateurs et options conservés. |
| Haute | Retours à la ligne parasites qui déplaçaient un mot dans l’entrée voisine (4 cas). | Supprimés ; test ajouté. |
| Moyenne | DE « Lösung » pour une solution Visual Studio ; « Mitglied » pour un membre ; messages MSVC non conformes (« ungelöst », « nicht deklarierte Kennung »). | « Projektmappe », « Member », « nicht aufgelöst », « nichtdeklarierter Bezeichner ». |
| Moyenne | ES « vinculador », « Mercado de Visual Studio » ; IT « Mercato di Visual Studio ». | « enlazador », « Visual Studio Marketplace ». |
| Moyenne | Registre mélangé : « tú » en ES, infinitifs impersonnels et « voi » en IT. | Usted en ES, tutoiement à l’impératif en IT. |
| Moyenne | « Merchant of Record » rendu par « eingetragener Händler », « comerciante registrado ». | Terme conservé. |
| Faible | Majuscule après point-virgule en DE ; titres de pages au tutoiement en ES ; « intelligenza artificiale » répété en IT. | Harmonisés. |

## Périmètre et vérification

- Contrôles automatiques sur les 56 pages publiques dans chacune des cinq langues :
  anglais, français, allemand, italien et espagnol, soit 280 routes dans le sitemap.
- Couverture des textes, métadonnées, marqueurs, noms de produits, langues, canonicals,
  liens alternatifs et recherche localisée.
- Comparaison des blocs de code entre chaque traduction et l’anglais.
- Relecture phrase par phrase des quatre catalogues. En français : « crash » et « offre »
  harmonisés en « plantage » et « forfait », « surcharge » (ambigu en C++) remplacé par
  « remplacement » pour *override*, messages MSVC cités traduits, minuscule après les deux-points
  des extraits de recherche.
- Export pour relecture native : `artifacts/translation-review/` (CSV par langue, priorité
  juridique, produit, technique), généré par `tools/WebsiteLocalization/export_review.py`.
- Tests ajoutés : retours à la ligne, lexique fautif par langue, libellés de l’IDE et de
  l’extension conservés en anglais.
- 109 tests ciblés du projet Cloud passent. Aucune compilation de la solution complète.

Commande de contrôle :

```powershell
dotnet test server/CppPilot.Cloud.Tests/CppPilot.Cloud.Tests.csproj --no-restore
```

Les corrections éditoriales reproductibles sont dans
`tools/WebsiteLocalization/editorial_audit.py`. Le script de glossaire les réapplique
après ses propres corrections, afin de ne pas les perdre en régénérant les catalogues.

## Vérification complémentaire du vocabulaire C++

La passe suivant la relecture des CSV conserve les termes anglais lorsque leur
traduction littérale est ambiguë : scoped enum, narrowing conversion, move-only callable
et dangling pointer. Les emplois d’override pour les fonctions virtuelles et pour les
réglages sont distingués. Voir [le lexique technique](CPP_TRANSLATION_TERMS.md).
42 segments supplémentaires ont été ajustés ; les 113 tests ciblés passent.

## Points restant à surveiller

Les catalogues DE/IT/ES ont été relus intégralement, mais pas par des locuteurs natifs.
Une relecture native reste souhaitable, en priorité sur les textes contractuels ; la
relecture de leur formulation ne constitue pas une validation juridique.

Les captures de Visual Studio contiennent encore l’interface anglaise. Les écrans de
compte, connexion et paiement conservent leurs routes et textes anglais. Les commandes,
identificateurs C++, noms de fichiers et diagnostics MSVC originaux sont conservés
volontairement. La fiche Marketplace est hors du périmètre de cet audit du site public.
