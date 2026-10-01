using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace CppPilot
{
    internal static class CppPilotLocalizer
    {
        private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>
            Translations = CreateTranslations();
        private static string language = "en";

        internal static string Language => language;

        internal static void Configure(int visualStudioLcid, string? overrideLanguage = null)
        {
            var selected = CppPilotPreferencesStore.NormalizeUiLanguage(overrideLanguage);
            language = selected.Length > 0 ? selected : ResolveLanguage(visualStudioLcid);
        }

        internal static string ResolveLanguage(int visualStudioLcid)
        {
            try
            {
                var candidate = CultureInfo.GetCultureInfo(visualStudioLcid)
                    .TwoLetterISOLanguageName.ToLowerInvariant();
                return Translations.ContainsKey(candidate) ? candidate : "en";
            }
            catch (ArgumentException)
            {
                return "en";
            }
        }

        internal static string Text(string english)
        {
            if (string.IsNullOrEmpty(english)
                || string.Equals(language, "en", StringComparison.Ordinal))
            {
                return english;
            }

            return Translations.TryGetValue(language, out var localized)
                && localized.TryGetValue(english, out var translated)
                    ? translated
                    : english;
        }

        internal static string Format(string english, params object[] arguments)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                Text(english),
                arguments ?? Array.Empty<object>());
        }

        internal static void Apply(DependencyObject root)
        {
            if (root == null)
            {
                return;
            }

            if (root is Window window)
            {
                window.Title = Text(window.Title);
            }

            if (root is TextBlock textBlock
                && !BindingOperations.IsDataBound(textBlock, TextBlock.TextProperty)
                && textBlock.ReadLocalValue(TextBlock.TextProperty) is string localText)
            {
                textBlock.Text = Text(localText);
            }

            if (root is ContentControl contentControl
                && contentControl.Content is string content)
            {
                contentControl.Content = Text(content);
            }

            if (root is FrameworkElement element && element.ToolTip is string toolTip)
            {
                element.ToolTip = Text(toolTip);
            }

            foreach (var child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dependencyObject)
                {
                    Apply(dependencyObject);
                }
            }
        }

        private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>
            CreateTranslations()
        {
            return new Dictionary<string, IReadOnlyDictionary<string, string>>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["fr"] = CreateFrench(),
                ["de"] = CreateGerman(),
                ["it"] = CreateItalian(),
                ["es"] = CreateSpanish()
            };
        }

        private static IReadOnlyDictionary<string, string> CreateFrench()
        {
            return Extend(Dictionary(new[,]
            {
                { "Allow once", "Autoriser une fois" },
                { "Always allow for this project", "Toujours autoriser pour ce projet" },
                { "Always allow {0} for this project", "Toujours autoriser {0} pour ce projet" },
                { "Always allow {0} for this repository", "Toujours autoriser {0} pour ce dépôt" },
                { "Always allow {0} for this folder", "Toujours autoriser {0} pour ce dossier" },
                { "Always allow {0} when working in this repository", "Toujours autoriser {0} lors du travail dans ce dépôt" },
                { "Always allow {0} when working in this folder", "Toujours autoriser {0} lors du travail dans ce dossier" },
                { "Remember this exact request in this repository", "Mémoriser cette demande exacte dans ce dépôt" },
                { "Remember this exact request in this working folder", "Mémoriser cette demande exacte dans ce dossier de travail" },
                { "this exact request", "cette demande exacte" },
                { "read-only project inspection", "l’inspection du projet en lecture seule" },
                { "file changes", "les modifications de fichiers" },
                { "PowerShell commands", "les commandes PowerShell" },
                { "Bash commands", "les commandes Bash" },
                { "Always allowed for this project", "Toujours autorisé pour ce projet" },
                { "Persistent permissions", "Autorisations persistantes" },
                { "Only exact requests are remembered for their project.", "Seules les demandes exactes sont mémorisées pour leur projet." },
                { "Permissions are limited to one executable or exact request and one folder or Git repository.", "Les autorisations sont limitées à un exécutable ou une demande exacte et à un dossier ou dépôt Git." },
                { "Permissions are limited to safe tool groups, one executable, or an exact request and one folder or Git repository.", "Les autorisations sont limitées aux groupes d’outils sûrs, à un exécutable ou à une demande exacte, ainsi qu’à un dossier ou dépôt Git." },
                { "Permissions are limited to a tool group, one executable, or an exact request and one folder or Git repository.", "Les autorisations sont limitées à un groupe d’outils, à un exécutable ou à une demande exacte, ainsi qu’à un dossier ou dépôt Git." },
                { "Permissions are limited to one tool, a tool group, one executable, or an exact request and one folder or Git repository.", "Les autorisations sont limitées à un outil, un groupe d’outils, un exécutable ou une demande exacte, ainsi qu’à un dossier ou dépôt Git." },
                { "Revoke selected", "Révoquer la sélection" },
                { "Revoke all", "Tout révoquer" },
                { "Allow until this request ends", "Autoriser jusqu’à la fin de cette requête" },
                { "Deny", "Refuser" },
                { "View details", "Voir les détails" },
                { "CppPilot permission details", "Détails des autorisations CppPilot" },
                { "Current request", "Demande actuelle" },
                { "Permission history (memory only)", "Historique des autorisations (en mémoire uniquement)" },
                { "No permission decision yet.", "Aucune décision d’autorisation." },
                { "Provider", "Fournisseur" },
                { "Action", "Action" },
                { "Working directory", "Répertoire de travail" },
                { "Reason", "Motif" },
                { "Exact request", "Demande exacte" },
                { "Allowed once", "Autorisé une fois" },
                { "Allowed until the request ended", "Autorisé jusqu’à la fin de la requête" },
                { "Denied", "Refusé" },
                { "{0} requests permission to {1}.", "{0} demande l’autorisation de {1}." },
                { "use PowerShell", "utiliser PowerShell" },
                { "use Bash", "utiliser Bash" },
                { "run a command", "lancer une commande" },
                { "change files", "modifier des fichiers" },
                { "use additional permissions", "utiliser des autorisations supplémentaires" },
                { "Home", "Accueil" },
                { "Return to CppPilot Home", "Revenir à l’accueil CppPilot" },
                { "Build diagnostics, focused Git reviews, and Codex development assistance from one place.", "Diagnostics de build, revues Git ciblées et assistance Codex réunis au même endroit." },
                { "Workspace status", "État de l’espace de travail" },
                { "Solution", "Solution" },
                { "Git branch", "Branche Git" },
                { "Checking installation and authentication...", "Vérification de l’installation et de l’authentification..." },
                { "Codex usage", "Utilisation de Codex" },
                { "Checking available usage...", "Vérification de l’utilisation disponible..." },
                { "Refresh", "Actualiser" },
                { "Refresh Codex usage limits", "Actualiser les limites d’utilisation de Codex" },
                { "Codex Settings", "Paramètres Codex" },
                { "Configure the Codex CLI used by CppPilot", "Configurer le CLI Codex utilisé par CppPilot" },
                { "Quick actions", "Actions rapides" },
                { "Check the latest build", "Vérifier le dernier build" },
                { "Analyze the existing Visual Studio Build output without starting another build.", "Analyser la sortie Build existante de Visual Studio sans relancer de build." },
                { "Check last build", "Vérifier le dernier build" },
                { "Review current changes", "Revoir les modifications actuelles" },
                { "Review staged, unstaged, and untracked Git changes with repository context.", "Revoir les modifications Git indexées, non indexées et non suivies avec le contexte du dépôt." },
                { "Review changes", "Revoir les modifications" },
                { "Open Codex Chat", "Ouvrir le chat Codex" },
                { "Explore code, ask questions, attach images or text files, or implement a feature in the current repository.", "Explorer le code, poser des questions, joindre des images ou fichiers texte, ou implémenter une fonctionnalité dans le dépôt actuel." },
                { "Open chat", "Ouvrir le chat" },
                { "Build selected project", "Builder le projet sélectionné" },
                { "Review branch", "Revoir la branche" },
                { "New chat", "Nouveau chat" },
                { "Delete", "Supprimer" },
                { "Warning to fix", "Avertissement à corriger" },
                { "Choose a warning below. Open its location to inspect it before applying a fix.", "Choisissez un avertissement ci-dessous. Ouvrez son emplacement avant d’appliquer une correction." },
                { "Open location", "Ouvrir l’emplacement" },
                { "Build errors to fix", "Erreurs de build à corriger" },
                { "Choose one error. CppPilot uses the protected Build Fix workflow and rebuilds only its project when possible.", "Choisissez une erreur. CppPilot utilise le workflow Build Fix protégé et rebuild uniquement son projet lorsque c’est possible." },
                { "Fix all errors", "Tout corriger" },
                { "Attach files", "Joindre des fichiers" },
                { "Drop files anywhere in the chat", "Glissez des fichiers n’importe où dans le chat" },
                { "Ask Codex to explore the repository, explain code, or implement a feature. Press Enter to send, or Shift+Enter for a new line. You can drop images, code, text, or log files anywhere in the chat.", "Demandez à Codex d’explorer le dépôt, d’expliquer du code ou d’implémenter une fonctionnalité. Appuyez sur Entrée pour envoyer ou sur Maj+Entrée pour insérer une nouvelle ligne. Vous pouvez glisser des images ou des fichiers de code, texte et logs n’importe où dans le chat." },
                { "Clear", "Effacer" },
                { "Send", "Envoyer" },
                { "Cancel", "Annuler" },
                { "More actions ▾", "Plus d’actions ▾" },
                { "Copy diagnostics", "Copier les diagnostics" },
                { "Copy result", "Copier le résultat" },
                { "Review Codex changes", "Revoir les modifications Codex" },
                { "Undo Codex changes", "Annuler les modifications Codex" },
                { "Clear local data...", "Effacer les données locales..." },
                { "Anonymous telemetry...", "Télémétrie anonyme..." },
                { "Send feedback", "Envoyer un retour" },
                { "Report issue", "Signaler un problème" },
                { "Select a warning to fix", "Sélectionner un avertissement" },
                { "Fix review findings", "Corriger les problèmes de la revue" },
                { "Fix crash", "Corriger le crash" },
                { "Fix build errors", "Corriger les erreurs de build" },
                { "Rebuild again", "Rebuilder" },
                { "Ready", "Prêt" }, { "Running", "En cours" },
                { "Completed", "Terminé" }, { "Failed", "Échec" },
                { "Cancelled", "Annulé" }, { "Duration", "Durée" },
                { "Model", "Modèle" }, { "Codex default", "Codex par défaut" },
                { "Ready to fix", "Prêt à corriger" },
                { "Correction in progress...", "Correction en cours..." },
                { "Verifying...", "Vérification..." },
                { "Resolved", "Corrigé" },
                { "Still present", "Toujours présente" },
                { "New error", "Nouvelle erreur" },
                { "Not verified", "Non vérifiée" },
                { "Try another fix", "Essayer une autre correction" },
                { "Project unknown", "Projet inconnu" },
                { "Project: {0}", "Projet : {0}" },
                { "Verification: {0}", "Vérification : {0}" },
                { "manual rebuild required", "rebuild manuel requis" },
                { "Build errors found", "Erreurs de build détectées" },
                { "Build succeeded", "Build réussi" },
                { "No build errors found", "Aucune erreur de build" },
                { "Building the solution...", "Build de la solution..." },
                { "Building the selected project...", "Build du projet sélectionné..." },
                { "Reading the latest build output...", "Lecture de la dernière sortie de build..." },
                { "Analyzing build errors with Codex...", "Analyse des erreurs de build avec Codex..." },
                { "Build warnings found", "Avertissements de build détectés" },
                { "Building to verify the fix...", "Build de vérification de la correction..." },
                { "Ready to check the build.", "Prêt à vérifier le build." },
                { "Codex CLI is required", "Le CLI Codex est requis" },
                { "Open install guide", "Ouvrir le guide d’installation" },
                { "Select codex.exe", "Sélectionner codex.exe" },
                { "Save model", "Enregistrer le modèle" },
                { "Test Codex", "Tester Codex" },
                { "Refresh detection", "Actualiser la détection" },
                { "Search again for a compatible local Codex CLI installation", "Rechercher à nouveau une installation locale compatible du CLI Codex" },
                { "Change...", "Modifier..." },
                { "Close", "Fermer" },
                { "Fix all build errors?", "Corriger toutes les erreurs de build ?" }
            }), new[,]
            {
                { "Fix", "Corriger" },
                { "Version unknown", "Version inconnue" }, { "Version {0}", "Version {0}" },
                { "Projects: {0}", "Projets : {0}" },
                { "{0} error is available. Choose Fix for one error or Fix all errors.", "{0} erreur est disponible. Choisissez Corriger pour une erreur ou Tout corriger." },
                { "{0} errors are available. Choose Fix for one error or Fix all errors.", "{0} erreurs sont disponibles. Choisissez Corriger pour une erreur ou Tout corriger." },
                { "CppPilot did not find an error in Visual Studio's Error List.", "CppPilot n’a trouvé aucune erreur dans la liste d’erreurs de Visual Studio." },
                { "Install Codex with the official OpenAI installer, or select an existing codex.exe.", "Installez Codex avec l’installeur officiel OpenAI ou sélectionnez un codex.exe existant." },
                { "Build Solution and Check Errors", "Builder la solution et vérifier les erreurs" },
                { "Check Last Build Errors", "Vérifier les erreurs du dernier build" },
                { "Build Selected Project and Check Errors", "Builder le projet sélectionné et vérifier les erreurs" },
                { "Check Last Build Warnings", "Vérifier les avertissements du dernier build" },
                { "Fix with CppPilot", "Corriger avec CppPilot" },
                { "Review Current Changes", "Revoir les modifications actuelles" },
                { "Review with CppPilot", "Revoir avec CppPilot" },
                { "Generate commit message", "Générer le message" },
                { "Cancel generation", "Annuler la génération" },
                { "Generate a commit message from staged changes, or current changes if none are staged.", "Générer un message à partir des changements indexés ou, à défaut, des changements courants." },
                { "CppPilot could not find the commit message field.", "CppPilot n'a pas trouvé le champ du message de commit." },
                { "The commit message changed during generation. Your edits were preserved.", "Le message de commit a changé pendant la génération. Vos modifications ont été conservées." },
                { "Current changes review", "Revue des modifications actuelles" },
                { "Reviewing current Git changes...", "Revue des modifications Git actuelles..." },
                { "Codex is reviewing the Git diff.", "Codex analyse les modifications Git." },
                { "Review Branch Changes", "Revoir les modifications de la branche" },
                { "CppPilot: Choose review parent", "CppPilot : choisir le parent de la revue" },
                { "Choose the review parent", "Choisir le parent de la revue" },
                { "Current branch: {0}", "Branche courante : {0}" },
                { "Parent branch or tag", "Branche ou tag parent" },
                { "This choice applies only to this review.", "Ce choix s'applique uniquement à cette revue." },
                { "Review Entire Current File", "Revoir tout le fichier actuel" },
                { "Review Changes in Current File", "Revoir les modifications du fichier actuel" },
                { "Codex Chat...", "Chat Codex..." },
                { "Codex CLI Settings...", "Paramètres du CLI Codex..." },
                { "AI Chat...", "Chat IA..." }, { "AI chat", "Chat IA" },
                { "Open AI Chat", "Ouvrir le chat IA" },
                { "AI CLI Settings", "Paramètres du CLI IA" },
                { "AI CLI Settings...", "Paramètres du CLI IA..." },
                { "CppPilot: Codex CLI Settings", "CppPilot : paramètres du CLI Codex" },
                { "CppPilot: Codex CLI Setup", "CppPilot : configuration du CLI Codex" },
                { "CppPilot: Fix all errors", "CppPilot : corriger toutes les erreurs" },
                { "CppPilot uses this local Codex installation for build checks, reviews, crash analysis, and chat.", "CppPilot utilise cette installation locale de Codex pour les vérifications de build, les revues, l’analyse des crashs et le chat." },
                { "Codex default follows your local configuration. Available models come from your signed-in Codex account; you can also type an exact model ID.", "Codex par défaut suit votre configuration locale. Les modèles disponibles proviennent de votre compte Codex connecté ; vous pouvez aussi saisir un identifiant exact." },
                { "CppPilot could not find a complete Codex CLI installation. Open the official OpenAI installation guide, or select an existing codex.exe.", "CppPilot n’a pas trouvé d’installation complète du CLI Codex. Ouvrez le guide d’installation officiel OpenAI ou sélectionnez un codex.exe existant." },
                { "CppPilot does not download or execute the installer. Installation remains under your control in the browser.", "CppPilot ne télécharge ni n’exécute l’installeur. L’installation reste sous votre contrôle dans le navigateur." },
                { "This can modify multiple files or projects. You can review CppPilot's changes afterward.", "Cette action peut modifier plusieurs fichiers ou projets. Vous pourrez ensuite revoir les modifications de CppPilot." },
                { "CppPilot will fix batches of independent errors, rebuild, and refresh the list for up to eight passes.", "CppPilot corrigera des lots d’erreurs indépendantes, relancera le build et actualisera la liste pendant au maximum huit passes." },
                { "Analysis runs in the Codex read-only sandbox. File modifications require an explicit fix action. Anonymous telemetry is optional and can be reviewed under More actions.", "L’analyse s’exécute dans le bac à sable Codex en lecture seule. Toute modification de fichier exige une action de correction explicite. La télémétrie anonyme est facultative et configurable dans Plus d’actions." },
                { "CppPilot Home", "Accueil CppPilot" }, { "CppPilot Build Check", "Vérification du build CppPilot" },
                { "CppPilot Chat", "Chat CppPilot" }, { "CppPilot Crash Analysis", "Analyse de crash CppPilot" },
                { "CppPilot Review", "Revue CppPilot" },
                { "Interface language", "Langue de l’interface" },
                { "Automatic (Visual Studio)", "Automatique (Visual Studio)" },
                { "Automatic follows Visual Studio. A manual choice takes effect after Visual Studio restarts.", "Le mode automatique suit Visual Studio. Un choix manuel prend effet après le redémarrage de Visual Studio." },
                { "Save settings", "Enregistrer les paramètres" },
                { "Settings saved. Restart Visual Studio to apply an interface language change.", "Paramètres enregistrés. Redémarrez Visual Studio pour appliquer un changement de langue de l’interface." },
                { "Crash analysis", "Analyse de crash" },
                { "Show crash analysis notifications while debugging", "Afficher les notifications d’analyse de crash pendant le débogage" },
                { "CppPilot only analyzes a crash after you choose the notification action.", "CppPilot analyse un crash uniquement lorsque vous choisissez l’action proposée dans la notification." },
                { "Analyze crash", "Analyser le crash" },
                { "CppPilot detected an exception. Analyze the current call stack and local variables?", "CppPilot a détecté une exception. Analyser la pile d’appels et les variables locales actuelles ?" },
                { "CppPilot detected a breakpoint or native debug break. Analyze the current call stack and local variables?", "CppPilot a détecté un point d’arrêt ou une interruption native. Analyser la pile d’appels et les variables locales actuelles ?" },
                { "Don't show again", "Ne plus afficher" }
            });
        }

        private static IReadOnlyDictionary<string, string> CreateGerman()
        {
            return Extend(Dictionary(new[,]
            {
                { "Allow once", "Einmal zulassen" },
                { "Always allow for this project", "Für dieses Projekt immer zulassen" },
                { "Always allow {0} for this project", "{0} für dieses Projekt immer zulassen" },
                { "Always allow {0} for this repository", "{0} für dieses Repository immer zulassen" },
                { "Always allow {0} for this folder", "{0} für diesen Ordner immer zulassen" },
                { "Always allow {0} when working in this repository", "{0} bei der Arbeit in diesem Repository immer zulassen" },
                { "Always allow {0} when working in this folder", "{0} bei der Arbeit in diesem Ordner immer zulassen" },
                { "Remember this exact request in this repository", "Diese exakte Anfrage in diesem Repository speichern" },
                { "Remember this exact request in this working folder", "Diese exakte Anfrage in diesem Arbeitsordner speichern" },
                { "this exact request", "diese exakte Anfrage" },
                { "read-only project inspection", "Projektprüfung mit Lesezugriff" },
                { "file changes", "Dateiänderungen" },
                { "PowerShell commands", "PowerShell-Befehle" },
                { "Bash commands", "Bash-Befehle" },
                { "Always allowed for this project", "Für dieses Projekt immer zugelassen" },
                { "Persistent permissions", "Dauerhafte Berechtigungen" },
                { "Only exact requests are remembered for their project.", "Nur exakte Anfragen werden für ihr Projekt gespeichert." },
                { "Permissions are limited to one executable or exact request and one folder or Git repository.", "Berechtigungen sind auf eine ausführbare Datei oder exakte Anfrage und einen Ordner oder ein Git-Repository begrenzt." },
                { "Permissions are limited to safe tool groups, one executable, or an exact request and one folder or Git repository.", "Berechtigungen sind auf sichere Werkzeuggruppen, eine ausführbare Datei oder eine exakte Anfrage sowie einen Ordner oder ein Git-Repository begrenzt." },
                { "Permissions are limited to a tool group, one executable, or an exact request and one folder or Git repository.", "Berechtigungen sind auf eine Werkzeuggruppe, eine ausführbare Datei oder eine exakte Anfrage sowie einen Ordner oder ein Git-Repository begrenzt." },
                { "Permissions are limited to one tool, a tool group, one executable, or an exact request and one folder or Git repository.", "Berechtigungen sind auf ein Werkzeug, eine Werkzeuggruppe, eine ausführbare Datei oder eine exakte Anfrage sowie einen Ordner oder ein Git-Repository begrenzt." },
                { "Revoke selected", "Auswahl widerrufen" },
                { "Revoke all", "Alle widerrufen" },
                { "Allow until this request ends", "Bis zum Ende dieser Anfrage zulassen" },
                { "Deny", "Ablehnen" },
                { "View details", "Details anzeigen" },
                { "CppPilot permission details", "CppPilot-Berechtigungsdetails" },
                { "Current request", "Aktuelle Anfrage" },
                { "Permission history (memory only)", "Berechtigungsverlauf (nur im Arbeitsspeicher)" },
                { "No permission decision yet.", "Noch keine Berechtigungsentscheidung." },
                { "Provider", "Anbieter" }, { "Action", "Aktion" },
                { "Working directory", "Arbeitsverzeichnis" },
                { "Reason", "Grund" }, { "Exact request", "Exakte Anfrage" },
                { "Allowed once", "Einmal zugelassen" },
                { "Allowed until the request ended", "Bis zum Ende der Anfrage zugelassen" },
                { "Denied", "Abgelehnt" },
                { "{0} requests permission to {1}.", "{0} bittet um die Berechtigung, {1}." },
                { "use PowerShell", "PowerShell zu verwenden" },
                { "use Bash", "Bash zu verwenden" },
                { "run a command", "einen Befehl auszuführen" },
                { "change files", "Dateien zu ändern" },
                { "use additional permissions", "zusätzliche Berechtigungen zu verwenden" },
                { "Home", "Start" }, { "Workspace status", "Arbeitsbereichsstatus" },
                { "Solution", "Projektmappe" }, { "Git branch", "Git-Branch" },
                { "Quick actions", "Schnellaktionen" },
                { "Check the latest build", "Letzten Build prüfen" },
                { "Check last build", "Letzten Build prüfen" },
                { "Review current changes", "Aktuelle Änderungen prüfen" },
                { "Review changes", "Änderungen prüfen" },
                { "Open Codex Chat", "Codex-Chat öffnen" }, { "Open chat", "Chat öffnen" },
                { "Build selected project", "Ausgewähltes Projekt erstellen" },
                { "Review branch", "Branch prüfen" }, { "New chat", "Neuer Chat" },
                { "Delete", "Löschen" }, { "Warning to fix", "Zu behebende Warnung" },
                { "Open location", "Speicherort öffnen" },
                { "Build errors to fix", "Zu behebende Buildfehler" },
                { "Fix all errors", "Alle Fehler beheben" },
                { "Attach files", "Dateien anhängen" },
                { "Drop files anywhere in the chat", "Dateien an einer beliebigen Stelle im Chat ablegen" },
                { "Ask Codex to explore the repository, explain code, or implement a feature. Press Enter to send, or Shift+Enter for a new line. You can drop images, code, text, or log files anywhere in the chat.", "Bitten Sie Codex, das Repository zu untersuchen, Code zu erklären oder eine Funktion zu implementieren. Drücken Sie zum Senden die Eingabetaste oder Umschalt+Eingabetaste für eine neue Zeile. Bilder sowie Code-, Text- und Protokolldateien können Sie an einer beliebigen Stelle im Chat ablegen." },
                { "Clear", "Leeren" },
                { "Send", "Senden" }, { "Cancel", "Abbrechen" },
                { "More actions ▾", "Weitere Aktionen ▾" },
                { "Copy diagnostics", "Diagnosen kopieren" }, { "Copy result", "Ergebnis kopieren" },
                { "Review Codex changes", "Codex-Änderungen prüfen" },
                { "Undo Codex changes", "Codex-Änderungen rückgängig machen" },
                { "Clear local data...", "Lokale Daten löschen..." },
                { "Anonymous telemetry...", "Anonyme Telemetrie..." },
                { "Send feedback", "Feedback senden" }, { "Report issue", "Problem melden" },
                { "Fix review findings", "Review-Ergebnisse beheben" },
                { "Fix crash", "Absturz beheben" }, { "Fix build errors", "Buildfehler beheben" },
                { "Rebuild again", "Erneut erstellen" },
                { "Ready", "Bereit" }, { "Running", "Wird ausgeführt" },
                { "Completed", "Abgeschlossen" }, { "Failed", "Fehlgeschlagen" },
                { "Cancelled", "Abgebrochen" }, { "Duration", "Dauer" },
                { "Model", "Modell" }, { "Codex default", "Codex-Standard" },
                { "Ready to fix", "Bereit zur Korrektur" },
                { "Correction in progress...", "Korrektur läuft..." },
                { "Verifying...", "Überprüfung..." }, { "Resolved", "Behoben" },
                { "Still present", "Weiterhin vorhanden" }, { "New error", "Neuer Fehler" },
                { "Not verified", "Nicht überprüft" }, { "Try another fix", "Andere Korrektur versuchen" },
                { "Project unknown", "Projekt unbekannt" }, { "Project: {0}", "Projekt: {0}" },
                { "Verification: {0}", "Überprüfung: {0}" },
                { "manual rebuild required", "manueller Rebuild erforderlich" },
                { "Build errors found", "Buildfehler gefunden" },
                { "Build succeeded", "Build erfolgreich" },
                { "No build errors found", "Keine Buildfehler gefunden" },
                { "Building the solution...", "Projektmappe wird erstellt..." },
                { "Building the selected project...", "Ausgewähltes Projekt wird erstellt..." },
                { "Reading the latest build output...", "Letzte Buildausgabe wird gelesen..." },
                { "Analyzing build errors with Codex...", "Buildfehler werden mit Codex analysiert..." },
                { "Build warnings found", "Buildwarnungen gefunden" },
                { "Ready to check the build.", "Bereit zur Buildprüfung." },
                { "Codex CLI is required", "Codex CLI ist erforderlich" },
                { "Open install guide", "Installationsanleitung öffnen" },
                { "Select codex.exe", "codex.exe auswählen" },
                { "Save model", "Modell speichern" }, { "Test Codex", "Codex testen" },
                { "Refresh detection", "Erkennung aktualisieren" },
                { "Search again for a compatible local Codex CLI installation", "Erneut nach einer kompatiblen lokalen Codex-CLI-Installation suchen" },
                { "Change...", "Ändern..." },
                { "Close", "Schließen" }, { "Fix all build errors?", "Alle Buildfehler beheben?" }
            }), new[,]
            {
                { "Fix", "Beheben" },
                { "Version unknown", "Version unbekannt" }, { "Version {0}", "Version {0}" },
                { "Projects: {0}", "Projekte: {0}" },
                { "{0} error is available. Choose Fix for one error or Fix all errors.", "{0} Fehler ist verfügbar. Wählen Sie Beheben für einen Fehler oder Alle Fehler beheben." },
                { "{0} errors are available. Choose Fix for one error or Fix all errors.", "{0} Fehler sind verfügbar. Wählen Sie Beheben für einen Fehler oder Alle Fehler beheben." },
                { "CppPilot did not find an error in Visual Studio's Error List.", "CppPilot hat in der Visual Studio-Fehlerliste keinen Fehler gefunden." },
                { "Install Codex with the official OpenAI installer, or select an existing codex.exe.", "Installieren Sie Codex mit dem offiziellen OpenAI-Installer oder wählen Sie eine vorhandene codex.exe aus." },
                { "Build Solution and Check Errors", "Projektmappe erstellen und Fehler prüfen" },
                { "Check Last Build Errors", "Fehler des letzten Builds prüfen" },
                { "Build Selected Project and Check Errors", "Ausgewähltes Projekt erstellen und Fehler prüfen" },
                { "Check Last Build Warnings", "Warnungen des letzten Builds prüfen" },
                { "Fix with CppPilot", "Mit CppPilot beheben" },
                { "Review Current Changes", "Aktuelle Änderungen prüfen" },
                { "Review with CppPilot", "Mit CppPilot prüfen" },
                { "Generate commit message", "Commit-Nachricht erzeugen" },
                { "Cancel generation", "Erstellung abbrechen" },
                { "Generate a commit message from staged changes, or current changes if none are staged.", "Commit-Nachricht aus gestagten Änderungen oder, falls keine vorhanden sind, aus aktuellen Änderungen erzeugen." },
                { "CppPilot could not find the commit message field.", "CppPilot konnte das Feld für die Commit-Nachricht nicht finden." },
                { "The commit message changed during generation. Your edits were preserved.", "Die Commit-Nachricht wurde während der Erstellung geändert. Ihre Änderungen wurden beibehalten." },
                { "Current changes review", "Überprüfung der aktuellen Änderungen" },
                { "Reviewing current Git changes...", "Aktuelle Git-Änderungen werden geprüft..." },
                { "Codex is reviewing the Git diff.", "Codex prüft die Git-Änderungen." },
                { "Review Branch Changes", "Branch-Änderungen prüfen" },
                { "CppPilot: Choose review parent", "CppPilot: Review-Basis auswählen" },
                { "Choose the review parent", "Review-Basis auswählen" },
                { "Current branch: {0}", "Aktueller Branch: {0}" },
                { "Parent branch or tag", "Übergeordneter Branch oder Tag" },
                { "This choice applies only to this review.", "Diese Auswahl gilt nur für diese Review." },
                { "Review Entire Current File", "Gesamte aktuelle Datei prüfen" },
                { "Review Changes in Current File", "Änderungen in aktueller Datei prüfen" },
                { "Codex Chat...", "Codex-Chat..." },
                { "Codex CLI Settings...", "Codex CLI-Einstellungen..." },
                { "AI Chat...", "KI-Chat..." }, { "AI chat", "KI-Chat" },
                { "Open AI Chat", "KI-Chat öffnen" },
                { "AI CLI Settings", "KI-CLI-Einstellungen" },
                { "AI CLI Settings...", "KI-CLI-Einstellungen..." },
                { "CppPilot: Codex CLI Settings", "CppPilot: Codex CLI-Einstellungen" },
                { "CppPilot: Codex CLI Setup", "CppPilot: Codex CLI-Einrichtung" },
                { "CppPilot: Fix all errors", "CppPilot: Alle Fehler beheben" },
                { "Build diagnostics, focused Git reviews, and Codex development assistance from one place.", "Builddiagnosen, gezielte Git-Reviews und Codex-Entwicklungsunterstützung an einem Ort." },
                { "Analyze the existing Visual Studio Build output without starting another build.", "Analysiert die vorhandene Visual Studio-Buildausgabe, ohne einen neuen Build zu starten." },
                { "Review staged, unstaged, and untracked Git changes with repository context.", "Prüft vorgemerkte, nicht vorgemerkte und nicht verfolgte Git-Änderungen mit Repository-Kontext." },
                { "Explore code, ask questions, attach images or text files, or implement a feature in the current repository.", "Code erkunden, Fragen stellen, Bilder oder Textdateien anhängen oder eine Funktion im aktuellen Repository implementieren." },
                { "Choose one error. CppPilot uses the protected Build Fix workflow and rebuilds only its project when possible.", "Wählen Sie einen Fehler. CppPilot nutzt den geschützten Build-Fix-Ablauf und erstellt möglichst nur das zugehörige Projekt neu." },
                { "CppPilot uses this local Codex installation for build checks, reviews, crash analysis, and chat.", "CppPilot verwendet diese lokale Codex-Installation für Buildprüfungen, Reviews, Absturzanalysen und Chats." },
                { "Codex default follows your local configuration. Available models come from your signed-in Codex account; you can also type an exact model ID.", "Codex-Standard folgt Ihrer lokalen Konfiguration. Verfügbare Modelle stammen aus Ihrem angemeldeten Codex-Konto; Sie können auch eine genaue Modell-ID eingeben." },
                { "CppPilot could not find a complete Codex CLI installation. Open the official OpenAI installation guide, or select an existing codex.exe.", "CppPilot konnte keine vollständige Codex CLI-Installation finden. Öffnen Sie die offizielle OpenAI-Installationsanleitung oder wählen Sie eine vorhandene codex.exe aus." },
                { "CppPilot does not download or execute the installer. Installation remains under your control in the browser.", "CppPilot lädt das Installationsprogramm nicht herunter und führt es nicht aus. Die Installation bleibt im Browser unter Ihrer Kontrolle." },
                { "This can modify multiple files or projects. You can review CppPilot's changes afterward.", "Dies kann mehrere Dateien oder Projekte ändern. Anschließend können Sie die Änderungen von CppPilot prüfen." },
                { "CppPilot will fix batches of independent errors, rebuild, and refresh the list for up to eight passes.", "CppPilot behebt Gruppen unabhängiger Fehler, erstellt neu und aktualisiert die Liste in bis zu acht Durchläufen." },
                { "CppPilot Home", "CppPilot-Start" }, { "CppPilot Build Check", "CppPilot-Buildprüfung" },
                { "CppPilot Chat", "CppPilot-Chat" }, { "CppPilot Crash Analysis", "CppPilot-Absturzanalyse" },
                { "CppPilot Review", "CppPilot-Review" },
                { "Interface language", "Sprache der Benutzeroberfläche" },
                { "Automatic (Visual Studio)", "Automatisch (Visual Studio)" },
                { "Automatic follows Visual Studio. A manual choice takes effect after Visual Studio restarts.", "Automatisch folgt Visual Studio. Eine manuelle Auswahl wird nach dem Neustart von Visual Studio wirksam." },
                { "Save settings", "Einstellungen speichern" },
                { "Settings saved. Restart Visual Studio to apply an interface language change.", "Einstellungen gespeichert. Starten Sie Visual Studio neu, um die Sprache zu ändern." },
                { "Crash analysis", "Absturzanalyse" },
                { "Show crash analysis notifications while debugging", "Benachrichtigungen zur Absturzanalyse beim Debuggen anzeigen" },
                { "CppPilot only analyzes a crash after you choose the notification action.", "CppPilot analysiert einen Absturz erst, nachdem Sie die Aktion in der Benachrichtigung ausgewählt haben." },
                { "Analyze crash", "Absturz analysieren" },
                { "CppPilot detected an exception. Analyze the current call stack and local variables?", "CppPilot hat eine Ausnahme erkannt. Aktuellen Aufrufstapel und lokale Variablen analysieren?" },
                { "CppPilot detected a breakpoint or native debug break. Analyze the current call stack and local variables?", "CppPilot hat einen Haltepunkt oder eine native Debugunterbrechung erkannt. Aktuellen Aufrufstapel und lokale Variablen analysieren?" },
                { "Don't show again", "Nicht mehr anzeigen" }
            });
        }

        private static IReadOnlyDictionary<string, string> CreateItalian()
        {
            return Extend(Dictionary(new[,]
            {
                { "Allow once", "Consenti una volta" },
                { "Always allow for this project", "Consenti sempre per questo progetto" },
                { "Always allow {0} for this project", "Consenti sempre {0} per questo progetto" },
                { "Always allow {0} for this repository", "Consenti sempre {0} per questo repository" },
                { "Always allow {0} for this folder", "Consenti sempre {0} per questa cartella" },
                { "Always allow {0} when working in this repository", "Consenti sempre {0} quando si lavora in questo repository" },
                { "Always allow {0} when working in this folder", "Consenti sempre {0} quando si lavora in questa cartella" },
                { "Remember this exact request in this repository", "Memorizza questa richiesta esatta in questo repository" },
                { "Remember this exact request in this working folder", "Memorizza questa richiesta esatta in questa cartella di lavoro" },
                { "this exact request", "questa richiesta esatta" },
                { "read-only project inspection", "l’ispezione del progetto in sola lettura" },
                { "file changes", "le modifiche ai file" },
                { "PowerShell commands", "i comandi PowerShell" },
                { "Bash commands", "i comandi Bash" },
                { "Always allowed for this project", "Sempre consentito per questo progetto" },
                { "Persistent permissions", "Autorizzazioni persistenti" },
                { "Only exact requests are remembered for their project.", "Solo le richieste esatte vengono memorizzate per il relativo progetto." },
                { "Permissions are limited to one executable or exact request and one folder or Git repository.", "Le autorizzazioni sono limitate a un eseguibile o una richiesta esatta e a una cartella o repository Git." },
                { "Permissions are limited to safe tool groups, one executable, or an exact request and one folder or Git repository.", "Le autorizzazioni sono limitate a gruppi di strumenti sicuri, a un eseguibile o a una richiesta esatta e a una cartella o repository Git." },
                { "Permissions are limited to a tool group, one executable, or an exact request and one folder or Git repository.", "Le autorizzazioni sono limitate a un gruppo di strumenti, a un eseguibile o a una richiesta esatta e a una cartella o repository Git." },
                { "Permissions are limited to one tool, a tool group, one executable, or an exact request and one folder or Git repository.", "Le autorizzazioni sono limitate a uno strumento, un gruppo di strumenti, un eseguibile o una richiesta esatta e a una cartella o repository Git." },
                { "Revoke selected", "Revoca selezione" },
                { "Revoke all", "Revoca tutto" },
                { "Allow until this request ends", "Consenti fino al termine della richiesta" },
                { "Deny", "Nega" },
                { "View details", "Visualizza dettagli" },
                { "CppPilot permission details", "Dettagli autorizzazioni CppPilot" },
                { "Current request", "Richiesta corrente" },
                { "Permission history (memory only)", "Cronologia autorizzazioni (solo in memoria)" },
                { "No permission decision yet.", "Nessuna decisione di autorizzazione." },
                { "Provider", "Fornitore" }, { "Action", "Azione" },
                { "Working directory", "Directory di lavoro" },
                { "Reason", "Motivo" }, { "Exact request", "Richiesta esatta" },
                { "Allowed once", "Consentito una volta" },
                { "Allowed until the request ended", "Consentito fino al termine della richiesta" },
                { "Denied", "Negato" },
                { "{0} requests permission to {1}.", "{0} richiede l’autorizzazione per {1}." },
                { "use PowerShell", "usare PowerShell" },
                { "use Bash", "usare Bash" },
                { "run a command", "eseguire un comando" },
                { "change files", "modificare file" },
                { "use additional permissions", "usare autorizzazioni aggiuntive" },
                { "Home", "Home" }, { "Workspace status", "Stato area di lavoro" },
                { "Solution", "Soluzione" }, { "Git branch", "Branch Git" },
                { "Quick actions", "Azioni rapide" },
                { "Check the latest build", "Controlla l’ultima build" },
                { "Check last build", "Controlla ultima build" },
                { "Review current changes", "Rivedi modifiche correnti" },
                { "Review changes", "Rivedi modifiche" },
                { "Open Codex Chat", "Apri chat Codex" }, { "Open chat", "Apri chat" },
                { "Build selected project", "Compila progetto selezionato" },
                { "Review branch", "Rivedi branch" }, { "New chat", "Nuova chat" },
                { "Delete", "Elimina" }, { "Warning to fix", "Avviso da correggere" },
                { "Open location", "Apri percorso" },
                { "Build errors to fix", "Errori di build da correggere" },
                { "Fix all errors", "Correggi tutti gli errori" },
                { "Attach files", "Allega file" },
                { "Drop files anywhere in the chat", "Trascina i file in qualsiasi punto della chat" },
                { "Ask Codex to explore the repository, explain code, or implement a feature. Press Enter to send, or Shift+Enter for a new line. You can drop images, code, text, or log files anywhere in the chat.", "Chiedi a Codex di esplorare il repository, spiegare il codice o implementare una funzionalità. Premi Invio per inviare o Maiusc+Invio per una nuova riga. Puoi trascinare immagini o file di codice, testo e log in qualsiasi punto della chat." },
                { "Clear", "Cancella" },
                { "Send", "Invia" }, { "Cancel", "Annulla" },
                { "More actions ▾", "Altre azioni ▾" },
                { "Copy diagnostics", "Copia diagnostica" }, { "Copy result", "Copia risultato" },
                { "Review Codex changes", "Rivedi modifiche Codex" },
                { "Undo Codex changes", "Annulla modifiche Codex" },
                { "Clear local data...", "Cancella dati locali..." },
                { "Anonymous telemetry...", "Telemetria anonima..." },
                { "Send feedback", "Invia feedback" }, { "Report issue", "Segnala problema" },
                { "Fix review findings", "Correggi risultati revisione" },
                { "Fix crash", "Correggi arresto anomalo" }, { "Fix build errors", "Correggi errori di build" },
                { "Rebuild again", "Ricompila" },
                { "Ready", "Pronto" }, { "Running", "In corso" },
                { "Completed", "Completato" }, { "Failed", "Non riuscito" },
                { "Cancelled", "Annullato" }, { "Duration", "Durata" },
                { "Model", "Modello" }, { "Codex default", "Codex predefinito" },
                { "Ready to fix", "Pronto per la correzione" },
                { "Correction in progress...", "Correzione in corso..." },
                { "Verifying...", "Verifica..." }, { "Resolved", "Risolto" },
                { "Still present", "Ancora presente" }, { "New error", "Nuovo errore" },
                { "Not verified", "Non verificato" }, { "Try another fix", "Prova un’altra correzione" },
                { "Project unknown", "Progetto sconosciuto" }, { "Project: {0}", "Progetto: {0}" },
                { "Verification: {0}", "Verifica: {0}" },
                { "manual rebuild required", "ricompilazione manuale richiesta" },
                { "Build errors found", "Errori di build trovati" },
                { "Build succeeded", "Build riuscita" }, { "No build errors found", "Nessun errore di build" },
                { "Building the solution...", "Compilazione della soluzione..." },
                { "Building the selected project...", "Compilazione del progetto selezionato..." },
                { "Reading the latest build output...", "Lettura dell’ultima uscita di build..." },
                { "Analyzing build errors with Codex...", "Analisi degli errori di build con Codex..." },
                { "Build warnings found", "Avvisi di build trovati" },
                { "Ready to check the build.", "Pronto per controllare la build." },
                { "Codex CLI is required", "Codex CLI è richiesto" },
                { "Open install guide", "Apri guida d’installazione" },
                { "Select codex.exe", "Seleziona codex.exe" },
                { "Save model", "Salva modello" }, { "Test Codex", "Testa Codex" },
                { "Refresh detection", "Aggiorna rilevamento" },
                { "Search again for a compatible local Codex CLI installation", "Cerca di nuovo un'installazione locale compatibile della CLI Codex" },
                { "Change...", "Modifica..." },
                { "Close", "Chiudi" }, { "Fix all build errors?", "Correggere tutti gli errori di build?" }
            }), new[,]
            {
                { "Fix", "Correggi" },
                { "Version unknown", "Versione sconosciuta" }, { "Version {0}", "Versione {0}" },
                { "Projects: {0}", "Progetti: {0}" },
                { "{0} error is available. Choose Fix for one error or Fix all errors.", "È disponibile {0} errore. Scegli Correggi per un errore o Correggi tutti gli errori." },
                { "{0} errors are available. Choose Fix for one error or Fix all errors.", "Sono disponibili {0} errori. Scegli Correggi per un errore o Correggi tutti gli errori." },
                { "CppPilot did not find an error in Visual Studio's Error List.", "CppPilot non ha trovato errori nell'elenco errori di Visual Studio." },
                { "Install Codex with the official OpenAI installer, or select an existing codex.exe.", "Installa Codex con il programma di installazione ufficiale OpenAI oppure seleziona un codex.exe esistente." },
                { "Build Solution and Check Errors", "Compila soluzione e controlla errori" },
                { "Check Last Build Errors", "Controlla errori dell'ultima build" },
                { "Build Selected Project and Check Errors", "Compila progetto selezionato e controlla errori" },
                { "Check Last Build Warnings", "Controlla avvisi dell'ultima build" },
                { "Fix with CppPilot", "Correggi con CppPilot" },
                { "Review Current Changes", "Rivedi modifiche correnti" },
                { "Review with CppPilot", "Rivedi con CppPilot" },
                { "Generate commit message", "Genera messaggio commit" },
                { "Cancel generation", "Annulla generazione" },
                { "Generate a commit message from staged changes, or current changes if none are staged.", "Genera un messaggio dalle modifiche in staging o, se assenti, dalle modifiche correnti." },
                { "CppPilot could not find the commit message field.", "CppPilot non ha trovato il campo del messaggio di commit." },
                { "The commit message changed during generation. Your edits were preserved.", "Il messaggio di commit è cambiato durante la generazione. Le tue modifiche sono state conservate." },
                { "Current changes review", "Revisione delle modifiche correnti" },
                { "Reviewing current Git changes...", "Revisione delle modifiche Git correnti..." },
                { "Codex is reviewing the Git diff.", "Codex sta esaminando le modifiche Git." },
                { "Review Branch Changes", "Rivedi modifiche del branch" },
                { "CppPilot: Choose review parent", "CppPilot: scegli la base della revisione" },
                { "Choose the review parent", "Scegli la base della revisione" },
                { "Current branch: {0}", "Branch corrente: {0}" },
                { "Parent branch or tag", "Branch o tag di base" },
                { "This choice applies only to this review.", "Questa scelta vale solo per questa revisione." },
                { "Review Entire Current File", "Rivedi intero file corrente" },
                { "Review Changes in Current File", "Rivedi modifiche nel file corrente" },
                { "Codex Chat...", "Chat Codex..." },
                { "Codex CLI Settings...", "Impostazioni CLI Codex..." },
                { "AI Chat...", "Chat IA..." }, { "AI chat", "Chat IA" },
                { "Open AI Chat", "Apri chat IA" },
                { "AI CLI Settings", "Impostazioni CLI IA" },
                { "AI CLI Settings...", "Impostazioni CLI IA..." },
                { "CppPilot: Codex CLI Settings", "CppPilot: impostazioni CLI Codex" },
                { "CppPilot: Codex CLI Setup", "CppPilot: configurazione CLI Codex" },
                { "CppPilot: Fix all errors", "CppPilot: correggi tutti gli errori" },
                { "Build diagnostics, focused Git reviews, and Codex development assistance from one place.", "Diagnostica di build, revisioni Git mirate e assistenza allo sviluppo Codex in un unico posto." },
                { "Analyze the existing Visual Studio Build output without starting another build.", "Analizza l'output di build esistente di Visual Studio senza avviare un'altra build." },
                { "Review staged, unstaged, and untracked Git changes with repository context.", "Rivedi le modifiche Git preparate, non preparate e non tracciate con il contesto del repository." },
                { "Explore code, ask questions, attach images or text files, or implement a feature in the current repository.", "Esplora il codice, fai domande, allega immagini o file di testo oppure implementa una funzionalità nel repository corrente." },
                { "Choose one error. CppPilot uses the protected Build Fix workflow and rebuilds only its project when possible.", "Scegli un errore. CppPilot usa il flusso Build Fix protetto e ricompila solo il relativo progetto quando possibile." },
                { "CppPilot uses this local Codex installation for build checks, reviews, crash analysis, and chat.", "CppPilot usa questa installazione locale di Codex per controlli di build, revisioni, analisi degli arresti anomali e chat." },
                { "Codex default follows your local configuration. Available models come from your signed-in Codex account; you can also type an exact model ID.", "Codex predefinito segue la configurazione locale. I modelli disponibili provengono dall'account Codex connesso; puoi anche inserire un ID modello esatto." },
                { "CppPilot could not find a complete Codex CLI installation. Open the official OpenAI installation guide, or select an existing codex.exe.", "CppPilot non ha trovato un'installazione completa di Codex CLI. Apri la guida ufficiale di OpenAI o seleziona un codex.exe esistente." },
                { "CppPilot does not download or execute the installer. Installation remains under your control in the browser.", "CppPilot non scarica né esegue il programma di installazione. L'installazione resta sotto il tuo controllo nel browser." },
                { "This can modify multiple files or projects. You can review CppPilot's changes afterward.", "Questa azione può modificare più file o progetti. In seguito potrai rivedere le modifiche di CppPilot." },
                { "CppPilot will fix batches of independent errors, rebuild, and refresh the list for up to eight passes.", "CppPilot correggerà gruppi di errori indipendenti, ricompilerà e aggiornerà l'elenco per un massimo di otto passaggi." },
                { "CppPilot Home", "Home CppPilot" }, { "CppPilot Build Check", "Controllo build CppPilot" },
                { "CppPilot Chat", "Chat CppPilot" }, { "CppPilot Crash Analysis", "Analisi arresto anomalo CppPilot" },
                { "CppPilot Review", "Revisione CppPilot" },
                { "Interface language", "Lingua dell’interfaccia" },
                { "Automatic (Visual Studio)", "Automatica (Visual Studio)" },
                { "Automatic follows Visual Studio. A manual choice takes effect after Visual Studio restarts.", "La modalità automatica segue Visual Studio. Una scelta manuale viene applicata dopo il riavvio di Visual Studio." },
                { "Save settings", "Salva impostazioni" },
                { "Settings saved. Restart Visual Studio to apply an interface language change.", "Impostazioni salvate. Riavvia Visual Studio per applicare la modifica della lingua." },
                { "Crash analysis", "Analisi degli arresti anomali" },
                { "Show crash analysis notifications while debugging", "Mostra le notifiche di analisi degli arresti anomali durante il debug" },
                { "CppPilot only analyzes a crash after you choose the notification action.", "CppPilot analizza un arresto anomalo solo dopo aver scelto l’azione nella notifica." },
                { "Analyze crash", "Analizza arresto anomalo" },
                { "CppPilot detected an exception. Analyze the current call stack and local variables?", "CppPilot ha rilevato un’eccezione. Analizzare lo stack di chiamate e le variabili locali correnti?" },
                { "CppPilot detected a breakpoint or native debug break. Analyze the current call stack and local variables?", "CppPilot ha rilevato un punto di interruzione o un’interruzione di debug nativa. Analizzare lo stack di chiamate e le variabili locali correnti?" },
                { "Don't show again", "Non mostrare più" }
            });
        }

        private static IReadOnlyDictionary<string, string> CreateSpanish()
        {
            return Extend(Dictionary(new[,]
            {
                { "Allow once", "Permitir una vez" },
                { "Always allow for this project", "Permitir siempre para este proyecto" },
                { "Always allow {0} for this project", "Permitir siempre {0} para este proyecto" },
                { "Always allow {0} for this repository", "Permitir siempre {0} para este repositorio" },
                { "Always allow {0} for this folder", "Permitir siempre {0} para esta carpeta" },
                { "Always allow {0} when working in this repository", "Permitir siempre {0} al trabajar en este repositorio" },
                { "Always allow {0} when working in this folder", "Permitir siempre {0} al trabajar en esta carpeta" },
                { "Remember this exact request in this repository", "Recordar esta solicitud exacta en este repositorio" },
                { "Remember this exact request in this working folder", "Recordar esta solicitud exacta en esta carpeta de trabajo" },
                { "this exact request", "esta solicitud exacta" },
                { "read-only project inspection", "la inspección del proyecto de solo lectura" },
                { "file changes", "los cambios de archivos" },
                { "PowerShell commands", "los comandos de PowerShell" },
                { "Bash commands", "los comandos de Bash" },
                { "Always allowed for this project", "Permitido siempre para este proyecto" },
                { "Persistent permissions", "Permisos persistentes" },
                { "Only exact requests are remembered for their project.", "Solo se recuerdan las solicitudes exactas para su proyecto." },
                { "Permissions are limited to one executable or exact request and one folder or Git repository.", "Los permisos se limitan a un ejecutable o solicitud exacta y a una carpeta o repositorio Git." },
                { "Permissions are limited to safe tool groups, one executable, or an exact request and one folder or Git repository.", "Los permisos se limitan a grupos de herramientas seguros, un ejecutable o una solicitud exacta y una carpeta o repositorio Git." },
                { "Permissions are limited to a tool group, one executable, or an exact request and one folder or Git repository.", "Los permisos se limitan a un grupo de herramientas, un ejecutable o una solicitud exacta y una carpeta o repositorio Git." },
                { "Permissions are limited to one tool, a tool group, one executable, or an exact request and one folder or Git repository.", "Los permisos se limitan a una herramienta, un grupo de herramientas, un ejecutable o una solicitud exacta y una carpeta o repositorio Git." },
                { "Revoke selected", "Revocar selección" },
                { "Revoke all", "Revocar todo" },
                { "Allow until this request ends", "Permitir hasta que termine esta solicitud" },
                { "Deny", "Denegar" },
                { "View details", "Ver detalles" },
                { "CppPilot permission details", "Detalles de permisos de CppPilot" },
                { "Current request", "Solicitud actual" },
                { "Permission history (memory only)", "Historial de permisos (solo en memoria)" },
                { "No permission decision yet.", "Aún no hay una decisión de permiso." },
                { "Provider", "Proveedor" }, { "Action", "Acción" },
                { "Working directory", "Directorio de trabajo" },
                { "Reason", "Motivo" }, { "Exact request", "Solicitud exacta" },
                { "Allowed once", "Permitido una vez" },
                { "Allowed until the request ended", "Permitido hasta el final de la solicitud" },
                { "Denied", "Denegado" },
                { "{0} requests permission to {1}.", "{0} solicita permiso para {1}." },
                { "use PowerShell", "usar PowerShell" },
                { "use Bash", "usar Bash" },
                { "run a command", "ejecutar un comando" },
                { "change files", "modificar archivos" },
                { "use additional permissions", "usar permisos adicionales" },
                { "Home", "Inicio" }, { "Workspace status", "Estado del espacio de trabajo" },
                { "Solution", "Solución" }, { "Git branch", "Rama Git" },
                { "Quick actions", "Acciones rápidas" },
                { "Check the latest build", "Comprobar la última compilación" },
                { "Check last build", "Comprobar última compilación" },
                { "Review current changes", "Revisar cambios actuales" },
                { "Review changes", "Revisar cambios" },
                { "Open Codex Chat", "Abrir chat de Codex" }, { "Open chat", "Abrir chat" },
                { "Build selected project", "Compilar proyecto seleccionado" },
                { "Review branch", "Revisar rama" }, { "New chat", "Nuevo chat" },
                { "Delete", "Eliminar" }, { "Warning to fix", "Advertencia para corregir" },
                { "Open location", "Abrir ubicación" },
                { "Build errors to fix", "Errores de compilación para corregir" },
                { "Fix all errors", "Corregir todos los errores" },
                { "Attach files", "Adjuntar archivos" },
                { "Drop files anywhere in the chat", "Arrastra archivos a cualquier parte del chat" },
                { "Ask Codex to explore the repository, explain code, or implement a feature. Press Enter to send, or Shift+Enter for a new line. You can drop images, code, text, or log files anywhere in the chat.", "Pide a Codex que explore el repositorio, explique código o implemente una función. Pulsa Entrar para enviar o Mayús+Entrar para una nueva línea. Puedes arrastrar imágenes o archivos de código, texto y registros a cualquier parte del chat." },
                { "Clear", "Limpiar" },
                { "Send", "Enviar" }, { "Cancel", "Cancelar" },
                { "More actions ▾", "Más acciones ▾" },
                { "Copy diagnostics", "Copiar diagnósticos" }, { "Copy result", "Copiar resultado" },
                { "Review Codex changes", "Revisar cambios de Codex" },
                { "Undo Codex changes", "Deshacer cambios de Codex" },
                { "Clear local data...", "Borrar datos locales..." },
                { "Anonymous telemetry...", "Telemetría anónima..." },
                { "Send feedback", "Enviar comentarios" }, { "Report issue", "Informar de un problema" },
                { "Fix review findings", "Corregir resultados de revisión" },
                { "Fix crash", "Corregir bloqueo" }, { "Fix build errors", "Corregir errores de compilación" },
                { "Rebuild again", "Volver a compilar" },
                { "Ready", "Listo" }, { "Running", "En curso" },
                { "Completed", "Completado" }, { "Failed", "Error" },
                { "Cancelled", "Cancelado" }, { "Duration", "Duración" },
                { "Model", "Modelo" }, { "Codex default", "Codex predeterminado" },
                { "Ready to fix", "Listo para corregir" },
                { "Correction in progress...", "Corrección en curso..." },
                { "Verifying...", "Verificando..." }, { "Resolved", "Resuelto" },
                { "Still present", "Aún presente" }, { "New error", "Nuevo error" },
                { "Not verified", "Sin verificar" }, { "Try another fix", "Probar otra corrección" },
                { "Project unknown", "Proyecto desconocido" }, { "Project: {0}", "Proyecto: {0}" },
                { "Verification: {0}", "Verificación: {0}" },
                { "manual rebuild required", "se requiere recompilación manual" },
                { "Build errors found", "Errores de compilación encontrados" },
                { "Build succeeded", "Compilación correcta" },
                { "No build errors found", "No se encontraron errores de compilación" },
                { "Building the solution...", "Compilando la solución..." },
                { "Building the selected project...", "Compilando el proyecto seleccionado..." },
                { "Reading the latest build output...", "Leyendo la última salida de compilación..." },
                { "Analyzing build errors with Codex...", "Analizando errores de compilación con Codex..." },
                { "Build warnings found", "Advertencias de compilación encontradas" },
                { "Ready to check the build.", "Listo para comprobar la compilación." },
                { "Codex CLI is required", "Se requiere Codex CLI" },
                { "Open install guide", "Abrir guía de instalación" },
                { "Select codex.exe", "Seleccionar codex.exe" },
                { "Save model", "Guardar modelo" }, { "Test Codex", "Probar Codex" },
                { "Refresh detection", "Actualizar detección" },
                { "Search again for a compatible local Codex CLI installation", "Volver a buscar una instalación local compatible de la CLI de Codex" },
                { "Change...", "Cambiar..." },
                { "Close", "Cerrar" }, { "Fix all build errors?", "¿Corregir todos los errores de compilación?" }
            }), new[,]
            {
                { "Fix", "Corregir" },
                { "Version unknown", "Versión desconocida" }, { "Version {0}", "Versión {0}" },
                { "Projects: {0}", "Proyectos: {0}" },
                { "{0} error is available. Choose Fix for one error or Fix all errors.", "Hay {0} error disponible. Elige Corregir para un error o Corregir todos los errores." },
                { "{0} errors are available. Choose Fix for one error or Fix all errors.", "Hay {0} errores disponibles. Elige Corregir para un error o Corregir todos los errores." },
                { "CppPilot did not find an error in Visual Studio's Error List.", "CppPilot no encontró errores en la lista de errores de Visual Studio." },
                { "Install Codex with the official OpenAI installer, or select an existing codex.exe.", "Instala Codex con el instalador oficial de OpenAI o selecciona un codex.exe existente." },
                { "Build Solution and Check Errors", "Compilar solución y comprobar errores" },
                { "Check Last Build Errors", "Comprobar errores de la última compilación" },
                { "Build Selected Project and Check Errors", "Compilar proyecto seleccionado y comprobar errores" },
                { "Check Last Build Warnings", "Comprobar advertencias de la última compilación" },
                { "Fix with CppPilot", "Corregir con CppPilot" },
                { "Review Current Changes", "Revisar cambios actuales" },
                { "Review with CppPilot", "Revisar con CppPilot" },
                { "Generate commit message", "Generar mensaje de commit" },
                { "Cancel generation", "Cancelar generación" },
                { "Generate a commit message from staged changes, or current changes if none are staged.", "Genera un mensaje a partir de los cambios preparados o, si no los hay, de los cambios actuales." },
                { "CppPilot could not find the commit message field.", "CppPilot no encontró el campo del mensaje de commit." },
                { "The commit message changed during generation. Your edits were preserved.", "El mensaje de commit cambió durante la generación. Se conservaron tus cambios." },
                { "Current changes review", "Revisión de los cambios actuales" },
                { "Reviewing current Git changes...", "Revisando los cambios actuales de Git..." },
                { "Codex is reviewing the Git diff.", "Codex está revisando los cambios de Git." },
                { "Review Branch Changes", "Revisar cambios de la rama" },
                { "CppPilot: Choose review parent", "CppPilot: elegir base de revisión" },
                { "Choose the review parent", "Elegir base de revisión" },
                { "Current branch: {0}", "Rama actual: {0}" },
                { "Parent branch or tag", "Rama o etiqueta base" },
                { "This choice applies only to this review.", "Esta elección solo se aplica a esta revisión." },
                { "Review Entire Current File", "Revisar todo el archivo actual" },
                { "Review Changes in Current File", "Revisar cambios del archivo actual" },
                { "Codex Chat...", "Chat de Codex..." },
                { "Codex CLI Settings...", "Configuración de CLI de Codex..." },
                { "AI Chat...", "Chat de IA..." }, { "AI chat", "Chat de IA" },
                { "Open AI Chat", "Abrir chat de IA" },
                { "AI CLI Settings", "Configuración de CLI de IA" },
                { "AI CLI Settings...", "Configuración de CLI de IA..." },
                { "CppPilot: Codex CLI Settings", "CppPilot: configuración de CLI de Codex" },
                { "CppPilot: Codex CLI Setup", "CppPilot: configuración de CLI de Codex" },
                { "CppPilot: Fix all errors", "CppPilot: corregir todos los errores" },
                { "Build diagnostics, focused Git reviews, and Codex development assistance from one place.", "Diagnósticos de compilación, revisiones Git específicas y asistencia de desarrollo de Codex en un solo lugar." },
                { "Analyze the existing Visual Studio Build output without starting another build.", "Analiza la salida de compilación existente de Visual Studio sin iniciar otra compilación." },
                { "Review staged, unstaged, and untracked Git changes with repository context.", "Revisa los cambios Git preparados, no preparados y sin seguimiento con el contexto del repositorio." },
                { "Explore code, ask questions, attach images or text files, or implement a feature in the current repository.", "Explora código, haz preguntas, adjunta imágenes o archivos de texto, o implementa una función en el repositorio actual." },
                { "Choose one error. CppPilot uses the protected Build Fix workflow and rebuilds only its project when possible.", "Elige un error. CppPilot usa el flujo Build Fix protegido y recompila solo su proyecto cuando es posible." },
                { "CppPilot uses this local Codex installation for build checks, reviews, crash analysis, and chat.", "CppPilot usa esta instalación local de Codex para comprobaciones de compilación, revisiones, análisis de bloqueos y chat." },
                { "Codex default follows your local configuration. Available models come from your signed-in Codex account; you can also type an exact model ID.", "Codex predeterminado sigue tu configuración local. Los modelos disponibles proceden de tu cuenta de Codex conectada; también puedes escribir un ID de modelo exacto." },
                { "CppPilot could not find a complete Codex CLI installation. Open the official OpenAI installation guide, or select an existing codex.exe.", "CppPilot no encontró una instalación completa de Codex CLI. Abre la guía oficial de OpenAI o selecciona un codex.exe existente." },
                { "CppPilot does not download or execute the installer. Installation remains under your control in the browser.", "CppPilot no descarga ni ejecuta el instalador. La instalación permanece bajo tu control en el navegador." },
                { "This can modify multiple files or projects. You can review CppPilot's changes afterward.", "Esto puede modificar varios archivos o proyectos. Después podrás revisar los cambios de CppPilot." },
                { "CppPilot will fix batches of independent errors, rebuild, and refresh the list for up to eight passes.", "CppPilot corregirá grupos de errores independientes, recompilará y actualizará la lista durante un máximo de ocho pasadas." },
                { "CppPilot Home", "Inicio de CppPilot" }, { "CppPilot Build Check", "Comprobación de compilación de CppPilot" },
                { "CppPilot Chat", "Chat de CppPilot" }, { "CppPilot Crash Analysis", "Análisis de bloqueos de CppPilot" },
                { "CppPilot Review", "Revisión de CppPilot" },
                { "Interface language", "Idioma de la interfaz" },
                { "Automatic (Visual Studio)", "Automático (Visual Studio)" },
                { "Automatic follows Visual Studio. A manual choice takes effect after Visual Studio restarts.", "El modo automático sigue a Visual Studio. Una elección manual se aplica después de reiniciar Visual Studio." },
                { "Save settings", "Guardar configuración" },
                { "Settings saved. Restart Visual Studio to apply an interface language change.", "Configuración guardada. Reinicia Visual Studio para aplicar el cambio de idioma." },
                { "Crash analysis", "Análisis de bloqueos" },
                { "Show crash analysis notifications while debugging", "Mostrar notificaciones de análisis de bloqueos durante la depuración" },
                { "CppPilot only analyzes a crash after you choose the notification action.", "CppPilot solo analiza un bloqueo después de elegir la acción de la notificación." },
                { "Analyze crash", "Analizar bloqueo" },
                { "CppPilot detected an exception. Analyze the current call stack and local variables?", "CppPilot detectó una excepción. ¿Analizar la pila de llamadas y las variables locales actuales?" },
                { "CppPilot detected a breakpoint or native debug break. Analyze the current call stack and local variables?", "CppPilot detectó un punto de interrupción o una interrupción nativa. ¿Analizar la pila de llamadas y las variables locales actuales?" },
                { "Don't show again", "No volver a mostrar" }
            });
        }

        private static IReadOnlyDictionary<string, string> Dictionary(string[,] values)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < values.GetLength(0); index++)
            {
                result[values[index, 0]] = values[index, 1];
            }

            return result;
        }

        private static IReadOnlyDictionary<string, string> Extend(
            IReadOnlyDictionary<string, string> source,
            string[,] values)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in source)
            {
                result[pair.Key] = pair.Value;
            }
            for (var index = 0; index < values.GetLength(0); index++)
            {
                result[values[index, 0]] = values[index, 1];
            }

            return result;
        }
    }
}
