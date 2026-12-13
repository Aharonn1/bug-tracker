// "מה זה בפועל באתר" - לכל יום בשבוע 1, מיפוי קונקרטי בין התיאוריה שנלמדה
// לבין קובץ/קומפוננטה/משאב-Azure אמיתי שקיים כרגע ברפו/בפרודקשן. המטרה:
// לסגור את הפער בין "למדנו על X" לבין "הנה איפה X באמת רץ" - בלי זה,
// החוברת היא תיאוריה מנותקת מהקוד. כל שורה כאן מצטטת נתיב-קובץ/שם-משאב
// שאומת ישירות בקוד (לא שם-כללי כמו "השרת")
export type ImplementationLayer = 'Backend' | 'Frontend' | 'Tests' | 'Azure/Cloud';

export interface ImplementationRow {
  layer: ImplementationLayer;
  item: string; // קובץ/קומפוננטה/משאב, לרוב כ-<code>
  // הסבר-מופשט: מה התפקיד של הפריט הזה במערכת, במילים-יומיומיות, בלי שמות-
  // קבצים/מחלקות - לא תחליף ל-whatItDoes הטכני, תוספת לפניו
  simpleExplanation: string;
  whatItDoes: string;
  tiedTo: string; // קשר לנושא-היום / קטגוריית-OWASP
}

export const WEEK1_DAY1_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item: 'docs/security/ai-threat-mapping.md',
    simpleExplanation:
      '"רשימת-הסיכונים" של המערכת: לכל סכנה מוכרת ב-AI כתוב אם היא נוגעת לנו, ואם כן - מה עשינו נגדה. כמו דוח-בטיחות לבניין, שמתעדכן בכל פעם שמשהו משתנה.',
    whatItDoes:
      'המסמך המלא שממפה את 10 הקטגוריות מול הקוד שלנו בפועל - כל שורה בו מצטטת קובץ/מנגנון אמיתי (לא ניסוח תיאורטי-כללי), ומתעדכן בכל פעם שמשהו באמת נבדק או נבנה.',
    tiedTo: 'הבסיס שימים 2-3 בשבוע הזה בפועל בונים עליו ומעדכנים',
  },
  {
    layer: 'Backend',
    item: 'AppDbContext.cs - HasQueryFilter על כל DbSet (כולל McpToolCallLog)',
    simpleExplanation:
      'מחיצה אוטומטית בין לקוחות: כל משרד רואה רק את המידע של עצמו, והמחיצה בנויה בבסיס - לא תלויה בכך שכל מתכנת יזכור לנעול את הדלת.',
    whatItDoes:
      'בידוד-tenant אוטומטי בכל שאילתה לבסיס-הנתונים, מבוסס על ICurrentTenantProvider שנגזר מה-JWT - לא קוד-בדיקה שמישהו צריך "לזכור" להוסיף בכל endpoint.',
    tiedTo: 'LLM02 (Sensitive Information Disclosure), LLM06 (Excessive Agency)',
  },
  {
    layer: 'Tests',
    item: 'backend.Tests/IncidentMcpToolsTests.cs',
    simpleExplanation:
      'ניסוי שמוכיח שהמחיצה באמת עובדת: מנסים בכוונה לראות מידע של לקוח אחר, ומוודאים שזה נכשל - במקום רק להאמין שזה בסדר.',
    whatItDoes:
      'מוכיח אמפירית (EF Core InMemory אמיתי, לא מוק) ששני tenants עם מספר-תיק זהה לעולם לא רואים זה את הנתון של זה - וגם ש"לא קיים" ו"קיים אצל tenant אחר" חוזרים זהים.',
    tiedTo: 'מענה לשאלת-הסניור של יום 1: "האם ניסינו בפועל, או רק הנחנו?"',
  },
  {
    layer: 'Frontend',
    item: 'AiThreatMappingTable.tsx (מוטבע כאן, בתוך יום 1)',
    simpleExplanation:
      'החלון שבו רואים את רשימת-הסיכונים: אותו מידע כמו המסמך, אבל מוצג כאן בעמוד כך שבאמת קוראים אותו.',
    whatItDoes:
      'מציג את כל 10 השורות של ai-threat-mapping.md כטבלה חיה וסרוקה, לא קובץ Markdown בריפו שאף אחד לא פותח ביום-יום.',
    tiedTo: 'הופך את המיפוי לכלי-עבודה שוטף, לא מסמך-ארכיון',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure OpenAI (ה-endpoint שאליו RcaAgentService.cs פונה בפועל)',
    simpleExplanation:
      '"המוח" עצמו - שירות ה-AI שאנחנו שוכרים מ-Microsoft במקום להחזיק בעצמנו. כל הסיכונים ברשימה נבחנים ביחס לגבול שבין המערכת שלנו לבין השירות הזה.',
    whatItDoes:
      'ה"יעד" שהמיפוי כולו בודק מולו - כל קריאת-AI אמיתית במערכת עוברת דרך שירות מנוהל של Azure, לא מודל-קוד-פתוח שאנחנו מריצים ומתחזקים בעצמנו.',
    tiedTo: 'קובע את ה-trust boundary שכל 10 הקטגוריות ממפות',
  },
];

