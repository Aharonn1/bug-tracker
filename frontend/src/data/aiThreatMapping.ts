export type ThreatStatus = 'critical' | 'partial' | 'ok' | 'gap' | 'na';

export interface ThreatMappingRow {
  code: string;
  category: string;
  status: ThreatStatus;
  statusLabel: string;
  note: string;
}

// גרסה מפושטת של docs/security/ai-threat-mapping.md - לתצוגה באתר. אותה
// מסקנה בכל שורה, בלי הפסקאות המלאות - מי שרוצה את הנימוק המלא/המקורות
// בקוד הולך למסמך המקורי
export const AI_THREAT_MAPPING: ThreatMappingRow[] = [
  {
    code: 'LLM01',
    category: 'Prompt Injection',
    status: 'critical',
    statusLabel: 'קריטי - מטופל',
    note: 'endpoint אנונימי מזין טקסט-חופשי לפרומפט. מוגן בתיחום + 2 בדיקות-חדירה אמיתיות מול production.',
  },
  {
    code: 'LLM02',
    category: 'Sensitive Information Disclosure',
    status: 'ok',
    statusLabel: 'עודכן - נבדק',
    note: 'שרת-MCP (שלב 1) כן ניגש ל-DB - בידוד-tenant נבדק בפועל (IncidentMcpToolsTests), לא רק הונח.',
  },
  {
    code: 'LLM03',
    category: 'Supply Chain',
    status: 'na',
    statusLabel: 'לא ספציפי ל-AI',
    note: 'לא צורכים מודלים/datasets של צד-שלישי - Azure OpenAI הוא API מנוהל.',
  },
  {
    code: 'LLM04',
    category: 'Data and Model Poisoning',
    status: 'na',
    statusLabel: 'לא רלוונטי',
    note: 'אין אימון/כוונון-עדין של שום מודל - צרכני-API בלבד.',
  },
  {
    code: 'LLM05',
    category: 'Improper Output Handling',
    status: 'ok',
    statusLabel: 'נבדק - תקין',
    note: 'פלט-הסוכן מוצג בלי רינדור-HTML גולמי (ReactMarkdown בלי rehype-raw).',
  },
  {
    code: 'LLM06',
    category: 'Excessive Agency',
    status: 'partial',
    statusLabel: 'משטח חדש - מכוון-מצומצם',
    note: 'נוסף שרת-MCP חיצוני (שלב 1) - קריאה-בלבד במכוון, תקרת-תוצאות. ידרוש סקירה חדשה כשיתווסף כלי-כתיבה (ב-MCP או פנימי).',
  },
  {
    code: 'LLM07',
    category: 'System Prompt Leakage',
    status: 'gap',
    statusLabel: 'לא נבדק',
    note: 'מעולם לא נוסתה דליפת system-prompt - פער פתוח.',
  },
  {
    code: 'LLM08',
    category: 'Vector and Embedding Weaknesses',
    status: 'na',
    statusLabel: 'לא רלוונטי עדיין',
    note: 'אין RAG/embeddings במערכת. הופך רלוונטי ברגע ש-search_code נבנה.',
  },
  {
    code: 'LLM09',
    category: 'Misinformation',
    status: 'gap',
    statusLabel: 'פער פעיל - ערוץ התרחב',
    note: 'אין בדיקה אוטומטית שמוודאת שהסוכן לא מזה. דוח-RCA לא-מאומת נגיש עכשיו גם דרך MCP, לא רק ה-UI.',
  },
  {
    code: 'LLM10',
    category: 'Unbounded Consumption',
    status: 'ok',
    statusLabel: 'מטופל היטב, הורחב',
    note: 'Rate-limiting + caching + SiteAdmin-gating על כל קריאת-AI בתשלום. MCP קיבל policy+audit-log נפרדים משלו.',
  },
];
