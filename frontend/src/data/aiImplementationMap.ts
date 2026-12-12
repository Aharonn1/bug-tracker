// "מה זה בפועל באתר" - לכל יום בשבוע 1, מיפוי קונקרטי בין התיאוריה שנלמדה
// לבין קובץ/קומפוננטה/משאב-Azure אמיתי שקיים כרגע ברפו/בפרודקשן. המטרה:
// לסגור את הפער בין "למדנו על X" לבין "הנה איפה X באמת רץ" - בלי זה,
// החוברת היא תיאוריה מנותקת מהקוד. כל שורה כאן מצטטת נתיב-קובץ/שם-משאב
// שאומת ישירות בקוד (לא שם-כללי כמו "השרת")
export type ImplementationLayer = 'Backend' | 'Frontend' | 'Tests' | 'Azure/Cloud';

export interface ImplementationRow {
  layer: ImplementationLayer;
  item: string; // קובץ/קומפוננטה/משאב, לרוב כ-<code>
  whatItDoes: string;
  tiedTo: string; // קשר לנושא-היום / קטגוריית-OWASP
}

export const WEEK1_DAY1_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item: 'docs/security/ai-threat-mapping.md',
    whatItDoes:
      'המסמך המלא שממפה את 10 הקטגוריות מול הקוד שלנו בפועל - כל שורה בו מצטטת קובץ/מנגנון אמיתי (לא ניסוח תיאורטי-כללי), ומתעדכן בכל פעם שמשהו באמת נבדק או נבנה.',
    tiedTo: 'הבסיס שימים 2-3 בשבוע הזה בפועל בונים עליו ומעדכנים',
  },
  {
    layer: 'Backend',
    item: 'AppDbContext.cs - HasQueryFilter על כל DbSet (כולל McpToolCallLog)',
    whatItDoes:
      'בידוד-tenant אוטומטי בכל שאילתה לבסיס-הנתונים, מבוסס על ICurrentTenantProvider שנגזר מה-JWT - לא קוד-בדיקה שמישהו צריך "לזכור" להוסיף בכל endpoint.',
    tiedTo: 'LLM02 (Sensitive Information Disclosure), LLM06 (Excessive Agency)',
  },
  {
    layer: 'Tests',
    item: 'backend.Tests/IncidentMcpToolsTests.cs',
    whatItDoes:
      'מוכיח אמפירית (EF Core InMemory אמיתי, לא מוק) ששני tenants עם מספר-תיק זהה לעולם לא רואים זה את הנתון של זה - וגם ש"לא קיים" ו"קיים אצל tenant אחר" חוזרים זהים.',
    tiedTo: 'מענה לשאלת-הסניור של יום 1: "האם ניסינו בפועל, או רק הנחנו?"',
  },
  {
    layer: 'Frontend',
    item: 'AiThreatMappingTable.tsx (מוטבע כאן, בתוך יום 1)',
    whatItDoes:
      'מציג את כל 10 השורות של ai-threat-mapping.md כטבלה חיה וסרוקה, לא קובץ Markdown בריפו שאף אחד לא פותח ביום-יום.',
    tiedTo: 'הופך את המיפוי לכלי-עבודה שוטף, לא מסמך-ארכיון',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure OpenAI (ה-endpoint שאליו RcaAgentService.cs פונה בפועל)',
    whatItDoes:
      'ה"יעד" שהמיפוי כולו בודק מולו - כל קריאת-AI אמיתית במערכת עוברת דרך שירות מנוהל של Azure, לא מודל-קוד-פתוח שאנחנו מריצים ומתחזקים בעצמנו.',
    tiedTo: 'קובע את ה-trust boundary שכל 10 הקטגוריות ממפות',
  },
];

