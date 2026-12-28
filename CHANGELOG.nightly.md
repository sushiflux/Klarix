# Changelog – Nightly (α)

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

What is new in the nightly builds of Klarix, newest first, grouped by area: ✨ New · 🔄 Change · 🔧 Fix · 🔒 Security · 🗑️ Removed · ⚠️ Deprecated.

## v2026.12.26.6.1648 (α) · Docker

### 🛠️ For admins

**Administration**
- 🔧 **Fix:** In the app administration under "System", the button "Clear cache" stays at the left edge again and no longer jumps when a message appears.

## v2026.12.23.8.135 (α) · Docker

### Interface
- 🔄 **Change:** Every section in the sidebar has an icon in its own color. This way you find it faster, even when the sidebar is collapsed.

## v2026.12.21.8.2102 (α) · Docker

### Dashboard
- ✨ **New:** "Expenses by category" has two new views: "Columns" shows all categories side by side, "Trend" shows how the eight largest categories develop over the chosen period. In the legend you hide and show single lines.
- ✨ **New:** "Income vs. expenses" has two new views: "Difference" shows for each month what is left over or missing. "Saved" adds these amounts up over the chosen period.
- 🔄 **Change:** The chart "Income vs. expenses" is larger. The latest transactions take up less space for it.

### Interface
- 🔄 **Change:** The user menu at the top right is simpler: you switch the language directly in one row, and "Sign out" only turns red when you point at it with the mouse.

## v2026.12.20.8.2498 (α) · Docker

### Dashboard
- 🔄 **Change:** "Expenses by category" shows every booking under its most specific category. Bookings on "Rewe" appear as "Rewe" and no longer in the total of "Groceries". The main category is shown in small print below.
- 🔄 **Change:** The expenses by category have more room and show all categories at once instead of only the five largest. The latest transactions are now below "Income vs. expenses", the period is above both.

### Transactions
- 🔄 **Change:** You now open the calendar of recurring transactions with the clearly visible button "Show calendar".
- 🔄 **Change:** The buttons in every row are colored: recurring and more actions in the accent color, the X that dismisses a suggestion in red.

### Interface
- ✨ **New:** Under "Settings", "Appearance" you choose the text size: Normal, Large, Very large or Huge. The whole interface grows with it. The setting only applies to the device on which you choose it.
- 🔄 **Change:** Small texts are larger and easier to read everywhere.

## v2026.12.19.9.656 (α) · Docker

### Categories
- 🔄 **Change:** New categories get a different color from the whole color range each time instead of always the same one. This also applies to new payment methods, lenders, savings goals and debts. You can still change the color yourself.

### Interface
- 🔄 **Change:** The dark theme is lighter: background, sidebar and cards are no longer almost black, in "Classic" and in "Light". Red texts are easier to read in "Classic".

### General
- 🔒 Security updates of the components used.

## v2026.12.18.0.294 (α) · Docker

### Interface
- 🔄 **Change:** The red button for deleting or closing now forms the top-right corner of cards, dialogs and windows itself, with no gap next to it. In dialogs it ends exactly on the line under the title.
- 🔄 **Change:** In the "Light" design, delete buttons in dark mode are now a strong red with white text instead of light pink. Red texts and amounts stay easy to read.

### General
- 🔒 Security updates of the components used.

## v2026.12.15.0.14 (α) · Windows, Docker

### Accounts and bank sync
- ✨ **New:** In the Windows program, your data stays on your PC, in a folder only for your Windows account. It is also kept when you uninstall. The saved bank PINs are tied to your Windows account: a copy of the folder on another PC or under another Windows account cannot read them, and there you enter the PINs again.

### Interface
- ✨ **New:** The Windows program has its own window: the Klarix top bar is also the title bar, with the buttons for minimise, maximise and close on the right. Closing ends the program. Klarix runs only once; a second start brings the open window to the front. Klarix remembers the size and position of the window. Links to other sites and the manual open in your browser.
- ✨ **New:** If the Windows program cannot start or something fails, a window of its own shows a code and an explanation of what you can do. With "Copy" you take over the whole message.

