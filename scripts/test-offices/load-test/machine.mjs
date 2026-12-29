// מחשב אחד בבדיקת העומס: כמה משרדי בדיקה שעובדים בו-זמנית, כל אחד עם מנהל מחובר
// שמרענן את רשימת התקלות ומדווח על תקלה פעם בדקה.
// שימוש: machine.mjs <מספר המחשב, מ-1>   (ההגדרות במשתני סביבה, ראו ב-workflow)
import { writeFileSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';
import { call, signIn, testUsers } from './site.mjs';

const { RUN_ID } = process.env;
const machine = Number(process.argv[2]);
const officesPerMachine = Number(process.env.OFFICES_PER_MACHINE);
const startAt = Number(process.env.START_AT) * 1000;
const endAt = startAt + Number(process.env.MINUTES) * 60_000;
const refreshMs = Number(process.env.REFRESH_SECONDS) * 1000;

const REPORT_EVERY_MS = 60_000;
const COUNTERS_EVERY_ROUNDS = 3;
const SIGN_IN_GRACE_MS = 60_000;

const samples = [];

async function workAsOffice({ office, token }) {
  const get = async (action, path) => samples.push((await call(action, path, { token, office })).sample);

  // כל משרד נכנס ברגע קצת אחר, כמו במציאות, ולא כולם באותה אלפית שנייה
  await sleep(Math.max(0, startAt - Date.now()) + Math.random() * refreshMs);
  let nextReport = Date.now() + Math.random() * REPORT_EVERY_MS;

  for (let round = 0; Date.now() < endAt; round++) {
    const roundStarted = Date.now();
    await get('list', 'Incidents?page=1&pageSize=50');
    if (round % COUNTERS_EVERY_ROUNDS === 0) {
      await Promise.all([get('counters', 'Incidents/stats?unresolvedOnly=false'), get('counters', 'Incidents/new-count')]);
    }
    if (Date.now() >= nextReport) {
      nextReport += REPORT_EVERY_MS;
      const { sample } = await call('report', 'Incidents/ingest', {
        token,
        office,
        // ExternalReferenceId הוא הסימון שלפיו delete-reports-test-offices.sql מוחק
        body: {
          tenantId: office,
          errorCode: 'CLIENT_HANDLED_API_FAILURE',
          errorMessage: `[בדיקה] דיווח בזמן בדיקת עומס, הרצה ${RUN_ID}`,
          caseNumber: RUN_ID,
          externalReferenceId: 'test-office-simulation',
        },
      });
      samples.push(sample);
    }
    await sleep(Math.max(0, refreshMs - (Date.now() - roundStarted)));
  }
}

const signedIn = [];
const managers = testUsers().filter(u => u.isManager).slice((machine - 1) * officesPerMachine, machine * officesPerMachine);
for (const manager of managers) {
  const { sample, token } = await signIn(manager, startAt + SIGN_IN_GRACE_MS);
  samples.push(sample);
  if (token) signedIn.push({ office: manager.office, token });
}

const secondsLate = Math.max(0, Math.round((Date.now() - startAt) / 1000));
await Promise.all(signedIn.map(workAsOffice));

writeFileSync(`result-${machine}.json`, JSON.stringify({
  machine, offices: managers.length, signedIn: signedIn.length, secondsLate, samples,
}));
console.log(`Machine ${machine}: ${signedIn.length}/${managers.length} offices signed in, ${secondsLate}s late, ${samples.length} requests`);
if (signedIn.length < managers.length) process.exitCode = 1;
