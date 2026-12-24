import React, { useState } from 'react';
import { useInvitations } from '../hooks/useInvitations';
import { Card } from '../components/ui/Card';
import { SectionHeader } from '../components/ui/SectionHeader';
import { colors, radius, spacing } from '../styles/theme';

const formatDate = (iso: string) => new Date(iso).toLocaleDateString('he-IL');

const Message: React.FC<{ error?: boolean; children: React.ReactNode }> = ({ error, children }) => (
  <p role={error ? 'alert' : 'status'} style={{ margin: `${spacing.md} 0 0`, fontSize: '13px', color: error ? colors.dangerSoft : colors.successSoft }}>
    {children}
  </p>
);

export const TeamPage: React.FC = () => {
  const { pending, invite, cancel } = useInvitations();
  const [email, setEmail] = useState('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    invite.mutate(email.trim(), { onSuccess: () => setEmail('') });
  };

  return (
    <section style={{ maxWidth: '720px' }}>
      <SectionHeader title="הזמנת עובדים" subtitle="מי שמקבל הזמנה מצטרף למשרד שלך, וכל תקלה שלו נרשמת על המשרד" />

      <div style={{ display: 'flex', flexDirection: 'column', gap: spacing.lg }}>
        <Card title="הזמנה חדשה">
          <form onSubmit={handleSubmit} style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'end', gap: spacing.md }}>
            <div style={{ flex: '1 1 260px' }}>
              <label htmlFor="invite-email" style={{ fontSize: '13px', color: colors.textMuted }}>כתובת המייל של העובד/ת</label>
              <input
                id="invite-email"
                type="email"
                required
                maxLength={256}
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                style={{
                  width: '100%',
                  marginTop: '6px',
                  padding: '10px 12px',
                  backgroundColor: colors.surface,
                  border: `1px solid ${colors.border}`,
                  borderRadius: radius.md,
                  color: colors.textPrimary,
                  fontSize: '13px',
                }}
              />
            </div>
            <button
              type="submit"
              disabled={invite.isPending}
              style={{
                padding: '10px 18px',
                backgroundColor: colors.accent,
                color: '#fff',
                border: 'none',
                borderRadius: radius.md,
                fontSize: '13px',
                fontWeight: 600,
                cursor: invite.isPending ? 'default' : 'pointer',
                opacity: invite.isPending ? 0.7 : 1,
              }}
            >
              {invite.isPending ? 'שולח...' : 'שלח הזמנה'}
            </button>
          </form>
          {invite.isSuccess && <Message>ההזמנה נשלחה אל {invite.data.email}</Message>}
          {invite.isError && <Message error>{invite.error.message}</Message>}
        </Card>

        <Card title="הזמנות שמחכות לאישור">
          {pending.isLoading && <p style={{ margin: 0, fontSize: '13px', color: colors.textMuted }}>טוען...</p>}
          {pending.isError && <Message error>{pending.error.message}</Message>}
          {pending.data?.length === 0 && (
            <p style={{ margin: 0, fontSize: '13px', color: colors.textMuted }}>אין כרגע הזמנות פתוחות</p>
          )}
          {pending.data?.map((invitation) => (
            <div
              key={invitation.id}
              style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: spacing.md, padding: `${spacing.sm} 0`, fontSize: '13px' }}
            >
              <span style={{ color: colors.textPrimary, overflowWrap: 'anywhere' }}>{invitation.email}</span>
              <span style={{ display: 'flex', alignItems: 'center', gap: spacing.md, color: colors.textMuted, flexShrink: 0 }}>
                בתוקף עד {formatDate(invitation.expiresAt)}
                <button
                  type="button"
                  aria-label={`בטל הזמנה: ${invitation.email}`}
                  disabled={cancel.isPending}
                  onClick={() => cancel.mutate(invitation.id)}
                  style={{ padding: '4px 10px', background: 'transparent', border: `1px solid ${colors.border}`, borderRadius: radius.sm, color: colors.textSecondary, fontSize: '12px', cursor: 'pointer' }}
                >
                  בטל
                </button>
              </span>
            </div>
          ))}
          {cancel.isError && <Message error>{cancel.error.message}</Message>}
        </Card>
      </div>
    </section>
  );
};

export default TeamPage;
