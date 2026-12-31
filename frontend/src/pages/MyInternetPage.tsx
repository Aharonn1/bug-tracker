import React, { useCallback, useEffect, useRef, useState } from 'react';
import { telemetryService } from '../api/telemetryService';
import { SpeedResultBox } from '../components/SpeedResultBox';
import { ActionButton } from '../components/ui/ActionButton';
import { Card } from '../components/ui/Card';
import { InfoButton } from '../components/ui/InfoButton';
import { MetricInfoModal, type MetricExplain } from '../components/ui/MetricInfoModal';
import { ProviderCredit } from '../components/ui/ProviderCredit';
import { SectionHeader } from '../components/ui/SectionHeader';
import { useTelemetryProbe } from '../hooks/useTelemetryProbe';
import { colors, radius, spacing } from '../styles/theme';
import type { GatewayDiagnosticResult, InternetProviderDto, OfficeInternetNowDto } from '../types/telemetry.types';
import { describeGatewayStatus } from '../utils/describeConnection';
import { buildInternetReport, compareToOffice, identityRows, pingRows, summarizeInternet, toSavedReport } from '../utils/internetSummary';
import { measureDownload, measureUpload, type SpeedResult } from '../utils/measureSpeed';

const EXPLAIN: MetricExplain = {
  source: 'frontend',
  body: [
    'כל המידע כאן הוא על החיבור שממנו אתם גולשים ברגע זה. הבדיקה רצה לבד בכל כניסה למסך, ואפשר להריץ שוב בכפתור.',
    'מהירות: הדפדפן מוריד ומעלה נתוני בדיקה, 3 עד 5 פעמים לכל כיוון. בחיבור מהיר זה בערך 25MB, כדאי לזכור בחבילת סלולר.',
    'זמן תגובה: בודקים גם מול האתר שלנו וגם מול Google. אם רק אנחנו איטיים, הבעיה אצלנו ולא באינטרנט שלכם.',
  ],
  qa: [
    { q: 'למה המספרים משתנים קצת מבדיקה לבדיקה?', a: 'כי הרשת משותפת לכל המשרד ולכל מה שרץ במחשב. הבדל של כמה Mbps הוא רגיל. "לא יציב" מופיע רק כשההאטה חוזרת לפחות פעמיים באותה בדיקה.' },
    { q: 'איך יודעים מי הספק?', a: 'לפי כתובת האינטרנט שממנה הגעתם. מי שעובד דרך שרת מרוחק או VPN יראה את הספק של השרת, ובטלפון תופיע חברת הסלולר.' },
    { q: 'זו המהירות שאני משלם עליה?', a: 'לא בהכרח. זו המהירות בפועל עד לאתר שלנו, אחרי ה-Wi-Fi והעומס במשרד. את החבילה שנקנתה רק הספק יודע.' },
    { q: 'התוצאות נשמרות?', a: 'כן, ל-30 יום: התוצאה, המהירות, זמן התגובה, הניתוקים, שם הספק ומי נבדק, כדי לזהות בעיה שחוזרת. בנוסף, 3 פעמים ביום (מ-9:00, מ-12:00 ומ-15:00) מחשב אחד בכל משרד שהאתר פתוח בו מריץ את הבדיקה לבד ברקע. כתובת ה-IP לא נשמרת איתם. אם זמן התגובה גרוע מאוד או שיש ניתוקים, נרשמת אצלנו תקלה אוטומטית, כמו בבדיקה שרצה בכל כניסה לאתר.' },
  ],
};

const GRID: React.CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(min(260px, 100%), 1fr))',
  gap: spacing.lg,
};

const Rows: React.FC<{ rows: [string, string][] }> = ({ rows }) => (
  <div style={{ display: 'grid', gap: '10px' }}>
    {rows.map(([label, value]) => (
      <div key={label} style={{ display: 'flex', justifyContent: 'space-between', gap: spacing.md, fontSize: '13px' }}>
        <span style={{ color: colors.textMuted }}>{label}</span>
        <span style={{ color: colors.textPrimary, fontWeight: 600 }}><bdi>{value}</bdi></span>
      </div>
    ))}
  </div>
);

