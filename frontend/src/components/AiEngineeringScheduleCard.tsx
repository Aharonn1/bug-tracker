import React, { useState } from 'react';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';
import { AI_ENGINEERING_SCHEDULE } from '../data/aiEngineeringSchedule';
import { AiThreatMappingTable } from './AiThreatMappingTable';
import { PromptInjectionDefensesTable } from './PromptInjectionDefensesTable';
import { ToolSecurityReviewTable } from './ToolSecurityReviewTable';
import { ImplementationMapTable } from './ImplementationMapTable';
import { EvalSuitePlanTable } from './EvalSuitePlanTable';
import {
  WEEK1_DAY1_IMPLEMENTATION,
  WEEK1_DAY2_IMPLEMENTATION,
  WEEK1_DAY3_IMPLEMENTATION,
  WEEK2_DAY1_IMPLEMENTATION,
} from '../data/aiImplementationMap';

// תוכנית-לימוד 16 ימים (4 שבועות) להעמקה בהנדסת-AI, שנכתבה כ"חוברת" ייעודית
// לצוות - כל יום מוצג כ-accordion סגור-כברירת-מחדל (16 ימים פתוחים בבת-אחת
// זה בלתי-קריא), עם 3 שאלות-סניור מודגשות שמטרתן לבדוק הבנה-לעומק ולא רק
// "עשינו את המשימה". ה-HTML בתוך learnDetails/build/questions הוא תוכן
// סטטי שאנחנו כתבנו בעצמנו (לא קלט-משתמש) - בטוח לרנדר דרך dangerouslySetInnerHTML
export const AiEngineeringScheduleCard: React.FC = () => {
  const [openDays, setOpenDays] = useState<Set<string>>(new Set());

  const toggleDay = (key: string) => {
    setOpenDays((prev) => {
      const next = new Set(prev);
      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }
      return next;
    });
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '20px' }}>
      {AI_ENGINEERING_SCHEDULE.map((week, weekIndex) => (
        <Card
          key={week.title}
          title={week.title}
          action={
            <span
              style={{
                fontSize: '11.5px',
                fontWeight: 700,
                color: colors.accentSoft,
                background: 'rgba(56,189,248,0.12)',
                padding: '3px 10px',
                borderRadius: '999px',
              }}
            >
              {week.hours}
            </span>
          }
          padded={false}
        >
          {week.days.map((day, dayIndex) => {
            const key = `${weekIndex}-${dayIndex}`;
            const isOpen = openDays.has(key);
            return (
              <div
                key={key}
                style={{
                  borderBottom:
                    dayIndex < week.days.length - 1 ? `1px solid ${colors.borderSubtle}` : 'none',
                }}
              >
                <button
                  onClick={() => toggleDay(key)}
                  style={{
                    width: '100%',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'space-between',
                    gap: spacing.md,
                    padding: `${spacing.md} ${spacing.lg}`,
                    background: 'transparent',
                    border: 'none',
                    cursor: 'pointer',
                    textAlign: 'right',
                    color: colors.textPrimary,
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: spacing.sm, flexWrap: 'wrap' }}>
                    <span
                      style={{
                        fontSize: '11px',
                        fontWeight: 700,
                        color: colors.textFaint,
                        background: colors.surfaceRaised,
                        padding: '3px 9px',
                        borderRadius: '999px',
                      }}
                    >
                      יום {day.dayNumber}
                    </span>
                    <span style={{ fontSize: '11.5px', color: colors.textMuted }}>{day.hours}</span>
                    <span style={{ fontSize: '14px', fontWeight: 600 }}>{day.title}</span>
                    {day.done && (
                      <span
                        style={{
                          fontSize: '11px',
                          fontWeight: 700,
                          color: colors.success,
                          background: colors.successBg,
                          padding: '3px 9px',
                          borderRadius: '999px',
                        }}
                      >
                        ✓ בוצע היום
                      </span>
                    )}
                  </div>
                  <span style={{ fontSize: '13px', color: colors.textFaint, flexShrink: 0 }}>
                    {isOpen ? '▲ סגור' : '▼ פתח'}
                  </span>
                </button>

                {isOpen && (
                  <div style={{ padding: `0 ${spacing.lg} ${spacing.lg}` }}>
                    <div style={{ fontSize: '13px', lineHeight: 1.7, color: colors.textSecondary, marginBottom: spacing.md }}>
                      <span style={{ color: colors.accentSoft, fontWeight: 700 }}>לומדים: </span>
                      {day.learnSummary}
                    </div>

                    {day.learnDetails.map((detail, i) => (
                      <div
                        key={i}
                        style={{
                          fontSize: '13px',
                          lineHeight: 1.8,
                          color: colors.textSecondary,
                          background: colors.surfaceRaised,
                          border: `1px solid ${colors.border}`,
                          borderRadius: radius.md,
                          padding: spacing.md,
                          marginBottom: spacing.sm,
                        }}
                        // eslint-disable-next-line react/no-danger -- תוכן סטטי שנכתב על-ידינו, לא קלט-משתמש
                        dangerouslySetInnerHTML={{ __html: detail }}
                      />
                    ))}

                    {weekIndex === 0 && dayIndex === 0 && (
                      <>
                        <div style={{ marginBottom: spacing.md }}>
                          <ImplementationMapTable rows={WEEK1_DAY1_IMPLEMENTATION} />
                        </div>
                        <div style={{ marginBottom: spacing.md }}>
                          <AiThreatMappingTable />
                        </div>
                      </>
                    )}

                    {weekIndex === 0 && dayIndex === 1 && (
                      <>
                        <div style={{ marginBottom: spacing.md }}>
                          <ImplementationMapTable rows={WEEK1_DAY2_IMPLEMENTATION} />
                        </div>
                        <div style={{ marginBottom: spacing.md }}>
                          <PromptInjectionDefensesTable />
                        </div>
                      </>
                    )}

                    {weekIndex === 0 && dayIndex === 2 && (
                      <>
                        <div style={{ marginBottom: spacing.md }}>
                          <ImplementationMapTable rows={WEEK1_DAY3_IMPLEMENTATION} />
                        </div>
                        <div style={{ marginBottom: spacing.md }}>
                          <ToolSecurityReviewTable />
                        </div>
                      </>
                    )}

                    {weekIndex === 1 && dayIndex === 0 && (
                      <>
                        <div style={{ marginBottom: spacing.md }}>
                          <ImplementationMapTable rows={WEEK2_DAY1_IMPLEMENTATION} />
                        </div>
                        <div style={{ marginBottom: spacing.md }}>
                          <EvalSuitePlanTable />
                        </div>
                      </>
                    )}

                    <div style={{ display: 'flex', flexWrap: 'wrap', gap: spacing.xs, margin: `${spacing.md} 0` }}>
                      <span style={{ fontSize: '11.5px', color: colors.textFaint, marginInlineEnd: '4px' }}>
                        {day.toolsLabel}
                      </span>
                      {day.tools.map((tool) => (
                        <span
                          key={tool}
                          style={{
                            fontSize: '11.5px',
                            color: colors.violet,
                            background: 'rgba(124,58,237,0.12)',
                            border: '1px solid rgba(124,58,237,0.3)',
                            borderRadius: '999px',
                            padding: '3px 10px',
                          }}
                        >
                          {tool}
                        </span>
                      ))}
                    </div>

                    <div style={{ fontSize: '13px', lineHeight: 1.7, color: colors.textSecondary, marginBottom: spacing.lg }}>
                      <span style={{ color: colors.warningSoft, fontWeight: 700 }}>בונים: </span>
                      <span dangerouslySetInnerHTML={{ __html: day.build }} />
                    </div>

                    <div
                      style={{
                        background: colors.surface,
                        border: `1px solid ${colors.border}`,
                        borderRadius: radius.md,
                        padding: spacing.md,
                      }}
                    >
                      <div style={{ fontSize: '12.5px', fontWeight: 700, color: colors.dangerSoft, marginBottom: spacing.sm }}>
                        3 שאלות שמהנדס AI עם 5 שנות ניסיון היה שואל כאן
                      </div>
                      <ol style={{ margin: 0, paddingInlineStart: '20px' }}>
                        {day.questions.map((q, qi) => (
                          <li key={qi} style={{ marginBottom: qi < day.questions.length - 1 ? spacing.md : 0 }}>
                            <span
                              style={{ fontSize: '13px', fontWeight: 700, color: colors.textPrimary, lineHeight: 1.6 }}
                              dangerouslySetInnerHTML={{ __html: q.question }}
                            />
                            <div
                              style={{
                                fontSize: '12px',
                                color: colors.textFaint,
                                lineHeight: 1.6,
                                marginTop: '6px',
                                marginInlineStart: '6px',
                                paddingInlineStart: spacing.sm,
                                borderInlineStart: `2px solid ${colors.border}`,
                              }}
                              dangerouslySetInnerHTML={{ __html: q.why }}
                            />
                          </li>
                        ))}
                      </ol>
                    </div>
                  </div>
                )}
              </div>
            );
          })}
        </Card>
      ))}
    </div>
  );
};

export default AiEngineeringScheduleCard;
