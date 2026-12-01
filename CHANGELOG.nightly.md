# Changelog – Nightly (α)

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

What is new in the nightly builds of Klarix, newest first, grouped by area: ✨ New · 🔄 Change · 🔧 Fix · 🔒 Security · 🗑️ Removed · ⚠️ Deprecated.

## v2026.12.12.0.46071 (α) · Docker

### Categories
- 🔧 **Fix:** If you deleted all payment methods or all lenders, they no longer come back after a restart of Klarix either. Each user gets the default lists only once, when the user is created.

### Budget, goals and debts
- ✨ **New:** You can now optionally assign savings goals and loans to an account. The account selection at the top applies there too: it shows the entries of the chosen account and those without an account. A loan you create from a transaction takes over its account.

### Interface
- ✨ **New:** The "Budget planner" entry in the sidebar shows a number when budgets of the current month are over their plan (for the chosen account). In the narrow sidebar there is a dot on the icon instead.
- 🔧 **Fix:** Messages from the server, for example on form fields or for bank errors, now appear in the language of the interface. Before, they came in German even in the English interface.

### Sign-in and account
- 🔧 **Fix:** The "Security" tab in the settings no longer jumps when it opens while two-factor protection and passkeys are loading. For this, Klarix remembers which sections appear for you.

### Help and information
- ✨ **New:** The top bar now has an i symbol next to the question mark and the manual. It opens the "Help and info" tab in the settings with version, help and licences. The three buttons stand apart side by side.
- ✨ **New:** Every release now also includes the source code of the components under GPL, LGPL and MPL that are in the Docker images (for example Linux packages and the bank library libfintx). You find these source code archives (…-sources.tar.gz) among the files of the release on GitHub.
- 🔄 **Change:** "What's new" now shows only the news of the version that is running. If you skipped versions, you find the older entries behind "Show all changes".

### 🛠️ For admins

**Setup**
- ✨ **New:** Docker Compose: the release page now has a ready-made Compose file and a settings file (klarix-compose.yaml and klarix.env.example). Together they start Klarix, the PostgreSQL database and an automatic database backup every 6 hours. You only enter a database password.
- ✨ **New:** Updates by one click with Docker Compose: if you switch on the optional updater, you install a new version in the update window with one click, after your password and, if active, a two-factor code. The updater makes a verified backup of the database, starts the new version and checks that it runs. This takes about 1 to 3 minutes, during which Klarix cannot be reached; the window shows every step, also after reloading the page. If a bank fetch is running, Klarix warns you first. The updater may control Docker on your computer and is therefore off by default.
- ✨ **New:** If the new version does not start, Klarix goes back to the old version by itself, with the data from the verified backup taken before the update. The update window and the "Updates" card say what happened; the message can be copied. Whatever you entered with the new version in that short time is then lost.
- ✨ **New:** Klarix and the updater must run with the same PUID and PGID. If they don't, the updater does not start and names the reason in its log. The update window then shows the manual steps with a pointer to that log or, if Klarix cannot read the shared folder, a hint of its own with a command to copy. If you change PUID and PGID the same way for both, Klarix hands the shared folder over to the new user by itself at the next start.

**Administration**
- ✨ **New:** At the top of Settings → "Help and info", administrators find the "Updates" card: it shows the status, checks for updates at the push of a button and opens the update window with the installed and the new version, the news and "Show all changes". If Klarix cannot update itself, the window shows the manual steps for your installation, with copy buttons.
- ✨ **New:** The activity log records updates: update requested (with user, version and channel), installed (with duration and backup), not installed, failed with the old version restored, and failed with the restore failed.
- 🔄 **Change:** The "Updates" button in the top bar is gone. Instead, a dot on the i symbol shows that an update is available. A ring shows the installation in progress, a warning triangle an error. If only the automatic check fails, the symbol stays calm. Other users always see the plain symbol.
- 🔄 **Change:** You set the update check in the app administration under "System" → "Updates" by frequency: at start and every 12 hours, daily, weekly or manual only. "Check for updates now" always works, also with "Manual only". You no longer choose the channel there; it is fixed by the image tag and only shown. If you had switched the automatic check off, it is now set to "Manual only".

### General
- 🔧 Several small bugs fixed.

## v2026.12.8.0.158 (α) · Docker

