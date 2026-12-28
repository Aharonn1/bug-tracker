import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { incidentService } from '../api/incidentService';
import type { IncidentFilters, PagedResult, SystemIncident } from '../types/bug.types';

const PAGE_SIZE = 50;
const STATS_POLL_INTERVAL_MS = 2 * 60 * 1000; // 2 דקות

export const useIncidents = () => {
  const [page, setPage] = useState(1);
  const [filters, setFiltersState] = useState<IncidentFilters>({ unresolvedOnly: false, severity: null, createdOn: null });
  const queryClient = useQueryClient();

  // שינוי פילטר תמיד חוזר לעמוד 1 - אחרת אפשר "להישאר" בעמוד 5 של פילטר
  // קודם שבפילטר החדש כבר לא קיים בכלל
  const setFilters = (change: Partial<IncidentFilters>) => {
    setFiltersState((current) => ({ ...current, ...change }));
    setPage(1);
  };

  const queryKey = ['incidents', 'list', filters, page] as const;
  const statsKey = ['incidents', 'stats'] as const;

  // placeholderData: keepPreviousData - במעבר עמוד/פילטר, הטבלה ממשיכה
  // להציג את הנתונים הישנים עד שהחדשים מגיעים, במקום להבזיק למסך טעינה
  // ריק כל פעם. isLoading נשאר true רק בטעינה האמיתית הראשונה; isFetching
  // מבדיל "יש כבר נתונים, מביאים עדכון ברקע" - משמש לנטרל את הדפדוף
  // בזמן הבאת העמוד הבא, בלי לנקות את הטבלה הקיימת
  const { data, isLoading, isFetching, error, refetch } = useQuery({
    queryKey,
    queryFn: () => incidentService.getAll(filters, page, PAGE_SIZE),
    placeholderData: keepPreviousData,
  });

  // אותו מפתח-אב ('incidents') כמו הרשימה, כדי שגם ה-push ירענן את הספירות.
  // הפולינג נדרש ל-SiteAdmin: אליו השרת לא דוחף תקלות של משרדים אחרים
  const { data: stats, refetch: refetchStats } = useQuery({
    queryKey: [...statsKey, filters.unresolvedOnly],
    queryFn: () => incidentService.getStats(filters.unresolvedOnly),
    placeholderData: keepPreviousData,
    refetchInterval: STATS_POLL_INTERVAL_MS,
  });

  // עדכון ישיר של המטמון אחרי resolve - אותה תחושת מיידיות שהייתה ב-setIncidents
  // הידני, בלי לחכות לסיבוב רשת נוסף על נתון שכבר ידוע לנו. לא throw-ing
  // (mutate, לא mutateAsync) כי זה תואם את ההתנהגות הקודמת - alert מקומי,
  // לא מפיל את הקריאה. reportHandledApiFailure כבר רץ גלובלית (ראו main.tsx)
  const resolveMutation = useMutation({
    mutationFn: ({ id, resolutionNotes }: { id: number; resolutionNotes?: string }) =>
      incidentService.resolve(id, resolutionNotes),
    // מוטציות לא מקבלות retry כברירת מחדל (0) - בצדק, כי רובן לא אידמפוטנטיות
    // (יצירת רשומה פעמיים = כפילות). "לפתור תקרית" כן אידמפוטנטית - קריאה
    // חוזרת לאותה תקרית נותנת בדיוק אותה תוצאה - אז בטוח לנסות שוב על ניתוק
    // רגעי, בלי שהמשתמש יצטרך ללחוץ "פתור" שוב בעצמו
    retry: 2,
    onSuccess: (_, { id, resolutionNotes }) => {
      queryClient.setQueryData(queryKey, (old?: PagedResult<SystemIncident>) =>
        old
          ? {
              ...old,
              items: old.items.map((inc) =>
                inc.incidentId === id
                  ? { ...inc, isResolved: true, resolvedAt: new Date().toISOString(), resolutionNotes: resolutionNotes || inc.resolutionNotes }
                  : inc
              ),
            }
          : old
      );
      queryClient.invalidateQueries({ queryKey: statsKey });
      queryClient.invalidateQueries({ queryKey: ['incidents', 'crossOffice'] });
    },
    onError: (err: Error) => {
      alert(`שגיאה: ${err.message}`);
    },
  });

  return {
    incidents: data?.items ?? [],
    stats,
    totalCount: data?.totalCount ?? 0,
    page,
    setPage,
    pageSize: PAGE_SIZE,
    loading: isLoading,
    fetching: isFetching,
    error: error ? 'כשל בתקשורת מול שרת ה-API' : null,
    filters,
    setFilters,
    reload: () => { refetch(); refetchStats(); },
    resolveIncident: (id: number, resolutionNotes?: string) => resolveMutation.mutate({ id, resolutionNotes }),
  };
};
