import React, { useEffect, useState } from 'react';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from '../components/ui/Card';
import { SectionHeader } from '../components/ui/SectionHeader';
import { SpeedResultBox } from '../components/SpeedResultBox';
import { ActionButton } from '../components/ui/ActionButton';
import { describeGatewayStatus } from '../utils/describeConnection';
import { measureDownload, measureUpload, monitorDownloadOnce, type SpeedResult } from '../utils/measureSpeed';
import { telemetryService } from '../api/telemetryService';
import type { GatewayDiagnosticResult } from '../types/telemetry.types';
import { InfoButton } from '../components/ui/InfoButton';
import { ProviderCredit } from '../components/ui/ProviderCredit';
import { MetricInfoModal, type MetricExplain } from '../components/ui/MetricInfoModal';

const SPEED_TEST_EXPLAIN: MetricExplain = {
  source: 'frontend',
  body: [
    'הורדה: הדפדפן מוריד קובץ בדיקה (5MB) שיושב על האתר, 5 פעמים ברצף, ומודד זמן בפועל. בחיבור איטי הוא עוצר אחרי 8 שניות ומחשב לפי מה שכבר ירד.',
    'העלאה: הדפדפן שולח לשרת שלנו נתונים אקראיים, 5 פעמים ברצף, והשרת זורק אותם. הגודל מתאים את עצמו למהירות, עד 2MB בכל פעם.',
    'המטרה: להבחין בין בעיה ברשת של הלקוח לבין בעיה אצלנו או במערכת חיצונית - אם ההורדה מהאתר שלנו עצמו איטית, זה מצביע על הרשת המקומית, לא על נט המשפט.',
  ],
  qa: [
    { q: 'זה בודק את המהירות מול השרת שלנו, או מול נט המשפט?', a: 'מול השרת שלנו בלבד - קובץ בדיקה שיושב אצלנו. זה בכוונה, כדי לבודד אם האיטיות היא ברשת של הלקוח עצמה.' },
    { q: 'זה שולח מידע לשרת כשהוא בודק?', a: 'רק נתונים אקראיים, כדי למדוד את מהירות ההעלאה. הם נזרקים מיד. שום קובץ או פרט של המשתמש לא נשלח, והתוצאה לא נשמרת אצלנו.' },
    { q: 'למה ההעלאה חשובה?', a: 'שידור מסמכים לנט המשפט או להוצאה לפועל תלוי במהירות ההעלאה. בהרבה חיבורים היא נמוכה בהרבה ממהירות ההורדה.' },
    { q: 'למה 5 ניסיונות ולא בדיקה אחת?', a: 'כדי לתפוס גם יציבות, לא רק מהירות רגעית - ניתוק חוזר בכמה ניסיונות קצרים מנבא התנהגות דומה גם בהורדה ארוכה אמיתית.' },
  ],
};

const GATEWAY_CHECK_EXPLAIN: MetricExplain = {
  source: 'backend',
  body: [
    'זו קריאה אמיתית לשרת שלנו (endpoint ייעודי), שבתורו פונה בפועל אל נט המשפט ומודד זמן תגובה - אותו קוד בדיוק שסוכן ה-AI משתמש בו לאבחון תקריות.',
    'אין כאן שום הדמיה - זו בדיקת HTTP אמיתית מול המערכת הממשלתית, לא נתון מדומה.',
  ],
  qa: [
    { q: 'זו בדיקה אמיתית מול נט המשפט, או סימולציה?', a: 'אמיתית - קריאת HTTP בפועל מהשרת שלנו אל court.gov.il, לא נתון מדומה.' },
    { q: 'זה אותו מנגנון שסוכן ה-AI משתמש בו?', a: 'כן, בדיוק אותה פונקציה בקוד השרת - כאן היא מופעלת ישירות על ידי המשתמש, לא דרך הסוכן.' },
    { q: 'אם נט המשפט למטה, זה אומר שהבעיה אצלנו?', a: 'ההפך - זה בדיוק מה שהבדיקה הזו נועדה להראות: שהבעיה במערכת הממשלתית החיצונית, לא אצלנו.' },
  ],
};

