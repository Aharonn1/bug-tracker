import { colors } from '../styles/theme';
import { isUnstable, type SpeedResult } from './measureSpeed';

// פירוש מעשי של המהירות הנמדדת, ביחס לתרחיש האמיתי שמטריד את המשתמשים -
// הורדת קבצים כבדים ממערכות ממשלתיות כמו נט המשפט/ההוצאה לפועל. הספים
// נבחרו לפי תחושת המתנה סבירה לקובץ בגודל כמה MB, לא נתון רשמי
export function describeDownloadSpeed(mbps: number): { text: string; color: string } {
  if (mbps >= 10) {
    return { text: 'מהיר מספיק להורדת קבצים כבדים (כמו סריקות מנט המשפט או ההוצאה לפועל) בלי המתנה משמעותית.', color: colors.successSoft };
  }
  if (mbps >= 3) {
    return { text: 'מהירות בינונית - קבצים גדולים או הרבה קבצים ביחד עשויים לקחת זמן ניכר להורדה.', color: colors.warningSoft };
  }
  return { text: 'מהירות נמוכה - צפויה המתנה ארוכה בהורדת קבצים כבדים. זו כנראה הסיבה האמיתית לתחושת האיטיות, לא תקלה אצלנו.', color: colors.dangerSoft };
}

export function describeUploadSpeed(mbps: number): { text: string; color: string } {
  if (mbps >= 5) {
    return { text: 'מהיר מספיק לשידור מסמכים וסריקות בלי המתנה משמעותית.', color: colors.successSoft };
  }
  if (mbps >= 1) {
    return { text: 'מהירות בינונית - שידור של סריקות כבדות או הרבה מסמכים ביחד ייקח זמן.', color: colors.warningSoft };
  }
  return { text: 'מהירות נמוכה - שידור מסמכים צפוי להיות איטי ועלול להיכשל באמצע. כדאי לפנות לספק האינטרנט.', color: colors.dangerSoft };
}

// חשוב כמו המהירות עצמה: העברה של תיק גדול נמשכת הרבה זמן, ומה שקורה כבר
// בבדיקה של כמה שניות יקרה כנראה גם באמצע
export function describeReliability(result: SpeedResult): string | null {
  const failures = result.totalAttempts - result.successCount;
  if (failures > 0) {
    return `זוהו ניתוקים בבדיקה עצמה (${failures} מתוך ${result.totalAttempts} ניסיונות נכשלו) - יש סיכוי ממשי לניתוק גם באמצע העברה של קובץ גדול.`;
  }
  if (isUnstable(result)) {
    return 'החיבור לא יציב: המהירות קופצת בין ניסיון לניסיון. ב-Wi-Fi כדאי להתקרב לנתב או לנסות כבל.';
  }
  return null;
}

// Healthy/Degraded/Down/Unknown - ראו GatewayDiagnosticResult בבקאנד
export function describeGatewayStatus(status: string): { label: string; color: string } {
  switch (status) {
    case 'Healthy':
      return { label: 'נט המשפט מגיב כצפוי', color: colors.successSoft };
    case 'Degraded':
      return { label: 'נט המשפט מגיב, אך באיטיות/בשגיאה', color: colors.warningSoft };
    case 'Down':
      return { label: 'נט המשפט לא מגיב בכלל כרגע', color: colors.dangerSoft };
    default:
      return { label: 'לא ניתן לקבוע סטטוס כרגע', color: colors.textMuted };
  }
}
