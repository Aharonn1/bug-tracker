export interface LoadTestCounts {
  total: number;
  success: number;
  blocked: number; // 429 - ההגנה של השרת, לא תקלה
  timedOut: number;
  otherFailed: number;
}

export type LoadTestTarget = 'light' | 'incidents';

const PASS_RATE = 70;

// בקשה שנחסמה בכוונה לא מעידה על מהירות השרת, ולכן לא נכנסת לאחוז
export function successRate({ total, success, blocked }: LoadTestCounts): number | null {
  const handled = total - blocked;
  return handled > 0 ? (success / handled) * 100 : null;
}

export function loadTestVerdict(target: LoadTestTarget, counts: LoadTestCounts): { ok: boolean; lines: string[] } {
  const rate = successRate(counts);
  const ok = rate !== null && rate >= PASS_RATE;
  const lines: string[] = [];

  if (counts.blocked > 0) {
    lines.push(
      `${counts.blocked} בקשות נחסמו בכוונה (429). השרת מקבל עד 300 בקשות בדקה מכל כתובת אינטרנט, ומגביל גם כמה בקשות מטופלות בו-זמנית. זו הגנה שעבדה, לא תקלה, ולכן הן לא נספרות באחוז ההצלחה.`
    );
  }

  if (rate === null) {
    lines.push('כל הבקשות נחסמו, ולכן אי אפשר ללמוד מההרצה הזאת על מהירות השרת. המתינו דקה והריצו שוב.');
  } else if (ok) {
    lines.push('רוב הבקשות שהשרת טיפל בהן נענו בזמן.');
  } else if (target === 'light') {
    lines.push('גם בקשה קלה לא נענתה כמו שצריך. ההאטה היא כנראה בשרת, בחיבור למסד הנתונים או ברשת, ולא בשאילתות הכבדות.');
  } else {
    lines.push('רוב הבקשות שהשרת טיפל בהן לא נענו בזמן. כדי לדעת אם הסיבה היא השאילתות, המתינו דקה והריצו את הבדיקה הקלה. אם היא מהירה, ההאטה היא בשליפת הרשימה.');
  }

  return { ok, lines };
}
