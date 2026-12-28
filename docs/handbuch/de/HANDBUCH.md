---
title: Klarix
subtitle: Handbuch
tagline: Dein Haushaltsbuch auf deinem eigenen Rechner – als Windows-Programm, mit Docker oder auf Unraid. So richtest du Klarix ein und nutzt es im Alltag.
version: auto
date: auto
status: Entwurf zum nächsten Release
copyright: © 2026 SushiFlux
lang: de
---

# 1 Was Klarix für dich tut {#start}

Klarix ist ein **Haushaltsbuch**, das du selbst betreibst. Du installierst es als **Programm auf einem Windows-11-PC** oder lässt es auf einem eigenen Server laufen – zum Beispiel einem kleinen Heimserver (NAS) oder einem Rechner im Büro. Auf dem Server öffnest du es im Browser, das Windows-Programm hat ein eigenes Fenster.

Das kann Klarix:

- **Bank direkt anbinden:** Klarix holt deine Umsätze selbst bei deiner deutschen Bank ab. Dafür nutzt es **FinTS** (eine Schnittstelle, über die Banken ihre Konten für Programme öffnen). Es ist kein Zwischenanbieter beteiligt.
- **Umsätze sortieren:** Jede Buchung bekommt eine Kategorie, zum Beispiel „Lebensmittel“ oder „Wohnen“.
- **Planen:** Du legst Monatsbudgets fest, verfolgst Sparziele und behältst Kredite im Blick.
- **Auswerten:** Das Dashboard zeigt Kontostand, Einnahmen, Ausgaben und Diagramme.
- **Auffälliges finden:** Klarix meldet ungewöhnlich hohe Ausgaben und Abos, die teurer geworden sind.
- **Mit mehreren Personen nutzen:** Jede Person hat ein eigenes Konto mit eigenen Daten. Du kannst sie mit Passwort, Authenticator-Code oder Passkey schützen.

Deine Daten bleiben auf deinem Rechner oder Server. Klarix schickt sie nicht an Dritte (Kapitel {{chapter:privacy}}).

> [!HINWEIS] Dieses Handbuch beschreibt, was Klarix heute kann. Es nennt nur Funktionen, die eingebaut sind.

## 1.1 So liest du dieses Handbuch

- Wer Klarix **benutzt**, liest die Kapitel 2 bis 15.
- Wer Klarix **installiert und betreibt**, liest zusätzlich die Kapitel 16 bis 19.
- Fachwörter erklärt dieses Handbuch beim ersten Auftreten. Am Ende gibt es eine Liste aller Begriffe (Kapitel 21).
- Zu jeder Seite von Klarix gibt es ein eigenes Kapitel. Das Fragezeichen und das Buch-Symbol oben rechts in Klarix führen dich direkt dorthin (Abschnitt 3.3).

# 2 Erster Start und Anmeldung {#first-start}

## 2.1 Das erste Administratorkonto einrichten

Beim allerersten Aufruf gibt es noch kein Konto. Klarix hat bewusst kein Standardkonto wie „admin/admin“. Du richtest das erste Konto selbst ein. Es bekommt die Rolle **Administrator** (Kapitel {{chapter:admin}}).

Damit nicht jeder, der die Adresse kennt, das erste Konto anlegen kann, brauchst du bei Docker und Unraid einen **Setup-Code**. Im Windows-Programm brauchst du keinen (Abschnitt 16.4). Das ist ein Code aus 32 Zeichen, den Klarix bei jedem Start in sein Log und in eine Datei schreibt, solange noch kein Konto existiert.

1. Öffne Klarix im Browser, zum Beispiel unter `http://dein-server:8080`.
2. Hole dir den Code. Bei Docker und Unraid steht er im **Log** von Klarix (Abschnitt 16.2 und 16.3). Die Zeile beginnt mit „Ersteinrichtung offen“. Alternativ liegt er in der Datei `setup-code.txt` im Datenordner. Bei Docker ist das `/data/setup-code.txt`, bei Unraid in deinem App-Data-Ordner, zum Beispiel `/mnt/cache/appdata/klarix/setup-code.txt`.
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

In der Seitenleiste stehen alle Seiten untereinander. Jede Seite hat einen eigenen Eintrag mit einem Symbol in eigener Farbe. So findest du sie auch in der schmalen Leiste schnell wieder:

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

1. Wähle den **Zeitraum** (Nummer 1): 1, 3, 6, 9 oder 12 Monate, oder **Eigener Zeitraum** mit Start- und Enddatum. Er gilt für die beiden Diagramme, nicht für die letzten Transaktionen.
2. Im ersten Diagramm (Nummer 2), **Einnahmen vs. Ausgaben**, wählst du eine der fünf Ansichten.
3. Im zweiten Diagramm (Nummer 3), **Ausgaben nach Kategorie**, wählst du ebenfalls eine von fünf Ansichten.
4. Fährst du mit der Maus über ein Diagramm, siehst du die genauen Beträge.

**Einnahmen vs. Ausgaben** hat diese Ansichten:

| Ansicht | Das siehst du |
|---|---|
| Balken | Je Monat einen Balken für die Einnahmen und einen für die Ausgaben |
| Verlauf | Einnahmen und Ausgaben als zwei Linien über die Zeit |
| Differenz | Was je Monat übrig bleibt: Einnahmen minus Ausgaben. Ein Plus zeigt nach oben, ein Minus nach unten. |
| Angespart | Die Differenzen nacheinander zusammengezählt, beginnend bei 0 am Anfang des gewählten Zeitraums |
| Anteil | Wie sich Einnahmen und Ausgaben des ganzen Zeitraums zueinander verhalten, als Ring |

Ein Beispiel für **Angespart** mit erfundenen Zahlen: Die Differenzen dreier Monate sind +200 €, −50 € und +100 €. Das Diagramm zeigt dann nacheinander +200 €, +150 € und +250 €.

> [!HINWEIS] **Angespart** ist nicht dein Kontostand. Die Ansicht beginnt immer bei 0 und zählt nur, was im gewählten Zeitraum dazukam oder wegging.

**Ausgaben nach Kategorie** hat diese Ansichten:

| Ansicht | Das siehst du |
|---|---|
| Balken | Alle Kategorien untereinander, je ein waagerechter Balken |
| Säulen | Alle Kategorien nebeneinander, je eine senkrechte Säule mit Betrag und Anteil |
| Verlauf | Wie sich die Ausgaben der größten Kategorien über die Zeit ändern, als Linien |
| Rose | Ein Kreisdiagramm: Je größer die Ausgabe, desto weiter reicht ihr Stück nach außen |
| Donut | Die Anteile der Kategorien als Ring |

Passen bei **Säulen** nicht alle Kategorien nebeneinander, scrollst du in der Karte seitlich.

Der **Verlauf** nach Kategorie zeigt die acht größten Kategorien des Zeitraums. Alle übrigen sind zu einer Linie **Weitere** zusammengezählt. Über dem Diagramm steht die Legende, also die Liste der Linien:

1. Klicke in der Legende auf einen Namen, um seine Linie auszublenden. Der Name ist dann durchgestrichen.
2. Klicke noch einmal darauf, um die Linie wieder einzublenden.

Für einen Verlauf braucht es mehr als einen Zeitabschnitt. Wähle also mindestens 3 Monate. Bei einem eigenen Zeitraum teilt Klarix in beiden Diagrammen die Zeit nicht nach Monaten, sondern in höchstens acht gleich lange Abschnitte.

Jede Buchung zählt unter ihrer genauesten Kategorie. Ein Beispiel: Drei Buchungen stehen auf **Lebensmittel**, vier auf der Unterkategorie **Rewe**. Dann siehst du zwei Einträge, **Rewe** und **Lebensmittel**. Unter einer Unterkategorie steht klein, zu welcher Kategorie sie gehört.

Außer im **Verlauf** siehst du immer alle Kategorien, die größte zuerst. Passen sie nicht alle in die Karte, scrollst du in der Karte.

![Zeitraum und Diagramme](bilder/dashboard-charts.png "Der Zeitraum oben, das Diagramm Einnahmen gegen Ausgaben und das Diagramm Ausgaben nach Kategorie")

Dein Zeitraum und die gewählten Darstellungen merkt sich Klarix.

## 4.4 Letzte Transaktionen

Unter dem ersten Diagramm stehen die neuesten Buchungen des gewählten Kontos ({{fig:dashboard-recent}}). Auf schmalen Bildschirmen stehen sie ganz unten. Alle Buchungen findest du unter **Transaktionen** (Kapitel {{chapter:transactions}}).

![Die letzten Transaktionen](bilder/dashboard-recent.png "Die Liste der neuesten Buchungen mit Kategorie und Betrag")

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

Der Kalender ist zuerst zugeklappt. Mit **Kalender anzeigen** klappst du ihn auf, mit **Kalender ausblenden** wieder zu. Ein Klick auf den Kopf der Karte macht dasselbe. Mit der Stecknadel bleibt er immer offen, und du kannst ihn zur Liste umschalten. Mit einem Klick auf einen Tag siehst du die Einträge und kannst einen entfernen. Entfernen löscht nur die Regel. Bereits gebuchte Transaktionen bleiben.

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
- **Schriftgröße:** **Normal**, **Groß**, **Sehr groß** oder **Riesig**. Die ganze Oberfläche wächst mit, also auch Knöpfe, Symbole und Diagramme. Die Schriftgröße kommt zur Skalierung von Windows dazu und gilt nur auf diesem Gerät.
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

> [!HINWEIS] Passkeys und Sicherheitsschlüssel brauchen eine Verbindung über **HTTPS** und einen echten Namen für den Server, keine reine IP-Adresse. Dein Browser meldet, wenn das fehlt. Im Windows-Programm (Abschnitt 16.4) gibt es keine Passkeys.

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

Installierst du Updates von Hand (Unraid oder Docker Compose ohne Updater), öffnet **Details** ein Fenster mit den Schritten für deine Plattform. Einen Knopf **Aktualisieren** gibt es dort nicht.

# 14 App-Administration {#admin}

Die **App-Administration** ist nur für Benutzer mit der Rolle **Administrator** sichtbar. Hier stellst du alles ein, was die ganze Installation betrifft. Du erreichst sie über die Seitenleiste oder das Zahnrad oben rechts.

![Die App-Administration](bilder/admin-general.png "Die Reiter der App-Administration, die Karten Module und Ankündigungs-Banner und der Knopf Speichern, nummeriert von 1 bis 4")

Die Seite hat sechs **Reiter** ({{fig:admin-general}}, Nummer 1): **Module und Ankündigung**, **Sicherheit**, **System**, **Server**, **Benutzer** und **Aktivitätslog**. Im Windows-Programm heißt der Reiter **Server** **Programm** (Abschnitt 16.4). Der gewählte Reiter steht in der Adresse. Ein Neuladen bringt dich zurück an dieselbe Stelle.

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
- **Datenbank:** zeigt, in welcher SQLite-Datei Klarix seine Daten speichert (`klarix.db` im Datenordner). Den Ort kannst du hier nicht ändern. Er folgt aus den Einstellungen des Servers (Kapitel {{chapter:install}}). Größe, Sicherungen und den Knopf **Jetzt sichern** findest du auf dem Reiter **Server** (Abschnitt 14.7).
- **Zwischenspeicher leeren:** leert gemerkte Sicherheitsdaten, den Wartungsstatus, das Ergebnis der Update-Prüfung und die gelesenen Neuigkeiten.

![Die Systemeinstellungen](bilder/admin-system.png "Die Karten Wartungsmodus, Updates, Datenbank und Zwischenspeicher")

## 14.5 Updates

Klarix sucht selbst nach neuen Versionen und zeigt dir, wenn es eine gibt. Wie du sie installierst, hängt davon ab, wie du Klarix betreibst. Mit Docker Compose und dem Updater genügt ein Klick (Abschnitt 16.8), im Windows-Programm ebenfalls (Abschnitt 16.4). Sonst führst du die Schritte von Hand aus.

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
- **Installation:** wie Updates bei dir installiert werden. Hier steht „Mit einem Klick (Updater …)“, „Von Hand, die Schritte stehen im Update-Fenster“, „Über den Docker-Reiter von Unraid“ oder „Das Programm lädt Updates selbst herunter und installiert sie mit einem Klick“ (Windows-Programm, Abschnitt 16.4). Steht dort „Von Hand (der Updater ist nicht bereit)“, läuft der Updater, meldet sich aber nicht bereit (Abschnitt 19.4). Steht dort „Von Hand: Klarix darf den Austauschordner des Updaters nicht lesen …“, haben Klarix und der Updater verschiedene `PUID` oder `PGID` (Abschnitte 16.8 und 19.4).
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
- **Windows-Programm:** Das Programm lädt Updates selbst und installiert sie nach deinem Klick (Abschnitt 16.4).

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
| Sicherung | Klarix wird angehalten, damit nichts mehr geschrieben wird. Der Updater sichert die Datenbank in eine Datei im Sicherungsordner. |
| Smart App Control | Schutzfunktion von Windows 11, die unbekannte, nicht signierte Programme gar nicht erst starten lässt (Abschnitt 16.4) |
| SmartScreen | Schutzfunktion von Windows, die vor Programmen warnt, die noch kaum jemand heruntergeladen hat (Abschnitt 16.4) |
| Sicherung prüfen | Der Updater prüft die Sicherung: ihre Integrität, die Verknüpfungen zwischen den Tabellen und ob Migrationsverlauf und Zeilen je Tabelle mit der Datenbank übereinstimmen. Nur eine geprüfte Sicherung zählt. |
| Neustart | Die neue Version startet. Sie baut die Datenbank bei Bedarf um. |
| Funktionsprüfung | Der Updater wartet, bis die neue Version gesund meldet und die richtige Versionsnummer nennt. Danach räumt er auf. |

**Was der Updater vor jeder Änderung prüft.** Findet er ein Problem, bricht er ab und ändert nichts. Das Fenster zeigt dann **Update nicht installiert** mit einer Erklärung. Er prüft unter anderem:

- Docker ist erreichbar, und die Datenbankdatei `klarix.db` liegt im Datenordner von Klarix.
- Die gewünschte Version steht in der Liste der veröffentlichten Versionen, gehört zu deinem Kanal und ist **neuer** als die laufende. Klarix wechselt nie auf eine ältere Version.
- Im Sicherungsordner ist Platz für das Doppelte der Datenbankgröße (Datenbank samt Schreibprotokoll). Im Datenordner von Klarix ist Platz für eine Kopie der Datenbank plus 10 MB, denn beim Zurücksetzen entsteht dort eine Kopie.
- Die Compose-Datei nennt für Klarix einen Kanal-Tag (`latest` oder `nightly`) und keine feste Versionsnummer.
- Die Compose-Datei benutzt für die Daten von Klarix benannte Volumes oder absolute Pfade, keine relativen Ordner wie `./data`. Sonst bekäme die neue Version leere Daten.
- Auf einem Debian- oder Ubuntu-Rechner steht kein Neustart des Rechners aus.

**Wenn die neue Version nicht startet.** Klarix kehrt dann von selbst zur alten Version zurück:

1. Der Updater hält die neue Version an und startet das alte Image wieder.
2. Er stellt die Datenbank auf den Stand vor dem Update zurück, aus der geprüften Kopie. Das geschieht immer, sobald die neue Version einmal gestartet war, auch wenn sie keine Umbauten an der Datenbank gemacht hat. Denn Klarix ändert beim Start auch ohne Umbau einzelne Daten.
3. Er wartet, bis die alte Version wieder gesund ist.

Das Fenster zeigt dann **Update fehlgeschlagen** ({{fig:update-failed}}) und auf der Karte „{Version} läuft wieder“. Die Daten sind auf dem Stand vor dem Update. **Was du in der kurzen Zeit eingegeben hast, in der die neue Version lief, ist weg.** Diese Zeit ist kurz: Sie reicht vom Start der neuen Version bis zum Erkennen des Fehlers, höchstens so lange wie die Wartezeit der Funktionsprüfung (Standard 300 Sekunden). Die Datenbankdatei der fehlgeschlagenen Version bleibt zur Fehlersuche im Datenordner als `klarix.db.failed-<Zeitstempel>` erhalten, bis das nächste Update gelingt.

