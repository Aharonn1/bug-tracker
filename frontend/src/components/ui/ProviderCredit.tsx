import React from 'react';
import { colors } from '../../styles/theme';

// תנאי הרישיון של הרשימה: קישור ל-DB-IP בכל מסך שמציג את התוצאה
export const ProviderCredit: React.FC = () => (
  <a href="https://db-ip.com" target="_blank" rel="noreferrer" dir="ltr" style={{ fontSize: '11px', color: colors.textFaint }}>
    IP Geolocation by DB-IP
  </a>
);