const LIVE_MONITOR_EXPLAIN: MetricExplain = {
  source: 'frontend',
  body: [
    'זה לא שירות ניטור שרץ בשרת - זה לופ בדפדפן של המשתמש עצמו, שחוזר כל 10 שניות על שני הדברים למעלה (מהירות + נט המשפט) כל עוד הטאב פתוח.',
    'התוצאות נשמרות רק בזיכרון הדפדפן של אותו משתמש, לא נשלחות או נשמרות אצלנו - אם הטאב נסגר, המעקב וההיסטוריה נעלמים.',
  ],
  qa: [
    { q: 'זה רץ בשרת ברקע גם אם המשתמש סוגר את הטאב?', a: 'לא - זה תלוי לגמרי בטאב פתוח בדפדפן. אם הטאב נסגר, המעקב נעצר והנתונים נעלמים.' },
    { q: 'התוצאות נשמרות אצלנו לניתוח מאוחר יותר?', a: 'לא - זה נשאר רק בזיכרון הדפדפן של אותו משתמש, לא נשלח לשרת ולא נשמר ב-DB.' },
    { q: 'למה זה נעצר אוטומטית אחרי 30 דקות?', a: 'רשת ביטחון - כדי שמישהו לא ישאיר את זה רץ שעות בלי לב לב, תוך צריכת רוחב-פס מתמשכת.' },
  ],
};

interface LiveLogEntry {
  time: string;
  mbps: number | null;
  netMishpatStatus: string | null;
}

// כל כמה שניות המוניטור החי דוגם מחדש - לא מהיר מדי (עלות דאטה מצטברת
// לאורך זמן ארוך), ולא איטי מדי (אחרת ניתוק קצר באמצע עלול "ליפול בין
// הכיסאות" ולא להירשם בכלל)
const MONITOR_INTERVAL_MS = 10_000;
// עצירה אוטומטית אחרי כ-30 דקות - רשת ביטחון למקרה שמישהו שוכח שהמעקב
// עדיין רץ ברקע ומשאיר אותו פתוח שעות
const MAX_MONITOR_TICKS = 180;

type AsyncState<T> =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'done'; data: T }
  | { status: 'error'; message: string };