![Das Fenster nach einem fehlgeschlagenen Update](bilder/update-failed.png "Das Fenster Update fehlgeschlagen mit der Fehlermeldung, den fünf Schritten und den zwei Zeilen der Rückkehr")

Misslingt auch die Rückkehr, zeigt Klarix **Update fehlgeschlagen: Eingriff nötig**. Was du dann tust, steht in Abschnitt 19.4.

**Wenn der Updater während des Updates angehalten wird.** Das geschieht zum Beispiel bei `docker compose stop updater` oder wenn der Rechner neu startet. Das Update bleibt dann stehen. Beim nächsten Start des Updaters bringt er den Lauf selbst in Ordnung. Was er tut, hängt davon ab, wie weit das Update war:

| Der Updater wurde angehalten … | Was beim nächsten Start geschieht |
|---|---|
| bei der Vorbereitung oder beim Laden des Images | Klarix und die Daten waren nicht verändert. Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. |
| beim Anhalten von Klarix, bei der Sicherung oder beim Prüfen der Sicherung | Der Updater startet die alte Version wieder. Die Datenbank wurde nicht angetastet. Übrig gebliebene Sicherungsdateien räumt er auf (Abschnitt 17.1). Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. Bis der Updater wieder läuft, ist Klarix nicht erreichbar. |
| nachdem die neue Version gestartet war (Funktionsprüfung) | Läuft die neue Version gesund, behält der Updater sie und schließt das Update mit dem normalen Aufräumen ab. Es zählt als erfolgreiches Update. Läuft sie nicht gesund, kehrt er vollständig zur alten Version und ihren Daten zurück, wie oben beschrieben. Das Update endet als **Update fehlgeschlagen** mit dem Code `updater.interrupted`. Misslingt die Rückkehr, zeigt Klarix **Update fehlgeschlagen: Eingriff nötig** (Abschnitt 19.4). |

**Hast du Klarix in der Zwischenzeit von Hand geändert**, ändert der Updater beim nächsten Start **nichts**. Das betrifft zum Beispiel `docker compose pull && docker compose up -d` auf eine andere Version oder eine Rückkehr zur alten Version mit neu erstelltem Container. Der Updater erkennt, dass Klarix nicht mehr so eingerichtet ist, wie das Update es verlassen hat. Er tauscht und löscht dann keine Datenbank. Er startet, stoppt und erstellt keinen Container. Er ändert kein Image und keinen Tag und löscht keine Sicherung. Klarix läuft so weiter, wie du es jetzt eingerichtet hast. Das Update endet als **Update unterbrochen · nichts zurückgesetzt**, das Fenster heißt „Update auf {Version} unterbrochen, der Updater hat nichts zurückgesetzt“, der Code ist `updater.recovery_skipped`. Dasselbe passiert, wenn die neue Version nicht gesund läuft und der letzte Schritt des Updates mehr als eine Stunde zurückliegt. Die Datenbank wird dann nicht zurückgetauscht, weil seitdem Daten hinzugekommen sein können. Ein Neustart des Rechners oder von Docker zählt nicht als Änderung von Hand: Er startet die Container nur neu, und der Updater stellt wie oben wieder her.

Was übrig bleibt und was du tust, steht im Protokoll des Updaters (`docker compose logs updater`). Dort sind die Reste des Updates aufgelistet, zum Beispiel eine Datei `klarix.db.failed-…` im Datenordner, der Image-Tag `klarix-rollback` und Sicherungen. Zu jedem Rest steht der Befehl, der ihn entfernt. Du musst nichts davon entfernen. Danach kann ein neues Update laufen.

Wird der Updater während dieser Wiederherstellung noch einmal angehalten, beginnt sie beim nächsten Start von vorn. Ein neuerer Updater übernimmt auch ein Update, das ein älterer Updater unfertig hinterlassen hat.

Im Aktivitätslog stehen dazu die Einträge **Update angefordert**, **Update installiert**, **Update nicht installiert**, **Update fehlgeschlagen, alte Version wiederhergestellt** und **Update fehlgeschlagen, Wiederherstellung fehlgeschlagen** (Abschnitt 14.7).

**Die Sicherung vor dem Update.** Der Updater legt sie im Sicherungsordner ab (Standard: der Ordner `backups` neben der Compose-Datei). Die Datei heißt `klarix-<alte Version>-to-<neue Version>-<Datum>-<Uhrzeit>.db`, daneben liegt eine Prüfsummen-Datei mit der Endung `.sha256`. Er behält die Sicherungen der letzten drei erfolgreichen Updates und die Sicherung eines gescheiterten Updates bis zum nächsten Erfolg. Andere Dateien in diesem Ordner fasst er nie an. Wie du eine Sicherung zurückspielst, steht in Abschnitt 17.2.

Nach einem erfolgreichen Update löscht der Updater die Reste fehlgeschlagener Versionen (Dateien `klarix.db.failed-…`) und das alte Image. Ist er selbst älter als die neue Version, ersetzt er sich durch die neue. Das klappt nicht überall (Abschnitt 16.8).

> [!WARNUNG] **Grenzen des Updates per Klick.** Lies das, bevor du dich darauf verlässt:
>
> - **Platz:** Ist im Sicherungsordner oder im Datenordner von Klarix zu wenig Platz, bricht der Updater ab. Die Meldung nennt den Ort („Zu wenig Platz im Sicherungsordner“ oder „Zu wenig Platz im Datenordner von Klarix“) und die nötigen und freien Megabyte. Schaffe dort Platz und versuche es erneut. Es wurde nichts verändert.
> - **Lange Umbauten:** Braucht die neue Version beim Start länger als die Wartezeit (Standard 300 Sekunden), wertet der Updater das als Fehler und kehrt zurück. Bei einer sehr großen Datenbank stellst du `UPDATER_HEALTH_TIMEOUT` höher ein (Abschnitt 16.6).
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

Der Reiter **Server** ({{fig:admin-server}}) zeigt, wie ausgelastet der Rechner ist: Prozessor, Arbeitsspeicher und Laufwerke. Darunter steht die Karte **Datenbank** (siehe unten). Mit **Aktualisieren** liest du die Werte neu. Über das Zahnrad an einem Wert legst du Warn- und kritische Schwellen in Prozent fest und gibst ihm auf Wunsch einen Namen.

![Der Server](bilder/admin-server.png "Ringe für Prozessor, Arbeitsspeicher und Laufwerke und darunter die Karte Datenbank")

Die Karte **Datenbank** zeigt:

- die **Art** (SQLite-Datei), den **Speicherort**, die **Größe** und die **SQLite-Version**,
- das **Schreibprotokoll (WAL)**: die Hilfsdatei `klarix.db-wal`, in die SQLite Änderungen zuerst schreibt. Klarix leert sie regelmäßig. Sie gehört zur Datenbank,
- die **letzte Sicherung** mit Zeit, Datei und Art sowie die Zahl der **Sicherungen** und ihren Ordner (Abschnitt 17.1),
- den Knopf **Jetzt sichern**. Du kannst damit jederzeit eine geprüfte Sicherung anlegen (Abschnitt 17.1). Das Ergebnis erscheint direkt unter dem Knopf, eine Fehlermeldung samt Fehler-ID weiter unten auf der Karte.

Zusätzlich erscheinen Hinweise, aber nur wenn sie zutreffen:

- „Der Datenordner liegt auf …. SQLite braucht einen lokalen Datenträger, siehe Handbuch.“ (Abschnitt 19.5),
- „Aus PostgreSQL übernommen am …: … Tabellen, … Zeilen, geprüft.“ und, solange PostgreSQL unverändert ist, der Hinweis, dass die PostgreSQL-Angaben nicht mehr gebraucht werden (Abschnitt 16.10),
- eine Meldung, wenn die letzte automatische Sicherung fehlgeschlagen ist.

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

Dieses Kapitel ist für Personen, die Klarix auf einem Windows-PC oder auf einem Server einrichten.

## 16.1 Was du brauchst

Klarix ist **ein einziges Programm**. Es braucht keine Datenbank-Software und keinen zweiten Server. Alle Daten liegen in **einer Datei** im Datenordner von Klarix: `klarix.db`. Das ist eine SQLite-Datei. SQLite ist eine Datenbank, die als einzelne Datei gespeichert wird. Klarix legt die Datei beim ersten Start selbst an. Du musst nichts vorbereiten und kein Passwort für eine Datenbank vergeben.

Klarix läuft als **Programm unter Windows 11** (Abschnitt 16.4), als Docker-Container mit Docker Compose (Abschnitt 16.2) oder auf Unraid (Abschnitt 16.3).

> [!WARNUNG] **Der Datenordner muss auf einem lokalen Laufwerk liegen.** SQLite arbeitet auf Netzfreigaben (NFS, SMB) und auf Unraids Benutzerfreigaben unter `/mnt/user` nicht zuverlässig. Klarix schreibt dann eine Warnung ins Log und zeigt sie in der App-Administration auf dem Reiter **Server**. Bei Unraid nimmst du deshalb einen Cache- oder Pool-Pfad wie `/mnt/cache/appdata/klarix` (Abschnitt 16.3). Bei Docker Compose ist das Volume `klarix_data` in Ordnung.

> [!HINWEIS] **Kommst du von einer Version mit PostgreSQL?** Dann brauchst du PostgreSQL nach dem Umzug nicht mehr. Klarix kopiert deine Daten beim ersten Start der neuen Version selbst in die Datei `klarix.db`. Was du dabei tust, steht in Abschnitt 16.10.

> [!WARNUNG] **Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt. Eine automatische Umwandlung gibt es nicht. Ist in deiner Einrichtung noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt (oder ein anderer unbekannter Wert), bricht Klarix beim Start mit einer klaren Meldung ab. Entferne die Einstellung `DB_PROVIDER`. Der Wert `sqlite` ist erlaubt. Wer bewusst mit einer leeren Datenbank neu anfangen will, setzt außerdem einmal `KLARIX_NEW_DATABASE=1` (Abschnitt 16.6).

Sobald Klarix läuft, erreichst du es im Browser über die Adresse des Servers und einen Port, zum Beispiel `http://192.0.2.10:8080`. Die Voreinstellung für den Port ist **8080**. Im Container hört Klarix immer auf Port 80, den Port auf dem Server legst du selbst fest.

## 16.2 Docker Compose

**Docker** führt Programme in abgeschlossenen „Containern“ aus. **Docker Compose** startet mehrere Container nach einer gemeinsamen Datei. Das ist der empfohlene Weg, Klarix mit Docker zu betreiben. Das fertige Image heißt `ghcr.io/sushiflux/klarix`.

Die mitgelieferte Compose-Datei enthält:

- **klarix:** die App. Sie speichert alles im Volume `data`, das Docker `klarix_data` nennt.
- **updater:** der Dienst für Updates per Klick. Er ist **ausgeschaltet**, bis du ihn einschaltest (Abschnitt 16.8).

Es gibt zwei **Kanäle** als Tags:

| Tag | Inhalt |
|---|---|
| `latest` | nur vollständige Releases (Standard) |
| `nightly` | Nightlies und Releases |
| Versionsnummer, zum Beispiel `2026.11.12` | genau diese Version (kein Update per Klick, siehe Abschnitt 16.8) |

**Einrichten:**

1. Lade von der Release-Seite des Projekts die Dateien `klarix-compose.yaml` und `klarix.env.example`. Die Datei zu einer Nightly-Version startet schon im Kanal `nightly`, die zu einem Release im Kanal `latest`.
2. Lege einen leeren Ordner an. Speichere die erste Datei darin als `compose.yaml` und die zweite als `.env` (mit dem Punkt am Anfang).
3. Starte mit `docker compose up -d` im Ordner mit den beiden Dateien. Für einen ersten Versuch musst du in `.env` nichts ändern. Ein Datenbank-Passwort gibt es nicht.
4. Öffne `http://127.0.0.1:8080` auf dem Server und richte das erste Konto mit dem Setup-Code ein (Abschnitt 2.1). Den Code zeigt dir `docker compose logs klarix`. Suche die Zeile „Ersteinrichtung offen“. Klarix schreibt sie bei jedem Start erneut, solange die Einrichtung offen ist. Findest du sie nicht, zum Beispiel weil das Protokoll abgeschnitten ist, lies die Datei: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt` (mit deinen Werten für `PUID` und `PGID`, falls du sie geändert hast).

> [!WARNUNG] Führe auf dieser Installation **nie** `docker compose down -v` aus (und nie `docker volume rm klarix_data`). Die Option `-v` löscht die Volumes, und mit ihnen deine Datenbank. Ein einfaches `docker compose down` entfernt nur die Container. `docker compose up -d` bringt sie mit allen Daten zurück.

Das sind die Einstellungen in `.env`:

| Einstellung | Bedeutung |
|---|---|
| `KLARIX_TAG` | Der Kanal: `latest` oder `nightly` (Standard `latest`). Der Tag legt auch fest, welche Updates Klarix anbietet. |
| `KLARIX_BIND` | Adresse, auf der Klarix lauscht. Standard `127.0.0.1`: nur dieser Rechner. Dann gehört ein Reverse Proxy mit HTTPS davor (Abschnitt 16.5). `0.0.0.0` öffnet Klarix für das ganze Netz, zum Beispiel für ein vertrauenswürdiges Heimnetz. |
| `KLARIX_PORT` | Port auf dem Rechner (Standard 8080). Wähle einen anderen, wenn er belegt ist. Im Container ist es immer 80. |
| `PUID`, `PGID` | Benutzer und Gruppe, unter denen die App und der Updater laufen (Standard 1000). Deine eigenen Werte zeigen `id -u` und `id -g`. `0` wird abgelehnt. **App und Updater müssen dieselben Werte haben**, denn sie teilen sich den Ordner `/update`. Trage sie nur hier ein, nicht bei einem einzelnen Dienst in `compose.yaml`. Was bei verschiedenen Werten geschieht, steht in Abschnitt 16.8. |
| `ALLOWED_HOSTS`, `TRUSTED_PROXIES` | Erlaubte Namen und Reverse Proxys (Abschnitt 16.5). |
| `KLARIX_BACKUP_INTERVAL_HOURS`, `KLARIX_BACKUP_KEEP_RECENT`, `KLARIX_BACKUP_KEEP_DAILY_DAYS` | Die automatischen Sicherungen von Klarix (Abschnitt 17.1): Abstand in Stunden (Standard 6), Zahl der neuesten Sicherungen, die bleiben (20), und Zahl der Tage, für die die erste Sicherung eines Tages bleibt (60). |
| `KLARIX_BACKUP_DIR` | Ordner auf dem Rechner, in den der Updater vor jedem Update eine Sicherung legt (Standard `./backups`, also neben der Compose-Datei). Es soll ein Ordner auf dem Rechner sein, kein Docker-Volume (Abschnitt 17.1). |
| `COMPOSE_PROFILES` | Schaltet den Updater ein: `COMPOSE_PROFILES=updater` (Abschnitt 16.8). |
| `DOCKER_SOCKET` | Pfad zum Docker-Socket für den Updater (Standard `/var/run/docker.sock`). Bei Docker ohne Root-Rechte (Rootless) ist es `/run/user/<Benutzer-ID>/docker.sock`, bei Docker Desktop `/run/host-services/docker.proxy.sock` (Abschnitt 16.8). |
| `UPDATER_HEALTH_TIMEOUT` | Sekunden, die die neue Version nach einem Update zum Starten hat (Standard 300). |

Die Datei `.env` ist die **einzige** Quelle für diese Einstellungen. Compose liest sie beim Start und der Updater später noch einmal. Der Updater sieht keine Variablen aus der Shell, in der du `docker compose up` eingegeben hast. Trage deshalb jede Einstellung in `.env` ein.

Weitere Einstellungen aus Abschnitt 16.6 (zum Beispiel `FINTS_ALLOW_PRIVATE_HOSTS`) trägst du in `compose.yaml` beim Dienst `klarix` unter `environment:` ein.

Gut zu wissen:

- Der Container läuft **nie als root**. Mit `PUID` und `PGID` legst du den Benutzer fest. Der Wert `0` wird abgelehnt.
- Alles, was Klarix schreibt, liegt im Volume `data`, das Docker `klarix_data` nennt: die Datenbank `klarix.db`, die erzeugten Schlüssel (Datei `klarix_secrets.env`, bei Installationen aus der Fluxo-Zeit `fluxo_secrets.env`), der Setup-Code und die automatischen Sicherungen im Ordner `backups`. Das Protokoll schreibt Klarix nicht in eine Datei, sondern auf die Konsole des Containers (`docker compose logs klarix`). Die Schlüssel erzeugt Klarix beim ersten Start selbst. Du musst sie nirgends eintragen.
- Je Datenordner darf nur **eine** Klarix-Instanz laufen. Klarix legt dafür die Sperrdatei `klarix.lock` an. Ein zweiter Container auf demselben Datenordner startet nicht.
- Das Wurzel-Dateisystem des Containers ist schreibgeschützt. Das ist beabsichtigt.
- Die Daten liegen absichtlich in **benannten Volumes** und nicht in Ordnern wie `./data`. Der Updater erstellt den Container aus seinem eigenen Container heraus neu. Ein relativer Ordner würde dort auf den falschen Pfad zeigen, und Klarix startete mit leeren Daten. Füge dem Dienst `klarix` deshalb keine relativen Pfade hinzu.
- Die Sicherungen im Volume schützen nicht davor, dass das Volume selbst verloren geht. Kopiere sie zusätzlich an einen anderen Ort (Abschnitt 17.1).

## 16.3 Unraid

Unraid ist ein Betriebssystem für Heimserver. Klarix hat dafür eine fertige Vorlage. Du brauchst nichts weiter: keine Datenbank und keinen zweiten Container.

1. Öffne in Unraid den Reiter **Docker** und lege den Container **Klarix** aus der Vorlage an.
2. Fülle die Felder aus: **Web UI Port** (Standard 8080) und **App Data**.
3. Lass bei **App Data** den Standard `/mnt/cache/appdata/klarix` stehen. Liegt dein Share `appdata` auf einem anderen Pool, nimm `/mnt/<Pool>/appdata/klarix`. Dort liegen `klarix.db`, die Schlüssel und die automatischen Sicherungen (Ordner `backups`). **Warum Cache oder Pool:** SQLite braucht ein lokales Laufwerk. Der Pfad `/mnt/user/...` läuft über die Zusammenführungsschicht von Unraid (FUSE) und ist dafür nicht verlässlich, eine Netzfreigabe erst recht nicht.
4. Optional, unter den erweiterten Einstellungen: Trage bei **Backups** einen Ordner für die automatischen Sicherungen ein, zum Beispiel `/mnt/user/backups/klarix` auf dem Array. So überstehen die Sicherungen den Verlust des Cache-Laufwerks. Nimm einen Ordner nur für Klarix. Sein Inhalt gehört danach dem App-Benutzer. Bleibt das Feld leer, liegen die Sicherungen im Ordner `backups` des Datenordners.
5. Lass die Felder **Old PostgreSQL: …** leer. Sie gibt es nur für den Umzug aus einer älteren Version (Abschnitt 16.10).
6. Trage bei **Allowed Hosts** den Namen ein, unter dem du Klarix aufrufst (Abschnitt 16.5). Der Eintrag **Trusted Proxies** ist nur nötig, wenn ein Reverse Proxy davor steht.
7. Klicke auf **Apply** und öffne `http://<Unraid-IP>:8080`.
8. Richte das erste Konto mit dem Setup-Code ein. Du findest ihn im Log: Klicke im Reiter **Docker** auf das Symbol von Klarix und wähle **Logs**. Suche die Zeile „Ersteinrichtung offen“. Alternativ liegt er in `/mnt/cache/appdata/klarix/setup-code.txt` (bei einem anderen Pfad in **App Data** dort). Öffne die Datei in der Shell des Unraid-Servers. Die Konsole des Containers kann sie nicht lesen.

