# Fluxo – Installer (Windows Server, IIS)

## Für Kunden

1. `fluxo-setup-<Version>-server.exe` von der GitHub-Release-Seite laden. Neben der Datei liegt
   `fluxo-setup-<Version>-server.exe.sha256`. Prüfe die Datei damit:

   ```powershell
   (Get-FileHash .\fluxo-setup-<Version>-server.exe -Algorithm SHA256).Hash.ToLower()
   ```

   Der Wert muss mit dem in der `.sha256`-Datei übereinstimmen.
2. Die Datei **als Administrator** ausführen und den Assistenten durchgehen:
   - Installationsverzeichnis (Standard: `C:\inetpub\fluxo`)
   - Hostname oder IP des Servers (Standard: Computername). Der Name wird in `ALLOWED_HOSTS` eingetragen; die
     IP-Adresse des Servers und `localhost` funktionieren immer, jeder andere Name nur, wenn er dort steht.
   - **Port** (Standard: **8080**, gültig 1024-65535). Der Installer testet den Port mit einem echten
     Bindeversuch. Ist er belegt, zeigt ein Fenster das belegende Programm (mit PID) und schlägt einen freien
     Port vor, du kannst auch einen anderen eingeben.
   - PostgreSQL-Verbindung (Host, Port, Datenbankname, Benutzer, Passwort). Fluxo unterstützt nur PostgreSQL
     (Version 18 oder 19, empfohlen 19).
3. Fertig. Fluxo ist unter `http://<hostname>:<Port>` erreichbar. Es gibt kein Standardkonto. Das erste
   Administratorkonto legst du mit dem **Setup-Code** an: Fluxo schreibt ihn beim ersten Start in die Datei
   `<Installationsverzeichnis>\fluxo-data\setup-code.txt` (mit eingeschränkten Zugriffsrechten). Der
   Code steht nicht im Log. Nach dem Anlegen des Kontos löscht Fluxo die Datei.

Der Installer erledigt automatisch:

- IIS aktivieren (falls nicht vorhanden)
- ASP.NET Core 11 Hosting Bundle von Microsoft herunterladen und installieren (nur mit gültiger
  Microsoft-Signatur der Datei). Der Installer prüft das IIS-Modul und die ASP.NET Core Laufzeit 11 getrennt und nennt im
  Schritt „Vorbereitung“ und im Setup-Log, was fehlt. Ein Hosting Bundle einer älteren Version (z. B. 10) reicht für Fluxo nicht:
  es wird dann das Bundle 11 nachinstalliert (Handarbeit nur nötig, wenn der Download scheitert:
  https://dotnet.microsoft.com/download/dotnet/11.0)
- Dateien kopieren, JWT-Secret und Verschlüsselungsschlüssel zufällig erzeugen (kryptografischer
  Zufallsgenerator; schlägt das fehl, wird nichts installiert)
- IIS-Site und App-Pool `Fluxo` anlegen
- IIS absichern: kein eigener `Server`-Header, Anfragen größer als 1 MiB werden abgewiesen (`web.config` im
  Ordner `fluxo-backend`)
- Berechtigungen setzen: Programmordner nur lesbar, `fluxo-backend\logs` und `fluxo-data` beschreibbar,
  `appsettings.Production.json` nur für SYSTEM, Administratoren und den App-Pool lesbar

**Internetverbindung auf dem Zielserver** ist erforderlich, damit der Installer das Hosting Bundle laden kann.
Ein bereits installiertes Hosting Bundle wird nicht erneut geladen.

Daten (Schlüssel, Modelle) liegen in `<Installationsverzeichnis>\fluxo-data` und werden beim Deinstallieren
nicht gelöscht. Die Datenbank bleibt ebenfalls erhalten.

### Update

Den neuen Installer über die bestehende Installation ausführen. Datenbankverbindung, Port, JWT-Secret und
Verschlüsselungsschlüssel werden übernommen. Mache vorher eine Sicherung der Datenbank.

Steht in der bisherigen Installation ein unsicherer Schlüssel (zu kurz oder ein Platzhalter aus einer älteren
Version), erzeugt der Installer neue Schlüssel. Der bisherige Verschlüsselungsschlüssel wird als
`Encryption.PreviousKey` eingetragen, Fluxo verschlüsselt gespeicherte Bankzugangsdaten beim nächsten Start damit
um; Anmeldungen müssen einmal neu erfolgen. Die Namen aus `ALLOWED_HOSTS` bleiben erhalten.

### Update-Prüfung und ausgehende Verbindungen

Fluxo prüft regelmäßig, ob eine neuere Version erscheint, und zeigt Administratoren einen Hinweis. Dafür braucht
der Server ausgehend **HTTPS (Port 443) zu `api.github.com`**; es werden keine Daten deiner Installation
gesendet. In abgeschotteten Netzen schaltest du die Prüfung in den Admin-Einstellungen aus (Schalter für die
Update-Prüfung), dann entsteht gar keine Verbindung.

Weitere Einstellungen stehen in `<Installationsverzeichnis>\fluxo-backend\appsettings.Production.json`
(nach einer Änderung die Site `Fluxo` im IIS-Manager neu starten). Der Installer setzt sie selbst:

| Schlüssel | Bedeutung |
|---|---|
| `ALLOWED_HOSTS` | Hostnamen, unter denen Fluxo erreichbar ist (kommagetrennt, `*.example.com` erlaubt Unterdomänen). Weitere Namen hier eintragen. |
| `Encryption.PreviousKey` | nur nach einem Schlüsselwechsel (siehe Update oben); sonst fehlt der Eintrag |
| `UPDATE_REPOSITORY`, `UPDATE_API_BASE` | optional: anderes Repository (`Eigentümer/Name`) oder anderer HTTPS-Spiegel für die Update-Prüfung; normalerweise nicht gesetzt |

`TRUSTED_PROXIES` brauchst du auf IIS nicht, solange kein Reverse Proxy davorsteht. Mit einem Reverse Proxy trägst
du dessen IP oder Netz dort ein, sonst ignoriert Fluxo `X-Forwarded-For` und `X-Forwarded-Proto`.

### Stille Installation (ohne Bildschirm)

```powershell
.\fluxo-setup-<Version>-server.exe /VERYSILENT /SUPPRESSMSGBOXES /LOG="C:\Temp\fluxo-setup.log" `
  /HOST=server01 /PORT=8080 /DBHOST=db01 /DBPORT=5432 /DBNAME=fluxo /DBUSER=fluxo_user /DBPASSWORD=<Passwort>
```

Bei einem Update genügen die Schalter, die du ändern willst. Ist der Port belegt, bricht das Setup ab und
schreibt eine vollständige Zeile (`FLUXO-PORT-TAKEN`, Port, belegendes Programm, Vorschlag) in das Setup-Log.

### Fehler melden

Jeder Fehler erscheint in einem Fenster mit **Kopieren**-Knopf (Meldung, Details, Fehlercode, Version, Zeit).
Dieselbe Meldung steht im Setup-Log.

### Deinstallation

Systemsteuerung, Programme, Fluxo deinstallieren (IIS-Site und App-Pool werden entfernt, Datenbank und
`fluxo-data` bleiben erhalten).

## Für Entwickler

Der Installer entsteht in der CI (`.github/workflows/release.yml`, Job *Windows Server installer*) bei jedem
Tag, dessen `platform:`-Zeile `windows-server` oder `all` enthält. Lokal:

```powershell
# 1. Frontend bauen
npm ci --prefix frontend
npm run build --prefix frontend

# 2. Backend veröffentlichen und Frontend sowie Begleitdateien ablegen
dotnet publish backend/Fluxo.Api.csproj -c Release -o deploy/windows_server/publish/backend
node .github/scripts/check-publish-output.ts deploy/windows_server/publish/backend
robocopy frontend\dist deploy\windows_server\publish\frontend /E
foreach ($f in 'version.txt','CHANGELOG.md','CHANGELOG.beta.md','CHANGELOG.nightly.md','THIRD-PARTY-NOTICES.md') {
  Copy-Item $f deploy\windows_server\publish\backend
}

# 3. Installer kompilieren (Inno Setup 7, https://jrsoftware.org/isinfo.php; die CI nutzt 7.1.1)
iscc deploy\windows_server\fluxo-setup.iss
```

Version, Kanal und Dateiname kommen aus den Umgebungsvariablen `FLUXO_VERSION`, `FLUXO_CHANNEL`,
`FLUXO_FILE_VERSION`, `FLUXO_VERSION_INFO`; ohne sie nimmt das Skript `version.txt` und den Kanal `dev`
(siehe Kopf von `fluxo-setup.iss`). Ergebnis: `deploy/windows_server/output/fluxo-setup-<Version>-server.exe`.

Die Bilder des Assistenten und das Icon entstehen aus `branding/` mit
`deploy/windows_server/assets/build-assets.ps1` (nur nötig, wenn sich das Logo ändert).

### Datenbank

Fluxo läuft nur mit PostgreSQL (18 oder 19).

**Hinweis für Administratoren, die bisher SQL Server genutzt haben:** SQL Server wird nicht mehr unterstützt, Fluxo läuft nur noch
mit PostgreSQL. Eine Installation, in der noch `DB_PROVIDER=mssql` oder `DB_PROVIDER=sqlserver` gesetzt ist, bricht beim Start mit
der Zeile `Start abgebrochen: SQL Server wird nicht mehr unterstützt ...` ab und startet nicht stillschweigend mit etwas anderem
(ebenso jeder andere unbekannte Wert von `DB_PROVIDER`). Es gibt keine automatische Umwandlung: die Daten vor dem Update nach
PostgreSQL übertragen, danach `DB_PROVIDER` dort entfernen oder auf `postgres` setzen, wo du es gesetzt hattest (z. B. `appsettings.Production.json` oder eine
Umgebungsvariable des IIS-App-Pools), und Host, Benutzer und Passwort der PostgreSQL-Datenbank eintragen.

Die CI prüft die Veröffentlichungsordner und das Image mit `.github/scripts/check-publish-output.ts` und schlägt fehl, sobald
die proprietären Microsoft-SqlClient-/Azure-Dateien (ihre Lizenz erlaubt keine Weitergabe in dieser Form) darin auftauchen.

### Signierung

Die CI signiert Installer und Deinstallationsprogramm, wenn die Secrets `WINDOWS_SIGN_PFX_BASE64` (PFX als
Base64) und `WINDOWS_SIGN_PFX_PASSWORD` gesetzt sind. Ohne Zertifikat bricht ein Release ab, solange die
Repository-Variable `ALLOW_UNSIGNED_INSTALLER` nicht bewusst auf `true` steht. Nightly und Beta ohne
Zertifikat laufen mit Warnung (Windows SmartScreen warnt dann beim Start).
