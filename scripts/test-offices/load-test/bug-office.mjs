// משרד אחד בבדיקת הבאג האמיתי: מנהל ו-5 עובדים נכנסים לאתר, כל אחד בדפדפן נפרד. ברגע אחד
// העמוד קורס אצל כל העובדים, ואף אחד לא מדווח. מודד אם האתר דיווח לבד, וכמה זמן עבר עד
// שהתקלה הופיעה על המסך של המנהל בלי שהוא נגע בו.
// שימוש: bug-office.mjs <מספר המשרד, מ-1>   (ההגדרות במשתני סביבה, ראו ב-workflow)
import { writeFileSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';
import { chromium } from 'playwright-core';
import { password, SIGN_IN_RETRY_MS, testUsers } from './site.mjs';

const { SITE, CHROME, START_AT } = process.env;
const office = `test-office-${process.argv[2].padStart(3, '0')}`;
const startAt = Number(START_AT) * 1000;
const WAIT_MS = 60_000;

const users = testUsers().filter(u => u.office === office);
const manager = users.find(u => u.isManager);
const employees = users.filter(u => !u.isManager);

const browser = await chromium.launch({ executablePath: CHROME });

const isIncidentList = url => url.pathname === '/api/Incidents';
const refreshButton = page => page.getByRole('button', { name: 'רענן נתונים' });
const appears = (locator, timeout = WAIT_MS) => locator.waitFor({ timeout }).then(() => performance.now(), () => null);

// משתמשי הבדיקה מופעלים במסד במקביל, ולכן הכניסה הראשונה יכולה להידחות עד שזה קורה
async function signIn({ email }) {
  // כל context הוא דפדפן נפרד מבחינת האתר, בלי זיכרון משותף
  const page = await (await browser.newContext({ locale: 'he-IL', viewport: { width: 1440, height: 900 } })).newPage();
  await page.goto(SITE);
  await page.fill('#login-email', email);
  await page.fill('#login-password', password);
  while (true) {
    await page.click('button[type=submit]');
    if (await appears(refreshButton(page), SIGN_IN_RETRY_MS)) return page;
    if (Date.now() > startAt) return null;
  }
}

// הבאג: לתקלה ברשימה חסר שדה שהקוד של האתר מסתמך עליו, והעמוד קורס כשהוא מנסה להציג אותה
async function breakIncidentList(page) {
  await page.route(isIncidentList, async route => {
    const response = await route.fetch();
    await route.fulfill({ response, json: { items: [{ incidentId: 0, tenantId: office }], totalCount: 1 } });
  });
}

async function crash({ name, page }) {
  const report = page.waitForResponse(r => r.url().endsWith('/api/Incidents/ingest') && r.request().method() === 'POST', { timeout: WAIT_MS })
    .then(r => r.status(), () => null);
  // רק עכשיו ולא בכניסה: האתר טוען את הרשימה מחדש גם לבד, כשמגיעה תקלה אחרת של המשרד
  await breakIncidentList(page);
  // עדכון חי מקריסה של עובד אחר יכול להפיל את העמוד רגע לפני הלחיצה, והכפתור נעלם
  await refreshButton(page).click({ timeout: 5_000 }).catch(() => {});
  const crashedAt = await appears(page.getByText('משהו השתבש בעמוד'));
  return {
    name,
    crashedAt,
    error: crashedAt && (await page.locator('pre').textContent()).trim().split('\n')[0],
    reportStatus: await report,
  };
}

const managerPage = await signIn(manager);
const signedIn = [];
for (const employee of employees) {
  const page = managerPage && await signIn(employee);
  if (page) signedIn.push({ ...employee, page });
}

let foreignIncidents = 0;
managerPage?.on('response', async response => {
  if (!isIncidentList(new URL(response.url())) || response.request().method() !== 'GET') return;
  const list = await response.json().catch(() => null);
  foreignIncidents += list?.items.filter(i => i.tenantId !== office).length ?? 0;
});

const secondsLate = Math.max(0, Math.round((Date.now() - startAt) / 1000));
await sleep(Math.max(0, startAt - Date.now()));

const crashes = await Promise.all(signedIn.map(crash));
const crashed = crashes.filter(c => c.crashedAt);
const firstCrash = crashed.toSorted((a, b) => a.crashedAt - b.crashedAt)[0];

let seconds = null;
let reporters = [];
if (firstCrash) {
  const row = managerPage.locator('tr', { hasText: firstCrash.error }).first();
  // המנהל לא נוגע בעמוד, ולכן השורה יכולה להופיע רק מעדכון חי
  const shownAt = await appears(row);
  if (shownAt) seconds = Math.max(0, shownAt - firstCrash.crashedAt) / 1000;

  // הדיווחים הבאים על אותה תקלה מצטרפים אליה. אחרי רענון המנהל אמור לראות את כל העובדים
  await sleep(10_000);
  const list = managerPage.waitForResponse(r => isIncidentList(new URL(r.url())) && r.request().method() === 'GET', { timeout: WAIT_MS });
  await refreshButton(managerPage).click();
  const incident = (await (await list).json()).items.find(i => i.errorCode === 'CLIENT_JS_CRASH' && i.errorMessage === firstCrash.error);
  reporters = incident?.reportedByUsers.map(r => r.userName) ?? [];
  await signedIn.find(e => e.name === firstCrash.name).page.screenshot({ path: `screen-${office}-employee.png` });
  if (incident) await row.scrollIntoViewIfNeeded();
  await managerPage.screenshot({ path: `screen-${office}-manager.png` });
}
await browser.close();

const result = {
  office,
  signedIn: signedIn.length,
  secondsLate,
  foreignIncidents,
  crashed: crashed.length,
  reported: crashed.filter(c => c.reportStatus === 202).length,
  seconds,
  named: crashed.filter(c => reporters.includes(c.name)).length,
  error: firstCrash?.error ?? null,
};
writeFileSync(`result-${office}.json`, JSON.stringify(result));
console.log(result);
if (signedIn.length < employees.length) process.exitCode = 1;
