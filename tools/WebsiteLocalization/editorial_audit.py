"""Reviewed editorial corrections, applied after draft generation and glossary updates."""
from pathlib import Path
import json
import re

root = Path(__file__).resolve().parents[2] / "server" / "CppPilot.Cloud"

# Exact source keys keep corrections reviewable and prevent replacements in executable code.
corrections = {
    "Understand build errors, inspect project settings, and investigate native crashes. Find a diagnostic or follow a practical guide, with focused examples and official references.": {
        "de": "Verstehen Sie Build-Fehler, prüfen Sie Projekteinstellungen und untersuchen Sie Abstürze nativer Programme. Suchen Sie nach einer Fehlermeldung oder folgen Sie einer Praxisanleitung mit gezielten Beispielen und offiziellen Referenzen.",
        "it": "Comprendi gli errori di compilazione, controlla le impostazioni del progetto e analizza gli arresti anomali dei programmi nativi. Cerca un messaggio diagnostico o segui una guida pratica, con esempi mirati e riferimenti ufficiali.",
        "es": "Comprenda los errores de compilación, revise la configuración del proyecto y analice los fallos de programas nativos. Busque un mensaje de diagnóstico o siga una guía práctica, con ejemplos concretos y referencias oficiales."},
    "Browse {0} diagnostic guides and practical C++ workflows, with worked examples and official references.": {
        "it": "Consulta {0} guide diagnostiche e percorsi pratici in C++, con esempi spiegati e riferimenti ufficiali."},
    "Your Codex account": {"es": "Su cuenta de Codex"},
    "Your Claude account": {"es": "Su cuenta de Claude"},
    "You only need one of these options. A CppPilot Cloud account is optional if you already use Codex or Claude.": {
        "es": "Solo necesita una de estas opciones. Si ya utiliza Codex o Claude, la cuenta de CppPilot Cloud es opcional."},
    "CppPilot runs the Codex CLI installed on your computer, using your existing sign-in and provider plan. Select Codex in {0}AI CLI Settings{1}.": {
        "de": "CppPilot verwendet die auf Ihrem Computer installierte Codex-CLI mit Ihrer bestehenden Anmeldung und Ihrem Tarif beim Anbieter. Wählen Sie Codex unter {0}AI CLI Settings{1} aus.",
        "it": "CppPilot usa la CLI di Codex installata sul tuo computer, con la tua autenticazione e il piano del tuo fornitore. Seleziona Codex in {0}AI CLI Settings{1}.",
        "es": "CppPilot utiliza la CLI de Codex instalada en su equipo, con su sesión y el plan de su proveedor. Seleccione Codex en {0}AI CLI Settings{1}."},
    "CppPilot runs the Claude Code CLI installed on your computer, using your existing sign-in and provider plan. Select Claude in {0}AI CLI Settings{1}.": {
        "de": "CppPilot verwendet die auf Ihrem Computer installierte Claude Code-CLI mit Ihrer bestehenden Anmeldung und Ihrem Tarif beim Anbieter. Wählen Sie Claude unter {0}AI CLI Settings{1} aus.",
        "it": "CppPilot usa la CLI di Claude Code installata sul tuo computer, con la tua autenticazione e il piano del tuo fornitore. Seleziona Claude in {0}AI CLI Settings{1}.",
        "es": "CppPilot utiliza la CLI de Claude Code instalada en su equipo, con su sesión y el plan de su proveedor. Seleccione Claude en {0}AI CLI Settings{1}."},
    "Neither? CppPilot Cloud": {"es": "¿No tiene ninguna de las dos? CppPilot Cloud"},
    "Open any compiler, linker, or MSBuild error, such as {0}, {1}, {2}, or {3}, from the Error List or the Build output. CppPilot asks the selected AI to explain the likely cause. Choose a fix for one error or a batch of errors; CppPilot rebuilds the relevant project to check which diagnostics remain.": {
        "es": "Abra un error del compilador, del enlazador o de MSBuild, como {0}, {1}, {2} o {3}, desde la lista de errores o la salida de compilación. CppPilot pide a la IA seleccionada que explique la causa probable. Solicite una corrección para un error o un grupo de errores; CppPilot recompila el proyecto afectado para comprobar qué diagnósticos persisten."},
    "CppPilot in Visual Studio listing two {0} build errors, each with Fix and Open location, and the AI's explanation of their cause": {
        "de": "CppPilot in Visual Studio mit zwei Build-Fehlern {0}, den Aktionen Fix und Open location sowie der Erklärung ihrer Ursache durch die KI",
        "it": "CppPilot in Visual Studio con due errori di compilazione {0}, le azioni Fix e Open location e la spiegazione della causa fornita dall’IA",
        "es": "CppPilot en Visual Studio con dos errores de compilación {0}, las acciones Fix y Open location y la explicación de su causa por la IA"},
    "Review your changes before you commit": {
        "de": "Änderungen vor dem Commit prüfen", "it": "Rivedi le modifiche prima di creare un commit", "es": "Revise los cambios antes de crear un commit"},
    "Start {0}Review with CppPilot{1} from the Git Changes window. Each finding comes with a priority, a clickable file and line, and an explanation; {2}Fix review findings{3} sends the ones you keep back to the AI for a focused correction. Review the current file, its changes, or a whole branch against its parent.": {
        "de": "Starten Sie {0}Review with CppPilot{1} im Fenster Git Changes. Jeder Befund enthält eine Priorität, einen anklickbaren Datei- und Zeilenverweis und eine Erklärung. {2}Fix review findings{3} sendet die ausgewählten Befunde zur gezielten Korrektur an die KI. Prüfen Sie die aktuelle Datei, ihre Änderungen oder einen ganzen Branch im Vergleich zu seinem Ausgangsbranch.",
        "it": "Avvia {0}Review with CppPilot{1} dalla finestra Git Changes. Ogni segnalazione include una priorità, un collegamento al file e alla riga e una spiegazione. {2}Fix review findings{3} invia all’IA solo le segnalazioni selezionate per una correzione mirata. Puoi esaminare il file corrente, le sue modifiche o un intero branch rispetto al branch di origine.",
        "es": "Inicie {0}Review with CppPilot{1} desde la ventana Git Changes. Cada observación incluye una prioridad, un enlace al archivo y a la línea y una explicación. {2}Fix review findings{3} envía a la IA solo las observaciones seleccionadas para una corrección concreta. Puede revisar el archivo actual, sus cambios o una rama completa respecto a su rama de origen."},
    "{0}More about reviews{1}": {"de": "{0}Mehr zu Code-Reviews{1}", "it": "{0}Come funziona la revisione del codice{1}", "es": "{0}Más sobre la revisión de código{1}"},
    "When the debugger breaks on an exception, an assertion, or a debug break, CppPilot reads the call stack, arguments, and local variables and explains the likely root cause. Choose {0}Analyze Crash Dump...{1} to do the same on a {2} file with its symbols.": {
        "de": "Wenn der Debugger bei einer Ausnahme, einer Assertion oder einem Debug-Break anhält, liest CppPilot den Aufrufstapel, die Argumente und die lokalen Variablen und erklärt die wahrscheinliche Ursache. Wählen Sie {0}Analyze Crash Dump...{1}, um eine {2}-Datei mit den passenden Symbolen auf dieselbe Weise zu untersuchen.",
        "es": "Cuando el depurador se detiene por una excepción, una aserción o una interrupción de depuración, CppPilot lee la pila de llamadas, los argumentos y las variables locales y explica la causa probable. Seleccione {0}Analyze Crash Dump...{1} para analizar del mismo modo un archivo {2} con sus símbolos."},
    "With your own account, the Codex or Claude model you choose in CppPilot. With CppPilot Cloud, an OpenAI model configured by the service: the free plan uses light reasoning, and Pro uses a higher reasoning effort.": {
        "de": "Mit Ihrem eigenen Konto antwortet das Codex- oder Claude-Modell, das Sie in CppPilot auswählen. CppPilot Cloud verwendet ein vom Dienst festgelegtes OpenAI-Modell: mit geringem Denkaufwand im Tarif Kostenlos und höherem Denkaufwand im Tarif Pro."},
    "The extension is free. With your own Codex or Claude account, no CppPilot subscription is required; your provider's terms and usage limits apply. If you have neither account, CppPilot Cloud offers Free and Pro plans with different AI allowances. See the {0}plans{1}.": {
        "de": "Die Erweiterung ist kostenlos. Mit Ihrem eigenen Codex- oder Claude-Konto benötigen Sie kein CppPilot-Abonnement; es gelten die Bedingungen und Nutzungslimits Ihres Anbieters. Wenn Sie keines dieser Konten haben, bietet CppPilot Cloud die Tarife Kostenlos und Pro mit unterschiedlichen KI-Kontingenten. Weitere Informationen finden Sie bei den {0}Tarifen{1}.",
        "it": "L’estensione è gratuita. Con il tuo account Codex o Claude non serve un abbonamento CppPilot; valgono le condizioni e i limiti di utilizzo del tuo fornitore. Se non hai nessuno dei due account, CppPilot Cloud offre i piani Gratuito e Pro con quote di IA diverse. Consulta i {0}piani{1}.",
        "es": "La extensión es gratuita. Con su propia cuenta de Codex o Claude no necesita una suscripción a CppPilot; se aplican las condiciones y los límites de uso de su proveedor. Si no tiene ninguna de esas cuentas, CppPilot Cloud ofrece los planes Gratis y Pro con distintas cuotas de IA. Consulte los {0}planes{1}."},
    "Slow build": {"it": "Compilazione lenta", "es": "Compilación lenta"},
    "Set up the extension →": {"it": "Configura l’estensione →"},
    "Account": {"it": "Account"},
    "Explanations, reviews, and analyses start read-only. When you request a fix, the AI can ask to change files or run commands. CppPilot shows the request inside Visual Studio with its reason, affected paths, and working directory.": {
        "fr": "Les explications, revues et analyses commencent en lecture seule. Après une demande de correction, l’IA peut demander à modifier des fichiers ou lancer des commandes. CppPilot affiche la demande dans Visual Studio, avec son motif, les chemins concernés et le répertoire de travail."},
    "The AI chat is not included in these plans; it remains available with your own Codex or Claude account.": {
        "de": "Der KI-Chat ist in diesen Tarifen nicht enthalten. Er bleibt mit Ihrem eigenen Codex- oder Claude-Konto verfügbar.",
        "it": "La chat IA non è inclusa in questi piani; resta disponibile con il tuo account Codex o Claude.",
        "es": "El chat de IA no está incluido en estos planes; sigue disponible con su propia cuenta de Codex o Claude."},
    "A larger monthly AI allowance, with a rolling seven-day limit": {
        "de": "Ein größeres monatliches KI-Kontingent mit zusätzlichem Limit in einem gleitenden Sieben-Tage-Zeitraum",
        "es": "Una cuota mensual de IA mayor, con un límite adicional en una ventana móvil de siete días"},
    "CppPilot Cloud": {"de": "CppPilot Cloud", "it": "CppPilot Cloud", "es": "CppPilot Cloud"},
    "Pro": {"de": "Pro", "it": "Pro", "es": "Pro"},
    "Connect CppPilot Cloud": {"de": "Mit CppPilot Cloud verbinden", "it": "Collega CppPilot Cloud", "es": "Conectar CppPilot Cloud"},
    "{0}Find a missing header{1}": {"de": "{0}Fehlenden Header finden{1}"},
    "Move its definition to the header: it must be visible wherever it is used.": {
        "de": "Verschieben Sie die Definition in den Header: Sie muss an jeder Verwendungsstelle sichtbar sein."},
    "Compare the call with the declaration the message shows; another overload may be the one you meant.": {
        "de": "Vergleichen Sie den Aufruf mit der im Fehler genannten Deklaration. Möglicherweise ist eine andere Überladung gemeint."},
    "CppPilot rebuilds the relevant C++ project when Visual Studio can identify its build scope. Check whether the diagnostic is resolved or still present; build manually if no automatic verification was possible.": {
        "it": "CppPilot ricompila il progetto C++ interessato quando Visual Studio riesce a individuare cosa compilare. Verifica se il messaggio diagnostico è scomparso o persiste; se la verifica automatica non è disponibile, compila manualmente."},
    "The program or another process still holds it: close it and build again.": {
        "it": "Il programma o un altro processo mantiene il file aperto: chiudi il processo e ricompila."},
    "The /Yc source creates a .pch file. Sources using /Yu reuse that file within the matching build configuration.": {
        "it": "Il file sorgente compilato con /Yc crea un file .pch. I sorgenti compilati con /Yu lo riutilizzano nella stessa configurazione di compilazione."},
    "Our order process is conducted by our online reseller Paddle.com. Paddle.com is the Merchant of Record for all our orders. Paddle handles customer service inquiries and returns.": {
        "de": "Die Bestellabwicklung erfolgt über unseren Online-Wiederverkäufer Paddle.com. Paddle.com ist der verantwortliche Verkäufer (Merchant of Record) für alle Bestellungen. Paddle bearbeitet Kundendienstanfragen und Rückgaben.",
        "it": "Gli ordini vengono gestiti dal nostro rivenditore online Paddle.com. Paddle.com è il venditore responsabile (Merchant of Record) di tutti gli ordini. Paddle gestisce le richieste di assistenza e i resi.",
        "es": "Nuestro revendedor en línea Paddle.com gestiona los pedidos. Paddle.com es el vendedor responsable (Merchant of Record) de todos los pedidos. Paddle atiende las consultas de asistencia y gestiona las devoluciones."},
    "Provide definitions for the declared non-pure virtual functions, including a declared virtual destructor. A pure virtual destructor also needs a definition when derived objects are destroyed.": {
        "fr": "Fournissez les définitions des fonctions virtuelles non pures déclarées, y compris celle d’un destructeur virtuel déclaré. Un destructeur virtuel pur doit lui aussi avoir une définition lorsque les objets dérivés sont détruits.",
        "de": "Definieren Sie die deklarierten nicht rein virtuellen Funktionen, einschließlich eines deklarierten virtuellen Destruktors. Auch ein rein virtueller Destruktor benötigt eine Definition, wenn abgeleitete Objekte zerstört werden.",
        "it": "Fornisci le definizioni delle funzioni virtuali non pure dichiarate, compresa quella di un eventuale distruttore virtuale dichiarato. Anche un distruttore virtuale puro richiede una definizione quando vengono distrutti gli oggetti derivati.",
        "es": "Proporcione las definiciones de las funciones virtuales no puras declaradas, incluida la de un destructor virtual declarado. Un destructor virtual puro también necesita una definición cuando se destruyen los objetos derivados."},
    "{0}Microsoft: pure virtual destructors{1}": {
        "fr": "{0}Microsoft : destructeurs virtuels purs{1}", "de": "{0}Microsoft: rein virtuelle Destruktoren{1}",
        "it": "{0}Microsoft: distruttori virtuali puri{1}", "es": "{0}Microsoft: destructores virtuales puros{1}"},
    "When the debugger breaks": {"de": "Wenn der Debugger anhält", "it": "Quando il debugger si arresta", "es": "Cuando el depurador se detiene"},
    "{0}{1}{2}When the debugger breaks{3}{4}": {"de": "{0}{1}{2}Wenn der Debugger anhält{3}{4}", "it": "{0}{1}{2}Quando il debugger si arresta{3}{4}", "es": "{0}{1}{2}Cuando el depurador se detiene{3}{4}"},
    "When Visual Studio breaks on a native exception, an assertion, or a debug break, CppPilot offers an analysis in a notification that does not interrupt you. It captures a bounded snapshot of the active location, the call stack, the arguments, and the local variables, and asks the AI to explain the likely cause. You can turn these notifications off.": {
        "de": "Wenn Visual Studio bei einer nativen Ausnahme, einer Assertion oder einem Debug-Break anhält, bietet CppPilot eine Analyse über eine unaufdringliche Benachrichtigung an. Die Erweiterung erfasst einen begrenzten Ausschnitt mit aktueller Quellcodeposition, Aufrufstapel, Argumenten und lokalen Variablen und bittet die KI, die wahrscheinliche Ursache zu erklären. Diese Benachrichtigungen lassen sich deaktivieren.",
        "es": "Cuando Visual Studio se detiene por una excepción nativa, una aserción o una interrupción de depuración, CppPilot ofrece un análisis mediante una notificación discreta. Captura una instantánea limitada de la ubicación actual, la pila de llamadas, los argumentos y las variables locales, y pide a la IA que explique la causa probable. Puede desactivar estas notificaciones."},
    "{0}{1}{2}Review what you are about to commit{3}{4}": {"it": "{0}{1}{2}Rivedi le modifiche prima del commit{3}{4}"},
    "Review what you are about to commit": {"it": "Rivedi le modifiche prima del commit"},
    "{0}Note {1}{2}{3}Make the template definition visible where instantiated, or provide explicit instantiations.{4}": {
        "es": "{0}Nota {1}{2}{3}La definición de la plantilla debe ser visible donde se instancia; otra opción es proporcionar instanciaciones explícitas.{4}"},
    "{0}Usage:{1} for each month, the number of AI requests, the tokens they used, and their cost; for each day, the cost, to apply your monthly and weekly allowances.": {
        "it": "{0}Utilizzo:{1} per ogni mese, il numero di richieste IA, i token utilizzati e il relativo costo; per ogni giorno, il costo, per applicare le quote mensili e settimanali."},
    "To provide the service you asked for (performance of the contract): signing you in, answering CppPilot's requests, applying your plan and allowance, and managing your subscription. To protect the service against abuse (legitimate interest).": {
        "it": "Per fornire il servizio richiesto (esecuzione del contratto): consentirti l’accesso, rispondere alle richieste di CppPilot, applicare il tuo piano e la tua quota e gestire l’abbonamento. Per proteggere il servizio dagli abusi (legittimo interesse)."},
    "The free plan and the Pro plan include a monthly AI allowance, described on the {0}pricing page{1}. The allowance renews on the first day of each month (UTC) and unused allowance does not carry over. The Pro plan is billed monthly in advance at the price shown at checkout, including sales tax where it applies. We may change prices or allowances for future billing periods after notifying you by email at least {2} days in advance.": {
        "it": "I piani Gratuito e Pro includono una quota mensile di IA, descritta nella {0}pagina dei prezzi{1}. La quota si rinnova il primo giorno di ogni mese (UTC) e la parte non utilizzata non si accumula. Il piano Pro viene addebitato mensilmente in anticipo al prezzo mostrato al pagamento, imposte incluse ove applicabili. Possiamo modificare prezzi o quote per i periodi di fatturazione futuri, avvisandoti via email almeno {2} giorni prima.",
        "es": "Los planes Gratis y Pro incluyen una cuota mensual de IA, descrita en la {0}página de precios{1}. La cuota se renueva el primer día de cada mes (UTC) y la parte no utilizada no se acumula. El plan Pro se factura mensualmente por adelantado al precio indicado al pagar, con los impuestos aplicables incluidos. Podemos cambiar los precios o las cuotas de futuros períodos de facturación, notificándoselo por correo electrónico con al menos {2} días de antelación."},
}