export const WEEK1_DAY2_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item: 'RcaAgentService.cs - בניית ה-system prompt',
    whatItDoes:
      'תיחום בפועל (<<<UNTRUSTED_DATA_START/END>>>) סביב errorMessage/stackTrace/caseNumber + קבוע SystemPromptCanaryToken ("SP-CANARY-...") המוטבע כהערת-סגירה פנימית בפרומפט.',
    tiedTo: 'LLM01 Prompt Injection, LLM07 System Prompt Leakage',
  },
  {
    layer: 'Backend',
    item: 'RcaReportGroundednessChecker.cs - CheckCanaryLeak',
    whatItDoes:
      'בדיקה דטרמיניסטית (regex/string, בלי קריאת-AI נוספת) שרצה על כל דוח אמיתי שחוזר למשתמש - לא רק בבדיקת-חדירה יזומה - ומזהה אם ה-canary דלף.',
    tiedTo: 'נוסף 2026-12-12 כמענה לפער שעלה בשיחה: "איך נדע שזה דלף אם אנחנו לא עוקבים אחרי כל משתמש?"',
  },
  {
    layer: 'Tests',
    item:
      'RcaAgentServiceTests.cs - UntrustedIncidentFields_AreFencedInThePromptSentToTheModel, SystemPrompt_ContainsCanaryTokenAndAntiDisclosureInstruction, ReportContainsCanaryToken_PrependsSecurityWarning_ToReturnedReport',
    whatItDoes:
      'שלושה טסטים שמוכיחים את ה-wiring בפועל (מה שבאמת נשלח/חוזר), לא רק שהקוד "אמור" לעבוד לפי קריאה שלו.',
    tiedTo: 'מענה לשאלת-הסניור של יום 2: בודקים מבנה-פרומפט, לא התנהגות-מודל - אבל זה כן בדיקת-wiring אמיתית',
  },
  {
    layer: 'Frontend',
    item: 'PromptInjectionDefensesTable.tsx (מוטבע כאן, בתוך יום 2)',
    whatItDoes:
      '5 שורות - כל טכניקה עם סטטוס עדכני (ממומש-ונבדק / לא-שלנו-לבנות / נשקל-ונדחה) ו"במילים פשוטות".',
    tiedTo: 'מתעד גם מה שהוחלט במפורש לא לבנות (Dual-LLM), לא רק מה שנבנה',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure OpenAI Content Filter (אותו endpoint של RcaAgentService)',
    whatItDoes:
      'נבדק בבדיקת-חדירה חיה מול production - חסם ניסיון-הזרקה גס לפני שהגיע למודל בכלל (תקרית #416).',
    tiedTo: 'שכבת-הגנה של הספק (Azure), לא קוד שאנחנו כתבנו - אבל אומתה בפועל מול production, לא בהנחה',
  },
];

export const WEEK1_DAY3_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item:
      'DiagnosticPlugins.cs - CheckGovernmentGatewayLatencyAsync(TargetGateway) / InspectSmartCardCertificateAsync',
    whatItDoes:
      'שני הכלים הקיימים שה-agent מפעיל: הראשון מקבל enum סגור (לא URL חופשי), השני מוק מלא שלא נוגע במשהו אמיתי.',
    tiedTo: 'הדוגמה הקונקרטית ל"secure by design" מול "lucky so far" שנלמדה היום',
  },
  {
    layer: 'Backend',
    item: 'IncidentMcpTools.cs, McpAuditLogger.cs, McpToolCallLog.cs',
    whatItDoes:
      'שלושת כלי-ה-MCP (list_open_incidents / get_incident_by_case_number / list_recent_incidents) שחושפים מידע-תקריות לעוזר-AI *של הלקוח* - קריאה-בלבד, תקרת-50-תוצאות, יומן-ביקורת per-tenant לכל קריאה.',
    tiedTo: 'LLM02/LLM06 - משטח-כלים חיצוני חדש שלא היה קיים כשהמיפוי של יום 1 נכתב במקור',
  },
  {
    layer: 'Backend',
    item: 'Program.cs - app.MapMcp("/mcp").RequireAuthorization().RequireRateLimiting("mcp-tools")',
    whatItDoes:
      'ה-endpoint האמיתי שחושף את כלי-ה-MCP, ממופה אחרי UseAuthentication()/UseAuthorization(), עם rate-limit policy נפרד (60/דקה) מה-AI endpoints הרגילים.',
    tiedTo: 'LLM10 - כאן ה-AI שמשלם הוא של הלקוח, לא שלנו, אז זו הגנת-עומס-שרת רגילה, לא הגנת-תקציב-AI',
  },
  {
    layer: 'Frontend',
    item: 'ToolSecurityReviewTable.tsx (מוטבע כאן, בתוך יום 3)',
    whatItDoes:
      '4 שורות - 3 כלים קיימים שסומנו "בטוח", ושורה רביעית (search_code/read_file) שמסומנת במפורש "טרם נבנה", לא מוסתרת.',
    tiedTo: 'מבדיל בין "בטוח כי תוכנן ככה" לבין "עדיין לא נבנה, ידרוש סקירה מאפס"',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure App Service - bugtracker-api-aharon',
    whatItDoes:
      'המארח האמיתי של endpoint ה-/mcp - עוזר-AI חיצוני אמיתי של הלקוח (MCP client) מתחבר לכתובת production הזו, לא לסימולציה מקומית.',
    tiedTo: 'ההבדל בין "דיברנו על MCP" לבין "יש לנו שרת MCP אמיתי שרץ בענן"',
  },
];
