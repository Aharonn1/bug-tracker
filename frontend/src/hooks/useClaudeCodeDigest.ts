import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { aiUpdatesService } from '../api/aiUpdatesService';

// "בדוק עכשיו" רק דוחף את הבדיקה הבאה להתבצע מיד במקום לחכות ל-PeriodicTimer
// היומי ב-ClaudeCodeUpdateCheckWorker - לא "מחדש" תשובה שכבר קיימת לאותו
// שבוע (אותו עיקרון כמו שאר פיצ'רי ה-AI: לא משלמים שוב בלי שינוי אמיתי)
export function useClaudeCodeDigest() {
  const queryClient = useQueryClient();

  const query = useQuery({
    queryKey: ['claude-code-digest'],
    queryFn: aiUpdatesService.getLatest,
  });

  const checkNow = useMutation({
    mutationFn: aiUpdatesService.checkNow,
    onSuccess: (data) => {
      queryClient.setQueryData(['claude-code-digest'], data);
    },
  });

  return {
    digest: query.data ?? null,
    isLoading: query.isLoading,
    error: query.isError ? (query.error as Error).message : null,
    checkNow: () => checkNow.mutate(),
    isChecking: checkNow.isPending,
    checkError: checkNow.isError ? (checkNow.error as Error).message : null,
  };
}