def normalize(source, value, language):
    value = value.replace("\u200b", "").replace("\ufeff", "")
    if language == "de":
        value = value.replace("CppPilot-Cloud", "CppPilot Cloud").replace("KI-Kontingentn", "KI-Kontingenten")
        value = value.replace("AI-Chat", "KI-Chat")
    elif language == "fr":
        for before, after in [("dumps de crash", "dumps de plantage"), ("dump de crash", "dump de plantage"),
                              ("analyses de crashs", "analyses de plantages"), ("analyse de crashs", "analyse de plantages"),
                              ("Mettre à niveau un ancien projet C++ vers Visual Studio", "Migrer un ancien projet C++ vers un Visual Studio plus récent")]:
            value = value.replace(before, after)
    elif language == "it":
        if "extension" in source.lower():
            value = re.sub(r"(?<![\w'])L'interno\b", "L’estensione", value)
            value = re.sub(r"(?<![\w'])l'interno\b", "l’estensione", value)
        for before, after in [("errori di creazione", "errori di compilazione"), ("Errori di creazione", "Errori di compilazione"),
                              ("impostazioni di creazione", "impostazioni di compilazione"), ("recensioni", "revisioni"),
                              ("Recensioni", "Revisioni"), ("Recensione", "Revisione"), ("recensione", "revisione"),
                              ("del Codex", "di Codex"), ("al cloud CppPilot", "a CppPilot Cloud"), ("chat AI", "chat IA")]:
            value = value.replace(before, after)
        if "rebuild" in source.lower():
            for before, after in [("ricostruisce", "ricompila"), ("ricostruiscono", "ricompilano"),
                                  ("Ricostruisci", "Ricompila"), ("ricostruiscila", "ricompilala")]:
                value = value.replace(before, after)
    elif language == "es":
        for before, after in [("Nube CppPilot", "CppPilot Cloud"), ("la nube CppPilot", "CppPilot Cloud"),
                              ("nube CppPilot", "CppPilot Cloud"), ("CppPilot en la nube", "CppPilot Cloud"),
                              ("la nube de CppPilot", "CppPilot Cloud"),
                              ("Profesional", "Pro"), ("reseñas", "revisiones de código"), ("Reseñas", "Revisiones de código"),
                              ("del Codex", "de Codex"), ("chat AI", "chat de IA"), ("Ver los planos", "Consultar los planes")]:
            value = value.replace(before, after)
        # Use usted consistently in Spanish prose; navigation labels remain infinitives.
        words = {"tu": "su", "tus": "sus", "tienes": "tiene", "necesitas": "necesita", "puedes": "puede",
                 "eliges": "elige", "seleccionas": "selecciona", "quieres": "quiere", "usas": "usa",
                 "utilizas": "utiliza", "conservas": "conserva", "hagas": "haga", "empieza": "empiece",
                 "elige": "elija", "consulta": "consulte", "haz": "haga", "abre": "abra",
                 "mantén": "mantenga", "comprueba": "compruebe", "inicia": "inicie"}
        words["eliges"] = "selecciona"
        def formal(match):
            word = match[0]
            replacement = words[word.lower()]
            return replacement[0].upper() + replacement[1:] if word[0].isupper() else replacement
        value = re.sub(r"\b(?:" + "|".join(words) + r")\b", formal, value, flags=re.I)
        if "allowance" in source.lower():
            value = value.replace("asignaciones", "cuotas").replace("asignación", "cuota")
    return value