Eine **bestehende Installation** behält ihren Pfad bei **App Data**. Ändere ihn nicht, wenn du einen vorhandenen Container auf diese Version umstellst. Beginnt der Pfad mit `/mnt/user/` und liegt der Share auf dem Cache oder einem Pool, warnt Klarix im Log. Der gleiche Ordner unter `/mnt/cache/…` ist dann der bessere Pfad (Abschnitt 19.5).

Die Vorlage startet den Container schon mit den Sicherheitseinstellungen (`PUID` 99 und `PGID` 100, nur drei Rechte, schreibgeschütztes Dateisystem). Verändere sie nur, wenn du weißt, warum.

Updates installierst du im Docker-Reiter: **Check for Updates**, dann **Update**. Für Nightlies stellst du den Tag im Feld **Repository** der Vorlage auf `:nightly` um.

## 16.4 Das Windows-Programm {#windows}

Klarix gibt es auch als **Programm für Windows 11**. Du installierst es wie jedes andere Programm und startest es mit einem Doppelklick. Es hat ein eigenes Fenster. Du brauchst keinen Browser, kein Docker und keinen Server.

Damit hast du drei Wege, Klarix zu betreiben:

| Weg | Wann er passt |
|---|---|
| **Windows-Programm** (dieser Abschnitt) | Du willst Klarix auf einem Windows-11-PC benutzen, allein oder mit mehreren Personen an demselben PC. |
| **Docker** (Abschnitt 16.2) | Klarix soll auf einem Rechner oder Server dauerhaft laufen und im Heimnetz erreichbar sein, auch vom Handy. |
| **Unraid** (Abschnitt 16.3) | Du hast einen Unraid-Heimserver. |

> [!HINWEIS] Das Windows-Programm läuft **nur auf diesem PC**. Andere Rechner und das Handy erreichen es nicht. Wenn du Klarix von mehreren Geräten aus nutzen willst, nimm Docker oder Unraid. Das Programm hat seine eigenen Daten. Daten aus einer Docker- oder Unraid-Installation übernimmt es nicht.

### Was du brauchst

- **Windows 11** in der 64-Bit-Fassung.
- Die Windows-Komponente **WebView2 Runtime**. Klarix zeigt damit sein Fenster. Sie gehört zu Windows 11. Fehlt sie oder ist sie beschädigt, zeigt Klarix beim Start das Fenster „Das Fenster von Klarix kann nicht gestartet werden“ mit dem Code `KLX-DESK-WV-01`. Der Knopf **Download-Seite öffnen** führt zur kostenlosen Installation bei Microsoft. Danach startest du Klarix neu.
- **Keine Administratorrechte.** Das Programm wird nur für dein Windows-Konto installiert.
- Eine Internetverbindung, aber nur für den Abruf deiner Bank und für die Suche nach Updates.

### Herunterladen und installieren

1. Öffne die Release-Seite des Projekts: `https://github.com/sushiflux/Klarix/releases`.
2. Wähle eine Veröffentlichung. **Release** sind die stabilen Versionen. **Nightly** sind Vorabversionen, die neue Funktionen früher zeigen und eher Fehler haben.
3. Lade die Datei `Klarix-Setup-<Version>.exe` herunter. Daneben liegt eine Datei mit der Endung `.sha256`.
4. Prüfe die Datei, wenn du sicher sein willst, dass sie unverändert ist. Gib in PowerShell ein: `(Get-FileHash .\Klarix-Setup-<Version>.exe -Algorithm SHA256).Hash.ToLower()`. Das Ergebnis muss mit dem Anfang der `.sha256`-Datei übereinstimmen.
5. Starte die Datei mit einem Doppelklick. Windows warnt dich jetzt vermutlich (siehe unten).
6. Das Setup stellt keine Fragen. Es installiert Klarix und startet es. Du findest danach eine Verknüpfung auf dem Desktop und im Startmenü. Unter **Einstellungen**, **Apps** steht Klarix mit dem Herausgeber SushiFlux.

Der **Kanal** (Release oder Nightly) steht mit dem Setup fest, das du installiert hast. Du kannst ihn in Klarix nicht ändern. Das Programm sucht dann nur Updates in diesem Kanal.

### Die Warnung von Windows beim ersten Start

Klarix ist noch **nicht digital signiert**. Eine Signatur ist ein Nachweis, von wem ein Programm stammt. Sie kostet Geld, und für ein Hobbyprojekt gibt es sie noch nicht. Deshalb behandelt Windows das Setup wie ein unbekanntes Programm:

1. Windows zeigt ein blaues Fenster mit der Überschrift **Der Computer wurde durch Windows geschützt**. Als Herausgeber steht „Unbekannter Herausgeber“.
2. Klicke auf **Weitere Informationen**.
3. Klicke auf **Trotzdem ausführen**.

Dasselbe kann bei jeder neuen Version wieder passieren. Auch dein Browser kann beim Herunterladen warnen, dass die Datei nicht häufig heruntergeladen wird. Behalte die Datei, wenn du sie von der Release-Seite des Projekts geholt hast.

> [!WARNUNG] Auf manchen PCs ist die **Intelligente App-Steuerung** („Smart App Control“) von Windows eingeschaltet. Sie ist nur bei einer Neuinstallation von Windows 11 von Anfang an aktiv. Sie lässt unsignierte Programme gar nicht erst starten, und es gibt kein „Trotzdem ausführen“. Ob sie aktiv ist, siehst du unter **Einstellungen**, **Datenschutz und Sicherheit**, **Windows-Sicherheit**, **App- und Browsersteuerung**. Willst du sie nicht ausschalten, betreibst du Klarix mit Docker oder Unraid.

Auch Virenprogramme melden bei unsignierten Programmen öfter einen falschen Alarm. Die Prüfsumme aus Schritt 4 hilft dir, die Datei zu prüfen.

### Erster Start und erstes Konto

Beim ersten Start zeigt Klarix kurz „Klarix wird gestartet …“. Dann erscheint die Seite zum Einrichten ({{fig:desktop-setup}}).

![Das erste Konto im Windows-Programm einrichten](bilder/desktop-setup.png "Das Formular zum Einrichten mit den Feldern Benutzername, Passwort und Passwort wiederholen, ohne Setup-Code")

1. Gib einen **Benutzernamen** ein.
2. Gib ein **Passwort** ein und wiederhole es.
3. Klicke auf **Einrichten und anmelden**.

Einen **Setup-Code** (Abschnitt 2.1) brauchst du im Programm nicht. Den eingebauten Teil von Klarix erreicht nur das Klarix-Fenster selbst, kein anderes Programm und keine Webseite. Das erste Konto wird **Administrator**. Alles Weitere ist wie in Kapitel 2.

### Anmelden und mehrere Personen

Anmeldung und Benutzerverwaltung funktionieren **genau wie bei Docker und Unraid**:

- Jede Person hat ein eigenes Konto mit eigenen Daten. Du legst weitere Konten in der App-Administration an (Abschnitt 14.6).
- Du kannst die Zwei-Faktor-Anmeldung einrichten und verlangen (Abschnitte 13.4 und 14.3).
- Klarix fragt bei sicherheitsrelevanten Aktionen dein Passwort erneut ab (Abschnitt 14.8).
- Nach 8 Minuten ohne Eingabe warnt Klarix, nach 10 Minuten meldet es dich ab (Abschnitt 2.4).

Meldet sich ein anderes Windows-Konto an demselben PC an und startet Klarix, bekommt es sein **eigenes** Klarix mit eigenen Daten und eigenen Benutzern.

### Passkeys gibt es im Programm nicht

**Passkeys und Sicherheitsschlüssel** (Abschnitt 13.5) sind im Windows-Programm nicht verfügbar. Ein Passkey ist an einen Internetnamen gebunden, zum Beispiel `klarix.example.com`. Das Programm läuft aber unter einer reinen Zahlenadresse (`127.0.0.1`). Klarix schaltet Passkeys dort deshalb ab. Im Programm fehlt der Knopf **Mit Passkey anmelden**. Du kannst keinen Passkey hinzufügen. Der Authenticator-Code (Abschnitt 13.4) funktioniert wie überall.

Hat ein Konto **nur einen Passkey oder Sicherheitsschlüssel** als zweiten Faktor und keine Authenticator-App, lässt Klarix die Anmeldung im Programm **nicht** zu ({{fig:desktop-passkey}}). Mit dem Passwort allein wäre das Konto schwächer geschützt, als es die Person eingestellt hat.

![Anmeldung im Programm abgelehnt, weil nur ein Passkey eingerichtet ist](bilder/desktop-passkey.png "Die Anmeldeseite mit der Meldung Anmeldung im Programm nicht möglich und dem Weg, wie es weitergeht")

So geht es weiter:

1. Melde dich dort an, wo Passkeys funktionieren, zum Beispiel im Browser bei einer Docker- oder Unraid-Installation.
2. Richte zusätzlich eine Authenticator-App ein: Klicke oben rechts auf deinen Namen (Benutzermenü), wähle **Einstellungen**, öffne den Reiter **Sicherheit** und klicke im Abschnitt **Zwei-Faktor-Authentifizierung** auf **Aktivieren** (Abschnitt 13.4).
3. Oder bitte einen Administrator, die Zwei-Faktor-Anmeldung deines Kontos zurückzusetzen (Abschnitt 14.6).

Verlangt der Administrator die Zwei-Faktor-Anmeldung für alle (Abschnitt 14.3), zählt ein Passkey im Programm nicht. Klarix führt dann zur Einrichtung der Authenticator-App.

**Gespeicherte Passkeys entfernen.** Solange ein Konto einen Passkey oder Sicherheitsschlüssel gespeichert hat, lässt Klarix im Programm das Ausschalten der Authenticator-App nicht zu. Sonst bliebe nur der Schlüssel als zweiter Faktor, und du könntest dich im Programm nicht mehr anmelden. Die Meldung unter **Deaktivieren** steht vollständig da und nennt den Weg. Entferne zuerst die Schlüssel: Öffne oben rechts über deinen Namen **Einstellungen**, den Reiter **Sicherheit** und den Abschnitt **Sicherheitsschlüssel und Passkeys**. Im Programm erscheint dieser Abschnitt nur, wenn Schlüssel gespeichert sind. Er hat keinen Knopf zum Hinzufügen und sagt in einer Zeile, dass Passkeys im Programm nicht funktionieren. Klicke bei einem Schlüssel auf das Papierkorb-Symbol, bestätige die Rückfrage und gib bei Bedarf dein Passwort ein (Abschnitt 14.8). Danach kannst du die Authenticator-App ausschalten.

### Das Fenster

Die Kopfleiste von Klarix ist zugleich die Titelleiste des Fensters ({{fig:desktop-titlebar}}). Mit gedrückter Maustaste an einer freien Stelle der Kopfleiste verschiebst du das Fenster.

![Die Fensterknöpfe in der Kopfleiste](bilder/desktop-titlebar.png "Der rechte Teil der Kopfleiste mit Benutzermenü und den drei Knöpfen Minimieren, Maximieren und Schließen, nummeriert von 1 bis 3")

Rechts stehen drei Knöpfe:

1. **Minimieren:** legt das Fenster in die Taskleiste.
2. **Maximieren** oder **Verkleinern:** füllt den Bildschirm oder stellt die vorherige Größe wieder her.
3. **Schließen:** beendet Klarix.

Das solltest du wissen:

- **Schließen beendet das Programm.** Es bleibt kein Symbol im Hintergrund. Klarix zeigt kurz „Klarix wird beendet …“ und sichert dabei noch, was nötig ist. Warte, bis das Fenster zu ist.
- Klarix läuft nur **einmal**. Startest du es noch einmal, holt Windows das offene Fenster nach vorn.
- Klarix merkt sich Größe und Ort des Fensters. Kleiner als etwa 500 Bildpunkte in der Breite und Höhe lässt es sich nicht ziehen.
- Links zu fremden Webseiten und das **Handbuch** öffnen sich in deinem Standardbrowser, nicht im Klarix-Fenster.

### Daten, Sicherungen und Protokolle

Klarix legt alles in einem Ordner nur für dein Windows-Konto ab: `%LOCALAPPDATA%\SushiFlux\Klarix`. Du erreichst ihn auch, wenn du `%LOCALAPPDATA%\SushiFlux\Klarix` in die Adresszeile des Explorers eingibst. Den Ordner öffnest du in Klarix mit **Datenordner öffnen** (siehe „Der Reiter Programm“ unten).

| Was | Wozu |
|---|---|
| `klarix.db` (mit den Hilfsdateien `klarix.db-wal` und `klarix.db-shm`) | die Datenbank mit Konten, Buchungen, Benutzern und Einstellungen |
| Ordner `backups` | die Sicherungen der Datenbank (Abschnitt 17.1) |
| Ordner `keys`, darin `klarix-secrets.dat` | die Schlüssel dieser Installation |
| Ordner `logs` | die Protokolle (siehe unten) |
| Ordner `webview` | Zwischenspeicher des Fensters |
| `window.json`, `port.json`, `program.json` | Größe und Ort des Fensters, die gemerkte Adresse und Einstellungen wie Sprache und Kanal |
| `instance-<Nummer>.json` | nur während Klarix läuft: damit ein zweiter Start das offene Fenster findet und nach vorn holt |