### Sign-in and account
- ✨ **New:** In the Windows program, several people sign in as with Docker and Unraid: each has an account of their own with their own data, with a password and, if you like, two-factor sign-in. If another Windows account signs in on the same PC, it gets its own Klarix with its own data and users.
- 🔄 **Change:** Passkeys and security keys do not work in the Windows program. The sign-in button and adding them are missing there. If your account has only a passkey as its second factor, Klarix does not allow the sign-in in the program and explains how to go on: sign in in the browser and also set up an authenticator app, or ask the administrator to reset the two-factor sign-in. As long as a passkey is still saved, the authenticator app cannot be switched off in the program. You can remove the saved passkeys there.
- 🔧 **Fix:** In the settings, the profile fields and the Save button are locked until the saved values are loaded. Before, a quick save could overwrite the saved values with empty ones, for example an empty name or an empty e-mail address. In the app administration, the same applies to the cards that change the shared settings.

### 🛠️ For admins

**Setup**
- ✨ **New:** Klarix is now available as a program for Windows 11, next to Docker and Unraid. You install it without administrator rights with a setup, it has a window of its own, and you need neither a browser nor Docker nor a server. The program runs only on this PC. The setup is not signed yet: Windows warns you at the first start ("Windows protected your PC"), you click "More info" and then "Run anyway". If Windows' Smart App Control is switched on, it does not let the setup start at all.
- ✨ **New:** At the first start of the Windows program, you create the first account in the window. It becomes administrator. You do not need a setup code there.
- ✨ **New:** If the data folder is on a network share or on Unraid's user shares (/mnt/user), Klarix warns you in the log and in the app administration on the "Server" tab, because the database file needs a local drive. On Unraid, use a path like /mnt/cache/appdata/klarix for it.
- 🔄 **Change:** Klarix no longer needs a PostgreSQL database. All data is in one single file (klarix.db) in the data folder, which Klarix creates itself at the first start. With Docker and Unraid, the database container, the database password and the database fields are therefore gone. The Windows program uses the same file.
- 🔄 **Change:** If you have run Klarix with PostgreSQL so far, Klarix copies your data into the new file by itself at the first start of the new version and checks the copy: the rows and the content of every table are compared. Only when everything matches is it used. Your PostgreSQL database is never emptied, never deleted and keeps its data; it stays as a fallback. Leave the previous database settings in place until after the move and remove them only when everything is correct. If they are missing beforehand, Klarix does not start with an empty database but stops with a message. The first start takes longer because of the copy. If the move fails, the PostgreSQL database stays unchanged, and the next start tries again.
- 🔄 **Change:** Docker Compose: the new Compose file on the release page starts only Klarix (and, if you want, the updater), without PostgreSQL and without a database password. Switch the files in this order: first update Klarix with your previous Compose file, wait until the move of the data is finished, and only then replace the Compose file. If you replace it earlier, Klarix does not find its data and does not start.
- 🔄 **Change:** Unraid: the template no longer needs any database settings. The old database fields are now called "Old PostgreSQL", are optional and only meant for the move. The default path for "App Data" is now /mnt/cache/appdata/klarix, because the file must be on a local drive. New is the optional field "Backups" for a backup folder of your own, for example on the array. An existing installation keeps its path when updating.
- 🔄 **Change:** Updates by one click with Docker Compose now work with the database file: the updater backs it up and checks it before the update and restores it if an update fails. For this, the backup folder needs twice the size of the database as free space. If there is not enough space, the updater stops without changing anything and names the location in its message. If Klarix later reports that the updater is outdated, update it with "docker compose pull updater".

