---
title: Klarix
subtitle: Handbuch
tagline: Dein Haushaltsbuch auf deinem eigenen Server – so richtest du Klarix ein und nutzt es im Alltag.
version: auto
date: auto
status: Entwurf zum nächsten Release
copyright: © 2026 SushiFlux
lang: de
---

# 1 Was Klarix für dich tut {#start}

Klarix ist ein **Haushaltsbuch**, das du selbst betreibst. Es läuft auf einem eigenen Server – zum Beispiel einem kleinen Heimserver (NAS) oder einem Rechner im Büro – und du öffnest es im Browser.

Das kann Klarix:

- **Bank direkt anbinden:** Klarix holt deine Umsätze selbst bei deiner deutschen Bank ab. Dafür nutzt es **FinTS** (eine Schnittstelle, über die Banken ihre Konten für Programme öffnen). Es ist kein Zwischenanbieter beteiligt.
- **Umsätze sortieren:** Jede Buchung bekommt eine Kategorie, zum Beispiel „Lebensmittel“ oder „Wohnen“.
- **Planen:** Du legst Monatsbudgets fest, verfolgst Sparziele und behältst Kredite im Blick.
- **Auswerten:** Das Dashboard zeigt Kontostand, Einnahmen, Ausgaben und Diagramme.
- **Auffälliges finden:** Klarix meldet ungewöhnlich hohe Ausgaben und Abos, die teurer geworden sind.
- **Mit mehreren Personen nutzen:** Jede Person hat ein eigenes Konto mit eigenen Daten. Du kannst sie mit Passwort, Authenticator-Code oder Passkey schützen.

Deine Daten bleiben auf deinem Server. Klarix schickt sie nicht an Dritte (Kapitel {{chapter:privacy}}).

> [!HINWEIS] Dieses Handbuch beschreibt, was Klarix heute kann. Es nennt nur Funktionen, die eingebaut sind.

## 1.1 So liest du dieses Handbuch

- Wer Klarix **benutzt**, liest die Kapitel 2 bis 15.
- Wer Klarix **installiert und betreibt**, liest zusätzlich die Kapitel 16 bis 19.
- Fachwörter erklärt dieses Handbuch beim ersten Auftreten. Am Ende gibt es eine Liste aller Begriffe (Kapitel 21).
- Zu jeder Seite von Klarix gibt es ein eigenes Kapitel. Das Fragezeichen und das Buch-Symbol oben rechts in Klarix führen dich direkt dorthin (Abschnitt 3.3).

# 2 Erster Start und Anmeldung {#first-start}

## 2.1 Das erste Administratorkonto einrichten

Beim allerersten Aufruf gibt es noch kein Konto. Klarix hat bewusst kein Standardkonto wie „admin/admin“. Du richtest das erste Konto selbst ein. Es bekommt die Rolle **Administrator** (Kapitel {{chapter:admin}}).

Damit nicht jeder, der die Adresse kennt, das erste Konto anlegen kann, brauchst du einen **Setup-Code**. Das ist ein Code aus 32 Zeichen, den Klarix bei jedem Start in sein Log und in eine Datei schreibt, solange noch kein Konto existiert.

1. Öffne Klarix im Browser, zum Beispiel unter `http://dein-server:8080`.
2. Hole dir den Code. Bei Docker und Unraid steht er im **Log** von Klarix (Abschnitt 16.2 und 16.3). Die Zeile beginnt mit „Ersteinrichtung offen“. Alternativ liegt er in der Datei `setup-code.txt` im Datenordner. Bei Docker ist das `/data/setup-code.txt`, bei Unraid `/mnt/user/appdata/klarix/setup-code.txt`, beim Windows-Installer `klarix-data\setup-code.txt` im Installationsordner. Beim Windows-Installer gibt es kein sichtbares Log, dort nimmst du die Datei.
3. Kopiere den Code. Er sieht so aus: `XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX`.
4. Trage in Klarix Benutzername, Passwort (zweimal) und den Setup-Code ein ({{fig:login-setup}}).
5. Klicke auf **Einrichten und anmelden**.

![Das erste Administratorkonto mit dem Setup-Code einrichten](bilder/login-setup.png "Das Formular zum Einrichten mit den Feldern Benutzername, Passwort, Passwort wiederholen und Setup-Code")

Das **Log** ist die Ausgabe, die Klarix beim Arbeiten schreibt. Der Code steht darin, solange noch kein Konto existiert. Er gilt aber nur, solange die Datei `setup-code.txt` existiert. Ein alter Log-Eintrag nützt nach der Einrichtung nichts. Groß- und Kleinschreibung, Striche und Leerzeichen spielen beim Eintippen keine Rolle. Nach dem Einrichten löscht Klarix die Datei. Der Code gilt nur für dieses eine Mal.

> [!TIPP] Wähle ein langes Passwort, das du nirgends sonst benutzt. Die Regeln siehst du schon beim Tippen unter dem Feld.

## 2.2 Anmelden

1. Öffne Klarix im Browser.
2. Gib Benutzername und Passwort ein ({{fig:login}}).
3. Klicke auf **Anmelden**.

![Die Anmeldeseite](bilder/login.png "Die Anmeldeseite mit Benutzername, Passwort, Anmelden und Mit Passkey anmelden")

Über dem Anmeldefeld steht die Schrift „Klarix“ mit dem farbigen x, darunter der Satz „Deine Finanzen – klar im Blick“. Das Bild zeigt nur das Anmeldefeld.

Mit **Mit Passkey anmelden** meldest du dich ohne Passwort an, wenn du einen Passkey eingerichtet hast (Abschnitt 13.5). Mit **DE | EN** im Anmeldefeld, rechts neben der Überschrift, wechselst du zwischen Deutsch und Englisch.

Hast du die Zwei-Faktor-Anmeldung aktiviert, fragt Klarix danach den 6-stelligen Code aus deiner Authenticator-App. Du kannst stattdessen einen Wiederherstellungscode oder einen Sicherheitsschlüssel benutzen.

> [!HINWEIS] Gibst du fünfmal hintereinander ein falsches Passwort oder einen falschen Code ein, sperrt Klarix dieses Konto für 15 Minuten. Jede weitere Sperre dauert doppelt so lange, höchstens 4 Stunden. So schützt Klarix dich vor dem Raten von Passwörtern.

## 2.3 Wenn Klarix etwas von dir verlangt

Manchmal schickt Klarix dich nach der Anmeldung auf eine Seite, bevor du weitermachen darfst:

- **Neues Passwort festlegen:** Ein Administrator hat dein Passwort angelegt oder zurückgesetzt und verlangt, dass du ein eigenes wählst.
- **Zwei-Faktor-Anmeldung einrichten:** Der Administrator hat die Zwei-Faktor-Anmeldung zur Pflicht gemacht. Du richtest sie jetzt ein (Abschnitt 13.4).

Erst danach öffnet sich der Rest von Klarix.

## 2.4 Automatisch abgemeldet

Wenn du 8 Minuten lang nichts tust, warnt dich ein Fenster („Sitzung läuft ab“). Mit **Angemeldet bleiben** machst du weiter. Sonst meldet Klarix dich nach 2 weiteren Minuten ab. Das schützt dich, wenn du den Rechner offen stehen lässt.

# 3 Die Oberfläche {#interface}

## 3.1 Aufbau

Klarix besteht auf jeder Seite aus drei Teilen ({{fig:layout}}):

1. Die **Seitenleiste** links: Von hier gehst du zu allen Seiten.
2. Die **Kopfleiste** oben: Sie hat Hilfe, Handbuch, Hinweis auf Updates und dein Benutzermenü.
3. Der **Inhalt**: Hier siehst und bearbeitest du deine Daten.

![Der Aufbau von Klarix](bilder/layout.png "Das Dashboard mit der Seitenleiste links, der Kopfleiste oben und dem Inhalt")

In der Seitenleiste stehen alle Seiten untereinander. Jede Seite hat einen eigenen Eintrag:

| Eintrag | Wofür er da ist |
|---|---|
| Dashboard | Überblick über Kontostand, Einnahmen und Ausgaben (Kapitel {{chapter:dashboard}}) |
| Konten | Bankkonten anlegen und abrufen (Kapitel {{chapter:accounts}}) |
| Transaktionen | Alle Buchungen ansehen, suchen und sortieren (Kapitel {{chapter:transactions}}) |
| Budget-Planer | Monatsbudgets festlegen (Kapitel {{chapter:budget}}) |
| Sparziele | Ziele anlegen und Geld zurücklegen (Kapitel {{chapter:goals}}) |
| Kredite | Kredite und Rückzahlungen verfolgen (Kapitel {{chapter:debts}}) |
| Kategorien | Kategorien und Zahlungsarten verwalten (Kapitel {{chapter:categories}}) |
| Auffälligkeiten | Ungewöhnliche Ausgaben und teurer gewordene Abos (Kapitel {{chapter:anomalies}}) |

Ganz unten in der Seitenleiste stehen zwei weitere Einträge:

- **App-Administration:** Einstellungen für die ganze Installation. Den Eintrag sehen nur Administratoren (Kapitel {{chapter:admin}}).
- **Hell oder Dunkel:** Der Knopf wechselt das Farbschema. Seine Beschriftung nennt das Design, zu dem er wechselt: „Dunkles Design“ schaltet auf Dunkel, „Helles Design“ auf Hell. Er ist ein Knopf und keine Seite, darum ist er nie als aktuelle Seite markiert.

Deine persönlichen Einstellungen findest du nicht in der Seitenleiste, sondern im Benutzermenü oben (Abschnitt 3.4).

Solange du noch kein Konto angelegt hast, sind Transaktionen, Budget-Planer, Sparziele, Kredite, Kategorien und Auffälligkeiten ausgegraut. Klarix zeigt dir dann, dass du zuerst ein Konto anlegen musst.

Im Eintrag **Budget-Planer** steht eine kleine Zahl, wenn in diesem Monat Budgets über ihrer Grenze liegen. Sie zählt die überzogenen Budgets des gewählten Kontos (Abschnitt 4.1). In der schmalen Leiste siehst du stattdessen einen Punkt am Symbol.

Mit dem Pfeil oben in der Seitenleiste klappst du sie zu einer schmalen Leiste ein. Klarix merkt sich das. Im Kopf der ausgeklappten Seitenleiste steht die Schrift „Klarix“ mit dem farbigen x; in der schmalen Leiste siehst du nur das x. Auf kleinen Bildschirmen (zum Beispiel am Handy) wird die Seitenleiste zu einem Menü, das du über das Menü-Symbol oben links öffnest.

## 3.2 Die Kopfleiste

![Die Kopfleiste](bilder/topbar.png "Die Symbole der Kopfleiste von links nach rechts, nummeriert von 1 bis 5")

Von links nach rechts ({{fig:topbar}}):

1. **Fragezeichen (Live-Hilfe):** Zeigt dir die Hinweise der aktuellen Seite (Abschnitt 3.3).
2. **Buch:** Öffnet dieses Handbuch in einem neuen Tab, direkt am Kapitel der aktuellen Seite.
3. **Update-Hinweis:** Nur für Administratoren. Er zeigt, ob eine neue Klarix-Version verfügbar ist (Abschnitt 14.5).
4. **Zahnrad:** Nur für Administratoren. Führt zur App-Administration.
5. **Dein Name:** Öffnet das Benutzermenü. Daneben meldest du dich mit dem Pfeil-Symbol ab. Das Abmelden beendet deine Sitzung immer, auch wenn du lange nichts getan hast.

## 3.3 Live-Hilfe und Handbuch

Die **Live-Hilfe** erklärt dir Klarix an den echten Bedienelementen.

- Beim ersten Start zeigt Klarix eine kurze Einführung mit 6 Schritten ({{fig:helper-intro}}).
- Danach zeigt jede Seite einmal ihre Hinweise: Die Seite wird abgedunkelt, ein Rahmen markiert ein Bedienelement und eine kleine Karte erklärt es ({{fig:helper-hint}}).
- Mit dem Fragezeichen oben rechts rufst du die Hinweise der aktuellen Seite jederzeit wieder auf.
- Auf der ersten Karte jeder Seite kannst du **Überspringen** wählen. Mit der Pfeiltaste nach rechts geht es weiter, mit Esc brichst du ab.
- Beim letzten Schritt führt der Link **Handbuch öffnen** zum passenden Kapitel in diesem Handbuch.

![Die Einführung beim ersten Start](bilder/helper-intro.png "Das Fenster der Einführung mit Schritt 1 von 6")

![Ein Hinweis der Live-Hilfe an einem Bedienelement](bilder/helper-hint.png "Die abgedunkelte Seite, ein Rahmen um die Kontoauswahl und eine Karte mit der Erklärung")

Unter „Einstellungen“ im Reiter „Hilfe und Info“ startest du die Einführung und alle Hinweise noch einmal von vorn (Abschnitt 13.6).

Das **Handbuch** ist Teil von Klarix. Du brauchst dafür keine Internetverbindung. Es erscheint in der Sprache, in der Klarix gerade angezeigt wird. Oben im Handbuch lädst du es als PDF herunter oder wechselst die Sprache.

