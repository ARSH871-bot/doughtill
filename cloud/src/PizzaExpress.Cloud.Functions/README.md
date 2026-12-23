# PizzaExpress.Cloud.Functions (Reaper A, emergency stop, daily summary)

.NET 10 isolated worker for Azure Functions (Flex Consumption). Everything it decides lives in
`PizzaExpress.Cloud.Guard/Operations`; the three functions only call it.

| Function | Trigger | What it does |
|---|---|---|
| `ReaperTimer` | `0 */15 * * * *` | Deletes expired labs, reports problems, checks Reaper B's heartbeat, finishes any pending emergency stop, reads the month's cost once an hour (labs-off at 60%, core-off at 80%), records its heartbeat. |
| `EmergencyStop` | HTTP POST, function key | `{ "level": "labs" }` or `{ "level": "core" }` (or `?level=` in the URL when the caller cannot set a body). Answers `202 accepted` at once; the stop runs in the background on the host's shutdown token, the request is written to the guard table first, and the reaper finishes it if the host dies. Errors: 400 for a missing or unknown level. |
| `DailySummaryTimer` | `0 */15 * * * *` | Sends the summary once per New Zealand day at 20:00 (daylight saving aware). |

## App settings

`GUARD_SUBSCRIPTION_ID`, `GUARD_STATE_TABLE_ENDPOINT`, `GUARD_STATE_TABLE_NAME` (default `guardstate`), the mail trio
`GUARD_COMMUNICATION_ENDPOINT`, `GUARD_MAIL_SENDER`, `GUARD_MAIL_RECIPIENT` (all three or none),
`APPLICATIONINSIGHTS_CONNECTION_STRING`, `FUNCTIONS_WORKER_RUNTIME=dotnet-isolated`, and identity-based
`AzureWebJobsStorage__accountName`. `local.settings.sample.json` shows the names; `local.settings.json` is git-ignored.

## The GUARD-ALERT channel (second notification channel, ruling R-C11)

An alert is an email first. If the email service fails, the same message is written as ONE log line that starts with
`GUARD-ALERT`, at Error level, through the Functions logger. The worker sends its logs to Application Insights itself
(`GuardTelemetry.AddGuardTelemetry`: worker SDK added, the SDK's default "Warning and above only" rule removed, adaptive sampling
off), so the line lands in the guard's Log Analytics workspace as a trace. The tests build this exact pipeline and check that the line
arrives at Error and Information, in the categories `Guard` and `Guard.Alert`, unsampled.

The one log-search alert rule (Task 4) uses exactly this query (workspace-based Application Insights tables):

```kusto
AppTraces
| where TimeGenerated > ago(1h)
| where ingestion_time() > ago(20m)
| where Message startswith "GUARD-ALERT"
```

Rule settings: evaluation every 15 minutes, look back 20 minutes, fire when the result count is greater than 0, action group = the
owner's email. Do NOT filter by logger category or by operation name: the line is matched by its text only. (Classic Application Insights
spells the same query `traces | where timestamp > ago(1h) | where message startswith "GUARD-ALERT"`.) A rare double email is
acceptable; a missed line is not.

## Notes

- `host.json` turns host-side sampling off for the same reason: an alert line must never be sampled away.
- The function key is in the emergency URL. Application Insights request telemetry may record the URL; check the `requests` table after a
  test call and rotate the key if `code=` appears (Task 7).
