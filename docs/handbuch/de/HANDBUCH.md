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
2. Die **Kopfleiste** oben: Sie hat Hilfe, Handbuch, Info und dein Benutzermenü.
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
3. **Info (i):** Öffnet in den Einstellungen den Reiter „Hilfe und Info“ (Abschnitt 13.6). Dort stehen Version, Hilfe und Lizenzen. Bei Administratoren zeigt das Symbol zusätzlich den Stand der Updates (siehe unten).
4. **Zahnrad:** Nur für Administratoren. Führt zur App-Administration.
5. **Dein Name:** Öffnet das Benutzermenü. Daneben meldest du dich mit dem Pfeil-Symbol ab. Das Abmelden beendet deine Sitzung immer, auch wenn du lange nichts getan hast.

Auf kleinen Bildschirmen blendet Klarix das Buch-Symbol aus, damit alles in die Leiste passt. Das Info-Symbol bleibt neben dem Fragezeichen.

Bei Administratoren trägt das Info-Symbol eine kleine **Markierung**, wenn es etwas zu Updates zu sehen gibt ({{fig:topbar-info-mark}}):

1. Ein **Punkt**: Ein Update ist verfügbar.
2. Ein **Ring** mit Punkt: Klarix installiert gerade ein Update. Der Ring füllt sich mit dem Fortschritt. Er dreht sich, während Klarix neu startet.
3. Ein **Warndreieck**: Die Suche oder die Installation ist fehlgeschlagen.

![Die Markierungen am Info-Symbol](bilder/topbar-info-mark.png "Das Info-Symbol mit Punkt, mit Ring und Punkt und mit Warndreieck, nummeriert von 1 bis 3")

Bleibt der Mauszeiger auf dem Symbol, nennt ein Hinweistext den Zustand, zum Beispiel „Info · Update verfügbar“. Schlägt nur die automatische Suche fehl, zeigt das Symbol nichts an. Wer kein Administrator ist, sieht immer das einfache Symbol ohne Markierung.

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

Unter **Einstellungen** stellst du alles ein, was nur dich betrifft. Du öffnest die Seite über das Benutzermenü: Klicke oben auf deinen Namen und dann auf **Einstellungen** (Abschnitt 3.4). Zum Reiter **Hilfe und Info** kommst du auch direkt mit dem **i** in der Kopfleiste.

Die Seite hat vier **Reiter** ({{fig:account}}). Ein Reiter ist eine Leiste mit Karteikarten: Du klickst auf einen Namen und siehst darunter den passenden Teil der Seite.

![Die Seite Einstellungen](bilder/account.png "Die Reiter Profil, Darstellung, Sicherheit und Hilfe und Info und darunter der Abschnitt Name und E-Mail")

| Reiter | Was du dort einstellst |
|---|---|
| Profil | Anzeigename und E-Mail (Abschnitt 13.1) |
| Darstellung | Hell oder Dunkel, Sprache, Design, Dashboard-Animationen und Icon-Stil (Abschnitt 13.2) |
| Sicherheit | Passwort, Zwei-Faktor-Authentifizierung, Sicherheitsschlüssel und Passkeys (Abschnitte 13.3 bis 13.5) |
| Hilfe und Info | Updates (nur Administratoren), Einführung, Handbuch, Version, Neuigkeiten und Lizenzen (Abschnitt 13.6) |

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

Diesen Reiter erreichst du mit dem **i** in der Kopfleiste (Abschnitt 3.2) oder über das Benutzermenü und **Einstellungen**. Er hat bis zu vier Abschnitte: **Updates** (nur für Administratoren), **Hilfe**, **Über Klarix** und **Lizenzen von Drittanbietern**. Die beiden letzten beschreibt Kapitel {{chapter:about}}.

Im Abschnitt **Hilfe**:

- **Einführung und Hinweise:** Mit **Neu starten** zeigt Klarix die Einführung und die Hinweise aller Seiten noch einmal von vorn.
- **Handbuch:** Mit **Handbuch öffnen** öffnest du dieses Handbuch in einem neuen Tab, an der Stelle, die zu den Einstellungen passt.

### Der Abschnitt Updates (nur Administratoren)

Wer kein Administrator ist, sieht diesen Abschnitt nicht. Er steht ganz oben und zeigt auf einer Karte, ob Klarix auf dem neuesten Stand ist. Wie ein Update abläuft und was du einstellen kannst, steht in Abschnitt 14.5.

Die Karte hat in jedem Zustand dieselbe Größe und denselben Aufbau ({{fig:update-slot}}):

1. Oben steht der **Zustand**, zum Beispiel „Klarix ist auf dem neuesten Stand“ oder „Update verfügbar · v2026.11.13“.
2. Rechts davon steht der Hauptknopf, falls es etwas zu tun gibt: **Details** oder **Fortschritt anzeigen**.
3. Darunter steht eine Zeile mit Einzelheiten, zum Beispiel wann zuletzt geprüft wurde, wann die neue Version erschienen ist oder wie die Installation abläuft.
4. Unten stehen der Fortschrittsbalken (leer, wenn nichts läuft) und der Knopf **Nach Updates suchen**. Er sucht sofort, auch wenn die automatische Suche auf „Nur manuell“ steht.
5. Unter der Karte stehen zwei Links: **Was ist neu anzeigen** öffnet die Neuigkeiten (Abschnitt 15.1). **Einstellungen für Updates** führt zur App-Administration (Abschnitt 14.5).

![Der Abschnitt Updates](bilder/update-slot.png "Die Karte Updates mit dem Zustand Update verfügbar, dem Knopf Details, dem Knopf Nach Updates suchen und den zwei Links darunter, nummeriert von 1 bis 5")

Das bedeuten die Zustände:

| Zustand auf der Karte | Bedeutung |
|---|---|
| Noch nicht nach Updates gesucht | Klarix hat noch nicht geprüft. Klicke auf **Nach Updates suchen**. |
| Klarix ist auf dem neuesten Stand | Es gibt keine neuere Version in deinem Kanal. |
| Update verfügbar · {Version} | Eine neuere Version ist da. Mit **Details** siehst du, was neu ist, und kannst sie installieren. |
| Update wird installiert · Schritt 2 von 5: Sicherung | Ein Update läuft. Mit **Fortschritt anzeigen** siehst du die Schritte. |
| Klarix wird neu gestartet … | Das Update startet die neue Version. Die Seite verbindet sich von selbst wieder. |
| Aktualisiert auf {Version} | Das Update ist fertig. |
| Update-Suche fehlgeschlagen · {Code} | Klarix konnte die Liste der Versionen nicht laden (Abschnitt 19.4). |
| Update nicht installiert · {Code} | Das Update wurde abgebrochen. Die alte Version läuft weiter, ihre Daten sind unverändert. |
| Update fehlgeschlagen · {Version} läuft wieder | Das Update ist gescheitert. Die alte Version und ihre Daten sind zurück. |
| Update fehlgeschlagen · Eingriff nötig | Auch die Rückkehr zur alten Version ist gescheitert. Du musst selbst eingreifen (Abschnitt 19.4). |
| Update unterbrochen · nichts zurückgesetzt | Der Updater wurde mitten im Update angehalten und hat beim Neustart bewusst nichts zurückgesetzt, weil Klarix inzwischen von Hand geändert wurde (Abschnitt 14.5). |

Installierst du Updates von Hand (Unraid, Windows Server oder Docker Compose ohne Updater), öffnet **Details** ein Fenster mit den Schritten für deine Plattform. Einen Knopf **Aktualisieren** gibt es dort nicht.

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

- **Wartungsmodus** (Nummer 1): Solange er aktiv ist, können nur Administratoren Klarix benutzen. Alle anderen sehen deine **Nachricht**. Die Anmeldung bleibt offen, damit du dich als Administrator einloggen und den Modus wieder ausschalten kannst.
- **Updates** (Nummer 2): Hier legst du fest, wie oft Klarix nach neuen Versionen sucht. Außerdem siehst du den **Kanal**, die installierte Version und die Art der Installation (Abschnitt 14.5).
- **Datenbank:** zeigt, mit welcher Datenbank Klarix gerade verbunden ist. Das Passwort zeigt Klarix nie. Du kannst die Verbindung hier nicht ändern. Sie wird beim Start über Einstellungen des Servers festgelegt (Kapitel {{chapter:install}}).
- **Zwischenspeicher leeren:** leert gemerkte Sicherheitsdaten, den Wartungsstatus, das Ergebnis der Update-Prüfung und die gelesenen Neuigkeiten.

![Die Systemeinstellungen](bilder/admin-system.png "Die Karten Wartungsmodus, Updates, Datenbank und Zwischenspeicher")

## 14.5 Updates

Klarix sucht selbst nach neuen Versionen und zeigt dir, wenn es eine gibt. Wie du sie installierst, hängt davon ab, wie du Klarix betreibst. Mit Docker Compose und dem Updater genügt ein Klick (Abschnitt 16.8). Sonst führst du die Schritte von Hand aus.

Für die Suche fragt Klarix nur `api.github.com` ab. Es sendet keine Daten deiner Installation.

### Einstellungen für Updates

Du findest sie in der App-Administration auf dem Reiter **System**, in der Karte **Updates** ({{fig:admin-system}}, Nummer 2).

- **Automatische Suche:** Hier wählst du, wann Klarix von selbst nach neuen Versionen sucht.
    - **Beim Start und alle 12 Stunden:** Klarix sucht 30 Sekunden nach dem Start und danach alle 12 Stunden.
    - **Täglich** und **Wöchentlich:** Klarix sucht kurz nach dem Start und danach, wenn seit der letzten erfolgreichen Suche 24 Stunden oder 7 Tage vergangen sind.
    - **Nur manuell:** Klarix sucht nie von selbst.

  Mit **Speichern** übernimmst du die Wahl (Abschnitt 14.8). Der Knopf **Jetzt nach Updates suchen** funktioniert immer, auch bei **Nur manuell**.
