#!/usr/bin/env bash
# Wächter für Geef.Atelier: meldet hängende Läufe, Störungen des cli-proxy und ungesunde Container über Telegram.
#
# Gedacht für Cron alle 5 Minuten (Zeile und Betrieb: docs/ops/atelier-watch.md). Prüft:
#   runs            Läufe mit "Status" = 'Running', deren Start ("StartedAt", ersatzweise "CreatedAt") länger als
#                   STUCK_MINUTES (60) zurückliegt. Lesende Abfrage per `docker exec $PG_CONTAINER psql` mit
#                   default_transaction_read_only=on; Benutzer und Datenbank kommen aus der Umgebung des Containers.
#                   "Runs"."Status" ist eine Textspalte (EF speichert den Enum-Namen), deshalb der Vergleich mit 'Running'.
#   proxy           GET $GATEWAY/health des cli-proxy: nicht erreichbar, "status" != ok, "degraded": true oder ein
#                   Backend (ohne Reserve) mit offenem Failover-Breaker ("open_until" gesetzt) bzw. "healthy": false.
#   container-<n>   docker inspect je Container: läuft nicht oder Healthcheck != healthy.
#   Läufe mit Prüfrunden ("CrewTemplateName" = 'reviewed'), eine lesende Abfrage für alle sechs Prüfungen. „Wiederholt“ heißt:
#   die letzten REPEAT_RUNS (3) Läufe tragen alle denselben Befund; bei weniger Läufen ist die Prüfung ok.
#     review-style      die letzten fertigen Läufe (Completed) tragen alle einen Lektorats-Ausfall (style.not_applied,
#                       style.rejected, style.unverified, style.not_configured oder style.no_credit)
#     review-unchanged  die letzten fertigen Läufe: das Lektorat gab den Text unverändert zurück (applied_no_change)
#     review-advisor    die letzten beendeten Läufe (Completed oder Failed) tragen alle advisor.plan_failed
#     review-reviewers  die letzten beendeten Läufe tragen alle review.reviewer_failed
#     style-credit      „Guthaben“, sofort beim ersten Lauf mit style.no_credit; Entwarnung erst, wenn danach ein Lauf das
#                       Lektorat angewendet hat (auch teilweise oder unverändert)
#     Gespeicherte Berichte werden dabei nur für eine feste, kleine Zahl der neuesten Läufe gelesen: je REPEAT_RUNS für die
#     beiden Reihen und für die Entwarnung beim Guthaben höchstens CREDIT_REPORTS (50) Läufe nach dem letzten ohne Guthaben.
#     review-loop       unter den letzten beendeten Läufen hat einer nicht seinen letzten Entwurf geliefert (review.deliveredVersion
#                       < review.versionsWritten) oder endete an der Grenze der Entwürfe bzw. ohne Fortschritt (review.stop MaxVersions
#                       oder NoProgress) mit offenem Pflichtbefund (review.open nicht leer). Gemeldet wird jeder solche Lauf einmal
#                       (Signatur: die volle ID des neuesten betroffenen Laufs), ohne Erinnerung; Entwarnung, wenn keiner der
#                       letzten Läufe mehr betroffen ist. Ein Lauf ohne gespeicherten Bericht zählt nicht, ebenso wenig ein Lauf, der
#                       nur das Abschluss-Lektorat nachholt (er übernimmt die Entwurfszähler seines Vorgängers).
#     review-data       die Abfrage dafür scheitert oder liefert nicht die Kennzeile `#watch-review-ok`; dann bleiben die
#                       sechs Prüfungen unberührt (offene Alarme bleiben offen, nichts wird als ok gewertet)
#
# Drei Ergebnisse je Prüfung: ok, problem und unklar (Status `unknown`). Unklar heißt: Die Daten ließen sich nicht lesen
# (/health liefert HTTP 200, aber kein JSON-Objekt; die DB-Abfrage scheitert oder liefert nicht die Kennzeile `#watch-ok`;
# docker inspect scheitert aus einem anderen Grund als „no such object“ oder liefert etwas Unerwartetes). Unklar wird
# gemeldet und zählt als Problem (Exit 1), beendet aber NIE einen offenen Alarm: Nur ein eindeutiges ok schickt
# „Wieder in Ordnung“. Jeder Prüfpfad startet mit unklar, ein Absturz des Parsers kann also nie als ok durchgehen.
#
# Meldungen nur bei Zustandswechsel: Je Prüfung liegt eine Zustandsdatei in STATE_DIR (Status, Signatur, seit, letzte
# Meldung). Gemeldet wird, wenn ein Problem neu auftritt oder sich seine Signatur ändert (z. B. ein weiterer hängender
# Lauf, ein anderes gestörtes Backend, Wechsel zwischen problem und unklar), frühestens nach REMIND_SECONDS (6 Stunden)
# eine Erinnerung, und einmal „wieder in Ordnung“. Scheitert das Senden, bleibt der alte Zustand stehen und der nächste
# Lauf versucht es erneut.
#
# Zustand nicht speicherbar (volle Platte, Rechte): Jeder Lauf prüft zuerst mit einer Probedatei, ob STATE_DIR
# beschreibbar ist. Scheitert das oder ein einzelnes Schreiben, wird der Fehler geloggt und gezählt, und der Zustand
# geht in die Ersatzablage FALLBACK_DIR (Standard /dev/shm/atelier-watch-<uid>, sonst $TMPDIR bzw. /tmp; Modus 700,
# kein symbolischer Link, eigener Besitzer). Eine Datei dort hat Vorrang vor STATE_DIR; sobald STATE_DIR wieder
# beschreibbar ist, wird sie zurückgeführt. Die eigene Prüfung `state-dir` meldet das Problem einmal (danach wie jede
# andere Prüfung nur Erinnerungen). Ist auch die Ersatzablage nicht beschreibbar, gibt es keinen Zustand über Läufe
# hinweg; dann sendet nur ein Lauf in den ersten WATCH_INTERVAL (300) Sekunden jedes REMIND_SECONDS-Fensters (beim
# Standard 00, 06, 12 und 18 Uhr UTC), also höchstens eine Meldung je Prüfung und Fenster: lieber eine zu wenig als
# eine Flut.
#
# Zahlen aus der Umgebung (STUCK_MINUTES, REPEAT_RUNS, REMIND_SECONDS, WATCH_INTERVAL, WATCH_NOW) und aus Zustandsdateien werden vor jeder Verwendung
# als ganze Zahl geprüft; ungültige Werte fallen mit Warnung im Log auf den Standard zurück und gelangen nie in SQL oder
# in eine Shell-Arithmetik.
#
# Aufruf:  scripts/atelier-watch.sh             (Cron, Log $STATE_DIR/watch.log)
#          DRY_RUN=1 scripts/atelier-watch.sh   prüfen, Meldungen nur ausgeben, nichts senden, keinen Zustand schreiben
# Exit-Code: 0 = alles in Ordnung, 1 = mindestens ein Problem (gemeldet oder schon bekannt), 2 = Lauf nicht möglich.
# Testbar: sourcebar (`main` nur bei direktem Aufruf). Per Umgebung überschreibbar: STATE_DIR, LOG, GATEWAY, PG_CONTAINER,
#          WATCH_CONTAINERS, STUCK_MINUTES, REPEAT_RUNS, REMIND_SECONDS, WATCH_INTERVAL, WATCH_FALLBACK_DIR (Ersatzablage),
#          WATCH_NOW (Epoche, nur für Tests), WATCH_PATH (PATH) und
#          ALARM_CMD (Standard wie beim Selfupdate: `hermes send --to telegram`, Text als letztes Argument).
#          Tests: cli-proxy/tests/test_atelier_watch_script.py (Attrappen für docker, curl und den Melder).
# Geheimnisse: Das Skript liest keine .env und gibt keine Zugangsdaten aus; der Melder holt seine Zugangsdaten selbst.