## 3.4 Das Benutzermenü

Ein Klick auf deinen Namen öffnet das Menü ({{fig:usermenu}}).

![Das Benutzermenü](bilder/usermenu.png "Das geöffnete Benutzermenü mit Einstellungen und Sprache DE und EN")

- **Einstellungen** öffnet deine persönlichen Einstellungen (Kapitel {{chapter:account}}).
- **Sprache:** Wechselt zwischen **DE** (Deutsch) und **EN** (Englisch).

Hell oder Dunkel stellst du nicht im Menü ein, sondern mit dem Knopf unten in der Seitenleiste (Abschnitt 3.1) oder in den Einstellungen im Reiter „Darstellung“.

Beim allerersten Start übernimmt Klarix Hell oder Dunkel von deinem Gerät und die Sprache von deinem Browser. Deine spätere Wahl gilt danach. Beides merkt sich der Browser, es gilt also nur in diesem Browser.

## 3.5 Hinweise und Ankündigungen

- **Ankündigung:** Ein Administrator kann ein Banner über der Seite einblenden, zum Beispiel für Wartungsarbeiten. Mit dem Schließen-Symbol blendest du es für diese Sitzung aus.
- **Wartungsmodus:** Ist er aktiv, sehen alle außer Administratoren nur eine Seite mit der Nachricht des Administrators. Mit **Erneut versuchen** prüfst du, ob Klarix wieder erreichbar ist.
- **Server nicht erreichbar:** Antwortet der Server gar nicht, zeigt Klarix eine Seite „offline“ und versucht es von selbst wieder.

# 4 Dashboard {#dashboard}

Das Dashboard ist deine Startseite. Es zeigt auf einen Blick, wie es um dein Geld steht.

## 4.1 Konto wählen

Oben wählst du, welche Daten das Dashboard zeigt ({{fig:dashboard-top}}, Nummer 1). Die **Kontoauswahl** ist eine Leiste mit einem Eintrag je Konto, in der Reihenfolge, in der du die Konten angelegt hast:

- **Ein Konto:** zeigt nur dieses Konto. Beim ersten Öffnen ist das zuerst angelegte Konto gewählt.
- **Alle Konten:** zeigt die Summe. Dieser Eintrag steht immer ganz rechts, als letzte Wahl.
- **Bilanz-Einstellungen:** legt fest, welche Konten in die Gesamtbilanz zählen ({{fig:dashboard-balance}}). Diese Auswahl gilt nur in diesem Browser.
- **Alle synchronisieren** (oder **Synchronisieren** bei einem einzelnen Konto): holt neue Umsätze von der Bank.

Dieselbe Kontoauswahl gibt es auch bei **Transaktionen** (Kapitel {{chapter:transactions}}), im **Budget-Planer** (Kapitel {{chapter:budget}}), bei den **Sparzielen** (Kapitel {{chapter:goals}}) und bei den **Krediten** (Kapitel {{chapter:debts}}). Deine Wahl gilt auf allen fünf Seiten: Wählst du im Dashboard ein Konto und wechselst zu den Transaktionen, siehst du dort dasselbe Konto. Klarix merkt sich die Wahl auch nach dem Neuladen und beim nächsten Anmelden in diesem Browser. Hast du nur ein Konto, gibt es nichts zu wählen und die Leiste mit den Konten erscheint nicht.

![Kontoauswahl und Kennzahlen des Dashboards](bilder/dashboard-top.png "Oben die Kontoauswahl, darunter die sechs Kennzahlen")

![Die Bilanz-Einstellungen](bilder/dashboard-balance.png "Das Fenster Bilanz-Einstellungen mit einem Schalter pro Konto")

## 4.2 Die Kennzahlen

Darunter stehen sechs Kacheln (Nummer 2). Sie zeigen nur Werte, es sind keine Schaltflächen:

| Kachel | Bedeutung |
|---|---|
| Kontostand | Der Stand, den die Bank zuletzt gemeldet hat, plus vorgemerkte, anstehende und wiederkehrende Umsätze (siehe unten) |
| Bilanz (Monat) | Einnahmen minus Ausgaben im laufenden Monat |
| Einnahmen (Monat) | Alles, was in diesem Monat eingegangen ist |
| Ausgaben (Monat) | Alles, was in diesem Monat abgegangen ist |
| Sparrate | Welcher Anteil deiner monatlichen Einnahmen übrig bleibt |
| Gesamtschulden | Die Restschuld aller Kredite und wie viel davon schon getilgt ist |

### Der Kontostand in Schritten

Unter der großen Zahl der Kachel **Kontostand** stehen laufende Stände, so wie du sie aus der App deiner Bank kennst. Jede Zeile enthält alles, was in den Zeilen darüber steht, und jede Zeile ist ein Stand, kein Teilbetrag:

- **gebucht:** der Stand, den die Bank zuletzt gemeldet hat.
- **inkl. vorgemerkt:** dazu die Umsätze, die die Bank schon vorgemerkt, aber noch nicht gebucht hat.
- **inkl. anstehende Lastschriften:** dazu die Lastschriften, die die Bank angekündigt hat und die erst später fällig werden.
- **inkl. wiederkehrende:** dazu die wiederkehrenden Buchungen, die in diesem Monat noch ausstehen (Abschnitt 6.4).

Ein Beispiel mit erfundenen Zahlen: „gebucht: 1.250,00 €“, darunter „inkl. vorgemerkt: 1.180,00 €“ und „inkl. anstehende Lastschriften: 1.120,00 €“. Die große Zahl ist immer der letzte Stand der Liste, hier also 1.120,00 €.

Eine Zeile erscheint nur, wenn es dafür etwas gibt. Hat dein Konto nichts Vorgemerktes, Anstehendes und Wiederkehrendes, siehst du stattdessen das Datum des letzten Bankabrufs, den Kontotyp oder die Zahl der einbezogenen Konten. Die Kachel behält ihre Höhe, wenn nach einem Abruf eine Zeile dazukommt.

## 4.3 Diagramme

Die Diagramme darunter heißen **Analysen** ({{fig:dashboard-charts}}).

1. Wähle den **Zeitraum** (Nummer 1): 1, 3, 6, 9 oder 12 Monate, oder **Eigener Zeitraum** mit Start- und Enddatum.
2. Im ersten Diagramm (Nummer 2) vergleichst du Einnahmen und Ausgaben pro Monat. Du kannst die Darstellung wechseln: **Balken**, **Verlauf** oder **Anteil**.
3. Im zweiten Diagramm (Nummer 3) siehst du die Ausgaben nach Kategorie. Du kannst wechseln zwischen **Balken**, **Rose** und **Donut**.
4. Fährst du mit der Maus über ein Diagramm, siehst du die genauen Beträge.
5. Hat eine Kategorie Unterkategorien, klickst du sie an. Dann siehst du die Aufschlüsselung.

![Zeitraum und Diagramme](bilder/dashboard-charts.png "Der Zeitraum oben, das Diagramm Einnahmen gegen Ausgaben und das Diagramm Ausgaben nach Kategorie")

Dein Zeitraum und die gewählten Darstellungen merkt sich Klarix.

## 4.4 Letzte Transaktionen

Unten rechts stehen die neuesten Buchungen des gewählten Kontos ({{fig:dashboard-recent}}). Alle Buchungen findest du unter **Transaktionen** (Kapitel {{chapter:transactions}}).

![Die letzten Transaktionen](bilder/dashboard-recent.png "Die Liste der letzten sechs Buchungen mit Kategorie und Betrag")

## 4.5 Noch kein Konto

Hast du noch kein Konto angelegt, zeigt das Dashboard eine kurze Erklärung mit dem Knopf **Konto anlegen** ({{fig:dashboard-empty}}).

![Das Dashboard ohne Konto](bilder/dashboard-empty.png "Die Hinweiskarte Noch kein Konto angelegt mit dem Knopf Konto anlegen")

# 5 Konten und Bankanbindung {#accounts}

Auf der Seite **Konten** legst du deine Bankkonten an. Klarix verbindet sich mit der Bank und holt die Umsätze ab. Eigene Buchungen von Hand gibt es nicht: Alle Transaktionen kommen direkt von der Bank.

![Die Seite Konten](bilder/accounts.png "Zwei Kontokarten und die Kachel zum Hinzufügen, nummeriert von 1 bis 5")

Die Seite ({{fig:accounts}}) hat diese Teile:

1. **Konto hinzufügen:** startet die Einrichtung (Abschnitt 5.2).
2. **Kontokarte:** zeigt Name, Typ, Standardkonto-Marke und den Stand des letzten Abrufs. Das Papierkorb-Symbol oben rechts löscht das Konto nach einer Rückfrage.
3. **Kontostand:** der Stand, den die Bank zuletzt gemeldet hat, inklusive vorgemerkter Umsätze. „Vorgemerkt“ sind Buchungen, die die Bank angekündigt, aber noch nicht gebucht hat.
4. **Synchronisieren:** holt die neuesten Umsätze.
5. **Bearbeiten:** ändert Name, Typ, Farbe und Kontostand.

## 5.1 Was du vorher brauchst

- Online-Banking bei einer deutschen Bank, die **FinTS** anbietet.
- Deinen Benutzernamen und deine PIN fürs Online-Banking.
- Die IBAN des Kontos.
- Eine Möglichkeit, Abrufe zu bestätigen. Viele Banken verlangen dafür eine **TAN** (eine einmalige Zahl) oder eine Bestätigung in ihrer Banking-App.

## 5.2 Ein Konto anlegen {#bank-setup}

Die Einrichtung hat zwei Schritte: **Bank** und **Zugang**.

1. Klicke auf der Seite **Konten** auf **Konto hinzufügen**.
2. Tippe den Namen deiner Bank in das Feld **Bankname**. Eine Liste häufiger Banken klappt auf ({{fig:bank-step1}}).
3. Wähle deine Bank aus der Liste. Klarix füllt BLZ, BIC und FinTS-URL für dich aus.
4. Klicke auf **Weiter**.
5. Gib Benutzername und PIN deines Online-Bankings ein und die IBAN ({{fig:bank-step2}}). Leerzeichen in der IBAN sind erlaubt.
6. Gib dem Konto auf Wunsch einen Namen und eine Farbe.
7. Klicke auf **Konto hinzufügen**.
8. Bestätige den Abruf, wenn deine Bank danach fragt (Abschnitt 5.4).

![Die Bank auswählen](bilder/bank-step1.png "Schritt 1 Bank mit dem Suchfeld und der Liste häufiger Banken")

![Zugangsdaten und IBAN eingeben](bilder/bank-step2.png "Schritt 2 Zugang mit den Feldern Benutzername, PIN, IBAN, Kontoname und Farbe")

Klarix legt das Konto an und holt sofort die Umsätze ab. Benutzername und PIN speichert es **verschlüsselt** auf deinem Server (Kapitel {{chapter:privacy}}).

Schlägt nur der erste Abruf fehl, bleibt das Konto trotzdem angelegt. Du kannst den Abruf später auf der Kontokarte wiederholen.

### Eine Bank, die nicht in der Liste steht

Klarix bringt eine Liste mit häufigen Banken mit. Jede andere Bank, die FinTS anbietet, trägst du selbst ein ({{fig:bank-manual}}):

1. Tippe den Namen deiner Bank in das Feld **Bankname** (1).
2. Trage die **BLZ** ein (2). Das ist die Bankleitzahl mit 8 Ziffern. Bei einer deutschen IBAN sind es die Ziffern 5 bis 12.
3. Trage die **FinTS-URL** ein (3). Das ist die Internetadresse, unter der deine Bank den FinTS-Zugang anbietet. Sie muss mit `https://` beginnen und auf einen Server im Internet zeigen.
4. Fahre mit **Weiter** fort wie oben.

![Eine Bank von Hand eintragen](bilder/bank-manual.png "Die Felder Bankname, BLZ und FinTS-URL, nummeriert von 1 bis 3")

> [!TIPP] Die FinTS-URL findest du in der Hilfe deiner Bank zum Online-Banking, meist auf der Seite „FinTS“ oder „HBCI PIN/TAN“. Klarix erkennt sie nicht selbst. Die BIC ist freiwillig.

> [!HINWEIS] Klarix verbindet sich nur mit Bank-Servern im Internet. Eine Adresse, die auf dein Heimnetz oder auf den Server von Klarix selbst zeigt, lehnt Klarix schon beim Anlegen ab. Das schützt vor Missbrauch der Bankanbindung. Einen Testserver im eigenen Netz kann nur der Betreiber freigeben (Abschnitt 16.6).

Während du tippst, prüft Klarix deine Eingaben und sagt dir sofort, was fehlt, etwa wenn die IBAN-Prüfziffer nicht stimmt.

## 5.3 Konto bearbeiten oder löschen

Mit **Bearbeiten** änderst du Name, Typ (**Girokonto**, **Tagesgeld** oder **Depot**), Farbe und Kontostand ({{fig:account-edit}}). Die Zugangsdaten der Bank bleiben dabei unverändert. Sind sie falsch, löschst du die Verbindung und legst sie neu an.