- **Kanal:** Der Kanal bestimmt, welche Versionen du siehst. Du kannst ihn hier nicht ändern, denn der **Image-Tag** gibt ihn vor. Die Karte sagt zum Beispiel „festgelegt durch den Image-Tag `latest`“. Der Kanal Release sieht nur Releases. Beta sieht Betas und Releases. Nightly sieht alles. Auf eine ältere Version weist Klarix dich nie hin. Den Kanal wechselst du, indem du den Tag änderst (Abschnitt 16.2). Wechselst du zu einem stabileren Kanal, bleibt die laufende Version, bis dort eine neuere erscheint.
- **Installierte Version:** die Version, die gerade läuft.
- **Installation:** wie Updates bei dir installiert werden. Hier steht „Mit einem Klick (Updater …)“, „Von Hand, die Schritte stehen im Update-Fenster“, „Über den Docker-Reiter von Unraid“ oder „Mit dem neuen Installer“. Steht dort „Von Hand (der Updater ist nicht bereit)“, läuft der Updater, meldet sich aber nicht bereit (Abschnitt 19.4). Steht dort „Von Hand: Klarix darf den Austauschordner des Updaters nicht lesen …“, haben Klarix und der Updater verschiedene `PUID` oder `PGID` (Abschnitte 16.8 und 19.4).
- **Was ist neu** öffnet die Neuigkeiten. **Zum Update-Bereich** führt zur Karte in „Hilfe und Info“ (Abschnitt 13.6).

In einem abgeschotteten Netz stellst du die Suche auf **Nur manuell** und klickst nicht auf **Nach Updates suchen**. Dann baut Klarix keine Verbindung zu GitHub auf. Ein Update per Klick braucht trotzdem Zugang zu GitHub und zur Image-Registry.

### Ein Update installieren

So gehst du vor, wenn eine neue Version da ist:

1. Öffne **Einstellungen** und den Reiter **Hilfe und Info**, zum Beispiel mit dem **i** in der Kopfleiste.
2. Klicke auf der Karte **Updates** auf **Details**. Es öffnet sich das Fenster **Update verfügbar** ({{fig:update-window}}).
3. Lies, was neu ist. Das Fenster zeigt die installierte und die neue Version nebeneinander. Mit **Alle Änderungen anzeigen** siehst du auch, was bei übersprungenen Versionen dazukam.
4. Je nach Installation geht es weiter:
    - **Mit dem Updater (Docker Compose):** Klicke auf **Aktualisieren** (siehe unten).
    - **Von Hand:** Das Fenster zeigt unter **So aktualisierst du** die Schritte für deine Plattform. Jeder Befehl hat einen Knopf zum Kopieren.

Mit **Später** schließt du das Fenster, ohne etwas zu ändern. Das Fenster bleibt offen, wenn du die Seite neu lädst.

![Das Update-Fenster](bilder/update-window.png "Das Fenster Update verfügbar mit installierter und neuer Version, den Neuigkeiten und den Knöpfen Später und Aktualisieren")

Die Schritte von Hand:

- **Unraid:** Öffne den Reiter **Docker**, wähle **Check for Updates** und klicke beim Container auf **Update**. Das Feld **Repository** des Containers muss `ghcr.io/sushiflux/klarix:<Tag>` heißen. Der Tag legt den Kanal fest: `nightly`, `beta` oder `latest` (Release).
- **Docker Compose ohne Updater:** Führe `docker compose pull && docker compose up -d` aus. Die Zeile `image:` in der Compose-Datei muss dasselbe Image mit dem passenden Tag nennen. Mach vorher eine Sicherung (Kapitel {{chapter:backup}}).
- **Windows:** Führe den neuen Installer aus (Abschnitt 16.4).

Bei Docker Compose ohne Updater sieht das Fenster so aus ({{fig:update-manual}}). Es zeigt die Befehle zum Kopieren und hat keinen Knopf **Aktualisieren**:

![Das Update-Fenster ohne Updater](bilder/update-manual.png "Das Fenster mit den Versionen, den Neuigkeiten und unter So aktualisierst du dem Befehl docker compose pull und up sowie der Zeile image, jeweils mit Kopieren-Knopf")

### Update per Klick (nur Docker Compose)

Voraussetzung ist der **Updater**, ein zusätzlicher, optionaler Dienst. Du schaltest ihn selbst ein und solltest vorher lesen, was du ihm erlaubst (Abschnitt 16.8). Läuft er, steht unter **Installation** „Mit einem Klick“, und das Fenster hat den Knopf **Aktualisieren**.

1. Klicke im Fenster auf **Aktualisieren**.
2. Klarix fragt **Klarix jetzt aktualisieren?** ({{fig:update-confirm}}) und beschreibt, was passiert. Klicke auf **Aktualisieren**, oder auf **Abbrechen**, wenn du es dir anders überlegt hast.
3. Läuft gerade eine Bankabfrage, warnt dich Klarix mit dem Fenster **Es läuft gerade etwas**. Ein Update bricht die Abfrage ab. Klicke auf **Abbrechen** und warte, oder auf **Trotzdem aktualisieren**.
4. Klarix verlangt **dein Passwort** und, wenn du die Zwei-Faktor-Anmeldung nutzt, einen Code (Abschnitt 14.8).
5. Das Fenster zeigt jetzt den Fortschritt ({{fig:update-progress}}). Du kannst es schließen, die Installation läuft weiter. Den Stand siehst du dann auf der Karte.
6. Während der Sicherung und des Neustarts ist Klarix für alle Benutzer nicht erreichbar. Die Seite verbindet sich von selbst wieder und lädt sich mit der neuen Version neu.
7. Danach zeigt das Fenster **Update abgeschlossen** und „Klarix ist jetzt auf {Version}“. Gibt es Neuigkeiten zur neuen Version, öffnen sie sich einmal von selbst (Abschnitt 15.1).

![Die Rückfrage vor dem Update](bilder/update-confirm.png "Das Fenster Klarix jetzt aktualisieren mit dem Hinweis auf Sicherung und Rückkehr und den Knöpfen Abbrechen und Aktualisieren")

![Das Update läuft](bilder/update-progress.png "Das Fenster Update wird installiert mit Fortschrittsbalken und den fünf Schritten, der erste läuft")

Das ganze Update dauert etwa 1 bis 3 Minuten. Bei einer sehr großen Datenbank dauert es länger.

Diese fünf Schritte zeigt das Fenster:

| Schritt | Was geschieht |
|---|---|
| Image laden | Der Updater prüft zuerst, ob alles in Ordnung ist (siehe unten). Dann lädt er die neue Version herunter. Klarix läuft dabei noch. |
| Sicherung | Klarix wird angehalten, damit nichts mehr geschrieben wird. Der Updater sichert die Datenbank in eine Datei. |
| Sicherung prüfen | Der Updater spielt die Sicherung zur Probe in eine zweite Datenbank ein. Nur eine Sicherung, die sich zurückspielen lässt, zählt. |
| Neustart | Die neue Version startet. Sie baut die Datenbank bei Bedarf um. |
| Funktionsprüfung | Der Updater wartet, bis die neue Version gesund meldet und die richtige Versionsnummer nennt. Danach räumt er auf. |

**Was der Updater vor jeder Änderung prüft.** Findet er ein Problem, bricht er ab und ändert nichts. Das Fenster zeigt dann **Update nicht installiert** mit einer Erklärung. Er prüft unter anderem:

- Docker und die Datenbank sind erreichbar.
- Die gewünschte Version steht in der Liste der veröffentlichten Versionen, gehört zu deinem Kanal und ist **neuer** als die laufende. Klarix wechselt nie auf eine ältere Version.
- Im Sicherungsordner ist Platz für das Dreifache der Datenbankgröße. Im Datenspeicher der Datenbank (PostgreSQL) ist Platz für das Doppelte.
- Die Compose-Datei nennt für Klarix einen Kanal-Tag (`latest`, `beta` oder `nightly`) und keine feste Versionsnummer.
- Die Compose-Datei benutzt für die Daten von Klarix benannte Volumes oder absolute Pfade, keine relativen Ordner wie `./data`. Sonst bekäme die neue Version leere Daten.
- Auf einem Debian- oder Ubuntu-Rechner steht kein Neustart des Rechners aus.

**Wenn die neue Version nicht startet.** Klarix kehrt dann von selbst zur alten Version zurück:

1. Der Updater hält die neue Version an und startet das alte Image wieder.
2. Er stellt die Datenbank auf den Stand vor dem Update zurück, aus der geprüften Kopie. Das geschieht immer, sobald die neue Version einmal gestartet war, auch wenn sie keine Umbauten an der Datenbank gemacht hat. Denn Klarix ändert beim Start auch ohne Umbau einzelne Daten.
3. Er wartet, bis die alte Version wieder gesund ist.

Das Fenster zeigt dann **Update fehlgeschlagen** ({{fig:update-failed}}) und auf der Karte „{Version} läuft wieder“. Die Daten sind auf dem Stand vor dem Update. **Was du in der kurzen Zeit eingegeben hast, in der die neue Version lief, ist weg.** Diese Zeit ist kurz: Sie reicht vom Start der neuen Version bis zum Erkennen des Fehlers, höchstens so lange wie die Wartezeit der Funktionsprüfung (Standard 300 Sekunden). Der Datenbankstand der fehlgeschlagenen Version bleibt zur Fehlersuche als zusätzliche Datenbank erhalten, bis das nächste Update gelingt.

![Das Fenster nach einem fehlgeschlagenen Update](bilder/update-failed.png "Das Fenster Update fehlgeschlagen mit der Fehlermeldung, den fünf Schritten und den zwei Zeilen der Rückkehr")