# Sentence-by-sentence linguistic review of the German, Spanish, and Italian catalogs.
# Applied last; a corrected sentence is also replaced where it is embedded unchanged in
# a longer unit (callouts, notes) and in the plain FAQ JSON-LD twin.
review_path = Path(__file__).resolve().parent / "linguistic_review.json"


def apply_linguistic_review(catalog, language):
    if not review_path.exists():
        return
    review = json.loads(review_path.read_text(encoding="utf-8"))
    technical_path = review_path.with_name("technical_review.json")
    if technical_path.exists():
        for source, translations in json.loads(technical_path.read_text(encoding="utf-8")).items():
            review.setdefault(source, {}).update(translations)
    for source, translations in review.items():
        if source not in catalog:
            raise ValueError("Unknown reviewed source: " + source)
        translation = translations.get(language)
        if translation is None:
            continue
        if sorted(re.findall(r"\{\d+\}", source)) != sorted(re.findall(r"\{\d+\}", translation)):
            raise ValueError("Invalid reviewed placeholders: " + source)
        old = catalog[source]
        catalog[source] = translation
        if old == translation:
            continue
        for key, value in catalog.items():
            if key != source and source in key and old in value:
                catalog[key] = value.replace(old, translation)
        plain = re.sub(r"\{\d+\}", "", source)
        if plain != source and plain in catalog:
            catalog[plain] = re.sub(r"\{\d+\}", "", translation)


