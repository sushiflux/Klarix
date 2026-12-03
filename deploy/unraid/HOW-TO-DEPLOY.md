# Klarix auf Unraid

Klarix (vormals Fluxo) läuft auf Unraid als ein einziger Docker-Container. Die Daten liegen in einer SQLite-Datei (`klarix.db`) im
Datenordner des Containers; ein Datenbankserver wird nicht gebraucht. Das Image `ghcr.io/sushiflux/klarix` baut die CI bei jedem Tag
(siehe `.github/workflows/release.yml`).

**Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt. Eine Installation, in der
noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt ist, bricht beim Start mit der Zeile
`Start abgebrochen: SQL Server wird nicht mehr unterstützt ...` ab und startet nicht stillschweigend mit etwas anderem (ebenso jeder
andere unbekannte Wert von `DB_PROVIDER`). Es gibt keine automatische Umwandlung: `DB_PROVIDER` in der Container-Vorlage entfernen und
neu anfangen; die Daten aus SQL Server müssen vorher von Hand weg.

| Tag | Inhalt |
|---|---|
| `:latest` | nur vollständige Releases (Standard des Templates) |
| `:beta` | Betas und Releases |
| `:nightly` | Nightlies und Releases |
| `:<Version>` | genau diese Version, z. B. `2026.11.12.13.557` |

## Installation

Voraussetzung: nichts weiter. Der Datenordner sollte auf einem Cache- oder Pool-Laufwerk liegen (siehe unten).

1. In Unraid unter **Docker** den Container **Klarix** aus der Vorlage anlegen und ausfüllen:
   - **Web UI Port:** Standard `8080`. Ist er auf deinem Server belegt, trage einen anderen Host-Port ein
     (der Port im Container bleibt `80`).
   - **App Data:** Standard `/mnt/cache/appdata/klarix`. Hier liegen `klarix.db` (alle deine Daten), die beim ersten Start erzeugten
     Schlüssel (Anmelde-Signatur und Verschlüsselung der Bankzugangsdaten) und die automatischen Sicherungen (Ordner `backups`).
     **Warum Cache oder Pool:** SQLite braucht einen lokalen Datenträger. Der Pfad `/mnt/user/...` läuft über die Zusammenführung von
     Unraid (FUSE) und ist dafür nicht verlässlich, eine Netzfreigabe erst recht nicht. Liegt dein `appdata`-Share auf einem anderen
     Pool, nimm `/mnt/<Pool>/appdata/klarix`. Eine bestehende Installation behält ihren Pfad. Sichere immer den ganzen Ordner:
     Datenbank und Schlüssel gehören zusammen.
   - **Backups** (erweitert, optional): ein zweiter Ordner für die automatischen Sicherungen, z. B. auf dem Array
     (`/mnt/user/backups/klarix`), damit sie den Verlust des Cache-Laufwerks überleben. Nimm einen Ordner nur für Klarix: sein Inhalt
     gehört danach dem App-Benutzer. Leer lassen = die Sicherungen liegen im Datenordner.
   - **Allowed Hosts:** der Hostname, unter dem du Klarix aufrufst, z. B. `klarix.example.com` (mehrere kommagetrennt,
     `*.example.com` erlaubt Unterdomänen). Die IP-Adresse des Servers und `localhost` gehen immer; ein anderer
     Name wird sonst mit einer Fehlermeldung abgewiesen.
   - **Trusted Proxies:** nur wenn ein Reverse Proxy (z. B. Nginx Proxy Manager, Caddy) davorsteht: dessen IP oder
     Netz, z. B. `172.18.0.0/16`. Nur diese Adressen dürfen Klarix die echte Besucher-IP und HTTPS melden. Ohne
     Reverse Proxy leer lassen; steht der Proxy nicht drin, schreibt Klarix „X-Forwarded-Header von ... ignoriert“
     ins Log, mit der Adresse zum Eintragen.
   - **PUID / PGID** (erweitert): Standard `99` / `100`. `0` wird abgelehnt, der Container läuft nie als root.
   - Die Felder **Old PostgreSQL: ...** (erweitert) bei einer Neuinstallation leer lassen.
2. **Apply**, dann `http://<Unraid-IP>:8080` öffnen. Es gibt kein Standardkonto und keinen voreingestellten
   Benutzer. Das erste Administratorkonto legst du mit dem **Setup-Code** an: Klarix schreibt ihn bei jedem Start,
   solange noch kein Konto existiert, ins Log (Docker-Reiter, Klarix-Symbol, **Logs**, Zeile „Ersteinrichtung offen“)
   und in die Datei `setup-code.txt` im Datenordner (Unraid: `/mnt/cache/appdata/klarix/setup-code.txt`, im Container
   `/data/setup-code.txt`). Die Unraid-Konsole des Containers kann die Datei nicht lesen (der Container läuft ohne
   Root-Rechte); nimm das Log oder die Host-Shell. Nach dem Anlegen des Kontos löscht Klarix die Datei, ein alter
   Log-Eintrag ist dann wertlos.