Misslingt auch die Rückkehr, zeigt Klarix **Update fehlgeschlagen: Eingriff nötig**. Was du dann tust, steht in Abschnitt 19.4.

**Wenn der Updater während des Updates angehalten wird.** Das geschieht zum Beispiel bei `docker compose stop updater` oder wenn der Rechner neu startet. Das Update bleibt dann stehen. Beim nächsten Start des Updaters bringt er den Lauf selbst in Ordnung. Was er tut, hängt davon ab, wie weit das Update war:

| Der Updater wurde angehalten … | Was beim nächsten Start geschieht |
|---|---|
| bei der Vorbereitung oder beim Laden des Images | Klarix und die Daten waren nicht verändert. Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. |
| beim Anhalten von Klarix, bei der Sicherung oder beim Prüfen der Sicherung | Der Updater startet die alte Version wieder. Die Datenbank wurde nicht angetastet. Übrig gebliebene Sicherungsdateien räumt er auf (Abschnitt 17.1). Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. Bis der Updater wieder läuft, ist Klarix nicht erreichbar. |
| nachdem die neue Version gestartet war (Funktionsprüfung) | Läuft die neue Version gesund, behält der Updater sie und schließt das Update mit dem normalen Aufräumen ab. Es zählt als erfolgreiches Update. Läuft sie nicht gesund, kehrt er vollständig zur alten Version und ihren Daten zurück, wie oben beschrieben. Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. Misslingt die Rückkehr, zeigt Klarix **Update fehlgeschlagen: Eingriff nötig** (Abschnitt 19.4). |

**Hast du Klarix in der Zwischenzeit von Hand geändert**, ändert der Updater beim nächsten Start **nichts**. Das betrifft zum Beispiel `docker compose pull && docker compose up -d` auf eine andere Version oder eine Rückkehr zur alten Version mit neu erstelltem Container. Der Updater erkennt, dass Klarix nicht mehr so eingerichtet ist, wie das Update es verlassen hat. Er tauscht und löscht dann keine Datenbank. Er startet, stoppt und erstellt keinen Container. Er ändert kein Image und keinen Tag und löscht keine Sicherung. Klarix läuft so weiter, wie du es jetzt eingerichtet hast. Das Update endet als **Update unterbrochen · nichts zurückgesetzt**, das Fenster heißt „Update auf {Version} unterbrochen, der Updater hat nichts zurückgesetzt“, der Code ist `updater.recovery_skipped`. Dasselbe passiert, wenn die neue Version nicht gesund läuft und der letzte Schritt des Updates mehr als eine Stunde zurückliegt. Die Datenbank wird dann nicht zurückgetauscht, weil seitdem Daten hinzugekommen sein können. Ein Neustart des Rechners oder von Docker zählt nicht als Änderung von Hand: Er startet die Container nur neu, und der Updater stellt wie oben wieder her.

Was übrig bleibt und was du tust, steht im Protokoll des Updaters (`docker compose logs updater`). Dort sind die Reste des Updates aufgelistet, zum Beispiel die Kopie der Datenbank von vor dem Update, eine Datenbank mit `_failed_` im Namen, der Image-Tag `klarix-rollback` und Sicherungen. Zu jedem Rest steht der Befehl, der ihn entfernt. Du musst nichts davon entfernen. Danach kann ein neues Update laufen.

Wird der Updater während dieser Wiederherstellung noch einmal angehalten, beginnt sie beim nächsten Start von vorn. Ein neuerer Updater übernimmt auch ein Update, das ein älterer Updater unfertig hinterlassen hat.

Im Aktivitätslog stehen dazu die Einträge **Update angefordert**, **Update installiert**, **Update nicht installiert**, **Update fehlgeschlagen, alte Version wiederhergestellt** und **Update fehlgeschlagen, Wiederherstellung fehlgeschlagen** (Abschnitt 14.7).

**Die Sicherung vor dem Update.** Der Updater legt sie im Sicherungsordner ab (Standard: der Ordner `backups` neben der Compose-Datei). Die Datei heißt `klarix-<alte Version>-to-<neue Version>-<Datum>-<Uhrzeit>.dump`. Er behält die Sicherungen der letzten drei erfolgreichen Updates und die Sicherung eines gescheiterten Updates bis zum nächsten Erfolg. Andere Dateien in diesem Ordner fasst er nie an. Wie du eine Sicherung zurückspielst, steht in Abschnitt 17.2.

Nach einem erfolgreichen Update löscht der Updater die Probe-Datenbank und das alte Image. Ist er selbst älter als die neue Version, ersetzt er sich durch die neue. Das klappt nicht überall (Abschnitt 16.8).

> [!WARNUNG] **Grenzen des Updates per Klick.** Lies das, bevor du dich darauf verlässt:
>
> - **Platz:** Ist im Sicherungsordner oder im Datenspeicher der Datenbank zu wenig Platz, bricht der Updater ab. Die Meldung nennt den Ort („Zu wenig Platz im Sicherungsordner“ oder „Zu wenig Platz im Datenspeicher der Datenbank (PostgreSQL)“) und die nötigen und freien Megabyte. Schaffe dort Platz und versuche es erneut. Es wurde nichts verändert.
> - **Lange Umbauten:** Braucht die neue Version beim Start länger als die Wartezeit (Standard 300 Sekunden), wertet der Updater das als Fehler und kehrt zurück. Bei einer sehr großen Datenbank stellst du `UPDATER_HEALTH_TIMEOUT` höher ein (Abschnitt 16.6).
> - **Besondere Datenbank-Einstellungen:** Die Probe-Kopie, auf die ein Zurücksetzen zurückgreift, enthält die Daten, aber keine Einstellungen und Rechte, die du auf der **Datenbank** selbst gesetzt hast. Bei der Standard-Installation mit einem Datenbankbenutzer spielt das keine Rolle.
> - **Selbstaktualisierung des Updaters:** Sie ist für Docker Engine unter Linux gedacht. Unter Docker Desktop und bei einem Projektordner auf einem Windows-Laufwerk bleibt der Updater alt, wenn du nichts einstellst (Abschnitt 16.8). Führe dann nach einem Update `docker compose pull updater && docker compose up -d updater` aus.
> - **Podman:** ist nicht getestet.
> - **Neustart des Rechners:** Die Prüfung auf einen ausstehenden Neustart gibt es nur auf Debian- und Ubuntu-ähnlichen Rechnern.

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

Auch Namen, die nur wie ein vorhandener Name aussehen, zählen als derselbe Name. Ein Beispiel sind Buchstaben in Vollbreite („ｍａｘ“ statt „max“). Klarix lehnt einen solchen Namen als bereits vergeben ab. Klarix speichert den Namen in seiner normalen Form, also „max“. Das gilt auch für einige Buchstaben, die Klarix beim Vergleich gleich behandelt: das i ohne Punkt („ı“) und das große İ gelten als i und I, das große scharfe S („ẞ“) gilt als „ß“.

Namen, die Buchstaben verschiedener Schriften mischen, lehnt Klarix mit einer Erklärung ab, zum Beispiel lateinische und kyrillische Buchstaben in einem Namen. Solche Namen können zum Verwechseln ähnlich aussehen. Ein Name in nur einer Schrift ist erlaubt, auch ein rein kyrillischer. Zwei Feinheiten gelten dabei:

- Ziffern anderer Schriften (zum Beispiel arabisch-indische Ziffern) zählen zur Schrift, aus der sie stammen. Die Ziffern 0 bis 9 passen zu jeder Schrift.
- Seltene lateinische Sonderbuchstaben, die wie gewöhnliche Buchstaben aussehen (zum Beispiel „ɑ“), zählen als eigene Gruppe. Du kannst sie nicht mit gewöhnlichen lateinischen Buchstaben mischen.

Unsichtbare Füllzeichen, die aus Buchstaben der koreanischen Schrift bestehen, aber nichts anzeigen, sind in Namen nicht erlaubt. Klarix meldet dann, dass der Name nur Buchstaben, Ziffern und `.` `_` `-` `@` enthalten darf.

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

Das Protokoll hält unter anderem fest: Anmeldungen und Fehlversuche, Sperren, Rollenänderungen, Passwort- und Benutzeraktionen, Passkeys, geänderte Einstellungen (nur die Namen, nicht die Werte), das Leeren des Zwischenspeichers und jedes Update per Klick mit seinem Ergebnis (Abschnitt 14.5). Klarix bietet keine Möglichkeit, Einträge zu ändern oder zu löschen: Das Protokoll wird nur ergänzt.

## 14.8 Passwort erneut bestätigen

Wenn du etwas speicherst, das alle betrifft, oder Benutzer änderst, öffnet Klarix das Fenster **Zur Sicherheit bestätigen** ({{fig:stepup}}). Dasselbe Fenster erscheint, wenn du für dein eigenes Konto einen Passkey oder Sicherheitsschlüssel hinzufügst oder entfernst und wenn du die Authenticator-App ersetzt. Hast du noch keine Zwei-Faktor-Anmeldung, genügt dafür das Passwort.

1. Gib **dein Passwort** ein.
2. Ist die Zwei-Faktor-Anmeldung bei dir aktiv, gib zusätzlich den **Code** aus der Authenticator-App ein. Ein Wiederherstellungscode geht auch.
3. Klicke auf **Bestätigen**.

![Zur Sicherheit bestätigen](bilder/stepup.png "Das Fenster mit dem Passwortfeld und den Knöpfen Abbrechen und Bestätigen")

Die Bestätigung gilt danach 5 Minuten. Du musst deine Änderung nicht noch einmal eingeben, Klarix führt sie nach der Bestätigung selbst aus.

