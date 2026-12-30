import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import * as signalR from '@microsoft/signalr';
import { API_BASE_URL, AUTH_TOKEN_STORAGE_KEY } from '../config';

const HUB_URL = `${API_BASE_URL}/hubs/incidents`;

// ברירת המחדל של הספרייה מוותרת אחרי 4 ניסיונות (כ-40 שניות), וניתוק ברשת
// סלולרית נמשך לא פעם יותר. כאן לא מוותרים, רק מאטים. התוספת האקראית מפזרת
// את החיבורים מחדש כשהשרת עולה אחרי דיפלוי וכל הלקוחות התנתקו יחד
const RECONNECT_DELAYS_MS = [1000, 5000, 15_000, 30_000];
const MAX_RECONNECT_DELAY_MS = 60_000;

// ה-SiteAdmin מקבל עדכון על תקלות של כל המשרדים. כשהרבה מגיעות יחד, העדכון
// הראשון מרענן מיד והבאים מתאחדים, אחרת כל תקלה הייתה טוענת מחדש את כל הרשימות
const MIN_REFRESH_INTERVAL_MS = 3000;

function reconnectDelayMs(previousAttempts: number): number {
  const base = RECONNECT_DELAYS_MS[previousAttempts] ?? MAX_RECONNECT_DELAY_MS;
  return base * (0.5 + Math.random());
}

// חיבור push בזמן-אמת - תוספת לצד הפולינג הקיים (useNewIncidentsCount,
// useIncidents), לא תחליף מלא: אם החיבור נכשל (רשת ארגונית חוסמת WebSocket,
// ניתוק זמני) הפולינג האיטי יותר עדיין מביא עדכון בסוף - בדיוק אותו עיקרון
// resilience כמו שאר האפליקציה (fallback, לא נקודת-כשל יחידה).
// withAutomaticReconnect מטפל רק בחיבור שנותק אחרי שהצליח; חיבור ראשון
// שנכשל חייב ניסיון חוזר משלנו.
// מחזיר האם החיבור פעיל כרגע, כדי שהפולינג יוכל להאט רק כשיש מי שמחליף אותו
export function useIncidentPushUpdates(): boolean {
  const queryClient = useQueryClient();
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    const token = localStorage.getItem(AUTH_TOKEN_STORAGE_KEY);
    if (!token) return;

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(HUB_URL, {
        accessTokenFactory: () => localStorage.getItem(AUTH_TOKEN_STORAGE_KEY) ?? '',
      })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ({ previousRetryCount }) => reconnectDelayMs(previousRetryCount),
      })
      // ברירת המחדל של הספרייה (Information) מדפיסה "WebSocket connected to..."
      // לקונסול בכל חיבור/חיבור-מחדש מוצלח - רעש שגרתי, לא תקלה. Warning
      // ומעלה עדיין יופיעו אם משהו באמת משתבש
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    // מרעננים גם את התג (newIncidentsCount) וגם את הרשימה עצמה (incidents) -
    // כך תקרית חדשה מופיעה כמעט-מיידית גם למי שכבר על מסך התקריות, לא רק
    // מעדכנת תג בניווט שהוא יבחין בו רק בביקור הבא
    let refreshTimeoutId: ReturnType<typeof setTimeout> | undefined;
    let refreshAgain = false;
    const refresh = () => {
      if (refreshTimeoutId !== undefined) {
        refreshAgain = true;
        return;
      }
      queryClient.invalidateQueries({ queryKey: ['newIncidentsCount'] });
      queryClient.invalidateQueries({ queryKey: ['officesOpenCount'] });
      queryClient.invalidateQueries({ queryKey: ['incidents'] });
      refreshTimeoutId = setTimeout(() => {
        refreshTimeoutId = undefined;
        if (!refreshAgain) return;
        refreshAgain = false;
        refresh();
      }, MIN_REFRESH_INTERVAL_MS);
    };
    connection.on('newIncident', refresh);

    let disposed = false;
    const updateConnected = (value: boolean) => {
      if (!disposed) setConnected(value);
    };

    connection.onreconnecting(() => updateConnected(false));
    connection.onclose(() => updateConnected(false));
    connection.onreconnected(() => {
      updateConnected(true);
      // תקריות שנוצרו בזמן הניתוק לא נדחפו אלינו
      refresh();
    });

    let retryTimeoutId: ReturnType<typeof setTimeout> | undefined;
    const connect = (failedAttempts: number) => {
      connection.start().then(() => updateConnected(true)).catch(() => {
        if (disposed) return;
        retryTimeoutId = setTimeout(() => connect(failedAttempts + 1), reconnectDelayMs(failedAttempts));
      });
    };
    connect(0);

    return () => {
      disposed = true;
      clearTimeout(retryTimeoutId);
      clearTimeout(refreshTimeoutId);
      connection.stop();
    };
  }, [queryClient]);

  return connected;
}