const Note: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <p style={{ margin: 0, fontSize: '12.5px', color: colors.textMuted }}>{children}</p>
);

const MyInternetPage: React.FC = () => {
  const { report, metrics, runProbe } = useTelemetryProbe();
  const [identity, setIdentity] = useState<InternetProviderDto | null>(null);
  const [gateway, setGateway] = useState<GatewayDiagnosticResult | null>(null);
  const [office, setOffice] = useState<OfficeInternetNowDto | null>(null);
  const [download, setDownload] = useState<SpeedResult | null>(null);
  const [upload, setUpload] = useState<SpeedResult | null>(null);
  const [downloadError, setDownloadError] = useState<string | null>(null);
  const [uploadError, setUploadError] = useState<string | null>(null);
  // null = הסתיים
  const [step, setStep] = useState<string | null>('מזהה את החיבור...');
  const [checkedAt, setCheckedAt] = useState<Date | null>(null);
  const [copied, setCopied] = useState<'yes' | 'failed' | null>(null);
  const [infoOpen, setInfoOpen] = useState(false);
  const currentRun = useRef(0);

  const runAll = useCallback(async () => {
    const run = ++currentRun.current;
    // מי שעבר למסך אחר באמצע לא ממשיך להוריד ולהעלות ברקע
    const stopped = () => run !== currentRun.current;

    setCheckedAt(null);
    setCopied(null);
    setIdentity(null);
    setGateway(null);
    setOffice(null);
    setDownload(null);
    setUpload(null);
    setDownloadError(null);
    setUploadError(null);

    setStep('מזהה את החיבור ובודק זמן תגובה...');
    // כל כרטיס מתמלא ברגע שהתשובה שלו מגיעה, בלי לחכות לסוף הבדיקה
    const show = async <T,>(answer: Promise<T>, set: (value: T | null) => void): Promise<T | null> => {
      const value = await answer.catch(() => null);
      if (!stopped()) set(value);
      return value;
    };
    const others = Promise.all([
      show(telemetryService.getNetMishpatStatus(), setGateway),
      show(telemetryService.getMyOfficeInternet(), setOffice),
    ]);
    const [who, probe] = await Promise.all([show(telemetryService.getMyInternetProvider(), setIdentity), runProbe()]);
    if (stopped()) return;

    // בזה אחר זה: יחד הן היו מאטות זו את זו
    setStep('בודק מהירות הורדה...');
    let downloaded: SpeedResult | null = null;
    try {
      downloaded = await measureDownload();
      if (stopped()) return;
      setDownload(downloaded);
    } catch (err) {
      if (stopped()) return;
      setDownloadError(err instanceof Error ? err.message : 'בדיקת ההורדה נכשלה');
    }

    setStep('בודק מהירות העלאה...');
    let uploaded: SpeedResult | null = null;
    try {
      uploaded = await measureUpload();
      if (stopped()) return;
      setUpload(uploaded);
    } catch (err) {
      if (stopped()) return;
      setUploadError(err instanceof Error ? err.message : 'בדיקת ההעלאה נכשלה');
    }

    setStep('מסיים את בדיקת נט המשפט...');
    const [gatewayNow, officeNow] = await others;
    if (stopped()) return;
    const result = {
      identity: who, metrics: probe?.metrics ?? null, report: probe?.report ?? null,
      download: downloaded, upload: uploaded, gateway: gatewayNow, office: officeNow,
    };
    // להיסטוריה בלבד: כישלון בשמירה לא משנה למשתמש כלום
    telemetryService.saveInternetReport(toSavedReport(result, false)).catch(() => {});
    setCheckedAt(new Date());
    setStep(null);
  }, [runProbe]);

  useEffect(() => {
    const runCounter = currentRun;
    const timeoutId = setTimeout(runAll, 0);
    return () => {
      clearTimeout(timeoutId);
      runCounter.current++;
    };
  }, [runAll]);

  const check = { identity, metrics, report, download, upload, gateway, office };
  const verdict = checkedAt ? summarizeInternet(check) : null;
  const identified = identity !== null || download !== null;

  const copyReport = async () => {
    try {
      await navigator.clipboard.writeText(buildInternetReport(check, checkedAt!));
      setCopied('yes');
    } catch {
      setCopied('failed');
    }
  };

  return (
    <section>
      <SectionHeader
        title="האינטרנט שלי"
        subtitle="כל המידע על החיבור שממנו אתם גולשים עכשיו"
        actions={<InfoButton onClick={() => setInfoOpen(true)} />}
      />

      <div
        style={{
          padding: spacing.lg,
          marginBottom: spacing.lg,
          backgroundColor: colors.card,
          border: `1px solid ${verdict?.color ?? colors.border}`,
          borderRadius: radius.lg,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          flexWrap: 'wrap',
          gap: spacing.md,
        }}
      >
        <div style={{ flex: '1 1 320px' }} role="status">
          <div style={{ fontSize: '18px', fontWeight: 700, color: verdict?.color ?? colors.textPrimary }}>
            {verdict?.title ?? step}
          </div>
          <div style={{ marginTop: '4px', fontSize: '13px', lineHeight: 1.6, color: colors.textSecondary }}>
            {verdict?.text ?? 'בדרך כלל כחצי דקה. בחיבור איטי עד כשתי דקות.'}
          </div>
          {checkedAt && (
            <div style={{ marginTop: '4px', fontSize: '11.5px', color: colors.textFaint }}>
              נבדק ב-{checkedAt.toLocaleTimeString('he-IL', { hour: '2-digit', minute: '2-digit' })}
              {copied === 'yes' && ' · הדוח הועתק, אפשר להדביק במייל או בוואטסאפ'}
              {copied === 'failed' && ' · ההעתקה נחסמה בדפדפן הזה'}
            </div>
          )}
        </div>
        <div style={{ display: 'flex', gap: spacing.sm }}>
          <ActionButton onClick={runAll} disabled={!checkedAt}>{checkedAt ? 'בדוק שוב' : 'בודק...'}</ActionButton>
          <ActionButton onClick={copyReport} disabled={!checkedAt}>העתק דוח</ActionButton>
        </div>
      </div>

      <div style={{ ...GRID, marginBottom: spacing.lg }}>
        <Card title="החיבור שלך">
          {identified || checkedAt ? (
            <>
              <Rows rows={identityRows(identity)} />
              <div style={{ marginTop: spacing.md }}><ProviderCredit /></div>
            </>
          ) : <Note>בודק...</Note>}
        </Card>

        <Card title="זמן תגובה וניתוקים">
          {metrics ? <Rows rows={pingRows(metrics)} /> : <Note>בודק...</Note>}
        </Card>

        <Card title="רק אצלי או בכל המשרד">
          <p style={{ margin: 0, fontSize: '13px', lineHeight: 1.6, color: colors.textSecondary }}>
            {checkedAt ? compareToOffice(check) : 'בודק...'}
          </p>
        </Card>

        <Card title="נט המשפט">
          {gateway ? (
            <Rows rows={[
              ['מצב', describeGatewayStatus(gateway.status).label],
              ['זמן תגובה מהשרת שלנו', `${gateway.latencyMs}ms`],
            ]} />
          ) : <Note>{checkedAt ? 'לא ניתן לבדוק כרגע' : 'בודק...'}</Note>}
        </Card>
      </div>

      <div style={GRID}>
        <Card title="מהירות הורדה">
          {download ? <SpeedResultBox direction="download" result={download} /> : <Note>{downloadError ?? 'בודק...'}</Note>}
        </Card>

        <Card title="מהירות העלאה">
          {upload ? <SpeedResultBox direction="upload" result={upload} /> : <Note>{uploadError ?? 'בודק...'}</Note>}
        </Card>
      </div>

      {infoOpen && (
        <MetricInfoModal title="האינטרנט שלי" source={EXPLAIN.source} body={EXPLAIN.body} qa={EXPLAIN.qa} onClose={() => setInfoOpen(false)} />
      )}
    </section>
  );
};

export default MyInternetPage;