### Dashboard
- 🔄 **Change:** Under the big number, the balance tile now shows running balances like your bank's app, each on its own line: booked, incl. pending, incl. upcoming direct debits and incl. recurring. Only the lines that exist for your account appear.
- 🔄 **Change:** The account selection is now also available for transactions and in the budget planner, and your choice applies on all three pages and stays after a reload. The first time, the account you added first is chosen, and "All accounts" is always the last choice. For transactions it replaces the "Accounts" filter.

### Accounts and bank sync
- 🔧 **Fix:** If the bank first reports a transaction as pending and later as booked, it now stays in the list and is switched to booked. Before, it could be missing after the fetch.

### Categories
- 🔧 **Fix:** If you deleted all payment methods or all lenders, they no longer come back by themselves when an administrator creates a new user.

### Budget, goals and debts
- 🔄 **Change:** In the budget planner, "Spent" counts only the bookings of the chosen account. The planned amounts apply regardless of the account.

### Interface
- 🔄 **Change:** The sidebar is a flat list: Dashboard, Accounts, Transactions, Budget planner, Savings goals, Loans, Categories and Anomalies are separate entries one below the other, without the group "Finances". The app administration (administrators only) is pinned at the bottom.
- 🔄 **Change:** You now switch between light and dark with a labelled button at the bottom of the sidebar. The switch is gone from the menu under your name.

### Sign-in and account
- 🔄 **Change:** "My account" is now called "Settings" and sits in the menu under your name. The sidebar no longer has an entry for it, and the info symbol there is gone as well.
- 🔄 **Change:** The settings are reorganised: tabs for Profile, Appearance, Security and Help and info, in each tab the sections as rows one below the other, each with its own Save button. Password, two-factor protection and passkeys are together under Security. The chosen tab stays after a reload.
- 🔄 **Change:** The sign-out button next to your name is coloured even at rest, not only when you move the mouse over it.
- 🔧 **Fix:** The menu under your name is no longer cut off at the edge.
- 🔧 **Fix:** After a successful password change, no red required-field notices appear under the emptied fields any more.

### Help and information
- 🔄 **Change:** The page "About Klarix" is now the tab "Help and info" in the settings. There you find the version, "Show what's new", the link to the project and the licence list, which is folded at first. Old links to the page lead there.
- 🔄 **Change:** The manual built into Klarix has a calmer look with neutral colours, uses the full width, follows your choice of light or dark from the app and marks the chapter you are reading in the contents. The PDF stays as it was.
- 🔧 **Fix:** The live help now appears on the first visit to a page as soon as the page is ready, not only after a few seconds.

### 🛠️ For admins

**Setup**
- 🔄 **Change:** Until the setup is done, Klarix also shows the setup code for the first administrator account in its log (with Docker and Unraid in the container log), so you no longer have to look for the file. After the setup it is no longer valid.
- 🔧 **Fix:** The log no longer shows harmless warnings about ports and key storage at startup.
- 🔧 **Fix:** The silent renewal of the sign-in (expired access token, two browser tabs at the same time) no longer appears as an error in the log.

**Administration**
- 🔧 **Fix:** When the container is stopped, Klarix now ends cleanly, without an error message and an error exit code in the log.

**Users**
- 🔧 **Fix:** Creating a new user no longer fails now and then with a server error. If it does go wrong, no half-created account is left behind.

### General
- 🔧 Several small bugs fixed.

## v2026.11.4.0.1078 (α) · Docker

- ✨ **New:** Klarix is a household budget app that you run yourself: it fetches your transactions directly from your German bank through FinTS, including approval in your banking app, without any third-party provider.
- ✨ **New:** You sort your bookings into categories, plan budgets, savings goals and loans, and keep everything in view on one dashboard; several users sign in with a password, authenticator app, security key or passkey, in light or dark and in German or English.
- ✨ **New:** Klarix used to be called Fluxo: existing installations keep running after the update, and your data, accounts and sign-ins stay as they are. Only the name is new.

### 🛠️ For admins

- ✨ **New:** Klarix needs a PostgreSQL database and, behind a reverse proxy, the settings ALLOWED_HOSTS and TRUSTED_PROXIES. For an existing Fluxo installation you only swap the image (on Unraid the field "Repository") and keep your data folder, otherwise you end up with an empty folder and new keys.

---

<a id="deutsch"></a>
## Deutsch

Was in den Nightly-Builds von Klarix neu ist, die neueste zuerst, nach Bereichen gruppiert: ✨ Neu · 🔄 Geändert · 🔧 Behoben · 🔒 Sicherheit · 🗑️ Entfernt · ⚠️ Veraltet.

## v2026.12.12.0.46071 (α) · Docker

