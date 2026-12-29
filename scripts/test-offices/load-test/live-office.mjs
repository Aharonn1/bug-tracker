// משרד אחד בבדיקת זמן האמת: 5 עובדים מדווחים באותו רגע, והמנהל מחובר לעדכונים החיים
// ורואה את הדיווחים מופיעים, כמו במסך התקלות באתר. מודד כמה זמן עבר מהשליחה עד שהדיווח
// הופיע אצל המנהל.
// שימוש: live-office.mjs <מספר המשרד, מ-1>   (ההגדרות במשתני סביבה, ראו ב-workflow)
import { writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { setTimeout as sleep } from 'node:timers/promises';
import { call, signIn, testUsers } from './site.mjs';

// אותה ספרייה ואותה גרסה שבהן האתר עצמו מקבל עדכונים חיים
const signalR = createRequire(new URL('../../../frontend/package.json', import.meta.url))('@microsoft/signalr');

const { API, RUN_ID } = process.env;
const office = `test-office-${process.argv[2].padStart(3, '0')}`;
const startAt = Number(process.env.START_AT) * 1000;

const ROUNDS = 3;
const ROUND_EVERY_MS = 30_000;

const users = testUsers().filter(u => u.office === office);
const manager = users.find(u => u.isManager);
const employees = users.filter(u => !u.isManager);

const managerToken = (await signIn(manager, startAt)).token;
const signedIn = [];
for (const employee of employees) {
  const { token, userId } = await signIn(employee, startAt);
  if (token) signedIn.push({ ...employee, token, userId });
}

const reports = [];
let foreignIncidents = 0;

const loadManagerList = () => call('list', 'Incidents?page=1&pageSize=50', { office, token: managerToken });

function markArrived({ json }, how) {
  const now = performance.now();
  for (const incident of json?.items ?? []) {
    if (incident.tenantId !== office) foreignIncidents++;
    const report = reports.find(r => !r.arrived && r.message === incident.errorMessage);
    if (!report) continue;
    report.arrived = how;
    report.seconds = (now - report.sentAt) / 1000;
    report.rightEmployee = incident.reportedByUsers.length === 1 && incident.reportedByUsers[0].userId === report.userId;
  }
}

// כמו באתר: כל עדכון חי גורם לטעינה מחדש של הרשימה
let loading = null;
let loadAgain = false;
function onNewIncident() {
  loadAgain = true;
  loading ??= (async () => {
    while (loadAgain) {
      loadAgain = false;
      markArrived(await loadManagerList(), 'live');
    }
    loading = null;
  })();
}

const connection = new signalR.HubConnectionBuilder()
  .withUrl(`${API}/hubs/incidents`, { accessTokenFactory: () => managerToken })
  .withAutomaticReconnect()
  .configureLogging(signalR.LogLevel.Warning)
  .build();
connection.on('newIncident', onNewIncident);
const connected = managerToken !== null && await connection.start().then(() => true, () => false);

async function sendReport(employee, round) {
  const report = {
    round,
    userId: employee.userId,
    // הודעה שונה לכל עובד, אחרת האתר מאחד דיווחים זהים לתקלה אחת
    message: `[בדיקה] דיווח ${round} של ${employee.name}, הרצה ${RUN_ID}`,
    sentAt: performance.now(),
  };
  reports.push(report);
  const { sample } = await call('report', 'Incidents/ingest', {
    office,
    token: employee.token,
    // ExternalReferenceId הוא הסימון שלפיו delete-reports-test-offices.sql מוחק
    body: {
      tenantId: office,
      errorCode: 'CLIENT_HANDLED_API_FAILURE',
      errorMessage: report.message,
      caseNumber: RUN_ID,
      externalReferenceId: 'test-office-simulation',
    },
  });
  report.status = sample.status;
}

const secondsLate = Math.max(0, Math.round((Date.now() - startAt) / 1000));
for (let round = 1; round <= ROUNDS; round++) {
  await sleep(Math.max(0, startAt + (round - 1) * ROUND_EVERY_MS - Date.now()));
  await Promise.all(signedIn.map(employee => sendReport(employee, round)));
}
await sleep(ROUND_EVERY_MS);
await loading;
await connection.stop();
// דיווח שלא הופיע לבד אבל נמצא ברשימה: המנהל היה רואה אותו רק אחרי רענון
if (managerToken) markArrived(await loadManagerList(), 'refresh');

writeFileSync(`result-${office}.json`, JSON.stringify({
  office, signedIn: signedIn.length, connected, secondsLate, foreignIncidents, reports,
}));
const live = reports.filter(r => r.arrived === 'live').length;
console.log(`${office}: ${signedIn.length}/${employees.length} employees signed in, live updates ${connected ? 'on' : 'OFF'}, ${live}/${reports.length} reports arrived live`);
if (signedIn.length < employees.length || !connected) process.exitCode = 1;
