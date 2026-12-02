import { useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { incidentService } from '../api/incidentService';
import type { SystemIncident } from '../types/bug.types';

// מרכז את הלוגיקה של הרצת סוכן ה-AI על תקרית ותצוגתה במודאל - משותף בין
// כל מקום שצריך כפתור "חקור/בדוק עם AI" (טבלת התקריות, פאנל הטריאז').
// activeIncident/modalOpen נשארים useState מקומי בכוונה - זה state של UI
// (איזה מודאל פתוח ועל איזו תקרית), לא נתון מהשרת, אז הוא לא שייך ל-React
// Query. onError בונה טקסט שגיאה מקומי ב-agentReport (לא alert/throw) -
// זה הדפדפן המקורי, נשמר כמו שהיה
export function useAgentDiagnosis() {
  const [modalOpen, setModalOpen] = useState(false);
  const [activeIncident, setActiveIncident] = useState<SystemIncident | null>(null);
  // דוח שכבר קיים לתקרית הזו - גם אם הוא נוצר אוטומטית ברקע (AZURE_PLATFORM_ISSUE)
  // וגם אם נוצר מחקירה ידנית קודמת (incident.autoRcaReport). כשהוא קיים, אין
  // צורך לקרוא שוב לסוכן ה-AI; המודאל פשוט מציג אותו מיידית, בלי מסך טעינה
  const [precomputedReport, setPrecomputedReport] = useState<string | null>(null);
  const [precomputedGeneratedAt, setPrecomputedGeneratedAt] = useState<string | null>(null);

  const mutation = useMutation({
    mutationFn: ({ incidentId, force }: { incidentId: number; force: boolean }) =>
      incidentService.diagnoseWithAgent(incidentId, force),
  });

  const runAgent = (incident: SystemIncident) => {
    setActiveIncident(incident);
    setModalOpen(true);

    if (incident.autoRcaReport) {
      setPrecomputedReport(incident.autoRcaReport);
      setPrecomputedGeneratedAt(incident.autoRcaReportGeneratedAt);
      return;
    }

    setPrecomputedReport(null);
    setPrecomputedGeneratedAt(null);
    mutation.mutate({ incidentId: incident.incidentId, force: false });
  };

  // "חקור מחדש" - מתעלם בכוונה מהדוח השמור/שכבר הוצג, ומכריח הרצה טרייה
  // אמיתית מול ה-AI (force=true עוקף גם את מטמון 10 הדקות בשרת)
  const reInvestigate = () => {
    if (!activeIncident) return;
    setPrecomputedReport(null);
    setPrecomputedGeneratedAt(null);
    mutation.mutate({ incidentId: activeIncident.incidentId, force: true });
  };

  const reportText = precomputedReport ?? (mutation.isError
    ? `שגיאה בהפעלת הסוכן: ${mutation.error.message}`
    : (mutation.data?.agentReport ?? null));
  const isLoading = precomputedReport === null && mutation.isPending;

  const modalProps = {
    isOpen: modalOpen,
    onClose: () => setModalOpen(false),
    incidentId: activeIncident?.incidentId ?? null,
    caseNumber: activeIncident?.caseNumber ?? null,
    errorCode: activeIncident?.errorCode ?? null,
    report: reportText,
    isLoading,
    generatedAt: precomputedGeneratedAt ?? mutation.data?.analyzedAt ?? null,
    onReInvestigate: reInvestigate,
    canReInvestigate: !isLoading && reportText !== null,
  };

  return { runAgent, modalProps };
}
