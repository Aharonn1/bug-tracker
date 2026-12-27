// מאחד את התוצאות של כל המחשבים לטבלה אחת בעמוד של ההרצה ב-GitHub.
// שימוש: summarize.mjs <תיקייה עם result-*.json> <כמה מחשבים היו אמורים לרוץ>
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const [folder, expectedMachines] = [process.argv[2], Number(process.argv[3])];
const machines = readdirSync(folder)
  .filter(name => /^result-\d+\.json$/.test(name))
  .map(name => JSON.parse(readFileSync(join(folder, name), 'utf8')));

const ACTIONS = { login: 'כניסה לאתר', list: 'פתיחת רשימת התקלות', counters: 'מספרים וגרפים', report: 'דיווח על תקלה' };
const SLOW_MS = 2000;

const isOk = s => s.status >= 200 && s.status < 300;
const isBlocked = s => s.status === 429;
const isNoAnswer = s => typeof s.status === 'string';
const seconds = ms => (ms / 1000).toFixed(1);
const percent = (part, all) => (all ? `${((part / all) * 100).toFixed(1)}%` : '-');

function percentile(sorted, p) {
  return sorted.length ? sorted[Math.min(sorted.length - 1, Math.ceil(sorted.length * p) - 1)] : 0;
}

function describe(samples) {
  const times = samples.filter(isOk).map(s => s.ms).sort((a, b) => a - b);
  const count = test => samples.filter(test).length;
  return {
    all: samples.length,
    ok: times.length,
    blocked: count(isBlocked),
    noAnswer: count(isNoAnswer),
    failed: count(s => !isOk(s) && !isBlocked(s) && !isNoAnswer(s)),
    typical: percentile(times, 0.5),
    slow: percentile(times, 0.95),
    slowest: times.at(-1) ?? 0,
  };
}

const row = (name, d) => `| ${name} | ${d.all} | ${d.ok} | ${d.blocked} | ${d.failed} | ${d.noAnswer} | ${seconds(d.typical)} | ${seconds(d.slow)} | ${seconds(d.slowest)} |`;

const samples = machines.flatMap(m => m.samples);
const signedIn = machines.reduce((sum, m) => sum + m.signedIn, 0);
// מחשב שעלה אחרי שהעומס נגמר מתחבר אבל לא עובד, ולכן לא נספר
const working = machines.filter(m => m.samples.some(s => s.action !== 'login')).reduce((sum, m) => sum + m.signedIn, 0);
const late = machines.filter(m => m.secondsLate > 0);
const total = describe(samples);

function verdict() {
  if (machines.length < expectedMachines || working < 100) {
    return `⚠️ הבדיקה חלקית: ${machines.length} מתוך ${expectedMachines} מחשבים החזירו תוצאה, ו-${working} מתוך 100 משרדים עבדו בזמן העומס (${signedIn} התחברו).`;
  }
  if (total.ok < total.all * 0.99) return `❌ האתר לא עמד בעומס: ${percent(total.all - total.ok, total.all)} מהבקשות לא הצליחו.`;
  if (total.slow > SLOW_MS) return `⚠️ הבקשות עברו, אבל לאט: אחת מכל 20 חיכתה יותר מ-${seconds(total.slow)} שניות.`;
  return `✅ האתר עמד בעומס: ${percent(total.ok, total.all)} מהבקשות הצליחו, ו-95% מהן תוך ${seconds(total.slow)} שניות.`;
}

const failures = new Map();
for (const { status } of samples.filter(s => !isOk(s))) failures.set(status, (failures.get(status) ?? 0) + 1);
const statuses = [...failures].map(([status, count]) => `${status}: ${count}`);

console.log(`<div dir="rtl">

## בדיקת עומס: ${working} משרדים מ-${machines.length} מחשבים

${verdict()}

| פעולה | בקשות | הצליחו | נחסמו (429) | שגיאת שרת או אחרת | בלי תשובה | זמן רגיל (שניות) | 95% עד (שניות) | הכי איטי (שניות) |
|---|---|---|---|---|---|---|---|---|
${Object.entries(ACTIONS).map(([action, name]) => row(name, describe(samples.filter(s => s.action === action)))).join('\n')}
${row('**הכול**', total)}

${statuses.length ? `כשלים לפי קוד: ${statuses.join(', ')}\n` : ''}
${late.length ? `${late.length} מחשבים הצטרפו באיחור של עד ${Math.max(...late.map(m => m.secondsLate))} שניות.\n` : ''}
"נחסמו" פירושו שהאתר סירב בכוונה כדי להגן על עצמו. מספר הכתובות השונות מופיע ב-job שנקרא accounts.

</div>`);