# 15 Version, Neuigkeiten und Lizenzen {#about}

Diese Angaben stehen unter **Einstellungen** im Reiter **Hilfe und Info** (Abschnitt 13.6, {{fig:about}}). Du erreichst sie mit dem **i** in der Kopfleiste oder über das Benutzermenü. Die Version, die Neuigkeiten und die Lizenzen sieht jeder Benutzer.

![Der Reiter Hilfe und Info](bilder/about.png "Der Reiter mit den Abschnitten Updates, Hilfe, Über Klarix und Lizenzen von Drittanbietern")

Du findest dort:

- im Abschnitt **Über Klarix** die **Version** von Klarix und den **Kanal** (Release, Beta oder Nightly), den Knopf **Neuigkeiten anzeigen** und den Link **Projekt auf GitHub**, wo du Fehler und Wünsche melden kannst,
- im Abschnitt **Lizenzen von Drittanbietern** die **Lizenzliste**: jede Komponente, auf der Klarix aufbaut, mit Version, Lizenz und Lizenztext (Kapitel {{chapter:license}}). Die Liste ist zuerst eingeklappt und nennt nur die Zahl der Komponenten. Mit **Lizenzliste anzeigen** klappst du sie auf, mit **Lizenzliste ausblenden** wieder zu. Lädst du die Seite neu, bleibt sie aufgeklappt.

## 15.1 Was ist neu

Nach einem Update öffnet Klarix einmal das Fenster **Was ist neu** ({{fig:whatsnew}}), wenn die neue Version Neuigkeiten für dich hat. Es zeigt die Änderungen der Version, die jetzt läuft, nach Bereichen geordnet, jede Zeile mit einem Etikett: **Neu**, **Geändert**, **Behoben**, **Sicherheit**, **Entfernt** oder **Veraltet**. Administratoren sehen zusätzlich den Block **Für Admins** mit Änderungen, die nur die Installation betreffen.

![Was ist neu](bilder/whatsnew.png "Das Fenster Was ist neu mit einer Version, den Bereichen und dem Block Für Admins")

Du schließt das Fenster mit **Schließen**. Danach öffnet es sich nicht von selbst wieder. Mit **Neuigkeiten anzeigen** unter **Einstellungen** im Reiter **Hilfe und Info** rufst du es jederzeit auf.

Das Fenster zeigt nur die laufende Version. Hast du Versionen übersprungen, klicke auf **Alle Änderungen anzeigen**. Dann siehst du den Verlauf aller Versionen deines Kanals, die neueste zuerst. Administratoren öffnen die Neuigkeiten auch mit **Was ist neu anzeigen** auf der Karte **Updates** (Abschnitt 13.6).

# 16 Installation und Betrieb {#install}

Dieses Kapitel ist für Personen, die Klarix auf einem Server einrichten.

## 16.1 Was du brauchst

Klarix besteht aus zwei Teilen:

- **Klarix selbst:** ein Programm (als Docker-Container, mit Docker Compose oder als Windows-Installer), das die Webseite ausliefert.
- **Eine PostgreSQL-Datenbank:** Darin speichert Klarix alle Daten. PostgreSQL ist ein freies Datenbankprogramm. Empfohlen ist **PostgreSQL 19**; **PostgreSQL 18** funktioniert ebenfalls. Die Datenbank und ihr Benutzer müssen **vor dem ersten Start** existieren, außer du nutzt die mitgelieferte Compose-Datei (Abschnitt 16.2): Sie startet die Datenbank gleich mit. Klarix legt die Tabellen beim Start selbst an.

> [!WARNUNG] **Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt, Klarix läuft nur mit **PostgreSQL**. Übertrage deine Daten **vor dem Update** nach PostgreSQL; eine automatische Umwandlung gibt es nicht. Ist in deiner Einrichtung noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt (oder ein anderer unbekannter Wert), bricht Klarix beim Start mit einer klaren Meldung ab und läuft nicht mit etwas anderem weiter. Entferne die Einstellung `DB_PROVIDER` oder setze sie auf `postgres` und trage `DB_HOST`, `DB_USER` und `DB_PASSWORD` ein.

Sobald Klarix läuft, erreichst du es im Browser über die Adresse des Servers und einen Port, zum Beispiel `http://192.0.2.10:8080`. Die Voreinstellung für den Port ist **8080**. Im Container hört Klarix immer auf Port 80, den Port auf dem Server legst du selbst fest.

## 16.2 Docker Compose

**Docker** führt Programme in abgeschlossenen „Containern“ aus. **Docker Compose** startet mehrere Container nach einer gemeinsamen Datei. Das ist der empfohlene Weg, Klarix mit Docker zu betreiben. Das fertige Image heißt `ghcr.io/sushiflux/klarix`.

Die mitgelieferte Compose-Datei startet:

- **klarix:** die App.
- **postgres:** die Datenbank (PostgreSQL 19). Sie hat keinen Port nach außen. Nur die App, der Sicherungsdienst und der Updater erreichen sie.
- **postgres-backup:** ein Dienst, der die Datenbank alle 6 Stunden sichert (Abschnitt 17.1).
- **updater:** der Dienst für Updates per Klick. Er ist **ausgeschaltet**, bis du ihn einschaltest (Abschnitt 16.8).

Es gibt drei **Kanäle** als Tags:

| Tag | Inhalt |
|---|---|
| `latest` | nur vollständige Releases (Standard) |
| `beta` | Betas und Releases |
| `nightly` | Nightlies und Releases |
| Versionsnummer, zum Beispiel `2026.11.12` | genau diese Version (kein Update per Klick, siehe Abschnitt 16.8) |

**Einrichten:**

