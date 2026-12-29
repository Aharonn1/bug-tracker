// מאחד את התוצאות של כל המשרדים בבדיקת זמן האמת לטבלה אחת.
// שימוש: summarize-live.mjs <תיקייה עם result-*.json> <כמה משרדים היו אמורים לרוץ>
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const [folder, expectedOffices] = [process.argv[2], Number(process.argv[3])];
const EMPLOYEES = 5;
const ROUNDS = 3;
const LIVE_SECONDS = 5;

const offices = readdirSync(folder)
  .filter(name => /^result-test-office-\d+\.json$/.test(name))
  .map(name => JSON.parse(readFileSync(join(folder, name), 'utf8')))
  .sort((a, b) => a.office.localeCompare(b.office));

function describe(reports) {
  const times = reports.filter(r => r.arrived === 'live').map(r => r.seconds).sort((a, b) => a - b);
  return {
    sent: reports.length,
    saved: reports.filter(r => r.status === 202).length,
    live: times.length,
    onRefresh: reports.filter(r => r.arrived === 'refresh').length,
    missing: reports.filter(r => !r.arrived).length,
    typical: times[Math.ceil(times.length / 2) - 1] ?? 0,
    slowest: times.at(-1) ?? 0,
  };
}

const row = (name, employees, d) =>
  `| ${name} | ${employees} | ${d.sent} | ${d.saved} | ${d.live} | ${d.onRefresh} | ${d.missing} | ${d.typical.toFixed(1)} | ${d.slowest.toFixed(1)} |`;

const reports = offices.flatMap(o => o.reports);
const total = describe(reports);
const signedIn = offices.reduce((sum, o) => sum + o.signedIn, 0);
const expected = expectedOffices * EMPLOYEES * ROUNDS;
const wrongEmployee = reports.filter(r => r.arrived && !r.rightEmployee).length;
const foreign = offices.reduce((sum, o) => sum + o.foreignIncidents, 0);
const late = offices.filter(o => o.secondsLate > 0);

function verdict() {
  if (foreign > 0) return '❌ מנהל ראה תקלות של משרד אחר. צריך לבדוק את זה מיד.';
  if (total.missing > 0) return `❌ ${total.missing} דיווחים לא הגיעו למנהלים.`;
  if (total.sent < expected) return `⚠️ הבדיקה חלקית: נשלחו ${total.sent} דיווחים מתוך ${expected}.`;
  if (wrongEmployee > 0) return `❌ ${wrongEmployee} דיווחים נרשמו על שם העובד הלא נכון.`;
  if (total.onRefresh > 0) return `⚠️ כל הדיווחים הגיעו, אבל ${total.onRefresh} מהם היו מופיעים רק אחרי רענון של העמוד.`;
  if (total.slowest > LIVE_SECONDS) return `⚠️ כל הדיווחים הופיעו לבד, אבל האיטי ביותר חיכה ${total.slowest.toFixed(1)} שניות.`;
  return `✅ כל ${total.sent} הדיווחים הופיעו אצל המנהלים לבד, תוך ${total.slowest.toFixed(1)} שניות לכל היותר.`;
}

console.log(`<div dir="rtl">

## זמן אמת: ${signedIn} עובדים מ-${offices.length} משרדים מדווחים יחד

${verdict()}

| משרד | עובדים | נשלחו | נשמרו | הופיעו לבד | רק אחרי רענון | לא הגיעו | זמן רגיל (שניות) | הכי איטי (שניות) |
|---|---|---|---|---|---|---|---|---|
${offices.map(o => row(o.office, o.signedIn, describe(o.reports))).join('\n')}
${row('**הכול**', signedIn, total)}

הזמן נמדד מהרגע שהעובד שלח ועד שהדיווח הופיע ברשימה של המנהל. בכל אחד מ-${ROUNDS} הסבבים כל העובדים שלחו באותו רגע.
${late.length ? `\n${late.length} משרדים הצטרפו באיחור של עד ${Math.max(...late.map(o => o.secondsLate))} שניות.\n` : ''}
מספר הכתובות השונות מופיע ב-job שנקרא accounts.

</div>`);
