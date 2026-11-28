# Version 2.1: Was sich geändert hat

***Deutsch** · [English](17-version-2-1.md)*

*Letzte Aktualisierung: 2026-11-28*

**Version 2.1 bringt zurück, worum es bei Geef geht: Ein Text wird in Prüfrunden besser.** Version 2.0 schrieb einen Text einmal,
prüfte ihn einmal und korrigierte ihn höchstens einmal. Version 2.1 plant zuerst, lässt jeden Text von mehreren getrennten
Prüfungen lesen, überarbeitet ihn dort, wo sie etwas Änderungswürdiges finden, prüft erneut und endet mit einem Lektorat der
Formulierungen, das typische KI-Wendungen entfernt. Das ist der Weg jedes Textes, kein Häkchen zum Ankreuzen.

> **Du suchst Version 1, die Version mit den einstellbaren Crews, zum Beispiel aus einem Artikel?**
> **→ [Version 1 ansehen](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0)** (Tag `v1.0.0`) ·
> [Release v1.0.0](https://github.com/chr0mcom/geef-atelier/releases/tag/v1.0.0) ·
> [was sich von Version 1 zu Version 2 geändert hat](16-version-2_de.md)

Version 2.1 bringt die Crews aus Version 1 nicht zurück. Es gibt weiterhin einen Schreibweg, für alle gleich, und nichts
zusammenzustellen. Die Entscheidung hinter dieser Seite ist
[D-093](05-decisions-log_de.md#d-093--prüfrunden-mit-beratern-und-abschluss-lektorat-sind-der-standardweg-2026-11-28).

## Auf einen Blick

| | Version 2.0 | Version 2.1 |
|---|---|---|
| Vor dem Schreiben | höchstens drei Fragen | höchstens drei Fragen, dann ein **Plan**: was der Text erfüllen muss |
| Wer schreibt | ein Schreiber | derselbe Schreiber |
| Wer prüft | Regeln ohne KI und eine Faktenprüfung, die nur berichtete | vier getrennte Prüfungen: Regeln ohne KI, die Faktenprüfung, eine Prüfung deiner Vorgaben und des Zwecks, ein kritischer Erstleser |
| Berater | keine | zwei: einer plant vor dem ersten Entwurf, einer entscheidet vor jeder Überarbeitung, was zu ändern ist |
| Wiederholungen | höchstens eine Korrektur, im Auslieferungszustand nur bei einer verletzten festen Regel | Prüfrunden: überarbeiten, erneut prüfen, den besseren Entwurf behalten; höchstens vier Entwürfe |
| Welchen Entwurf du bekommst | den ersten oder seine eine Korrektur | von bis zu vier Entwürfen den, den die Prüfungen für den besten hielten |
| Letzter Schritt | keiner | ein **Abschluss-Lektorat** über den ganzen Text, verglichen mit dem geprüften Text |
| Dienste, die du brauchst | Claude Code und OpenAI Codex | dieselben und ein OpenRouter-Schlüssel mit Guthaben für das Abschluss-Lektorat |
| Dauer eines kurzen Textes | Minuten | meist 2 bis 10 Minuten |
| Einen fertigen Text ändern | derselbe Weg wie ein neuer Text in 2.0 | dieselben Prüfrunden und das Abschluss-Lektorat |

## So entsteht ein Text jetzt

```mermaid
flowchart LR
    A["Auftrag<br/>(+ Dateien)"] --> B["Höchstens 3<br/>Fragen"]
    B --> P["Planungsberater:<br/>was der Text erfüllen muss"]
    P --> W["Schreiber"]
    W --> C["Vier getrennte Prüfungen"]
    C -- "etwas zu ändern" --> E["Redaktionsberater:<br/>was ändern, was behalten"]
    E --> W
    C -- "nichts offen<br/>oder eine Grenze erreicht" --> S["Abschluss-Lektorat,<br/>verglichen mit dem geprüften Text"]
    S --> R["Text, was geprüft wurde,<br/>offene Punkte, Annahmen"]
```

### Wer was tut

Die Oberfläche ist englisch; die mittlere Spalte nennt die Namen, wie sie dort stehen.

| Rolle | Name auf der Seite | Was sie tut |
|---|---|---|
| Planungsberater | Planning | Liest deinen Auftrag, deine Antworten und deine Dateien, bevor etwas geschrieben wird, und hält fest, was der Text erfüllen muss: die Punkte, die du ausdrücklich verlangt hast, Punkte, die aus der Textsorte folgen, Leser, Zweck, Risiken und Rat. |
| Schreiber | Writer | Schreibt mit diesem Plan den ersten Entwurf und später die Überarbeitungen. Es ist derselbe Schreiber wie in Version 2.0. |
| Prüfung ohne KI | Automatic checks | Feste Regeln aus deinem Auftrag, etwa Länge, Sprache, Lücken, Überschriften, Wörter, die vorkommen oder fehlen sollen. |
| Faktenprüfung | Fact check | Ein KI-Modell vergleicht die Fakten im Text mit deinem Auftrag, deinen Antworten und deinen Dateien und listet Stellen, die es dort nicht findet. |
| Prüfung des Auftrags | Your rules and the purpose | Ein KI-Modell prüft, ob der Text tut, was du verlangt hast, und seinen Zweck erfüllt. Bei längeren Texten prüft es auch, ob das Material abgedeckt ist. |
| Erstleser | A critical first reader | Ein KI-Modell liest den Text wie die Person, für die er ist, und sagt, was im Weg steht. |
| Redaktionsberater | Revision plan | Macht aus den Punkten der Prüfungen einen Plan für den Schreiber: was ändern, was behalten, welche Hinweise weglassen und warum. |
| Lektor | Final style edit | Kimi K3.1 Pro über OpenRouter überarbeitet die Formulierungen des geprüften Textes. |
| Wächter des Lektorats | Checks of the final edit, Comparison with the checked text | Regeln im Code und ein KI-Modell vergleichen den lektorierten Text mit dem geprüften. |

Die Modelle aller Rollen außer dem Lektor kommen wie bisher aus der Modellmatrix; die beiden Berater nutzen die stärkeren Modelle.
Fällt das Modell einer Rolle aus, wird in der Regel einmal ein Modell eines anderen Anbieters versucht, nie eines, das je Anfrage
bezahlt wird.

Drei Regeln halten Berater und Prüfungen an ihrem Platz:

- **Der Planungsberater kann nicht ändern, was du verlangt hast.** Er darf keine Formulierungen vorschlagen und nichts ändern,
  abschwächen oder umdeuten, was du verlangt hast. Ein Punkt gilt nur dann als „von dir verlangt“, wenn der Code sein Zitat in
  deinem Auftrag, deinen Antworten oder deinen Dateien findet. Punkte, die nur aus der Textsorte folgen, halten einen Text nie
  allein auf. Eine Länge in Minuten oder Seiten rechnet der Code in eine Spanne von Wörtern um, und das Ergebnis nennt diese
  Annahme.
- **Keine Prüfung muss etwas finden.** Eine Prüfung, die nicht abgeschlossen werden konnte, wird so genannt und zählt nie als
  Befund. Jedes Zitat eines KI-Modells sucht der Code im Text; ein Hinweis, dessen Zitat dort nicht steht, wird gezählt und nie
  weitergegeben.
- **Der Redaktionsberater kann einen blockierenden Punkt nicht wegwischen.** Hält er einen solchen Punkt für falsch, bekommt der
  Schreiber den Auftrag, erst zu prüfen und die Stelle nur stehen zu lassen, wenn der Punkt schon erfüllt ist.

Fällt der Planungsberater aus, wird der Text gegen die Regeln geprüft, die in deinem Auftrag gefunden wurden, und das Ergebnis
sagt das. Kein Ausfall eines Beraters kostet dich den Text.

### Eine Runde

1. Die vier Prüfungen lesen den Entwurf gleichzeitig.
2. Ist etwas änderungswürdig, schreibt der Redaktionsberater den Plan. Stellen, bei denen die Faktenprüfung sicher ist, dass
   nichts sie deckt, gehen je einmal an den Schreiber, gleich was der Plan sagt: Der Schreiber lässt eine Stelle stehen, die dein
   Auftrag oder deine Dateien stützen, und streicht sie sonst oder lässt eine Lücke in [Klammern].
3. Der Schreiber überarbeitet. Hat ein neuer Entwurf etwas verschlechtert, das vorher in Ordnung war, kann statt einer vollen
   Überarbeitung eine gezielte Reparatur folgen.
4. Dieselben Prüfungen lesen den neuen Entwurf und sagen zu jedem früheren Punkt, ob er behoben ist, noch dasteht oder neu ist.
5. Die Annahmeregel entscheidet, ob der neue Entwurf den bisher besten ersetzt.

Ein erster Entwurf ohne Änderungswürdiges geht direkt ins Abschluss-Lektorat. Eine Überarbeitung nur wegen Hinweisen gibt es
höchstens einmal, und nur, wenn der Redaktionsberater eine Änderung plant; kleine Hinweise allein lösen keine Überarbeitung aus.

### Wann ein neuer Entwurf angenommen wird

Eine Überarbeitung ist nicht besser, nur weil sie neuer ist. Der neue Entwurf ersetzt den besten nur nach Beleg:

- Ein Entwurf, der einen großen Teil des Textes verloren hat, obwohl niemand einen kürzeren Text verlangte, wird abgelehnt.
- Ein Entwurf, den die Faktenprüfung oder die Prüfung deiner Vorgaben nicht lesen konnte, während sie den besten gelesen haben,
  lässt sich nicht beurteilen und ersetzt ihn nicht.
- Hat eine Prüfung ohne KI vorher bestanden und fällt jetzt durch, oder war ein von dir verlangter Punkt erfüllt und ist jetzt
  verletzt, wird der Entwurf so nicht verwendet und bekommt eine gezielte Reparatur.
- Alles andere wird insgesamt gewogen. Jeder Entwurf bekommt über alle seine Befunde einen Wert: 3 für jede nicht bestandene
  Prüfung ohne KI und jeden verletzten Punkt, den du verlangt hast, 2 für jeden anderen offenen Punkt, der behoben werden muss,
  1 für jede Stelle, die die Faktenprüfung gemeldet hat. Der niedrigere Wert gewinnt, außer der neue Entwurf hat mehr als zwei
  gemeldete Stellen mehr als der beste. Ein Entwurf mit höherem Wert bekommt eine gezielte Reparatur, wenn er etwas behoben
  hat, und wird sonst abgelehnt. Bei gleichem Wert gewinnt der neue Entwurf nur, wenn mindestens ein früherer Punkt als behoben
  bestätigt ist, in den geänderten Stellen nichts Ernstes neu ist und die Faktenprüfung nicht mehr Stellen meldet als vorher.

Du bekommst immer den Entwurf, der nach diesen Regeln der beste ist, nicht den letzten. Die Gewichte sind eine Entscheidung,
kein Messwert.

### Wann die Runden enden

Die Runden enden, wenn nichts mehr offen ist, das behoben werden muss, nach vier geschriebenen Entwürfen, nach zwei abgelehnten
Entwürfen in Folge, wenn eine Überarbeitung nicht geschrieben werden konnte, wenn die Prüfungen zu einem neuen Entwurf nicht
antworten oder wenn eine Grenze für Modellaufrufe, Eingabe oder Zeit erreicht ist. Ein Text, dessen Punkte nicht alle geklärt
sind, wird trotzdem geliefert, mit diesen Punkten als offen. Als erledigt gilt ein Text nur, wenn am gelieferten Entwurf nichts
offen ist, das behoben werden muss oder nicht beurteilt werden konnte, und mindestens zwei der drei Prüfungen durch KI-Modelle
geantwortet haben, darunter die Prüfung deiner Vorgaben.

## Das Abschluss-Lektorat

Nach den Runden geht der **ganze** Text durch ein Lektorat seiner Formulierungen, auch wenn du an einer früheren Version nur einen
Satz geändert hast. Das Modell ist Kimi K3.1 Pro (`moonshotai/kimi-k3.1-pro`) über OpenRouter. Es entfernt Füllsätze, Floskeln und
die Muster, an denen man maschinell geschriebene Texte erkennt. Nie springt ein anderes Modell dafür ein.

Den Prompt für diesen Schritt hat der Betreiber des Projekts geschrieben; er wird wortgetreu verwendet. Er ist Teil dieses
Repositorys:
[`src/Geef.Atelier.Infrastructure/Pipeline/Review/Style/lektorat.de.md`](../src/Geef.Atelier.Infrastructure/Pipeline/Review/Style/lektorat.de.md)
(auf Deutsch; ein Test prüft, dass die Datei unverändert ist). Der Code füllt nur die Textsorte, ein paar feste Auflagen und den
Text selbst ein.

### Schutzvorkehrungen

Ein Lektorat der Formulierungen darf nicht ändern, was der Text sagt. Darüber wachen drei Dinge:

- **Regeln im Code** vergleichen Abschnitt für Abschnitt den geprüften mit dem lektorierten Text: Zahlen nach ihrem Wert, Monats-
  und Wochentagsnamen, Links, E-Mail-Adressen, Platzhalter in [Klammern], Code, zitierte Stellen, Pflichtwörter, Stellen, die
  wörtlich bleiben müssen, die Sprache, Überschriften bei verlangter Gliederung, Zuwachs und starke Kürzung. Am ganzen Text darf
  keine Prüfung ohne KI, die vorher bestanden war, danach durchfallen.
- **Ein Vergleich durch ein KI-Modell** sucht Aussagen, die verändert wurden, dazugekommen oder verloren gegangen sind, und von
  dir verlangte Punkte, die das Lektorat gebrochen hat. Seine Hinweise zählen nur, wenn der Code ihre Zitate findet. Eine
  verlorene Zahl, ein Name, Datum, Schritt, eine Bedingung, Einschränkung, Zusage, Bitte, ein Beispiel, eine Definition oder
  Position ist immer ein Verstoß. Von anderen gestrichenen Aussagen werden höchstens zwei geduldet, und das Ergebnis listet dann
  auf, was nicht mehr im Text steht.
- **Rückfälle.** Ein Abschnitt mit einem Verstoß geht auf die geprüfte Formulierung zurück. Ein Verstoß am ganzen Text oder mehr
  als die Hälfte der Wörter in zurückgenommenen Abschnitten führt zu genau einem zweiten Versuch, der benennt, was schiefging.
  Scheitert auch der am ganzen Text, wird das Lektorat gar nicht verwendet.

Was auch geschieht, du bekommst einen Text. Das Ergebnis sagt, was aus dem Lektorat wurde, und warum:

| Auf der Seite | Bedeutung |
|---|---|
| Used | Die lektorierte Formulierung ist dein Text. Die Zeile nennt die Wörter davor und danach. |
| Used in part | Einige Abschnitte behielten die geprüfte Formulierung, weil das Lektorat dort etwas verändert hat. |
| No change | Das Lektorat gab den Text unverändert zurück. |
| Not used oder Not done | Du hast den geprüften Text bekommen. „Not done“ heißt, das Lektorat wurde gar nicht versucht, „Not used“, es wurde versucht und sein Ergebnis nicht übernommen. Der Grund steht dabei: ausgeschaltet, nicht eingerichtet, kein Guthaben, keine brauchbare Antwort, keine Zeit mehr, es hat verändert, was der Text sagt, oder es ließ sich nicht vergleichen. |

### Ohne OpenRouter-Schlüssel oder ohne Guthaben

Das Abschluss-Lektorat braucht ein OpenRouter-Konto mit Guthaben. Ohne das fällt sonst nichts aus:

- **Kein Schlüssel:** Die Anwendung startet und schreibt eine Warnung ins Protokoll. Jeder Text wird wie beschrieben geplant,
  geschrieben und geprüft und ohne Abschluss-Lektorat geliefert, und jedes Ergebnis sagt, dass dieser Schritt auf diesem Server
  nicht eingerichtet ist.
- **Kein Guthaben:** OpenRouter antwortet, dass das Konto kein Guthaben hat. Atelier versucht es nicht noch einmal, liefert den
  geprüften Text, sagt im Ergebnis, dass der Dienst kein Guthaben mehr hat, und versieht den Text mit der Warnung
  `style.no_credit`. Das Wächterskript `scripts/atelier-watch.sh` meldet den ersten solchen Text.
- **Nachholen:** Ein Text, dem nur dieser Schritt fehlt, kann ihn später bekommen. Veranlassen kann das nur die Person, die den
  Text bestellt hat, auf der Seite des Auftrags, und nur, solange der Schritt auf diesem Server laufen kann. Daraus entsteht eine
  neue Version aus deinem Text.

### Was an OpenRouter geht

Der fertige Text, die Textsorte, ein paar feste Auflagen (etwa eine Länge, Pflichtwörter, Stellen, die bleiben müssen) und bei
einem zweiten Versuch kurze Zeilen darüber, was schiefging. Dein Auftrag, deine Antworten, deine About-me-Angaben und deine
Dateien werden in diesem Schritt **nicht** gesendet; was davon im fertigen Text steht, geht mit dem Text. Jede Anfrage verlangt
von OpenRouter Betreiber ohne Datenspeicherung und ohne Training mit den Daten und nennt die erlaubten Betreiber. Diese Vorgabe
allein schließt nicht jede Art von Speicherung aus: Wer Atelier betreibt, sollte im OpenRouter-Konto zusätzlich „ZDR only“ für
dieses Modell einschalten ([Admin-Leitfaden](14-admin-guide_de.md#das-abschluss-lektorat-openrouter)). Die Datenschutzseite der
Anwendung nennt OpenRouter und was gesendet wird.

## Was es kostet: Zeit und Modellaufrufe

Version 2.1 ist langsamer und braucht mehr Modellaufrufe als Version 2.0. Das ist der Preis der Runden.

- **Modellaufrufe.** Ein Text, der keine Überarbeitung braucht, kommt mit sieben Aufrufen aus: Planung, Schreiben, drei Prüfungen
  durch KI-Modelle, das Lektorat und sein Vergleich. Jede Überarbeitung kostet fünf weitere: den Überarbeitungsplan, das
  Umschreiben und die drei Prüfungen. Ein zweiter Versuch einer Rolle oder ein langer Text, der in mehreren Stücken lektoriert
  wird, kostet mehr. Die Grenze liegt bei 28 Aufrufen je Text, vier davon sind dem Abschluss-Lektorat vorbehalten. Die Fragen vor
  dem Start und das Nachschlagen im Web kommen wie in Version 2.0 hinzu.
- **Zeit.** Ein kurzer Text dauert meist 2 bis 10 Minuten. Ein langer Text mit Dateien kann bis zu etwa einer Stunde dauern; die
  Grenze für einen Text liegt bei 55 Minuten, und eine Überarbeitung beginnt nur, wenn sie noch vor die für das Abschluss-Lektorat
  freigehaltene Zeit passt. Einen vierten Entwurf gibt es deshalb nur, wenn die früheren schnell waren.
- **Geld.** Schreiber, Berater und Prüfungen nutzen wie in Version 2.0 die Konten für Claude Code und OpenAI Codex, die am
  Gateway angemeldet sind. Von den neuen Teilen wird nur das Abschluss-Lektorat je Anfrage abgerechnet, von OpenRouter.

## Was belegt ist und was nicht

Vorsicht mit dem Wort „besser“. Das kann das Projekt heute sagen:

- Ein **kleiner Blindvergleich** an erfundenen Aufgaben fiel **gemischt** aus. Die Prüfrunden halfen dort, wo der erste Entwurf
  eine Längenvorgabe brach oder Aussagen hinzufügte, die nichts deckte. Bei einem werbenden Text, einer Bewerbung, wurde die
  geprüfte Fassung schlechter beurteilt als der erste Entwurf. Einfache Aufgaben zeigten keinen klaren Unterschied.
- Das **zeigt keine allgemeine Verbesserung**.
- Die **geplante Abnahmemessung** mit vorab festgelegter Regel **steht aus**. Wird die Regel verfehlt, werden die Runden
  nachgebessert, nicht entfernt.
- Die Fehlerraten, mit denen die Annahmeregel in einer Simulation getestet wurde, sind Annahmen, keine Messwerte.

Was Tests abdecken: die Regeln als reinen Code (Zitate, der Plan, Befunde, Annahme, das Ende der Runden, die Zeitrechnung, die
Wächter des Lektorats gegen gespeicherte Ausgaben zu erfundenen Texten), den ganzen Weg über die echte Verdrahtung für
angenommene, reparierte und abgelehnte Entwürfe und für jeden Ausfall einer Rolle, und das, was eine Person im Browser sieht.
Tests zeigen, dass die Regeln tun, was sie sagen. Sie zeigen nicht, dass Texte besser werden.

Bekannte Grenzen:

- „Behoben“ beruht auf dem Urteil der Prüfung, die den Punkt erhoben hat. Ein Punkt der Faktenprüfung gilt als erledigt, wenn
  die gemeldete Stelle nicht mehr im Text steht; das belegt nicht, dass der neue Wortlaut stimmt.
- Der Text kann weiterhin falsch sein. Die Faktenprüfung kann etwas übersehen und meldet auch harmlose Sätze.
- Sehr lange Texte, die in mehreren Stücken lektoriert werden, sind weniger getestet als kurze.

## Was du siehst

Im Browser zeigt **What was checked** jetzt den Plan, jede Runde mit jeder Prüfung und ob sie abgeschlossen werden konnte, was
der Schreiber ändern sollte, welchen Entwurf du bekommen hast, Punkte, die offen blieben oder nicht befolgt wurden, und das
Abschluss-Lektorat mit den Wörtern davor und danach. Über MCP liefert `get_order_result` dasselbe als `review`
([Leitfaden für KI-Assistenten](13-ai-assistant-guide_de.md)). Der Leitfaden für Anwender erklärt jede Zeile:
[Was die Prüfungen bedeuten](12-user-guide_de.md#was-die-prüfungen-bedeuten).

## Umstieg von 2.0.0

**Das Update läuft an Ort und Stelle. Nichts wird zurückgesetzt.** Anders als beim Schritt von Version 1 zu Version 2 bleibt die
Datenbank.

1. Sichere die Datenbank ([README](../README_de.md#backup--restore)).
2. Trage den OpenRouter-Schlüssel in `.env` ein: `LLM_OPENROUTER_API_KEY=<dein Schlüssel>`. Die Variable gab es in 2.0.0 schon
   als freiwillige; ab 2.1 braucht das Abschluss-Lektorat sie. Lade im OpenRouter-Konto Guthaben auf und schalte „ZDR only“ für
   dieses Modell ein ([Admin-Leitfaden](14-admin-guide_de.md#das-abschluss-lektorat-openrouter)).
3. Aktualisiere wie gewohnt ([README](../README_de.md#neustart--update)): Code holen, beide Images bauen, erst das Gateway
   starten, dann die Web-App.
4. Beim Start spielt die Web-App eine neue Datenbank-Migration selbst ein. Sie fügt nur fünf leere Spalten in zwei Tabellen
   hinzu; nichts wird gelöscht oder umgeschrieben, und deine Aufträge, Texte und Konten bleiben, wie sie sind.
5. Gib einen kurzen Auftrag auf und sieh dir **What was checked** an: Dort sollten der Plan, die Prüfungen und das
   Abschluss-Lektorat als „Used“ stehen.

Keine weitere Einstellung ist nötig. `docker-compose.yml` hat keine neue Variable, und die MCP-Werkzeuge behalten ihre Namen;
`get_order_result` bekommt das Feld `review` dazu.

## Schalter und Rückweg

Beide neuen Teile sind im Auslieferungszustand eingeschaltet. Es sind Einstellungen des Webdienstes, die beim Start gelesen
werden ([einen Schalter setzen](14-admin-guide_de.md#funktionen-schalten)):

| Einstellung | Ausgeliefert | Was `Off` bewirkt |
|---|---|---|
| `Review:Mode` | `On` | Neue Aufträge gehen den Weg von Version 2.0: ein Schreibaufruf, die Prüfungen ohne Berater, höchstens eine Korrektur, kein Abschluss-Lektorat. |
| `Review:ModeOverrides:<user>` | leer | Dasselbe für eine einzelne Person. |
| `StylePass:Mode` | `On` | Die Prüfrunden bleiben; das Abschluss-Lektorat entfällt, und jedes Ergebnis sagt das. |

Die Grenzen (`Review:MaxVersions` 4, `Review:MaxModelCalls` 28, `Review:RunTimeLimit` 55 Minuten und die übrigen unter `Review:*`
und `StylePass:*`) lassen sich ändern; ein Wert, der nicht funktionieren kann, verhindert den Start mit einer Meldung.

Der Rückweg, in dieser Reihenfolge. Prüfe vor jedem Schritt den aktuellen Zustand: Kein Auftrag wartet oder wird gerade
geschrieben, und das Gateway ist gesund.

1. `StylePass__Mode=Off`: ohne Abschluss-Lektorat.
2. `Review__Mode=Off`: ohne Prüfrunden, wie in Version 2.0.
3. Das Image von Version 2.0.0. Die Datenbank behält ihre zusätzlichen Spalten; das ältere Image läuft darauf und zeigt Texte,
   die mit 2.1 geschrieben wurden, mit ihrem Text und dem Grundbericht.

## Weiterlesen

| Du willst … | Hier entlang |
|---|---|
| es im Browser nutzen | [Leitfaden für Anwender](12-user-guide_de.md) |
| es aus einem KI-Assistenten nutzen | [Leitfaden für KI-Assistenten](13-ai-assistant-guide_de.md) |
| die Schalter, den OpenRouter-Schlüssel und „ZDR only“ setzen | [Leitfaden für die Administration](14-admin-guide_de.md) |
| sehen, wo die Teile im Code liegen | [Leitfaden für Entwickler und Hosts](15-developer-guide_de.md), [Architektur](02-architecture_de.md) |
| jede Regel mit ihrer Begründung lesen | [D-093 im Entscheidungslog](05-decisions-log_de.md#d-093--prüfrunden-mit-beratern-und-abschluss-lektorat-sind-der-standardweg-2026-11-28) |
| wissen, was Version 2.0 geändert hat | [Version 2: Was sich geändert hat](16-version-2_de.md) |
| Version 1 finden | [Tag `v1.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0) |