1. Lade von der Release-Seite des Projekts die Dateien `klarix-compose.yaml` und `klarix.env.example`. Die Datei zu einer Nightly-Version startet schon im Kanal `nightly`, die zu einem Release im Kanal `latest`.
2. Lege einen leeren Ordner an. Speichere die erste Datei darin als `compose.yaml` und die zweite als `.env` (mit dem Punkt am Anfang).
3. Öffne `.env` und trage hinter `POSTGRES_PASSWORD=` ein langes, zufälliges Passwort ein, zum Beispiel erzeugt mit `openssl rand -hex 24`. Beispielwerte gibt es hier bewusst nicht. Halte die Datei geheim, sie enthält ein Passwort.
4. Starte mit `docker compose up -d` im Ordner mit den beiden Dateien.
5. Öffne `http://127.0.0.1:8080` auf dem Server und richte das erste Konto mit dem Setup-Code ein (Abschnitt 2.1). Den Code zeigt dir `docker compose logs klarix`. Suche die Zeile „Ersteinrichtung offen“. Klarix schreibt sie bei jedem Start erneut, solange die Einrichtung offen ist. Findest du sie nicht, zum Beispiel weil das Protokoll abgeschnitten ist, lies die Datei: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt` (mit deinen Werten für `PUID` und `PGID`, falls du sie geändert hast).

Setze das Passwort **vor dem ersten Start**. Die Datenbank speichert es in ihrem Volume. Eine spätere Änderung in `.env` ändert das gespeicherte Passwort nicht. Ändere es dann zuerst in der Datenbank (`ALTER USER klarix PASSWORD '…'`).

Das sind die Einstellungen in `.env`:

| Einstellung | Bedeutung |
|---|---|
| `POSTGRES_PASSWORD` | Pflicht. Das Passwort der Datenbank (für die Datenbank, die App, den Sicherungsdienst und den Updater). |
| `KLARIX_TAG` | Der Kanal: `latest`, `beta` oder `nightly` (Standard `latest`). Der Tag legt auch fest, welche Updates Klarix anbietet. |
| `KLARIX_BIND` | Adresse, auf der Klarix lauscht. Standard `127.0.0.1`: nur dieser Rechner. Dann gehört ein Reverse Proxy mit HTTPS davor (Abschnitt 16.5). `0.0.0.0` öffnet Klarix für das ganze Netz, zum Beispiel für ein vertrauenswürdiges Heimnetz. |
| `KLARIX_PORT` | Port auf dem Rechner (Standard 8080). Wähle einen anderen, wenn er belegt ist. Im Container ist es immer 80. |
| `PUID`, `PGID` | Benutzer und Gruppe, unter denen die App, der Sicherungsdienst und der Updater laufen (Standard 1000). Deine eigenen Werte zeigen `id -u` und `id -g`. `0` wird abgelehnt. **App und Updater müssen dieselben Werte haben**, denn sie teilen sich den Ordner `/update`. Trage sie nur hier ein, nicht bei einem einzelnen Dienst in `compose.yaml`. Was bei verschiedenen Werten geschieht, steht in Abschnitt 16.8. |
| `ALLOWED_HOSTS`, `TRUSTED_PROXIES` | Erlaubte Namen und Reverse Proxys (Abschnitt 16.5). |
| `KLARIX_BACKUP_DIR` | Ordner für die Sicherungen (Standard `./backups`, also neben der Compose-Datei). Es soll ein Ordner auf dem Rechner sein, kein Docker-Volume (Abschnitt 17.1). |
| `KLARIX_BACKUP_INTERVAL_HOURS`, `KLARIX_BACKUP_KEEP_RECENT`, `KLARIX_BACKUP_KEEP_DAILY_DAYS` | Abstand der Sicherungen in Stunden (6), Zahl der neuesten Sicherungen (20) und Tage, für die die erste Sicherung eines Tages bleibt (60). |
| `COMPOSE_PROFILES` | Schaltet den Updater ein: `COMPOSE_PROFILES=updater` (Abschnitt 16.8). |
| `DOCKER_SOCKET` | Pfad zum Docker-Socket für den Updater (Standard `/var/run/docker.sock`). Bei Docker ohne Root-Rechte (Rootless) ist es `/run/user/<Benutzer-ID>/docker.sock`, bei Docker Desktop `/run/host-services/docker.proxy.sock` (Abschnitt 16.8). |
| `UPDATER_HEALTH_TIMEOUT` | Sekunden, die die neue Version nach einem Update zum Starten hat (Standard 300). |

Die Datei `.env` ist die **einzige** Quelle für diese Einstellungen. Compose liest sie beim Start und der Updater später noch einmal. Der Updater sieht keine Variablen aus der Shell, in der du `docker compose up` eingegeben hast. Trage deshalb jede Einstellung in `.env` ein.

Weitere Einstellungen aus Abschnitt 16.6 (zum Beispiel `FINTS_ALLOW_PRIVATE_HOSTS`) trägst du in `compose.yaml` beim Dienst `klarix` unter `environment:` ein.

Gut zu wissen:

- Der Container läuft **nie als root**. Mit `PUID` und `PGID` legst du den Benutzer fest. Der Wert `0` wird abgelehnt.
- Alles, was Klarix schreibt, liegt im Volume `data`, das Docker `klarix_data` nennt: die erzeugten Schlüssel (Datei `klarix_secrets.env`, bei Installationen aus der Fluxo-Zeit `fluxo_secrets.env`) und der Setup-Code. Das Protokoll schreibt Klarix nicht in eine Datei, sondern auf die Konsole des Containers (`docker compose logs klarix`). Die Schlüssel erzeugt Klarix beim ersten Start selbst. Du musst sie nirgends eintragen.
- Das Wurzel-Dateisystem des Containers ist schreibgeschützt. Das ist beabsichtigt.
- Die Daten liegen absichtlich in **benannten Volumes** und nicht in Ordnern wie `./data`. Der Updater erstellt den Container aus seinem eigenen Container heraus neu. Ein relativer Ordner würde dort auf den falschen Pfad zeigen, und Klarix startete mit leeren Daten. Füge dem Dienst `klarix` deshalb keine relativen Pfade hinzu.
- Ein Update der PostgreSQL-Hauptversion (zum Beispiel von 19 auf 20) ist kein reiner Tag-Wechsel. Das Datenformat ändert sich, du brauchst eine Sicherung und eine Wiederherstellung in ein neues Volume.

Hast du schon einen PostgreSQL-Server, startest du nur das Image `ghcr.io/sushiflux/klarix` mit den Einstellungen `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER` und `DB_PASSWORD` (Abschnitt 16.6). Die Datenbank und ihr Benutzer müssen dann schon existieren. Die automatische Sicherung und das Update per Klick gibt es in diesem Fall nicht.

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

Du setzt sie als Umgebungsvariablen des Containers (bei Docker Compose in `compose.yaml` beim Dienst `klarix` unter `environment:`, Abschnitt 16.2) oder, beim Windows-Installer, in der Datei `appsettings.Production.json` im Ordner `klarix-backend` (danach startest du die Website im IIS-Manager neu).

| Einstellung | Bedeutung |
|---|---|
| `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | Verbindung zu PostgreSQL |
| `ALLOWED_HOSTS` | erlaubte Hostnamen (Abschnitt 16.5) |
| `TRUSTED_PROXIES` | vertrauenswürdige Reverse Proxys (Abschnitt 16.5) |
| `FINTS_ALLOW_PRIVATE_HOSTS` | Standard `false`. Mit `true` erlaubt Klarix auch FinTS-Adressen im eigenen Netz, nur für einen Bank-Testserver oder ein FinTS-Gateway bei dir zu Hause. Unbestimmte, Multicast-, reservierte und Cloud-Metadaten-Adressen bleiben immer gesperrt. Ein ausgehender Proxy (`HTTPS_PROXY`) wird für FinTS nicht benutzt: Klarix braucht direkten Zugang zu den Banken im Internet. |
| `PUID`, `PGID` | Benutzer und Gruppe, unter denen der Container läuft (Standard 99 und 100, in der Compose-Datei 1000) |
| `Encryption__PreviousKey` | nur für einen Schlüsselwechsel: der bisherige Schlüssel, damit gespeicherte Bankzugangsdaten beim nächsten Start umgeschlüsselt werden |
| `UPDATE_REPOSITORY`, `UPDATE_API_BASE` | selten nötig: ein anderes Projekt oder ein Spiegel für die Update-Suche |
| `UPDATER_HEALTH_TIMEOUT` | nur mit dem Updater, in `.env`: Sekunden, die die neue Version nach einem Update zum Starten hat (Standard 300). Erhöhe sie bei einer sehr großen Datenbank (Abschnitt 14.5). |
| `KLARIX_UPDATE_SOURCE_ALLOW_HTTP` | nur für Tests des Projekts. Setze sie nie: Sie erlaubt eine ungesicherte Quelle für Updates. |

Die beiden Schlüssel von Klarix (für die Anmeldung und für die Verschlüsselung der Bankdaten) erzeugt Klarix beim ersten Start selbst. Sie müssen mindestens 32 Zeichen lang sein und dürfen kein bekannter Platzhalter sein. Sonst verweigert Klarix den Start.

## 16.7 Aktualisieren

Wie Klarix neue Versionen findet und anzeigt, steht in Abschnitt 14.5. So installierst du sie:

| Installation | Wie du aktualisierst |
|---|---|
| Docker Compose **mit Updater** | Ein Klick auf **Aktualisieren** im Update-Fenster. Klarix sichert vorher die Datenbank und kehrt bei einem Fehler von selbst zurück (Abschnitt 14.5). |
| Docker Compose **ohne Updater** | Sichere die Datenbank (Kapitel {{chapter:backup}}), dann `docker compose pull && docker compose up -d`. |
| Unraid | Im Docker-Reiter **Check for Updates**, dann **Update**. |
| Windows Server | Den neuen Installer über die bestehende Installation ausführen (Abschnitt 16.4). |

Nach jedem Update:

1. Öffne Klarix. Es legt neue Datenbank-Tabellen von selbst an. Beim ersten Start nach einem Update schlüsselt Klarix gespeicherte Bankzugangsdaten auf das aktuelle, stärkere Verfahren um.
2. Als Administrator siehst du unter **Was ist neu** den Block **Für Admins**. Lies ihn, wenn eine Einstellung nötig ist.

Bei Unraid und Windows Server hat sich nichts geändert: Klarix zeigt dir dort die Schritte, installiert aber nichts selbst.

## 16.8 Updates per Klick einrichten (Docker Compose) {#updater}

Mit dem **Updater** installierst du neue Versionen mit einem Klick in Klarix. Er ist ein eigener Container neben Klarix und **optional**. Ohne ihn bleibt alles beim Alten: Klarix zeigt, dass eine neue Version da ist, und die Befehle zum Aktualisieren.

> [!WARNUNG] **Was du dem Updater erlaubst.** Der Updater steuert Docker auf deinem Rechner. Dafür bekommt er den **Docker-Socket**, die Schnittstelle, über die Programme Docker Befehle geben. Wer darüber Container anlegen kann, hat auf dem Rechner Root-Rechte, also alle Rechte. Schalte den Updater deshalb nur auf einem Rechner ein, bei dem du das in Kauf nimmst. Updates von Hand bleiben immer möglich.

Das tut der Updater, und das tut er nie:

- Er hat **keinen Port** und ist aus dem Netz nicht erreichbar. Er nimmt eine einzige Eingabe an: eine Datei, die Klarix im gemeinsamen Ordner `/update` ablegt. Darin steht eine Versionsnummer.
- Er glaubt dieser Datei nicht blind. Er sucht die Version selbst in der offiziellen Liste der Veröffentlichungen. Er installiert nur eine **neuere** Version deines Kanals, **nie eine ältere**.
- Klarix selbst bekommt **keine** Docker-Rechte. Ein Benutzer kann dem Updater keine Befehle geben, sondern nur dieses eine Update anstoßen.
- Der Updater läuft nicht als root, mit schreibgeschütztem Dateisystem und nur vier Rechten (CHOWN, SETUID, SETGID und KILL). Das Recht KILL braucht nur der kleine Startprozess des Containers, damit der Updater beim Anhalten des Containers geordnet beendet wird. Das Programm des Updaters selbst läuft ohne besondere Rechte.
- Nur ein Administrator kann ein Update anstoßen, und er muss sein Passwort bestätigen (Abschnitt 14.5).

**Einschalten:**

1. Öffne `.env` im Ordner mit der Compose-Datei.
2. Entferne in der Zeile `# COMPOSE_PROFILES=updater` das `#` am Anfang.
3. Starte mit `docker compose up -d`. Compose lädt dabei das Image `ghcr.io/sushiflux/klarix-updater` und startet den Dienst `updater`.
4. Prüfe mit `docker compose ps`, dass der Dienst `updater` läuft und „healthy“ ist.
5. Öffne in Klarix **App-Administration**, **System**, Karte **Updates**. Unter **Installation** muss „Mit einem Klick (Updater …)“ stehen. Das dauert nach dem Start bis zu 90 Sekunden.

Das Image des Updaters muss ohne Anmeldung abrufbar sein. Meldet Docker beim Laden eine fehlende Berechtigung, bleibt es bei Updates von Hand.

**Ausschalten:** Setze das `#` in `.env` wieder davor und führe `docker compose stop updater` aus. Halte den Updater nicht an, solange ein Update läuft: Das Update bleibt dann stehen, und der Updater bringt es beim nächsten Start in Ordnung (Abschnitt 14.5); war Klarix gerade angehalten, ist es bis dahin nicht erreichbar.

Wichtig für den Betrieb:

