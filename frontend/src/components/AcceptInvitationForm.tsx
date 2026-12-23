import React, { useState } from 'react';
import { invitationService } from '../api/invitationService';

interface AcceptInvitationFormProps {
  token: string;
  onDone: () => void;
}

export const AcceptInvitationForm: React.FC<AcceptInvitationFormProps> = ({ token, onDone }) => {
  const [fullName, setFullName] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [loading, setLoading] = useState(false);
  const [localError, setLocalError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setLocalError(null);

    if (newPassword.length < 12) {
      setLocalError('הסיסמה חייבת להכיל לפחות 12 תווים');
      return;
    }
    if (newPassword !== confirmPassword) {
      setLocalError('אימות הסיסמה אינו תואם לסיסמה');
      return;
    }

    setLoading(true);
    try {
      await invitationService.accept({ token, fullName, password: newPassword });
      setSuccess(true);
    } catch (err: any) {
      setLocalError(err.message || 'ההצטרפות נכשלה');
    } finally {
      setLoading(false);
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
        <h2 style={{ margin: 0, fontSize: '20px', color: '#f8fafc' }}>הצטרפות למשרד</h2>
      </div>

      {success ? (
        <>
          <div
            style={{
              padding: '14px',
              backgroundColor: '#052e16',
              border: '1px solid #22c55e',
              borderRadius: '8px',
              color: '#4ade80',
              fontSize: '13px',
              lineHeight: 1.6,
              textAlign: 'center',
            }}
          >
            החשבון נוצר. אפשר להתחבר עם כתובת המייל שאליה נשלחה ההזמנה.
          </div>
          <button
            type="button"
            onClick={onDone}
            style={{
              padding: '12px',
              backgroundColor: '#2563eb',
              color: '#fff',
              border: 'none',
              borderRadius: '8px',
              cursor: 'pointer',
              fontWeight: 'bold',
              fontSize: '14px',
            }}
          >
            למסך ההתחברות
          </button>
        </>
      ) : (
        <>
          <div>
            <label htmlFor="invite-full-name" style={{ fontSize: '13px', color: '#94a3b8' }}>שם מלא</label>
            <input
              id="invite-full-name"
              type="text"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              required
              maxLength={120}
              autoFocus
              style={inputStyle}
            />
          </div>

          <div>
            <label htmlFor="invite-password" style={{ fontSize: '13px', color: '#94a3b8' }}>סיסמה (לפחות 12 תווים)</label>
            <input
              id="invite-password"
              type="password"
              value={newPassword}
              onChange={(e) => setNewPassword(e.target.value)}
              required
              minLength={12}
              style={inputStyle}
            />
          </div>

          <div>
            <label htmlFor="invite-confirm-password" style={{ fontSize: '13px', color: '#94a3b8' }}>אימות סיסמה</label>
            <input
              id="invite-confirm-password"
              type="password"
              value={confirmPassword}
              onChange={(e) => setConfirmPassword(e.target.value)}
              required
              style={inputStyle}
            />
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
            {loading ? 'יוצר חשבון...' : 'הצטרף למשרד'}
          </button>
        </>
      )}
    </form>
  );
};