**Administration**
- ✨ **New:** Klarix now backs up its database by itself: shortly after every start, then every 6 hours and before every update of the database. Every backup is checked, and only one is kept if the data has changed. On the "Server" tab of the app administration (in the Windows program "Program") you see the backups and create one by hand at any time with "Back up now". The activity log records it. The former backup container of Docker Compose is gone. Also copy the backups to another drive, because otherwise they are on the same computer.
- ✨ **New:** In the Windows program, Klarix looks for updates by itself, downloads them in the background and checks them. You keep working meanwhile. When an update is ready, the i symbol shows it. You then choose "Restart now" or "Install on exit". Before installing, Klarix asks for your password (and, if set up, your two-factor code) and makes a backup of the database. If the backup fails, nothing is installed. Klarix never installs an older version. The channel (Release or Nightly) is set by the setup you installed. You set how often Klarix looks as before.
- ✨ **New:** In the Windows program, the app administration has the "Program" tab instead of "Server". There you find the update card, the "Start with Windows" switch and the folder with your data, which you can open directly. "Start with Windows" is off by default. If you switch it on, Klarix starts minimised in the taskbar when you sign in.
- 🔄 **Change:** You restore a backup like this now: with Docker Compose and Unraid with the "restore" command in a one-off container, in the Windows program by swapping the file by hand. The command checks the backup first and refuses it with a clear message if it is damaged, comes from a newer Klarix version or has the helper file of a running database next to it. Klarix must be stopped for this, and the previous state is put aside first so that you have a way back.
- 🔄 **Change:** On the "Server" tab of the app administration, the "Database" card now shows the file, its location, size and last backup. If you took over data from PostgreSQL, it says how many tables and rows were taken over after checking and that you can remove the old database settings. The display for connections, cache hit rate and the like is gone. The move is also in the activity log as "Database taken over".

### General
- 🔧 Several small bugs fixed.

## v2026.12.13.0.80 (α) · Docker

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

## v2026.12.26.6.1648 (α) · Docker

### 🛠️ Für Admins

**Verwaltung**
- 🔧 **Behoben:** In der App-Administration unter „System“ steht der Knopf „Zwischenspeicher leeren“ wieder fest am linken Rand und springt nicht mehr, wenn eine Meldung erscheint.

## v2026.12.23.8.135 (α) · Docker

### Oberfläche
- 🔄 **Geändert:** In der Seitenleiste hat jeder Bereich ein Symbol in eigener Farbe. So findest du ihn schneller, auch wenn die Leiste eingeklappt ist.

## v2026.12.21.8.2102 (α) · Docker

### Dashboard
- ✨ **Neu:** „Ausgaben nach Kategorie“ hat zwei neue Ansichten: „Säulen“ zeigt alle Kategorien nebeneinander, „Verlauf“ zeigt, wie sich die acht größten Kategorien im gewählten Zeitraum entwickeln. In der Legende blendest du einzelne Linien aus und ein.
- ✨ **Neu:** „Einnahmen vs. Ausgaben“ hat zwei neue Ansichten: „Differenz“ zeigt für jeden Monat, was übrig bleibt oder fehlt. „Angespart“ zählt diese Beträge über den gewählten Zeitraum zusammen.
- 🔄 **Geändert:** Das Diagramm „Einnahmen vs. Ausgaben“ ist größer. Die letzten Transaktionen brauchen dafür weniger Platz.

### Oberfläche
- 🔄 **Geändert:** Das Benutzermenü oben rechts ist schlichter: Die Sprache wechselst du direkt in einer Zeile, und „Abmelden“ wird erst rot, wenn du mit der Maus darauf zeigst.

## v2026.12.20.8.2498 (α) · Docker

### Dashboard
- 🔄 **Geändert:** „Ausgaben nach Kategorie“ zeigt jede Buchung unter ihrer genauesten Kategorie. Buchungen auf „Rewe“ stehen als „Rewe“ da und nicht mehr in der Summe von „Lebensmittel“. Die Hauptkategorie steht klein darunter.
- 🔄 **Geändert:** Die Ausgaben nach Kategorie haben mehr Platz und zeigen alle Kategorien auf einmal statt nur der fünf größten. Die letzten Transaktionen stehen jetzt unter „Einnahmen vs. Ausgaben“, der Zeitraum darüber.

### Transaktionen
- 🔄 **Geändert:** Den Kalender der wiederkehrenden Buchungen klappst du jetzt mit dem gut sichtbaren Knopf „Kalender anzeigen“ auf.
- 🔄 **Geändert:** Die Knöpfe in jeder Zeile sind farbig: Wiederholung und weitere Aktionen in der Akzentfarbe, das X zum Verwerfen eines Vorschlags in Rot.