![Ein Konto bearbeiten](bilder/account-edit.png "Das Fenster Konto bearbeiten mit Name, Typ, Farbe, Kontostand und Stand der Bankverbindung")

Beim **Löschen** entfernt Klarix das Konto mit allen zugehörigen Transaktionen und wiederkehrenden Buchungen. Eine verknüpfte Bankverbindung wird mitgelöscht, wenn sie kein weiteres Konto bedient. Deine Bank selbst bleibt unverändert. Das lässt sich nicht rückgängig machen.

## 5.4 Umsätze abrufen und bestätigen

1. Klicke auf der Kontokarte auf **Synchronisieren** (oder auf dem Dashboard und bei den Transaktionen auf **Synchronisieren**).
2. Klarix baut die Verbindung zur Bank auf und holt die Umsätze ab.
3. Fragt die Bank nach einer Bestätigung, erscheint das Fenster **Bestätigung erforderlich** ({{fig:sync-tan}}).
4. Bestätigst du in der Banking-App deiner Bank, geht es von selbst weiter.
5. Verlangt deine Bank eine TAN, gib sie ein und klicke auf **Bestätigt – weiter**. Das Feld bleibt leer, wenn du nur in der App bestätigt hast.

![Ein Abruf wartet auf deine Bestätigung](bilder/sync-tan.png "Das Fenster Bank-Sync mit dem Hinweis, die Anfrage in der Banking-App zu bestätigen")

Kommt innerhalb von 2 Minuten keine Bestätigung an, bricht Klarix den Abruf ab und zeigt einen Fehler. Meldet die Bank, dass sie noch auf die Freigabe wartet („Die Bank wartet noch auf die Freigabe“), hast du den Abruf in der App nicht rechtzeitig bestätigt. Starte den Abruf dann neu und bestätige ihn gleich in der App. Du kannst es sofort noch einmal versuchen. Bereits vorhandene Buchungen legt Klarix nicht doppelt an.

> [!HINWEIS] Den Abruf **vom Dashboard oder von den Transaktionen aus** kann Klarix nicht fortsetzen, wenn die Bank eine TAN-Eingabe verlangt. Es meldet das und schickt dich zur Seite **Konten**. Dort gibst du die TAN ein.

## 5.5 Fehler beim Abruf

Schlägt ein Abruf fehl, zeigt Klarix eine Meldung mit einem Text der Bank oder von Klarix und einer Fehler-ID. Die Meldung lässt sich mit dem Knopf **Kopieren** übernehmen.

Die Überschrift der Meldung sagt dir, woran es liegt:

| Überschrift | Bedeutung |
|---|---|
| Bank-Server nicht erreichbar | Der Server der FinTS-URL nimmt keine Verbindung an oder ist im Netz nicht erreichbar. |
| Bank antwortet nicht | Der Server hat nicht innerhalb von etwa 10 Sekunden geantwortet. |
| Sichere Verbindung zur Bank fehlgeschlagen | Das Zertifikat der Bank wird nicht akzeptiert oder der Server spricht kein HTTPS. |
| Bank-Server antwortet mit HTTP-Fehler | Unter der FinTS-URL liegt keine FinTS-Schnittstelle. Die URL stimmt vermutlich nicht. |
| Ungültige Antwort der Bank | Die Antwort ist keine FinTS-Nachricht, oft eine Webseite. Die URL stimmt vermutlich nicht. |
| Bank hat den Abruf abgelehnt | Die Bank nennt selbst den Grund, zum Beispiel eine falsche PIN. Ihr Text steht in der Meldung. |
| FinTS-Adresse nicht zulässig | Der Name der Adresse ist unbekannt oder die Adresse zeigt nicht auf einen Bank-Server im Internet (siehe Abschnitt 5.2). |
| Zugangsdaten nicht lesbar | Der Betreiber hat den Schlüssel von Klarix geändert. Lege die Verbindung neu an. |

In der Meldung steht nur der Servername der Bank, nie deine PIN oder die vollständige Adresse. Weitere Ursachen und Lösungen stehen in Kapitel {{chapter:troubleshooting}}.

# 6 Transaktionen {#transactions}

Hier stehen alle Einnahmen und Ausgaben aus deinen Bankverbindungen.

![Die Seite Transaktionen](bilder/transactions-list.png "Oben der Knopf Synchronisieren, darunter die Filter und die Liste der Buchungen, nummeriert von 1 bis 3")

## 6.1 Neue Buchungen abrufen

Mit **Synchronisieren** (1 in {{fig:transactions-list}}) holst du neue Buchungen von allen verbundenen Banken. Danach aktualisiert sich die Liste von selbst. Buchungen, die die Bank noch nicht endgültig gebucht hat, sind als **vorgemerkt** oder **anstehend** gekennzeichnet.

## 6.2 Suchen und filtern

Über der Liste (2) grenzt du die Buchungen ein:

- **Suchen:** nach Text, auch nach dem Namen der Kategorie.
- **Typ:** Alle, Einnahmen oder Ausgaben.
- **Monate, Kategorien:** Du kannst mehrere auswählen.
- **Zurücksetzen:** hebt alle Filter auf. Das Konto bleibt dabei gewählt.

Das **Konto** wählst du nicht im Filter, sondern in der Kontoauswahl direkt über der Liste (Abschnitt 4.1). Sie wirkt auf die Liste, auf die wiederkehrenden Buchungen und auf die Kategorie-Vorschläge. „Alle Konten“ steht dort immer ganz rechts.

Die Filter bleiben erhalten, wenn du die Seite neu lädst.

## 6.3 Die Liste

In der Liste (3) steht pro Zeile eine Buchung mit Datum, Beschreibung, Kategorie, Typ und Betrag.

- Ein Klick auf eine Zeile zeigt die **Bankdetails** ({{fig:transactions-detail}}): Empfänger-IBAN, BIC, Mandatsreferenz, Gläubiger-ID und weitere Referenzen. Nicht jede Bank liefert alle. Mit dem Kopieren-Symbol übernimmst du einen Wert.
- Die **Kategorie** änderst du direkt in der Zeile. Hat Klarix eine Kategorie vorgeschlagen, übernimmst du sie mit einem Klick.
- Die Kategorie-Vorschläge lernt Klarix aus deinen bisherigen Zuordnungen. Das passiert lokal auf deinem Server.

![Die Bankdetails einer Buchung](bilder/transactions-detail.png "Aufgeklappte Zeile mit Empfänger-IBAN, BIC, Mandatsreferenz und Gläubiger-ID")

### Mehrere Buchungen gleichzeitig bearbeiten

1. Setze links in den Zeilen Häkchen. Mit dem Häkchen in der Kopfzeile wählst du alle angezeigten Zeilen.
2. Es erscheint eine Leiste mit der Zahl der gewählten Buchungen.
3. Wähle in der Leiste eine Kategorie, um sie allen zuzuweisen. Oder klicke auf **Löschen**.
4. Mit **Auswahl aufheben** beginnst du neu.

> [!WARNUNG] Buchungen, die aus einer Bankanbindung stammen, sind gesperrt. Du kannst sie nicht löschen. Klarix überspringt sie und sagt dir, wie viele es waren. Eine gelöschte Buchung lässt sich nicht wiederherstellen.

## 6.4 Wiederkehrende Buchungen

Gehalt, Miete und Abos kommen jeden Monat. Klarix kann sie als **wiederkehrend** merken. Dann zeigt der Kalender über der Liste, wann sie fällig sind, und die Prognose im Kontostand rechnet sie ein.

![Der Kalender der wiederkehrenden Transaktionen](bilder/transactions-calendar.png "Ein Monatskalender mit den Tagen, an denen Gehalt, Miete und Abos fällig sind")

So merkst du eine Buchung als wiederkehrend ({{fig:transactions-menu}}):

1. Klicke in der Zeile auf die drei Punkte.
2. Wähle **Als wiederkehrend markieren**.
3. Gib auf Wunsch einen Namen und eine Dauer an ({{fig:transactions-recurring}}): unbegrenzt, eine Anzahl Monate oder ein Enddatum.
4. Klicke auf **Als wiederkehrend speichern**.

![Das Menü einer Buchung](bilder/transactions-menu.png "Das geöffnete Menü mit den Einträgen Als wiederkehrend markieren, Als Kredit hinzufügen und Details anzeigen")

![Eine Buchung als wiederkehrend speichern](bilder/transactions-recurring.png "Das Fenster mit Name und Dauer der wiederkehrenden Buchung")

Erkennt Klarix, dass eine Buchung mehrmals hintereinander gleich eingegangen ist, schlägt es **Wiederkehrend?** vor. Du übernimmst oder blendest den Vorschlag aus.

Der Kalender lässt sich ein- und ausklappen, anpinnen und zur Liste umschalten. Mit einem Klick auf einen Tag siehst du die Einträge und kannst einen entfernen. Entfernen löscht nur die Regel. Bereits gebuchte Transaktionen bleiben.

Im Menü einer Buchung kannst du sie außerdem **als Kredit hinzufügen** (Kapitel {{chapter:debts}}). Der neue Kredit übernimmt das Konto der Buchung.

# 7 Kategorien {#categories}

Mit Kategorien siehst du, wohin dein Geld fließt. Die Seite hat drei Listen, zwischen denen du über die Reiter wechselst ({{fig:categories}}, Nummer 1): **Kategorien**, **Zahlungsarten** und **Kreditinstitute**.

![Die Seite Kategorien](bilder/categories.png "Die Reiter, die Liste der Oberkategorien und rechts die Unterkategorien, nummeriert von 1 bis 4")

## 7.1 Kategorien

- **Oberkategorien** (2) sind deine Hauptkategorien, zum Beispiel „Wohnen“. Wähle eine aus, um rechts ihre **Unterkategorien** (4) zu sehen.
- **Neue Oberkategorie** (3) legt eine Hauptkategorie an. Genauso funktioniert **Neue Unterkategorie**.
- Kategorien mit dem Zusatz **Vorgabe** gehören zu Klarix. Du kannst sie nicht ändern oder löschen.

So legst du eine Kategorie an ({{fig:category-dialog}}):

1. Klicke auf **Neue Oberkategorie** oder **Neue Unterkategorie**.
2. Gib den **Namen** ein.
3. Wähle auf Wunsch eine **Oberkategorie**, wenn die neue Kategorie darunter gehören soll.
4. Wähle eine **Farbe** als `#RRGGBB`-Wert oder über die Farbfläche.
5. Wähle ein **Icon**. Du kannst nach einem Stichwort suchen, zum Beispiel „auto“. Klarix macht Vorschläge zum Namen.
6. Prüfe die **Vorschau** und klicke auf **Speichern**.

![Eine Kategorie anlegen](bilder/category-dialog.png "Das Fenster Neue Kategorie mit Name, Oberkategorie, Farbe, Icon-Suche und Vorschau")

Beim Löschen einer Kategorie bleiben die Buchungen erhalten, haben danach aber keine Kategorie. Eine Kategorie mit Unterkategorien lässt sich erst löschen, wenn die Unterkategorien gelöscht oder verschoben sind. Ein für die Kategorie geplantes Budget wird mit gelöscht.

## 7.2 Zahlungsarten und Kreditinstitute

Auf den beiden anderen Reitern verwaltest du **Zahlungsarten** (zum Beispiel Girocard oder Kreditkarte) und **Kreditinstitute** (die Geldgeber deiner Kredite). Sie bekommen wie Kategorien einen Namen, ein Icon und eine Farbe ({{fig:categories-payment}}). Ein Kreditinstitut wählst du später beim Anlegen eines Kredits aus.

Jeder neue Benutzer bekommt die Standardlisten für Zahlungsarten und Kreditinstitute genau einmal. Was du davon löschst, bleibt gelöscht. Das gilt auch, wenn du alle Einträge einer Liste löschst und der Server danach neu startet. Die Liste bleibt dann leer, bis du selbst etwas anlegst.

![Die Zahlungsarten](bilder/categories-payment.png "Der Reiter Zahlungsarten mit drei Einträgen und der Kachel Neue Zahlungsart")

# 8 Budget {#budget}

Im **Budget-Planer** legst du für jeden Monat fest, wie viel du in einer Kategorie ausgeben möchtest. Klarix zeigt dir, wie viel davon schon verbraucht ist.

![Der Budget-Planer](bilder/budget.png "Drei Kennzahlen oben, darunter die Budgetkarten mit Fortschrittsbalken, nummeriert von 1 bis 4")

Die Seite ({{fig:budget}}) zeigt:

1. **Kennzahlen:** geplantes Budget, tatsächliche Ausgaben und was noch verfügbar ist.
2. **Budget hinzufügen:** legt ein neues Budget an.
3. **Budgetkarten:** eine pro Kategorie. Der Papierkorb löscht das Budget, **Bearbeiten** ändert den Betrag.
4. **Fortschritt:** Der Balken zeigt, wie viel verbraucht ist. Ab 80 % steht „Fast voll“, über 100 % „Überzogen“.

