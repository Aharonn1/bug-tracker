// מחשב אחד בבדיקת העומס: כמה משרדי בדיקה שעובדים בו-זמנית, כל אחד עם מנהל מחובר
// שמרענן את רשימת התקלות ומדווח על תקלה פעם בדקה.
// שימוש: machine.mjs <מספר המחשב, מ-1>   (ההגדרות במשתני סביבה, ראו ב-workflow)
import { readFileSync, writeFileSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';
import { runPassword } from './password.mjs';

const { API, RUN_ID, LOAD_TEST_SECRET } = process.env;
const machine = Number(process.argv[2]);
const officesPerMachine = Number(process.env.OFFICES_PER_MACHINE);
const startAt = Number(process.env.START_AT) * 1000;
const endAt = startAt + Number(process.env.MINUTES) * 60_000;
const refreshMs = Number(process.env.REFRESH_SECONDS) * 1000;

const REPORT_EVERY_MS = 60_000;
const COUNTERS_EVERY_ROUNDS = 3;
const TIMEOUT_MS = 30_000;
// מגבלת ההתחברויות באתר היא 10 בדקה לכתובת
const SIGN_IN_RETRY_MS = 15_000;
const SIGN_IN_GRACE_MS = 60_000;

const password = runPassword(LOAD_TEST_SECRET, RUN_ID);
const samples = [];

function managersOfThisMachine() {
  const sql = readFileSync(new URL('../create-test-offices.sql', import.meta.url), 'utf8');
  const managers = [...sql.matchAll(/\(N'(test-office-\d{3})', N'[^']*', N'([^']+)', 2\)/g)]
    .map(([, office, email]) => ({ office, email }));
  if (managers.length !== 100) throw new Error(`Expected 100 managers, found ${managers.length}`);
  return managers.slice((machine - 1) * officesPerMachine, machine * officesPerMachine);
}

async function call(action, path, { token, office, body } = {}) {
  const started = performance.now();
  let status;
  let json = null;
  try {
    const response = await fetch(`${API}/api/${path}`, {
      method: body ? 'POST' : 'GET',
      headers: {
        'X-Tenant-Id': office,
        ...(body && { 'Content-Type': 'application/json' }),
        ...(token && { Authorization: `Bearer ${token}` }),
      },
      body: body && JSON.stringify(body),
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    status = response.status;
    // קוראים את כל התשובה, כי גם ההורדה היא חלק מהזמן שהמשתמש מחכה
    const text = await response.text();
    if (response.ok && text) json = JSON.parse(text);
  } catch (error) {
    status = error.name === 'TimeoutError' ? 'timeout' : 'no-connection';
  }
  return { sample: { action, status, ms: Math.round(performance.now() - started) }, json };
}

// המנהלים מופעלים במסד במקביל, ולכן הכניסה הראשונה יכולה להידחות עד שזה קורה
async function signIn({ office, email }) {
  while (true) {
    const { sample, json } = await call('login', 'Auth/login', { office, body: { email, password } });
    if (json?.token) {
      samples.push(sample);
      return json.token;
    }
    if (Date.now() + SIGN_IN_RETRY_MS > startAt + SIGN_IN_GRACE_MS) {
      samples.push(sample);
      return null;
    }
    await sleep(SIGN_IN_RETRY_MS);
  }
}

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
const managers = managersOfThisMachine();
for (const manager of managers) {
  const token = await signIn(manager);
  if (token) signedIn.push({ office: manager.office, token });
}

const secondsLate = Math.max(0, Math.round((Date.now() - startAt) / 1000));
await Promise.all(signedIn.map(workAsOffice));

writeFileSync(`result-${machine}.json`, JSON.stringify({
  machine, offices: managers.length, signedIn: signedIn.length, secondsLate, samples,
}));
console.log(`Machine ${machine}: ${signedIn.length}/${managers.length} offices signed in, ${secondsLate}s late, ${samples.length} requests`);
if (signedIn.length < managers.length) process.exitCode = 1;