### Oberfläche
- ✨ **Neu:** Unter „Einstellungen“, „Darstellung“ wählst du die Schriftgröße: Normal, Groß, Sehr groß oder Riesig. Die ganze Oberfläche wächst mit. Die Einstellung gilt nur für das Gerät, an dem du sie wählst.
- 🔄 **Geändert:** Kleine Texte sind überall größer und besser lesbar.

## v2026.12.19.9.656 (α) · Docker

### Kategorien
- 🔄 **Geändert:** Neue Kategorien bekommen jedes Mal eine andere Farbe aus dem ganzen Farbspektrum statt immer derselben. Das gilt auch für neue Zahlungsarten, Kreditinstitute, Sparziele und Kredite. Du kannst die Farbe weiterhin selbst ändern.

### Oberfläche
- 🔄 **Geändert:** Das dunkle Design ist heller: Hintergrund, Seitenleiste und Karten sind nicht mehr fast schwarz, in „Klassisch“ und in „Leicht“. Rote Texte sind in „Klassisch“ besser lesbar.

### Allgemein
- 🔒 Sicherheitsupdates der verwendeten Komponenten.

## v2026.12.18.0.294 (α) · Docker

### Oberfläche
- 🔄 **Geändert:** Der rote Knopf zum Löschen oder Schließen bildet jetzt selbst die obere rechte Ecke von Karten, Dialogen und Fenstern, ohne Lücke daneben. In Dialogen schließt er genau mit der Linie unter dem Titel ab.
- 🔄 **Geändert:** Im Design „Leicht“ sind Löschen-Knöpfe im dunklen Modus jetzt kräftig rot mit weißer Schrift statt hellrosa. Rote Texte und Beträge bleiben gut lesbar.

### Allgemein
- 🔒 Sicherheitsupdates der verwendeten Komponenten.

## v2026.12.15.0.14 (α) · Windows, Docker

### Konten und Bankanbindung
- ✨ **Neu:** Im Windows-Programm bleiben deine Daten auf deinem PC, in einem Ordner nur für dein Windows-Konto. Auch beim Deinstallieren bleiben sie erhalten. Die gespeicherten Bank-PINs sind an dein Windows-Konto gebunden: Eine Kopie des Ordners auf einem anderen PC oder unter einem anderen Windows-Konto kann sie nicht lesen, dort gibst du die PINs neu ein.

### Oberfläche
- ✨ **Neu:** Das Windows-Programm hat ein eigenes Fenster: Die Kopfleiste von Klarix ist zugleich die Titelleiste, rechts mit den Knöpfen für Minimieren, Maximieren und Schließen. Schließen beendet das Programm. Klarix läuft nur einmal, ein zweiter Start holt das offene Fenster nach vorn. Größe und Ort des Fensters merkt sich Klarix. Links zu fremden Seiten und das Handbuch öffnen sich in deinem Browser.
- ✨ **Neu:** Kann das Windows-Programm nicht starten oder fällt etwas aus, zeigt ein eigenes Fenster einen Code und eine Erklärung, was du tun kannst. Mit „Kopieren“ übernimmst du die ganze Meldung.

### Anmeldung und Konto
- ✨ **Neu:** Im Windows-Programm melden sich mehrere Personen an wie bei Docker und Unraid: Jede hat ein eigenes Konto mit eigenen Daten, mit Passwort und auf Wunsch Zwei-Faktor-Anmeldung. Meldet sich ein anderes Windows-Konto am selben PC an, bekommt es sein eigenes Klarix mit eigenen Daten und Benutzern.
- 🔄 **Geändert:** Passkeys und Sicherheitsschlüssel funktionieren im Windows-Programm nicht. Dort fehlen der Anmelde-Knopf und das Hinzufügen. Hat dein Konto nur einen Passkey als zweiten Faktor, lässt Klarix die Anmeldung im Programm nicht zu und erklärt, wie es weitergeht: im Browser anmelden und zusätzlich eine Authenticator-App einrichten oder den Administrator bitten, die Zwei-Faktor-Anmeldung zurückzusetzen. Solange noch ein Passkey gespeichert ist, lässt sich die Authenticator-App im Programm nicht ausschalten. Du kannst die gespeicherten Passkeys dort entfernen.
- 🔧 **Behoben:** In den Einstellungen sind Profil-Felder und Speichern-Knopf gesperrt, bis die gespeicherten Werte geladen sind. Vorher konnte ein schnelles Speichern leere Werte, zum Beispiel einen leeren Namen oder eine leere E-Mail-Adresse, über die gespeicherten schreiben. In der App-Administration gilt das Gleiche für die Karten, die die gemeinsamen Einstellungen ändern.

