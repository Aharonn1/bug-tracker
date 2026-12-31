import { useEffect, useRef } from 'react';
import { telemetryService } from '../api/telemetryService';
import { connectionType, toSavedReport } from '../utils/internetSummary';
import { measureDownload, measureUpload } from '../utils/measureSpeed';
import { probeConnection } from './useTelemetryProbe';

const FIRST_ASK_MS = 30_000;
const ASK_EVERY_MS = 15 * 60_000;

async function runReport() {
  const gateway = telemetryService.getNetMishpatStatus().catch(() => null);
  const { metrics, report } = await probeConnection();
  // בזה אחר זה: יחד הן היו מאטות זו את זו
  const download = await measureDownload().catch(() => null);
  const upload = await measureUpload().catch(() => null);
  const check = { identity: null, office: null, metrics, report, download, upload, gateway: await gateway };
  await telemetryService.saveInternetReport(toSavedReport(check, true));
}

// הדוח של "האינטרנט שלי" נשמר לבד, בלי שהלקוח יעתיק או ישלח משהו. אתר יכול למדוד
// רק כשהוא פתוח, ולכן כל דפדפן פתוח שואל, והשרת מחליט אם הגיעה השעה ואם תורו
export function useScheduledInternetReport(allowed: boolean) {
  const allowedRef = useRef(allowed);
  useEffect(() => { allowedRef.current = allowed; }, [allowed]);

  useEffect(() => {
    const ask = async () => {
      // בסלולר כל בדיקה עולה ללקוח בערך 25MB מהחבילה
      if (!allowedRef.current || connectionType() === 'סלולר') return;
      try {
        if (await telemetryService.claimInternetReport()) await runReport();
      } catch {
        // רקע בלבד: הדפדפן ישאל שוב בעוד רבע שעה
      }
    };

    const first = setTimeout(ask, FIRST_ASK_MS);
    const repeat = setInterval(ask, ASK_EVERY_MS);
    return () => { clearTimeout(first); clearInterval(repeat); };
  }, []);
}