Klarix legt die Datenbank beim ersten Start selbst an. Geheimnisse (JWT-Secret, Verschlüsselungsschlüssel)
erzeugt der Container selbst, du musst sie nirgends eintragen.

## Sicherungen

Klarix sichert die Datenbank selbst: kurz nach jedem Start, alle paar Stunden und vor jedem Datenbank-Update; die letzten Sicherungen
bleiben erhalten, ältere werden ausgedünnt. Sie liegen im Ordner `backups` des Datenordners oder, wenn du das Feld **Backups** gesetzt
hast, in diesem Ordner. Eine Kopie auf einem anderen Laufwerk überlebt den Verlust des Laufwerks, auf dem der Datenordner liegt; sichere
den Datenordner trotzdem zusätzlich mit deiner üblichen Unraid-Sicherung (Datenbank und Schlüssel gehören zusammen).

Beginnt eine Installation mit einem Datenordner, in dem Schlüssel oder eine Secrets-Datei einer früheren Installation liegen, aber keine
`klarix.db`, und ist keine alte PostgreSQL-Datenbank eingetragen, startet Klarix nicht mit einer leeren Datenbank, sondern bricht mit
einer Erklärung ab (`Start abgebrochen: In /data liegt eine bestehende Klarix-Installation ...`). Wolltest du wirklich neu anfangen,
setze einmal die Variable `KLARIX_NEW_DATABASE=1` und entferne sie nach dem Start wieder. Ein zweiter Container auf demselben
Datenordner wird ebenfalls abgewiesen (Sperrdatei `klarix.lock`).

## Update von einer Version mit PostgreSQL (einmaliger Umzug)

Frühere Versionen von Klarix brauchten eine PostgreSQL-Datenbank. Beim ersten Start einer SQLite-Version liest Klarix diese Datenbank
einmal, kopiert alles nach `klarix.db`, prüft die Kopie (Zeilenzahl und Prüfsumme je Tabelle, Integritätsprüfung) und veröffentlicht sie
erst dann. Die PostgreSQL-Datenbank wird dabei nur gelesen und bleibt unverändert.

1. Lass im bestehenden Container alle Datenbank-Angaben (`DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`; in der Vorlage
   als **Old PostgreSQL: ...** beschriftet) stehen und aktualisiere den Container wie immer (Docker-Tab, **Check for Updates**, **Update**).
   Beim ersten Start legt Klarix zuerst eine Sicherung an und übernimmt dann die Daten; der Start dauert dadurch länger.
2. Im Log (Docker-Reiter, Klarix-Symbol, **Logs**) steht `Übernahme abgeschlossen und geprüft`. Prüfe, dass deine Daten da sind.
3. Solange die `DB_*`-Angaben gesetzt sind, vergleicht Klarix bei jedem Start die PostgreSQL-Datenbank mit dem Stand der Übernahme und
   schreibt `PostgreSQL ... ist seit der Übernahme am ... unverändert. Die DB_*-Angaben werden nicht mehr gebraucht.` ins Log. Wenn du mit
   dem Ergebnis zufrieden bist, entferne die `DB_*`-Variablen aus dem Container (**Edit**, Variablen entfernen, **Apply**). Was mit dem
   PostgreSQL-Container und seinen Daten geschieht, entscheidest du später; Klarix ändert sie nie.
4. Entferne die `DB_*`-Variablen **nicht vor** der Übernahme: ohne sie und ohne `klarix.db` findet Klarix seine Daten nicht und verweigert
   den Start (siehe oben), statt leer anzufangen.

Setzt du den Container auf die alte Version zurück und arbeitest dort, ändert sich die PostgreSQL-Datenbank. Startest du danach wieder
die neue Version mit den `DB_*`-Angaben, bricht sie mit einer Erklärung ab, statt zu raten, welche Daten gelten: `DB_*` entfernen (die Daten
aus `klarix.db` gelten) oder `KLARIX_POSTGRES_REIMPORT` auf das heutige Datum setzen (die Daten aus PostgreSQL werden neu übernommen, die
bisherige `klarix.db` bleibt als `klarix.db.replaced-<Zeit>` erhalten).

## Umstieg von Fluxo

Klarix hieß bis zu diesem Update Fluxo. Eine bestehende Installation läuft nach dem Update mit ihren Daten weiter. Nicht aus der
Vorlage neu anlegen: ein neu angelegter Container bekäme den Standard-Datenordner `/mnt/cache/appdata/klarix`, der leer ist, und
würde neue Schlüssel erzeugen. Dann wären gespeicherte Bankzugangsdaten und Authenticator-Einträge nicht mehr lesbar.

