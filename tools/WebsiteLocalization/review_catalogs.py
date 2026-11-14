"""Apply the website glossary and retain exact IDE labels in translated prose."""
from pathlib import Path
import json
import re

root = Path(__file__).resolve().parents[2] / "server" / "CppPilot.Cloud"
menus = {
    "AI CLI Settings", "All Configurations", "All Platforms", "Analyze Crash Dump...",
    "Analyze Selected Project", "Check Last Build Warnings", "Continue in chat", "Create (/Yc)",
    "Create memory dump file", "Debug with Native Only", "Desktop development with C++",
    "Fix", "Fix all errors", "Fix all warnings", "Fix review findings", "Fix with CppPilot",
    "Individual components", "Not Using Precompiled Headers", "Open location", "Precompiled Header File",
    "Retarget solution", "Review with CppPilot", "Runtime Library", "Set symbol paths",
    "Use (/Yu)", "Use Static Libraries", "Whole Program Optimization", "Character Set",
    "Maximum concurrent C++ compilations", "Intermediate Directory", "Included Files",
    "Treat Warnings As Errors", "SDL checks", "Project Dependencies", "Forced Include File",
}
overrides = {
    "Get started": ["Erste Schritte", "Per iniziare", "Primeros pasos"],
    "Compilation and linking": ["Kompilierung und Linken", "Compilazione e collegamento", "Compilación y enlazado"],
    "Breadcrumb": ["Navigationspfad", "Percorso di navigazione", "Ruta de navegación"],
    "Free": ["Kostenlos", "Gratuito", "Gratis"],
    "Everything in Free": ["Alles aus dem kostenlosen Tarif", "Tutto ciò che include il piano Gratuito", "Todo lo incluido en Gratis"],
    "Higher reasoning effort than Free": ["Mehr Denkaufwand als im kostenlosen Tarif", "Maggiore impegno di ragionamento rispetto a Gratuito", "Mayor esfuerzo de razonamiento que en Gratis"],
    "A small monthly AI allowance": ["Ein kleines monatliches KI-Kontingent", "Una piccola quota mensile di IA", "Una pequeña cuota mensual de IA"],
    "A larger monthly AI allowance, with a rolling seven-day limit": ["Ein größeres monatliches KI-Kontingent mit einem Limit über sieben rollierende Tage", "Una quota mensile di IA più ampia, con un limite su sette giorni mobili", "Una cuota mensual de IA mayor, con un límite de siete días consecutivos"],
    "OpenAI model with light reasoning": ["OpenAI-Modell mit geringem Denkaufwand", "Modello OpenAI con ragionamento leggero", "Modelo de OpenAI con razonamiento ligero"],
    "Choose how to connect the AI": ["KI-Zugang auswählen", "Scegli come collegare l’IA", "Elige cómo conectar la IA"],
    "No payment details needed": ["Keine Zahlungsdaten erforderlich", "Nessun dato di pagamento richiesto", "No se necesitan datos de pago"],
    "Search": ["Suche", "Cerca", "Buscar"],
    "Error guides": ["Fehlerdiagnosen", "Guide agli errori", "Guías de errores"],
    "How-to guides": ["Praxisanleitungen", "Guide pratiche", "Guías prácticas"],
    "Build performance": ["Build-Geschwindigkeit", "Prestazioni di compilazione", "Rendimiento de compilación"],
    "No matching guide yet": ["Noch keine passende Anleitung", "Nessuna guida corrispondente", "Todavía no hay una guía coincidente"],
    "Free and Pro plans include an AI allowance for build fixes, reviews, crash analysis, and project checks. AI chat is not included. {0}Cloud plans and limits{1}.": [
        "Die Tarife Kostenlos und Pro enthalten ein KI-Kontingent für Build-Korrekturen, Code-Reviews, Absturzanalysen und Projektprüfungen. KI-Chat ist nicht enthalten. {0}Cloud-Tarife und Limits{1}.",
        "I piani Gratuito e Pro includono una quota di IA per correggere errori di compilazione, revisionare il codice, analizzare arresti anomali e controllare i progetti. La chat IA non è inclusa. {0}Piani Cloud e limiti{1}.",
        "Los planes Gratis y Pro incluyen una cuota de IA para corregir errores de compilación, revisar código, analizar fallos y comprobar proyectos. El chat de IA no está incluido. {0}Planes Cloud y límites{1}."],
    "Free and Pro plans have usage allowances. AI chat and interactive debugging are not included.": [
        "Die Tarife Kostenlos und Pro haben Nutzungskontingente. KI-Chat und interaktives Debugging sind nicht enthalten.",
        "I piani Gratuito e Pro hanno quote di utilizzo. La chat IA e il debug interattivo non sono inclusi.",
        "Los planes Gratis y Pro tienen cuotas de uso. El chat de IA y la depuración interactiva no están incluidos."],
    "{0}. Plans, allowance, and price": ["{0}. Tarife, Kontingent und Preis", "{0}. Piani, quota e prezzo", "{0}. Planes, cuota y precio"],
    "Each action uses part of the allowance, depending on how much code the AI reads and writes. CppPilot Home shows the share used. The monthly allowance resets on the first day of the month (UTC). Pro also has a rolling seven-day limit, which frees up progressively as earlier usage leaves that window. Actions pause when either applicable limit is reached.": [
        "Jede Aktion verbraucht einen Teil des Kontingents, abhängig von der Menge des gelesenen und geschriebenen Codes. CppPilot Home zeigt den verbrauchten Anteil an. Das monatliche Kontingent wird am ersten Tag des Monats (UTC) zurückgesetzt. Für Pro gilt zusätzlich ein Limit über sieben rollierende Tage. Kapazität wird schrittweise wieder frei, sobald frühere Nutzung aus diesem Zeitraum fällt. Aktionen pausieren, sobald eines der geltenden Limits erreicht ist.",
        "Ogni azione consuma una parte della quota, in base alla quantità di codice letta e scritta dall’IA. CppPilot Home mostra la quota utilizzata. La quota mensile si azzera il primo giorno del mese (UTC). Pro ha anche un limite su sette giorni mobili: la capacità si libera progressivamente quando gli utilizzi precedenti escono da questa finestra. Le azioni si sospendono quando viene raggiunto uno dei limiti applicabili.",
        "Cada acción consume parte de la cuota, según la cantidad de código que lee y escribe la IA. CppPilot Home muestra la parte utilizada. La cuota mensual se restablece el primer día del mes (UTC). Pro también tiene un límite móvil de siete días: la capacidad se libera progresivamente cuando el uso anterior sale de esa ventana. Las acciones se pausan al alcanzar cualquiera de los límites aplicables."],
}