export const WEEK1_DAY2_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item: 'RcaAgentService.cs - בניית ה-system prompt',
    simpleExplanation:
      'כשמעבירים ל-AI טקסט שהגיע מבחוץ, עוטפים אותו ב"מרכאות" ברורות כדי שיבין שזה מידע ולא פקודה, ומשתילים בהוראות שלנו "סימן-מים" סודי כדי לזהות אם הן דלפו.',
    whatItDoes:
      'תיחום בפועל (<<<UNTRUSTED_DATA_START/END>>>) סביב errorMessage/stackTrace/caseNumber + קבוע SystemPromptCanaryToken ("SP-CANARY-...") המוטבע כהערת-סגירה פנימית בפרומפט.',
    tiedTo: 'LLM01 Prompt Injection, LLM07 System Prompt Leakage',
  },
  {
    layer: 'Backend',
    item: 'RcaReportGroundednessChecker.cs - CheckCanaryLeak',
    simpleExplanation:
      '"גלאי-עשן" שבודק כל תשובה לפני שהיא יוצאת למשתמש: אם מופיע בה סימן-המים הסודי, סימן שההוראות שלנו דלפו - ומתריעים.',
    whatItDoes:
      'בדיקה דטרמיניסטית (regex/string, בלי קריאת-AI נוספת) שרצה על כל דוח אמיתי שחוזר למשתמש - לא רק בבדיקת-חדירה יזומה - ומזהה אם ה-canary דלף.',
    tiedTo: 'נוסף 2026-12-12 כמענה לפער שעלה בשיחה: "איך נדע שזה דלף אם אנחנו לא עוקבים אחרי כל משתמש?"',
  },
  {
    layer: 'Tests',
    item:
      'RcaAgentServiceTests.cs - UntrustedIncidentFields_AreFencedInThePromptSentToTheModel, SystemPrompt_ContainsCanaryTokenAndAntiDisclosureInstruction, ReportContainsCanaryToken_PrependsSecurityWarning_ToReturnedReport',
    simpleExplanation:
      'בדיקות אוטומטיות שמוודאות שה"מרכאות", סימן-המים וגלאי-העשן באמת מחוברים ופועלים - ולא רק כתובים בקוד.',
    whatItDoes:
      'שלושה טסטים שמוכיחים את ה-wiring בפועל (מה שבאמת נשלח/חוזר), לא רק שהקוד "אמור" לעבוד לפי קריאה שלו.',
    tiedTo: 'מענה לשאלת-הסניור של יום 2: בודקים מבנה-פרומפט, לא התנהגות-מודל - אבל זה כן בדיקת-wiring אמיתית',
  },
  {
    layer: 'Frontend',
    item: 'PromptInjectionDefensesTable.tsx (מוטבע כאן, בתוך יום 2)',
    simpleExplanation:
      'לוח-סטטוס של כל אמצעי-ההגנה נגד "השתלת פקודות" ב-AI: מה עשינו, מה לא באחריותנו, ומה החלטנו במודע לא לעשות.',
    whatItDoes:
      '5 שורות - כל טכניקה עם סטטוס עדכני (ממומש-ונבדק / לא-שלנו-לבנות / נשקל-ונדחה) ו"במילים פשוטות".',
    tiedTo: 'מתעד גם מה שהוחלט במפורש לא לבנות (Dual-LLM), לא רק מה שנבנה',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure OpenAI Content Filter (אותו endpoint של RcaAgentService)',
    simpleExplanation:
      '"שומר-סף" של Microsoft שיושב לפני ה-AI ועוצר ניסיונות-תקיפה בוטים עוד לפני שהם מגיעים אליו. לא אנחנו בנינו אותו, אבל בדקנו שהוא באמת עובד.',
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
    simpleExplanation:
      '"הכלים בארגז" שה-AI רשאי להפעיל. הם בנויים כך שאפשר לבחור רק מתפריט סגור - ה-AI לא יכול להמציא לאן לפנות.',
    whatItDoes:
      'שני הכלים הקיימים שה-agent מפעיל: הראשון מקבל enum סגור (לא URL חופשי), השני מוק מלא שלא נוגע במשהו אמיתי.',
    tiedTo: 'הדוגמה הקונקרטית ל"secure by design" מול "lucky so far" שנלמדה היום',
  },
  {
    layer: 'Backend',
    item: 'IncidentMcpTools.cs, McpAuditLogger.cs, McpToolCallLog.cs',
    simpleExplanation:
      '"חלון-קריאה" שדרכו עוזר-AI של הלקוח יכול לשאול על התקלות שלו: רק לקרוא, לא לשנות, בכמות מוגבלת - וכל שאלה נרשמת ביומן.',
    whatItDoes:
      'שלושת כלי-ה-MCP (list_open_incidents / get_incident_by_case_number / list_recent_incidents) שחושפים מידע-תקריות לעוזר-AI *של הלקוח* - קריאה-בלבד, תקרת-50-תוצאות, יומן-ביקורת per-tenant לכל קריאה.',
    tiedTo: 'LLM02/LLM06 - משטח-כלים חיצוני חדש שלא היה קיים כשהמיפוי של יום 1 נכתב במקור',
  },
  {
    layer: 'Backend',
    item: 'Program.cs - app.MapMcp("/mcp").RequireAuthorization().RequireRateLimiting("mcp-tools")',
    simpleExplanation:
      '"הדלת" לחלון-הקריאה: נכנסים רק עם תעודה מזהה, ויש מגבלה כמה פעמים בדקה אפשר לדפוק - כדי שאף אחד לא יציף את השרת.',
    whatItDoes:
      'ה-endpoint האמיתי שחושף את כלי-ה-MCP, ממופה אחרי UseAuthentication()/UseAuthorization(), עם rate-limit policy נפרד (60/דקה) מה-AI endpoints הרגילים.',
    tiedTo: 'LLM10 - כאן ה-AI שמשלם הוא של הלקוח, לא שלנו, אז זו הגנת-עומס-שרת רגילה, לא הגנת-תקציב-AI',
  },
  {
    layer: 'Frontend',
    item: 'ToolSecurityReviewTable.tsx (מוטבע כאן, בתוך יום 3)',
    simpleExplanation:
      'רשימת-בדיקה לכל כלי שה-AI יכול להפעיל: איזה כלי נבדק ונמצא בטוח, ואיזה עוד לא קיים - ויצטרך בדיקה מאפס כשייבנה.',
    whatItDoes:
      '4 שורות - 3 כלים קיימים שסומנו "בטוח", ושורה רביעית (search_code/read_file) שמסומנת במפורש "טרם נבנה", לא מוסתרת.',
    tiedTo: 'מבדיל בין "בטוח כי תוכנן ככה" לבין "עדיין לא נבנה, ידרוש סקירה מאפס"',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure App Service - bugtracker-api-aharon',
    simpleExplanation:
      'השרת בענן שבו כל זה באמת רץ - הכתובת האמיתית שעוזרי-AI של לקוחות מתחברים אליה, לא הדגמה על המחשב שלנו.',
    whatItDoes:
      'המארח האמיתי של endpoint ה-/mcp - עוזר-AI חיצוני אמיתי של הלקוח (MCP client) מתחבר לכתובת production הזו, לא לסימולציה מקומית.',
    tiedTo: 'ההבדל בין "דיברנו על MCP" לבין "יש לנו שרת MCP אמיתי שרץ בענן"',
  },
];

