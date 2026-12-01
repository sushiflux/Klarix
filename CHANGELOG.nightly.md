# Changelog – Nightly (α)

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

What is new in the nightly builds of Klarix, newest first, grouped by area: ✨ New · 🔄 Change · 🔧 Fix · 🔒 Security · 🗑️ Removed · ⚠️ Deprecated.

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