**Wer den Ordner lesen kann:** Programme, die Windows mit niedrigen Rechten abschottet (zum Beispiel Teile eines Browsers), können deine Datenbank, Sicherungen, Schlüssel und Protokolle nicht lesen; normale Programme unter deinem Windows-Konto können es weiterhin. Der Zwischenspeicher des Fensters (Ordner `webview`) ist davon ausgenommen.

**Die Schlüssel sind an dein Windows-Konto gebunden.** Klarix verschlüsselt damit deine Bank-PINs. Windows schützt die Datei `klarix-secrets.dat` so, dass nur dein Windows-Konto sie lesen kann. Das schützt die PINs, wenn jemand deinen Ordner kopiert. Es bedeutet auch: Eine Sicherung, die du auf einen anderen PC oder in ein anderes Windows-Konto bringst, hat die Konten und Buchungen, aber die Bank-PINs musst du dort neu eingeben.

**Sicherungen:** Klarix sichert die Datenbank im Programm genauso von selbst wie bei Docker (Abschnitt 17.1). Eine Sicherung von Hand legst du auf dem Reiter **Programm** an (Abschnitt 14.7). Kopiere den Ordner `backups` ab und zu auf einen anderen Datenträger.

**Protokolle:** Klarix schreibt für jeden Tag eine Datei `klarix-<Jahr>-<Monat>-<Tag>.log` in den Ordner `logs`. Eine Datei wird höchstens 10 MB groß, Dateien älter als 14 Tage löscht Klarix. Passwörter und Bank-PINs schreibt Klarix nicht ins Protokoll. Den Ordner öffnest du mit **Protokolle öffnen**. Die Dateien helfen dir und dem Projekt bei der Fehlersuche.

### Ein eigener Datenordner an anderer Stelle

Normalerweise brauchst du das nicht: Klarix benutzt den Ordner oben. Willst du die Daten an einer anderen Stelle haben, nennst du Klarix den Ordner in einer **Umgebungsvariable**. Das ist eine Einstellung von Windows, die Programme beim Start lesen. Sie heißt `KLARIX_DESKTOP_DATA_DIR`.

**Der Ordner muss Klarix allein gehören.** Liegt dort etwas Fremdes, kann Klarix deine Daten nicht durchgehend vor anderen Konten und Programmen schützen. Deshalb startet Klarix dann nicht. Es zeigt den Code `KLX-DESK-DATA-03` und hat in dem Ordner nichts verändert. Das gilt für diese Fälle:

| Was Klarix findet | Was das heißt |
|---|---|
| Fremde Dateien oder Ordner | Alles, was nicht von Klarix stammt, auch in den Unterordnern von Klarix. Die Dateien `desktop.ini` und `Thumbs.db`, die der Explorer selbst anlegt, zählen nicht. |
| Eine Umleitung an einen anderen Ort | Eine Junction, ein symbolischer Link (beides Verweise auf einen anderen Ordner oder eine andere Datei) oder ein Platzhalter eines Cloud-Speichers im Ordner. |
| Der Besitz eines anderen Windows-Kontos | Der Ordner oder etwas darin gehört einem anderen Konto. |
| Die oberste Ebene eines Laufwerks | Zum Beispiel `D:\`. Dort legt auch Windows eigene Dateien ab. |
| Etwas, das sich nicht prüfen lässt | Klarix darf den Ordner oder einen Eintrag nicht ansehen. |

Das Fenster mit der Meldung nennt den Ordner, den ersten Fund und den Grund. Der Standardordner `%LOCALAPPDATA%\SushiFlux\Klarix` wird nie abgelehnt. Hast du bisher einen Ordner benutzt, in dem auch andere Dateien liegen, erscheint die Meldung beim nächsten Start. Deine Daten sind noch da. Du ziehst sie nur um.

**So richtest du einen eigenen Ordner ein:**

1. Beende Klarix.
2. Lege auf einem Laufwerk dieses PCs einen neuen, leeren Ordner nur für Klarix an, zum Beispiel `D:\Klarix-Daten`.
3. Liegen schon Daten von Klarix in einem anderen Ordner, nimm sie mit (siehe unten).
4. Gib in der Suche des Startmenüs „Umgebungsvariablen“ ein und öffne **Umgebungsvariablen für dieses Konto bearbeiten**.
5. Lege eine neue Variable mit dem Namen `KLARIX_DESKTOP_DATA_DIR` an. Gibt es sie schon, bearbeite sie.
6. Trage als Wert den vollständigen Pfad des Ordners ein und bestätige.
7. Starte Klarix. Meldet Klarix noch den alten Ordner, melde dich einmal bei Windows ab und wieder an.

**Daten mitnehmen:** Verschiebe **alles von Klarix zusammen** in den neuen Ordner:

- alle Dateien, deren Name mit `klarix.db` beginnt,
- die Dateien `klarix-database.json`, `klarix.lock`, `program.json`, `port.json` und `window.json`,
- die Ordner `keys`, `backups`, `logs` und `webview`.

Fremde Dateien bleiben zurück, auch solche, die in diesen Ordnern liegen. Gehört etwas einem anderen Windows-Konto, **kopiere** die Dateien, statt sie zu verschieben: Erst die Kopien gehören deinem Konto.

> [!WARNUNG] Vergiss den Ordner `keys` nicht. Ohne ihn sind gespeicherte Bank-PINs nicht mehr lesbar. Bleib außerdem bei demselben Windows-Konto, denn nur damit lassen sich die Schlüssel öffnen.

> [!HINWEIS] Lege auch später nichts Eigenes in diesen Ordner, sonst startet Klarix beim nächsten Mal nicht. Nimm keinen Ordner unter `%LOCALAPPDATA%\Klarix`: Dort ist das Programm installiert, und beim Deinstallieren wird dieser Ordner gelöscht. Einen eigenen Datenordner auf einem lokalen Laufwerk dürfen danach nur dein Konto, Windows selbst und die Administratoren öffnen. Auf Netzlaufwerken und Datenträgern mit FAT oder exFAT kann Klarix ihn nicht schützen.

### Mit Windows starten

Klarix kann beim Anmelden bei Windows von selbst starten. Es startet dann **minimiert in der Taskleiste**. Der Schalter ist ab Werk **aus**.

1. Öffne die **App-Administration** und den Reiter **Programm** (nur Administratoren).
2. Schalte in der Karte **Start** den Schalter **Mit Windows starten** ein.

Hat Windows den Eintrag selbst ausgeschaltet (in den Windows-Einstellungen unter **Apps**, **Autostart**), zeigt Klarix den Schalter als aus und den Hinweis „In den Windows-Einstellungen unter Autostart ausgeschaltet.“. Klicke auf **Windows-Einstellungen öffnen** und schalte Klarix dort wieder ein. Klarix darf das nicht für dich tun. Beim Deinstallieren entfernt Klarix den Eintrag.

### Updates im Programm

Das Programm sucht **selbst** nach neuen Versionen, lädt sie im Hintergrund und installiert sie, wenn du es willst. Es gibt nur zwei Kanäle: **Release** und **Nightly**. Der Kanal steht mit dem Setup fest (siehe oben). Eine **ältere** Version installiert Klarix nie, und ein heruntergeladenes Update spielt es nie von selbst ein.

So läuft es ab:

1. **Suchen:** Klarix sucht kurz nach dem Start, sobald das Fenster zu sehen ist. Danach sucht es wie bei Docker und Unraid nach deiner Wahl, bei **Beim Start und alle 12 Stunden** also alle 12 Stunden, solange das Programm läuft. Während ein Update lädt oder installiert wird, sucht Klarix nicht. Auf dem Reiter **Programm**, Karte **Updates**, wählst du unter **Automatische Suche**, wie oft Klarix sucht, und klickst bei Bedarf auf **Jetzt nach Updates suchen** (Abschnitt 14.5).
2. **Laden:** Findet Klarix eine neuere Version, lädt es sie sofort herunter. Du arbeitest weiter. Das Info-Symbol in der Kopfleiste zeigt „Update wird geladen“ mit dem Fortschritt in Prozent.
3. **Prüfen:** Nach dem Laden prüft Klarix die Datei mit einer Prüfsumme (SHA-256). Besteht sie die Prüfung nicht, verwirft Klarix sie.
4. **Bereit:** Das Info-Symbol zeigt „Update bereit“. Klicke auf **Details**. Es öffnet sich das Fenster **Update bereit** ({{fig:desktop-update-ready}}).

![Das Update ist bereit](bilder/desktop-update-ready.png "Das Fenster Update bereit mit der installierten und der neuen Version, den Neuigkeiten und den Knöpfen Später, Beim Beenden installieren und Jetzt neu starten")

Im Fenster wählst du:

- **Jetzt neu starten:** Klarix schließt sich, installiert die neue Version und startet wieder.
- **Beim Beenden installieren:** Klarix merkt sich das Update und installiert es, wenn du Klarix das nächste Mal schließt. Bis dahin läuft alles wie gewohnt. Mit **Vormerkung aufheben** nimmst du es zurück. Schließt du Klarix nicht selbst, sondern fährt Windows herunter oder wird das Programm im Task-Manager beendet, installiert Klarix nichts. Die Vormerkung gilt nur, solange Klarix läuft. Nach einem Neustart findet Klarix das Update wieder.
- **Später:** schließt das Fenster. Nichts ändert sich.

Vor dem Installieren fragt Klarix **dein Passwort** ab ({{fig:desktop-update-password}}), und wenn du die Zwei-Faktor-Anmeldung nutzt, auch den Code (Abschnitt 14.8). Das gilt für **Jetzt neu starten** und für **Beim Beenden installieren**, auch zum Aufheben.

![Passwort vor dem Neustart](bilder/desktop-update-password.png "Das Fenster Zur Sicherheit bestätigen mit dem Passwortfeld und den Knöpfen Abbrechen und Bestätigen")

**Läuft noch etwas?** Ein Neustart bricht laufende Arbeit ab. Hast du in einem Formular noch etwas eingegeben, das nicht gespeichert ist, oder läuft eine Bankabfrage, nennt Klarix das im Fenster **Jetzt neu starten?** ({{fig:desktop-update-running}}). Du hast drei Möglichkeiten: **Beim Beenden installieren**, **Abbrechen** oder **Verwerfen und neu starten**. Eine abgebrochene Bankabfrage holst du danach einfach noch einmal ab (Abschnitt 5.4).

![Der Neustart würde etwas abbrechen](bilder/desktop-update-running.png "Das Fenster Jetzt neu starten mit dem Hinweis auf eine laufende Bankabfrage und den Knöpfen Beim Beenden installieren, Abbrechen und Verwerfen und neu starten")

**Die Sicherung vor dem Update:** Bevor Klarix installiert, legt es eine Sicherung der Datenbank an. Sie liegt im Ordner `backups\manual`, ihr Name enthält `before-update`. Schlägt die Sicherung fehl, installiert Klarix **nichts** und meldet „Vor dem Update konnte keine Datensicherung angelegt werden. Es wurde nichts installiert.“

**Wenn ein Update nicht klappt,** zeigt das Fenster eine Meldung mit einer Fehler-ID ({{fig:desktop-update-failed}}). Die installierte Version läuft unverändert weiter.

![Das Laden des Updates ist fehlgeschlagen](bilder/desktop-update-failed.png "Das Fenster Update-Download fehlgeschlagen mit der Fehlermeldung, den technischen Details und dem Knopf Erneut versuchen")

| Meldung | Das tust du |
|---|---|
| „Das Update … konnte nicht geladen werden“ | Meist fehlt die Internetverbindung. Klicke auf **Erneut versuchen**. Die technischen Details nennen den Grund. |
| „Das geladene Update … besteht die Prüfung nicht“ | Die Datei ist beim Laden beschädigt worden. Klarix verwendet sie nicht. Klicke auf **Erneut versuchen**. |
| „Zum Update … gibt es kein Paket für das Windows-Programm“ | Die Veröffentlichung enthält kein Setup für das Programm. Warte auf die nächste Version. |
| „Das Update … ist nicht neuer als die installierte Version“ | Klarix installiert nie eine ältere Version. Du musst nichts tun. |
| „Vor dem Update konnte keine Datensicherung angelegt werden“ | Prüfe, ob auf dem Laufwerk Platz ist, und versuche es noch einmal. |
| „Das Programm konnte das Update nicht starten“ | Die installierte Version bleibt. Versuche es noch einmal. Hilft das nicht, nenne dem Projekt die Fehler-ID. |

Ist schon ein Update bereit und eine **noch neuere** Version lässt sich nicht laden, bleibt das bereite Update erhalten. Das Fenster sagt dann, dass die neuere Version nicht geladen werden konnte.

Ein Programm, das **nicht mit dem Setup installiert** wurde (zum Beispiel ein von Hand entpackter Ordner), kann sich nicht selbst aktualisieren. Klarix sagt das auf der Karte **Updates**.

### Der Reiter Programm

Im Windows-Programm hat die App-Administration den Reiter **Programm** statt **Server** ({{fig:desktop-program}}). Er ist nur für Administratoren. Die Reiter **Module und Ankündigung**, **Sicherheit**, **System**, **Benutzer** und **Aktivitätslog** sind wie bei Docker und Unraid.

![Der Reiter Programm](bilder/desktop-program.png "Die Karten Updates, Start und Daten auf dem Reiter Programm, nummeriert von 1 bis 3")

Der Reiter hat diese Karten:

1. **Updates:** Automatische Suche, Kanal, installierte Version und die Knöpfe **Jetzt nach Updates suchen** und **Was ist neu**. Der Kanal ist durch die Installation festgelegt.
2. **Start:** der Schalter **Mit Windows starten** (siehe oben).
3. **Daten:** der **Datenordner** und der **Protokollordner** mit dem Knopf **Kopieren** und die Knöpfe **Datenordner öffnen** und **Protokolle öffnen**. Darunter steht, dass der Ordner beim Deinstallieren erhalten bleibt.

Darunter folgen die Karten **Datenbank** und **Systemressourcen** wie auf dem Reiter **Server** bei Docker (Abschnitt 14.7).

### Fehlermeldungen des Programms

Kann Klarix nicht starten oder fällt etwas aus, zeigt es ein eigenes Fenster mit einem **Code** und einer Erklärung. Mit **Kopieren** übernimmst du die ganze Meldung. Die Technischen Details klappst du auf. Je nach Fehler hat das Fenster einen Knopf wie **Download-Seite öffnen**, **Datenordner öffnen** oder **Protokolle öffnen**.

| Code | Das bedeutet es | Das tust du |
|---|---|---|
| `KLX-DESK-WV-01` | Die Windows-Komponente WebView2 Runtime fehlt oder ist beschädigt. | Installiere sie über **Download-Seite öffnen** und starte Klarix neu. |
| `KLX-DESK-START-01` | Der Hintergrunddienst von Klarix ist nicht hochgekommen (Datenbank, Port oder Schlüssel). | Öffne mit **Protokolle öffnen** die neueste Protokolldatei. Dort steht die Ursache. |
| `KLX-DESK-START-02` | Der Hintergrunddienst läuft, aber die Oberfläche wurde nicht geladen oder hat sich nicht gemeldet. | Starte Klarix neu. Hilft das nicht, nenne dem Projekt den Code und die technischen Details. |
| `KLX-DESK-DATA-01` | Der Datenordner lässt sich nicht beschreiben (Rechte, voller Datenträger oder von einem anderen Programm gesperrt). | Prüfe den Ordner über **Datenordner öffnen** und den freien Platz. Starte Klarix neu. |
| `KLX-DESK-DATA-03` | „Klarix kann diesen Datenordner nicht verwenden“: Der in `KLARIX_DESKTOP_DATA_DIR` genannte Ordner gehört Klarix nicht allein. Klarix wurde nicht gestartet und hat nichts verändert. | Lege einen eigenen, leeren Ordner an und ziehe deine Daten dorthin um (Abschnitt 16.4, „Ein eigener Datenordner an anderer Stelle“). Die Schritte stehen auch im Fenster. |
| `KLX-DESK-DATA-02` | Die Schlüsseldatei `klarix-secrets.dat` ist beschädigt oder gehört zu einem anderen Windows-Konto. Klarix überschreibt sie nicht, damit die gespeicherten Bank-PINs nicht verloren gehen. | Melde dich mit dem ursprünglichen Windows-Konto an. Gibt es das nicht mehr: Sichere die Datei, lösche sie und gib die Bank-PINs neu ein. |
| `KLX-DESK-RUN-01` | Der Hintergrunddienst von Klarix wurde unerwartet beendet (Titel „Der Hintergrunddienst von Klarix wurde unerwartet beendet“). | Starte Klarix neu. Die Ursache steht im Protokoll. |
| `KLX-DESK-RUN-02` | Der Browser-Teil des Fensters (WebView2) ist ausgefallen. | Starte Klarix neu. |
| `KLX-DESK-UPD-01` | Das vorbereitete Update konnte nicht gestartet werden. | Die installierte Version bleibt und läuft weiter. Versuche das Update später noch einmal. |
| `KLX-DESK-UI-01` | Im Fenster ist ein unerwarteter Fehler aufgetreten. | Kopiere die Meldung, bevor du weiterarbeitest. Nenne sie dem Projekt. |

Antwortet Klarix im Fenster nicht mehr, zeigt es die Seite „Klarix not responding“ und prüft von selbst weiter. Starte Klarix neu, wenn die Seite nicht verschwindet.

### Deinstallieren

1. Beende Klarix.
2. Öffne **Einstellungen**, **Apps**, **Installierte Apps**.
3. Wähle bei **Klarix** die drei Punkte und **Deinstallieren**.

Windows entfernt das Programm, die Verknüpfungen und den Autostart-Eintrag. Deine **Daten bleiben erhalten**: Der Ordner `%LOCALAPPDATA%\SushiFlux\Klarix` wird nicht angetastet. Installierst du Klarix später wieder, arbeitest du mit denselben Daten weiter, solange du dasselbe Windows-Konto benutzt.

Willst du **alles löschen**, auch Konten, Buchungen und Schlüssel, lösche nach dem Deinstallieren den Ordner `%LOCALAPPDATA%\SushiFlux\Klarix` selbst. Das lässt sich nicht rückgängig machen.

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

Du setzt sie als Umgebungsvariablen des Containers (bei Docker Compose in `compose.yaml` beim Dienst `klarix` unter `environment:`, Abschnitt 16.2).

| Einstellung | Bedeutung |
|---|---|
| `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | Nur für den einmaligen Umzug aus einer Version mit PostgreSQL (Abschnitt 16.10). Für eine neue Installation leer lassen. Nach dem Umzug entfernst du sie. Statt `DB_PASSWORD` geht auch `DB_PASSWORD_FILE`, der Pfad zu einer Datei mit dem Passwort. |
| `DB_PROVIDER` | Wird nicht mehr gebraucht. Entferne die Einstellung. `sqlite` ist erlaubt, `postgres` und `postgresql` ignoriert Klarix mit einem Hinweis im Log. Jeder andere Wert, auch `mssql` und `sqlserver`, stoppt den Start. |
| `BACKUP_PATH` | Ordner für die automatischen Sicherungen. Standard ist der Ordner `backups` im Datenordner. Im Docker-Image setzt Klarix die Einstellung selbst, wenn ein Ordner nach `/backups` eingebunden ist. So macht es das Feld **Backups** der Unraid-Vorlage (Abschnitt 17.1). |
| `BACKUP_INTERVAL_HOURS`, `BACKUP_KEEP_RECENT`, `BACKUP_KEEP_DAILY_DAYS` | Abstand der automatischen Sicherungen in Stunden (Standard 6), Zahl der neuesten Sicherungen (20) und Tage, für die die erste Sicherung eines Tages bleibt (60). Erlaubt sind ganze Zahlen ab 1. Bei einem ungültigen Wert schreibt Klarix eine Warnung ins Log und nimmt den Standard. Bei Docker Compose setzt du sie in `.env` mit dem Vorsatz `KLARIX_` (Abschnitt 16.2). |
| `KLARIX_POSTGRES_REIMPORT` | Nur nach einem Umzug aus PostgreSQL: Ein neuer Wert, am besten das heutige Datum, übernimmt die Daten noch einmal aus PostgreSQL (Abschnitt 16.10). |
| `KLARIX_NEW_DATABASE` | `1` erlaubt einmalig den Start mit einer leeren Datenbank in einem Datenordner, in dem schon eine frühere Installation lag. Entferne die Einstellung nach dem Start wieder (Abschnitt 16.10). |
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
| Docker Compose **ohne Updater** | `docker compose pull && docker compose up -d`. Klarix sichert die Datenbank vor einer Aktualisierung selbst (Kapitel {{chapter:backup}}). Eine eigene Sicherung vorher legst du mit **Jetzt sichern** an. |
| Unraid | Im Docker-Reiter **Check for Updates**, dann **Update**. |
| Windows-Programm | Das Programm lädt Updates selbst. Du installierst sie mit einem Klick (Abschnitt 16.4). |