# SEO descriptions use an imperative in English; translate the intended instruction,
# rather than treating "Fix" as a noun or reporting an issue as already resolved.
diagnostic_descriptions = {
    "Fix {0} cannot open file in Visual Studio:": ["{0} in Visual Studio beheben: fehlende Bibliothekspfade, noch nicht erstellte Bibliotheken und von laufenden Programmen gesperrte Ausgabedateien.", "Come correggere {0} in Visual Studio: percorsi di libreria mancanti, librerie non ancora compilate e file di output bloccati da un programma in esecuzione.", "Cómo corregir {0} en Visual Studio: rutas de bibliotecas ausentes, bibliotecas aún sin compilar y archivos de salida bloqueados por un programa en ejecución."],
    "Fix {0} mismatch detected for RuntimeLibrary": ["{0} bei RuntimeLibrary oder _ITERATOR_DEBUG_LEVEL beheben: alle Projekte und Bibliotheken mit derselben C-Laufzeit erstellen.", "Come correggere {0} per RuntimeLibrary o _ITERATOR_DEBUG_LEVEL: usare lo stesso runtime in ogni progetto e libreria.", "Cómo corregir {0} en RuntimeLibrary o _ITERATOR_DEBUG_LEVEL: usar el mismo runtime en todos los proyectos y bibliotecas."],
    "Fix {0} cannot open include file": ["{0} in Visual Studio beheben: Include-Verzeichnisse, Konfigurationen, Anführungszeichen und fehlende SDKs prüfen.", "Come correggere {0} in Visual Studio: directory di inclusione, configurazioni, virgolette e SDK mancanti.", "Cómo corregir {0} en Visual Studio: directorios de inclusión, configuraciones, comillas y SDK ausentes."],
    "Fix {0} in MSVC: replace unsafe CRT": ["{0} in MSVC beheben: unsichere CRT-Funktionen wie strcpy und sprintf oder POSIX-Namen ersetzen, statt die Warnung auszublenden.", "Come correggere {0} in MSVC: sostituire funzioni CRT non sicure come strcpy e sprintf, o nomi POSIX, senza nascondere l’avviso.", "Cómo corregir {0} en MSVC: sustituir funciones CRT inseguras como strcpy y sprintf, o nombres POSIX, sin ocultar la advertencia."],
    "Fix {0} already defined": ["{0} in Visual Studio beheben: Definitionen in Headern, eingebundene .cpp-Dateien und gemischte Laufzeitbibliotheken.", "Come correggere {0} in Visual Studio: definizioni negli header, file .cpp inclusi e runtime diversi.", "Cómo corregir {0} en Visual Studio: definiciones en cabeceras, archivos .cpp incluidos y runtimes diferentes."],
    "Fix {0} cannot open for writing": ["{0} beheben: das erstellte Programm läuft noch oder ein anderer Prozess sperrt die Datei.", "Come correggere {0}: il programma compilato è ancora in esecuzione o un altro processo blocca il file.", "Cómo corregir {0}: el programa compilado sigue en ejecución u otro proceso bloquea el archivo."],
    "Fix {0} is not a member": ["{0} in MSVC beheben: Tippfehler, fehlende Header, C++-Sprachstandard und Mitglieder einer anderen Klasse.", "Come correggere {0} in MSVC: errori di battitura, header mancanti, standard C++ e membri di un’altra classe.", "Cómo corregir {0} en MSVC: errores tipográficos, cabeceras ausentes, estándar C++ y miembros de otra clase."],
    "Fix {0} cannot convert in": ["{0} in MSVC beheben: Zeichenfolgenliterale, const-Zeiger, void-Zeiger und enum-class-Werte.", "Come correggere {0} in MSVC: stringhe letterali, puntatori const, puntatori void e valori enum class.", "Cómo corregir {0} en MSVC: cadenas literales, punteros const, punteros void y valores enum class."],
    "Fix {0} cannot convert argument": ["{0} in MSVC beheben: Unicode-Zeichenfolgen, Referenzen auf temporäre Objekte und const-Argumente.", "Come correggere {0} in MSVC: stringhe Unicode, riferimenti a oggetti temporanei e argomenti const.", "Cómo corregir {0} en MSVC: cadenas Unicode, referencias a temporales y argumentos const."],
    "Fix {0} missing type specifier": ["{0} in MSVC beheben: unbekannte Typnamen, fehlende oder zyklische Includes und fehlende Rückgabetypen.", "Come correggere {0} in MSVC: tipi sconosciuti, inclusioni mancanti o circolari e tipi di ritorno mancanti.", "Cómo corregir {0} en MSVC: tipos desconocidos, inclusiones ausentes o circulares y tipos de retorno ausentes."],
    "Fix {0} type redefinition": ["{0} in MSVC beheben: Include-Guards, doppelte Definitionen und Konflikte zwischen winsock.h und winsock2.h.", "Come correggere {0} in MSVC: guardie di inclusione, definizioni duplicate e conflitti tra winsock.h e winsock2.h.", "Cómo corregir {0} en MSVC: guardas de inclusión, definiciones duplicadas y conflictos entre winsock.h y winsock2.h."],
    "Fix {0} attempting to reference": ["{0} beheben: Kopieren nicht kopierbarer Typen wie unique_ptr, mutex und thread.", "Come correggere {0}: copie di tipi non copiabili come unique_ptr, mutex e thread.", "Cómo corregir {0}: copias de tipos no copiables como unique_ptr, mutex y thread."],
    "Fix {0} syntax error missing": ["{0} in MSVC beheben: unbekannte Typnamen, fehlendes Semikolon nach einer Klasse und zyklische Includes.", "Come correggere {0} in MSVC: tipi sconosciuti, punto e virgola mancante dopo una classe e inclusioni circolari.", "Cómo corregir {0} en MSVC: tipos desconocidos, punto y coma ausente tras una clase e inclusiones circulares."],
    "Fix {0} syntax error identifier": ["{0} in MSVC beheben: unbekannte Parametertypen, zyklische Includes und typename in Templates.", "Come correggere {0} in MSVC: tipi sconosciuti nei parametri, inclusioni circolari e typename nei template.", "Cómo corregir {0} en MSVC: tipos desconocidos en los parámetros, inclusiones circulares y typename en plantillas."],
    "Fix {0} use of undefined type": ["{0} in MSVC beheben: Vorwärtsdeklarationen, unvollständige Typen, zyklische Includes und unique_ptr-Mitglieder.", "Come correggere {0} in MSVC: dichiarazioni anticipate, tipi incompleti, inclusioni circolari e membri unique_ptr.", "Cómo corregir {0} en MSVC: declaraciones adelantadas, tipos incompletos, inclusiones circulares y miembros unique_ptr."],
    "Fix {0} identifier not found": ["{0} in MSVC beheben: Funktionsaufrufe vor der Deklaration, fehlende Header und Namensräume.", "Come correggere {0} in MSVC: chiamate prima della dichiarazione, header mancanti e spazi dei nomi.", "Cómo corregir {0} en MSVC: llamadas anteriores a la declaración, cabeceras ausentes y espacios de nombres."],
    "Fix {0} no appropriate default": ["{0} in MSVC beheben: eigene Konstruktoren, Mitglieder, Basisklassen und operator[] von std::map.", "Come correggere {0} in MSVC: costruttori definiti dall’utente, membri, classi base e operator[] di std::map.", "Cómo corregir {0} en MSVC: constructores propios, miembros, clases base y operator[] de std::map."],
    "Fix {0} cannot instantiate": ["{0} in MSVC beheben: nicht überschriebene rein virtuelle Funktionen und unpassende Signaturen.", "Come correggere {0} in MSVC: funzioni virtuali pure non implementate e firme incompatibili.", "Cómo corregir {0} en MSVC: funciones virtuales puras sin implementar y firmas incompatibles."],
    "Fix {0} function already": ["{0} in MSVC beheben: doppelt eingebundene Header, doppelte Funktionsdefinitionen und eingebundene .cpp-Dateien.", "Come correggere {0} in MSVC: header inclusi due volte, definizioni dentro e fuori la classe e inclusioni di .cpp.", "Cómo corregir {0} en MSVC: cabeceras incluidas dos veces, definiciones dentro y fuera de la clase e inclusiones de .cpp."],
    "Fix {0} unexpected end-of-file": ["{0} in MSVC beheben: unausgeglichene geschweifte Klammern in Klassen, Namensräumen oder Headern.", "Come correggere {0} in MSVC: parentesi graffe sbilanciate in classi, spazi dei nomi o header.", "Cómo corregir {0} en MSVC: llaves desequilibradas en clases, espacios de nombres o cabeceras."],
    "Fix {0} newline in constant": ["{0} in MSVC beheben: nicht abgeschlossene Zeichenfolgen, Backslashes in Pfaden und UTF-{1}-Quelldateien ohne BOM.", "Come correggere {0} in MSVC: stringhe non terminate, barre inverse nei percorsi e file sorgente UTF-{1} senza BOM.", "Cómo corregir {0} en MSVC: cadenas sin cerrar, barras inversas en rutas y archivos fuente UTF-{1} sin BOM."],
    "Fix {0} module machine type": ["{0} beheben: x64/x86-Konflikte durch Bibliotheken und Objektdateien für eine andere Plattform.", "Come correggere {0}: conflitti x64/x86 causati da librerie e file oggetto compilati per un’altra piattaforma.", "Cómo corregir {0}: conflictos x64/x86 por bibliotecas y archivos objeto compilados para otra plataforma."],
    "Fix {0} cannot open input": ["{0} beheben: falscher Bibliotheksname, fehlender Ordner oder noch nicht erstellte Bibliothek.", "Come correggere {0}: nome o cartella di libreria inesistente, o libreria non ancora compilata.", "Cómo corregir {0}: nombre o carpeta de biblioteca inexistente, o biblioteca aún sin compilar."],
    "Fix {0} defaultlib": ["{0} beheben: Konflikte mit defaultlib MSVCRT durch eine einheitliche C-Laufzeit für alle Bibliotheken lösen.", "Come correggere {0}: risolvere i conflitti di defaultlib MSVCRT usando lo stesso runtime C per tutte le librerie.", "Cómo corregir {0}: resolver conflictos de defaultlib MSVCRT usando el mismo runtime de C en todas las bibliotecas."],
    "Fix {0} module unsafe": ["{0} in Win32-Builds beheben: alte Bibliotheken und Assemblerdateien ohne sichere Ausnahmebehandlung.", "Come correggere {0} nelle build Win32: vecchie librerie e file assembly senza gestori di eccezioni sicuri.", "Cómo corregir {0} en compilaciones Win32: bibliotecas antiguas y archivos ensamblador sin manejadores de excepciones seguros."],
    "Fix {0} command exited": ["{0} beheben, Befehl mit Code {1}, {2} oder {3} beendet: fehlgeschlagene Pre-Build- und Post-Build-Ereignisse in Visual Studio.", "Come correggere {0}, comando terminato con codice {1}, {2} o {3}: eventi prima o dopo la compilazione non riusciti in Visual Studio.", "Cómo corregir {0}, comando terminado con código {1}, {2} o {3}: eventos anteriores o posteriores a la compilación fallidos en Visual Studio."],
    "Fix {0} CL.exe": ["{0} beheben, CL.exe oder cmd.exe mit Code {1} beendet: vorherige Fehlermeldung, Speichermangel oder benutzerdefinierte Tools prüfen.", "Come correggere {0}, CL.exe o cmd.exe terminato con codice {1}: cercare l’errore precedente, memoria insufficiente o problemi negli strumenti personalizzati.", "Cómo corregir {0}, CL.exe o cmd.exe terminado con código {1}: buscar el error anterior, falta de memoria o problemas con herramientas personalizadas."],
}