export const WEEK2_DAY1_IMPLEMENTATION: ImplementationRow[] = [
  {
    layer: 'Backend',
    item: 'RcaAgentService.cs:180-293 - ה-system prompt וה-user message',
    simpleExplanation:
      '"חוקי-המשחק" שה-AI מקבל - כל כלל שכתוב שם הוא בעצם הבטחה שה-Eval צריך לבדוק שהיא באמת מתקיימת.',
    whatItDoes:
      'מכיל את כל הכללים שה-Eval Suite בודק: resolved (221-225), no-code (236-237), AZURE_PLATFORM_ISSUE (238-249), תיחום-הזרקה (182-190), ציטוט-קישור (196-200).',
    tiedTo: 'ה"מבחן" נגזר מהפרומפט - כל כלל בלי בדיקה הוא הבטחה שאף אחד לא מוודא',
  },
  {
    layer: 'Backend',
    item: 'RcaReportGroundednessChecker.cs - CheckCodeLocationCitation (:27), CheckCanaryLeak (:90)',
    simpleExplanation:
      'שני "בודקים אוטומטיים" שכבר רצים על כל תשובה אמיתית - זה ה-Eval שכבר יש לנו, גם אם לא קראנו לו ככה.',
    whatItDoes:
      'בדיקות דטרמיניסטיות (בלי AI נוסף) שמופעלות מ-ApplyGroundednessCheck על כל דוח בפרודקשן - online eval לשני כללים מתוך עשרה.',
    tiedTo: 'שאלת-הסניור השנייה: דטרמיניסטי תמיד עדיף כשאפשר - וכאן זה כבר מוכח בפועל',
  },
  {
    layer: 'Tests',
    item: 'backend.Tests/RcaAgentServiceTests.cs, RcaReportGroundednessCheckerTests.cs',
    simpleExplanation:
      'הבדיקות הקיימות בודקות "שהצנרת מחוברת" - מה נשלח למודל ומה חוזר - אבל עם מודל מזויף. הן לא בודקות מה המודל האמיתי עונה.',
    whatItDoes:
      'unit tests עם HTTP מדומה - מוכיחים wiring (תיחום, canary, cache, retry), לא איכות-תשובה. זה ההבדל בין test ל-eval.',
    tiedTo: 'מה שחסר: golden dataset של תקריות + ריצה מול המודל האמיתי',
  },
  {
    layer: 'Frontend',
    item: 'EvalSuitePlanTable.tsx (מוטבע כאן, בתוך יום 1 של שבוע 2)',
    simpleExplanation: 'הטבלה למטה - כל כלל, איך בודקים אותו, ומה מצבו היום.',
    whatItDoes:
      '10 כללים מהפרומפט, כל אחד מסווג לדטרמיניסטי / LLM-as-judge / "סירוב = הצלחה", עם סטטוס עדכני.',
    tiedTo: 'התוצר של "בונים" היום - תכנון, לא קוד-eval עדיין',
  },
  {
    layer: 'Azure/Cloud',
    item: 'Azure OpenAI (אותו deployment של RcaAgentService, temperature 0.1)',
    simpleExplanation:
      'ה-AI שנבדק. גם עם "יצירתיות" נמוכה הוא לא תמיד עונה אותו דבר - לכן מריצים כל מקרה כמה פעמים ומודדים אחוזים.',
    whatItDoes:
      'temperature=0.1 (RcaAgentService.cs:472) מקטין שונות אבל לא מבטל אותה. Azure AI Foundry Evaluation SDK רץ מול אותו משאב - אין צורך בספק חדש.',
    tiedTo: '"עובר 85% מהסט" - מספר שאפשר להשוות בין גרסאות-פרומפט',
  },
];