### Kategorien
- 🔧 **Behoben:** Hast du alle Zahlungsarten oder alle Kreditinstitute gelöscht, kommen sie auch nach einem Neustart von Klarix nicht zurück. Jeder Benutzer bekommt die Standardlisten nur einmal, beim Anlegen.

### Budget, Ziele und Schulden
- ✨ **Neu:** Sparziele und Kredite kannst du jetzt freiwillig einem Konto zuordnen. Die Kontoauswahl oben gilt auch dort: Sie zeigt die Einträge des gewählten Kontos und die ohne Konto. Ein Kredit, den du aus einer Buchung anlegst, übernimmt deren Konto.

### Oberfläche
- ✨ **Neu:** Der Eintrag „Budget-Planer“ in der Seitenleiste zeigt eine Zahl, wenn Budgets des laufenden Monats über ihrem Plan liegen (für das gewählte Konto). In der schmalen Leiste steht stattdessen ein Punkt am Symbol.
- 🔧 **Behoben:** Meldungen des Servers, zum Beispiel an Formularfeldern oder bei Bankfehlern, erscheinen jetzt in der Sprache der Oberfläche. Bisher kamen sie auch in der englischen Oberfläche auf Deutsch.

### Anmeldung und Konto
- 🔧 **Behoben:** Der Reiter „Sicherheit“ in den Einstellungen springt beim Öffnen nicht mehr, wenn Zwei-Faktor-Schutz und Passkeys nachgeladen werden. Klarix merkt sich dafür, welche Abschnitte bei dir erscheinen.

### Hilfe und Informationen
- ✨ **Neu:** In der Kopfleiste gibt es neben Fragezeichen und Handbuch ein i-Symbol. Es öffnet in den Einstellungen den Reiter „Hilfe und Info“ mit Version, Hilfe und Lizenzen. Die drei Knöpfe stehen getrennt nebeneinander.
- ✨ **Neu:** Zu jedem Release gehören jetzt auch die Quelltexte der Bestandteile unter GPL, LGPL und MPL, die in den Docker-Images stecken (zum Beispiel Linux-Pakete und die Bank-Bibliothek libfintx). Du findest diese Quellcode-Archive (…-sources.tar.gz) unter den Dateien des Releases auf GitHub.
- 🔄 **Geändert:** „Was ist neu“ zeigt nur noch die Neuerungen der Version, die gerade läuft. Wer Versionen übersprungen hat, findet die älteren Einträge hinter „Alle Änderungen anzeigen“.

### 🛠️ Für Admins

**Einrichtung**
- ✨ **Neu:** Docker Compose: Auf der Release-Seite liegen jetzt eine fertige Compose-Datei und eine Einstellungsdatei (klarix-compose.yaml und klarix.env.example). Sie starten Klarix, die PostgreSQL-Datenbank und eine automatische Datenbank-Sicherung alle 6 Stunden zusammen. Du trägst nur ein Datenbank-Passwort ein.
- ✨ **Neu:** Updates per Klick mit Docker Compose: Schaltest du den optionalen Updater ein, installierst du eine neue Version im Update-Fenster mit einem Klick, nach Passwort und, falls aktiv, Zwei-Faktor-Code. Der Updater legt eine geprüfte Sicherung der Datenbank an, startet die neue Version und prüft, dass sie läuft. Das dauert etwa 1 bis 3 Minuten, in denen Klarix nicht erreichbar ist; das Fenster zeigt jeden Schritt, auch nach dem Neuladen der Seite. Läuft gerade eine Bankabfrage, warnt dich Klarix vorher. Der Updater darf Docker auf deinem Rechner steuern und ist deshalb standardmäßig aus.
- ✨ **Neu:** Startet die neue Version nicht, kehrt Klarix von selbst zur alten Version zurück, mit den Daten aus der geprüften Sicherung von vor dem Update. Das Update-Fenster und die Karte „Updates“ sagen, was passiert ist; die Meldung lässt sich kopieren. Was du in der kurzen Zeit mit der neuen Version eingegeben hast, ist dann weg.
- ✨ **Neu:** Klarix und der Updater müssen mit derselben PUID und PGID laufen. Stimmt das nicht, startet der Updater nicht und nennt den Grund in seinem Protokoll. Das Update-Fenster zeigt dann die Schritte von Hand mit einem Hinweis auf dieses Protokoll, oder, wenn Klarix den gemeinsamen Ordner nicht lesen kann, einen eigenen Hinweis samt Befehl zum Kopieren. Änderst du PUID und PGID für beide gleich, übergibt Klarix den gemeinsamen Ordner beim nächsten Start von selbst an den neuen Benutzer.