Über den Kennzahlen steht die **Kontoauswahl** (Abschnitt 4.1). Wählst du ein Konto, zählen bei den tatsächlichen Ausgaben nur die Buchungen dieses Kontos, und die Kennzahl nennt den Kontonamen. Die geplanten Beträge ändern sich nicht: Ein Budget gehört zur Kategorie und gilt für alle Konten. „Alle Konten“ zählt alle Ausgaben zusammen.

So legst du ein Budget an ({{fig:budget-dialog}}):

1. Klicke auf **Budget hinzufügen**.
2. Wähle eine **Kategorie**. Budgets gelten für Oberkategorien. Die Ausgaben ihrer Unterkategorien zählen mit.
3. Gib den **Monatsbetrag** ein, zum Beispiel `250` oder `250,50`. Gib nur Ziffern und ein Komma ein, ohne Tausenderpunkt.
4. Klicke auf **Speichern**.

![Ein Budget anlegen](bilder/budget-dialog.png "Das Fenster Neues Budget mit der Kategorieauswahl und dem Feld Monatliches Budget")

Pro Kategorie und Monat gibt es ein Budget. Hat jede Oberkategorie schon eins, änderst du die vorhandenen mit **Bearbeiten**.

> [!HINWEIS] Ein Administrator kann das Budget für die ganze Installation abschalten (Abschnitt 14.2). Dann fehlt der Eintrag in der Seitenleiste.

# 9 Auffälligkeiten {#anomalies}

Klarix prüft laufend deine Buchungen auf Ungewöhnliches. Alles wird auf deinem Server berechnet, nichts geht an einen Cloud-Dienst.

![Die Seite Auffälligkeiten](bilder/anomalies.png "Drei Auffälligkeiten mit Art, Beschreibung und Vorher-Nachher-Betrag")

Es gibt drei Arten ({{fig:anomalies}}):

- **Ausgaben-Ausreißer nach oben:** In einer Kategorie hast du diesen Monat deutlich mehr ausgegeben als üblich.
- **Ausgaben-Ausreißer nach unten:** Du hast deutlich weniger ausgegeben als üblich.
- **Preissteigerung:** Eine wiederkehrende Zahlung ist um mehr als 10 % teurer geworden.

Jede Karte nennt die **Art** (1), beschreibt, was auffällt, und zeigt links den bisherigen und rechts den aktuellen Betrag (2). Für einen Ausreißer braucht Klarix mindestens vier Monate Verlauf. Ist die Liste leer, ist nichts Ungewöhnliches aufgefallen.

# 10 Sparziele {#goals}

Mit **Sparzielen** verfolgst du, wie weit du bei einem Wunsch bist, zum Beispiel beim Urlaub oder bei einem Notgroschen.

![Die Seite Sparziele](bilder/goals.png "Vier Kennzahlen, drei Sparziele mit Fortschritt und die Kachel Neues Ziel")

Die Seite ({{fig:goals}}) zeigt:

1. **Neues Ziel** legt ein Sparziel an.
2. **Kennzahlen:** wie viel du insgesamt gespart hast und wie weit du über alle Ziele bist.
3. **Zielkarte:** Fortschritt, Zieldatum und verbleibende Tage. **Bearbeiten** ändert das Ziel, der Papierkorb löscht es.
4. **Einzahlen:** bucht einen Betrag auf das Ziel.

So legst du ein Ziel an ({{fig:goal-dialog}}):

1. Klicke auf **Neues Ziel**.
2. Gib einen **Namen** ein und den **Zielbetrag**.
3. Trage auf Wunsch ein, wie viel du **bereits gespart** hast und bis wann du das Ziel erreichen willst (**Zieldatum**).
4. Wähle auf Wunsch ein **Konto (optional)**. Die erste Wahl **Kein Konto** bedeutet, dass das Ziel zu keinem Konto gehört.
5. Wähle ein **Symbol** und eine **Farbe**.
6. Klicke auf **Anlegen**.

![Ein Sparziel anlegen](bilder/goal-dialog.png "Das Fenster Neues Sparziel mit Name, Zielbetrag, Zieldatum, Symbol und Farbe")

So zahlst du auf ein Ziel ein ({{fig:goal-deposit}}):

1. Klicke auf der Zielkarte auf **Einzahlen**.
2. Gib den **Einzahlungsbetrag** ein.
3. Klicke auf **Einzahlen**. Ist das Ziel damit erreicht, bucht Klarix nur den fehlenden Rest.

![Auf ein Sparziel einzahlen](bilder/goal-deposit.png "Das Fenster Einzahlen mit dem Hinweis, wie viel bis zum Ziel fehlt")

Das Einzahlen ändert nur den Stand des Sparziels. Dein Konto und deine Buchungen bleiben unberührt. Löschst du ein Ziel, bleiben Konten und Transaktionen unverändert.

Über den Kennzahlen steht die **Kontoauswahl** (Abschnitt 4.1). Wählst du ein Konto, zeigt die Seite die Ziele dieses Kontos und die Ziele ohne Konto. „Alle Konten“ steht ganz rechts und zeigt alle Ziele. Eine Zielkarte mit Konto nennt den Kontonamen. Das Konto eines Ziels änderst du mit **Bearbeiten**. Löschst du ein Konto, bleiben seine Ziele erhalten. Sie haben dann kein Konto mehr und erscheinen bei jedem Konto.

# 11 Kredite {#debts}

Im **Kredit-Tracker** erfasst du Kredite und Finanzierungen. Du siehst Restschuld, Zinsen und Tilgungsfortschritt.

![Die Seite Kredite](bilder/debts.png "Vier Kennzahlen, zwei Kreditkarten mit Tilgungsfortschritt und die Kachel Neuer Kredit")

Die Seite ({{fig:debts}}) zeigt:

1. **Neuer Kredit** legt einen Kredit an.
2. **Kennzahlen:** Restschuld gesamt, monatliche Belastung, Zahl der aktiven Kredite und durchschnittlicher Zinssatz.
3. **Kreditkarte:** Tilgungsfortschritt, Zinsen, Gesamtkosten und wann der Kredit voraussichtlich abbezahlt ist.
4. **Zahlung buchen:** bucht eine Rate oder eine Sonderzahlung.

So legst du einen Kredit an ({{fig:debt-dialog}}):

1. Klicke auf **Neuer Kredit**.
2. Gib eine **Bezeichnung** ein, zum Beispiel „Autokredit“. Wähle auf Wunsch ein **Kreditinstitut** (Abschnitt 7.2).
3. Trage den **ursprünglichen Betrag** und den **Jahreszinssatz** ein.
4. Trage die **monatliche Rate** und das **Startdatum** ein. Unten zeigt Klarix schon Gesamtrückzahlung, Zinsen und Laufzeit.
5. Wähle auf Wunsch ein **Konto (optional)**. Die erste Wahl **Kein Konto** bedeutet, dass der Kredit zu keinem Konto gehört.
6. Hast du einen Einführungszins (zum Beispiel 0 % für die ersten Monate), schalte **Einführungszinssatz** ein und trage Zinssatz und Dauer ein.
7. Klicke auf **Anlegen**.

![Einen Kredit anlegen](bilder/debt-dialog.png "Das Fenster Neuer Kredit mit Bezeichnung, Beträgen, Zinssatz, Rate und Startdatum")

> [!HINWEIS] Reicht die Rate nicht einmal für die Zinsen, sagt Klarix dir, dass der Kredit so nie getilgt wird.

So buchst du eine Zahlung ({{fig:debt-pay}}):

1. Klicke auf der Kreditkarte auf **Zahlung buchen**.
2. Gib den **Zahlungsbetrag** ein. Klarix zeigt dir, wie viel davon Zinsen und wie viel Tilgung ist.
3. Schalte **Sonderzahlung** ein, wenn der ganze Betrag auf die Schuld gehen soll.
4. Klicke auf **Zahlung buchen**.

![Eine Zahlung auf einen Kredit buchen](bilder/debt-pay.png "Das Fenster Zahlung mit Zahlungsbetrag, Zinsanteil und Tilgungsanteil")

Die Restschuld sinkt um den Tilgungsanteil. Löschst du einen Kredit, bleiben gebuchte Transaktionen erhalten, verlieren aber die Zuordnung zu diesem Kredit.

Über den Kennzahlen steht die **Kontoauswahl** (Abschnitt 4.1). Wählst du ein Konto, zeigt die Seite die Kredite dieses Kontos und die Kredite ohne Konto. „Alle Konten“ steht ganz rechts und zeigt alle Kredite. Eine Kreditkarte mit Konto nennt den Kontonamen. Das Konto eines Kredits änderst du mit **Bearbeiten**. Löschst du ein Konto, bleiben seine Kredite erhalten. Sie haben dann kein Konto mehr und erscheinen bei jedem Konto. Legst du einen Kredit über das Menü einer Buchung an, übernimmt er das Konto der Buchung.

# 12 Countdown {#countdown}

Der **Countdown** ist eine besondere Seite, die ein Administrator für einzelne Benutzer einschalten kann. Sie erscheint direkt nach der Anmeldung, bevor Klarix sich öffnet.

![Die Countdown-Seite](bilder/countdown.png "Der Countdown mit Jahren, Monaten und Tagen, die Einzelwerte, die Auswahl der Einträge und der Knopf Weiter zur App")

Die Seite ({{fig:countdown}}) zeigt:

1. **Dein Countdown:** in Jahren, Monaten und Tagen, wie lange es bis zu deinem Datum dauert oder wie lange es her ist.
2. **Alles in einer Einheit:** dieselbe Zeitspanne einzeln in Monaten, Tagen, Stunden, Minuten, Sekunden und Millisekunden.
3. **Auswahl:** Gibt es mehrere Einträge, wählst du hier, welchen du siehst. Die Auswahl bleibt nach dem Neuladen.
4. **Weiter zur App:** öffnet Klarix.

Wie der Administrator die Seite einschaltet und Einträge anlegt, steht in Abschnitt 14.6.

# 13 Einstellungen {#account}

Unter **Einstellungen** stellst du alles ein, was nur dich betrifft. Du öffnest die Seite über das Benutzermenü: Klicke oben auf deinen Namen und dann auf **Einstellungen** (Abschnitt 3.4).

Die Seite hat vier **Reiter** ({{fig:account}}). Ein Reiter ist eine Leiste mit Karteikarten: Du klickst auf einen Namen und siehst darunter den passenden Teil der Seite.

![Die Seite Einstellungen](bilder/account.png "Die Reiter Profil, Darstellung, Sicherheit und Hilfe und Info und darunter der Abschnitt Name und E-Mail")

| Reiter | Was du dort einstellst |
|---|---|
| Profil | Anzeigename und E-Mail (Abschnitt 13.1) |
| Darstellung | Hell oder Dunkel, Sprache, Design, Dashboard-Animationen und Icon-Stil (Abschnitt 13.2) |
| Sicherheit | Passwort, Zwei-Faktor-Authentifizierung, Sicherheitsschlüssel und Passkeys (Abschnitte 13.3 bis 13.5) |
| Hilfe und Info | Einführung, Handbuch, Version, Neuigkeiten und Lizenzen (Abschnitt 13.6) |

So ist jeder Reiter aufgebaut:

- Ein Reiter besteht aus **Abschnitten**, die untereinander stehen. Jeder Abschnitt hat eine Überschrift mit einem kleinen Symbol.
- In einem Abschnitt hat jede Einstellung eine eigene Zeile. Links steht, was sie bewirkt. Rechts bedienst du sie.
- Hat ein Abschnitt Änderungen, die du speichern musst, steht unten rechts sein eigener Knopf **Speichern**. Er speichert nur diesen Abschnitt. Du bleibst auf dem Reiter, und Klarix zeigt „Gespeichert.“.
- Der gewählte Reiter steht in der Adresse des Browsers. Lädst du die Seite neu, bleibst du auf demselben Reiter.

## 13.1 Profil

Der Abschnitt **Name und E-Mail** hat drei Zeilen:

- **Benutzername:** Damit meldest du dich an. Du kannst ihn nicht ändern.
- **Anzeigename:** So erscheinst du in der Kopfleiste und im Menü.
- **E-Mail** (freiwillig): Das Feld darf leer bleiben.

Die Änderungen gelten erst nach **Speichern**.

## 13.2 Darstellung: Hell, Dunkel, Sprache, Design

Der Reiter **Darstellung** hat zwei Abschnitte ({{fig:account-appearance}}). Sie unterscheiden sich darin, wo die Einstellung gilt.

**In diesem Browser** wirkt sofort, ohne Speichern, und gilt nur in diesem Browser:

- **Hell oder Dunkel:** das Farbschema. Du schaltest es auch mit dem Knopf unten in der Seitenleiste um (Abschnitt 3.1).
- **Sprache:** Deutsch oder Englisch. Du wechselst sie auch im Benutzermenü. Auch die Meldungen des Servers, zum Beispiel Fehlermeldungen, erscheinen in dieser Sprache.
- **Design:** **Klassisch** oder **Leicht**. Klassisch ist das bekannte, kräftige Aussehen. Leicht ist ruhiger und heller, mit weichen Flächen und feinen Linien. Das Design ist unabhängig davon, ob du Hell oder Dunkel gewählt hast.

