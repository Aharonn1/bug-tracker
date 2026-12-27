import React, { useRef, useState } from 'react';
import { API_BASE_URL, tenantHeaders } from '../config';
import { colors, radius } from '../styles/theme';
import { loadTestVerdict, successRate as rateOf, type LoadTestCounts, type LoadTestTarget } from '../utils/loadTestVerdict';
import { Card } from './ui/Card';
import { InfoButton } from './ui/InfoButton';
import { MetricInfoModal, type MetricExplain } from './ui/MetricInfoModal';

const LOAD_TEST_EXPLAIN: MetricExplain = {
  source: 'backend',
  body: [
    'הבדיקה רצה בדפדפן שלך: 100 "משתמשים" וירטואליים, שכל אחד שולח בקשה אמיתית (עם החיבור שלך לאתר), מחכה לתשובה עד 8 שניות, ומיד שולח את הבאה, במשך 30 שניות. "סה״כ בקשות" הוא הסכום של כולם יחד.',
    'כל הבקשות יוצאות מכתובת אינטרנט אחת. השרת מקבל עד 300 בקשות בדקה מכל כתובת, ומגביל גם כמה בקשות מטופלות בו-זמנית. מעבר לזה הוא עונה 429, "נחסמו בהגנה". זו הגנה מכוונת ולא תקלה.',
    'הדפדפן עצמו יכול לעכב בקשות לפני שהן יוצאות, כי הוא מגביל כמה חיבורים פתוחים לאותו שרת. לכן זמני התגובה כאן יכולים להיות גבוהים ממה שמשתמש יחיד מרגיש.',
    'בקשה קלה (/health): בלי התחברות. השרת רק מוודא שאפשר להתחבר למסד הנתונים, ולא שולף ממנו מידע.',
    'רשימת התקלות (/api/Incidents): בודקת התחברות והרשאות ומריצה 3 שאילתות: ספירת התקלות, שליפת העמוד עם הפרטים והמדווחים, והיסטוריית עדכוני הגרסה.',
  ],
  qa: [
    { q: 'למה בדיוק 300 הצליחו?', a: 'זו המכסה לדקה לכתובת אחת. כל השאר נחסמו בכוונה.' },
    { q: 'למה להריץ את שתיהן?', a: 'אם הבקשה הקלה מהירה ורשימת התקלות איטית, ההאטה היא בשליפת הרשימה. אם שתיהן איטיות, היא בשרת, בחיבור למסד או ברשת.' },
    { q: 'למה לחכות דקה בין הבדיקות?', a: 'המכסה של 300 בקשות משותפת לשתיהן ולגלישה הרגילה שלך באתר. בלי המתנה, הבדיקה השנייה תיחסם כמעט מיד.' },
    { q: 'זה אומר כמה משתמשים אמיתיים האתר מחזיק?', a: 'לא. משתמשים אמיתיים באים מכתובות שונות ולוחצים פעם בכמה שניות. בשביל זה צריך בדיקה ממחשבים נפרדים.' },
  ],
};

const CONCURRENCY = 100;
const DURATION_MS = 30_000;
const TIMEOUT_MS = 8_000;

const TARGETS: Record<LoadTestTarget, { label: string; path: string }> = {
  incidents: { label: 'רשימת התקלות', path: '/api/Incidents' },
  light: { label: 'בקשה קלה', path: '/health' },
};

interface Stats extends LoadTestCounts {
  latencies: number[]; // רק של בקשות שהצליחו: חסימה חוזרת מיד והייתה מורידה את הממוצע
}

function emptyStats(): Stats {
  return { total: 0, success: 0, blocked: 0, timedOut: 0, otherFailed: 0, latencies: [] };
}

function percentile(sorted: number[], p: number): number | null {
  if (sorted.length === 0) return null;
  return sorted[Math.min(sorted.length - 1, Math.floor(sorted.length * p))];
}