**Verwaltung**
- ✨ **Neu:** Ganz oben in Einstellungen → „Hilfe und Info“ gibt es für Administratoren die Karte „Updates“: Sie zeigt den Stand, sucht auf Knopfdruck nach Updates und öffnet das Update-Fenster mit installierter und neuer Version, den Neuigkeiten und „Alle Änderungen anzeigen“. Kann Klarix nicht selbst aktualisieren, zeigt das Fenster die Schritte von Hand für deine Installation, mit Kopieren-Knöpfen.
- ✨ **Neu:** Das Aktivitätsprotokoll hält Updates fest: Update angefordert (mit Benutzer, Version und Kanal), installiert (mit Dauer und Sicherung), nicht installiert, fehlgeschlagen mit wiederhergestellter alter Version und fehlgeschlagen mit gescheiterter Wiederherstellung.
- 🔄 **Geändert:** Der Knopf „Updates“ in der Kopfleiste entfällt. Stattdessen zeigt ein Punkt am i-Symbol, dass ein Update bereitsteht. Ein Ring zeigt die laufende Installation, ein Warndreieck einen Fehler. Schlägt nur die automatische Suche fehl, bleibt das Symbol ruhig. Andere Benutzer sehen immer das einfache Symbol.
- 🔄 **Geändert:** Die Update-Suche stellst du in der App-Administration unter „System“ → „Updates“ nach Häufigkeit ein: beim Start und alle 12 Stunden, täglich, wöchentlich oder nur manuell. „Jetzt nach Updates suchen“ geht immer, auch bei „Nur manuell“. Den Kanal wählst du dort nicht mehr; er steht fest durch den Image-Tag und wird nur angezeigt. Hattest du die automatische Suche ausgeschaltet, steht sie danach auf „Nur manuell“.

### Allgemein
- 🔧 Mehrere kleine Fehler behoben.

## v2026.12.8.0.158 (α) · Docker

### Dashboard
- 🔄 **Geändert:** Die Kontostand-Kachel zeigt unter der großen Zahl jetzt laufende Stände wie in der Bank-App, jeweils als eigene Zeile: gebucht, inkl. vorgemerkt, inkl. anstehende Lastschriften und inkl. wiederkehrende. Nur die Zeilen, die es für dein Konto gibt, erscheinen.
- 🔄 **Geändert:** Die Kontoauswahl gibt es jetzt auch bei den Transaktionen und im Budget-Planer, und deine Wahl gilt auf allen drei Seiten und bleibt beim Neuladen erhalten. Beim ersten Mal ist das zuerst angelegte Konto gewählt, „Alle Konten“ steht immer als letzte Wahl. Bei den Transaktionen ersetzt sie den Filter „Konten“.

### Konten und Bankanbindung
- 🔧 **Behoben:** Meldet die Bank einen Umsatz zuerst als vorgemerkt und später als gebucht, bleibt er jetzt in der Liste und wird auf gebucht umgestellt. Vorher konnte er nach dem Abruf fehlen.

### Kategorien
- 🔧 **Behoben:** Hast du alle Zahlungsarten oder alle Kreditinstitute gelöscht, kommen sie nicht mehr von selbst zurück, sobald ein Administrator einen neuen Benutzer anlegt.

### Budget, Ziele und Schulden
- 🔄 **Geändert:** Im Budget-Planer zählen bei „Ausgegeben“ nur die Buchungen des gewählten Kontos. Die geplanten Beträge gelten unabhängig vom Konto.

### Oberfläche
- 🔄 **Geändert:** Die Seitenleiste ist eine flache Liste: Dashboard, Konten, Transaktionen, Budget-Planer, Sparziele, Kredite, Kategorien und Auffälligkeiten stehen als eigene Einträge untereinander, ohne Gruppe „Finanzen“. Die App-Administration (nur für Administratoren) ist unten angeheftet.
- 🔄 **Geändert:** Hell und Dunkel schaltest du jetzt mit einem beschrifteten Knopf unten in der Seitenleiste um. Aus dem Menü unter deinem Namen ist der Schalter entfallen.