**In deinem Konto** wird in deinem Konto gespeichert und gilt auf jedem Gerät. Die Änderungen gelten erst nach **Speichern**:

- **Dashboard-Animationen:** Der Schalter bestimmt, ob die Diagramme bei jedem Aufruf des Dashboards animiert erscheinen.
- **Icon-Stil:** Wählt den Satz von Symbolen, den Klarix für Kategorien nutzt (Material Icons, Material Symbols, Lucide, Phosphor oder Font Awesome). Jede Kachel zeigt drei Beispielsymbole.

![Darstellung einstellen](bilder/account-appearance.png "Die Abschnitte In diesem Browser und In deinem Konto mit den Schaltern Hell und Dunkel, DE und EN sowie Klassisch und Leicht")

## 13.3 Sicherheit: Passwort ändern

Der Reiter **Sicherheit** hat drei Abschnitte: **Passwort ändern**, **Zwei-Faktor-Authentifizierung** und **Sicherheitsschlüssel und Passkeys** ({{fig:account-security}}).

![Passwort und Zwei-Faktor-Schutz](bilder/account-security.png "Die Abschnitte Passwort ändern und Zwei-Faktor-Authentifizierung auf dem Reiter Sicherheit")

So änderst du dein Passwort:

1. Gib im Abschnitt **Passwort ändern** dein **aktuelles Passwort** ein.
2. Gib das **neue Passwort** ein und wiederhole es in der dritten Zeile. Die Regeln siehst du schon beim Tippen.
3. Klicke auf **Passwort ändern**.

Danach beendet Klarix alle anderen Sitzungen mit deinem Konto. Du bleibst an diesem Gerät angemeldet.

## 13.4 Zwei-Faktor-Authentifizierung

Die **Zwei-Faktor-Authentifizierung** (2FA) schützt dein Konto doppelt: durch dein Passwort und durch einen Code, der sich alle 30 Sekunden ändert. Den Code erzeugt eine **Authenticator-App** auf deinem Handy, zum Beispiel Google Authenticator oder Authy.

Der Abschnitt zeigt in der Zeile **Status**, ob der Schutz **Aktiv** oder **Nicht aktiv** ist.

So schaltest du sie ein:

1. Klicke im Abschnitt **Zwei-Faktor-Authentifizierung** auf **Aktivieren**.
2. Scanne den QR-Code mit deiner Authenticator-App. Geht das nicht, tippe den angezeigten Schlüssel von Hand ein.
3. Gib den 6-stelligen Code aus der App ein.
4. Klicke auf **Bestätigen und aktivieren**.
5. Klarix zeigt dir **Wiederherstellungscodes**. Bewahre sie sicher auf. Jeder Code funktioniert genau einmal, falls du keinen Zugriff mehr auf die App hast. Du siehst sie nur dieses eine Mal.

Möchtest du die Authenticator-App wechseln, klickst du in der Zeile **Authenticator-App** auf **Ersetzen**. Klarix fragt dich dafür nach deinem Passwort und dem aktuellen Code (Abschnitt 14.8). Die alte App funktioniert so lange weiter, bis du den neuen Code bestätigt hast. Danach gelten neue Wiederherstellungscodes, die alten verfallen.

Zum Ausschalten gibst du in der Zeile **Passwort** dein Passwort ein und klickst auf **Deaktivieren**. Verlangt der Administrator die Zwei-Faktor-Anmeldung, kannst du sie nicht ausschalten.

## 13.5 Sicherheitsschlüssel und Passkeys

Ein **Sicherheitsschlüssel** ist ein kleines Gerät (zum Beispiel ein USB-Stick), das du an den Rechner steckst. Ein **Passkey** ist ein Schlüssel, den dein Gerät selbst verwaltet, zum Beispiel mit Fingerabdruck oder Gesichtserkennung. Ein Schlüssel dient als zweiter Faktor. Ein Passkey ersetzt Passwort und Code ganz.

Der Abschnitt **Sicherheitsschlüssel und Passkeys** listet deine Schlüssel mit dem Datum der Anlage und der letzten Benutzung. Hast du noch keinen, steht dort „Noch keine Schlüssel“.

1. Klicke im Abschnitt auf **Hinzufügen**.
2. Gib dem Schlüssel auf Wunsch einen Namen, zum Beispiel „Laptop“.
3. Wähle **Sicherheitsschlüssel hinzufügen** oder **Passkey hinzufügen**.
4. Klarix fragt nach deinem Passwort (Abschnitt 14.8). Gib es ein und bestätige.
5. Bestätige im Fenster deines Browsers mit dem Schlüssel oder deiner Biometrie.

Zum Entfernen klickst du neben dem Namen auf das Papierkorb-Symbol und bestätigst mit **Entfernen** und deinem Passwort. Danach kannst du dich mit diesem Schlüssel nicht mehr anmelden.

Die Passwortabfrage schützt dich: Wer nur kurz Zugriff auf eine offene Sitzung hat, kann so keinen eigenen Schlüssel für dein Konto hinterlegen.

> [!HINWEIS] Passkeys und Sicherheitsschlüssel brauchen eine Verbindung über **HTTPS** und einen echten Namen für den Server, keine reine IP-Adresse. Dein Browser meldet, wenn das fehlt.

## 13.6 Hilfe und Info

Der Reiter **Hilfe und Info** hat drei Abschnitte: **Hilfe**, **Über Klarix** und **Lizenzen von Drittanbietern**. Die beiden letzten beschreibt Kapitel {{chapter:about}}.

Im Abschnitt **Hilfe**:

- **Einführung und Hinweise:** Mit **Neu starten** zeigt Klarix die Einführung und die Hinweise aller Seiten noch einmal von vorn.
- **Handbuch:** Mit **Handbuch öffnen** öffnest du dieses Handbuch in einem neuen Tab, an der Stelle, die zu den Einstellungen passt.

# 14 App-Administration {#admin}

Die **App-Administration** ist nur für Benutzer mit der Rolle **Administrator** sichtbar. Hier stellst du alles ein, was die ganze Installation betrifft. Du erreichst sie über die Seitenleiste oder das Zahnrad oben rechts.

![Die App-Administration](bilder/admin-general.png "Die Reiter der App-Administration, die Karten Module und Ankündigungs-Banner und der Knopf Speichern, nummeriert von 1 bis 4")

Die Seite hat sechs **Reiter** ({{fig:admin-general}}, Nummer 1): **Module und Ankündigung**, **Sicherheit**, **System**, **Server**, **Benutzer** und **Aktivitätslog**. Der gewählte Reiter steht in der Adresse. Ein Neuladen bringt dich zurück an dieselbe Stelle.

> [!WARNUNG] Änderungen betreffen alle Benutzer. Deshalb fragt Klarix vor dem Speichern und bei Aktionen an Benutzern **dein Passwort erneut** ab (Abschnitt 14.8).

## 14.1 Benutzer und Rollen

Klarix kennt zwei Rollen:

- **Benutzer:** nutzt Klarix mit den eigenen Daten.
- **Administrator:** darf zusätzlich die App-Administration benutzen.

Jede Person sieht nur ihre eigenen Konten, Buchungen und Planungen. Auch ein Administrator liest nicht die Finanzdaten anderer. Es gibt nur wenige gemeinsame Dinge, etwa die von Klarix vorgegebenen Kategorien.

## 14.2 Module und Ankündigung

Auf dem Reiter **Module und Ankündigung** (Nummer 2 und 3) schaltest du ein:

- **Module:** **Sparziele**, **Kredite** und **Budget** schaltest du für alle Benutzer ein oder aus. Ein ausgeschaltetes Modul verschwindet aus der Seitenleiste und ist auch technisch gesperrt.
- **Ankündigungs-Banner:** ein kurzer Hinweis, den alle angemeldeten Benutzer über der Seite sehen. Du wählst die **Art** (Info, Warnung oder Fehler) und schreibst die **Nachricht**, höchstens 500 Zeichen.

Mit **Speichern** (Nummer 4) übernimmst du alle Änderungen des Reiters.

## 14.3 Sicherheit

Auf dem Reiter **Sicherheit** ({{fig:admin-security}}):

- **Passwort-Richtlinie:** Mindestlänge (8 bis 128 Zeichen), ob ein Großbuchstabe und ob eine Ziffer nötig sind. Sie gilt für neue Passwörter.
- **Zwei-Faktor-Authentifizierung ist Pflicht:** Jeder Benutzer muss sie einrichten, bevor er weitermachen darf. Ein Passkey oder Sicherheitsschlüssel zählt auch.

![Die Sicherheitseinstellungen](bilder/admin-security.png "Die Karten Passwort-Richtlinie und Zwei-Faktor-Authentifizierung")

## 14.4 System: Wartungsmodus und Zwischenspeicher

Auf dem Reiter **System** ({{fig:admin-system}}):

- **Wartungsmodus:** Solange er aktiv ist, können nur Administratoren Klarix benutzen. Alle anderen sehen deine **Nachricht**. Die Anmeldung bleibt offen, damit du dich als Administrator einloggen und den Modus wieder ausschalten kannst.
- **Updates:** Hier schaltest du die automatische Suche nach neuen Versionen ein oder aus und wählst den **Update-Kanal** (Abschnitt 14.5).
- **Datenbank:** zeigt, mit welcher Datenbank Klarix gerade verbunden ist. Das Passwort zeigt Klarix nie. Du kannst die Verbindung hier nicht ändern. Sie wird beim Start über Einstellungen des Servers festgelegt (Kapitel {{chapter:install}}).
- **Zwischenspeicher leeren:** leert gemerkte Sicherheitsdaten, den Wartungsstatus, das Ergebnis der Update-Prüfung und die gelesenen Neuigkeiten.

![Die Systemeinstellungen](bilder/admin-system.png "Die Karten Wartungsmodus, Updates, Datenbank und Zwischenspeicher")

## 14.5 Updates

Klarix prüft regelmäßig, ob eine neue Version erschienen ist: 30 Sekunden nach dem Start und danach alle 12 Stunden. Dafür fragt es nur `api.github.com` ab. Es sendet keine Daten deiner Installation.

Ist eine neue Version da, erscheint in der Kopfleiste ein Hinweis mit der Versionsnummer ({{fig:update-dialog}}). Ein Klick öffnet das Fenster **Updates**. Es zeigt die Neuigkeiten der neuen Version, einen Link zur Release-Seite und die Schritte zum Aktualisieren. Mit **Nach Updates suchen** fragst du sofort nach.

![Das Fenster Updates](bilder/update-dialog.png "Das Fenster Updates mit installierter Version, neuer Version, Neuigkeiten, dem Befehl zum Aktualisieren und der Image-Zeile")

Der **Update-Kanal** bestimmt, welche Versionen du siehst: **Wie dieser Build**, **Release**, **Beta** oder **Nightly**. Ein Release sieht nur Releases. Eine Beta sieht Releases und Betas. Eine Nightly sieht alle. Auf eine ältere Version weist Klarix dich nie hin.

Klarix installiert Updates nicht selbst. Das Fenster zeigt die Schritte für deine Plattform. Klarix erkennt sie selbst:

- **Unraid:** Öffne den Reiter **Docker**, wähle **Check for Updates** und klicke beim Container auf **Update**. Das Feld **Repository** des Containers muss `ghcr.io/sushiflux/klarix:<Tag>` heißen. Der Tag legt den Kanal fest: `nightly`, `beta` oder `latest` (Release).
- **Docker Compose:** Führe `docker compose pull && docker compose up -d` aus. Die Zeile `image:` in der Compose-Datei muss dasselbe Image mit dem passenden Tag nennen.
- **Windows:** Führe den neuen Installer aus.

Den Kanal stellst du in der App-Verwaltung ein (siehe oben). Mehr zu den Plattformen steht in Kapitel {{chapter:install}}. In abgeschotteten Netzen schaltest du die Suche aus. Dann baut Klarix gar keine Verbindung auf.

## 14.6 Benutzer verwalten

Auf dem Reiter **Benutzer** ({{fig:admin-users}}) siehst du alle Konten mit Rolle, letzter Anmeldung und Erstelldatum. Du selbst bist mit „(du)“ markiert.

![Die Benutzerliste](bilder/admin-users.png "Die Liste mit drei Benutzern und den Symbolen zum Bearbeiten, Zurücksetzen und Löschen")

**Neuen Benutzer anlegen** ({{fig:admin-user-dialog}}):

1. Klicke auf **Neuer Benutzer**.
2. Gib **Benutzername**, **Passwort** und **Anzeigename** ein. Die E-Mail-Adresse ist freiwillig.
3. Wähle die **Rolle**.
4. Lass **Passwort bei der ersten Anmeldung ändern** eingeschaltet. Dann wählt die Person gleich ein eigenes Passwort.
5. Klicke auf **Erstellen** und gib dein Passwort zur Bestätigung ein.

![Einen Benutzer anlegen](bilder/admin-user-dialog.png "Das Fenster Neuer Benutzer mit Benutzername, Passwort, Anzeigename, E-Mail, Rolle und Schalter")