1. Sichere vorher die Datenbank (`pg_dump`) und kopiere den Datenordner (z. B. `/mnt/cache/appdata/fluxo`).
2. Bearbeite den **bestehenden** Container (Docker-Tab, **Edit**) und ändere nur das Feld **Repository** auf
   `ghcr.io/sushiflux/klarix:latest` (oder `:beta` / `:nightly`, wie bisher).
3. Lass **App Data** (Datenordner), den Datenbanknamen und alle anderen Felder unverändert. Der Datenordner heißt weiter `fluxo`;
   die Datei `fluxo_secrets.env` darin bleibt gültig, Klarix liest sie weiter und legt keine neue an. Die
   PostgreSQL-Datenbank heißt weiter `fluxo`, bis ihre Daten übernommen sind.
4. Setze **Allowed Hosts** (und hinter einem Reverse Proxy **Trusted Proxies**), wenn du Klarix über einen Namen aufrufst, und übernimm
   die Härtungsparameter aus dem Template (Abschnitt Härtung) in die **Extra Parameters**.
5. **Apply**. Beim ersten Start übernimmt Klarix die Daten aus der PostgreSQL-Datenbank nach `klarix.db` (Abschnitt „Update von einer Version
   mit PostgreSQL“); lass dafür die Datenbank-Angaben stehen. Ein Zurück auf die alte Version ist danach nur mit der Sicherung aus
   Schritt 1 sicher möglich.

Der Authenticator-Eintrag heißt weiter „Fluxo“, die Codes gelten unverändert. Die Logzeilen beginnen mit `[Klarix]` statt `[Fluxo]`.

## Update-Prüfung und ausgehende Verbindungen

Klarix prüft regelmäßig, ob eine neuere Version erscheint, und zeigt Administratoren einen Hinweis. Dafür braucht
der Container ausgehend **HTTPS (Port 443) zu `api.github.com`**; es werden keine Daten deiner Installation
gesendet. In abgeschotteten Netzen schaltest du die Prüfung in den Admin-Einstellungen aus (Schalter für die Update-Prüfung),
dann entsteht gar keine Verbindung. Das Update selbst installierst du im Docker-Tab.

Optionale Variablen, normalerweise leer (`UPDATE_REPOSITORY` und `Encryption__PreviousKey` stehen im Template unter den
erweiterten Einstellungen, `UPDATE_API_BASE` fügst du bei Bedarf als eigene Variable hinzu):

| Variable | Zweck |
|---|---|
| `UPDATE_REPOSITORY` | anderes Repository prüfen, Format `Eigentümer/Name` (Standard: `sushiflux/Klarix`) |
| `UPDATE_API_BASE` | andere API-Adresse, z. B. ein Spiegel; nur `https://` (Standard: `https://api.github.com`) |
| `Encryption__PreviousKey` | nur für einen Schlüsselwechsel: der bisherige Verschlüsselungsschlüssel, damit gespeicherte Bankzugangsdaten beim nächsten Start umgeschlüsselt werden |

## Härtung

Das Template startet den Container mit `--security-opt=no-new-privileges:true`, `--cap-drop=ALL` plus
`CHOWN`, `SETUID`, `SETGID`, einem schreibgeschützten Root-Dateisystem und `/tmp` im RAM. Schreibzugriff hat
nur `/data` (und ein gesetzter Backup-Ordner `/backups`). Verändere diese Parameter nur, wenn du weißt, warum.

## Kanäle und Updates

- Standard ist `:latest`. Für Betas oder Nightlies stellst du den Tag im Template (Feld *Repository*) auf
  `:beta` oder `:nightly`; das Template bietet beide als Auswahl an.
- Updates installierst du selbst: Docker-Tab, **Check for Updates**, dann **Update**.

## Community Applications

Die App ist noch nicht in Community Applications gelistet. Bis dahin kannst du die Vorlage
`deploy/unraid/klarix.xml` direkt verwenden: in Unraid unter **Apps**, **Settings**, **Template Repositories**
die URL des Projekt-Repositorys eintragen, danach erscheint Klarix in der Suche.

## Test eines CI-Builds auf dem eigenen Unraid (Entwickler)

Nur nach einem grünen CI-Lauf und nur wenn du es willst. Das Skript baut nichts und fasst keinen laufenden
Container an, es kopiert nur das Template in die Liste *Add Container*:

```bash
UNRAID_SSH=<ssh-alias oder user@host> scripts/unraid-deploy.sh install nightly   # oder beta
# in Unraid: Add Container, Template Klarix wählen, ausfüllen, Apply
UNRAID_SSH=<ssh-alias oder user@host> scripts/unraid-deploy.sh remove            # Test-Kopie wieder entfernen
```

Spätere Builds aktualisierst du im Docker-Tab (Check for Updates, Update), nie über das Skript.
