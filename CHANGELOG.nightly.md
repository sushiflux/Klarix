# Changelog – Nightly (α)

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

What is new in the nightly builds of Klarix, newest first, grouped by area: ✨ New · 🔄 Change · 🔧 Fix · 🔒 Security · 🗑️ Removed · ⚠️ Deprecated.

## v2026.11.5.0.459 (α) · Docker

### 🛠️ For admins

**Setup**
- 🔄 **Change:** Until the setup is done, Klarix also shows the setup code for the first administrator account in its log (with Docker and Unraid in the container log), so you no longer have to look for the file. After the setup it is no longer valid.
- 🔧 **Fix:** The log no longer shows harmless warnings about ports and key storage at startup.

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

## v2026.11.5.0.459 (α) · Docker

### 🛠️ Für Admins

**Einrichtung**
- 🔄 **Geändert:** Den Setup-Code für das erste Administratorkonto zeigt Klarix bis zur Einrichtung auch im Log an (bei Docker und Unraid im Container-Log), du musst die Datei nicht mehr suchen. Nach der Einrichtung ist er ungültig.
- 🔧 **Behoben:** Beim Start stehen keine harmlosen Warnungen zu Ports und zur Schlüsselablage mehr im Log.

## v2026.11.4.0.1078 (α) · Docker

- ✨ **Neu:** Klarix ist eine Haushaltsbuch-App, die du selbst betreibst: Sie holt deine Umsätze über FinTS direkt von deiner deutschen Bank ab, auch mit Freigabe in der Banking-App, ganz ohne Drittanbieter.
- ✨ **Neu:** Du ordnest die Buchungen in Kategorien, planst Budgets, Sparziele und Kredite und behältst alles auf einem Dashboard im Blick; mehrere Benutzer melden sich mit Passwort, Authenticator-App, Sicherheitsschlüssel oder Passkey an, in Hell oder Dunkel und auf Deutsch oder Englisch.
- ✨ **Neu:** Klarix hieß bisher Fluxo: Bestehende Installationen laufen nach dem Update weiter, Daten, Konten und Anmeldungen bleiben, nur der Name ist neu.

### 🛠️ Für Admins

- ✨ **Neu:** Klarix braucht eine PostgreSQL-Datenbank und hinter einem Reverse Proxy die Einstellungen ALLOWED_HOSTS und TRUSTED_PROXIES; bei einer bestehenden Fluxo-Installation tauschst du nur das Image (auf Unraid das Feld „Repository“) und behältst deinen Datenordner, sonst entsteht ein leerer Ordner mit neuen Schlüsseln.
