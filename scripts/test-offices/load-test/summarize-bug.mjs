// מאחד את התוצאות של כל המשרדים בבדיקת הבאג האמיתי לטבלה אחת.
// שימוש: summarize-bug.mjs <תיקייה עם result-*.json> <כמה משרדים היו אמורים לרוץ>
import { readResults } from './results.mjs';

const [folder, expectedOffices] = [process.argv[2], Number(process.argv[3])];
const EMPLOYEES = 5;
const LIVE_SECONDS = 10;

const offices = readResults(folder);
const sum = field => offices.reduce((total, o) => total + o[field], 0);
const expected = expectedOffices * EMPLOYEES;
const crashed = sum('crashed');
const reported = sum('reported');
const named = sum('named');
const unseen = offices.filter(o => o.crashed > 0 && o.seconds === null).length;
const slowest = Math.max(0, ...offices.map(o => o.seconds ?? 0));
const late = offices.filter(o => o.secondsLate > 0);

function verdict() {
  if (sum('foreignIncidents') > 0) return '❌ מנהל ראה תקלות של משרד אחר. צריך לבדוק את זה מיד.';
  if (reported < crashed) return `❌ העמוד קרס אצל ${crashed} עובדים, אבל האתר דיווח רק על ${reported} מהם.`;
  if (unseen > 0) return `❌ ב-${unseen} משרדים התקלה לא הופיעה לבד אצל המנהל.`;
  if (named < crashed) return `❌ ${crashed - named} עובדים שהעמוד קרס אצלם לא רשומים על התקלה.`;
  if (crashed < expected) return `⚠️ הבדיקה חלקית: העמוד קרס אצל ${crashed} עובדים מתוך ${expected}.`;
  if (slowest > LIVE_SECONDS) return `⚠️ האתר דיווח לבד על הכול, אבל מנהל אחד לפחות חיכה ${slowest.toFixed(1)} שניות.`;
  return `✅ האתר זיהה ודיווח לבד על הקריסה אצל כל ${crashed} העובדים, וכל מנהל ראה אותה תוך ${slowest.toFixed(1)} שניות לכל היותר.`;
}

const row = (name, o, time) => `| ${name} | ${o.signedIn} | ${o.crashed} | ${o.reported} | ${time} | ${o.named} |`;

console.log(`<div dir="rtl">

## באג אמיתי: העמוד קורס אצל ${crashed} עובדים ב-${offices.length} משרדים, ואף אחד לא מדווח

${verdict()}

| משרד | עובדים שנכנסו | העמוד קרס | האתר דיווח לבד | הופיע אצל המנהל אחרי (שניות) | עובדים שרשומים על התקלה |
|---|---|---|---|---|---|
${offices.map(o => row(o.office, o, o.seconds?.toFixed(1) ?? 'לא הופיע')).join('\n')}
${row('**הכול**', { signedIn: sum('signedIn'), crashed, reported, named }, `עד ${slowest.toFixed(1)}`)}

השגיאה: \`${offices.find(o => o.error)?.error ?? 'אין'}\`

הזמן נמדד מהקריסה הראשונה במשרד ועד שהתקלה הופיעה על המסך של המנהל, בלי שהוא רענן. חמש קריסות זהות באותו משרד מתאחדות לתקלה אחת עם חמישה עובדים.
${late.length ? `\n${late.length} משרדים הצטרפו באיחור של עד ${Math.max(...late.map(o => o.secondsLate))} שניות.\n` : ''}
צילומי המסך של העובד ושל המנהל נמצאים ב-Artifacts בתחתית העמוד. מספר הכתובות השונות מופיע ב-job שנקרא accounts.

</div>`);