// כפתור בדיקת עומס - מדמה N "משתמשים" במקביל שקוראים שוב ושוב GET
// /api/Incidents (קריאה בלבד, שום כתיבה ל-DB) מתוך הדפדפן של מי שלוחץ,
// באמצעות הטוקן המחובר שלו עצמו. התוצאות מוצגות באתר במקום רק בטרמינל -
// כדי שאפשר יהיה לראות בעין מה קורה לזמני התגובה תחת עומס אמיתי
export const LoadTestCard: React.FC = () => {
  const [target, setTarget] = useState<LoadTestTarget>('incidents');
  const [lastTarget, setLastTarget] = useState<LoadTestTarget | null>(null);
  const [running, setRunning] = useState(false);
  const [stats, setStats] = useState<Stats>(emptyStats());
  const [finished, setFinished] = useState(false);
  const [infoOpen, setInfoOpen] = useState(false);
  const statsRef = useRef<Stats>(emptyStats());

  const runTest = async () => {
    const confirmed = window.confirm(
      `זה ישלח ${CONCURRENCY} בקשות במקביל ל-${TARGETS[target].label} בשרת הייצור, למשך ${DURATION_MS / 1000} שניות, ועלול להאט את האתר זמנית לכל מי שמשתמש בו עכשיו. להמשיך?`
    );
    if (!confirmed) return;

    const targetUrl = `${API_BASE_URL}${TARGETS[target].path}`;

    statsRef.current = emptyStats();
    setStats(emptyStats());
    setFinished(false);
    setLastTarget(target);
    setRunning(true);

    const uiInterval = setInterval(() => {
      setStats({ ...statsRef.current, latencies: [...statsRef.current.latencies] });
    }, 500);

    const deadline = Date.now() + DURATION_MS;

    const worker = async () => {
      while (Date.now() < deadline) {
        const start = performance.now();
        const controller = new AbortController();
        const timeoutId = setTimeout(() => controller.abort(), TIMEOUT_MS);
        try {
          const res = await fetch(targetUrl, { headers: tenantHeaders({ Accept: 'application/json' }), signal: controller.signal });
          if (res.ok) {
            statsRef.current.success++;
            statsRef.current.latencies.push(performance.now() - start);
          } else if (res.status === 429) {
            statsRef.current.blocked++;
          } else {
            statsRef.current.otherFailed++;
          }
        } catch (err: any) {
          if (err?.name === 'AbortError') statsRef.current.timedOut++;
          else statsRef.current.otherFailed++;
        } finally {
          clearTimeout(timeoutId);
        }
        statsRef.current.total++;
      }
    };

    await Promise.all(Array.from({ length: CONCURRENCY }, worker));

    clearInterval(uiInterval);
    setStats({ ...statsRef.current, latencies: [...statsRef.current.latencies] });
    setRunning(false);
    setFinished(true);
  };

  const sorted = [...stats.latencies].sort((a, b) => a - b);
  const avg = sorted.length > 0 ? sorted.reduce((s, v) => s + v, 0) / sorted.length : null;
  const p95 = percentile(sorted, 0.95);
  const successRate = rateOf(stats);
  const verdict = finished && lastTarget ? loadTestVerdict(lastTarget, stats) : null;

  return (
    <Card
      title="בדיקת עומס - סימולציית משתמשים במקביל"
      action={
        <div style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
          <InfoButton onClick={() => setInfoOpen(true)} />
          <button
            onClick={runTest}
            disabled={running}
            style={{
              padding: '7px 16px',
              background: running ? colors.border : 'linear-gradient(135deg, #dc2626, #ea580c)',
              color: '#fff',
              border: 'none',
              borderRadius: '6px',
              cursor: running ? 'default' : 'pointer',
              fontWeight: 600,
              fontSize: '12px',
            }}
          >
            {running ? 'רץ כרגע...' : `הרץ בדיקה (${CONCURRENCY} משתמשים, ${DURATION_MS / 1000}ש׳)`}
          </button>
        </div>
      }
    >
      <p style={{ margin: '0 0 12px 0', fontSize: '12px', color: colors.textFaint }}>
        שולח {CONCURRENCY} בקשות GET במקביל (קריאה בלבד, בלי כתיבה ל-DB) דרך הדפדפן שלך עצמו, במשך {DURATION_MS / 1000} שניות - כדי לראות בפועל מה קורה לזמני התגובה תחת עומס. הכול יוצא מכתובת אחת, ולכן מעבר ל-300 בקשות בדקה השרת חוסם בכוונה. חכו דקה בין בדיקה לבדיקה.
      </p>

      <div style={{ display: 'flex', alignItems: 'center', gap: '10px', marginBottom: '16px' }}>
        <span style={{ fontSize: '12px', color: colors.textMuted }}>יעד הבדיקה:</span>
        {(Object.keys(TARGETS) as LoadTestTarget[]).map((key) => (
          <button
            key={key}
            onClick={() => setTarget(key)}
            disabled={running}
            style={{
              padding: '5px 12px',
              borderRadius: '999px',
              border: `1px solid ${target === key ? colors.accentSoft : colors.border}`,
              backgroundColor: target === key ? colors.surfaceRaised : 'transparent',
              color: target === key ? colors.textPrimary : colors.textMuted,
              fontSize: '12px',
              fontWeight: target === key ? 700 : 400,
              cursor: running ? 'default' : 'pointer',
            }}
          >
            {TARGETS[key].label}
          </button>
        ))}
      </div>

      {(running || finished) && (
        <div style={{ fontSize: '12px', color: colors.textFaint, marginBottom: '8px' }}>
          תוצאות עבור: <strong style={{ color: colors.textSecondary }}>{lastTarget ? TARGETS[lastTarget].label : ''}</strong>
        </div>
      )}

      {(running || finished) && (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(140px, 1fr))', gap: '12px' }}>
          <StatBox label="סה״כ בקשות" value={stats.total} />
          <StatBox label="הצליחו" value={stats.success} color={colors.successSoft} />
          <StatBox label="נחסמו בהגנה (429)" value={stats.blocked} color={stats.blocked > 0 ? colors.warningSoft : colors.textMuted} />
          <StatBox label={`לא נענו תוך ${TIMEOUT_MS / 1000} שניות`} value={stats.timedOut} color={stats.timedOut > 0 ? colors.dangerSoft : colors.textMuted} />
          <StatBox label="שגיאה אחרת" value={stats.otherFailed} color={stats.otherFailed > 0 ? colors.dangerSoft : colors.textMuted} />
          <StatBox
            label="אחוז הצלחה (בלי החסומות)"
            value={successRate !== null ? `${successRate.toFixed(0)}%` : '—'}
            color={successRate === null ? colors.textMuted : successRate < 70 ? colors.dangerSoft : colors.successSoft}
          />
          <StatBox label="זמן תגובה ממוצע (שהצליחו)" value={avg !== null ? `${avg.toFixed(0)}ms` : '—'} />
          <StatBox label="זמן תגובה P95 (שהצליחו)" value={p95 !== null ? `${p95.toFixed(0)}ms` : '—'} />
        </div>
      )}

      {verdict && (
        <div
          style={{
            marginTop: '14px',
            padding: '10px 12px',
            backgroundColor: verdict.ok ? colors.successBg : colors.dangerBg,
            border: `1px solid ${verdict.ok ? colors.success : colors.dangerBorder}`,
            borderRadius: radius.md,
            color: verdict.ok ? colors.successSoft : colors.dangerSoft,
            fontSize: '12px',
            lineHeight: 1.6,
          }}
        >
          {verdict.lines.map((line) => <div key={line}>{line}</div>)}
        </div>
      )}

      {infoOpen && (
        <MetricInfoModal
          title="בדיקת עומס - מה קורה בענן בכל בקשה"
          source={LOAD_TEST_EXPLAIN.source}
          body={LOAD_TEST_EXPLAIN.body}
          qa={LOAD_TEST_EXPLAIN.qa}
          onClose={() => setInfoOpen(false)}
        />
      )}
    </Card>
  );
};

const StatBox: React.FC<{ label: string; value: React.ReactNode; color?: string }> = ({ label, value, color }) => (
  <div style={{ padding: '10px 12px', backgroundColor: colors.surface, border: `1px solid ${colors.borderSubtle}`, borderRadius: radius.md }}>
    <div style={{ fontSize: '11px', color: colors.textFaint, marginBottom: '4px' }}>{label}</div>
    <div style={{ fontSize: '18px', fontWeight: 700, color: color ?? colors.textPrimary, fontVariantNumeric: 'tabular-nums' }}>{value}</div>
  </div>
);

export default LoadTestCard;