const NetworkDiagnosticsPage: React.FC = () => {
  const [speedTest, setSpeedTest] = useState<AsyncState<{ provider: string | null; download: SpeedResult; upload: SpeedResult }>>({ status: 'idle' });
  const [gatewayCheck, setGatewayCheck] = useState<AsyncState<GatewayDiagnosticResult>>({ status: 'idle' });
  const [infoOpen, setInfoOpen] = useState<'speed' | 'gateway' | 'monitor' | null>(null);

  const runSpeedTest = async () => {
    setSpeedTest({ status: 'loading' });
    try {
      // תוספת בלבד: כישלון בזיהוי הספק לא מפיל את בדיקת המהירות
      const provider = await telemetryService.getMyInternetProvider().then((r) => r.provider, () => null);
      // בזה אחר זה: יחד הן היו מאטות זו את זו
      const download = await measureDownload();
      const upload = await measureUpload();
      setSpeedTest({ status: 'done', data: { provider, download, upload } });
    } catch (err: any) {
      setSpeedTest({ status: 'error', message: err?.message || 'בדיקת המהירות נכשלה' });
    }
  };

  const runGatewayCheck = async () => {
    setGatewayCheck({ status: 'loading' });
    try {
      const data = await telemetryService.getNetMishpatStatus();
      setGatewayCheck({ status: 'done', data });
    } catch (err: any) {
      setGatewayCheck({ status: 'error', message: err?.message || 'בדיקת נט המשפט נכשלה' });
    }
  };

  // מעקב חי - רץ כל MONITOR_INTERVAL_MS, מתועד כ-useEffect (לא לולאה ידנית)
  // כדי שה-cleanup (עצירה) יקרה אוטומטית גם אם המשתמש פשוט עוזב את הדף,
  // לא רק בלחיצה מפורשת על "עצור"
  const [isMonitoring, setIsMonitoring] = useState(false);
  const [liveLog, setLiveLog] = useState<LiveLogEntry[]>([]);

  useEffect(() => {
    if (!isMonitoring) return;

    let cancelled = false;
    let tickCount = 0;

    const tick = async () => {
      const [downloadResult, gatewayResult] = await Promise.allSettled([
        monitorDownloadOnce(),
        telemetryService.getNetMishpatStatus(),
      ]);
      if (cancelled) return;

      const mbps = downloadResult.status === 'fulfilled' ? downloadResult.value : null;
      const netMishpatStatus = gatewayResult.status === 'fulfilled' ? gatewayResult.value.status : null;

      setLiveLog((prev) => [...prev, { time: new Date().toLocaleTimeString('he-IL'), mbps, netMishpatStatus }]);

      tickCount += 1;
      if (tickCount >= MAX_MONITOR_TICKS) {
        setIsMonitoring(false);
      }
    };

    tick();
    const intervalId = setInterval(tick, MONITOR_INTERVAL_MS);

    return () => {
      cancelled = true;
      clearInterval(intervalId);
    };
  }, [isMonitoring]);

  const toggleMonitoring = () => {
    if (!isMonitoring) setLiveLog([]);
    setIsMonitoring((prev) => !prev);
  };

  return (
    <section>
      <SectionHeader
        title="בדיקת רשת ואינטרנט"
        subtitle="בדיקות עצמאיות שעוזרות להבין אם איטיות בהורדת קבצים (למשל מנט המשפט) קשורה לחיבור שלכם, או למערכת החיצונית."
      />

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(320px, 1fr))', gap: spacing.lg }}>
        <Card title="מהירות ויציבות החיבור" action={<InfoButton onClick={() => setInfoOpen('speed')} />}>
          <p style={{ margin: '0 0 14px', fontSize: '13px', color: colors.textSecondary, lineHeight: 1.6 }}>
            בודקת הורדה (כמו תיק מנט המשפט) והעלאה (כמו שידור מסמכים), כמה פעמים ברצף, כדי לראות גם מהירות וגם יציבות.
          </p>

          <ActionButton onClick={runSpeedTest} disabled={speedTest.status === 'loading'}>
            {speedTest.status === 'loading' ? 'בודק...' : 'בדוק מהירות וחוזק חיבור'}
          </ActionButton>

          {speedTest.status === 'loading' && (
            <p style={{ marginTop: '12px', fontSize: '12.5px', color: colors.textMuted }}>
              בודק הורדה ואחריה העלאה. בחיבור איטי זה יכול לקחת כדקה וחצי.
            </p>
          )}
          {speedTest.status === 'error' && (
            <p style={{ marginTop: '12px', fontSize: '12.5px', color: colors.dangerSoft }}>{speedTest.message}</p>
          )}
          {speedTest.status === 'done' && (
            <>
              {speedTest.data.provider && (
                <div style={{ marginTop: '14px', fontSize: '13px', color: colors.textSecondary }}>
                  ספק האינטרנט שלך: <strong style={{ color: colors.textPrimary }}>{speedTest.data.provider}</strong>{' '}
                  <ProviderCredit />
                </div>
              )}
              <SpeedResultBox direction="download" result={speedTest.data.download} />
              <SpeedResultBox direction="upload" result={speedTest.data.upload} />
            </>
          )}
        </Card>

        <Card title="סטטוס נט המשפט" action={<InfoButton onClick={() => setInfoOpen('gateway')} />}>
          <p style={{ margin: '0 0 14px', fontSize: '13px', color: colors.textSecondary, lineHeight: 1.6 }}>
            בודקת אם מערכת נט המשפט (court.gov.il) מגיבה כרגע, כדי להבדיל בין "האינטרנט שלי איטי" לבין "המערכת הממשלתית עצמה איטית/לא זמינה".
          </p>

          <ActionButton onClick={runGatewayCheck} disabled={gatewayCheck.status === 'loading'}>
            {gatewayCheck.status === 'loading' ? 'בודק...' : 'בדוק את נט המשפט'}
          </ActionButton>

          {gatewayCheck.status === 'loading' && (
            <p style={{ marginTop: '12px', fontSize: '12.5px', color: colors.textMuted }}>פונה לנט המשפט...</p>
          )}
          {gatewayCheck.status === 'error' && (
            <p style={{ marginTop: '12px', fontSize: '12.5px', color: colors.dangerSoft }}>{gatewayCheck.message}</p>
          )}
          {gatewayCheck.status === 'done' && (
            <div
              style={{
                marginTop: '14px',
                padding: '10px 12px',
                backgroundColor: colors.surface,
                border: `1px solid ${colors.borderSubtle}`,
                borderRadius: radius.sm,
              }}
            >
              <div style={{ fontSize: '14px', fontWeight: 700, marginBottom: '4px', color: describeGatewayStatus(gatewayCheck.data.status).color }}>
                {describeGatewayStatus(gatewayCheck.data.status).label}
              </div>
              <div style={{ fontSize: '12.5px', color: colors.textMuted }}>
                זמן תגובה: {gatewayCheck.data.latencyMs}ms · קוד HTTP: {gatewayCheck.data.httpCode}
              </div>
            </div>
          )}
        </Card>
      </div>

      <div style={{ marginTop: spacing.lg }}>
        <Card title="מעקב חי לאורך זמן" action={<InfoButton onClick={() => setInfoOpen('monitor')} />}>
          <p style={{ margin: '0 0 14px', fontSize: '13px', color: colors.textSecondary, lineHeight: 1.6 }}>
            הפעילו את זה בלשונית נפרדת, במקביל להורדה אמיתית מנט המשפט. כל 10 שניות נבדוק גם את מהירות החיבור וגם את זמינות נט המשפט -
            כדי לראות בדיוק <strong>מתי</strong> משהו השתנה, אם בכלל, במקום רק לדעת שמשהו "נתקע" בסוף.
          </p>

          <div style={{ display: 'flex', alignItems: 'center', gap: '12px', marginBottom: '14px' }}>
            <ActionButton onClick={toggleMonitoring}>
              {isMonitoring ? 'עצור מעקב' : 'התחל מעקב חי'}
            </ActionButton>
            {isMonitoring && (
              <span style={{ fontSize: '12.5px', color: colors.warningSoft }}>
                ● עוקב... (עצירה אוטומטית אחרי 30 דקות)
              </span>
            )}
          </div>

          {liveLog.length > 0 && (
            <div
              style={{
                maxHeight: '260px',
                overflowY: 'auto',
                border: `1px solid ${colors.borderSubtle}`,
                borderRadius: radius.sm,
              }}
            >
              <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '12.5px' }}>
                <thead>
                  <tr style={{ backgroundColor: colors.surface, position: 'sticky', top: 0 }}>
                    <th style={{ textAlign: 'right', padding: '8px 10px', color: colors.textMuted, fontWeight: 600 }}>שעה</th>
                    <th style={{ textAlign: 'right', padding: '8px 10px', color: colors.textMuted, fontWeight: 600 }}>מהירות חיבור</th>
                    <th style={{ textAlign: 'right', padding: '8px 10px', color: colors.textMuted, fontWeight: 600 }}>נט המשפט</th>
                  </tr>
                </thead>
                <tbody>
                  {liveLog.map((entry, i) => {
                    const connectionOk = entry.mbps !== null;
                    const gatewayOk = entry.netMishpatStatus === 'Healthy';
                    return (
                      <tr key={i} style={{ borderTop: `1px solid ${colors.borderSubtle}` }}>
                        <td style={{ padding: '6px 10px', color: colors.textMuted }}>{entry.time}</td>
                        <td style={{ padding: '6px 10px', color: connectionOk ? colors.successSoft : colors.dangerSoft, fontWeight: 600 }}>
                          {connectionOk ? `${entry.mbps!.toFixed(1)} Mbps` : 'אין תגובה'}
                        </td>
                        <td style={{ padding: '6px 10px', color: gatewayOk ? colors.successSoft : entry.netMishpatStatus ? colors.warningSoft : colors.textMuted, fontWeight: 600 }}>
                          {entry.netMishpatStatus ? describeGatewayStatus(entry.netMishpatStatus).label : 'לא ידוע'}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>

      {infoOpen === 'speed' && (
        <MetricInfoModal
          title="מהירות ויציבות החיבור"
          source={SPEED_TEST_EXPLAIN.source}
          body={SPEED_TEST_EXPLAIN.body}
          qa={SPEED_TEST_EXPLAIN.qa}
          onClose={() => setInfoOpen(null)}
        />
      )}
      {infoOpen === 'gateway' && (
        <MetricInfoModal
          title="סטטוס נט המשפט"
          source={GATEWAY_CHECK_EXPLAIN.source}
          body={GATEWAY_CHECK_EXPLAIN.body}
          qa={GATEWAY_CHECK_EXPLAIN.qa}
          onClose={() => setInfoOpen(null)}
        />
      )}
      {infoOpen === 'monitor' && (
        <MetricInfoModal
          title="מעקב חי לאורך זמן"
          source={LIVE_MONITOR_EXPLAIN.source}
          body={LIVE_MONITOR_EXPLAIN.body}
          qa={LIVE_MONITOR_EXPLAIN.qa}
          onClose={() => setInfoOpen(null)}
        />
      )}
    </section>
  );
};

export default NetworkDiagnosticsPage;