STATE_DIR=${STATE_DIR:-/srv/backup/atelier-watch}
LOG=${LOG:-$STATE_DIR/watch.log}
GATEWAY=${GATEWAY:-http://localhost:8090}
PG_CONTAINER=${PG_CONTAINER:-geef-atelier-postgres}
WATCH_CONTAINERS=${WATCH_CONTAINERS:-geef-atelier-web geef-atelier-cli-proxy}
STUCK_MINUTES=${STUCK_MINUTES:-60}
REPEAT_RUNS=${REPEAT_RUNS:-3}
CREDIT_REPORTS=50
REMIND_SECONDS=${REMIND_SECONDS:-21600}
ALARM_CMD=${ALARM_CMD:-hermes send --to telegram}
WATCH_INTERVAL=${WATCH_INTERVAL:-300}
FALLBACK_DIR=${WATCH_FALLBACK_DIR:-}

PROBLEMS=0
WRITE_FAILURES=0
STATE_WRITABLE=1
FALLBACK_OK=0

log() { echo "[$(date '+%F %T')] $*"; }
now_epoch() { if [[ ${WATCH_NOW:-} =~ ^[0-9]{1,12}$ ]]; then echo "$WATCH_NOW"; else date +%s; fi; }

# Ganze Zahl > 0 mit höchstens sechs Stellen (verhindert Überlauf und jede Deutung als SQL oder Arithmetik-Ausdruck).
is_positive_int() { [[ $1 =~ ^[1-9][0-9]{0,5}$ ]]; }

validate_settings() {
  if ! is_positive_int "$STUCK_MINUTES"; then
    log "Warnung: STUCK_MINUTES='${STUCK_MINUTES:0:40}' ist keine positive ganze Zahl, nutze 60."
    STUCK_MINUTES=60
  fi
  if ! is_positive_int "$REPEAT_RUNS"; then
    log "Warnung: REPEAT_RUNS='${REPEAT_RUNS:0:40}' ist keine positive ganze Zahl, nutze 3."
    REPEAT_RUNS=3
  fi
  if ! is_positive_int "$REMIND_SECONDS"; then
    log "Warnung: REMIND_SECONDS='${REMIND_SECONDS:0:40}' ist keine positive ganze Zahl, nutze 21600."
    REMIND_SECONDS=21600
  fi
  if ! is_positive_int "$WATCH_INTERVAL"; then
    log "Warnung: WATCH_INTERVAL='${WATCH_INTERVAL:0:40}' ist keine positive ganze Zahl, nutze 300."
    WATCH_INTERVAL=300
  fi
}

send() {
  local text="Geef.Atelier-Wächter $(hostname -s) $(date '+%F %H:%M'): $*" cmd
  if [[ ${DRY_RUN:-0} == 1 ]]; then log "DRY_RUN, Meldung nicht gesendet: $text"; return 0; fi
  read -ra cmd <<< "$ALARM_CMD"
  if "${cmd[@]}" "$text" > /dev/null 2>&1; then log "Meldung gesendet: $*"; return 0; fi
  log "Meldung konnte nicht gesendet werden: $*"
  return 1
}

human_duration() {
  local s=$1
  if (( s >= 3600 )); then echo "$((s / 3600)) h $(((s % 3600) / 60)) min"; else echo "$((s / 60)) min"; fi
}

check_runs() {
  local sql out rc=0
  RESULT_STATUS=unknown; RESULT_SIG=unreadable; RESULT_DETAIL="Ergebnis der Läufe-Abfrage nicht lesbar"
  is_positive_int "$STUCK_MINUTES" || { RESULT_DETAIL="Schwellwert STUCK_MINUTES ungültig, Abfrage nicht ausgeführt"; return; }
  sql="select '#watch-ok' union all (select left(\"Id\"::text, 8) || ' ' || floor(extract(epoch from now() - coalesce(\"StartedAt\", \"CreatedAt\")) / 60)::int
       from \"Runs\" where \"Status\" = 'Running'
       and coalesce(\"StartedAt\", \"CreatedAt\") < now() - interval '$STUCK_MINUTES minutes'
       order by coalesce(\"StartedAt\", \"CreatedAt\"))"
  out=$(docker exec "$PG_CONTAINER" sh -c 'PGOPTIONS="-c default_transaction_read_only=on" psql -X -q -At -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "$1"' sh "$sql" 2>&1) || rc=$?
  if (( rc != 0 )); then
    RESULT_SIG=query-failed
    RESULT_DETAIL="Abfrage der Läufe fehlgeschlagen (Exit $rc): $(head -1 <<< "$out" | cut -c1-200)"
    return
  fi
  if ! grep -qx '#watch-ok' <<< "$out"; then
    RESULT_DETAIL="Ergebnis der Läufe-Abfrage nicht lesbar (Kennzeile fehlt): $(head -1 <<< "$out" | cut -c1-200)"
    return
  fi
  out=$(grep -E '^[0-9a-f]{8} [0-9]+$' <<< "$out")
  if [[ -z $out ]]; then RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="keine hängenden Läufe"; return; fi
  local n list
  n=$(wc -l <<< "$out")
  list=$(awk '{printf "%s%s (%s min)", (NR>1?", ":""), $1, $2}' <<< "$out")
  RESULT_STATUS=problem
  RESULT_SIG=$(awk '{print $1}' <<< "$out" | sort | tr '\n' ' ')
  RESULT_DETAIL="$n Lauf/Läufe länger als $STUCK_MINUTES min im Status Running: $list"
}

# Liest in einer Abfrage, was die Prüfungen zu den Läufen mit Prüfrunden brauchen, nach REVIEW_ROWS. Rückgabe 0 nur bei
# vorhandener Kennzeile; sonst steht in RESULT_* ein unklares Ergebnis für die Prüfung review-data.
load_review_rows() {
  local sql out rc=0 fields reviewed newest
  REVIEW_ROWS=""
  RESULT_STATUS=unknown; RESULT_SIG=unreadable; RESULT_DETAIL="Ergebnis der Abfrage zu den Prüfrunden nicht lesbar"
  is_positive_int "$REPEAT_RUNS" || { RESULT_DETAIL="Schwellwert REPEAT_RUNS ungültig, Abfrage nicht ausgeführt"; return 1; }
  fields="left(r.\"Id\"::text, 8) || '|' || r.\"Status\" || '|' || coalesce(r.\"ReportJson\"::jsonb #>> '{review,style,state}', '-') || '|'
       || coalesce((select string_agg(distinct w.\"Code\", ',') from \"RunWarnings\" w where w.\"RunId\" = r.\"Id\"), '')"
  reviewed="\"CrewTemplateName\" = 'reviewed' and \"CompletedAt\" is not null"
  newest="order by \"CompletedAt\" desc limit $REPEAT_RUNS"
  sql="select '#watch-review-ok'
       union all (select 'ended|' || $fields from (select * from \"Runs\" where $reviewed and \"Status\" in ('Completed', 'Failed') $newest) r
         order by r.\"CompletedAt\" desc)
       union all (select 'done|' || $fields from (select * from \"Runs\" where $reviewed and \"Status\" = 'Completed' $newest) r
         order by r.\"CompletedAt\" desc)
       union all (select 'loop|' || r.\"Id\"::text || '|' || coalesce(r.\"ReportJson\"::jsonb #>> '{review,stop}', '-') || '|'
           || case when exists (select 1 from jsonb_array_elements(case when jsonb_typeof(r.\"ReportJson\"::jsonb #> '{review,rounds}') = 'array'
                then r.\"ReportJson\"::jsonb #> '{review,rounds}' else '[]'::jsonb end) x where x ->> 'kind' <> 'StylePass')
              then coalesce(r.\"ReportJson\"::jsonb #>> '{review,versionsWritten}', '-') else '-' end
           || '|' || coalesce(r.\"ReportJson\"::jsonb #>> '{review,deliveredVersion}', '-')
           || '|' || coalesce(jsonb_array_length(case when jsonb_typeof(r.\"ReportJson\"::jsonb #> '{review,open}') = 'array'
                then r.\"ReportJson\"::jsonb #> '{review,open}' end)::text, '-')
         from (select * from \"Runs\" where $reviewed and \"Status\" in ('Completed', 'Failed') $newest) r order by r.\"CompletedAt\" desc)
       union all (select 'credit|' || left(c.\"Id\"::text, 8) || '|' || case when exists (select 1 from (select \"ReportJson\" from \"Runs\"
             where $reviewed and \"CompletedAt\" > c.\"CompletedAt\" order by \"CompletedAt\" desc limit $CREDIT_REPORTS) later
           where later.\"ReportJson\"::jsonb #>> '{review,style,state}' in ('Applied', 'PartlyApplied', 'AppliedNoChange'))
         then 'applied' else 'no_credit' end
         from (select r.\"Id\", r.\"CompletedAt\" from \"RunWarnings\" w join \"Runs\" r on r.\"Id\" = w.\"RunId\"
           where w.\"Code\" = 'style.no_credit' and r.\"CrewTemplateName\" = 'reviewed' and r.\"CompletedAt\" is not null
           order by r.\"CompletedAt\" desc limit 1) c)"
  out=$(docker exec "$PG_CONTAINER" sh -c 'PGOPTIONS="-c default_transaction_read_only=on" psql -X -q -At -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "$1"' sh "$sql" 2>&1) || rc=$?
  if (( rc != 0 )); then
    RESULT_SIG=query-failed
    RESULT_DETAIL="Abfrage zu den Prüfrunden fehlgeschlagen (Exit $rc): $(head -1 <<< "$out" | cut -c1-200)"
    return 1
  fi
  if ! grep -qx '#watch-review-ok' <<< "$out"; then
    RESULT_DETAIL="Ergebnis der Abfrage zu den Prüfrunden nicht lesbar (Kennzeile fehlt): $(head -1 <<< "$out" | cut -c1-200)"
    return 1
  fi
  REVIEW_ROWS=$(grep -E '^((ended|done)\|[0-9a-f]{8}\|(Completed|Failed)\|([A-Za-z]+|-)\|[a-z0-9_.,-]*|credit\|[0-9a-f]{8}\|(no_credit|applied)|loop\|[0-9a-f-]{36}\|([A-Za-z]+|-)\|([0-9]{1,3}|-)\|([0-9]{1,3}|-)\|([0-9]{1,4}|-))$' <<< "$out")
  RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="Daten zu den Prüfrunden lesbar"
}

# Problem, wenn die letzten REPEAT_RUNS Läufe der Auswahl $1 (ended oder done) alle auf das awk-Muster $2 (Zeile
# art|id|status|lektorat|codes) passen. $3 beschreibt das Problem, $4 das ok.
check_streak() {
  local kind=$1 pattern=$2 problem=$3 fine=$4 rows total hits ids
  rows=$(grep -E "^$kind\|" <<< "$REVIEW_ROWS")
  total=$(grep -c . <<< "$rows")
  hits=$(awk -F'|' "$pattern" <<< "$rows" | grep -c .)
  if (( total >= REPEAT_RUNS && hits == total )); then
    ids=$(awk -F'|' '{printf "%s%s", (NR>1?", ":""), $2}' <<< "$rows")
    RESULT_STATUS=problem; RESULT_SIG=repeated; RESULT_DETAIL="$problem (die letzten $total Läufe: $ids)"
  else
    RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL=$fine
  fi
}

check_credit() {
  local row id kind
  row=$(grep -E '^credit\|' <<< "$REVIEW_ROWS" | head -1)
  IFS='|' read -r _ id kind <<< "$row"
  if [[ $kind == no_credit ]]; then
    RESULT_STATUS=problem; RESULT_SIG=no-credit
    RESULT_DETAIL="Guthaben aufgebraucht: Beim Abschluss-Lektorat (Lauf $id) hatte der Dienst kein Guthaben (style.no_credit). Texte werden ohne Lektorat geliefert, bis das OpenRouter-Guthaben aufgefüllt ist."
  else
    RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="Guthaben: das letzte Abschluss-Lektorat wurde ausgeführt"
  fi
}

# Läufe, deren Prüfschleife ihr Ziel verfehlt hat (Zeile loop|id|stop|geschrieben|geliefert|offen); siehe review-loop oben.
check_loop() {
  local failed
  failed=$(awk -F'|' '$1 == "loop" && (($4 ~ /^[0-9]+$/ && $5 ~ /^[0-9]+$/ && $5 + 0 < $4 + 0) || (($3 == "MaxVersions" || $3 == "NoProgress") && $6 ~ /^[0-9]+$/ && $6 + 0 > 0)) { print $2 " (" $3 ", Entwurf " $5 " von " $4 ", offene Pflichtbefunde " $6 ")" }' <<< "$REVIEW_ROWS")
  if [[ -n $failed ]]; then
    RESULT_STATUS=problem; RESULT_SIG=$(head -1 <<< "$failed" | awk '{print $1}')
    RESULT_DETAIL="Die Prüfschleife hat ihr Ziel verfehlt (nicht der letzte Entwurf geliefert oder Grenze erreicht mit offenem Pflichtbefund): $(tr '\n' ';' <<< "$failed" | sed 's/;$//; s/;/; /g')"
  else
    RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="Prüfschleife: die letzten Läufe lieferten ihren letzten Entwurf ohne offenen Pflichtbefund an der Grenze"
  fi
}

check_reviews() {
  local readable=0
  load_review_rows && readable=1
  evaluate review-data
  (( readable )) || return 0
  check_streak done '$5 ~ /(^|,)style\.(not_applied|rejected|unverified|not_configured|no_credit)(,|$)/' \
    "Das Abschluss-Lektorat ist wiederholt ausgefallen" "Abschluss-Lektorat nicht wiederholt ausgefallen"; evaluate review-style
  check_streak done '$4 == "AppliedNoChange"' \
    "Das Abschluss-Lektorat gab wiederholt den Text unverändert zurück (applied_no_change)" "Abschluss-Lektorat ändert Texte"; evaluate review-unchanged
  check_streak ended '$5 ~ /(^|,)advisor\.plan_failed(,|$)/' \
    "Die Planung ist wiederholt ausgefallen (advisor.plan_failed)" "Planung nicht wiederholt ausgefallen"; evaluate review-advisor
  check_streak ended '$5 ~ /(^|,)review\.reviewer_failed(,|$)/' \
    "Prüfer sind wiederholt ausgefallen (review.reviewer_failed)" "Prüfer nicht wiederholt ausgefallen"; evaluate review-reviewers
  check_credit; evaluate style-credit
  check_loop; evaluate review-loop once
}

check_proxy() {
  local body rc=0 prc=0 verdict status sig detail
  RESULT_STATUS=unknown; RESULT_SIG=unreadable; RESULT_DETAIL="Gesundheitsdaten des cli-proxy nicht lesbar"
  body=$(curl -s -m 10 "$GATEWAY/health") || rc=$?
  if (( rc != 0 )); then
    RESULT_STATUS=problem; RESULT_SIG=unreachable; RESULT_DETAIL="cli-proxy /health nicht erreichbar (curl Exit $rc)"
    return
  fi
  if [[ -z ${body//[[:space:]]/} ]]; then RESULT_DETAIL+=": leere Antwort von /health"; return; fi
  verdict=$(python3 -c '
import json, sys

def clean(text):
    return " ".join(str(text).replace("|", "/").split())[:120]

def unknown(why):
    print("unknown|unreadable|Gesundheitsdaten des cli-proxy nicht lesbar: " + clean(why))
    sys.exit(0)

try:
    d = json.loads(sys.argv[1])
except Exception:
    unknown("Antwort von /health ist kein JSON")
if not isinstance(d, dict):
    unknown("Antwort von /health ist kein JSON-Objekt, sondern %s" % type(d).__name__)
failover = d.get("failover")
if failover is None:
    backends = {}
elif isinstance(failover, dict):
    backends = failover.get("backends") or {}
else:
    unknown("Feld failover ist kein Objekt")
if not isinstance(backends, dict):
    unknown("Feld failover.backends ist kein Objekt")
issues = []
if d.get("status") != "ok":
    issues.append("status=%s" % clean(d.get("status")))
if d.get("degraded") is True:
    issues.append("degraded")
for name, b in sorted(backends.items()):
    if not isinstance(b, dict) or b.get("reserve"):
        continue
    if b.get("open_until") is not None:
        issues.append("Breaker offen: %s" % clean(name))
    elif b.get("healthy") is False:
        issues.append("ungesund: %s" % clean(name))
if issues:
    print("problem|%s|cli-proxy gestört: %s" % (",".join(issues), ", ".join(issues)))
else:
    print("ok||cli-proxy gesund")
' "$body" 2>/dev/null) || prc=$?
  IFS='|' read -r status sig detail <<< "$verdict"
  case $status in
    ok|problem|unknown) (( prc == 0 )) && { RESULT_STATUS=$status; RESULT_SIG=$sig; RESULT_DETAIL=$detail; } ;;
  esac
  [[ $RESULT_STATUS == unknown && $RESULT_DETAIL != *": "* ]] && RESULT_DETAIL+=": Auswertung gescheitert (Exit $prc)"
  return 0
}

check_container() {
  local name=$1 out rc=0 state health extra
  RESULT_STATUS=unknown; RESULT_SIG=unreadable; RESULT_DETAIL="Zustand von Container $name nicht lesbar"
  out=$(docker inspect -f '{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$name" 2>&1) || rc=$?
  if (( rc != 0 )); then
    if grep -qiE 'no such (object|container)' <<< "$out"; then
      RESULT_STATUS=problem; RESULT_SIG=missing; RESULT_DETAIL="Container $name nicht gefunden"
    else
      RESULT_DETAIL+=" (docker inspect Exit $rc: $(head -1 <<< "$out" | cut -c1-160))"
    fi
    return
  fi
  read -r state health extra <<< "$out"
  if [[ ! $state =~ ^[a-z]+$ || ! $health =~ ^(healthy|unhealthy|starting|none)$ || -n $extra ]]; then
    RESULT_DETAIL+=" (unerwartete Ausgabe von docker inspect: $(head -1 <<< "$out" | cut -c1-80))"
    return
  fi
  if [[ $state != running ]]; then
    RESULT_STATUS=problem; RESULT_SIG="state-$state"; RESULT_DETAIL="Container $name läuft nicht (Status $state)"
  elif [[ $health != healthy && $health != none ]]; then
    RESULT_STATUS=problem; RESULT_SIG="health-$health"; RESULT_DETAIL="Container $name meldet Healthcheck $health"
  else
    RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="Container $name gesund"
  fi
}

# Vergleicht das Ergebnis einer Prüfung mit dem gespeicherten Zustand und meldet nur bei Wechsel oder fälliger Erinnerung.
# Offen ist ein Alarm, solange die Zustandsdatei problem oder unknown enthält; nur RESULT_STATUS=ok schließt ihn.
# $2 = once: kein Erinnern an ein gleich gebliebenes Problem (jeder neue Fall ändert die Signatur und wird gemeldet).
evaluate() {
  local key=$1 mode=${2:-} file="$STATE_DIR/$1.state" alt="" now prev_status=ok prev_sig="" since=0 last=0 status=$RESULT_STATUS
  now=$(now_epoch)
  [[ $FALLBACK_OK == 1 ]] && alt="$FALLBACK_DIR/$1.state"
  if [[ -n $alt && -f $alt ]]; then
    IFS='|' read -r prev_status prev_sig since last < "$alt"
  elif [[ -f $file ]]; then
    IFS='|' read -r prev_status prev_sig since last < "$file"
  fi
  [[ $since =~ ^[0-9]{1,12}$ ]] || since=$now
  [[ $last =~ ^[0-9]{1,12}$ ]] || last=0
  [[ $status == ok || $status == problem ]] || status=unknown
  [[ $prev_status == ok || $prev_status == problem || $prev_status == unknown ]] || prev_status=unknown
  if [[ $status != ok ]]; then
    local label="Problem" still="gestört"
    [[ $status == unknown ]] && { label="Unklar"; still="unklar"; }
    PROBLEMS=$((PROBLEMS + 1))
    if [[ $prev_status == ok ]]; then
      log "$key: $label neu: $RESULT_DETAIL"
      notify "$label ($key): $RESULT_DETAIL" && write_state "$key" "$status" "$RESULT_SIG" "$now" "$now"
    elif [[ $prev_status != "$status" || $prev_sig != "$RESULT_SIG" ]]; then
      local note=""
      [[ $status == unknown && $prev_status == problem ]] && note=", die gemeldete Störung gilt weiter als offen"
      log "$key: $label geändert: $RESULT_DETAIL$note"
      notify "$label geändert ($key): $RESULT_DETAIL$note" && write_state "$key" "$status" "$RESULT_SIG" "$since" "$now"
    elif [[ $mode != once ]] && (( now - last >= REMIND_SECONDS )); then
      log "$key: Erinnerung: $RESULT_DETAIL"
      notify "Weiterhin $still seit $(human_duration $((now - since))) ($key): $RESULT_DETAIL" \
        && write_state "$key" "$status" "$RESULT_SIG" "$since" "$now"
    else
      log "$key: weiterhin $still (bereits gemeldet): $RESULT_DETAIL"
    fi
  else
    if [[ $prev_status != ok ]]; then
      log "$key: wieder in Ordnung."
      notify "Wieder in Ordnung ($key) nach $(human_duration $((now - since))): $RESULT_DETAIL" && clear_state "$key"
    else
      log "$key: ok."
    fi
  fi
}

# Ohne speicherbaren Zustand (weder STATE_DIR noch Ersatzablage) darf nur ein Lauf am Anfang jedes
# REMIND_SECONDS-Fensters senden; sonst käme jede Meldung bei jedem Lauf erneut.
notify() {
  local now
  now=$(now_epoch)
  if [[ ${DRY_RUN:-0} != 1 && $STATE_WRITABLE != 1 && $FALLBACK_OK != 1 ]] && (( now % REMIND_SECONDS >= WATCH_INTERVAL )); then
    log "Meldung gedrosselt (Zustand nicht speicherbar, nächster Versuch im nächsten Meldefenster): $*"
    return 1
  fi
  send "$@"
}

# Schreibt atomar (Temp-Datei, dann mv); eine halb geschriebene Temp-Datei wird wieder entfernt.
write_file() {
  local dir=${1:?} name=${2:?} line=$3 tmp
  tmp=$(mktemp "$dir/.state.XXXXXX" 2>/dev/null) || return 1
  if printf '%s\n' "$line" > "$tmp" && mv -f "$tmp" "$dir/$name"; then return 0; fi
  rm -f -- "${tmp:?}" 2>/dev/null
  return 1
}

probe_dir() {
  local tmp rc=1
  tmp=$(mktemp "${1:?}/.probe.XXXXXX" 2>/dev/null) || return 1
  printf 'probe\n' > "$tmp" && rc=0
  rm -f -- "${tmp:?}" 2>/dev/null
  return $rc
}

write_failed() {
  WRITE_FAILURES=$((WRITE_FAILURES + 1))
  log "Schreibfehler: $*"
}

drop_fallback() {
  [[ $FALLBACK_OK == 1 ]] && rm -f -- "${FALLBACK_DIR:?}/${1:?}.state"
  return 0
}

write_state() {
  [[ ${DRY_RUN:-0} == 1 ]] && return 0
  local key=$1 line="$2|$3|$4|$5"
  if [[ $STATE_WRITABLE == 1 ]]; then
    if write_file "$STATE_DIR" "$key.state" "$line"; then drop_fallback "$key"; return 0; fi
    write_failed "Zustandsdatei $STATE_DIR/$key.state nicht schreibbar"
  fi
  if [[ $FALLBACK_OK == 1 ]] && write_file "$FALLBACK_DIR" "$key.state" "$line"; then
    log "$key: Zustand in der Ersatzablage $FALLBACK_DIR gespeichert."
    return 0
  fi
  write_failed "Zustand von $key nicht speicherbar (auch nicht in der Ersatzablage)"
  return 1
}

clear_state() {
  [[ ${DRY_RUN:-0} == 1 ]] && return 0
  local key=${1:?}
  rm -f -- "${STATE_DIR:?}/$key.state" 2>/dev/null
  if [[ ! -e $STATE_DIR/$key.state ]]; then drop_fallback "$key"; return 0; fi
  write_failed "Zustandsdatei $STATE_DIR/$key.state nicht löschbar"
  if [[ $FALLBACK_OK == 1 ]] && write_file "$FALLBACK_DIR" "$key.state" "ok|||"; then
    log "$key: Ende des Alarms in der Ersatzablage $FALLBACK_DIR vermerkt."
    return 0
  fi
  write_failed "Ende des Alarms von $key nicht speicherbar (auch nicht in der Ersatzablage)"
  return 1
}

fallback_dir_is_safe() {
  [[ -d $FALLBACK_DIR && ! -L $FALLBACK_DIR && -O $FALLBACK_DIR && $(stat -c %a "$FALLBACK_DIR" 2>/dev/null) == 700 ]]
}

# Führt Zustände aus der Ersatzablage nach STATE_DIR zurück, sobald STATE_DIR wieder beschreibbar ist.
restore_fallback() {
  local f key line
  for f in "${FALLBACK_DIR:?}"/*.state; do
    [[ -f $f && ! -L $f ]] || continue
    key=$(basename "$f" .state)
    [[ $key =~ ^[A-Za-z0-9._-]+$ ]] || continue
    IFS= read -r line < "$f" || line=""
    if [[ $line == ok\|* ]]; then
      rm -f -- "${STATE_DIR:?}/$key.state" 2>/dev/null
      if [[ -e $STATE_DIR/$key.state ]]; then write_failed "Zustandsdatei $STATE_DIR/$key.state nicht löschbar"; continue; fi
    elif ! write_file "$STATE_DIR" "$key.state" "$line"; then
      write_failed "Zustandsdatei $STATE_DIR/$key.state nicht schreibbar"
      continue
    fi
    rm -f -- "$f"
    log "$key: Zustand aus der Ersatzablage zurückgeführt."
  done
}

prepare_state() {
  [[ ${DRY_RUN:-0} == 1 ]] && return 0
  if [[ -z $FALLBACK_DIR ]]; then
    local base=/dev/shm
    [[ -d $base && -w $base ]] || base=${TMPDIR:-/tmp}
    FALLBACK_DIR="$base/atelier-watch-$(id -u)"
  fi
  if probe_dir "$STATE_DIR"; then
    STATE_WRITABLE=1
    if fallback_dir_is_safe; then FALLBACK_OK=1; restore_fallback; fi
    return 0
  fi
  STATE_WRITABLE=0
  write_failed "Zustandsverzeichnis $STATE_DIR nicht beschreibbar (Probedatei gescheitert)"
  if [[ -L $FALLBACK_DIR ]]; then
    log "Ersatzablage $FALLBACK_DIR ist ein symbolischer Link und wird nicht benutzt."
    return 0
  fi
  mkdir -p -m 700 "$FALLBACK_DIR" 2>/dev/null
  if fallback_dir_is_safe && probe_dir "$FALLBACK_DIR"; then
    FALLBACK_OK=1
    log "Zustand wird vorerst in der Ersatzablage $FALLBACK_DIR gehalten."
  else
    log "Ersatzablage $FALLBACK_DIR nicht nutzbar; Meldungen nur am Anfang jedes Meldefensters."
  fi
}

# Eigene Prüfung der Zustandsablage; läuft nach allen anderen, damit die Schreibfehler dieses Laufs mitzählen.
check_state_dir() {
  if [[ ${DRY_RUN:-0} == 1 ]] || [[ $STATE_WRITABLE == 1 && $WRITE_FAILURES == 0 ]]; then
    RESULT_STATUS=ok; RESULT_SIG=""; RESULT_DETAIL="Zustandsverzeichnis $STATE_DIR beschreibbar"
    return
  fi
  RESULT_STATUS=problem
  if [[ $FALLBACK_OK == 1 ]]; then
    RESULT_SIG=fallback
    RESULT_DETAIL="Zustandsverzeichnis $STATE_DIR nicht beschreibbar ($WRITE_FAILURES Schreibfehler, volle Platte oder Rechte?); Zustand liegt vorerst in $FALLBACK_DIR"
  else
    RESULT_SIG=no-state
    RESULT_DETAIL="Zustandsverzeichnis $STATE_DIR nicht beschreibbar ($WRITE_FAILURES Schreibfehler, volle Platte oder Rechte?) und keine Ersatzablage; Meldungen höchstens einmal je $(human_duration "$REMIND_SECONDS")"
  fi
}

main() {
  set -uo pipefail
  umask 077
  export PATH=${WATCH_PATH:-/usr/local/bin:/usr/bin:/bin:$HOME/.local/bin}

  mkdir -p -m 700 "$STATE_DIR" || { echo "STATE_DIR $STATE_DIR nicht anlegbar" >&2; exit 2; }
  exec 9> "$STATE_DIR/lock" || { echo "Sperrdatei $STATE_DIR/lock nicht anlegbar" >&2; exit 2; }
  if ! flock -n 9; then
    if [[ ${DRY_RUN:-0} == 1 ]]; then log "Anderer Lauf aktiv, Abbruch."; else log "Anderer Lauf aktiv, Abbruch." >> "$LOG" 2>&1; fi
    exit 0
  fi
  if [[ ${DRY_RUN:-0} != 1 ]]; then
    [[ -f $LOG && $(stat -c %s "$LOG") -gt 1048576 ]] && mv "$LOG" "$LOG.1"
    exec >> "$LOG" 2>&1
  fi
  validate_settings
  prepare_state

  local name
  check_runs; evaluate runs
  check_reviews
  check_proxy; evaluate proxy
  for name in $WATCH_CONTAINERS; do check_container "$name"; evaluate "container-$name"; done
  check_state_dir; evaluate state-dir

  if (( WRITE_FAILURES > 0 )); then
    log "Fertig ($PROBLEMS Problem(e), $WRITE_FAILURES Schreibfehler)."
  else
    log "Fertig ($PROBLEMS Problem(e))."
  fi
  (( PROBLEMS == 0 )) || exit 1
  exit 0
}

if [[ ${BASH_SOURCE[0]} == "$0" ]]; then main "$@"; fi