Nach jedem Update:

1. Öffne Klarix. Es sichert die Datenbank und legt neue Datenbank-Tabellen von selbst an. Beim ersten Start nach einem Update schlüsselt Klarix gespeicherte Bankzugangsdaten auf das aktuelle, stärkere Verfahren um.
2. Als Administrator siehst du unter **Was ist neu** den Block **Für Admins**. Lies ihn, wenn eine Einstellung nötig ist.

Bei Unraid hat sich nichts geändert: Klarix zeigt dir dort die Schritte, installiert aber nichts selbst.

Kommst du von einer Version, die PostgreSQL benutzte, folge dem Abschnitt 16.10. Das erste Update auf diese Version zieht deine Daten in die Datei `klarix.db` um.

## 16.8 Updates per Klick einrichten (Docker Compose) {#updater}

Mit dem **Updater** installierst du neue Versionen mit einem Klick in Klarix. Er ist ein eigener Container neben Klarix und **optional**. Ohne ihn bleibt alles beim Alten: Klarix zeigt, dass eine neue Version da ist, und die Befehle zum Aktualisieren.

> [!WARNUNG] **Was du dem Updater erlaubst.** Der Updater steuert Docker auf deinem Rechner. Dafür bekommt er den **Docker-Socket**, die Schnittstelle, über die Programme Docker Befehle geben. Wer darüber Container anlegen kann, hat auf dem Rechner Root-Rechte, also alle Rechte. Schalte den Updater deshalb nur auf einem Rechner ein, bei dem du das in Kauf nimmst. Updates von Hand bleiben immer möglich.

Das tut der Updater, und das tut er nie:

- Er hat **keinen Port** und ist aus dem Netz nicht erreichbar. Er nimmt eine einzige Eingabe an: eine Datei, die Klarix im gemeinsamen Ordner `/update` ablegt. Darin steht eine Versionsnummer.
- Er glaubt dieser Datei nicht blind. Er sucht die Version selbst in der offiziellen Liste der Veröffentlichungen. Er installiert nur eine **neuere** Version deines Kanals, **nie eine ältere**.
- Klarix selbst bekommt **keine** Docker-Rechte. Ein Benutzer kann dem Updater keine Befehle geben, sondern nur dieses eine Update anstoßen.
- Der Updater läuft nicht als root, mit schreibgeschütztem Dateisystem und nur vier Rechten (CHOWN, SETUID, SETGID und KILL). Das Recht KILL braucht nur der kleine Startprozess des Containers, damit der Updater beim Anhalten des Containers geordnet beendet wird. Das Programm des Updaters selbst läuft ohne besondere Rechte.
- Nur ein Administrator kann ein Update anstoßen, und er muss sein Passwort bestätigen (Abschnitt 14.5).
- Für die Datenbankdatei startet er kurz einen **Hilfscontainer** aus seinem eigenen Image. Der hat kein Netz, ein schreibgeschütztes Dateisystem und keine besonderen Rechte. Er sichert, prüft und stellt die Datei wieder her, mehr nicht.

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
- **Platz:** Die Sicherung vor dem Update braucht im Sicherungsordner das Doppelte der Datenbankgröße (Datenbank samt Schreibprotokoll). Im Datenordner von Klarix braucht der Updater Platz für eine Kopie der Datenbank plus 10 MB, denn beim Zurücksetzen entsteht dort eine Kopie. Reicht der Platz nicht, bricht der Updater ab, ohne etwas zu ändern.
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

1. Sichere vorher die PostgreSQL-Datenbank (zum Beispiel mit `pg_dump`) und den Datenordner (Kapitel {{chapter:backup}}).
2. **Ändere den Datenordner nicht.** Behalte den bisherigen Ordner oder das bisherige Volume, auch wenn es noch `fluxo` im Namen trägt. Lege **keinen** neuen, leeren Ordner an: Klarix würde dort neue Schlüssel erzeugen, und die gespeicherten Bankzugangsdaten wären nicht mehr lesbar.
3. Die Schlüsseldatei im Datenordner heißt bei älteren Installationen `fluxo_secrets.env`. Klarix benutzt sie weiter, benennt sie nie um und legt daneben keine zweite an. Neue Installationen nutzen `klarix_secrets.env`.
4. Tausche nur das **Image**: statt des bisherigen Fluxo-Images `ghcr.io/sushiflux/klarix` (Abschnitt 16.2).
   - **Docker:** Ändere `image:` und starte mit `docker compose pull && docker compose up -d`. Das Volume und die `DB_*`-Werte bleiben. Klarix kopiert beim ersten Start die Daten aus PostgreSQL in die Datei `klarix.db` (Abschnitt 16.10).
   - **Unraid:** Öffne den **bestehenden** Container zum Bearbeiten und ändere nur das Feld **Repository**. Lass den Pfad bei **App Data** unverändert. Installiere Klarix nicht neu aus der Vorlage, sonst entsteht ein leerer Datenordner.
   - **Windows:** Den früheren Installer für Windows Server gibt es nicht mehr. Das Windows-Programm (Abschnitt 16.4) übernimmt keine Daten einer früheren Installation.
5. Setze `DB_NAME` ausdrücklich auf den Namen deiner bestehenden Datenbank. Ist `DB_NAME` nicht gesetzt oder leer, nimmt Klarix weiter den Namen `fluxo`.
6. Hast du eigene Einstellungen für die Protokollstufe, benenne sie um: aus `Logging__LogLevel__Fluxo.Api.…` wird `Logging__LogLevel__Klarix.Api.…`. Die alten Namen wirken nicht mehr.
7. Protokollzeilen beginnen jetzt mit `[Klarix]` statt `[Fluxo]`. Suchst du im Protokoll danach, passe die Suche an.
8. Die Variablen `FLUXO_CHANNEL` und `FLUXO_HEALTH_PORT` heißen jetzt `KLARIX_CHANNEL` und `KLARIX_HEALTH_PORT`. Die alten Namen liest Klarix noch für eine Version. Danach brauchst du die neuen.

> [!HINWEIS] Beim ersten Start nach dem Umstieg schlüsselt Klarix gespeicherte Bankzugangsdaten auf das aktuelle Verfahren um, wenn deine Version noch das alte benutzt (Abschnitt 16.7). Ein Zurück auf die alte Version geht danach nur mit der Sicherung von vorher.

## 16.10 Umzug von PostgreSQL {#from-postgres}

Frühere Versionen von Klarix speicherten ihre Daten in einer **PostgreSQL**-Datenbank. Das ist ein Datenbankprogramm, das als eigener Dienst läuft. Diese Version braucht es nicht mehr. Hast du eine solche Installation, **kopiert Klarix deine Daten beim ersten Start der neuen Version selbst** in die Datei `klarix.db`. Du musst nichts exportieren und nichts von Hand kopieren. Wer Klarix neu installiert, überspringt diesen Abschnitt.

### Was Klarix dabei tut

- Klarix **liest** die PostgreSQL-Datenbank und kopiert alle Tabellen in eine vorläufige Datei. Die PostgreSQL-Datenbank wird **nie geleert und nie gelöscht**.
- Eine Ausnahme gibt es: Ist die PostgreSQL-Datenbank noch auf einem älteren Stand, bringt Klarix zuerst ihre Tabellenstruktur auf den letzten Stand. Das ist dasselbe, was ein Start der alten Version getan hätte. Deine Daten ändert es nicht.
- Dann **prüft** Klarix die Kopie. Für jede Tabelle vergleicht es die Zahl der Zeilen und eine Prüfsumme, also einen Fingerabdruck, der aus dem Inhalt berechnet wird, auf beiden Seiten. Dazu läuft die Integritätsprüfung von SQLite.
- **Erst wenn alles stimmt**, wird die vorläufige Datei zu `klarix.db`. Stimmt etwas nicht, bricht Klarix ab. Es entsteht dann keine `klarix.db`, und der nächste Start versucht es erneut.
- Die Schlüssel im Datenordner bleiben, wo sie sind. Gespeicherte Bankzugangsdaten und Zwei-Faktor-Einträge funktionieren danach weiter.
- Der erste Start dauert wegen der Kopie länger als sonst. Docker kann den Container in dieser Zeit als „unhealthy“ markieren. Es bricht den Start aber nicht ab.

Das Ergebnis siehst du an drei Stellen:

- Im Log steht eine Zeile wie „Übernahme abgeschlossen und geprüft: 19 Tabellen, 1.234 Zeilen, Dauer … s, Gesamt-Prüfsumme …“.
- In der App-Administration zeigt der Reiter **Server** auf der Karte **Datenbank**: „Aus PostgreSQL übernommen am …: 19 Tabellen, … Zeilen, geprüft.“
- Im Aktivitätslog steht der Eintrag **Datenbank übernommen**.

### Docker Compose mit der mitgelieferten PostgreSQL

Halte diese Reihenfolge ein. Sie sorgt dafür, dass Klarix die Daten findet.

1. Aktualisiere Klarix **wie gewohnt, noch mit deiner bisherigen Compose-Datei**. Das geht per Klick (Abschnitt 14.5) oder mit `docker compose pull` und danach `docker compose up -d`.
2. Warte, bis Klarix wieder erreichbar ist. Beim ersten Start kopiert es die Daten. Prüfe mit `docker compose logs klarix`, dass die Zeile „Übernahme abgeschlossen und geprüft“ erscheint.
3. Öffne Klarix und prüfe deine Daten. Der Reiter **Server** der App-Administration zeigt „Aus PostgreSQL übernommen am …“.
4. Lade von der Release-Seite die neue Datei `klarix-compose.yaml` und speichere sie als `compose.yaml`. Sie ersetzt die alte Datei. Deine `.env` bleibt. `POSTGRES_PASSWORD` darf darin stehen bleiben, Klarix braucht es nicht mehr.
5. Führe `docker compose up -d --remove-orphans` aus. Das entfernt die Container `postgres` und `postgres-backup`. Das Volume mit den alten PostgreSQL-Daten (`klarix_postgres_data`) und der Ordner `backups` bleiben.
6. Meldet Klarix später, der Updater sei veraltet, führe `docker compose pull updater` und `docker compose up -d updater` aus. Nach einem erfolgreichen Update ersetzt sich der Updater sonst selbst (Abschnitt 16.8). Der neue Updater räumt auch alte Sicherungsdateien seiner Namensform `klarix-….dump` auf.
7. Das Volume `klarix_postgres_data` darfst du behalten. Willst du es nicht mehr, lösche es erst, wenn alles stimmt: `docker volume rm klarix_postgres_data`.

> [!WARNUNG] Tausche die Compose-Datei (Schritt 4) **nicht vor** dem Update (Schritt 1). Die neue Datei kennt PostgreSQL nicht. Klarix fände dann seine Daten nicht und startete nicht mit einer leeren Datenbank, sondern bricht mit der Meldung „In … liegt eine bestehende Klarix-Installation“ ab (siehe unten). Benutze dann wieder die alte Compose-Datei. Führe außerdem nie `docker compose down -v` aus: Das löscht auch das Volume `klarix_data`.

### Unraid und Docker mit einem eigenen PostgreSQL-Server