for index, language in enumerate(["de", "it", "es"]):
    path = root / f"Site.{language}.json"
    catalog = json.loads(path.read_text(encoding="utf-8"))
    for source, translation in catalog.items():
        # Inline tags use paired slots. Restore IDE names only inside their original pair,
        # leaving surrounding explanatory prose and navigation labels translated.
        for match in re.finditer(r"\{(\d+)\}([^{}]+)\{(\d+)\}", source):
            text = match[2]
            if " > " not in text and text not in menus:
                continue
            pattern = re.escape("{" + match[1] + "}") + r"[^{}]*" + re.escape("{" + match[3] + "}")
            translation = re.sub(pattern, lambda _: match[0], translation)
        if language == "de":
            for before, after in [("KI-Zulage", "KI-Kontingent"), ("KI-Vergütung", "KI-Kontingent"),
                                  ("AI-Zulage", "KI-Kontingent"), ("KI-Zuschuss", "KI-Kontingent")]:
                translation = translation.replace(before, after)
        catalog[source] = translation
        for prefix, values in diagnostic_descriptions.items():
            if source.startswith(prefix):
                catalog[source] = values[index]
                break
    for source, values in overrides.items():
        if source in catalog:
            catalog[source] = values[index]
    path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

# Preserve the subsequent editorial audit when regenerating the glossary corrections.
from editorial_audit import apply as apply_editorial_audit
print("Editorial corrections:", apply_editorial_audit())