Der Benutzername darf Buchstaben, Ziffern und die Zeichen `.` `_` `-` `@` enthalten. Groß- und Kleinschreibung zählt dabei nicht: „Max“ und „max“ sind derselbe Name.

Auch Namen, die nur wie ein vorhandener Name aussehen, zählen als derselbe Name. Ein Beispiel sind Buchstaben in Vollbreite („ｍａｘ“ statt „max“). Klarix lehnt einen solchen Namen als bereits vergeben ab. Klarix speichert den Namen in seiner normalen Form, also „max“. Namen, die Buchstaben verschiedener Schriften mischen, lehnt Klarix mit einer Erklärung ab, zum Beispiel lateinische und kyrillische Buchstaben in einem Namen. Solche Namen können zum Verwechseln ähnlich aussehen. Ein Name in nur einer Schrift ist erlaubt, auch ein rein kyrillischer.

An jedem Benutzer kannst du:

- **Bearbeiten:** Anzeigename, E-Mail und Rolle ändern. Den **letzten Administrator** kannst du nicht zum Benutzer machen oder löschen.
- **Passwort zurücksetzen:** Die Person muss bei der nächsten Anmeldung ein neues wählen. Alle ihre Sitzungen enden. Klarix entfernt außerdem alle Passkeys und Sicherheitsschlüssel des Kontos. Die Person richtet sie danach neu ein.
- **Zwei-Faktor-Authentifizierung zurücksetzen:** für den Fall, dass jemand sein Gerät verloren hat. Alle Sitzungen enden. Auch hier entfernt Klarix alle Passkeys und Sicherheitsschlüssel.

Das Zurücksetzen dient auch dazu, ein Konto zurückzuholen, das in fremde Hände geraten sein könnte. Deshalb bleibt danach kein zweiter Weg ins Konto offen. Im Aktivitätsprotokoll steht, dass Passkeys entfernt wurden und wie viele.
- **Löschen:** Der Benutzer kann sich nicht mehr anmelden. Dein eigenes Konto kannst du nicht löschen.
- **Countdown-Seite:** Im Fenster **Benutzer bearbeiten** schaltest du **Countdown nach der Anmeldung anzeigen** ein. Mit **Eintrag hinzufügen** legst du Einträge mit Datum, Uhrzeit, Titel und Notiz an (Kapitel {{chapter:countdown}}).

> [!HINWEIS] Beim Löschen eines Benutzers bleiben seine Konten, Transaktionen und übrigen Daten in der Datenbank erhalten. Er selbst kann sich nur nicht mehr anmelden.

## 14.7 Server und Aktivitätslog

Der Reiter **Server** ({{fig:admin-server}}) zeigt, wie ausgelastet der Rechner ist: Prozessor, Arbeitsspeicher, Laufwerke und die Datenbank mit Größe und Verbindungen. Mit **Aktualisieren** liest du die Werte neu. Über das Zahnrad an einem Wert legst du Warn- und kritische Schwellen in Prozent fest und gibst ihm auf Wunsch einen Namen.

![Der Server](bilder/admin-server.png "Ringe für Prozessor, Arbeitsspeicher und Laufwerke und darunter die Werte der Datenbank")

Der Reiter **Aktivitätslog** ({{fig:admin-log}}) ist das Protokoll der Installation. Es zeigt Zeitpunkt, Benutzer, Aktion, betroffenes Ziel, Details und IP-Adresse. Du filterst nach **Kategorie** (Anmeldung, Daten, Administration, Fehler) und nach **Aktion** und blätterst durch die Seiten.

![Das Aktivitätslog](bilder/admin-log.png "Die Tabelle mit Zeitpunkt, Benutzer, Aktion, Ziel, Details und IP")

Das Protokoll hält unter anderem fest: Anmeldungen und Fehlversuche, Sperren, Rollenänderungen, Passwort- und Benutzeraktionen, Passkeys, geänderte Einstellungen (nur die Namen, nicht die Werte) und das Leeren des Zwischenspeichers. Klarix bietet keine Möglichkeit, Einträge zu ändern oder zu löschen: Das Protokoll wird nur ergänzt.

## 14.8 Passwort erneut bestätigen

Wenn du etwas speicherst, das alle betrifft, oder Benutzer änderst, öffnet Klarix das Fenster **Zur Sicherheit bestätigen** ({{fig:stepup}}). Dasselbe Fenster erscheint, wenn du für dein eigenes Konto einen Passkey oder Sicherheitsschlüssel hinzufügst oder entfernst und wenn du die Authenticator-App ersetzt. Hast du noch keine Zwei-Faktor-Anmeldung, genügt dafür das Passwort.

1. Gib **dein Passwort** ein.
2. Ist die Zwei-Faktor-Anmeldung bei dir aktiv, gib zusätzlich den **Code** aus der Authenticator-App ein. Ein Wiederherstellungscode geht auch.
3. Klicke auf **Bestätigen**.

![Zur Sicherheit bestätigen](bilder/stepup.png "Das Fenster mit dem Passwortfeld und den Knöpfen Abbrechen und Bestätigen")

Die Bestätigung gilt danach 5 Minuten. Du musst deine Änderung nicht noch einmal eingeben, Klarix führt sie nach der Bestätigung selbst aus.

# 15 Version, Neuigkeiten und Lizenzen {#about}

Diese Angaben stehen unter **Einstellungen** im Reiter **Hilfe und Info** (Abschnitt 13.6, {{fig:about}}). Du erreichst sie über das Benutzermenü. Sie sieht jeder Benutzer.

![Der Reiter Hilfe und Info](bilder/about.png "Der Reiter mit den Abschnitten Hilfe, Über Klarix und Lizenzen von Drittanbietern")

Du findest dort:

- im Abschnitt **Über Klarix** die **Version** von Klarix und den **Kanal** (Release, Beta oder Nightly), den Knopf **Neuigkeiten anzeigen** und den Link **Projekt auf GitHub**, wo du Fehler und Wünsche melden kannst,
- im Abschnitt **Lizenzen von Drittanbietern** die **Lizenzliste**: jede Komponente, auf der Klarix aufbaut, mit Version, Lizenz und Lizenztext (Kapitel {{chapter:license}}). Die Liste ist zuerst eingeklappt und nennt nur die Zahl der Komponenten. Mit **Lizenzliste anzeigen** klappst du sie auf, mit **Lizenzliste ausblenden** wieder zu. Lädst du die Seite neu, bleibt sie aufgeklappt.

## 15.1 Was ist neu

Nach einem Update öffnet Klarix einmal das Fenster **Was ist neu** ({{fig:whatsnew}}). Es zeigt die Änderungen seit deinem letzten Besuch, nach Bereichen geordnet, jede Zeile mit einem Etikett: **Neu**, **Geändert**, **Behoben**, **Sicherheit**, **Entfernt** oder **Veraltet**. Administratoren sehen zusätzlich den Block **Für Admins** mit Änderungen, die nur die Installation betreffen.

![Was ist neu](bilder/whatsnew.png "Das Fenster Was ist neu mit einer Version, den Bereichen und dem Block Für Admins")

Du schließt das Fenster mit **Schließen**. Danach öffnet es sich nicht von selbst wieder. Mit **Neuigkeiten anzeigen** unter **Einstellungen** im Reiter **Hilfe und Info** rufst du es jederzeit auf.

# 16 Installation und Betrieb {#install}

Dieses Kapitel ist für Personen, die Klarix auf einem Server einrichten.

## 16.1 Was du brauchst

Klarix besteht aus zwei Teilen:

- **Klarix selbst:** ein Programm (als Docker-Container oder als Windows-Installer), das die Webseite ausliefert.
- **Eine PostgreSQL-Datenbank:** Darin speichert Klarix alle Daten. PostgreSQL ist ein freies Datenbankprogramm. Empfohlen ist **PostgreSQL 19**; **PostgreSQL 18** funktioniert ebenfalls. Die Datenbank und ihr Benutzer müssen **vor dem ersten Start** existieren. Klarix legt die Tabellen beim Start selbst an.

> [!WARNUNG] **Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt, Klarix läuft nur mit **PostgreSQL**. Übertrage deine Daten **vor dem Update** nach PostgreSQL; eine automatische Umwandlung gibt es nicht. Ist in deiner Einrichtung noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt (oder ein anderer unbekannter Wert), bricht Klarix beim Start mit einer klaren Meldung ab und läuft nicht mit etwas anderem weiter. Entferne die Einstellung `DB_PROVIDER` oder setze sie auf `postgres` und trage `DB_HOST`, `DB_USER` und `DB_PASSWORD` ein.

Sobald Klarix läuft, erreichst du es im Browser über die Adresse des Servers und einen Port, zum Beispiel `http://192.0.2.10:8080`. Die Voreinstellung für den Port ist **8080**. Im Container hört Klarix immer auf Port 80, den Port auf dem Server legst du selbst fest.

## 16.2 Docker

Das fertige Image heißt `ghcr.io/sushiflux/klarix`. Es gibt drei **Kanäle** als Tags:

| Tag | Inhalt |
|---|---|
| `latest` | nur vollständige Releases (Standard) |
| `beta` | Betas und Releases |
| `nightly` | Nightlies und Releases |
| Versionsnummer, zum Beispiel `2026.11.12` | genau diese Version |

Ein Beispiel mit Docker Compose, das auch die Datenbank startet. Ersetze `<eigenes-langes-passwort>` an beiden Stellen durch dasselbe, zufällig erzeugte Passwort (zum Beispiel mit `openssl rand -hex 24`); Beispielwerte gibt es hier bewusst nicht:

```yaml
services:
  db:
    image: postgres:19
    restart: unless-stopped
    environment:
      POSTGRES_DB: klarix
      POSTGRES_USER: klarix_user
      POSTGRES_PASSWORD: <eigenes-langes-passwort>
    volumes:
      - db-data:/var/lib/postgresql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U klarix_user -d klarix"]
      interval: 5s
      retries: 10

  klarix:
    image: ghcr.io/sushiflux/klarix:latest
    restart: unless-stopped
    depends_on:
      db:
        condition: service_healthy
    ports:
      - "8080:80"
    volumes:
      - klarix-data:/data
    environment:
      DB_HOST: db
      DB_PORT: "5432"
      DB_NAME: klarix
      DB_USER: klarix_user
      DB_PASSWORD: <eigenes-langes-passwort>
      ALLOWED_HOSTS: klarix.example.com
      PUID: "1000"
      PGID: "1000"
    security_opt:
      - no-new-privileges:true
    cap_drop: [ALL]
    cap_add: [CHOWN, SETUID, SETGID]
    read_only: true
    tmpfs:
      - /tmp

volumes:
  db-data:
  klarix-data:
```

1. Speichere die Datei als `docker-compose.yml` und passe die Werte an.
2. Starte mit `docker compose up -d`.
3. Öffne `http://<Server>:8080` und richte das erste Konto mit dem Setup-Code ein (Abschnitt 2.1). Den Code zeigt dir `docker compose logs klarix`. Suche die Zeile „Ersteinrichtung offen“. Das Log bleibt bei einem Neustart erhalten. Legst du den Container neu an, ist es leer. Dann hilft die Datei: `docker compose exec -u 99:100 klarix cat /data/setup-code.txt` (mit deinen Werten für `PUID` und `PGID`, falls du sie geändert hast).

Gut zu wissen:

- Der Container läuft **nie als root**. Mit `PUID` und `PGID` legst du den Benutzer fest. Der Wert `0` wird abgelehnt.
- Alles, was Klarix schreibt, liegt im Volume `/data`: die erzeugten Schlüssel (Datei `klarix_secrets.env`, bei Installationen aus der Fluxo-Zeit `fluxo_secrets.env`), und der Setup-Code. Das Protokoll schreibt Klarix nicht in eine Datei, sondern auf die Konsole des Containers (`docker compose logs klarix`). Die Schlüssel erzeugt Klarix beim ersten Start selbst. Du musst sie nirgends eintragen.
- Das Wurzel-Dateisystem des Containers ist schreibgeschützt. Das ist beabsichtigt.

## 16.3 Unraid

Unraid ist ein Betriebssystem für Heimserver. Klarix hat dafür eine fertige Vorlage.

1. Lege in deiner PostgreSQL-Datenbank eine Datenbank und einen Benutzer an, zum Beispiel mit `CREATE DATABASE klarix;` und `CREATE USER klarix_user WITH PASSWORD '<Passwort>';` und `GRANT ALL PRIVILEGES ON DATABASE klarix TO klarix_user;`.
2. Öffne in Unraid den Reiter **Docker** und lege den Container **Klarix** aus der Vorlage an.
3. Fülle die Felder aus: **Web UI Port** (Standard 8080), **App Data** (Standard `/mnt/user/appdata/klarix`) und **Database Host**, **Port**, **Name**, **User** und **Password**.
4. Trage bei **Allowed Hosts** den Namen ein, unter dem du Klarix aufrufst (Abschnitt 16.5). Der Eintrag **Trusted Proxies** ist nur nötig, wenn ein Reverse Proxy davor steht.
5. Klicke auf **Apply** und öffne `http://<Unraid-IP>:8080`.
6. Richte das erste Konto mit dem Setup-Code ein. Du findest ihn im Log: Klicke im Reiter **Docker** auf das Symbol von Klarix und wähle **Logs**. Suche die Zeile „Ersteinrichtung offen“. Alternativ liegt er in `/mnt/user/appdata/klarix/setup-code.txt`. Öffne die Datei in der Shell des Unraid-Servers. Die Konsole des Containers kann sie nicht lesen.