Klarix kann die Daten auch aus einem PostgreSQL-Server holen, der nicht zu Klarix gehört. Dafür braucht es die bisherigen Angaben: `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER` und `DB_PASSWORD`. Bei Unraid heißen die Felder **Old PostgreSQL: …** (erweiterte Einstellungen). Statt `DB_PASSWORD` geht auch `DB_PASSWORD_FILE`, der Pfad zu einer Datei mit dem Passwort.

1. Lass im bestehenden Container **alle bisherigen Datenbank-Angaben stehen**. Ändere den Pfad bei **App Data** nicht.
2. Aktualisiere den Container wie immer (bei Unraid: Docker-Reiter, **Check for Updates**, **Update**).
3. Prüfe im Log (bei Unraid: Docker-Reiter, Symbol von Klarix, **Logs**), dass „Übernahme abgeschlossen und geprüft“ erscheint. Prüfe deine Daten in Klarix.
4. Bei jedem weiteren Start vergleicht Klarix, solange `DB_HOST` gesetzt ist, die PostgreSQL-Datenbank mit dem Stand der Übernahme. Unverändert meldet es: „PostgreSQL … ist seit der Übernahme am … unverändert. Die DB_*-Angaben werden nicht mehr gebraucht.“
5. Bist du zufrieden, **entferne** die Datenbank-Angaben aus dem Container. Bei Unraid: **Edit**, die Variablen entfernen, **Apply**. Dein PostgreSQL-Server und seine Daten bleiben unberührt. Klarix ändert sie nie. Was damit geschieht, entscheidest du.
6. Entferne die Angaben **nicht vor** der Übernahme. Ohne sie und ohne `klarix.db` startet Klarix nicht.

Der Pfad bei **App Data** bleibt, wie er ist. `klarix.db` entsteht in diesem Ordner.

### Vorher ausprobieren (Probelauf)

Du kannst den Umzug vorher durchspielen. Der **Probelauf** kopiert und prüft alles wie der echte Umzug, schreibt aber nur eine Probedatei `klarix-probe-<Datum>-<Uhrzeit>.db` in den Datenordner. Er ändert weder PostgreSQL noch `klarix.db`. Das Ergebnis ist eine Zeile im Terminal: „Probelauf abgeschlossen und geprüft: … Tabellen, … Zeilen, … Probedatei …“.

Bei **Docker Compose** gehst du so vor, im Ordner mit der bisherigen Compose-Datei. Der Probelauf braucht die neue Version, aber die bisherige darf noch laufen:

1. Lade die neue Version, ohne sie zu starten: `docker compose pull klarix`.
2. Starte den Probelauf: `docker compose run --rm klarix import --probe`.
3. Zeige den Ausgangscode an: `echo $?`.

Bei **Unraid** brauchst du den Probelauf normalerweise nicht: Klarix prüft die Kopie ohnehin, bevor es sie veröffentlicht, und lässt PostgreSQL unverändert.

Das bedeuten die **Ausgangscodes** (Zahlen, die ein Programm am Ende zurückgibt):

| Code | Bedeutung |
|---|---|
| 0 | Der Probelauf ist fertig und geprüft. Oder: In der PostgreSQL-Datenbank liegen keine Klarix-Daten, es gibt nichts zu prüfen. |
| 1 | Der Probelauf ist fehlgeschlagen. Die Ursache steht in der Zeile davor. Häufig fehlt `DB_HOST`, oder PostgreSQL ist nicht erreichbar (Tabelle unten). |
| 2 | Kein Fehler: Die PostgreSQL-Datenbank ist noch auf einem älteren Stand. Der Probelauf ändert PostgreSQL nie und endet deshalb. Der echte Umzug bringt sie zuerst auf den letzten Stand. |

Die Probedatei enthält eine Kopie deiner Daten. Schütze sie wie die Datenbank. Sie wird nicht benutzt. Du kannst sie löschen, bei Docker Compose zum Beispiel mit `docker run --rm -v klarix_data:/data alpine sh -c "rm /data/klarix-probe-*.db"`.

### Den Umzug von Hand starten

Normalerweise kopiert Klarix die Daten beim Start von selbst. Du kannst den Umzug auch ohne Start der App auslösen, mit dem Befehl `import`. Bei Docker Compose ist das `docker compose run --rm klarix import`, nachdem Klarix angehalten ist (`docker compose stop klarix`). Der Befehl hat diese Ausgangscodes:

| Code | Bedeutung |
|---|---|
| 0 | Die Daten sind übernommen und geprüft. Oder: Es gab nichts zu übernehmen, weil keine Klarix-Daten in PostgreSQL liegen. |
| 1 | Der Umzug ist fehlgeschlagen oder wurde verweigert, zum Beispiel weil `DB_HOST` fehlt oder Klarix noch läuft. Die Ursache steht in der Zeile davor, sie beginnt mit „Abgebrochen:“. Es entsteht keine `klarix.db`. |
| 3 | Es gibt schon eine `klarix.db` in diesem Datenordner. Der Befehl hat nichts getan. |

### Wenn etwas nicht klappt

Klarix bricht den Start mit **einer** Zeile ab, die mit „Start abgebrochen:“ beginnt. Du findest sie im Log. Bei Docker startet der Container danach mit wachsender Pause neu. Jedes Mal steht dieselbe Zeile im Log. Bei einem Umzug bleibt die PostgreSQL-Datenbank dabei unverändert.

| Die Zeile beginnt mit | Das bedeutet | Das tust du |
|---|---|---|
| „Die Übernahme aus PostgreSQL (…) ist fehlgeschlagen: …“ | Der Umzug ist gescheitert. Es wurde keine `klarix.db` angelegt. Nach dem Doppelpunkt steht die Ursache (siehe nächste Tabelle). Am Ende steht eine Fehler-ID. | Behebe die Ursache und starte neu. Klarix versucht den Umzug bei jedem Start erneut. |
| „In … liegt eine bestehende Klarix-Installation …, aber noch keine klarix.db, und DB_HOST ist nicht gesetzt“ | Klarix schützt dich vor einem leeren Neustart. Im Datenordner liegen Schlüssel einer früheren Installation, aber keine Datenbankdatei. Meist sind die Datenbank-Angaben zu früh entfernt oder die neue Compose-Datei zu früh eingesetzt worden. | Trage die bisherigen Angaben (`DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`) wieder ein oder benutze wieder die alte Compose-Datei. Starte neu. Willst du **bewusst** mit einer leeren Datenbank neu anfangen, setze einmal `KLARIX_NEW_DATABASE=1` und entferne es nach dem Start wieder. |
| „Die PostgreSQL-Datenbank … wurde nach der Übernahme am … noch geändert“ | Nach dem Umzug hat eine ältere Klarix-Version, zum Beispiel nach einem zurückgesetzten Update, in PostgreSQL weitergearbeitet. Klarix entscheidet nicht selbst, welche Daten gelten. | Siehe „Den Umzug wiederholen“ unten. Die Daten aus der Datei behalten: `DB_*` entfernen. Die Daten aus PostgreSQL neu übernehmen: `KLARIX_POSTGRES_REIMPORT` setzen. |
| „Die Datenbankdatei … fehlt, obwohl in diesem Datenordner schon eine Klarix-Datenbank war“ | Die Datei `klarix.db` ist verschwunden, die Markierung `klarix-database.json` im Datenordner kennt sie aber. Klarix fängt nicht stillschweigend neu an. | Spiele eine Sicherung zurück (Abschnitt 17.2). Für einen bewussten Neuanfang lösche die Datei `klarix-database.json` im Datenordner. |
| „Die Datenbank … stammt von einer neueren Klarix-Version (Migration … ist hier unbekannt)“ | Du hast eine ältere Version auf eine Datenbank der neueren gestartet. Klarix wechselt nie auf eine ältere Version. | Starte wieder die neuere Version. Oder spiele eine Sicherung zurück, die diese Version angelegt hat (Abschnitt 17.2). |
| „Die Datenbank … enthält Datenbank-Objekte, die Klarix nie anlegt (Trigger …, Sicht …)“ | Die Datei `klarix.db` enthält einen Trigger oder eine Sicht. Klarix legt nie welche an. Sie können in der App Befehle ausführen. Das kommt vor, wenn eine nicht von Klarix stammende Datei von Hand als `klarix.db` kopiert wurde. Die Datenbank wurde nicht verändert. | Beende Klarix und spiele eine saubere Sicherung mit dem Befehl `restore` ein (Abschnitt 17.2). Kopiere Sicherungen nicht von Hand. |
| „Ein anderer Klarix-Prozess nutzt den Datenordner … bereits (Sperrdatei klarix.lock)“ | Eine zweite Klarix-Instanz oder ein Befehl wie `restore` oder `import` nutzt denselben Datenordner. Je Datenordner ist nur eine erlaubt. | Beende die andere Instanz oder warte, bis der Befehl fertig ist. |
| „Die Sicherung vor der Datenbank-Aktualisierung (… Migrationen) ist fehlgeschlagen: …“ | Klarix aktualisiert die Datenbank nie ohne geprüfte Sicherung. Die Datenbank wurde nicht verändert. Meist fehlt Platz. | Schaffe Platz im Datenordner (oder im Sicherungsordner) und starte neu. |
| „Die Datenbank … konnte nicht geöffnet oder eingerichtet werden: … Fehler-ID …“ | Die Datei lässt sich nicht öffnen oder einrichten. | Prüfe, ob der Datenordner für `PUID` und `PGID` beschreibbar ist und das Laufwerk nicht voll oder beschädigt ist. Die Einzelheiten stehen mit der Fehler-ID im Log. |
| „SQL Server wird nicht mehr unterstützt“ oder „DB_PROVIDER=… ist kein gültiger Wert“ | Die Einstellung `DB_PROVIDER` hat einen Wert, den es nicht mehr gibt. | Entferne `DB_PROVIDER`. |

Das steht nach dem Doppelpunkt, wenn der Umzug scheitert:

| Ursache | Das tust du |
|---|---|
| PostgreSQL ist nicht erreichbar (…) | Läuft der PostgreSQL-Server? Stimmen `DB_HOST` und `DB_PORT`, und erreicht der Klarix-Container den Server? Bei Docker Compose heißt der Host der mitgelieferten Datenbank `postgres`. |
| Anmeldung als … abgelehnt; DB_USER und DB_PASSWORD prüfen | Benutzer oder Passwort stimmen nicht. |
| die Datenbank … gibt es auf diesem Server nicht; DB_NAME prüfen | Der Name stimmt nicht. Klarix legt nie selbst eine PostgreSQL-Datenbank an. Ist `DB_NAME` leer, nimmt Klarix den Namen `fluxo`, den Namen der älteren Versionen. |
| die PostgreSQL-Datenbank stammt von einer neueren Klarix-Version | Die Datenbank wurde zuletzt von einer neueren Version benutzt. Nimm diese oder eine neuere. |
| die Tabelle … fehlt in PostgreSQL / die Spalte … gibt es nur in … / die Spalte … hat in PostgreSQL den Typ … | Die Datenbank sieht nicht aus wie eine Klarix-Datenbank, zum Beispiel weil `DB_NAME` auf eine falsche Datenbank zeigt oder Tabellen von Hand verändert wurden. Prüfe `DB_NAME`. Stimmt er, melde den Fehler mit der Fehler-ID im Projekt auf GitHub. |
| Tabelle …: n Zeilen in PostgreSQL, m in der neuen Datei / Tabelle …: der Inhalt weicht ab | Die Prüfung der Kopie hat einen Unterschied gefunden. Das sollte nie vorkommen. Es wurde nichts übernommen. Starte neu. Kommt es wieder vor, melde den Fehler mit der Fehler-ID im Projekt auf GitHub. |
| die neue Datei hat die Prüfung nicht bestanden / Fremdschlüssel verletzt in … | Die Kopie war in sich nicht stimmig. Prüfe, ob das Laufwerk des Datenordners in Ordnung ist. Kommt es wieder vor, melde den Fehler mit der Fehler-ID. |
| zu wenig Platz im Datenordner: … MB nötig, … MB frei | Schaffe Platz im Datenordner. Klarix rechnet mit dem Eineinhalbfachen der PostgreSQL-Datenbank plus 50 MB. |
| PostgreSQL meldet: … | PostgreSQL hat einen Fehler gemeldet, den Klarix hier wiedergibt. Prüfe die Rechte des Benutzers auf die Datenbank. |

Steht nach dem Doppelpunkt „…, bis auf n ausgeführte Migration(en)“, hat Klarix die Tabellenstruktur von PostgreSQL auf den letzten Stand gebracht. Deine Daten sind unverändert.

Das sind **Warnungen**, bei denen Klarix trotzdem startet:

- „DB_HOST ist gesetzt, wird aber ignoriert: die Daten liegen bereits in …“: Die Daten liegen schon in `klarix.db`. Entferne die Datenbank-Angaben.
- „PostgreSQL … ist nicht erreichbar; der Vergleich mit dem Stand der Übernahme entfällt bei diesem Start“: Klarix läuft mit `klarix.db` weiter. Gibt es den PostgreSQL-Server nicht mehr, entferne die Datenbank-Angaben.
- „Der Datenordner … liegt auf einem Netz- oder FUSE-Dateisystem“: Siehe Abschnitt 19.5.

### Nach dem Umzug aufräumen

- Entferne die Datenbank-Angaben (`DB_*`), sobald alles stimmt. Bei Docker Compose sind sie in der neuen Compose-Datei nicht mehr enthalten. Solange sie gesetzt sind, vergleicht Klarix bei jedem Start die PostgreSQL-Datenbank mit dem Stand des Umzugs. Die Karte **Datenbank** erinnert dich daran, sobald PostgreSQL unverändert ist: „Die PostgreSQL-Angaben (DB_HOST und die übrigen DB_*-Werte) werden nicht mehr gebraucht. Entferne sie, wenn alles stimmt; die PostgreSQL-Datenbank selbst bleibt unverändert.“
- Was mit der PostgreSQL-Datenbank geschieht, entscheidest du. Klarix löscht sie nie. Mein Rat, ohne Pflicht: Behalte sie einige Wochen als zusätzliche Sicherung.
- Lösche eine Probedatei `klarix-probe-….db`, wenn du eine angelegt hast.

### Den Umzug wiederholen

Du kannst die Daten nach dem Umzug noch einmal aus PostgreSQL übernehmen, zum Beispiel wenn du nach einem zurückgesetzten Update in PostgreSQL weitergearbeitet hast. Die bisherige Datei geht dabei nicht verloren.

1. Lass `DB_HOST` und die übrigen Datenbank-Angaben gesetzt.
2. Setze die Einstellung `KLARIX_POSTGRES_REIMPORT` auf einen neuen Wert, am besten auf das heutige Datum, zum Beispiel `2026-12-05`.
3. Starte Klarix neu. Es übernimmt die Daten noch einmal. Die bisherige `klarix.db` bleibt als `klarix.db.replaced-<Zeit>` im Datenordner erhalten.
4. Der Umzug läuft nur, wenn sich der Wert vom zuletzt benutzten unterscheidet. Bleibt die Einstellung unverändert stehen, passiert beim nächsten Start nichts. Scheitert die Wiederholung, bleibt die bisherige `klarix.db` in Gebrauch.

Hat die neue Version nach dem Umzug nie fertig gestartet, übernimmt Klarix die Daten bei einer Änderung in PostgreSQL von selbst neu. Auch dann bleibt die bisherige Datei erhalten.

Von Hand geht es auch: Halte Klarix an, **verschiebe** `klarix.db`, `klarix.db-wal`, `klarix.db-shm` und `klarix-database.json` aus dem Datenordner an einen anderen Ort (lösche sie nicht) und starte Klarix mit gesetzten Datenbank-Angaben.

# 17 Datensicherung und Wiederherstellung {#backup}

Klarix speichert alles im **Datenordner**. Dort liegt:

| Was | Wozu |
|---|---|
| Die Datenbank `klarix.db` (solange Klarix läuft, mit den Hilfsdateien `klarix.db-wal` und `klarix.db-shm`) | Konten, Buchungen, Budgets, Benutzer, Einstellungen |
| Die Schlüssel: die Datei `klarix_secrets.env` (bei Installationen aus der Fluxo-Zeit `fluxo_secrets.env`) und der Ordner `keys` | Signatur der Anmeldung und Verschlüsselung der Bankzugangsdaten |
| Der Ordner `backups` | die automatischen Sicherungen der Datenbank |

