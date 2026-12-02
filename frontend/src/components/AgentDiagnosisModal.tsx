import React from 'react';
import ReactMarkdown from 'react-markdown';

const markdownComponents = {
  h1: (props: React.ComponentProps<'h1'>) => (
    <h3 style={{ fontSize: '16px', fontWeight: 700, color: '#f8fafc', margin: '16px 0 8px' }} {...props} />
  ),
  h2: (props: React.ComponentProps<'h2'>) => (
    <h3 style={{ fontSize: '15px', fontWeight: 700, color: '#f8fafc', margin: '16px 0 8px' }} {...props} />
  ),
  h3: (props: React.ComponentProps<'h3'>) => (
    <h4 style={{ fontSize: '14px', fontWeight: 700, color: '#38bdf8', margin: '14px 0 6px' }} {...props} />
  ),
  p: (props: React.ComponentProps<'p'>) => (
    <p style={{ margin: '0 0 10px', lineHeight: 1.7 }} {...props} />
  ),
  strong: (props: React.ComponentProps<'strong'>) => (
    <strong style={{ color: '#f8fafc', fontWeight: 700 }} {...props} />
  ),
  ul: (props: React.ComponentProps<'ul'>) => (
    <ul style={{ margin: '0 0 10px', paddingRight: '20px' }} {...props} />
  ),
  ol: (props: React.ComponentProps<'ol'>) => (
    <ol style={{ margin: '0 0 10px', paddingRight: '20px' }} {...props} />
  ),
  li: (props: React.ComponentProps<'li'>) => (
    <li style={{ marginBottom: '4px', lineHeight: 1.7 }} {...props} />
  ),
  code: (props: React.ComponentProps<'code'>) => (
    <code style={{ backgroundColor: '#0f172a', border: '1px solid #1e293b', borderRadius: '4px', padding: '1px 5px', fontSize: '12px', color: '#fbbf24' }} {...props} />
  ),
  // בלוקים מרובי-שורות (כמו הצעת תיקון קוד) - כיוון LTR קבוע כי קוד תמיד
  // נקרא משמאל לימין, גם בתוך דף שכולו RTL
  pre: (props: React.ComponentProps<'pre'>) => (
    <pre
      style={{
        backgroundColor: '#0f172a',
        border: '1px solid #1e293b',
        borderRadius: '6px',
        padding: '12px',
        margin: '0 0 10px',
        overflowX: 'auto',
        direction: 'ltr',
        textAlign: 'left',
        fontSize: '12px',
        lineHeight: 1.6,
      }}
      {...props}
    />
  ),
};

interface Props {
  isOpen: boolean;
  onClose: () => void;
  incidentId: number | null;
  caseNumber: string | null;
  errorCode: string | null;
  report: string | null;
  isLoading: boolean;
  generatedAt?: string | null;
  onReInvestigate?: () => void;
  canReInvestigate?: boolean;
  // מאפשרים שימוש חוזר במודאל הזה גם למקרים שאינם "חקירת תקרית" (למשל
  // הסבר AI על מגמת בריאות Azure חודשית) - ברירות-המחדל שומרות על ההתנהגות
  // המקורית כש-incidentId סופק ולא נדרסו במפורש
  title?: string;
  subtitle?: string;
  loadingTitle?: string;
  loadingSubtitle?: string;
  reInvestigateLabel?: string;
}