### 🛠️ Für Admins

**Einrichtung**
- ✨ **Neu:** Klarix gibt es jetzt als Programm für Windows 11, neben Docker und Unraid. Du installierst es ohne Administratorrechte mit einem Setup, es hat ein eigenes Fenster, und du brauchst weder Browser noch Docker noch einen Server. Das Programm läuft nur auf diesem PC. Das Setup ist noch nicht signiert: Windows warnt beim ersten Start („Der Computer wurde durch Windows geschützt“), du klickst auf „Weitere Informationen“ und dann auf „Trotzdem ausführen“. Ist die Intelligente App-Steuerung von Windows eingeschaltet, lässt sie das Setup gar nicht erst starten.
- ✨ **Neu:** Beim ersten Start des Windows-Programms legst du im Fenster das erste Konto an. Es wird Administrator. Einen Setup-Code brauchst du dort nicht.
- ✨ **Neu:** Liegt der Datenordner auf einer Netzfreigabe oder auf Unraids Benutzerfreigaben (/mnt/user), warnt Klarix im Log und in der App-Administration auf dem Reiter „Server“, weil die Datenbankdatei ein lokales Laufwerk braucht. Bei Unraid nimmst du dafür einen Pfad wie /mnt/cache/appdata/klarix.
- 🔄 **Geändert:** Klarix braucht keine PostgreSQL-Datenbank mehr. Alle Daten liegen in einer einzigen Datei (klarix.db) im Datenordner, die Klarix beim ersten Start selbst anlegt. Bei Docker und Unraid entfallen damit der Datenbank-Container, das Datenbank-Passwort und die Datenbank-Felder. Das Windows-Programm nutzt dieselbe Datei.
- 🔄 **Geändert:** Hast du Klarix bisher mit PostgreSQL betrieben, kopiert Klarix deine Daten beim ersten Start der neuen Version von selbst in die neue Datei und prüft die Kopie: Zeilen und Inhalt jeder Tabelle werden verglichen. Erst wenn alles stimmt, wird sie benutzt. Deine PostgreSQL-Datenbank wird dabei nie geleert, nie gelöscht und behält ihre Daten, sie bleibt als Rückfall liegen. Lass die bisherigen Datenbank-Angaben bis nach dem Umzug stehen und entferne sie erst, wenn alles stimmt. Fehlen sie vorher, startet Klarix nicht mit einer leeren Datenbank, sondern bricht mit einer Meldung ab. Der erste Start dauert wegen der Kopie länger. Scheitert der Umzug, bleibt die PostgreSQL-Datenbank unverändert, und der nächste Start versucht es erneut.
- 🔄 **Geändert:** Docker Compose: Die neue Compose-Datei auf der Release-Seite startet nur noch Klarix (und auf Wunsch den Updater), ohne PostgreSQL und ohne Datenbank-Passwort. Wechsle die Dateien in dieser Reihenfolge: Aktualisiere Klarix zuerst mit deiner bisherigen Compose-Datei, warte, bis der Umzug der Daten fertig ist, und tausche danach erst die Compose-Datei aus. Tauschst du sie vorher, findet Klarix seine Daten nicht und startet nicht.
- 🔄 **Geändert:** Unraid: Die Vorlage braucht keine Datenbank-Angaben mehr. Die alten Datenbank-Felder heißen jetzt „Old PostgreSQL“, sind optional und nur für den Umzug gedacht. Der Standardpfad bei „App Data“ ist jetzt /mnt/cache/appdata/klarix, weil die Datei auf einem lokalen Laufwerk liegen muss. Neu ist das optionale Feld „Backups“ für einen eigenen Sicherungsordner, zum Beispiel auf dem Array. Eine bestehende Installation behält beim Update ihren Pfad.
- 🔄 **Geändert:** Updates per Klick mit Docker Compose arbeiten jetzt mit der Datenbankdatei: Der Updater sichert und prüft sie vor dem Update und stellt sie bei einem fehlgeschlagenen Update wieder her. Dafür braucht der Sicherungsordner das Doppelte der Datenbankgröße als freien Platz. Reicht der Platz nicht, bricht der Updater ab, ohne etwas zu ändern, und nennt den Ort in der Meldung. Meldet Klarix später, der Updater sei veraltet, aktualisiere ihn mit „docker compose pull updater“.