Wo der Datenordner liegt: bei Docker Compose im Volume `klarix_data` (im Container `/data`), bei Unraid im Feld **App Data** (Standard `/mnt/cache/appdata/klarix`, bei älteren Installationen oft `/mnt/user/appdata/klarix` oder `…/fluxo`), beim Windows-Programm in `%LOCALAPPDATA%\SushiFlux\Klarix` (Abschnitt 16.4).

> [!WARNUNG] Ohne den Verschlüsselungsschlüssel im Datenordner kann Klarix die gespeicherten Bankzugangsdaten nicht mehr lesen. Die Bankverbindungen müsstest du dann neu anlegen. Eine Sicherung der Datenbank allein reicht deshalb nicht. Sichere die Schlüssel mit.

> [!HINWEIS] Kopiere `klarix.db` nie einfach, während Klarix läuft. Ein Teil der neuesten Änderungen steht dann noch in der Hilfsdatei `klarix.db-wal`, und die Kopie wäre unvollständig. Nimm die fertigen Sicherungen aus dem Ordner `backups`, oder halte Klarix vorher an.

## 17.1 Sichern

### Automatisch: Klarix sichert selbst

Klarix sichert seine Datenbank von selbst. Dafür brauchst du nichts einzurichten und keinen zusätzlichen Dienst:

- **Wann:** zwei Minuten nach jedem Start, danach alle 6 Stunden (`KLARIX_BACKUP_INTERVAL_HOURS` bei Docker Compose, sonst `BACKUP_INTERVAL_HOURS`). Außerdem **vor jeder Aktualisierung der Datenbank**, wenn eine neue Version Änderungen an der Datenbank braucht. Ohne diese Sicherung aktualisiert Klarix die Datenbank nicht.
- **Wie:** Klarix nutzt die Sicherungsfunktion von SQLite. Sie liefert einen stimmigen Stand, auch wenn gerade jemand schreibt. Klarix kopiert nie die laufende Datei.
- **Geprüft:** Jede Kopie wird danach geprüft (Integrität, Verknüpfungen zwischen den Tabellen, lesbarer Migrationsverlauf) und bekommt eine Prüfsummen-Datei `.sha256` daneben. Eine Kopie, die die Prüfung nicht besteht, wirft Klarix weg.
- **Nur bei Änderungen:** Eine automatische Sicherung bleibt nur, wenn sich die Daten seit der letzten behaltenen geändert haben. So verdrängt eine leere Datenbank nach einem Datenverlust nie die letzten guten Sicherungen.

Die Dateien heißen `klarix-<Jahr><Monat><Tag>-<Uhrzeit>.db`, zum Beispiel `klarix-20261205-100512.db`. Die Zeit ist UTC. Sie liegen in diesen Ordnern:

| Ordner in `backups` | Wann | Wie lange |
|---|---|---|
| `auto/recent` | die regelmäßigen Sicherungen | die neuesten 20 (`BACKUP_KEEP_RECENT`) |
| `auto/daily` | die erste behaltene Sicherung jedes Tages | 60 Tage (`BACKUP_KEEP_DAILY_DAYS`) |
| `before-migration` | vor einer Aktualisierung der Datenbank | die neuesten 10 |
| `manual` | von dir mit **Jetzt sichern** angelegt | werden nie automatisch gelöscht |
| `before-restore` | der Stand, den ein Wiederherstellen ersetzt hat (Abschnitt 17.2) | werden nie automatisch gelöscht |

Wo der Ordner `backups` liegt, bestimmst du mit `BACKUP_PATH` (Abschnitt 16.6). Standard ist `backups` im Datenordner. Bei Unraid legt das Feld **Backups** der Vorlage einen anderen Ort fest, zum Beispiel einen Ordner auf dem Array. Die Dateien sind nur für den Benutzer lesbar, unter dem Klarix läuft (`PUID`). Sie enthalten die ganze Datenbank, also auch die verschlüsselten Bankzugangsdaten, aber nicht die Schlüssel. Schütze den Ordner wie die Datenbank selbst.

Schlägt eine automatische Sicherung fehl, schreibt Klarix eine Warnung ins Log und zeigt sie auf der Karte **Datenbank** (Abschnitt 14.7). Klarix läuft weiter.

### Von Hand: Jetzt sichern

Eine Sicherung sofort legst du so an:

1. Öffne die **App-Administration** und den Reiter **Server** (Abschnitt 14.7).
2. Klicke auf der Karte **Datenbank** auf **Jetzt sichern**.
3. Klarix schreibt „Sicherung erstellt: …“ mit dem Dateinamen und der Größe. Die Datei liegt im Ordner `manual`. Dazu gehört der Eintrag **Sicherung erstellt** im Aktivitätslog.

Schlägt die Sicherung fehl, zeigt Klarix eine Meldung mit dem Knopf **Kopieren**:

| Meldung | Das bedeutet | Das tust du |
|---|---|---|
| Es läuft bereits eine Sicherung. Versuche es in einer Minute erneut. (`backup.busy`) | Eine andere Sicherung ist gerade in Arbeit. | Warte eine Minute. |
| Zu wenig Platz für die Sicherung in …: … MB nötig, … MB frei. (`backup.disk_space`) | Im Sicherungsordner ist nicht genug Platz. Klarix braucht Platz für die Datenbank samt Schreibprotokoll plus 10 MB. | Schaffe Platz oder wähle einen anderen Ordner (`BACKUP_PATH`). |
| Die Sicherung ist fehlgeschlagen (Fehler-ID …). Die Einzelheiten stehen im Server-Log. (`backup.failed`) | Die Kopie ließ sich nicht anlegen oder bestand die Prüfung nicht. Die Datenbank ist unverändert. | Lies das Log (bei Docker Compose `docker compose logs klarix`) und suche die Fehler-ID. Melde den Fehler im Projekt auf GitHub, wenn die Ursache nicht klar wird. |

### Was du zusätzlich tun solltest

Die Sicherungen liegen auf demselben Rechner wie Klarix, bei Docker Compose sogar im selben Volume. Gehen Rechner oder Volume verloren, sind auch sie weg. Kopiere sie deshalb regelmäßig auf einen **anderen** Datenträger oder Rechner, zusammen mit den Schlüsseln.

**Docker Compose.** Dieser Befehl packt die Schlüssel und alle Sicherungen in ein Archiv im aktuellen Ordner. Er liest nur und kopiert nie die laufende Datenbankdatei. Hast du eine Installation aus der Fluxo-Zeit, ersetze `klarix_secrets.env` durch `fluxo_secrets.env`:

```bash
docker run --rm -v klarix_data:/data:ro -v "$PWD":/out alpine tar czf /out/klarix-sicherung.tar.gz -C /data keys klarix_secrets.env backups
```

**Unraid.** Kopiere mit deinem gewohnten Werkzeug den Ordner `backups` (oder den Ordner, den du bei **Backups** eingetragen hast), den Ordner `keys` und die Datei `klarix_secrets.env` (bei älteren Installationen `fluxo_secrets.env`) aus dem App-Data-Ordner auf ein anderes Laufwerk. Kopierst du den **ganzen** App-Data-Ordner samt `klarix.db`, halte Klarix vorher an.

### Sicherungen des Updaters (Docker Compose)

Bei einem Update per Klick sichert der Updater die Datenbank zusätzlich selbst (Abschnitt 14.5). Er legt die Kopie im Ordner `KLARIX_BACKUP_DIR` ab, standardmäßig `backups` neben der Compose-Datei. Der Ordner liegt bewusst auf dem Rechner und nicht in einem Docker-Volume. Entfernst du die Volumes, bleiben diese Sicherungen erhalten. Die Dateien heißen `klarix-<alte Version>-to-<neue Version>-<Datum>-<Uhrzeit>.db`, mit einer Prüfsummen-Datei `.sha256` daneben. Der Updater behält die Sicherungen der letzten drei erfolgreichen Updates.

Wird der Updater mitten in der Sicherung beendet, zum Beispiel weil der Rechner neu startet, startet er beim nächsten Start die alte Version wieder (Abschnitt 14.5). Außerdem räumt er im Ordner `backups` die Dateien dieses einen Updates auf:

- Eine Datei mit der Endung `.tmp` ist unvollständig. Der Updater löscht sie, ebenso eine versteckte `.tmp`-Datei, deren Name mit einem Punkt beginnt.
- Fehlt nur die Datei `.sha256` und lässt sich die Sicherung prüfen, trägt der Updater die Prüfsumme nach. Die Sicherung ist dann wie nach einem normalen Update.
- Fehlt die Datei `.sha256` und lässt sich die Sicherung nicht prüfen, benennt der Updater sie in `klarix-….db.unverified` um. Im Protokoll (`docker compose logs updater`) steht dann „… ist nicht vollständig lesbar und hat keine Prüfsumme“.

Eine Datei mit der Endung `.unverified` gilt **nicht als geprüfte Sicherung**. Verlass dich nicht darauf. Die Datenbank ist ohnehin auf den Stand vor dem Update zurückgesetzt, du brauchst die Datei also nicht. Der Updater löscht sie selbst beim Aufräumen nach dem nächsten erfolgreichen Update.

### Windows-Programm

Klarix sichert die Datenbank im Programm von selbst (Abschnitt 16.4). Eine Sicherung von Hand legst du mit **Jetzt sichern** auf dem Reiter **Programm** an (Abschnitt 14.7). Kopiere den Ordner `backups` und den Ordner `keys` aus `%LOCALAPPDATA%\SushiFlux\Klarix` regelmäßig auf einen **anderen** Datenträger. Den Ordner öffnest du in Klarix mit **Datenordner öffnen**.

Die Schlüssel in `keys` sind an dein Windows-Konto gebunden. Auf einem anderen PC oder in einem anderen Windows-Konto kannst du sie nicht benutzen. Die Bank-PINs musst du dort neu eingeben.

## 17.2 Wiederherstellen

Beim Wiederherstellen ersetzt eine Sicherung die **ganze** Datenbank. Den jetzigen Stand legt Klarix vorher in den Ordner `before-restore`, damit du einen Weg zurück hast. Klarix selbst muss dabei **angehalten** sein, sonst weigert sich der Befehl.

Eine Sicherung einer **älteren** Klarix-Version kannst du in eine neuere App zurückspielen. Beim nächsten Start aktualisiert Klarix die Datenbank, mit einer Sicherung davor. Umgekehrt nicht: Eine Sicherung einer neueren Version spielst du nur in die Version zurück, die sie angelegt hat. Klarix lehnt sie sonst ab und ändert nichts.

### Docker Compose

Führe die Befehle im Ordner mit der Compose-Datei aus.

1. Zeige die vorhandenen Sicherungen an: `docker compose run --rm klarix restore`. Ohne Namen listet der Befehl die neuesten 20 auf. Er endet dabei mit dem Code 1, das ist richtig. Wähle eine Datei, zum Beispiel `klarix-20261205-100512.db`.
2. Halte die App und den Updater an, damit niemand schreibt: `docker compose stop klarix updater`.
3. Stelle die Sicherung wieder her. Ersetze den Namen durch deinen: `docker compose run --rm klarix restore klarix-20261205-100512.db`. Klarix sucht den Namen in allen Ordnern unter `backups`.
4. Die Ausgabe zeigt, was geschieht: Die Sicherung wird geprüft, der bisherige Stand wird gesichert, die Sicherung wird eingesetzt. Zum Schluss steht jede Tabelle mit ihrer Zeilenzahl und „Klarix kann jetzt wieder gestartet werden.“
5. Starte die App wieder: `docker compose start klarix`.
6. Öffne Klarix und prüfe deine Daten.

Der Befehl prüft die Sicherung, **bevor** er etwas ändert: die Prüfsumme aus der `.sha256`-Datei, die Integrität und die Version. Besteht sie nicht, bleibt die Datenbank unverändert. Er lehnt eine Datei ab, neben der eine Hilfsdatei `-wal` liegt, denn das ist die Kopie einer laufenden Datenbank. Nimm eine Sicherung aus dem Ordner `backups`. Er lehnt auch eine Sicherung ab, die Trigger oder Sichten enthält. Das sind Datenbank-Objekte, die Klarix nie anlegt und die in der App Befehle ausführen könnten.

Die Datei `.sha256` erkennt nur eine **beschädigte** Sicherung, keine **ausgetauschte**: Wer die Sicherung ersetzen kann, kann auch die Prüfsummen-Datei daneben ersetzen. Bewahre deine Sicherungen deshalb an einem Ort auf, an dem nur du schreiben darfst.

Eine Sicherung des Updaters (Ordner `backups` neben der Compose-Datei) liegt nicht im Ordner `backups` von Klarix. Binde den Ordner dafür ein und gib den Pfad an:

```bash
docker compose run --rm -v "$PWD/backups":/restore-src:ro klarix restore /restore-src/DATEI
```

Den **Datenordner** (Schlüssel und Sicherungen) stellst du aus dem Archiv `klarix-sicherung.tar.gz` wieder her, das du in Abschnitt 17.1 gemacht hast. Führe die Befehle im Ordner aus, in dem das Archiv liegt:

1. Halte die App an: `docker compose stop klarix`.
2. Packe das Archiv in das Volume aus:

    ```bash
    docker run --rm -v klarix_data:/data -v "$PWD":/in:ro alpine tar xzf /in/klarix-sicherung.tar.gz -C /data
    ```

3. Starte die App wieder: `docker compose start klarix`.

Der Befehl ersetzt gleichnamige Dateien im Volume `klarix_data`. Besitzer und Rechte der Dateien stammen aus dem Archiv. Brauchst du auch die Datenbank aus einer Sicherung, mach das danach mit dem Befehl `restore`, bevor du die App startest.

### Unraid

Bei Unraid benutzt du den Befehl `restore` in einem einmaligen Container. Der Datenordner ist der App-Data-Ordner, hier `/mnt/cache/appdata/klarix`. Nimm deinen Pfad. Den Container mit der App lässt du dabei **angehalten**.

1. Halte den Container an: Reiter **Docker**, Symbol von Klarix, **Stop**.
2. Öffne die Shell des Unraid-Servers.
3. Zeige die vorhandenen Sicherungen an: `docker run --rm -v /mnt/cache/appdata/klarix:/data ghcr.io/sushiflux/klarix:latest restore`. Ohne Namen listet der Befehl die neuesten 20 auf. Er endet dabei mit dem Code 1, das ist richtig. Wähle eine Datei, zum Beispiel `klarix-20261205-100512.db`.
4. Stelle die Sicherung wieder her. Ersetze den Namen durch deinen: `docker run --rm -v /mnt/cache/appdata/klarix:/data ghcr.io/sushiflux/klarix:latest restore klarix-20261205-100512.db`. Klarix sucht den Namen in allen Ordnern der Sicherungen.
5. Die Ausgabe zeigt, was geschieht: Die Sicherung wird geprüft, der bisherige Stand wird gesichert, die Sicherung wird eingesetzt. Zum Schluss steht „Klarix kann jetzt wieder gestartet werden.“
6. Starte den Container wieder: Reiter **Docker**, Symbol von Klarix, **Start**.
7. Öffne Klarix und prüfe deine Daten.

Drei Angaben passt du bei Bedarf an:

- Hast du im Feld **Backups** einen eigenen Ordner eingetragen, binde ihn mit ein: `-v <dein Sicherungsordner>:/backups`. Sonst liegen die Sicherungen im Ordner `backups` des Datenordners.
- Statt `latest` steht dort das Tag, das dein Container benutzt (`beta` oder `nightly`). Es muss dieselbe Version sein wie die der Sicherung oder eine neuere.
- Hast du `PUID` und `PGID` geändert, gib sie mit `-e PUID=<Wert> -e PGID=<Wert>` an. Der Standard ist 99 und 100.

Liegt die Sicherung außerhalb dieser Ordner, binde ihren Ordner schreibgeschützt ein und gib den Pfad an, zum Beispiel `-v /mnt/user/sicherungen:/restore-src:ro` und `restore /restore-src/DATEI`.

> [!WARNUNG] Kopiere eine Sicherung **nicht** von Hand als `klarix.db` in den Datenordner. Der Befehl `restore` prüft die Datei, bevor er etwas ändert, und sichert den bisherigen Stand. Eine von Hand kopierte Datei wird erst beim Start geprüft. Klarix startet nicht, wenn sie Trigger oder Sichten enthält, die es nie anlegt (Abschnitt 16.10).

### Windows-Programm

