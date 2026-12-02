import { useMutation } from '@tanstack/react-query';
import { telemetryService } from '../api/telemetryService';

// מרכז את הלוגיקה של "הסבר את החודש" - בניגוד ל-useAgentDiagnosis (תקריות),
// אין כאן קיצור-דרך בצד הלקוח (אין שדה narrative מוכן מראש על ה-DTO
// החודשי) - כל לחיצה פונה לשרת, אבל השרת עצמו מחזיר מה-DB כמעט מיידית
// אם כבר נוצר הסבר לחודש הזה, בלי לשלם שוב ל-AI (ראו AzureHealthNarrativeService)
export function useAzureHealthNarrative() {
  const mutation = useMutation({
    mutationFn: ({ year, month, force }: { year: number; month: number; force: boolean }) =>
      telemetryService.getAzureHealthNarrative(year, month, force),
  });

  return {
    narrative: mutation.isError ? `שגיאה בהפקת ההסבר: ${mutation.error.message}` : (mutation.data?.narrative ?? null),
    generatedAt: mutation.data?.generatedAt ?? null,
    isLoading: mutation.isPending,
    run: (year: number, month: number, force = false) => mutation.mutate({ year, month, force }),
  };
}