### Anmeldung und Konto
- 🔄 **Geändert:** „Mein Konto“ heißt jetzt „Einstellungen“ und steht im Menü unter deinem Namen. In der Seitenleiste gibt es dafür keinen Eintrag mehr, und auch das Info-Symbol dort ist entfallen.
- 🔄 **Geändert:** Die Einstellungen sind neu geordnet: Reiter für Profil, Darstellung, Sicherheit sowie Hilfe und Info, in jedem Reiter die Abschnitte als Zeilen untereinander und mit eigenem Speichern-Knopf. Passwort, Zwei-Faktor-Schutz und Passkeys stehen gemeinsam unter Sicherheit. Der gewählte Reiter bleibt beim Neuladen erhalten.
- 🔄 **Geändert:** Der Abmelden-Knopf neben deinem Namen ist schon im Ruhezustand farbig sichtbar und nicht erst, wenn du mit der Maus darüberfährst.
- 🔧 **Behoben:** Das Menü unter deinem Namen wird nicht mehr am Rand abgeschnitten.
- 🔧 **Behoben:** Nach einem erfolgreichen Passwortwechsel stehen unter den geleerten Feldern keine roten Pflichtfeld-Hinweise mehr.

### Hilfe und Informationen
- 🔄 **Geändert:** Die Seite „Über Klarix“ ist jetzt der Reiter „Hilfe und Info“ in den Einstellungen. Dort findest du Version, „Neuigkeiten anzeigen“, den Link zum Projekt und die Lizenzliste, die zunächst eingeklappt ist. Alte Links auf die Seite führen dorthin.
- 🔄 **Geändert:** Das in Klarix eingebaute Handbuch hat ein ruhigeres Aussehen mit neutralen Farben, nutzt die ganze Breite, folgt deiner Wahl Hell oder Dunkel aus der App und markiert im Inhaltsverzeichnis das Kapitel, das du gerade liest. Das PDF bleibt, wie es war.
- 🔧 **Behoben:** Die Live-Hilfe erscheint beim ersten Besuch einer Seite jetzt gleich, sobald die Seite bereit ist, und nicht erst nach einigen Sekunden.

### 🛠️ Für Admins

**Einrichtung**
- 🔄 **Geändert:** Den Setup-Code für das erste Administratorkonto zeigt Klarix bis zur Einrichtung auch im Log an (bei Docker und Unraid im Container-Log), du musst die Datei nicht mehr suchen. Nach der Einrichtung ist er ungültig.
- 🔧 **Behoben:** Beim Start stehen keine harmlosen Warnungen zu Ports und zur Schlüsselablage mehr im Log.
- 🔧 **Behoben:** Die stille Erneuerung der Anmeldung (abgelaufenes Zugangstoken, zwei Browser-Tabs gleichzeitig) steht nicht mehr als Fehlermeldung im Log.

**Verwaltung**
- 🔧 **Behoben:** Beim Stoppen des Containers endet Klarix sauber, ohne Fehlermeldung und Fehler-Exitcode im Log.

**Benutzer**
- 🔧 **Behoben:** Einen neuen Benutzer anzulegen schlägt nicht mehr gelegentlich mit einem Serverfehler fehl. Geht es doch einmal schief, bleibt kein halb angelegtes Konto zurück.

### Allgemein
- 🔧 Mehrere kleine Fehler behoben.

## v2026.11.4.0.1078 (α) · Docker

- ✨ **Neu:** Klarix ist eine Haushaltsbuch-App, die du selbst betreibst: Sie holt deine Umsätze über FinTS direkt von deiner deutschen Bank ab, auch mit Freigabe in der Banking-App, ganz ohne Drittanbieter.
- ✨ **Neu:** Du ordnest die Buchungen in Kategorien, planst Budgets, Sparziele und Kredite und behältst alles auf einem Dashboard im Blick; mehrere Benutzer melden sich mit Passwort, Authenticator-App, Sicherheitsschlüssel oder Passkey an, in Hell oder Dunkel und auf Deutsch oder Englisch.
- ✨ **Neu:** Klarix hieß bisher Fluxo: Bestehende Installationen laufen nach dem Update weiter, Daten, Konten und Anmeldungen bleiben, nur der Name ist neu.

### 🛠️ Für Admins

- ✨ **Neu:** Klarix braucht eine PostgreSQL-Datenbank und hinter einem Reverse Proxy die Einstellungen ALLOWED_HOSTS und TRUSTED_PROXIES; bei einer bestehenden Fluxo-Installation tauschst du nur das Image (auf Unraid das Feld „Repository“) und behältst deinen Datenordner, sonst entsteht ein leerer Ordner mit neuen Schlüsseln.