Die Vorlage startet den Container schon mit den Sicherheitseinstellungen (`PUID` 99 und `PGID` 100, nur drei Rechte, schreibgeschütztes Dateisystem). Verändere sie nur, wenn du weißt, warum.

Updates installierst du im Docker-Reiter: **Check for Updates**, dann **Update**. Für Betas oder Nightlies stellst du den Tag im Feld **Repository** der Vorlage auf `:beta` oder `:nightly` um.

## 16.4 Windows Server (Installer)

Für Windows Server gibt es einen **Installer**. Er richtet Klarix unter **IIS** ein. IIS ist der Webserver von Windows.

1. Lade `klarix-setup-<Version>-server.exe` von der Release-Seite des Projekts. Daneben liegt eine Datei mit der Endung `.sha256`.
2. Prüfe die Datei mit PowerShell: `(Get-FileHash .\klarix-setup-<Version>-server.exe -Algorithm SHA256).Hash.ToLower()`. Das Ergebnis muss mit dem Inhalt der `.sha256`-Datei übereinstimmen.
3. Führe die Datei **als Administrator** aus.
4. Wähle im Assistenten das **Installationsverzeichnis** (Standard `C:\inetpub\klarix`).
5. Gib den **Hostnamen oder die IP** des Servers ein. Der Name wird automatisch in die erlaubten Hostnamen (`ALLOWED_HOSTS`) eingetragen.
6. Wähle den **Port** (Standard 8080). Der Installer testet ihn mit einem echten Versuch. Ist er belegt, zeigt er dir das belegende Programm und schlägt einen freien Port vor.
7. Gib die **PostgreSQL-Verbindung** ein: Host, Port, Datenbankname, Benutzer, Passwort.
8. Schließe die Installation ab und öffne `http://<Hostname>:<Port>`.

Der Installer aktiviert IIS bei Bedarf, lädt das **ASP.NET Core 11 Hosting Bundle** von Microsoft (nur mit gültiger Signatur) und richtet Website und Anwendungspool ein. Dafür braucht der Server beim Installieren eine Internetverbindung. Er erzeugt die Schlüssel zufällig und setzt Berechtigungen: Der Programmordner ist schreibgeschützt, nur der Ordner `klarix-data` und die Protokolle sind beschreibbar.

Unter IIS gibt es kein sichtbares Log von Klarix. Den Setup-Code findest du deshalb nur in `<Installationsverzeichnis>\klarix-data\setup-code.txt`. Die Datei ist für normale Benutzer nicht lesbar, öffne sie als Administrator.

**Update:** Führe den neuen Installer über die bestehende Installation aus. Verbindung, Port und Schlüssel bleiben erhalten. Mache vorher eine Sicherung der Datenbank (Kapitel {{chapter:backup}}).

**Deinstallieren:** Systemsteuerung, Programme, Klarix. Website und Anwendungspool werden entfernt. Die Datenbank und der Ordner `klarix-data` bleiben erhalten.

> [!HINWEIS] Der Installer richtet eine Website mit gewöhnlichem HTTP ein. Die automatische Sitzungserneuerung braucht eine HTTPS-Verbindung. Betreibe Klarix deshalb besser hinter einem Reverse Proxy mit HTTPS (Abschnitt 16.5), sonst musst du dich öfter neu anmelden.

## 16.5 Erlaubte Hostnamen und Reverse Proxy

Zwei Einstellungen schützen deine Installation. Sie haben je einen Namen, den du beim Server einträgst.

**ALLOWED_HOSTS: erlaubte Hostnamen**

Klarix antwortet nur auf Namen, die du erlaubst. So kann niemand mit einem fremden Namen auf deinen Server zugreifen. Der Aufruf über `localhost`, `*.localhost` und über jede IP-Adresse geht immer.

- Rufst du Klarix über einen Namen auf, etwa `klarix.example.com`, **musst** du ihn in `ALLOWED_HOSTS` eintragen. Mehrere Namen trennst du mit Komma, Semikolon oder Leerzeichen. `*.example.com` erlaubt alle Unterdomänen.
- Fehlt der Name, antwortet Klarix mit der Meldung „Unbekannter Hostname … Der Betreiber muss ihn in ALLOWED_HOSTS eintragen.“.

**TRUSTED_PROXIES: vertrauenswürdige Reverse Proxys**

Ein **Reverse Proxy** ist ein Programm vor Klarix (zum Beispiel Nginx Proxy Manager oder Caddy), das den Verkehr annimmt, HTTPS bereitstellt und an Klarix weitergibt. Der Proxy meldet Klarix die echte Adresse des Besuchers und ob die Verbindung HTTPS war. Klarix glaubt das nur Proxys, die du angibst.

- Trage die IP-Adresse oder das Netz (zum Beispiel `172.18.0.0/16`) des Proxys in `TRUSTED_PROXIES` ein.
- Ohne Eintrag ignoriert Klarix diese Angaben. Dann gelten für alle Besucher dieselbe Adresse (das stört die Begrenzung der Anmeldeversuche), und **Passkeys funktionieren nicht**, weil Klarix die HTTPS-Verbindung nicht erkennt. Im Protokoll steht „X-Forwarded-Header von … ignoriert“, mit der Adresse zum Eintragen.
- Steht kein Proxy davor, lass `TRUSTED_PROXIES` leer.

> [!WARNUNG] Neu seit dieser Version: Hinter einem Reverse Proxy musst du `ALLOWED_HOSTS` und `TRUSTED_PROXIES` setzen. Eine bestehende Installation, die du über einen Namen aufrufst, zeigt sonst nach dem Update die Meldung über den unbekannten Hostnamen.

## 16.6 Weitere Einstellungen

Du setzt sie als Umgebungsvariablen des Containers oder, beim Windows-Installer, in der Datei `appsettings.Production.json` im Ordner `klarix-backend` (danach startest du die Website im IIS-Manager neu).