# Labels cited in the guides. The CppPilot extension is localized (English, French, German,
# Italian, Spanish): its labels must match CppPilotLocalizer.cs exactly. Visual Studio's own
# menus and properties stay in English in German, Italian, and Spanish (see README).
localizer_path = Path(__file__).resolve().parents[2] / "src" / "CppPilot" / "CppPilotLocalizer.cs"
extension_labels = {
    "AI CLI Settings": "AI CLI Settings", "AI CLI Settings...": "AI CLI Settings...",
    "AI Chat...": "AI Chat...", "Account and plan": "Account and plan...",
    "Analyze Crash Dump...": "Analyze Crash Dump...", "Analyze Selected Project": "Analyze Selected Project",
    "Analyze Solution": "Analyze Solution", "Build Performance and Modernization": "Build Performance and Modernization",
    "Change": "Change...", "Check Last Build Errors": "Check Last Build Errors",
    "Check Last Build Warnings": "Check Last Build Warnings", "Continue in chat": "Continue in chat",
    "CppPilot Home": "CppPilot Home", "Fix": "Fix", "Fix all errors": "Fix all errors",
    "Fix all warnings": "Fix all warnings", "Fix review findings": "Fix review findings",
    "Fix with CppPilot": "Fix with CppPilot", "Open location": "Open location",
    "Review with CppPilot": "Review with CppPilot", "Sign In": "Sign in...", "Use CppPilot Cloud": "Use CppPilot Cloud",
}
ide_labels = {
    "All Configurations", "All Platforms", "Create (/Yc)", "Create memory dump file", "Debug with Native Only",
    "Desktop development with C++", "Individual components", "Not Using Precompiled Headers",
    "Precompiled Header File", "Precompiled Header", "Retarget solution", "Runtime Library",
    "Set symbol paths", "Use (/Yu)", "Use Static Libraries", "Whole Program Optimization", "Character Set",
    "Maximum concurrent C++ compilations", "Intermediate Directory", "Included Files",
    "Treat Warnings As Errors", "SDL checks", "Project Dependencies", "Forced Include File", "Not Set",
    "No (/SAFESEH:NO)", "VC++ Project Settings", " (latest installed version)",
}


