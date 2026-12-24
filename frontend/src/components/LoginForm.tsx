import React, { useState } from 'react';
import { useAuth } from '../hooks/useAuth';
import { ApiConnectivityError } from '../api/ApiConnectivityError';
import { reportSilentError } from '../utils/errorReporting';

interface LoginFormProps {
  onSwitchToRegister: () => void;
  onSwitchToForgotPassword: () => void;
}

export const LoginForm: React.FC<LoginFormProps> = ({ onSwitchToRegister, onSwitchToForgotPassword }) => {
  const { login, loading } = useAuth();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [localError, setLocalError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setLocalError(null);
    try {
      await login({ email, password });
    } catch (err: any) {
      setLocalError(err.message || 'אימייל או סיסמה שגויים');

      // כשל תקשורתי (אין חיבור לשרת/לענן) הוא בעיה שלנו, לא של המשתמש -
      // מדווחים עליו בשקט. סיסמה שגויה היא תגובה צפויה ולא מדווחים עליה
      if (err instanceof ApiConnectivityError) {
        // מצרפים את האימייל שהוקלד - זה הדבר היחיד שיש לנו כדי לדעת "אצל מי"
        // קרתה הבעיה, כי אין עדיין טוקן/זהות מאומתת בשלב הזה
        reportSilentError('CLIENT_HANDLED_API_FAILURE', err.message, null, { attemptedEmail: email }, err.traceId);
      }
    }
  };

  const inputStyle: React.CSSProperties = {
    width: '100%',
    padding: '10px 12px',
    backgroundColor: '#0f172a',
    border: '1px solid #334155',
    borderRadius: '8px',
    color: '#f8fafc',
    fontSize: '13px',
    marginTop: '6px',
    boxSizing: 'border-box',
  };

  return (
    <form
      onSubmit={handleSubmit}
      style={{
        background: '#1e293b',
        padding: '32px',
        borderRadius: '12px',
        border: '1px solid #334155',
        display: 'flex',
        flexDirection: 'column',
        gap: '16px',
        width: '100%',
        maxWidth: '380px',
      }}
    >
      <div style={{ textAlign: 'center', marginBottom: '4px' }}>
        <h2 style={{ margin: 0, fontSize: '20px', color: '#f8fafc' }}>כניסה למערכת</h2>
        <p style={{ margin: '4px 0 0 0', fontSize: '13px', color: '#94a3b8' }}>
          מרכז ניטור ותקלות מערכת
        </p>
      </div>

      <div>
        <label htmlFor="login-email" style={{ fontSize: '13px', color: '#94a3b8' }}>אימייל</label>
        <input
          id="login-email"
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder="name@lawfirm.co.il"
          required
          style={inputStyle}
        />
      </div>

      <div>
        <label htmlFor="login-password" style={{ fontSize: '13px', color: '#94a3b8' }}>סיסמה</label>
        <input
          id="login-password"
          type="password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          placeholder="••••••••"
          required
          style={inputStyle}
        />
        <button
          type="button"
          onClick={onSwitchToForgotPassword}
          style={{
            background: 'transparent',
            border: 'none',
            color: '#38bdf8',
            fontSize: '12px',
            cursor: 'pointer',
            padding: '6px 0 0',
            display: 'block',
          }}
        >
          שכחת סיסמה?
        </button>
      </div>

      {localError && (
        <div
          style={{
            padding: '10px 12px',
            backgroundColor: '#450a0a',
            border: '1px solid #991b1b',
            borderRadius: '8px',
            color: '#fca5a5',
            fontSize: '13px',
          }}
        >
          {localError}
        </div>
      )}

      <button
        type="submit"
        disabled={loading}
        style={{
          padding: '12px',
          backgroundColor: '#2563eb',
          color: '#fff',
          border: 'none',
          borderRadius: '8px',
          cursor: loading ? 'not-allowed' : 'pointer',
          fontWeight: 'bold',
          fontSize: '14px',
          marginTop: '8px',
        }}
      >
        {loading ? 'מתחבר...' : 'התחבר'}
      </button>

      <button
        type="button"
        onClick={onSwitchToRegister}
        style={{
          padding: '10px',
          backgroundColor: 'transparent',
          color: '#94a3b8',
          border: 'none',
          cursor: 'pointer',
          fontSize: '13px',
        }}
      >
        אין לך חשבון? הרשמה למערכת
      </button>
    </form>
  );
};

export default LoginForm;