Im Programm gibt es keinen Knopf zum Wiederherstellen. Du tauschst die Datei von Hand aus. Der Datenordner ist `%LOCALAPPDATA%\SushiFlux\Klarix`.

1. Beende Klarix.
2. Öffne den Datenordner im Windows-Explorer und lege darin einen Ordner `backups\before-restore` an, falls es ihn noch nicht gibt.
3. Verschiebe `klarix.db` **mit ihren Hilfsdateien** `klarix.db-wal` und `klarix.db-shm` in diesen Ordner. Gibt es eine der Hilfsdateien nicht, ist das in Ordnung. Bleibt eine alte Hilfsdatei `-wal` neben der zurückgespielten Datei liegen, zerstört sie diese.
4. Kopiere die gewünschte Sicherung aus dem Ordner `backups` in den Datenordner und nenne sie `klarix.db`.
5. Starte Klarix und prüfe deine Daten.

Prüfe deine Sicherung ab und zu, indem du sie auf einem Testrechner wiederherstellst. Nur eine Sicherung, die sich zurückspielen lässt, hilft im Ernstfall.

# 18 Datenschutz: Was wo gespeichert wird {#privacy}

Klarix läuft auf deinem eigenen Server. Du entscheidest, wer darauf zugreift.

**Auf dem Server, in der Datenbankdatei `klarix.db`:**

- Benutzerkonten mit Namen, Anzeigename und (freiwillig) E-Mail-Adresse. Passwörter speichert Klarix nie im Klartext, nur als nicht umkehrbare Prüfwerte.
- Deine Konten, Buchungen, Kategorien, Budgets, Sparziele und Kredite.
- Die **Zugangsdaten zu deiner Bank** (Benutzername und PIN). Sie sind mit AES-256-GCM verschlüsselt. Den Schlüssel dafür hält Klarix im Datenordner, getrennt von der Datenbank.
- Die Aktivitätsprotokoll-Einträge mit Zeitpunkt, Aktion und IP-Adresse.
- Angemeldete Sitzungen, als Prüfwert (Hash) des Erneuerungs-Tokens.

**Im Datenordner auf dem Server:** die Datenbankdatei `klarix.db`, die Schlüssel von Klarix, die automatischen Sicherungen im Ordner `backups` und, bis zur Einrichtung, der Setup-Code.

**In den Sicherungsordnern auf dem Server:** die automatischen Sicherungen der Datenbank (Ordner `backups` im Datenordner oder dein `BACKUP_PATH`) und bei Docker Compose die Sicherungen des Updaters vor einem Update. Sie enthalten die ganze Datenbank, also auch die verschlüsselten Bankzugangsdaten, aber nicht die Schlüssel. Nur der Benutzer, unter dem Klarix läuft (`PUID`), kann sie lesen.

**In deinem Browser:** die Anmeldung (ein Token), die Wahl von Hell oder Dunkel, Sprache, Design und Schriftgröße, das zuletzt gewählte Konto in der Kontoauswahl, welche Hinweise der Live-Hilfe du gesehen hast, der Zustand der Seitenleiste und einige Ansichten wie die Kontenauswahl der Kachel „Kontostand“. Zeitraum und Diagrammansichten des Dashboards liegen auf dem Server bei deinem Benutzerkonto. Ein Cookie dient der Erneuerung der Anmeldung. Es ist für Skripte der Seite unsichtbar und wird nur an Klarix geschickt.

**Mit wem Klarix spricht:**

- mit **deiner Bank**, wenn du Umsätze abrufst (direkt, über FinTS),
- mit **api.github.com**, um nach neuen Versionen zu suchen. Die Anfrage enthält keine Daten deiner Installation. Ein Administrator kann die automatische Suche auf „Nur manuell“ stellen.
- mit **GitHub** und der Image-Registry **ghcr.io**, wenn der Updater ein Update installiert: Er lädt die Liste der Veröffentlichungen und das neue Image. Auch dabei gehen keine Daten deiner Installation hinaus.

Klarix nutzt keine Werbe- oder Analyse-Dienste und lädt keine Schriften oder Skripte von fremden Servern. Auch die Vorschläge für Kategorien und die Auffälligkeiten werden auf deinem Server berechnet.

# 19 Fehlerbehebung und häufige Fragen {#troubleshooting}

Jede Fehlermeldung von Klarix ist vollständig lesbar und hat eine **Fehler-ID**. Mit **Kopieren** übernimmst du sie. Ein Administrator findet die Fehler-ID im Protokoll des Servers mit dem Zusatz „Fehler-ID“ und dem technischen Grund.

## 19.1 Anmeldung und Konto

**Ich sehe nach dem ersten Aufruf kein Konto und kenne den Setup-Code nicht.**
Bei Docker und Unraid steht der Code im Log von Klarix (Zeile „Ersteinrichtung offen“) und in der Datei `setup-code.txt` im Datenordner (Abschnitt 2.1). Fehlt die Datei, starte Klarix neu: Solange noch kein Konto existiert, erzeugt er die Datei neu und schreibt den Code wieder ins Log. Das Log zeigt die Zeile bei jedem Start, solange die Einrichtung offen ist. Findest du sie nicht, zum Beispiel weil das Log abgeschnitten ist, lies die Datei (bei Docker Compose: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt`). Im Windows-Programm gibt es keinen Setup-Code (Abschnitt 16.4).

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
Nach 8 Minuten ohne Eingabe warnt Klarix, nach 10 Minuten meldet es dich ab. Wirst du früher abgemeldet, prüfe Datum und Uhrzeit des Rechners.

## 19.2 Erreichbarkeit

**Ich sehe „Unbekannter Hostname …“.**
Der Name, unter dem du Klarix aufrufst, steht nicht in `ALLOWED_HOSTS`. Trage ihn ein (Abschnitt 16.5) und starte Klarix neu. Über die IP-Adresse geht es immer.

**Hinter dem Reverse Proxy gehen Passkeys nicht oder alle Besucher gelten als dieselbe Person.**
Die Adresse des Proxys fehlt in `TRUSTED_PROXIES` (Abschnitt 16.5).

**Klarix zeigt „offline“ oder „Wartung“.**
Bei „offline“ antwortet der Server nicht. Prüfe, ob der Container läuft. Bei „Wartung“ ist der Wartungsmodus aktiv (Abschnitt 14.4). Nur ein Administrator kann ihn ausschalten.

**Klarix startet nicht und der Container beendet sich.**
Lies das Protokoll des Containers. Klarix nennt den Grund: zum Beispiel ein nicht beschreibbarer Datenordner, `PUID` oder `PGID` mit dem Wert 0, ein zu kurzer oder bekannter Platzhalter-Schlüssel oder eine Zeile, die mit „Start abgebrochen:“ beginnt. Die Meldungen zur Datenbank und was du jeweils tust, stehen in Abschnitt 16.10.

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

**Ein Update im Windows-Programm klappt nicht.**
Das Fenster zeigt eine Meldung mit einer Fehler-ID. Was sie bedeutet und was du tust, steht in der Tabelle in Abschnitt 16.4. Die installierte Version läuft unverändert weiter.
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
| `updater.disk_space` | Zu wenig Platz. Die Meldung nennt den Ort: den Sicherungsordner oder den Datenordner von Klarix. Schaffe dort Platz oder vergrößere das Volume. |
| `updater.disk_unmeasurable` | Der freie Platz ließ sich nicht messen. Aus Vorsicht wurde nichts verändert. Die Ursache steht in den Einzelheiten. |
| `updater.image_pinned` | Die Compose-Datei nennt für Klarix eine feste Versionsnummer. Nutze `latest` oder `nightly` (`KLARIX_TAG`). |
| `updater.mounts_differ` | Ein Ordner der App ist ein relativer Pfad und würde im Updater anders aufgelöst. Nutze benannte Volumes oder absolute Pfade. |
| `updater.reboot_pending` | Auf dem Rechner steht ein Neustart aus. Starte ihn neu und versuche es dann erneut. |
| `updater.docker_unreachable` | Docker ist für den Updater nicht erreichbar. Prüfe den Pfad des Sockets (`DOCKER_SOCKET`). |
| `updater.pull_failed`, `updater.source_failed` | Das Image oder die Liste der Veröffentlichungen ließ sich nicht laden. Prüfe die Internetverbindung des Rechners. Meldet Docker eine fehlende Berechtigung für `klarix-updater`, ist das Image nicht öffentlich abrufbar. |
| `updater.db_unreachable` | Der Updater erreicht die Datenbankdatei oder den Datenordner nicht. Der Grund steht in den Einzelheiten. `data_file_missing` heißt: Im Datenordner liegt keine `klarix.db`. Prüfe, ob Klarix schon einmal gestartet ist, und lies `docker compose logs updater`. |
| `updater.request_expired` | Die Anfrage ist zu alt oder die Uhr des Servers geht falsch. Prüfe die Uhr. |
| `updater.target_outdated`, `updater.target_not_offered` | Es gibt inzwischen eine neuere Version, oder die gewünschte steht nicht in der Liste. Suche erneut nach Updates. |
| `update.updater_not_responding` | Der Updater hat die Anfrage 60 Sekunden lang nicht übernommen. Prüfe `docker compose logs updater`. |

**Das Update meldet „Update fehlgeschlagen“, und die alte Version läuft wieder.**
Die neue Version war nicht gesund oder ließ sich nicht starten. Klarix ist zur alten Version und ihren Daten zurückgekehrt (Abschnitt 14.5). Mit **Kopieren** übernimmst du die vollständige Meldung samt Protokoll des Updaters. Meldet der Code `updater.health_timeout`, brauchte die neue Version zu lange zum Starten. Bei einer sehr großen Datenbank hilft ein höherer Wert für `UPDATER_HEALTH_TIMEOUT` (Abschnitt 16.6). Sonst warte auf die nächste Version oder melde den Fehler im Projekt auf GitHub, mit der **Fehler-ID** und dem kopierten Protokoll.

**Das Update meldet „Update fehlgeschlagen: Eingriff nötig“.**
Auch die Rückkehr zur alten Version ist gescheitert. Klarix läuft möglicherweise nicht. Das Fenster zeigt die genauen Schritte mit deinen Werten, und der Updater schreibt sie ins Protokoll (`docker compose logs updater`). Die Schritte haben diese Form, im Ordner der Compose-Datei:

1. Halte die App an: `docker compose stop klarix`.
2. Hole die Datenbank zurück. Existiert die geprüfte Kopie noch, benennst du sie wieder um. Die genauen Befehle stehen in den Schritten. Sonst holst du die geprüfte Sicherung vor dem Update aus dem Ordner `backups`: Der Befehl in den Schritten legt sie als `klarix.db` zurück und sichert den jetzigen Stand im Datenordner als `klarix.db.failed-…`. Ohne den Updater-Container benennst du `klarix.db`, `klarix.db-wal` und `klarix.db-shm` selbst um und kopierst die Sicherung als `klarix.db` hinein (Abschnitt 17.2).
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

## 19.5 Datenbank und Sicherung

**Klarix warnt: „Der Datenordner … liegt auf einem Netz- oder FUSE-Dateisystem“.**
Klarix speichert seine Daten in einer SQLite-Datei, und SQLite braucht ein lokales Laufwerk. Dieselbe Warnung zeigt die Karte **Datenbank** auf dem Reiter **Server** der App-Administration. Auf Netzfreigaben und unter Unraids Benutzerfreigaben (`/mnt/user`) arbeitet SQLite nicht zuverlässig. Lege den Datenordner auf ein lokales Laufwerk:

1. Halte Klarix an.
2. Bei Unraid: Liegt dein Share `appdata` nur auf dem Cache oder einem Pool, ist der Ordner unter `/mnt/cache/appdata/klarix` (oder `/mnt/<Pool>/appdata/klarix`) derselbe Ordner wie unter `/mnt/user/appdata/klarix`. Dann musst du nichts kopieren. Sonst kopiere den ganzen Datenordner mit `cp -a` an den neuen Ort.
3. Ändere das Feld **App Data** (bei Docker Compose das Volume) auf den neuen Pfad und starte Klarix.

**Eine Sicherung schlägt fehl.**
Die Meldung nennt den Code (`backup.busy`, `backup.disk_space` oder `backup.failed`). Was sie bedeuten und was du tust, steht in der Tabelle in Abschnitt 17.1.

**Klarix startet nicht, und im Log steht „Start abgebrochen: …“.**
Die Zeile nennt den Grund. Die Meldungen zur Datenbank und was du jeweils tust, stehen in Abschnitt 16.10.

**Ich habe die falsche Sicherung zurückgespielt.**
Der Stand davor liegt im Ordner `before-restore` unter `backups`. Spiele ihn auf demselben Weg zurück (Abschnitt 17.2).

**Wie viel Platz brauchen die Sicherungen?**
Klarix behält bis zu etwa 90 Dateien in der Größe deiner Datenbank: 20 regelmäßige, 60 Tageskopien und 10 vor Aktualisierungen. Dazu kommen deine Sicherungen von Hand (Ordner `manual`) und die des Wiederherstellens (Ordner `before-restore`), die Klarix nie löscht. Lösche die, die du nicht mehr brauchst.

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
| Datenordner | Ordner, in dem Klarix alles ablegt, was es speichert: die Datenbank `klarix.db`, die Schlüssel und die Sicherungen (Kapitel 17) |
| Docker | Programm, mit dem Anwendungen in abgeschlossenen „Containern“ laufen |
| Docker Compose | Werkzeug, das mehrere Container nach einer gemeinsamen Datei startet (Klarix und Updater) |
| Docker-Socket | Schnittstelle, über die ein Programm Docker steuert. Wer sie hat, hat auf dem Rechner Root-Rechte. Nur der Updater bekommt sie |
| FinTS | Schnittstelle, über die deutsche Banken Programmen den Zugriff auf Konten erlauben (früher HBCI) |
| FinTS-URL | Internetadresse, unter der eine Bank FinTS anbietet |
| HTTPS | verschlüsselte Verbindung zwischen Browser und Server |
| Image | fertig verpacktes Programm, aus dem Docker einen Container startet. Der Tag hinter dem Namen (`latest`, `beta`, `nightly`) wählt den Kanal |
| Kanal | Art der Veröffentlichung: Release (stabil), Beta oder Nightly (Vorabversionen) |
| Passkey | Schlüssel, den dein Gerät verwaltet und der Passwort und Code ersetzt |
| PostgreSQL | freies Datenbankprogramm, das ältere Versionen von Klarix für ihre Daten brauchten. Heute nur noch für den einmaligen Umzug (Abschnitt 16.10) |
| Prüfsumme | Fingerabdruck, der aus dem Inhalt einer Datei oder Tabelle berechnet wird. Gleicher Inhalt ergibt dieselbe Prüfsumme |
| PUID, PGID | Nummern von Benutzer und Gruppe, unter denen ein Container läuft. Für Klarix und den Updater müssen sie gleich sein (Abschnitt 16.8) |
| Reverse Proxy | Programm vor Klarix, das Verbindungen annimmt und weiterleitet |
| Setup-Code | einmaliger Code für das erste Administratorkonto |
| Sicherung | geprüfte Kopie der Datenbank, die Klarix selbst anlegt (Kapitel 17) |
| SQLite | Datenbank, die als einzelne Datei gespeichert wird. Klarix speichert alle Daten in der Datei `klarix.db` |
| TAN | einmalige Zahl, mit der du einen Vorgang bei der Bank bestätigst |
| Updater | optionaler Container, der ein Update per Klick installiert: Sicherung, neue Version, Prüfung, bei einem Fehler Rückkehr zur alten Version (Abschnitt 16.8) |
| Volume | von Docker verwalteter Speicher für Daten, der ein Entfernen des Containers überlebt |
| WAL (Schreibprotokoll) | Hilfsdatei `klarix.db-wal`, in die SQLite Änderungen zuerst schreibt. Sie gehört zur Datenbank. Kopiere oder ersetze sie nie einzeln |
| WebView2 | Windows-Komponente, mit der Klarix im Windows-Programm sein Fenster anzeigt (Abschnitt 16.4) |
| Windows-Programm | Klarix als Programm für Windows 11 mit eigenem Fenster, ohne Browser und Server (Abschnitt 16.4) |
| Zwei-Faktor-Authentifizierung (2FA) | Anmeldung mit Passwort und zusätzlichem Code |