def load_extension_translations():
    text = localizer_path.read_text(encoding="utf-8")
    pair = re.compile(r'\{\s*"((?:[^"\\]|\\.)*)",\s*"((?:[^"\\]|\\.)*)"\s*\}')
    blocks = {}
    names = {"French": "fr", "German": "de", "Italian": "it", "Spanish": "es"}
    marks = [(m.start(), names[m[1]]) for m in re.finditer(r"IReadOnlyDictionary<string, string> Create(French|German|Italian|Spanish)\(\)", text)]
    marks.append((text.index("IReadOnlyDictionary<string, string> Dictionary("), None))
    for (begin, language), (finish, _) in zip(marks, marks[1:]):
        blocks[language] = dict(pair.findall(text[begin:finish]))
    return blocks


extension_translations = load_extension_translations()


def localized_label(label, language, previous=None):
    key = "Home" if label == "Home" and previous == "CppPilot" else extension_labels.get(label)
    if key is None or key not in extension_translations[language]:
        return None
    translated = extension_translations[language][key]
    return translated if label.endswith("...") else translated.removesuffix("...")


def restore_ui_labels(source, value, language):
    for match in re.finditer(r"\{(\d+)\}([^{}]+)\{(\d+)\}", source):
        text = match[2]
        slot = re.escape("{" + match[1] + "}") + r"([^{}]*)" + re.escape("{" + match[3] + "}")
        current = re.search(slot, value)
        if current is None:
            continue
        if " > " in text:
            segments = text.split(" > ")
            existing = current[1].split(" > ")
            result = []
            for index, segment in enumerate(segments):
                local = localized_label(segment, language, segments[index - 1] if index else None)
                if local is not None:
                    result.append(local)
                elif language == "fr" and len(existing) == len(segments):
                    result.append(existing[index])
                else:
                    result.append(segment)
            replacement = " > ".join(result)
        elif localized_label(text, language) is not None:
            replacement = localized_label(text, language)
        elif language != "fr" and text in ide_labels:
            replacement = text
        else:
            continue
        whole = "{" + match[1] + "}" + replacement + "{" + match[3] + "}"
        value = re.sub(slot, lambda _: whole, value)
    return value


