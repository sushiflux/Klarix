# Klarix auf Unraid

Klarix (vormals Fluxo) läuft auf Unraid als Docker-Container mit einer externen PostgreSQL-Datenbank (die einzige unterstützte Datenbank;
unterstützt sind PostgreSQL 18 und 19, empfohlen wird **19**). Das Image
`ghcr.io/sushiflux/klarix` baut die CI bei jedem Tag (siehe `.github/workflows/release.yml`).

**Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt, Klarix läuft nur noch
mit PostgreSQL. Eine Installation, in der noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt ist, bricht beim Start mit
der Zeile `Start abgebrochen: SQL Server wird nicht mehr unterstützt ...` ab und startet nicht stillschweigend mit etwas anderem
(ebenso jeder andere unbekannte Wert von `DB_PROVIDER`). Es gibt keine automatische Umwandlung: die Daten vor dem Update nach
PostgreSQL übertragen, danach `DB_PROVIDER` in der Container-Vorlage entfernen (falls du die Variable von Hand hinzugefügt hattest) oder auf `postgres` setzen
und Host, Benutzer und Passwort der PostgreSQL-Datenbank eintragen.

| Tag | Inhalt |
|---|---|
| `:latest` | nur vollständige Releases (Standard des Templates) |
| `:beta` | Betas und Releases |
| `:nightly` | Nightlies und Releases |
| `:<Version>` | genau diese Version, z. B. `2026.11.12.13.557` |

## Installation

1. Eine PostgreSQL-Datenbank samt Benutzer anlegen (vor dem ersten Start, Zugangsdaten frei wählbar):

   ```sql
   CREATE DATABASE klarix;
   CREATE USER klarix_user WITH PASSWORD '<Passwort>';
   GRANT ALL PRIVILEGES ON DATABASE klarix TO klarix_user;
   ```

2. In Unraid unter **Docker** den Container **Klarix** aus der Vorlage anlegen und ausfüllen:
   - **Web UI Port:** Standard `8080`. Ist er auf deinem Server belegt, trage einen anderen Host-Port ein
     (der Port im Container bleibt `80`).
   - **App Data:** Standard `/mnt/user/appdata/klarix`. Hier liegen die beim ersten Start erzeugten Schlüssel
     (Anmelde-Signatur und Verschlüsselung der Bankzugangsdaten). Sichere den Ordner zusammen mit der Datenbank.
   - **Database Host / Port / Name / User / Password:** die Zugangsdaten aus Schritt 1.
   - **Allowed Hosts:** der Hostname, unter dem du Klarix aufrufst, z. B. `klarix.example.com` (mehrere kommagetrennt,
     `*.example.com` erlaubt Unterdomänen). Die IP-Adresse des Servers und `localhost` gehen immer; ein anderer
     Name wird sonst mit einer Fehlermeldung abgewiesen.
   - **Trusted Proxies:** nur wenn ein Reverse Proxy (z. B. Nginx Proxy Manager, Caddy) davorsteht: dessen IP oder
     Netz, z. B. `172.18.0.0/16`. Nur diese Adressen dürfen Klarix die echte Besucher-IP und HTTPS melden. Ohne
     Reverse Proxy leer lassen; steht der Proxy nicht drin, schreibt Klarix „X-Forwarded-Header von ... ignoriert“
     ins Log, mit der Adresse zum Eintragen.
   - **PUID / PGID** (erweitert): Standard `99` / `100`. `0` wird abgelehnt, der Container läuft nie als root.
3. **Apply**, dann `http://<Unraid-IP>:8080` öffnen. Es gibt kein Standardkonto und keinen voreingestellten
   Benutzer. Das erste Administratorkonto legst du mit dem **Setup-Code** an: Klarix schreibt ihn bei jedem Start,
   solange noch kein Konto existiert, ins Log (Docker-Reiter, Klarix-Symbol, **Logs**, Zeile „Ersteinrichtung offen“)
   und in die Datei `setup-code.txt` im Datenordner (Unraid: `/mnt/user/appdata/klarix/setup-code.txt`, im Container
   `/data/setup-code.txt`). Die Unraid-Konsole des Containers kann die Datei nicht lesen (der Container läuft ohne
   Root-Rechte); nimm das Log oder die Host-Shell. Nach dem Anlegen des Kontos löscht Klarix die Datei, ein alter
   Log-Eintrag ist dann wertlos.

Klarix legt alle Tabellen beim ersten Start selbst an. Geheimnisse (JWT-Secret, Verschlüsselungsschlüssel)
erzeugt der Container selbst, du musst sie nirgends eintragen.

## Umstieg von Fluxo

Klarix hieß bis zu diesem Update Fluxo. Eine bestehende Installation läuft nach dem Update mit ihren Daten weiter. Nicht aus der
Vorlage neu anlegen: ein neu angelegter Container bekäme den Standard-Datenordner `/mnt/user/appdata/klarix`, der leer ist, und
würde neue Schlüssel erzeugen. Dann wären gespeicherte Bankzugangsdaten und Authenticator-Einträge nicht mehr lesbar.

1. Sichere vorher die Datenbank (`pg_dump`) und kopiere den Datenordner (z. B. `/mnt/user/appdata/fluxo`).
2. Bearbeite den **bestehenden** Container (Docker-Tab, **Edit**) und ändere nur das Feld **Repository** auf
   `ghcr.io/sushiflux/klarix:latest` (oder `:beta` / `:nightly`, wie bisher).
3. Lass **App Data** (Datenordner), den Datenbanknamen und alle anderen Felder unverändert. Der Datenordner heißt weiter `fluxo`;
   die Datei `fluxo_secrets.env` darin bleibt gültig, Klarix liest sie weiter und legt keine neue an. Auch die Datenbank
   heißt weiter `fluxo`.
4. Setze **Allowed Hosts** (und hinter einem Reverse Proxy **Trusted Proxies**), wenn du Klarix über einen Namen aufrufst, und übernimm
   die Härtungsparameter aus dem Template (Abschnitt Härtung) in die **Extra Parameters**.
5. **Apply**. Beim ersten Start migriert Klarix die Datenbank selbst. Danach ist ein Zurück auf die alte Version nur mit der
   Datenbanksicherung aus Schritt 1 möglich.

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
nur `/data`. Verändere diese Parameter nur, wenn du weißt, warum.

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