**Verwaltung**
- ✨ **Neu:** Klarix sichert seine Datenbank jetzt selbst: kurz nach jedem Start, danach alle 6 Stunden und vor jeder Aktualisierung der Datenbank. Jede Sicherung wird geprüft, und es bleibt nur eine, wenn sich die Daten geändert haben. Auf dem Reiter „Server“ der App-Administration (im Windows-Programm „Programm“) siehst du die Sicherungen und legst mit „Jetzt sichern“ jederzeit eine von Hand an. Das Aktivitätsprotokoll hält das fest. Der bisherige Sicherungs-Container von Docker Compose entfällt. Kopiere die Sicherungen zusätzlich auf einen anderen Datenträger, denn sie liegen sonst auf demselben Rechner.
- ✨ **Neu:** Im Windows-Programm sucht Klarix selbst nach Updates, lädt sie im Hintergrund herunter und prüft sie. Du arbeitest währenddessen weiter. Ist ein Update bereit, zeigt das Info-Symbol es an. Du wählst dann „Jetzt neu starten“ oder „Beim Beenden installieren“. Vor dem Installieren fragt Klarix dein Passwort (und, falls eingerichtet, deinen Zwei-Faktor-Code) und legt eine Sicherung der Datenbank an. Schlägt die Sicherung fehl, wird nichts installiert. Klarix installiert nie eine ältere Version. Den Kanal (Release oder Nightly) legt das Setup fest, das du installiert hast. Wie oft Klarix sucht, stellst du wie bisher ein.
- ✨ **Neu:** Im Windows-Programm hat die App-Administration den Reiter „Programm“ statt „Server“. Dort findest du die Update-Karte, den Schalter „Mit Windows starten“ und den Ordner mit deinen Daten, den du direkt öffnen kannst. „Mit Windows starten“ ist ab Werk aus. Schaltest du es ein, startet Klarix beim Anmelden minimiert in der Taskleiste.
- 🔄 **Geändert:** Eine Sicherung spielst du jetzt so zurück: bei Docker Compose und Unraid mit dem Befehl „restore“ in einem einmaligen Container, im Windows-Programm, indem du die Datei von Hand tauschst. Der Befehl prüft die Sicherung vorher und lehnt sie mit klarer Meldung ab, wenn sie beschädigt ist, von einer neueren Klarix-Version stammt oder die Hilfsdatei einer laufenden Datenbank neben sich hat. Klarix muss dazu angehalten sein, und der bisherige Stand wird vorher zur Seite gelegt, damit du einen Weg zurück hast.
- 🔄 **Geändert:** Auf dem Reiter „Server“ der App-Administration zeigt die Karte „Datenbank“ jetzt die Datei, ihren Speicherort, Größe und letzte Sicherung. Hast du Daten aus PostgreSQL übernommen, steht dort, wie viele Tabellen und Zeilen geprüft übernommen wurden und dass du die alten Datenbank-Angaben entfernen kannst. Die Anzeige für Verbindungen, Cache-Trefferquote und Ähnliches entfällt. Der Umzug steht auch im Aktivitätsprotokoll als „Datenbank übernommen“.

### Allgemein
- 🔧 Mehrere kleine Fehler behoben.

## v2026.12.13.0.80 (α) · Docker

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
