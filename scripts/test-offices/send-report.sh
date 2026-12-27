#!/usr/bin/env bash
# דיווח אחד ממשרד בדיקה אחד, דרך האינטרנט, כמו דפדפן של עובד שלא התחבר.
# שימוש: send-report.sh <מספר משרד 1-100> <מזהה הרצה> <כתובת השרת>
set -euo pipefail

office=$(printf 'test-office-%03d' "$1")
run_id=$2
api=$3

# ExternalReferenceId הוא הסימון שלפיו delete-reports-test-offices.sql מוחק
body=$(jq -n --arg office "$office" --arg run "$run_id" '{
  tenantId: $office,
  errorCode: "CLIENT_HANDLED_API_FAILURE",
  errorMessage: "[בדיקה] דיווח ממחשב נפרד, הרצה \($run)",
  caseNumber: $run,
  externalReferenceId: "test-office-simulation"
}')

# 429 ו-503 פירושם שהדיווח לא נשמר, ו-curl מנסה אותם שוב לבד
status=$(curl -sS -o /dev/null -w '%{http_code}' --max-time 30 --retry 5 --retry-delay 5 --retry-connrefused \
  -X POST "$api/api/Incidents/ingest" \
  -H 'Content-Type: application/json' -H "X-Tenant-Id: $office" --data "$body")

echo "$office: $status"
[ "$status" = 202 ]