- **Alles in `.env`:** Der Updater ruft Compose selbst auf. Er sieht nur die Einstellungen in `.env` und in `compose.yaml`, keine Variablen aus deiner Shell. Trage deshalb auch `COMPOSE_PROFILES=updater` und jede andere Einstellung dort ein.
- **Platz:** Die Sicherung vor dem Update braucht im Sicherungsordner das Dreifache der Datenbankgröße. Die Probe-Kopie braucht im Datenspeicher der Datenbank (PostgreSQL) das Doppelte. Reicht der Platz nicht, bricht der Updater ab, ohne etwas zu ändern.
- **Feste Versionsnummer:** Steht beim Dienst `klarix` ein Tag mit einer Versionsnummer, verweigert der Updater das Update. Nutze `latest`, `beta` oder `nightly` (`KLARIX_TAG` in `.env`).
- **Gleiche PUID und PGID:** Klarix und der Updater müssen mit denselben Werten laufen. Die mitgelieferte Compose-Datei sorgt dafür von selbst. Mehr dazu unten.
- **Alter Updater:** Meldet Klarix, der Updater spreche ein anderes Protokoll, aktualisiere ihn von Hand mit `docker compose pull updater && docker compose up -d updater`.
- **Selbstaktualisierung:** Ein älterer Updater ersetzt sich nach einem Update selbst. Das klappt nicht überall. Mehr dazu unten.
- **Docker ohne Root-Rechte (Rootless):** Trage den Pfad des Sockets bei `DOCKER_SOCKET` ein (Abschnitt 16.2).
- **Test-Schalter:** Die Einstellung `KLARIX_UPDATE_SOURCE_ALLOW_HTTP` ist nur für Tests des Projekts. Setze sie nie. Sie erlaubt eine ungesicherte Quelle für Updates.
- **Nicht getestet:** Podman.

### Gleiche PUID und PGID

Klarix und der Updater lesen und schreiben beide den Ordner `/update`. Deshalb müssen für beide dieselben Werte für `PUID` und `PGID` gelten. Mit der mitgelieferten Compose-Datei ist das so, denn beide Dienste lesen die Werte aus `.env`. Es geht nur schief, wenn du bei einem Dienst in `compose.yaml` eigene Werte einträgst.

So erkennst du verschiedene Werte:

- Der Updater startet nicht. Klarix übergibt den Ordner bei jedem Start an seinen Benutzer, und der Updater übernimmt ihn nie von Klarix. Im Protokoll des Updaters (`docker compose logs updater`) steht: „Der Ordner '/update' gehört …, der Updater läuft aber als …“. Docker startet den Dienst immer wieder neu.
- In der App-Administration steht unter **Installation** „Von Hand, die Schritte stehen im Update-Fenster“.
- Kann Klarix den Ordner selbst nicht lesen, weil er einem anderen Benutzer gehört, steht dort stattdessen „Von Hand: Klarix darf den Austauschordner des Updaters nicht lesen (PUID und PGID in der .env prüfen, siehe Update-Fenster)“. Das Update-Fenster zeigt dann einen Hinweis mit dem Befehl `docker compose up -d` zum Kopieren ({{fig:update-denied}}). Im Protokoll von Klarix steht die Warnung „Klarix und der Updater müssen mit derselben PUID und PGID laufen“.

![Hinweis bei verschiedener PUID oder PGID](bilder/update-denied.png "Der Abschnitt So aktualisierst du im Update-Fenster mit den Befehlen zum Kopieren und dem Hinweis, dass Klarix den Austauschordner des Updaters nicht lesen darf")

So behebst du es:

1. Trage `PUID` und `PGID` nur in `.env` ein, bei keinem einzelnen Dienst in `compose.yaml`.
2. Führe `docker compose up -d` aus. Das legt beide Dienste neu an. Klarix übergibt den Ordner beim Start an seinen Benutzer, und der Updater startet danach von selbst.
3. Hilft das nicht, übergib den Ordner einmal von Hand. Den Namen des Volumes zeigt `docker volume ls`. Bei der mitgelieferten Compose-Datei heißt es `klarix_update`. Setze deine Werte für `PUID` und `PGID` ein:

    ```bash
    docker run --rm -v klarix_update:/update alpine chown -R 1000:1000 /update
    ```

### Der Updater ersetzt sich selbst

Nach einem erfolgreichen Update ersetzt sich ein älterer Updater durch die neue Version. Dafür startet er kurz einen Hilfscontainer. Dessen Ergebnis steht danach im Protokoll des Updaters (`docker compose logs updater`). Ein Fehler dabei lässt das Update von Klarix unberührt.

Das ist für Docker Engine unter Linux gedacht. In diesen Fällen überspringt der Updater die Selbstaktualisierung und bleibt alt:

- **Docker Desktop:** `DOCKER_SOCKET` in `.env` muss `/run/host-services/docker.proxy.sock` sein (Abschnitt 16.2). Mit dem Standardwert überspringt der Updater die Selbstaktualisierung.
- **Projektordner auf einem Windows-Laufwerk:** Liegt der Ordner mit der Compose-Datei unter Windows auf einem Laufwerk mit Buchstaben, zum Beispiel `C:`, überspringt der Updater die Selbstaktualisierung.
- **Sonderzeichen im Pfad:** Der Pfad des Projektordners darf nur Buchstaben, Ziffern und die Zeichen `.` `_` `@` `+` `-` enthalten, keine Leerzeichen.

Im Protokoll steht dann „Selbstaktualisierung übersprungen“ mit dem Grund. Aktualisiere den Updater in diesem Fall von Hand:

```bash
docker compose pull updater && docker compose up -d updater
```

Was beim Update geschieht und welche Grenzen es gibt, steht in Abschnitt 14.5. Was du bei einem Fehler tust, steht in Abschnitt 19.4.

## 16.9 Umstieg von Fluxo {#from-fluxo}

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
| Der **Datenordner** | bei Docker Compose das Volume `klarix_data` (im Container `/data`), bei Unraid `/mnt/user/appdata/klarix`, bei Windows `klarix-data` (bei Installationen aus der Fluxo-Zeit `/mnt/user/appdata/fluxo` und `fluxo-data`) | Schlüssel und Signaturschlüssel |

> [!WARNUNG] Ohne den Verschlüsselungsschlüssel im Datenordner kann Klarix die gespeicherten Bankzugangsdaten nicht mehr lesen. Die Bankverbindungen müsstest du dann neu anlegen. Sichere den Ordner deshalb zusammen mit der Datenbank.

## 17.1 Sichern

### Automatisch mit Docker Compose

Die mitgelieferte Compose-Datei (Abschnitt 16.2) enthält den Dienst **postgres-backup**. Er sichert die **Datenbank** von selbst:

- Er macht eine Sicherung bei jedem Start der Dienste und danach alle 6 Stunden (`KLARIX_BACKUP_INTERVAL_HOURS`).
- Eine Sicherung bleibt nur, wenn sich die Daten seit der letzten geändert haben. Außerdem prüft der Dienst, ob er sie wieder lesen kann. Eine kaputte oder unveränderte Sicherung wirft er weg. So verdrängt eine leere Datenbank nach einem Datenverlust nie die letzten guten Sicherungen.
- Die Dateien liegen im Sicherungsordner (`KLARIX_BACKUP_DIR`, Standard `backups` neben der Compose-Datei). Der Ordner liegt bewusst auf dem Rechner und nicht in einem Docker-Volume. Entfernst du die Volumes, bleiben die Sicherungen erhalten.
  - `backups/auto/recent`: die 20 neuesten Sicherungen (`KLARIX_BACKUP_KEEP_RECENT`).
  - `backups/auto/daily`: die erste Sicherung jedes Tages, 60 Tage lang (`KLARIX_BACKUP_KEEP_DAILY_DAYS`).
  - Dateien, die du selbst neben den Ordner `auto` legst, fasst der Dienst nie an.
  - Dazu kommen die Sicherungen des Updaters vor jedem Update (Abschnitt 14.5), direkt im Ordner `backups`.
- Die Dateien sind nur für den Benutzer lesbar, unter dem sie angelegt werden (`PUID`). Sie enthalten die ganze Datenbank, also auch die verschlüsselten Bankzugangsdaten. Schütze den Ordner wie die Datenbank selbst.
- `docker compose ps` zeigt, ob die letzte Sicherung geklappt hat: Der Dienst `postgres-backup` ist dann „healthy“. Warum nicht, steht in `docker compose logs postgres-backup`.
- Eine Sicherung sofort: `docker compose kill -s USR1 postgres-backup`.

Die automatische Sicherung deckt **nur die Datenbank** ab. Den **Datenordner** mit den Schlüsseln sicherst du selbst. Bei Docker Compose liegt er im Volume `klarix_data`. Ein Beispiel, das ihn in eine Datei im aktuellen Ordner packt:

```bash
docker run --rm -v klarix_data:/data -v "$PWD":/out alpine tar czf /out/klarix-data.tar.gz -C /data .
```

Die Sicherungen liegen auf demselben Rechner wie Klarix. Kopiere sie zusätzlich auf einen **anderen** Datenträger oder Rechner, sonst gehen sie mit dem Rechner verloren.

### Sicherungen eines unterbrochenen Updates (Docker Compose)

Wird der Updater mitten in der Sicherung beendet, zum Beispiel weil der Rechner neu startet, startet er beim nächsten Start die alte Version wieder (Abschnitt 14.5). Außerdem räumt er im Ordner `backups` die Dateien dieses einen Updates auf. Neben einer Sicherung `klarix-….dump` liegt normalerweise eine Datei `klarix-….dump.sha256` mit der Prüfsumme. Das kann der Updater aufräumen:

- Eine Datei mit der Endung `.tmp` ist unvollständig. Der Updater löscht sie, ebenso eine versteckte `.tmp`-Datei, deren Name mit einem Punkt beginnt.
- Fehlt nur die Datei `.sha256` und lässt sich die Sicherung lesen, trägt der Updater die Prüfsumme nach. Die Sicherung ist dann wie nach einem normalen Update.
- Fehlt die Datei `.sha256` und lässt sich die Sicherung nicht lesen, benennt der Updater sie in `klarix-….dump.unverified` um. Im Protokoll (`docker compose logs updater`) steht dann „… ist nicht vollständig lesbar und hat keine Prüfsumme“.

Eine Datei mit der Endung `.unverified` gilt **nicht als geprüfte Sicherung**. Verlass dich nicht darauf. Die Datenbank ist ohnehin auf den Stand vor dem Update zurückgesetzt, du brauchst die Datei also nicht. So prüfst du sie trotzdem. Ersetze `DATEI` durch den Namen der Datei:

```bash
docker compose exec -T postgres pg_restore --list < backups/DATEI.unverified
```

Zeigt der Befehl einen Fehler, ist die Datei unbrauchbar, und du kannst sie löschen. Zeigt er eine Liste, lässt sich die Datei lesen. Ob sie vollständig ist, zeigt aber nur ein Zurückspielen auf einem Testrechner. Nimm sie für ein echtes Zurückspielen (Abschnitt 17.2) nur, wenn du keine andere Sicherung hast. Der Updater löscht die Datei selbst beim Aufräumen nach dem nächsten erfolgreichen Update.

### Von Hand (alle anderen Installationen)

1. **Datenbank:** Erzeuge eine Sicherungsdatei mit dem Werkzeug von PostgreSQL, zum Beispiel `pg_dump -h <Host> -U <Benutzer> -d klarix -Fc -f klarix-2026-11-26.dump`.
2. **Datenordner:** Kopiere den ganzen Ordner (bei Docker das Volume `klarix_data`).
3. Lege beide Sicherungen auf einem **anderen** Datenträger oder Rechner ab.
4. Wiederhole das regelmäßig, zum Beispiel automatisch jede Nacht.

## 17.2 Wiederherstellen

### Docker Compose

Das Zurückspielen ersetzt die **ganze** Datenbank. Führe die Befehle im Ordner mit der Compose-Datei aus. Ersetze `DATEI` durch eine Datei aus `backups/auto/recent`, `backups/auto/daily` oder, für den Stand vor einem Update, aus `backups`. Passe dann auch den Ordner im letzten Befehl an.

1. Sichere zuerst den jetzigen Stand, damit du einen Weg zurück hast:

    ```bash
    docker compose kill -s USR1 postgres-backup
    ```

    Prüfe in `docker compose logs postgres-backup`, dass die Zeile „Sicherung angelegt und geprüft: …“ oder „Keine Änderung seit der letzten Sicherung - übersprungen.“ erscheint. Jede Zeile beginnt mit `[Klarix-Sicherung`, Datum und Uhrzeit.
2. Halte die App und den Updater an, damit niemand schreibt:

    ```bash
    docker compose stop klarix updater
    ```

3. Ersetze die Datenbank:

    ```bash
    docker compose exec -T postgres dropdb -U klarix --force klarix
    docker compose exec -T postgres createdb -U klarix klarix
    docker compose exec -T postgres pg_restore -U klarix -d klarix --no-owner --exit-on-error < backups/auto/recent/DATEI
    ```

4. Starte die App wieder: `docker compose start klarix`. Sie baut die Datenbank beim Start auf ihre Version um, falls nötig.
5. Öffne Klarix und prüfe deine Daten.

Eine Sicherung einer **älteren** Klarix-Version kannst du in eine neuere App zurückspielen. Umgekehrt nicht: Eine Sicherung einer neueren Version spielst du nur in die Version zurück, die sie angelegt hat.

Den Datenordner stellst du aus dem Archiv `klarix-data.tar.gz` wieder her, das du in Abschnitt 17.1 gemacht hast. Klarix muss dabei angehalten sein. Führe die Befehle im Ordner aus, in dem das Archiv liegt:

1. Halte die App an: `docker compose stop klarix`.
2. Packe das Archiv in das Volume aus:

    ```bash
    docker run --rm -v klarix_data:/data -v "$PWD":/in:ro alpine tar xzf /in/klarix-data.tar.gz -C /data
    ```

3. Starte die App wieder: `docker compose start klarix`.

Der Befehl ersetzt gleichnamige Dateien im Volume `klarix_data`. Besitzer und Rechte der Dateien stammen aus dem Archiv. Spielst du auch die Datenbank zurück, mach das zuerst (Schritt 1 bis 3 oben) und lass Schritt 4 oben aus: Dann startet die App erst mit dem letzten Befehl hier.

### Alle anderen Installationen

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

**Im Sicherungsordner auf dem Server (Docker Compose):** die automatischen Sicherungen der Datenbank und die Sicherungen vor einem Update. Sie enthalten die ganze Datenbank, also auch die verschlüsselten Bankzugangsdaten, aber nicht die Schlüssel. Nur der Benutzer, unter dem Klarix läuft (`PUID`), kann sie lesen.

**In deinem Browser:** die Anmeldung (ein Token), die Wahl von Hell oder Dunkel, Sprache und Design, das zuletzt gewählte Konto in der Kontoauswahl, welche Hinweise der Live-Hilfe du gesehen hast, der Zustand der Seitenleiste und einige Ansichten wie der Dashboard-Zeitraum. Ein Cookie dient der Erneuerung der Anmeldung. Es ist für Skripte der Seite unsichtbar und wird nur an Klarix geschickt.

**Mit wem Klarix spricht:**

- mit **deiner Bank**, wenn du Umsätze abrufst (direkt, über FinTS),
- mit **api.github.com**, um nach neuen Versionen zu suchen. Die Anfrage enthält keine Daten deiner Installation. Ein Administrator kann die automatische Suche auf „Nur manuell“ stellen.
- mit **GitHub** und der Image-Registry **ghcr.io**, wenn der Updater ein Update installiert: Er lädt die Liste der Veröffentlichungen und das neue Image. Auch dabei gehen keine Daten deiner Installation hinaus.

Klarix nutzt keine Werbe- oder Analyse-Dienste und lädt keine Schriften oder Skripte von fremden Servern. Auch die Vorschläge für Kategorien und die Auffälligkeiten werden auf deinem Server berechnet.

# 19 Fehlerbehebung und häufige Fragen {#troubleshooting}

Jede Fehlermeldung von Klarix ist vollständig lesbar und hat eine **Fehler-ID**. Mit **Kopieren** übernimmst du sie. Ein Administrator findet die Fehler-ID im Protokoll des Servers mit dem Zusatz „Fehler-ID“ und dem technischen Grund.

## 19.1 Anmeldung und Konto

