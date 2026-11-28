# Changelog

**[English](#english) · [Deutsch](#deutsch)**

---

<a id="english"></a>
## English

What changes for you in a Klarix release, grouped by area: ✨ New · 🔄 Change · 🔧 Fix · 🔒 Security · 🗑️ Removed · ⚠️ Deprecated.

## v2026.8.26.38

### Dashboard
- 🔄 **Change:** The dashboard has a fixed, clearer layout with key figures, a combined analysis card and the latest transactions.

### Accounts and bank sync
- ✨ **New:** Over 2,700 German banks can be searched by name or routing number instead of a handful of well-known ones.
- 🔧 **Fix:** Setting up an account asks for confirmation in your banking app only once in the usual case instead of twice.

### Transactions
- ✨ **New:** Recurring transactions are back, now as a calendar above the transaction list. A synced bank transaction can be marked as monthly recurring with one click.
- 🔧 **Fix:** The recurring transactions no longer fail to load, which had also made real transactions look as if they had disappeared.
- 🔧 **Fix:** Bookings on the same day keep a stable order in the transaction list.

### Categories
- ✨ **New:** Category icons are searchable. Over 2,100 icons are offered, with suggestions based on the category name.

### Sign-in and account
- 🔒 **Security:** Two-factor authentication (TOTP) can be switched on per user.
- 🔒 **Security:** Security keys and passkeys can be used as an additional or a password-free sign-in.
- 🔒 **Security:** Repeated failed sign-in attempts are blocked for a while.

### 🛠️ For admins

**Setup**
- ✨ **New:** The very first start shows a setup screen for the first administrator account instead of a preset default sign-in.

**Administration**
- ✨ **New:** Server, Users, Settings and Activity log appear in the normal sidebar as soon as you are an administrator.

**Users**
- 🔄 **Change:** There are only two roles now: "User" and "Administrator".
- 🔧 **Fix:** Administrators can reach their own profile settings again.

## v2026.8.25.30

### Accounts and bank sync
- 🔧 **Fix:** Setting up a bank account no longer asks twice for confirmation in your banking app. The balance is read from the same transaction download.

## v2026.8.21.27

### Accounts and bank sync
- ✨ **New:** Joint accounts work with FinTS and synchronise real bank transactions.
- 🔧 **Fix:** Fetching transactions no longer fails at some banks because of a wrong date.

### Transactions
- 🗑️ **Removed:** Manual CSV import and manual entry of transactions. Fluxo works with live bank data only, all transactions come directly from the bank.

## v2026.8.20.16

### Accounts and bank sync
- ✨ **New:** The account overview shows the last sync and the number of newly imported transactions.
- 🔄 **Change:** The bank sync reports the actual current balance reliably.

### Transactions
- ✨ **New:** Transactions that are not booked yet are recognised and marked as "pending".
- 🔄 **Change:** The transactions page loads in under one second instead of sometimes over fifty.
- 🔄 **Change:** Timestamps show the correct time everywhere.
- 🔧 **Fix:** CSV import and bank sync could create transactions twice.

## v2026.8.17.6

✨ **New:** Fluxo is a household budget app you run yourself. It connects directly to your German bank over FinTS, so your transactions arrive without a third-party service. You sort them into categories, plan budgets, savings goals and debts, and follow everything on a dashboard.

---

<a id="deutsch"></a>
## Deutsch

Was sich in einem Klarix-Release für dich ändert, nach Bereichen gruppiert: ✨ Neu · 🔄 Geändert · 🔧 Behoben · 🔒 Sicherheit · 🗑️ Entfernt · ⚠️ Veraltet.

## v2026.8.26.38

### Dashboard
- 🔄 **Geändert:** Das Dashboard hat ein festes, übersichtlicheres Layout mit Kennzahlen, einer kombinierten Analyse-Karte und den letzten Transaktionen.

### Konten und Bankanbindung
- ✨ **Neu:** Über 2700 deutsche Kreditinstitute lassen sich nach Name oder BLZ suchen statt nur eine Handvoll bekannter Banken.
- 🔧 **Behoben:** Beim Einrichten eines Kontos musst du in der Banking-App im Regelfall nur noch einmal bestätigen statt zweimal.

### Transaktionen
- ✨ **Neu:** Wiederkehrende Transaktionen sind zurück, jetzt als Kalender über der Transaktionsliste. Eine synchronisierte Banktransaktion lässt sich mit einem Klick als monatlich wiederkehrend markieren.
- 🔧 **Behoben:** Die wiederkehrenden Transaktionen laden wieder fehlerfrei. Der Fehler hatte außerdem echte Transaktionen scheinbar verschwinden lassen.
- 🔧 **Behoben:** Buchungen vom selben Tag behalten in der Transaktionsliste eine stabile Reihenfolge.

### Kategorien
- ✨ **Neu:** Kategorie-Icons sind durchsuchbar. Über 2100 Icons stehen zur Auswahl, mit Vorschlägen passend zum Kategorienamen.

### Anmeldung und Konto
- 🔒 **Sicherheit:** Die Zwei-Faktor-Authentifizierung (TOTP) lässt sich pro Benutzer einschalten.
- 🔒 **Sicherheit:** Sicherheitsschlüssel und Passkeys können als zusätzliche oder passwortlose Anmeldung genutzt werden.
- 🔒 **Sicherheit:** Wiederholte fehlgeschlagene Anmeldeversuche werden für eine Weile gesperrt.

### 🛠️ Für Admins

**Einrichtung**
- ✨ **Neu:** Der allererste Start zeigt einen Einrichtungsbildschirm für das erste Administratorkonto statt einer voreingestellten Standard-Anmeldung.

**Verwaltung**
- ✨ **Neu:** Server, Benutzer, Einstellungen und Aktivitätslog erscheinen in der normalen Seitenleiste, sobald du Administrator bist.

**Benutzer**
- 🔄 **Geändert:** Es gibt nur noch die zwei Rollen „Benutzer“ und „Administrator“.
- 🔧 **Behoben:** Administratoren erreichen ihre eigenen Profil-Einstellungen wieder.

## v2026.8.25.30

### Konten und Bankanbindung
- 🔧 **Behoben:** Beim Einrichten eines Bankkontos musst du in der Banking-App nicht mehr zweimal bestätigen. Der Saldo wird aus demselben Umsatzabruf gelesen.

## v2026.8.21.27

### Konten und Bankanbindung
- ✨ **Neu:** Gemeinschaftskonten funktionieren mit FinTS und synchronisieren echte Bankumsätze.
- 🔧 **Behoben:** Der Umsatzabruf schlägt bei manchen Banken nicht mehr wegen eines falschen Datums fehl.

### Transaktionen
- 🗑️ **Entfernt:** Manueller CSV-Import und manuelle Erfassung von Transaktionen. Fluxo arbeitet nur mit Live-Bankdaten, alle Umsätze kommen direkt von der Bank.

## v2026.8.20.16

### Konten und Bankanbindung
- ✨ **Neu:** Die Konten-Übersicht zeigt den letzten Sync und die Zahl neu importierter Transaktionen.
- 🔄 **Geändert:** Der Bank-Sync liefert zuverlässig den tatsächlich aktuellen Kontostand.

### Transaktionen
- ✨ **Neu:** Noch nicht gebuchte Umsätze werden erkannt und als „vorgemerkt“ markiert.
- 🔄 **Geändert:** Die Transaktionsseite lädt in unter einer Sekunde statt teils über fünfzig.
- 🔄 **Geändert:** Zeitstempel zeigen überall die korrekte Uhrzeit.
- 🔧 **Behoben:** CSV-Import und Bank-Sync konnten Transaktionen doppelt anlegen.

## v2026.8.17.6

✨ **Neu:** Fluxo ist eine Haushaltsbuch-App, die du selbst betreibst. Sie verbindet sich über FinTS direkt mit deiner deutschen Bank, deine Umsätze kommen also ohne Drittanbieter an. Du sortierst sie in Kategorien, planst Budgets, Sparziele und Schulden und behältst alles auf einem Dashboard im Blick.
