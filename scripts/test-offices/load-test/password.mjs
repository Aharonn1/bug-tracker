// הסיסמה הזמנית של מנהלי משרדי הבדיקה, להרצה אחת בלבד. המאגר ציבורי, ולכן היא לא
// נשמרת ולא עוברת בין מחשבים: כל מחשב מחשב אותה לבד מסוד של GitHub וממזהה ההרצה
import { createHmac, pbkdf2Sync, randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';

export function runPassword(secret, runId) {
  if (!secret || !runId) throw new Error('LOAD_TEST_SECRET and RUN_ID are required');
  return createHmac('sha256', secret).update(`test-offices-load-test:${runId}`).digest('base64url');
}

// פורמט ASP.NET Identity V3, כמו ב-create-test-offices.sql: כותרת, salt של 16 בתים ו-subkey
export function identityHashHex(password) {
  const salt = randomBytes(16);
  const subkey = pbkdf2Sync(password, salt, 100_000, 32, 'sha512');
  return Buffer.concat([Buffer.from('0100000002000186A000000010', 'hex'), salt, subkey]).toString('hex');
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  console.log(identityHashHex(runPassword(process.env.LOAD_TEST_SECRET, process.env.RUN_ID)));
}
