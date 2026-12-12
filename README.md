# ZammadDesk

Windows-Desktop-Client (C# / WinForms, .NET 8) für Zammad. Nach der Anmeldung sieht man sofort alle
**mir zugewiesenen Tickets**, gruppiert nach Priorität, ohne das Zammad-Ordnergeklicke.

## Funktionen

| Anforderung | Umsetzung |
|---|---|
| Anmeldung | wahlweise **persönlicher Token** oder **WebLogin** (normale Zammad-Loginseite im eingebetteten Browser). Die Anmeldung wird gemerkt, ab dem zweiten Start geht es automatisch. „Abmelden“ löscht sie wieder |
| Übersicht nach Priorität | Gruppen „Priorität 4 – hoch“ … „Priorität 1 – niedrig“, jede Gruppe einklappbar |
| Spalten | Nr., Kunde, Betreff, Status, **letzte interne Notiz** |
| Status inkl. Zeitpunkt | Neu, Offen, Warten auf Kunde, Warten auf Erinnerung ⏰, Warten auf Schließen ⏰, **Terminiert** ⏰ |
| Terminiert | eigener Status mit Termin; im Ticket als orangefarbener Hinweis „📅 Termin: …“ sichtbar; in der Übersicht eigener Block (standardmäßig eingeklappt) |
| Eigene Ordner | „＋ Neuer Ordner“, Umbenennen/Löschen per Rechtsklick, Tickets per **Drag & Drop** hineinziehen (auf „Alle meine Tickets“ ziehen = aus Ordner nehmen) |
| Tabs | Doppelklick/Enter öffnet das Ticket in einem eigenen Tab; mehrere parallel; schließen per ✕, Mittelklick oder Strg+W |
| Ticketansicht | Verlauf wie in Zammad (interne Notizen gelb), neue interne Notiz, Statuswechsel |
| Kundeninfos | rechts: Kundenname, Ansprechpartner, Kundennummer, E-Mail, Telefon. Fehlende Felder gelb markiert und selbst ausfüllbar |
| VMS-Button | neben der Kundennummer: öffnet das FileMaker-VMS direkt beim Kunden |
| Geschlossene Tickets | landen automatisch in „🗄 Geschlossene Tickets“, ganz unten mit Abstand zu den anderen Ordnern |
| Extras | Suche, Auto-Aktualisierung, Windows-Benachrichtigung bei fälliger Erinnerung und kurz vor einem Termin |

**Demo-Modus:** Im Login-Fenster „Demo-Modus“ anhaken, dann läuft alles mit Testdaten, ganz ohne API.
So kann man die App der Geschäftsleitung zeigen, bevor der API-Zugang freigegeben ist.

## Starten / als .exe auf den Desktop

Voraussetzung: **.NET 8 SDK** (https://dotnet.microsoft.com/download/dotnet/8.0 → SDK, Windows x64) und die
**Microsoft Edge WebView2 Runtime** für den WebLogin (bei Windows 10/11 normalerweise schon vorhanden).

**Einfachster Weg:** im Projektordner doppelt auf **`ZammadDesk-erstellen.cmd`** klicken. Das Skript
- baut eine einzelne `ZammadDesk.exe` in den Unterordner `Ausgabe` (läuft ohne installiertes .NET),
- legt eine Verknüpfung **ZammadDesk** auf dem Desktop an.

Nach Code-Änderungen das Skript einfach erneut ausführen.

Zum Ausprobieren ohne .exe: PowerShell im Projektordner öffnen und `dotnet run` eingeben.
Alternativ in Visual Studio 2022 `ZammadDesk.csproj` öffnen und F5 drücken.

**Für Kollegen:** den Ordner `Ausgabe` weitergeben (`ZammadDesk.exe` + `appsettings.json`).

## Anmeldung

Im Anmeldefenster gibt es zwei Wege:

| | Mit Token anmelden | 🌐 WebLogin |
|---|---|---|
| Wie | persönlichen Token einfügen | normale Zammad-Loginseite in einem Browserfenster, inkl. Zwei-Faktor |
| Einmalige Einrichtung | Token in Zammad erstellen (siehe unten) | keine |
| Gemerkt wird | Token, verschlüsselt (DPAPI) | Browser-Sitzung (`%AppData%\ZammadDesk\WebView2`), in Zammad „Angemeldet bleiben“ anhaken |
| Läuft ab | nie, außer er wird widerrufen | wenn Zammad die Sitzung beendet → neu anmelden |

Beim WebLogin sieht die App das Passwort nie. Sie übernimmt nach der Anmeldung die Sitzungs-Cookies und
fragt dieselben Schnittstellen ab wie die Zammad-Weboberfläche (inkl. CSRF-Token für Änderungen).
**Vor dem Einsatz mit echten Daten bitte mit IT bzw. Geschäftsleitung abstimmen.**

## Token einrichten (jeder Mitarbeiter, einmalig)

1. Zammad im Browser öffnen → Profilbild → **Profil** → **Token-Zugriff**
2. „Neuen persönlichen Zugriffstoken erstellen“, Name z. B. `ZammadDesk`, Berechtigung **`ticket.agent`**
3. Token kopieren, in ZammadDesk einfügen, „Token auf diesem PC merken“ angehakt lassen → Anmelden

Der Link „Wie bekomme ich einen Token?“ im Login-Fenster erklärt das und öffnet die Seite direkt.

- Der Token wird mit Windows-DPAPI verschlüsselt unter `%AppData%\ZammadDesk\zugang.json` gespeichert und lässt sich
  nur vom selben Windows-Benutzer auf demselben PC entschlüsseln.
- Alle Aktionen laufen mit den Rechten des Mitarbeiters und erscheinen in Zammad unter seinem Namen.
- Ist der Token ungültig oder widerrufen, erscheint beim Start wieder das Login-Fenster.
- Funktioniert auch mit aktivierter Zwei-Faktor-Anmeldung.

## Konfiguration (`appsettings.json`)

```json
{
  "ZammadUrl": "https://zammad.firma.local",
  "CustomerNumberField": "kundennummer",
  "VmsUrlTemplate": "fmp://filemaker-server.local/VMS?script=KundeOeffnen&param={0}",
  "RefreshSeconds": 120,
  "AppointmentWarningMinutes": 15,
  "States": { "Neu": "new", "Offen": "open", "WartenAufKunde": "warten auf kunde",
              "WartenAufErinnerung": "pending reminder", "WartenAufSchliessen": "pending close",
              "Terminiert": "terminiert", "Geschlossen": "closed" }
}
```

`States` ordnet die App-Status den **exakten Statusnamen in Zammad** zu. Die Namen bitte mit
`GET /api/v1/ticket_states` abgleichen, denn eure Installation hat vermutlich eigene Bezeichnungen.

## Was in Zammad eingerichtet werden muss (Admin)

1. **Token-Zugriff für Agenten:** Die Agenten-Rolle braucht die Berechtigung
   `user_preferences.access_token` (ist in der Standard-Agentenrolle meist schon enthalten, sonst einmalig unter
   *Admin → Rollen → Agent* anhaken). Mehr ist auf Admin-Seite nicht nötig. Es gibt keinen technischen Sammel-Account,
   und der Schalter „API Passwort-Zugriff“ kann aus bleiben.
2. **Neuer Status „terminiert“:** als Status vom Typ **„pending reminder“** (warten auf Erinnerung) anlegen.
   Je nach Zammad-Version geht das über die Admin-Oberfläche (*Tickets → Status*) oder per API:
   ```
   POST /api/v1/ticket_states
   { "name": "terminiert", "state_type_id": <ID von "pending reminder">, "active": true }
   ```
   Vorteil: Der Termin wird im Zammad-Feld `pending_time` gespeichert. Damit ist er **auch in der
   normalen Zammad-Weboberfläche** sichtbar, und Zammad erinnert zum Termin selbst.
3. **Kundennummer:** falls noch nicht vorhanden, in der *Objektverwaltung* ein Feld `kundennummer`
   am Benutzer oder an der Organisation anlegen (die App prüft beides). Fehlt der Wert, trägt man ihn
   in der App ein (lokal gespeichert).

## VMS (FileMaker) öffnen

Der Button ruft eine `fmp://`-URL auf, z. B.
`fmp://filemaker-server.local/VMS?script=KundeOeffnen&param=10234`.

Im VMS wird dafür benötigt:
- ein Skript **„KundeOeffnen“**: `Gehe zu Layout [Kunden]` → `Ergebnismenge suchen [Kundennummer = Get(ScriptParameter)]`
- das erweiterte Zugriffsrecht **`fmurlscript`** („Ausführung von FileMaker-Skripten durch URL zulassen“) für die Benutzerkonten.

Wenn das VMS schon geöffnet ist, kann statt des Servernamens `$` verwendet werden (`fmp://$/VMS?...`).

## Wo was gespeichert wird

- **In Zammad:** Status, Termin/Erinnerungszeit, interne Notizen
- **Lokal pro Benutzer** (`%AppData%\ZammadDesk\<login>.json`): eigene Ordner, welche Tickets darin liegen,
  ergänzte Kundendaten, eingeklappte Gruppen. Zammad kennt keine persönlichen Ordner, daher lokal.

## Aufbau des Codes

```
Program.cs                  Start: Login → Hauptfenster
Models/Models.cs            Ticket, Article, Customer, StateKind
Services/ITicketService.cs  Schnittstelle zur Datenquelle
Services/ZammadTicketService.cs  echte Zammad-REST-API
Services/MockTicketService.cs    Testdaten (Demo-Modus)
Services/LocalStore.cs      Ordner + Kundendaten-Ergänzungen (JSON)
Services/CredentialStore.cs merkt die Anmeldung (Token verschlüsselt per DPAPI bzw. WebLogin)
Services/VmsLauncher.cs     FileMaker-Aufruf
UI/LoginForm.cs             Anmeldefenster (Token / WebLogin / Demo)
UI/WebLoginForm.cs          Zammad-Loginseite im eingebetteten Browser (WebView2)
ZammadDesk-erstellen.cmd    baut die .exe + Desktop-Verknüpfung
UI/MainForm.cs              Ordnerleiste, Übersicht, Tabs, Erinnerungen
UI/TicketView.cs            Einzelticket: Verlauf, Notiz, Status, Kunde
```

## Verwendete Zammad-API-Aufrufe

| Zweck | Endpoint |
|---|---|
| Anmeldung / eigener Benutzer | `GET /api/v1/users/me` |
| Status- und Prioritätsliste | `GET /api/v1/ticket_states`, `GET /api/v1/ticket_priorities` |
| Meine Tickets | `GET /api/v1/tickets/search?query=owner_id:<ich>&expand=true` |
| Verlauf / Notizen | `GET /api/v1/ticket_articles/by_ticket/<id>` |
| Interne Notiz anlegen | `POST /api/v1/ticket_articles` (`type: note, internal: true`) |
| Status + Zeitpunkt setzen | `PUT /api/v1/tickets/<id>` (`state_id`, `pending_time`) |
| Kunde / Firma | `GET /api/v1/users/<id>`, `GET /api/v1/organizations/<id>` |

## Offene Punkte / Ideen für später

- Mit echter API testen (Statusnamen, Prioritätsnamen „1 niedrig“ … „4 hoch“, Feldname Kundennummer).
- Die Ticketsuche setzt Elasticsearch in Zammad voraus (Standard). Ohne Elasticsearch muss die Abfrage angepasst werden.
- Ordner könnten statt lokal auch als Zammad-Tags gespeichert werden (dann geräteübergreifend).
- Ergänzte Kundendaten optional direkt nach Zammad zurückschreiben (benötigt Admin-/Kundenverwaltungsrechte).
- Ticketverlauf mit WebView2 statt des alten WebBrowser-Controls darstellen.
