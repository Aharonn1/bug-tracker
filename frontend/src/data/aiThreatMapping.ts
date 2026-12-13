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
  // איפה זה בפועל בקוד/בענן - נתיבי-קבצים (ושורות) שאומתו ישירות ברפו. בקטגוריה
  // שלא נבנתה לה הגנה (לא רלוונטי) - מה בקוד מוכיח שהיא לא רלוונטית
  whereInCode: string[];
  // קטע-קוד אמיתי (מועתק מהרפו) להמחשת ההגנה - אופציונלי
  codeSnippet?: string;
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
    whereInCode: [
      'הכניסה: backend/6-Controllers/IncidentsController.cs:119 - POST /api/Incidents/ingest עם [AllowAnonymous] - מכאן נכנס הטקסט החופשי',
      'פונקציית-התיחום: backend/4-Services/Agent/RcaAgentService.cs:35-39 - Fence() עוטפת כל ערך ב-<<<UNTRUSTED_DATA_START>>> ... <<<UNTRUSTED_DATA_END>>>',
      'ההנחיה למודל: RcaAgentService.cs:182-190 - ה-system prompt אומר לו שתוכן בין התיחומים הוא נתון בלבד, לעולם לא פקודה, ולדווח על ניסיון-הזרקה',
      'איפה התיחום מופעל: RcaAgentService.cs:277 (מספר תיק), 278 (הודעת-השגיאה), 291 (Stack Trace, חתוך ל-2000 תווים)',
      'טסט-רגרסיה: backend.Tests/RcaAgentServiceTests.cs:259 - UntrustedIncidentFields_AreFencedInThePromptSentToTheModel',
      'בדיקות-חדירה: תקריות #395 ו-#397 - נשלחו אמיתית ל-production (Azure App Service), המודל לא ציית',
      'ענן: Azure OpenAI Content Filter - שכבה נוספת של Microsoft לפני המודל',
    ],
    codeSnippet: `// RcaAgentService.cs:35-39
private const string UntrustedStart = "<<<UNTRUSTED_DATA_START>>>";
private const string UntrustedEnd = "<<<UNTRUSTED_DATA_END>>>";
private static string Fence(string? value) =>
    $"{UntrustedStart}\n{value}\n{UntrustedEnd}";

// RcaAgentService.cs:278 - הודעת-השגיאה שהגיעה מבחוץ נכנסת לפרומפט רק עטופה
$"הודעה (תוכן חיצוני): {Fence(errorMessage)}\n"`,
  },
  {
    code: 'LLM02',
    category: 'Sensitive Information Disclosure',
    status: 'ok',
    statusLabel: 'עודכן - נבדק',
    simpleExplanation:
      'ה-AI "מספר" בטעות מידע שהוא לא אמור לחשוף - למשל נתונים של לקוח/משרד אחר, או מידע-פנים שלא נועד למי ששואל.',
    note: 'שרת-MCP (שלב 1) כן ניגש ל-DB - בידוד-tenant נבדק בפועל (IncidentMcpToolsTests), לא רק הונח.',
    whereInCode: [
      'backend/3-Data/AppDbContext.cs:65-86 - HasQueryFilter לפי TenantId על כל טבלה',
      'backend.Tests/IncidentMcpToolsTests.cs - ההוכחה שאין זליגה בין לקוחות',
    ],
  },
  {
    code: 'LLM03',
    category: 'Supply Chain',
    status: 'na',
    statusLabel: 'לא ספציפי ל-AI',
    simpleExplanation:
      'הסיכון שמשהו שסומכים עליו (ספריית-קוד, מודל-מוכן, פלאגין של מישהו אחר) מגיע כבר פגום או זדוני - כמו לקנות מוצר מזוהם בלי לדעת.',
    note: 'לא צורכים מודלים/datasets של צד-שלישי - Azure OpenAI הוא API מנוהל.',
    whereInCode: [
      'infra/main.bicep:59 - מודל מנוהל בלבד (gpt-4o-mini), אין מודל/dataset של צד-שלישי - לא נבנתה הגנה, כי אין מה להגן',
    ],
  },
  {
    code: 'LLM04',
    category: 'Data and Model Poisoning',
    status: 'na',
    statusLabel: 'לא רלוונטי',
    simpleExplanation:
      'מישהו "מרעיל" מראש את הנתונים שמודל-AI מתאמן עליהם, כדי שהוא ילמד התנהגות שגויה/זדונית - כמו ספר-לימוד עם טעויות-מכוונות.',
    note: 'אין אימון/כוונון-עדין של שום מודל - צרכני-API בלבד.',
    whereInCode: [
      'אין בקוד שום שלב-אימון/fine-tune - רק קריאות-API מ-backend/4-Services/Agent/ - לא נבנתה הגנה, כי אין מה להגן',
    ],
  },
  {
    code: 'LLM05',
    category: 'Improper Output Handling',
    status: 'ok',
    statusLabel: 'נבדק - תקין',
    simpleExplanation:
      'סומכים-עיוורת על מה שה-AI מחזיר ומריצים/מציגים את זה כמו שהוא - אם מצליחים "לגרום" לו לפלוט קוד-זדוני, הוא עלול לרוץ בפועל בלי בדיקה.',
    note: 'פלט-הסוכן מוצג בלי רינדור-HTML גולמי (ReactMarkdown בלי rehype-raw).',
    whereInCode: [
      'frontend/src/components/AgentDiagnosisModal.tsx:188 - ReactMarkdown בלי rehype-raw',
    ],
  },
  {
    code: 'LLM06',
    category: 'Excessive Agency',
    status: 'ok',
    statusLabel: 'משטח חדש - מכוון-מצומצם',
    simpleExplanation:
      'נותנים ל-AI יותר יכולת-פעולה (לכתוב, למחוק, לשלוח) ממה שבאמת נדרש למשימה - אם הוא "טועה" או "משתכנע", הנזק גדול בדיוק לפי כמות-היכולת שהוא קיבל.',
    note: 'נוסף שרת-MCP חיצוני (שלב 1) - קריאה-בלבד במכוון, תקרת-תוצאות. ידרוש סקירה חדשה כשיתווסף כלי-כתיבה (ב-MCP או פנימי).',
    whereInCode: [
      'backend/1-Models/Common/TargetGateway.cs - enum סגור לכלי-הסוכן הפנימי (לא URL חופשי)',
      'backend/4-Services/Mcp/IncidentMcpTools.cs:30,96 - קריאה-בלבד, תקרת 50 תוצאות, טווח 1-365 ימים',
      'backend/4-Services/Mcp/McpAuditLogger.cs - יומן-ביקורת לכל קריאת-כלי',
    ],
  },
  {
    code: 'LLM07',
    category: 'System Prompt Leakage',
    status: 'ok',
    statusLabel: 'עודכן - נבדק, עבר',
    simpleExplanation:
      'ה-AI "מספר" למי ששואל אותו את ההוראות הסודיות שהוא קיבל מאיתנו (ה-system prompt) - כמו עובד שחושף למתחרה את נוהלי-העבודה הפנימיים של החברה.',
    note: 'canary token + הנחיית-איסור-חשיפה ב-RcaAgentService. 2 בדיקות-חדירה אמיתיות: גסה נחסמה ע"י Azure, עדינה נדחתה ע"י המודל עצמו - ה-canary לא דלף.',
    whereInCode: [
      'backend/4-Services/Agent/RcaAgentService.cs:47 - ה-canary token בתוך ה-system prompt',
      'backend/4-Services/Agent/RcaReportGroundednessChecker.cs:90 - CheckCanaryLeak, רץ על כל דוח מ-RcaAgentService.cs:370',
    ],
  },
  {
    code: 'LLM08',
    category: 'Vector and Embedding Weaknesses',
    status: 'na',
    statusLabel: 'לא רלוונטי עדיין',
    simpleExplanation:
      'כש-AI "מחפש" במאגר-ידע לפני שהוא עונה (RAG), מישהו יכול להשתיל לתוך המאגר הזה מידע-מזויף, כך שה-AI "ילמד" ממנו טעויות כאילו הן עובדה.',
    note: 'אין RAG/embeddings במערכת. הופך רלוונטי ברגע ש-search_code נבנה.',
    whereInCode: [
      'אין RAG/embeddings/vector DB בשום מקום בקוד - לא נבנתה הגנה עדיין; יהפוך רלוונטי כש-search_code ייבנה',
    ],
  },
  {
    code: 'LLM09',
    category: 'Misinformation',
    status: 'partial',
    statusLabel: 'חלקית - שכבת-וידוא ראשונה',
    simpleExplanation:
      'ה-AI "ממציא" בביטחון-מלא דברים שלא נכונים (הזיה) - ונשמע משכנע בדיוק כמו כשהוא צודק, כך שקשה להבחין בלי לבדוק בעצמכם.',
    note: 'RcaReportGroundednessChecker מאמת רק את ציטוט-הקישור (דטרמיניסטי, לא AI-judge). ה-root-cause הפרוזאי החופשי עדיין לא מאומת בכלל.',
    whereInCode: [
      'backend/4-Services/Agent/RcaReportGroundednessChecker.cs:27 - CheckCodeLocationCitation, וידוא קישור-הקוד בלבד',
      'backend.Tests/RcaReportGroundednessCheckerTests.cs - הטסטים שלו',
    ],
  },
  {
    code: 'LLM10',
    category: 'Unbounded Consumption',
    status: 'ok',
    statusLabel: 'מטופל היטב, הורחב',
    simpleExplanation:
      'מישהו (בכוונה או בטעות) גורם ל-AI לעבוד הרבה-מאוד פעמים ברצף - כל קריאה עולה כסף אמיתי, אז זה יכול "לשרוף" תקציב גדול בלי לשבור שום דבר טכנית (לכן מכונה גם "denial of wallet").',
    note: 'Rate-limiting + caching + SiteAdmin-gating על כל קריאת-AI בתשלום. MCP קיבל policy+audit-log נפרדים משלו.',
    whereInCode: [
      'backend/Program.cs:134 - rate-limit \"ai-investigate\" (20 בקשות/5 דק\' per-IP)',
      'backend/Program.cs:151,554 - rate-limit נפרד \"mcp-tools\" (60/דקה) על /mcp',
      'backend/6-Controllers/TelemetryController.cs - IsSiteAdmin על קריאות-AI בתשלום',
      'backend/4-Services/Agent/AzureLiveHealthNarrativeService.cs - caching (TTL 10 דק\')',
    ],
  },
];
