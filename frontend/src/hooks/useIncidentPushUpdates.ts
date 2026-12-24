import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import * as signalR from '@microsoft/signalr';
import { API_BASE_URL, AUTH_TOKEN_STORAGE_KEY } from '../config';

const HUB_URL = `${API_BASE_URL}/hubs/incidents`;

// חיבור push בזמן-אמת - תוספת לצד הפולינג הקיים (useNewIncidentsCount,
// useIncidents), לא תחליף מלא: אם החיבור נכשל (רשת ארגונית חוסמת WebSocket,
// ניתוק זמני) הפולינג האיטי יותר עדיין מביא עדכון בסוף - בדיוק אותו עיקרון
// resilience כמו שאר האפליקציה (fallback, לא נקודת-כשל יחידה).
// withAutomaticReconnect כבר נותן ניסיונות חיבור-מחדש מובנים - לא צריך
// לממש את זה ידנית.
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
      .withAutomaticReconnect()
      // ברירת המחדל של הספרייה (Information) מדפיסה "WebSocket connected to..."
      // לקונסול בכל חיבור/חיבור-מחדש מוצלח - רעש שגרתי, לא תקלה. Warning
      // ומעלה עדיין יופיעו אם משהו באמת משתבש
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    // מרעננים גם את התג (newIncidentsCount) וגם את הרשימה עצמה (incidents) -
    // כך תקרית חדשה מופיעה כמעט-מיידית גם למי שכבר על מסך התקריות, לא רק
    // מעדכנת תג בניווט שהוא יבחין בו רק בביקור הבא
    connection.on('newIncident', () => {
      queryClient.invalidateQueries({ queryKey: ['newIncidentsCount'] });
      queryClient.invalidateQueries({ queryKey: ['incidents'] });
    });

    let disposed = false;
    const updateConnected = (value: boolean) => {
      if (!disposed) setConnected(value);
    };

    connection.onreconnecting(() => updateConnected(false));
    connection.onclose(() => updateConnected(false));
    connection.onreconnected(() => {
      updateConnected(true);
      // תקריות שנוצרו בזמן הניתוק לא נדחפו אלינו
      queryClient.invalidateQueries({ queryKey: ['newIncidentsCount'] });
    });

    connection.start().then(() => updateConnected(true)).catch(() => {
      // best-effort בכוונה - אם זה נכשל (למשל WebSocket חסום), הפולינג
      // הקיים עדיין עובד בלעדיו, אז אין צורך ב-retry ידני כאן
    });

    return () => {
      disposed = true;
      connection.stop();
    };
  }, [queryClient]);

  return connected;
}