global_replacements = {
    "de": [("Absturzspeicherauszügen", "Crash-Dumps"), ("Absturzspeicherauszüge", "Crash-Dumps"),
           ("Absturzspeicherauszugs", "Crash-Dumps"), ("Absturzspeicherauszug", "Crash-Dump"),
           ("Rezensionen", "Code-Reviews"), ("Rezension", "Code-Review"),
           ("ungelöste externe Symbole", "nicht aufgelöste externe Symbole"),
           ("ungelöstes externes Symbol", "nicht aufgelöstes externes Symbol"),
           ("Fehleranleitungen", "Fehlerdiagnosen")],
    "es": [("vinculadores", "enlazadores"), ("vinculador", "enlazador"),
           ("Mercado de Visual Studio", "Visual Studio Marketplace"), ("trillizos", "tripletes")],
    "it": [("Mercato di Visual Studio", "Visual Studio Marketplace"),
           ("dell'intelligenza artificiale", "dell'IA"), ("all'intelligenza artificiale", "all'IA"),
           ("con l'intelligenza artificiale", "con l'IA"), ("L'intelligenza artificiale", "L'IA"),
           ("l'intelligenza artificiale", "l'IA"), ("intelligenza artificiale", "IA"),
           ("dell'AI", "dell'IA"), ("all'AI", "all'IA"), ("con l'AI", "con l'IA"),
           ("L'AI ", "L'IA "), ("l'AI ", "l'IA "), (" AI ", " IA ")],
}


