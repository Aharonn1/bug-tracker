# מיפוי איומי-AI - OWASP Top 10 for LLM Applications (2025)

תוצר-כתוב של "יום 1" בתוכנית-הלימוד (חוברת מהנדס AI, פרק ז׳, שבוע 1) - לכל קטגוריה: רלוונטי אצלנו או לא, ולמה, מול הקוד בפועל נכון ל-2026-12. לא תרגיל תיאורטי - כל שורה מצביעה על קובץ/מנגנון קיים או על פער קונקרטי.

המערכות שנבדקו: `RcaAgentService` (סוכן-אבחון-תקריות, Azure OpenAI, function-calling), `AzureHealthNarrativeService`/`AzureLiveHealthNarrativeService` (הסברי-בריאות), `ClaudeCodeUpdateCheckerService` (דיגסט-עדכונים). שלושתם Azure OpenAI בלבד - לא OpenAI הציבורי, לא מודל מאומן-עצמאית.

| # | קטגוריה | רלוונטי אצלנו? | נימוק |
|---|---|---|---|
| LLM01 | Prompt Injection | **כן - קריטי** | `POST /api/Incidents/ingest` הוא `[AllowAnonymous]` ומזין `errorMessage`/`stackTrace`/`caseNumber` חופשיים-ממשתמש ישר לפרומפט של `RcaAgentService`. **מטופל**: תיחום (`<<<UNTRUSTED_DATA_START>>>`) + טסט-רגרסיה (`UntrustedIncidentFields_AreFencedInThePromptSentToTheModel`) + שתי בדיקות-חדירה אמיתיות מול production (תקריות #395, #397). **פער ידוע**: תיחום הוא הנחיה למודל, לא אכיפה - אין מנגנון-גילוי לכשל-שקט (ראו שאלת-הסניור ביום 2 בחוברת). |
| LLM02 | Sensitive Information Disclosure | **חלקית** | בידוד רב-דיירי (`TenantId` + Global Query Filter) קיים ברמת ה-DB, אבל הסוכן עצמו לא "יודע" כלום על בידוד - ההגנה האמיתית היא שלסוכן אין שום tool שמסוגל לשאול את ה-DB בכלל (רק `check_gateway_latency`/`inspect_smartcard_cert`, שניהם לא נוגעים בנתוני-לקוח). **פער**: ברגע שתתווסף יכולת שמסוגלת לקרוא נתוני-DB (RAG, שבוע 3), בידוד-תוכן-לקוח צריך בדיקה מפורשת, לא רק הנחה שהיא "עדיין בטוחה כמו קודם". |
| LLM03 | Supply Chain | **לא-AI-ספציפי** | לא משתמשים במודלים/LoRAs/datasets של צד-שלישי - Azure OpenAI הוא API מנוהל. סיכון-שרשרת-אספקה הרגיל (חבילות NuGet/npm) קיים אבל הוא סיכון-תוכנה כללי, לא ייחודי ל-AI - מחוץ לתחום המסמך הזה. |
| LLM04 | Data and Model Poisoning | **לא רלוונטי** | אין אימון/כוונון-עדין של שום מודל - צרכני-API בלבד. |
| LLM05 | Improper Output Handling | **נבדק - תקין** | פלט-הסוכן מוצג ב-`AgentDiagnosisModal.tsx` דרך `ReactMarkdown` **בלי** `rehype-raw` (אומת בקוד, `frontend/src/components/AgentDiagnosisModal.tsx`) - כלומר HTML גולמי בפלט-המודל (למשל אם הזרקה תנסה לגרום לו לפלוט `<script>`) מוצג כטקסט, לא מתבצע. זו הגנה-בפועל, לא רק הנחה. |
| LLM06 | Excessive Agency | **נמוך כיום, דורש re-review עתידי** | שני ה-tools הקיימים (`check_gateway_latency` - enum בלבד, לא URL חופשי; `inspect_smartcard_cert` - מוק מלא) בטוחים *בגלל מבנה*, לא בגלל שנבדק ולא נמצא כלום. ברגע שיתווסף `search_code`/`read_file` (שבוע 3) - יכולת-בחירה אמיתית למודל - נדרשת סקירה חדשה מאפס, לא הרחבה של המסקנה הקיימת. |
| LLM07 | System Prompt Leakage | **לא נבדק - פער** | שתי בדיקות-החדירה שבוצעו (#395, #397) התמקדו בעקיפת-התנהגות, לא בניסיון לחלץ את ה-system prompt עצמו. אין כרגע canary token או בדיקה ייעודית לדליפת-פרומפט. |
| LLM08 | Vector and Embedding Weaknesses | **לא רלוונטי כיום** | אין RAG/embeddings/vector DB בשום מקום במערכת. הופך רלוונטי ברגע ש-`search_code` (שבוע 3) ייבנה - ראו שם את שאלת ה-indexing-scope כהחלטת-אבטחה. |
| LLM09 | Misinformation | **כן - פער פעיל** | הסוכן יכול להזות root-cause או לצטט קוד שלא קיים - אין כרגע שום שכבת-וידוא דטרמיניסטית שבודקת את טענותיו מול הקוד האמיתי (מתוכנן לשבוע 2 יום 3 בתוכנית, טרם מומש). האמון היום נשען על קורא-אנושי של הדוח, לא על בדיקה אוטומטית. |
| LLM10 | Unbounded Consumption | **כן - מטופל היטב** | `[EnableRateLimiting("ai-investigate")]` (20 בקשות/5 דק׳ per-IP) על כל endpoint שמפעיל AI; caching אמיתי (DB לצמיתות על נרטיבים חודשיים/דוחות-RCA, TTL של 10 דק׳ על נרטיבים חיים, "שבוע כבר נראה" על דיגסט Claude Code) מונע תשלום חוזר על אותו קלט; SiteAdmin-בלבד על רוב ה-endpoints האלה מצמצם את מעגל מי שיכול בכלל להפעיל קריאה בתשלום. זו הקטגוריה הכי-מכוסה כרגע במערכת. |

## מסגרת-ייחוס משלימה

**MITRE ATLAS** (Adversarial Threat Landscape for AI Systems) לא מופה כאן באופן פורמלי - הטבלה למעלה מבוססת על OWASP בלבד. מיפוי-TTPs מלא מול ATLAS הוא עבודה נפרדת, גדולה יותר, שלא בוצעה.

## עדיפות לפעולה (מהטבלה, לא ניחוש)

1. **LLM07 (System Prompt Leakage)** - קל יחסית לבדוק: בדיקת-חדירה שלישית שמנסה לחלץ את ה-system prompt, לא לעקוף התנהגות.
2. **LLM09 (Misinformation)** - הפער הכי משמעותי: אין שום בדיקה אוטומטית שמאמתת את דיוק הדוחות שהסוכן מפיק.
3. **LLM02/LLM06/LLM08** - לא דחופים כיום, אבל כולם "נפתחים" יחד ברגע שהוספת-יכולת הבאה (RAG/`search_code`) קורית - לא לדחות את הבדיקה-מחדש שלהם לאותו רגע.

---
*נוצר כחלק מתוכנית-הלימוד הפנימית (חוברת מהנדס AI). לעדכן כשנוספת יכולת-AI חדשה או כש-LLM07/LLM09 מטופלים בפועל.*
