import { useMutation } from '@tanstack/react-query';
import type { AzureHealthNarrativeDto } from '../types/telemetry.types';

// גרסה כללית של useAzureHealthNarrative - לא קשורה לפרמטרים של year/month,
// כדי שגם כרטיסי "24 שעות אחרונות" (App Service/SQL) יוכלו להשתמש באותה
// לוגיקה, כל אחד עם ה-fetch הספציפי שלו. אין כאן קיצור-דרך בצד הלקוח -
// כל לחיצה פונה לשרת, שמחזיר מיידית מהמטמון שלו אם רלוונטי
export function useHealthNarrative(fetchFn: (force: boolean) => Promise<AzureHealthNarrativeDto | null>) {
  const mutation = useMutation({
    mutationFn: (force: boolean) => fetchFn(force),
  });

  return {
    narrative: mutation.isError
      ? `שגיאה בהפקת ההסבר: ${mutation.error.message}`
      : (mutation.data?.narrative ?? null),
    generatedAt: mutation.data?.generatedAt ?? null,
    isLoading: mutation.isPending,
    run: (force = false) => mutation.mutate(force),
  };
}
