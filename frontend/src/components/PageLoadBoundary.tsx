import React from 'react';
import { reportSilentError } from '../utils/errorReporting';
import { PageLoadError } from '../utils/lazyPage';
import { colors, radius } from '../styles/theme';

interface Props {
  children: React.ReactNode;
}

interface State {
  error: Error | null;
}

// עמוד שהקוד שלו לא נטען מציג הודעה במקומו, והתפריט ושאר האתר ממשיכים
// לעבוד. כל שגיאה אחרת ממשיכה ל-ErrorBoundary הראשי
export class PageLoadBoundary extends React.Component<Props, State> {
  state: State = { error: null };

  static getDerivedStateFromError(error: Error): State {
    return { error };
  }

  componentDidCatch(error: Error) {
    if (error instanceof PageLoadError) {
      reportSilentError('CLIENT_HANDLED_API_FAILURE', 'טעינת עמוד באתר נכשלה', null, { reason: error.message });
    }
  }

  render() {
    const { error } = this.state;
    if (!error) return this.props.children;
    if (!(error instanceof PageLoadError)) throw error;

    return (
      <div role="alert" style={{ padding: '40px', textAlign: 'center', color: colors.textSecondary }}>
        <p style={{ margin: '0 0 16px' }}>העמוד לא נטען. ייתכן שהחיבור לאינטרנט חלש, או שעלתה גרסה חדשה של האתר.</p>
        <button
          onClick={() => window.location.reload()}
          style={{ padding: '10px 20px', background: colors.accent, color: '#fff', border: 'none', borderRadius: radius.md, cursor: 'pointer', fontWeight: 600 }}
        >
          רענן את האתר
        </button>
      </div>
    );
  }
}