| Einstellung | Bedeutung |
|---|---|
| `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | Verbindung zu PostgreSQL |
| `ALLOWED_HOSTS` | erlaubte Hostnamen (Abschnitt 16.5) |
| `TRUSTED_PROXIES` | vertrauenswürdige Reverse Proxys (Abschnitt 16.5) |
| `FINTS_ALLOW_PRIVATE_HOSTS` | Standard `false`. Mit `true` erlaubt Klarix auch FinTS-Adressen im eigenen Netz, nur für einen Bank-Testserver oder ein FinTS-Gateway bei dir zu Hause. Unbestimmte, Multicast-, reservierte und Cloud-Metadaten-Adressen bleiben immer gesperrt. Ein ausgehender Proxy (`HTTPS_PROXY`) wird für FinTS nicht benutzt: Klarix braucht direkten Zugang zu den Banken im Internet. |
| `PUID`, `PGID` | Benutzer und Gruppe, unter denen der Container läuft (Standard 99 und 100) |
| `Encryption__PreviousKey` | nur für einen Schlüsselwechsel: der bisherige Schlüssel, damit gespeicherte Bankzugangsdaten beim nächsten Start umgeschlüsselt werden |
| `UPDATE_REPOSITORY`, `UPDATE_API_BASE` | selten nötig: ein anderes Projekt oder ein Spiegel für die Update-Suche |

Die beiden Schlüssel von Klarix (für die Anmeldung und für die Verschlüsselung der Bankdaten) erzeugt Klarix beim ersten Start selbst. Sie müssen mindestens 32 Zeichen lang sein und dürfen kein bekannter Platzhalter sein. Sonst verweigert Klarix den Start.

## 16.7 Aktualisieren

1. Sichere die Datenbank und den Datenordner (Kapitel {{chapter:backup}}).
2. **Docker:** `docker compose pull && docker compose up -d`. **Unraid:** im Docker-Reiter **Check for Updates**, dann **Update**. **Windows:** den neuen Installer ausführen.
3. Öffne Klarix. Es legt neue Datenbank-Tabellen von selbst an. Beim ersten Start nach einem Update schlüsselt Klarix gespeicherte Bankzugangsdaten auf das aktuelle, stärkere Verfahren um.
4. Als Administrator siehst du unter **Was ist neu** den Block **Für Admins**. Lies ihn, wenn eine Einstellung nötig ist.

## 16.8 Umstieg von Fluxo {#from-fluxo}

Klarix hieß früher **Fluxo**. Nur der Name hat sich geändert. Deine Daten, Konten, Anmeldungen und Einstellungen bleiben, wie sie sind. Dieser Abschnitt sagt dir, was du bei einer bestehenden Installation tun musst und was nicht.

**Für alle, die Klarix benutzen**

- Du musst nichts tun. Melde dich wie gewohnt an. Hast du die Seite während des Updates offen gelassen, lade sie einmal neu.
- Deine Einstellungen im Browser (Hell oder Dunkel, Sprache, Design) bleiben erhalten.
- Die Zwei-Faktor-Anmeldung funktioniert weiter. In deiner Authenticator-App heißt der Eintrag weiter „Fluxo“. Das ist nur eine Beschriftung, die Codes stimmen. Neu eingerichtete Einträge heißen „Klarix“.
- Passkeys und Sicherheitsschlüssel bleiben gültig, solange du Klarix unter derselben Adresse (demselben Hostnamen) aufrufst.

**Für alle, die Klarix betreiben**

1. Sichere vorher die Datenbank und den Datenordner (Kapitel {{chapter:backup}}).
2. **Ändere den Datenordner nicht.** Behalte den bisherigen Ordner oder das bisherige Volume, auch wenn es noch `fluxo` im Namen trägt. Lege **keinen** neuen, leeren Ordner an: Klarix würde dort neue Schlüssel erzeugen, und die gespeicherten Bankzugangsdaten wären nicht mehr lesbar.
3. Die Schlüsseldatei im Datenordner heißt bei älteren Installationen `fluxo_secrets.env`. Klarix benutzt sie weiter, benennt sie nie um und legt daneben keine zweite an. Neue Installationen nutzen `klarix_secrets.env`.
4. Tausche nur das **Image**: statt des bisherigen Fluxo-Images `ghcr.io/sushiflux/klarix` (Abschnitt 16.2).
   - **Docker:** Ändere `image:` und starte mit `docker compose pull && docker compose up -d`. Das Volume und die `DB_*`-Werte bleiben.
   - **Unraid:** Öffne den **bestehenden** Container zum Bearbeiten und ändere nur das Feld **Repository**. Lass den Pfad bei **App Data** unverändert. Installiere Klarix nicht neu aus der Vorlage, sonst entsteht ein leerer Datenordner.
   - **Windows:** Führe den neuen Installer über die bestehende Installation aus. Er erkennt die alten Ordner (`fluxo-backend`, `fluxo-frontend`, `fluxo-data`) und benutzt sie weiter. Port und Verbindung bleiben. Website und Anwendungspool im IIS heißen jetzt `Klarix`; der Installer entfernt die alte Website `Fluxo`. Die Verknüpfungen im Startmenü werden ersetzt.
5. Setze `DB_NAME` ausdrücklich auf den Namen deiner bestehenden Datenbank. Ist `DB_NAME` nicht gesetzt, nimmt Klarix weiter den Namen `fluxo`.
6. Hast du eigene Einstellungen für die Protokollstufe, benenne sie um: aus `Logging__LogLevel__Fluxo.Api.…` wird `Logging__LogLevel__Klarix.Api.…`. Die alten Namen wirken nicht mehr.
7. Protokollzeilen beginnen jetzt mit `[Klarix]` statt `[Fluxo]`. Suchst du im Protokoll danach, passe die Suche an.
8. Die Variablen `FLUXO_CHANNEL` und `FLUXO_HEALTH_PORT` heißen jetzt `KLARIX_CHANNEL` und `KLARIX_HEALTH_PORT`. Die alten Namen liest Klarix noch für eine Version. Danach brauchst du die neuen.

> [!HINWEIS] Beim ersten Start nach dem Umstieg schlüsselt Klarix gespeicherte Bankzugangsdaten auf das aktuelle Verfahren um, wenn deine Version noch das alte benutzt (Abschnitt 16.7). Ein Zurück auf die alte Version geht danach nur mit der Sicherung von vorher.

# 17 Datensicherung und Wiederherstellung {#backup}

Klarix speichert Daten an **zwei Orten**. Sichere **beide**, und zwar möglichst zur selben Zeit:

| Was | Wo | Wozu |
|---|---|---|
| Die **Datenbank** | in PostgreSQL | Konten, Buchungen, Budgets, Benutzer, Einstellungen |
| Der **Datenordner** | bei Docker `/data`, bei Unraid `/mnt/user/appdata/klarix`, bei Windows `klarix-data` (bei Installationen aus der Fluxo-Zeit `/mnt/user/appdata/fluxo` und `fluxo-data`) | Schlüssel und Signaturschlüssel |

> [!WARNUNG] Ohne den Verschlüsselungsschlüssel im Datenordner kann Klarix die gespeicherten Bankzugangsdaten nicht mehr lesen. Die Bankverbindungen müsstest du dann neu anlegen. Sichere den Ordner deshalb zusammen mit der Datenbank.

## 17.1 Sichern

1. **Datenbank:** Erzeuge eine Sicherungsdatei mit dem Werkzeug von PostgreSQL, zum Beispiel `pg_dump -h <Host> -U <Benutzer> -d klarix -Fc -f klarix-2026-11-26.dump`.
2. **Datenordner:** Kopiere den ganzen Ordner (bei Docker das Volume `klarix-data`).
3. Lege beide Sicherungen auf einem **anderen** Datenträger oder Rechner ab.
4. Wiederhole das regelmäßig, zum Beispiel automatisch jede Nacht.

## 17.2 Wiederherstellen

1. Stoppe Klarix.
2. Spiele die Datenbank zurück, zum Beispiel mit `pg_restore -h <Host> -U <Benutzer> -d klarix --clean --if-exists klarix-2026-11-26.dump`.
3. Stelle den Datenordner mit denselben Dateien wieder her.
4. Starte Klarix und melde dich an.

Prüfe deine Sicherung ab und zu, indem du sie auf einem Testrechner wiederherstellst. Nur eine Sicherung, die sich zurückspielen lässt, hilft im Ernstfall.

# 18 Datenschutz: Was wo gespeichert wird {#privacy}

Klarix läuft auf deinem eigenen Server. Du entscheidest, wer darauf zugreift.

**Auf dem Server, in der Datenbank:**

- Benutzerkonten mit Namen, Anzeigename und (freiwillig) E-Mail-Adresse. Passwörter speichert Klarix nie im Klartext, nur als nicht umkehrbare Prüfwerte.
- Deine Konten, Buchungen, Kategorien, Budgets, Sparziele und Kredite.
- Die **Zugangsdaten zu deiner Bank** (Benutzername und PIN). Sie sind mit AES-256-GCM verschlüsselt. Den Schlüssel dafür hält Klarix im Datenordner, getrennt von der Datenbank.
- Die Aktivitätsprotokoll-Einträge mit Zeitpunkt, Aktion und IP-Adresse.
- Angemeldete Sitzungen, als Prüfwert (Hash) des Erneuerungs-Tokens.

**Im Datenordner auf dem Server:** die Schlüssel von Klarix und, bis zur Einrichtung, der Setup-Code.

**In deinem Browser:** die Anmeldung (ein Token), die Wahl von Hell oder Dunkel, Sprache und Design, das zuletzt gewählte Konto in der Kontoauswahl, welche Hinweise der Live-Hilfe du gesehen hast, der Zustand der Seitenleiste und einige Ansichten wie der Dashboard-Zeitraum. Ein Cookie dient der Erneuerung der Anmeldung. Es ist für Skripte der Seite unsichtbar und wird nur an Klarix geschickt.

**Mit wem Klarix spricht:**

- mit **deiner Bank**, wenn du Umsätze abrufst (direkt, über FinTS),
- mit **api.github.com**, um nach neuen Versionen zu suchen. Die Anfrage enthält keine Daten deiner Installation. Ein Administrator kann sie ausschalten.

Klarix nutzt keine Werbe- oder Analyse-Dienste und lädt keine Schriften oder Skripte von fremden Servern. Auch die Vorschläge für Kategorien und die Auffälligkeiten werden auf deinem Server berechnet.

# 19 Fehlerbehebung und häufige Fragen {#troubleshooting}

Jede Fehlermeldung von Klarix ist vollständig lesbar und hat eine **Fehler-ID**. Mit **Kopieren** übernimmst du sie. Ein Administrator findet die Fehler-ID im Protokoll des Servers mit dem Zusatz „Fehler-ID“ und dem technischen Grund.

## 19.1 Anmeldung und Konto

**Ich sehe nach dem ersten Aufruf kein Konto und kenne den Setup-Code nicht.**
Bei Docker und Unraid steht der Code im Log von Klarix (Zeile „Ersteinrichtung offen“) und in der Datei `setup-code.txt` im Datenordner (Abschnitt 2.1). Unter Windows Server gibt es nur die Datei. Fehlt die Datei, starte den Server neu: Solange noch kein Konto existiert, erzeugt er die Datei neu und schreibt den Code wieder ins Log. Ist das Log nach dem Neuanlegen des Containers leer, starte ihn einmal neu oder lies die Datei.

**Klarix meldet „Setup-Code“ ist falsch.**
Prüfe, ob du den ganzen Code kopiert hast (8 Blöcke zu je 4 Zeichen). Striche, Leerzeichen und Großschreibung spielen keine Rolle.

**Mein Konto ist gesperrt.**
Nach fünf falschen Versuchen wartet Klarix 15 Minuten, danach doppelt so lange, höchstens 4 Stunden. Warte ab. Es gibt keinen Knopf zum Entsperren.

**Ich habe mein Passwort vergessen.**
Bitte einen Administrator, es zurückzusetzen (Abschnitt 14.6). Du wählst bei der nächsten Anmeldung ein neues.

**Ich habe als einziger Administrator mein Passwort vergessen.**
Klarix hat bewusst keinen Not-Zugang ohne Passwort. Lege deshalb ein zweites Administratorkonto an und richte einen Passkey oder die Zwei-Faktor-Anmeldung mit Wiederherstellungscodes ein.

**Nach dem Abmelden oder nach langer Pause sehe ich einen Fehler.**
Das Abmelden beendet deine Sitzung immer, auch wenn die Anmeldung schon abgelaufen ist. Danach landest du auf der Anmeldeseite.

**Klarix meldet „Zu viele Anfragen“.**
Du hast in kurzer Zeit sehr viele Aktionen ausgelöst. Die Meldung nennt, nach wie vielen Sekunden du es wieder versuchen kannst. Warte so lange.

**Ich habe das Gerät mit der Authenticator-App verloren.**
Nutze einen Wiederherstellungscode. Hast du keinen mehr, setzt ein Administrator deine Zwei-Faktor-Anmeldung zurück (Abschnitt 14.6).

**Ich werde laufend abgemeldet.**
Nach 8 Minuten ohne Eingabe warnt Klarix, nach 10 Minuten meldet es dich ab. Läuft Klarix ohne HTTPS (zum Beispiel beim Windows-Installer), kann die stille Erneuerung der Anmeldung nicht arbeiten (Abschnitt 16.4).

## 19.2 Erreichbarkeit

**Ich sehe „Unbekannter Hostname …“.**
Der Name, unter dem du Klarix aufrufst, steht nicht in `ALLOWED_HOSTS`. Trage ihn ein (Abschnitt 16.5) und starte Klarix neu. Über die IP-Adresse geht es immer.

**Hinter dem Reverse Proxy gehen Passkeys nicht oder alle Besucher gelten als dieselbe Person.**
Die Adresse des Proxys fehlt in `TRUSTED_PROXIES` (Abschnitt 16.5).

**Klarix zeigt „offline“ oder „Wartung“.**
Bei „offline“ antwortet der Server nicht. Prüfe, ob der Container und die Datenbank laufen. Bei „Wartung“ ist der Wartungsmodus aktiv (Abschnitt 14.4). Nur ein Administrator kann ihn ausschalten.

**Klarix startet nicht und der Container beendet sich.**
Lies das Protokoll des Containers. Klarix nennt den Grund: zum Beispiel fehlende Datenbank-Einstellungen, ein nicht beschreibbarer Datenordner, `PUID` oder `PGID` mit dem Wert 0, ein zu kurzer oder bekannter Platzhalter-Schlüssel oder eine nicht mehr gültige Datenbank-Einstellung (Abschnitt 16.1).

## 19.3 Bank und Umsätze

**Der Abruf wartet nur auf eine Bestätigung.**
Bestätige die Anfrage in der Banking-App oder gib die TAN ein (Abschnitt 5.4). Nach 2 Minuten ohne Antwort bricht Klarix ab. Versuche es erneut.

**Die Bank lehnt den Abruf ab.**
Prüfe Benutzername, PIN und IBAN. Die Zugangsdaten lassen sich nach dem Anlegen nicht ändern. Lösche die Verbindung und lege sie mit den richtigen Daten neu an. Prüfe außerdem die FinTS-URL. Sie muss mit `https://` beginnen und zu deiner Bank gehören.

**Klarix meldet „FinTS-Adresse nicht zulässig“.**
Der Name der FinTS-URL lässt sich nicht auflösen, oder er zeigt auf eine Adresse im eigenen Netz oder auf den Server selbst. Prüfe die Schreibweise der URL. Betreibst du einen Bank-Testserver im eigenen Netz, setze als Betreiber `FINTS_ALLOW_PRIVATE_HOSTS=true` (Abschnitt 16.6).

**Klarix meldet „Zugangsdaten nicht lesbar“.**
Der Verschlüsselungsschlüssel wurde geändert, und die bisherigen Bankzugangsdaten lassen sich nicht mehr entschlüsseln. Klarix startet trotzdem. Lösche die betroffene Bankverbindung und lege sie mit den Zugangsdaten neu an. Als Betreiber kannst du den alten Schlüssel vorübergehend als `Encryption__PreviousKey` eintragen (Abschnitt 16.6).

**Es fehlen Buchungen.**
Klarix legt keine Buchung doppelt an. Hole die Umsätze noch einmal ab. Manche Banken liefern ältere Umsätze nur eine begrenzte Zeit.

**Ich kann eine Buchung nicht löschen.**
Buchungen aus einer Bankanbindung sind gesperrt (Abschnitt 6.3).

## 19.4 Updates

**Die Update-Suche meldet, dass die Quelle nicht gefunden wurde.**
Die Veröffentlichungen des Projekts sind dann für die Suche nicht erreichbar. Die Meldung ist ein Hinweis, kein Fehler deiner Installation. Klarix fragt bei der nächsten Suche neu. In abgeschotteten Netzen schaltest du die Suche aus (Abschnitt 14.5).

**Nach einem Update mit dem Windows-Installer muss ich mich neu anmelden.**
Hat der Installer einen unsicheren alten Schlüssel durch einen neuen ersetzt, müssen sich alle Benutzer einmal neu anmelden. Das ist gewollt.

# 20 Lizenz {#license}

Klarix ist **source-available**: Der Quelltext ist öffentlich einsehbar, aber Klarix ist kein „Open Source“ im Sinne der Open-Source-Definition. Der Code steht unter der **PolyForm Shield License 1.0.0**. Die Lizenz liegt Klarix im Projekt bei (Datei `LICENSE`).

Kurz gefasst (eine einfache Zusammenfassung, **keine Rechtsberatung**; maßgeblich ist der Lizenztext):

- Du darfst Klarix kostenlos nutzen, privat und geschäftlich.
- Du darfst es für den eigenen Gebrauch ändern.
- Nicht erlaubt ist, ein Produkt anzubieten, das mit Klarix im Wettbewerb steht.
- Es gibt keine Gewährleistung.

Die Pflichthinweise und eine Zusatzerlaubnis für die mitgelieferte Bibliothek libfintx (LGPL-3.0) stehen in der Datei `NOTICE` im Projekt. Der Name „Klarix“ und das Logo gehören nicht zur Code-Lizenz. Die Lizenzen aller anderen verwendeten Komponenten siehst du in Klarix unter **Einstellungen** im Reiter **Hilfe und Info** (Kapitel {{chapter:about}}).

# 21 Begriffe {#terms}

| Begriff | Bedeutung |
|---|---|
| Administrator | Benutzer mit der Rolle, die die App-Administration benutzen darf |
| Authenticator-App | App auf dem Handy, die alle 30 Sekunden einen Code für die Anmeldung erzeugt |
| BIC | Internationaler Code einer Bank (Bank Identifier Code), 8 oder 11 Zeichen |
| BLZ | Bankleitzahl, 8 Ziffern |
| Docker | Programm, mit dem Anwendungen in abgeschlossenen „Containern“ laufen |
| FinTS | Schnittstelle, über die deutsche Banken Programmen den Zugriff auf Konten erlauben (früher HBCI) |
| FinTS-URL | Internetadresse, unter der eine Bank FinTS anbietet |
| HTTPS | verschlüsselte Verbindung zwischen Browser und Server |
| IIS | Webserver von Windows |
| Kanal | Art der Veröffentlichung: Release (stabil), Beta oder Nightly (Vorabversionen) |
| Passkey | Schlüssel, den dein Gerät verwaltet und der Passwort und Code ersetzt |
| PostgreSQL | freies Datenbankprogramm, in dem Klarix alle Daten speichert |
| Reverse Proxy | Programm vor Klarix, das Verbindungen annimmt und weiterleitet |
| Setup-Code | einmaliger Code für das erste Administratorkonto |
| TAN | einmalige Zahl, mit der du einen Vorgang bei der Bank bestätigst |
| Zwei-Faktor-Authentifizierung (2FA) | Anmeldung mit Passwort und zusätzlichem Code |
