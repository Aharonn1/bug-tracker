// מה שמשותף לבדיקות שפונות לאתר בשם משתמשי הבדיקה: רשימת המשתמשים, התחברות ובקשות
import { readFileSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';
import { runPassword } from './password.mjs';

const { API, RUN_ID, LOAD_TEST_SECRET } = process.env;
const TIMEOUT_MS = 30_000;
// מגבלת ההתחברויות באתר היא 10 בדקה לכתובת
export const SIGN_IN_RETRY_MS = 15_000;

export const password = runPassword(LOAD_TEST_SECRET, RUN_ID);

export function testUsers() {
  const sql = readFileSync(new URL('../create-test-offices.sql', import.meta.url), 'utf8');
  const users = [...sql.matchAll(/\(N'(test-office-\d{3})', N'([^']*)', N'([^']+)', ([12])\)/g)]
    .map(([, office, name, email, role]) => ({ office, name, email, isManager: role === '2' }));
  if (users.length !== 600) throw new Error(`Expected 600 test users, found ${users.length}`);
  return users;
}

export async function call(action, path, { token, office, body } = {}) {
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

// משתמשי הבדיקה מופעלים במסד במקביל, ולכן הכניסה הראשונה יכולה להידחות עד שזה קורה
export async function signIn({ office, email }, deadline) {
  while (true) {
    const { sample, json } = await call('login', 'Auth/login', { office, body: { email, password } });
    if (json?.token) return { sample, token: json.token, userId: json.user.id };
    if (Date.now() + SIGN_IN_RETRY_MS > deadline) return { sample, token: null };
    await sleep(SIGN_IN_RETRY_MS);
  }
}