def apply_global_rules(catalog, language):
    for source, value in catalog.items():
        value = restore_ui_labels(source, value, language)
        for before, after in global_replacements.get(language, []):
            # Keep product and UI names such as "AI Chat" and "AI CLI Settings".
            if before == " AI " and (" AI Chat" in value or " AI CLI" in value):
                continue
            value = value.replace(before, after)
        catalog[source] = value


def apply():
    counts = {}
    for language in ["fr", "de", "it", "es"]:
        path = root / f"Site.{language}.json"
        catalog = json.loads(path.read_text(encoding="utf-8"))
        before = dict(catalog)
        for source, value in catalog.items():
            catalog[source] = normalize(source, value, language)
        for source, translations in corrections.items():
            if source not in catalog:
                raise ValueError("Unknown editorial source: " + source)
            if language not in translations:
                continue
            translation = translations[language]
            if sorted(re.findall(r"\{\d+\}", source)) != sorted(re.findall(r"\{\d+\}", translation)):
                raise ValueError("Invalid editorial placeholders: " + source)
            catalog[source] = translation
            # FAQ JSON-LD carries the same answer without the link's markup slots.
            plain = re.sub(r"\{\d+\}", "", source)
            if plain in catalog and plain != source:
                catalog[plain] = re.sub(r"\{\d+\}", "", translation)
        apply_linguistic_review(catalog, language)
        apply_global_rules(catalog, language)
        counts[language] = sum(before[key] != value for key, value in catalog.items())
        path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return counts


if __name__ == "__main__":
    print(json.dumps(apply()))