export const AgentDiagnosisModal: React.FC<Props> = ({
  isOpen,
  onClose,
  incidentId,
  caseNumber,
  errorCode,
  report,
  isLoading,
  generatedAt,
  onReInvestigate,
  canReInvestigate,
  title = 'דו״ח חקירה אוטונומי (RCA Agent)',
  subtitle,
  loadingTitle = 'סוכן ה-AI סורק את המערכת...',
  loadingSubtitle = 'מפעיל בדיקות שער תהיל״ה, סורק נעילות קבצים ומצליב StackTrace',
  reInvestigateLabel = 'חקור מחדש'
}) => {
  if (!isOpen) return null;

  const resolvedSubtitle = subtitle ?? `אירוע #${incidentId} ${errorCode ? `| קוד: ${errorCode}` : ''} ${caseNumber ? `| תיק: ${caseNumber}` : ''}`;

  return (
    <div style={{
      position: 'fixed',
      top: 0,
      left: 0,
      right: 0,
      bottom: 0,
      backgroundColor: 'rgba(0, 0, 0, 0.75)',
      display: 'flex',
      alignItems: 'center',
      justifyContent: 'center',
      zIndex: 1000,
      direction: 'rtl',
      backdropFilter: 'blur(4px)'
    }}>
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="agent-diagnosis-title"
        style={{
          backgroundColor: '#0f172a',
          border: '1px solid #334155',
          borderRadius: '16px',
          width: '90%',
          maxWidth: '680px',
          maxHeight: '85vh',
          display: 'flex',
          flexDirection: 'column',
          boxShadow: '0 20px 25px -5px rgba(0, 0, 0, 0.5), 0 8px 10px -6px rgba(0, 0, 0, 0.5)',
          overflow: 'hidden'
        }}>
        {/* Header */}
        <div style={{
          padding: '16px 24px',
          borderBottom: '1px solid #1e293b',
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          background: '#1e293b'
        }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
            <span style={{ fontSize: '20px' }}>🤖</span>
            <div>
              <h2 id="agent-diagnosis-title" style={{ margin: 0, fontSize: '16px', color: '#f8fafc', fontWeight: 600 }}>
                {title}
              </h2>
              <span style={{ fontSize: '12px', color: '#94a3b8' }}>
                {resolvedSubtitle}
              </span>
            </div>
          </div>
          <button
            onClick={onClose}
            aria-label="סגור"
            style={{
              background: 'transparent',
              border: 'none',
              color: '#94a3b8',
              fontSize: '20px',
              cursor: 'pointer',
              padding: '4px 8px'
            }}
          >
            ✕
          </button>
        </div>

        {/* Content */}
        <div style={{ padding: '24px', overflowY: 'auto', flex: 1, color: '#e2e8f0', fontSize: '14px', lineHeight: '1.7' }}>
          {isLoading ? (
            <div style={{ textAlign: 'center', padding: '40px 0' }}>
              <div style={{
                width: '36px',
                height: '36px',
                border: '3px solid #334155',
                borderTop: '3px solid #38bdf8',
                borderRadius: '50%',
                margin: '0 auto 16px auto',
                animation: 'spin 1s linear infinite'
              }} />
              <div style={{ fontWeight: 600, color: '#38bdf8' }}>{loadingTitle}</div>
              <div style={{ fontSize: '12px', color: '#94a3b8', marginTop: '6px' }}>
                {loadingSubtitle}
              </div>
            </div>
          ) : (
            <div style={{ background: '#131f37', padding: '16px', borderRadius: '8px', border: '1px solid #1e293b' }}>
              {generatedAt && (
                <div style={{ fontSize: '11.5px', color: '#64748b', marginBottom: '12px' }}>
                  נבדק לאחרונה ב-{new Date(generatedAt).toLocaleString('he-IL', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })}
                  {' - '}דוח שמור, לא הרצה חדשה
                </div>
              )}
              <ReactMarkdown components={markdownComponents}>{report}</ReactMarkdown>
            </div>
          )}
        </div>

        {/* Footer */}
        <div style={{
          padding: '12px 24px',
          borderTop: '1px solid #1e293b',
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          background: '#0b0f19'
        }}>
          {onReInvestigate && canReInvestigate ? (
            <button
              onClick={onReInvestigate}
              title="מתעלם מהדוח השמור ומריץ ניתוח טרי מול ה-AI"
              style={{
                padding: '8px 14px',
                background: 'transparent',
                color: '#94a3b8',
                border: '1px solid #334155',
                borderRadius: '8px',
                cursor: 'pointer',
                fontWeight: 600,
                fontSize: '12.5px',
                display: 'flex',
                alignItems: 'center',
                gap: '6px'
              }}
            >
              <span>{reInvestigateLabel}</span>
              <span>🔁</span>
            </button>
          ) : <span />}
          <button
            onClick={onClose}
            style={{
              padding: '8px 18px',
              background: '#334155',
              color: '#f8fafc',
              border: 'none',
              borderRadius: '8px',
              cursor: 'pointer',
              fontWeight: 600,
              fontSize: '13px'
            }}
          >
            סגור
          </button>
        </div>
      </div>
    </div>
  );
};