**Ich sehe nach dem ersten Aufruf kein Konto und kenne den Setup-Code nicht.**
Bei Docker und Unraid steht der Code im Log von Klarix (Zeile „Ersteinrichtung offen“) und in der Datei `setup-code.txt` im Datenordner (Abschnitt 2.1). Unter Windows Server gibt es nur die Datei. Fehlt die Datei, starte den Server neu: Solange noch kein Konto existiert, erzeugt er die Datei neu und schreibt den Code wieder ins Log. Das Log zeigt die Zeile bei jedem Start, solange die Einrichtung offen ist. Findest du sie nicht, zum Beispiel weil das Log abgeschnitten ist, lies die Datei (bei Docker Compose: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt`).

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
Die Veröffentlichungen des Projekts sind dann für die Suche nicht erreichbar. Die Meldung ist ein Hinweis, kein Fehler deiner Installation. Klarix fragt bei der nächsten Suche neu. In abgeschotteten Netzen stellst du die automatische Suche auf **Nur manuell** (Abschnitt 14.5).

**Nach einem Update mit dem Windows-Installer muss ich mich neu anmelden.**
Hat der Installer einen unsicheren alten Schlüssel durch einen neuen ersetzt, müssen sich alle Benutzer einmal neu anmelden. Das ist gewollt.

**Im Update-Fenster gibt es keinen Knopf „Aktualisieren“.**
Dann installiert Klarix das Update nicht selbst. Schau in der App-Administration, Reiter **System**, Karte **Updates** unter **Installation** nach:

- „Von Hand, die Schritte stehen im Update-Fenster“: Der Updater ist nicht eingeschaltet oder läuft nicht. Schalte ihn ein (Abschnitt 16.8) oder installiere von Hand.
- „Von Hand (der Updater ist nicht bereit)“: Der Updater läuft, meldet aber ein Problem. Prüfe `docker compose ps` und `docker compose logs updater`. Im Update-Fenster steht der Grund.
- „Der Updater antwortet nicht: seit mehr als 90 Sekunden kein Lebenszeichen“: Der Dienst `updater` läuft nicht. Starte ihn mit `docker compose up -d` (das geht nur, wenn `COMPOSE_PROFILES=updater` in `.env` steht, Abschnitt 16.8). Startet er immer wieder neu, lies `docker compose logs updater`. Steht dort, dass der Ordner `/update` einem anderen Benutzer gehört, haben Klarix und der Updater verschiedene `PUID` oder `PGID`.
- „Von Hand: Klarix darf den Austauschordner des Updaters nicht lesen (…)“: Klarix und der Updater haben verschiedene `PUID` oder `PGID`. Beide Werte kommen aus `.env` und müssen gleich sein. Prüfe sie dort und führe `docker compose up -d` aus. Das Update-Fenster zeigt den Befehl zum Kopieren. Mehr dazu in Abschnitt 16.8.
- „Der Updater (…) spricht ein anderes Protokoll“: Er ist älter als Klarix. Aktualisiere ihn mit `docker compose pull updater && docker compose up -d updater`.

**Das Update meldet „Update nicht installiert“.**
Der Updater hat vor jeder Änderung etwas Ungewöhnliches gefunden und nichts verändert. Der Code in der Meldung zeigt den Grund. Behebe ihn. Klicke dann im Fenster auf **Erneut versuchen**, das sucht noch einmal nach Updates, und danach auf **Aktualisieren**:

| Code | Was es heißt und was du tust |
|---|---|
| `updater.disk_space` | Zu wenig Platz. Die Meldung nennt den Ort: den Sicherungsordner oder den Datenspeicher der Datenbank (PostgreSQL). Schaffe dort Platz oder vergrößere das Volume. |
| `updater.disk_unmeasurable` | Der freie Platz ließ sich nicht messen. Aus Vorsicht wurde nichts verändert. Die Ursache steht in den Einzelheiten. |
| `updater.image_pinned` | Die Compose-Datei nennt für Klarix eine feste Versionsnummer. Nutze `latest`, `beta` oder `nightly` (`KLARIX_TAG`). |
| `updater.mounts_differ` | Ein Ordner der App ist ein relativer Pfad und würde im Updater anders aufgelöst. Nutze benannte Volumes oder absolute Pfade. |
| `updater.reboot_pending` | Auf dem Rechner steht ein Neustart aus. Starte ihn neu und versuche es dann erneut. |
| `updater.docker_unreachable` | Docker ist für den Updater nicht erreichbar. Prüfe den Pfad des Sockets (`DOCKER_SOCKET`). |
| `updater.pull_failed`, `updater.source_failed` | Das Image oder die Liste der Veröffentlichungen ließ sich nicht laden. Prüfe die Internetverbindung des Rechners. Meldet Docker eine fehlende Berechtigung für `klarix-updater`, ist das Image nicht öffentlich abrufbar. |
| `updater.db_unreachable` | Die Datenbank ist für den Updater nicht erreichbar. Prüfe `POSTGRES_PASSWORD` und `docker compose ps`. |
| `updater.db_privileges` | Der Datenbankbenutzer darf keine Datenbanken anlegen. Das braucht die Probe-Kopie. |
| `updater.pg_version` | Die Datenbank ist neuer als die Sicherungswerkzeuge des Updaters. Aktualisiere den Updater. |
| `updater.request_expired` | Die Anfrage ist zu alt oder die Uhr des Servers geht falsch. Prüfe die Uhr. |
| `updater.target_outdated`, `updater.target_not_offered` | Es gibt inzwischen eine neuere Version, oder die gewünschte steht nicht in der Liste. Suche erneut nach Updates. |
| `update.updater_not_responding` | Der Updater hat die Anfrage 60 Sekunden lang nicht übernommen. Prüfe `docker compose logs updater`. |

**Das Update meldet „Update fehlgeschlagen“, und die alte Version läuft wieder.**
Die neue Version war nicht gesund oder ließ sich nicht starten. Klarix ist zur alten Version und ihren Daten zurückgekehrt (Abschnitt 14.5). Mit **Kopieren** übernimmst du die vollständige Meldung samt Protokoll des Updaters. Meldet der Code `updater.health_timeout`, brauchte die neue Version zu lange zum Starten. Bei einer sehr großen Datenbank hilft ein höherer Wert für `UPDATER_HEALTH_TIMEOUT` (Abschnitt 16.6). Sonst warte auf die nächste Version oder melde den Fehler im Projekt auf GitHub, mit der **Fehler-ID** und dem kopierten Protokoll.

**Das Update meldet „Update fehlgeschlagen: Eingriff nötig“.**
Auch die Rückkehr zur alten Version ist gescheitert. Klarix läuft möglicherweise nicht. Das Fenster zeigt die genauen Schritte mit deinen Werten, und der Updater schreibt sie ins Protokoll (`docker compose logs updater`). Die Schritte haben diese Form, im Ordner der Compose-Datei:

1. Halte die App an: `docker compose stop klarix`.
2. Hole die Datenbank zurück. Existiert die geprüfte Kopie noch, benennst du sie wieder um. Die genauen Befehle stehen in den Schritten. Sonst spielst du die Sicherung vor dem Update zurück, die im Ordner `backups` liegt, mit `pg_restore` (Abschnitt 17.2).
3. Setze das alte Image wieder als Kanal-Tag: `docker tag <altes Image> ghcr.io/sushiflux/klarix:<Kanal>`.
4. Erstelle die App neu: `docker compose up -d --no-deps --force-recreate --pull never klarix`.
5. Prüfe mit `docker compose ps klarix` und `docker compose logs klarix`.

Verlass dich auf die Befehle aus dem Fenster oder dem Protokoll, denn sie enthalten die richtigen Namen.

**Auf der Karte steht „Klarix ist nicht wieder erreichbar“.**
Nach einem Update war Klarix 15 Minuten nicht erreichbar. Prüfe auf dem Server `docker compose ps`, `docker compose logs updater` und `docker compose logs klarix`. Die Seite versucht es weiter.

**Ich habe das Update begonnen, aber Klarix sagt „wartet auf den Updater“.**
Der Updater hat die Anfrage noch nicht übernommen. Nach 60 Sekunden bricht Klarix ab und meldet `update.updater_not_responding`. Prüfe, ob der Dienst `updater` läuft.

**Das Update meldet „Update unterbrochen · nichts zurückgesetzt“ (`updater.recovery_skipped`).**
Der Updater wurde mitten im Update angehalten und hat beim nächsten Start bewusst nichts zurückgesetzt. Die Meldung lautet: „Der Updater wurde mitten im Update gestoppt und hat beim Neustart nichts zurückgesetzt, weil Klarix inzwischen von Hand geändert wurde oder zu lange weiterlief (installation_changed). Klarix läuft so, wie es jetzt eingerichtet ist. Was vom Update übrig ist und wie du es entfernst, steht im Protokoll des Updaters.“ In Klammern steht der Grund. `installation_changed` heißt: Du hast Klarix inzwischen von Hand geändert. `stale_run` heißt: Der letzte Schritt des Updates liegt mehr als eine Stunde zurück, und die neue Version läuft nicht gesund. Die Datenbank wurde dann nicht zurückgetauscht, weil seitdem Daten hinzugekommen sein können. So gehst du vor:

1. Prüfe, ob Klarix so läuft, wie du es willst: `docker compose ps` und die Version unter **Einstellungen**, Reiter **Hilfe und Info**.
2. Lies `docker compose logs updater`. Unter „Reste dieses Laufs“ steht, was vom Update übrig ist, jeweils mit dem Befehl, der es entfernt. Du musst nichts davon entfernen: Das nächste erfolgreiche Update räumt diese Reste auf. Willst du die Sicherung von vor dem Update behalten, kopiere sie vorher woanders hin.
3. Danach kann ein neues Update laufen.

**Nach einem Update steht „Der Updater wurde mitten im Update neu gestartet“, oder im Ordner `backups` liegt eine Datei mit `.unverified`.**
Der Updater wurde während des Updates angehalten oder beendet, zum Beispiel durch `docker compose stop updater` oder einen Neustart des Rechners. Beim nächsten Start hat er den Lauf in Ordnung gebracht. Klarix zeigt dann „Update fehlgeschlagen“ mit dem Code `updater.interrupted` und der Meldung „Der Updater wurde mitten im Update neu gestartet. Er hat den Zustand vor dem Update wiederhergestellt.“ Die alte Version läuft. Es kann auch anders ausgehen (Abschnitt 14.5): War die neue Version schon gestartet und läuft gesund, bleibt sie, und das Update zählt als erfolgreich. Misslingt die Rückkehr zur alten Version, zeigt Klarix „Update fehlgeschlagen: Eingriff nötig“ (siehe oben). Eine Datei mit `.unverified` ist eine Sicherung dieses Updates, die sich nicht lesen ließ. Was du damit tust, steht in Abschnitt 17.1. Versuche das Update danach erneut, wenn die alte Version läuft.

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
| Docker Compose | Werkzeug, das mehrere Container nach einer gemeinsamen Datei startet (Klarix, Datenbank, Sicherungsdienst, Updater) |
| Docker-Socket | Schnittstelle, über die ein Programm Docker steuert. Wer sie hat, hat auf dem Rechner Root-Rechte. Nur der Updater bekommt sie |
| FinTS | Schnittstelle, über die deutsche Banken Programmen den Zugriff auf Konten erlauben (früher HBCI) |
| FinTS-URL | Internetadresse, unter der eine Bank FinTS anbietet |
| HTTPS | verschlüsselte Verbindung zwischen Browser und Server |
| IIS | Webserver von Windows |
| Image | fertig verpacktes Programm, aus dem Docker einen Container startet. Der Tag hinter dem Namen (`latest`, `beta`, `nightly`) wählt den Kanal |
| Kanal | Art der Veröffentlichung: Release (stabil), Beta oder Nightly (Vorabversionen) |
| Passkey | Schlüssel, den dein Gerät verwaltet und der Passwort und Code ersetzt |
| PostgreSQL | freies Datenbankprogramm, in dem Klarix alle Daten speichert |
| PUID, PGID | Nummern von Benutzer und Gruppe, unter denen ein Container läuft. Für Klarix und den Updater müssen sie gleich sein (Abschnitt 16.8) |
| Reverse Proxy | Programm vor Klarix, das Verbindungen annimmt und weiterleitet |
| Setup-Code | einmaliger Code für das erste Administratorkonto |
| TAN | einmalige Zahl, mit der du einen Vorgang bei der Bank bestätigst |
| Updater | optionaler Container, der ein Update per Klick installiert: Sicherung, neue Version, Prüfung, bei einem Fehler Rückkehr zur alten Version (Abschnitt 16.8) |
| Volume | von Docker verwalteter Speicher für Daten, der ein Entfernen des Containers überlebt |
| Zwei-Faktor-Authentifizierung (2FA) | Anmeldung mit Passwort und zusätzlichem Code |
