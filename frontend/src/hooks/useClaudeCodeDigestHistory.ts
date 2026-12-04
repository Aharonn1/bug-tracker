import { useQuery } from '@tanstack/react-query';
import { aiUpdatesService } from '../api/aiUpdatesService';

// כל השבועות שנבדקו עד כה (לא רק האחרון) - מזין את טבלת-ההיסטוריה
// המלאה בעמוד, בניגוד ל-useClaudeCodeDigest שמחזיק רק את השבוע האחרון
// (כרטיס + כפתור "בדוק עכשיו")
export function useClaudeCodeDigestHistory() {
  const query = useQuery({
    queryKey: ['claude-code-digest-history'],
    queryFn: aiUpdatesService.getAll,
  });

  return {
    digests: query.data ?? [],
    isLoading: query.isLoading,
    error: query.isError ? (query.error as Error).message : null,
  };
}
