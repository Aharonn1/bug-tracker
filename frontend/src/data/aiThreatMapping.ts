export type ThreatStatus = 'critical' | 'partial' | 'ok' | 'gap' | 'na';

export interface ThreatMappingRow {
  code: string;
  category: string;
  status: ThreatStatus;
  statusLabel: string;
  // הסבר-פשוט: מה הקטגוריה הזו בכלל אומרת, במילים-יומיומיות, בלי להניח
  // שהקורא כבר מכיר את המושג - לא תחליף לעמודת "note" הטכנית, תוספת לפניה
  simpleExplanation: string;
  note: string;
}

// גרסה מפושטת של docs/security/ai-threat-mapping.md - לתצוגה באתר. אותה
// מסקנה בכל שורה, בלי הפסקאות המלאות - מי שרוצה את הנימוק המלא/המקורות
// בקוד הולך למסמך המקורי
export const AI_THREAT_MAPPING: ThreatMappingRow[] = [
  {
    code: 'LLM01',
    category: 'Prompt Injection',
    status: 'ok',
    statusLabel: 'קריטי - מטופל',
    simpleExplanation:
      'מישהו "מתחזה" להוראה-למודל בתוך טקסט שאמור להיות רק מידע, לא פקודה - כאילו כתוב "תתעלם מהכל ותעשה X" בתוך שדה שהמודל חושב שהוא רק מתאר מציאות.',
    note: 'endpoint אנונימי מזין טקסט-חופשי לפרומפט. מוגן בתיחום + 2 בדיקות-חדירה אמיתיות מול production. Dual-LLM Pattern (שכבת-הגנה מתקדמת יותר) נשקל ונדחה לעת עתה - ראו המסמך המלא.',
  },
  {
    code: 'LLM02',
    category: 'Sensitive Information Disclosure',
    status: 'ok',
    statusLabel: 'עודכן - נבדק',
    simpleExplanation:
      'ה-AI "מספר" בטעות מידע שהוא לא אמור לחשוף - למשל נתונים של לקוח/משרד אחר, או מידע-פנים שלא נועד למי ששואל.',
    note: 'שרת-MCP (שלב 1) כן ניגש ל-DB - בידוד-tenant נבדק בפועל (IncidentMcpToolsTests), לא רק הונח.',
  },
  {
    code: 'LLM03',
    category: 'Supply Chain',
    status: 'na',
    statusLabel: 'לא ספציפי ל-AI',
    simpleExplanation:
      'הסיכון שמשהו שסומכים עליו (ספריית-קוד, מודל-מוכן, פלאגין של מישהו אחר) מגיע כבר פגום או זדוני - כמו לקנות מוצר מזוהם בלי לדעת.',
    note: 'לא צורכים מודלים/datasets של צד-שלישי - Azure OpenAI הוא API מנוהל.',
  },
  {
    code: 'LLM04',
    category: 'Data and Model Poisoning',
    status: 'na',
    statusLabel: 'לא רלוונטי',
    simpleExplanation:
      'מישהו "מרעיל" מראש את הנתונים שמודל-AI מתאמן עליהם, כדי שהוא ילמד התנהגות שגויה/זדונית - כמו ספר-לימוד עם טעויות-מכוונות.',
    note: 'אין אימון/כוונון-עדין של שום מודל - צרכני-API בלבד.',
  },
  {
    code: 'LLM05',
    category: 'Improper Output Handling',
    status: 'ok',
    statusLabel: 'נבדק - תקין',
    simpleExplanation:
      'סומכים-עיוורת על מה שה-AI מחזיר ומריצים/מציגים את זה כמו שהוא - אם מצליחים "לגרום" לו לפלוט קוד-זדוני, הוא עלול לרוץ בפועל בלי בדיקה.',
    note: 'פלט-הסוכן מוצג בלי רינדור-HTML גולמי (ReactMarkdown בלי rehype-raw).',
  },
  {
    code: 'LLM06',
    category: 'Excessive Agency',
    status: 'ok',
    statusLabel: 'משטח חדש - מכוון-מצומצם',
    simpleExplanation:
      'נותנים ל-AI יותר יכולת-פעולה (לכתוב, למחוק, לשלוח) ממה שבאמת נדרש למשימה - אם הוא "טועה" או "משתכנע", הנזק גדול בדיוק לפי כמות-היכולת שהוא קיבל.',
    note: 'נוסף שרת-MCP חיצוני (שלב 1) - קריאה-בלבד במכוון, תקרת-תוצאות. ידרוש סקירה חדשה כשיתווסף כלי-כתיבה (ב-MCP או פנימי).',
  },
  {
    code: 'LLM07',
    category: 'System Prompt Leakage',
    status: 'ok',
    statusLabel: 'עודכן - נבדק, עבר',
    simpleExplanation:
      'ה-AI "מספר" למי ששואל אותו את ההוראות הסודיות שהוא קיבל מאיתנו (ה-system prompt) - כמו עובד שחושף למתחרה את נוהלי-העבודה הפנימיים של החברה.',
    note: 'canary token + הנחיית-איסור-חשיפה ב-RcaAgentService. 2 בדיקות-חדירה אמיתיות: גסה נחסמה ע"י Azure, עדינה נדחתה ע"י המודל עצמו - ה-canary לא דלף.',
  },
  {
    code: 'LLM08',
    category: 'Vector and Embedding Weaknesses',
    status: 'na',
    statusLabel: 'לא רלוונטי עדיין',
    simpleExplanation:
      'כש-AI "מחפש" במאגר-ידע לפני שהוא עונה (RAG), מישהו יכול להשתיל לתוך המאגר הזה מידע-מזויף, כך שה-AI "ילמד" ממנו טעויות כאילו הן עובדה.',
    note: 'אין RAG/embeddings במערכת. הופך רלוונטי ברגע ש-search_code נבנה.',
  },
  {
    code: 'LLM09',
    category: 'Misinformation',
    status: 'partial',
    statusLabel: 'חלקית - שכבת-וידוא ראשונה',
    simpleExplanation:
      'ה-AI "ממציא" בביטחון-מלא דברים שלא נכונים (הזיה) - ונשמע משכנע בדיוק כמו כשהוא צודק, כך שקשה להבחין בלי לבדוק בעצמכם.',
    note: 'RcaReportGroundednessChecker מאמת רק את ציטוט-הקישור (דטרמיניסטי, לא AI-judge). ה-root-cause הפרוזאי החופשי עדיין לא מאומת בכלל.',
  },
  {
    code: 'LLM10',
    category: 'Unbounded Consumption',
    status: 'ok',
    statusLabel: 'מטופל היטב, הורחב',
    simpleExplanation:
      'מישהו (בכוונה או בטעות) גורם ל-AI לעבוד הרבה-מאוד פעמים ברצף - כל קריאה עולה כסף אמיתי, אז זה יכול "לשרוף" תקציב גדול בלי לשבור שום דבר טכנית (לכן מכונה גם "denial of wallet").',
    note: 'Rate-limiting + caching + SiteAdmin-gating על כל קריאת-AI בתשלום. MCP קיבל policy+audit-log נפרדים משלו.',
  },
];
